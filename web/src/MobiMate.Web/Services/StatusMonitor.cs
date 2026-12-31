using MobiMate.Web.Hosting;
using MobiMate.Web.Infrastructure;

namespace MobiMate.Web.Services;

public enum GameConnection { Unknown, Connected, Disconnected, CliMissing }

/// <summary>
/// 게임 연결 상태 (FR-CN-01·05): 게임 프로세스가 있을 때만 CLI `status`를 확인하고, 바뀌면 SSE "status"로 알린다.
/// "게임이 켜져 있다"(프로세스)와 "CLI에 연결됨"은 다르다: 캐릭터 선택·로딩 때는 게임이 켜진 채 연결만 끊긴다.
/// /// </summary>
public sealed class StatusMonitor(IGameCli cli, IGameProcess game, SseHub hub, MobiMateOptions options, ILogger<StatusMonitor> log) : BackgroundService
{
    /// <summary>게임 프로세스를 보는 간격. CLI 호출이 아니라 프로세스 목록만 읽는다.</summary>
    internal static readonly TimeSpan ProcessInterval = TimeSpan.FromSeconds(2);
    /// <summary>게임이 켜진 뒤 연결될 때까지 이어서 확인하는 시간. 지나면 StatusInterval로 돌아간다(로그인 화면에 오래 있거나 CLI 연동이 꺼진 경우).</summary>
    internal static readonly TimeSpan FastFor = TimeSpan.FromSeconds(60);

    private bool _gameOn;
    private DateTimeOffset _fastUntil = DateTimeOffset.MinValue;
    private DateTimeOffset _lastCheck = DateTimeOffset.MinValue;

    /// <summary>게임이 꺼짐 → 켜짐으로 바뀌었다(앱을 켰을 때 이미 켜져 있던 경우 포함). CLI만 끊겼다 붙으면 부르지 않는다. 처리기는 바로 돌아와야 한다.</summary>
    public event Action? GameStarted;

    private readonly object _lock = new();
    private readonly SemaphoreSlim _check = new(1, 1);

    public GameConnection State { get; private set; } = GameConnection.Unknown;
    public DateTimeOffset Since { get; private set; } = DateTimeOffset.UtcNow;

    /// <summary>API·SSE에 쓰는 상태 값 (상세설계 §3.5: connected|disconnected|cli_missing).</summary>
    public static string Wire(GameConnection s) => s switch
    {
        GameConnection.Connected => "connected",
        GameConnection.Disconnected => "disconnected",
        GameConnection.CliMissing => "cli_missing",
        _ => "unknown",
    };

    /// <summary>`status` 결과로 연결 상태를 판정한다: 응답이 왔고 `pipe`가 끊김이 아닐 때만 연결됨(연결이 끊겨도 CLI는 정상 종료한다).</summary>
    internal static GameConnection Judge(CliResult r) => r.Ok && CliEnvelope.PipeConnected(r.Stdout) != false ? GameConnection.Connected : GameConnection.Disconnected;

    /// <summary>주기 확인과 설정 변경 확인이 겹치지 않게 직렬화한다. 늦게 끝난 옛 경로 결과가 새 상태를 덮지 않도록.</summary>
    public async Task<GameConnection> CheckNowAsync(CancellationToken ct = default)
    {
        await _check.WaitAsync(ct);
        try { return await CheckCoreAsync(ct); }
        finally { _check.Release(); }
    }

    private async Task<GameConnection> CheckCoreAsync(CancellationToken ct)
    {
        GameConnection next;
        if (!cli.IsAvailable) next = GameConnection.CliMissing;
        else if (game.IsRunning() == false) next = GameConnection.Disconnected;   // 게임이 없으면 CLI를 부르지 않는다
        else
        {
            // 연결이 끊겨 있으면 CLI가 5초 기다린 뒤 {"pipe":"disconnected"}로 응답한다: 타임아웃은 그보다 길게, 판정은 응답 내용으로
            var r = await cli.RunAsync(new CliCommand("status", Timeout: TimeSpan.FromSeconds(8)), ct);
            next = Judge(r);
        }

        bool changed;
        lock (_lock)
        {
            changed = next != State;
            if (changed)
            {
                State = next;
                Since = DateTimeOffset.UtcNow;
            }
        }
        if (changed)
        {
            log.LogInformation("게임 연결 상태: {State}", next);
            hub.Broadcast("status", new { state = Wire(next), since = Since });
        }
        return next;
    }

    /// <summary>한 번 돌기: 프로세스를 보고, 때가 되었으면 연결을 확인한다.</summary>
    internal async Task TickAsync(DateTimeOffset now, CancellationToken ct)
    {
        var running = game.IsRunning();
        if (running == false) _gameOn = false;
        else if (running == true && !_gameOn)
        {
            _gameOn = true;
            _fastUntil = now + FastFor;
            log.LogInformation("게임이 켜졌습니다");
            GameStarted?.Invoke();
        }

        // 타이머가 조금 일찍 깨어나 한 박자(2초)를 건너뛰지 않게 여유를 둔다
        var due = running == false
            || (State != GameConnection.Connected && now < _fastUntil)
            || now - _lastCheck >= options.StatusInterval - ProcessInterval / 4;
        if (!due) return;
        _lastCheck = now;
        await CheckNowAsync(ct);
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(ProcessInterval);
        do
        {
            try
            {
                await TickAsync(DateTimeOffset.UtcNow, stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
            catch (Exception ex)
            {
                log.LogWarning(ex, "상태 확인 실패");
            }
        } while (await timer.WaitForNextTickAsync(stoppingToken));
    }
}
