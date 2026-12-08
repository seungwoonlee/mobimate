using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using MobiMate.Web.Infrastructure;
using MobiMate.Web.Services;

namespace MobiMate.Web.Tests;

/// <summary>"AI 한 번에 설치": winget → Ollama 켜기 → 모델 받기 → 기본 엔진 선택. 각 단계는 이미 된 것을 건너뛴다.</summary>
public class OllamaInstallerTests : IDisposable
{
    private readonly TestHost _host = new();
    public void Dispose() => _host.Dispose();

    private sealed class FakeOllama : OllamaService
    {
        public bool Up, HasModel, PullFails;
        public int Pulls;
        public override Task<bool> IsServerUpAsync(CancellationToken ct = default) => Task.FromResult(Up);
        public override Task<List<string>> GetInstalledModelsAsync(CancellationToken ct = default) => Task.FromResult(HasModel ? new List<string> { OllamaInstaller.Model } : new List<string>());
        public override Task PullModelAsync(string model, Action<long, long, string> onProgress, CancellationToken ct = default)
        {
            Pulls++;
            if (PullFails) throw new AiEngineException("디스크가 부족합니다");
            onProgress(50, 100, "pulling");
            HasModel = true;
            return Task.CompletedTask;
        }
    }

    private class FakeShell(FakeOllama ollama) : OllamaShell
    {
        public bool Installed, Winget = true, WingetInstalls = true, StartMakesServerUp = true;
        public int WingetRuns, WingetCode, Starts;
        public override bool IsInstalled => Installed;
        public override bool WingetAvailable => Winget;
        public override Task<int> RunWingetAsync(TimeSpan timeout, CancellationToken ct) { WingetRuns++; if (WingetInstalls) Installed = true; return Task.FromResult(WingetCode); }
        public override void StartApp() { Starts++; if (StartMakesServerUp) ollama.Up = true; }
    }

    private OllamaInstaller Build(FakeOllama o, OllamaShell s, List<string> selected, string? saved) =>
        new(o, s, _ => Task.CompletedTask, id => { selected.Add(id); return true; }, () => saved, _host.Services.GetRequiredService<SseHub>(),
            NullLogger<OllamaInstaller>.Instance, _host.Services.GetRequiredService<IHostApplicationLifetime>())
        { Poll = TimeSpan.FromMilliseconds(5), StartTimeout = TimeSpan.FromMilliseconds(200) };

    private (OllamaInstaller I, FakeOllama O, FakeShell S, List<string> Selected) Make(string? saved = null)
    {
        var o = new FakeOllama();
        var s = new FakeShell(o);
        var selected = new List<string>();
        return (Build(o, s, selected, saved), o, s, selected);
    }

    [Fact]
    public async Task FreshPc_InstallsStartsPullsAndSelectsTheModel()
    {
        var (i, o, s, selected) = Make();
        Assert.True(i.Start());
        await i.WaitAsync();
        Assert.Equal(OllamaInstallPhase.Done, i.State.Phase);
        Assert.Equal(1, s.WingetRuns);
        Assert.Equal(1, s.Starts);
        Assert.Equal(1, o.Pulls);
        Assert.Equal(new[] { "ollama:" + OllamaInstaller.Model }, selected);
    }

    [Fact]
    public async Task EverythingAlreadyThere_SkipsEveryStep()
    {
        var (i, o, s, selected) = Make();
        o.Up = true; o.HasModel = true; s.Installed = true;
        i.Start(); await i.WaitAsync();
        Assert.Equal(OllamaInstallPhase.Done, i.State.Phase);
        Assert.Equal(0, s.WingetRuns);
        Assert.Equal(0, s.Starts);
        Assert.Equal(0, o.Pulls);
        Assert.Single(selected);
    }

    [Fact]
    public async Task InstalledButNotRunning_StartsTheAppWithoutWinget()
    {
        var (i, _, s, _) = Make();
        s.Installed = true;
        i.Start(); await i.WaitAsync();
        Assert.Equal(0, s.WingetRuns);
        Assert.Equal(1, s.Starts);
        Assert.Equal(OllamaInstallPhase.Done, i.State.Phase);
    }

