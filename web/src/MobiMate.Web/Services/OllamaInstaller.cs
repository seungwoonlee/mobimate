using System.Diagnostics;
using MobiMate.Web.Infrastructure;

namespace MobiMate.Web.Services;

public enum OllamaInstallPhase { Idle, Installing, Starting, Pulling, Done, Failed }

/// <summary>설치 진행 상황 (SSE `ai.install`로도 나간다). Percent는 모델 받는 중에만 의미가 있다(0~100).</summary>
public sealed record OllamaInstallState(OllamaInstallPhase Phase, int Percent, string? Error);

/// <summary>PC에 손대는 부분(winget·프로그램 실행). 시험에서 바꿔 끼운다.</summary>
public class OllamaShell
{
    public static readonly string AppPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "Ollama", "ollama app.exe");

    public virtual bool IsInstalled => File.Exists(AppPath);

    public virtual bool WingetAvailable
    {
        get
        {
            var path = Environment.GetEnvironmentVariable("PATH") ?? "";
            return path.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries).Any(d => { try { return File.Exists(Path.Combine(d.Trim(), "winget.exe")); } catch { return false; } });
        }
    }

    /// <summary>winget으로 Ollama를 조용히 설치한다. 종료 코드를 돌려준다(글은 OS 언어마다 달라 해석하지 않는다). 시간이 넘으면 winget만 끝낸다.</summary>
    public virtual async Task<int> RunWingetAsync(TimeSpan timeout, CancellationToken ct)
    {
        using var p = Process.Start(new ProcessStartInfo("winget", "install --id Ollama.Ollama --exact --silent --accept-package-agreements --accept-source-agreements --disable-interactivity")
        { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true })
            ?? throw new InvalidOperationException("winget을 실행하지 못했습니다.");
        _ = p.StandardOutput.ReadToEndAsync(ct);   // 버퍼가 차서 멈추지 않게 비운다
        _ = p.StandardError.ReadToEndAsync(ct);
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        cts.CancelAfter(timeout);
        try { await p.WaitForExitAsync(cts.Token); }
        catch (OperationCanceledException) { try { p.Kill(true); } catch { } throw; }
        return p.ExitCode;
    }

    /// <summary>설치된 Ollama 앱을 켠다(트레이에 상주하며 서버를 연다)</summary>
    public virtual void StartApp() => Process.Start(new ProcessStartInfo(AppPath) { UseShellExecute = true, WindowStyle = ProcessWindowStyle.Hidden });
}

/// <summary>
/// "AI 한 번에 설치": winget으로 Ollama 설치 → 서버 켜기 → gemma4:e4b 받기 → 엔진 다시 찾기 → 기본 엔진으로 선택.
/// 각 단계는 이미 끝난 것은 건너뛰므로 "다시 시도"는 처음부터 다시 돌리면 된다. 동시에 하나만 돈다. 모델 이름은 코드에 고정한다(요청으로 받지 않는다).
/// </summary>
public sealed class OllamaInstaller(OllamaService ollama, OllamaShell shell, Func<CancellationToken, Task> discover, Func<string, bool> select, Func<string?> savedEngine,
    SseHub hub, ILogger<OllamaInstaller> log, IHostApplicationLifetime life)
{
    public static readonly string Model = AiEngineManager.RecommendedOllamaModel;
    public TimeSpan WingetTimeout { get; init; } = TimeSpan.FromMinutes(15);
    public TimeSpan StartTimeout { get; init; } = TimeSpan.FromSeconds(60);
    public TimeSpan Poll { get; init; } = TimeSpan.FromSeconds(1);

    private readonly object _lock = new();
    private OllamaInstallState _state = new(OllamaInstallPhase.Idle, 0, null);
    private Task? _task;
    private long _lastPublish;

    public OllamaInstallState State { get { lock (_lock) return _state; } }
    public Task WaitAsync() => _task ?? Task.CompletedTask;

    /// <summary>시작했으면 true, 이미 돌고 있으면 false</summary>
    public bool Start()
    {
        lock (_lock)
        {
            if (_task is { IsCompleted: false }) return false;
            _state = new(OllamaInstallPhase.Installing, 0, null);
            _task = Task.Run(() => RunAsync(life.ApplicationStopping));
            return true;
        }
    }

    public static object Dto(OllamaInstallState s) => new { phase = s.Phase.ToString().ToLowerInvariant(), percent = s.Percent, error = s.Error, model = Model };

    private void Set(OllamaInstallState s, bool force = false)
    {
        lock (_lock)
        {
            _state = s;
            var now = Environment.TickCount64;
            if (!force && now - _lastPublish < 300) return;   // 진행률은 0.3초에 한 번만 내보낸다
            _lastPublish = now;
        }
        hub.BroadcastLocal("ai.install", Dto(s));
    }

    private async Task RunAsync(CancellationToken ct)
    {
        try
        {
            var before = savedEngine();
            Set(new(OllamaInstallPhase.Installing, 0, null), force: true);

            if (!await ollama.IsServerUpAsync(ct) && !shell.IsInstalled)
            {
                if (!shell.WingetAvailable) throw new InvalidOperationException("이 PC에는 winget이 없어 자동 설치를 할 수 없습니다. ollama.com에서 Ollama를 직접 설치한 뒤 다시 눌러 주세요.");
                var code = await shell.RunWingetAsync(WingetTimeout, ct);
                if (code != 0 && !shell.IsInstalled) throw new InvalidOperationException($"Ollama 설치에 실패했습니다 (winget 종료 코드 {code}).");
            }

            Set(new(OllamaInstallPhase.Starting, 0, null), force: true);
            if (!await ollama.IsServerUpAsync(ct))
            {
                if (shell.IsInstalled) shell.StartApp();
                var until = DateTimeOffset.UtcNow + StartTimeout;
                while (!await ollama.IsServerUpAsync(ct))
                {
                    if (DateTimeOffset.UtcNow > until) throw new InvalidOperationException("Ollama를 켰지만 응답이 없습니다. 11434 포트를 다른 프로그램이 쓰고 있지 않은지 확인해 주세요.");
                    await Task.Delay(Poll, ct);
                }
            }

            if (!(await ollama.GetInstalledModelsAsync(ct)).Any(m => string.Equals(m, Model, StringComparison.OrdinalIgnoreCase)))
            {
                Set(new(OllamaInstallPhase.Pulling, 0, null), force: true);
                await ollama.PullModelAsync(Model, (done, total, _) => Set(new(OllamaInstallPhase.Pulling, total > 0 ? (int)(done * 100 / total) : 0, null)), ct);
            }

            await discover(ct);
            // 설치하는 동안 사용자가 직접 다른 엔진을 골랐으면 그대로 둔다. 처음 쓰는 PC(저장된 엔진 없음·내장 가이드)이면 이 모델을 기본으로 쓴다.
            var now = savedEngine();
            if (now == before && (string.IsNullOrEmpty(now) || now == "builtin:guide"))
                select($"ollama:{Model}");
            Set(new(OllamaInstallPhase.Done, 100, null), force: true);
        }
        catch (Exception ex)
        {
            log.LogWarning(ex, "AI 한 번에 설치 실패");
            Set(new(OllamaInstallPhase.Failed, State.Percent, ex is OperationCanceledException ? "설치가 중단되었습니다." : ex.Message), force: true);
        }
    }
}