    [Fact]
    public async Task NoWinget_FailsWithAGuide_AndInstallsNothing()
    {
        var (i, _, s, _) = Make();
        s.Winget = false;
        i.Start(); await i.WaitAsync();
        Assert.Equal(OllamaInstallPhase.Failed, i.State.Phase);
        Assert.Contains("winget", i.State.Error);
        Assert.Equal(0, s.WingetRuns);
    }

    [Fact]
    public async Task WingetFailsAndNothingGotInstalled_Fails()
    {
        var (i, _, s, _) = Make();
        s.WingetCode = 1; s.WingetInstalls = false;
        i.Start(); await i.WaitAsync();
        Assert.Equal(OllamaInstallPhase.Failed, i.State.Phase);
        Assert.Contains("종료 코드 1", i.State.Error);
    }

    [Fact]
    public async Task WingetNonZeroButAppIsThere_IsTreatedAsInstalled()
    {
        var (i, _, s, _) = Make();
        s.WingetCode = unchecked((int)0x8A150101);   // "이미 설치됨" 류의 0이 아닌 코드
        i.Start(); await i.WaitAsync();
        Assert.Equal(OllamaInstallPhase.Done, i.State.Phase);
    }

    [Fact]
    public async Task ServerNeverAnswers_FailsWithAPortHint()
    {
        var (i, _, s, _) = Make();
        s.StartMakesServerUp = false;
        i.Start(); await i.WaitAsync();
        Assert.Equal(OllamaInstallPhase.Failed, i.State.Phase);
        Assert.Contains("11434", i.State.Error);
    }

    [Fact]
    public async Task PullFails_ReportsTheReason_AndRetryDoesNotReinstall()
    {
        var (i, o, s, selected) = Make();
        o.PullFails = true;
        i.Start(); await i.WaitAsync();
        Assert.Equal(OllamaInstallPhase.Failed, i.State.Phase);
        Assert.Contains("디스크", i.State.Error);
        Assert.Empty(selected);

        o.PullFails = false;
        Assert.True(i.Start());
        await i.WaitAsync();
        Assert.Equal(OllamaInstallPhase.Done, i.State.Phase);
        Assert.Equal(1, s.WingetRuns);   // 다시 시도해도 이미 깔린 Ollama는 또 깔지 않는다
    }

    [Theory]
    [InlineData("cli:agy")]
    [InlineData("ollama:qwen3.5:4b")]
    public async Task UserAlreadyChoseAnEngine_IsNeverOverwritten(string saved)
    {
        var (i, o, s, selected) = Make(saved);
        o.Up = true; o.HasModel = true; s.Installed = true;
        i.Start(); await i.WaitAsync();
        Assert.Equal(OllamaInstallPhase.Done, i.State.Phase);
        Assert.Empty(selected);
    }

    [Fact]
    public async Task BuiltInGuideSaved_IsReplacedByTheNewModel()
    {
        var (i, o, s, selected) = Make("builtin:guide");
        o.Up = true; o.HasModel = true; s.Installed = true;
        i.Start(); await i.WaitAsync();
        Assert.Single(selected);
    }

    private sealed class SlowShell(FakeOllama o, Task gate) : FakeShell(o)
    {
        public override Task<int> RunWingetAsync(TimeSpan t, CancellationToken ct) => gate.ContinueWith(_ => { Installed = true; return 0; });
    }

    [Fact]
    public async Task SecondStartWhileRunning_IsRefused()
    {
        var o = new FakeOllama();
        var gate = new TaskCompletionSource();
        var i = Build(o, new SlowShell(o, gate.Task), new List<string>(), null);
        Assert.True(i.Start());
        Assert.False(i.Start());
        gate.SetResult();
        await i.WaitAsync();
        Assert.Equal(OllamaInstallPhase.Done, i.State.Phase);
    }
}
