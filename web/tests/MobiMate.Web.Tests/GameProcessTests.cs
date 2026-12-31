using Microsoft.Extensions.Hosting.Internal;
using Microsoft.Extensions.Logging.Abstractions;
using MobiMate.Web.Hosting;
using MobiMate.Web.Infrastructure;
using MobiMate.Web.Services;

namespace MobiMate.Web.Tests;

public sealed class FakeGameProcess : IGameProcess
{
    public bool? Running { get; set; } = true;
    public bool? IsRunning() => Running;
}

/// <summary>게임 프로세스 유무로 CLI 호출을 멈추고 켜짐을 알린다 (FR-CN-05)</summary>
public class GameProcessTests
{
    private const string Up = """{"pipe":"connected"}""";
    private const string Down = """{"pipe":"disconnected","reason":"game_off","message":"off"}""";

    private sealed class StubCli : IGameCli
    {
        public int Calls;
        public string Output = Up;
        public bool IsAvailable { get; set; } = true;
        public string CliPath => "stub";
        public Task<CliResult> RunAsync(CliCommand cmd, CancellationToken ct = default)
        {
            Calls++;
            return Task.FromResult(new CliResult(true, Output, null, TimeSpan.Zero, TimeSpan.Zero));
        }
    }

    private readonly StubCli _cli = new();
    private readonly FakeGameProcess _game = new();
    private DateTimeOffset _now = DateTimeOffset.UtcNow;
    private int _started;

    private StatusMonitor Make()
    {
        var options = new MobiMateOptions();
        var hub = new SseHub(null!, options, new ApplicationLifetime(NullLogger<ApplicationLifetime>.Instance), NullLogger<SseHub>.Instance);
        var m = new StatusMonitor(_cli, _game, hub, options, NullLogger<StatusMonitor>.Instance);
        m.GameStarted += () => _started++;
        return m;
    }

    private async Task Run(StatusMonitor m, int seconds)
    {
        for (var i = 0; i < seconds; i += 2) { await m.TickAsync(_now, default); _now = _now.AddSeconds(2); }
    }

    [Fact]
    public async Task WithoutTheGame_TheCliIsNeverCalled()
    {
        _game.Running = false;
        var m = Make();
        await Run(m, 60);
        Assert.Equal(GameConnection.Disconnected, m.State);
        Assert.Equal(GameConnection.Disconnected, await m.CheckNowAsync());   // 설정 화면에서 부르는 확인도 같다
        Assert.Equal(0, _cli.Calls);
        Assert.Equal(0, _started);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    [InlineData(null)]
    public async Task AMissingCli_IsReported_WhetherTheGameRunsOrNot(bool? running)
    {
        _cli.IsAvailable = false;
        _game.Running = running;
        Assert.Equal(GameConnection.CliMissing, await Make().CheckNowAsync());
    }

    [Fact]
    public async Task GameStarted_FiresOncePerLaunch_NotWhenOnlyTheCliReconnects()
    {
        var m = Make();
        await Run(m, 20);
        Assert.Equal(1, _started);   // 앱을 켰을 때 이미 켜져 있던 게임도 한 번

        _cli.Output = Down;
        await Run(m, 20);
        Assert.Equal(GameConnection.Disconnected, m.State);
        _cli.Output = Up;
        await Run(m, 20);
        Assert.Equal(GameConnection.Connected, m.State);
        Assert.Equal(1, _started);

        _game.Running = null;        // 조회가 잠깐 실패해도 꺼졌다고 보지 않는다
        await Run(m, 10);
        _game.Running = true;
        await Run(m, 10);
        Assert.Equal(1, _started);

        _game.Running = false;
        await Run(m, 4);
        Assert.Equal(GameConnection.Disconnected, m.State);
        _game.Running = true;
        await Run(m, 4);
        Assert.Equal(2, _started);
    }

    [Fact]
    public async Task ConnectedGame_IsCheckedEveryTenSeconds()
    {
        await Run(Make(), 60);
        Assert.Equal(6, _cli.Calls);
    }

    [Fact]
    public async Task AGameThatNeverConnects_IsCheckedOftenForAMinute_ThenEveryTenSeconds()
    {
        _cli.Output = Down;
        var m = Make();
        await Run(m, 60);
        Assert.Equal(30, _cli.Calls);
        _cli.Calls = 0;
        await Run(m, 60);
        Assert.InRange(_cli.Calls, 5, 6);
    }

    [Fact]
    public async Task AnUnknownProcessState_FallsBackToTheCli()
    {
        _game.Running = null;
        var m = Make();
        await Run(m, 60);
        Assert.Equal(GameConnection.Connected, m.State);
        Assert.Equal(6, _cli.Calls);
    }

    [Theory]
    [InlineData(false, 0)]
    [InlineData(true, 1)]
    [InlineData(null, 1)]
    public async Task ScreenQueries_CallTheCliOnlyWhileTheGameMayBeRunning(bool? running, int calls)
    {
        _game.Running = running;
        _cli.Output = "[]";
        var q = new GameQueries(_cli, _game, new QueryCache(), new MobiMateOptions());
        Assert.Equal(calls == 1, (await q.Get<List<NearPcItem>>("get_near_pcs")).Ok);
        Assert.Equal(calls, _cli.Calls);
    }

    [Fact]
    public void TheRealProbe_AnswersUnlessTurnedOff()
    {
        Assert.NotNull(new GameProcess(new MobiMateOptions(), NullLogger<GameProcess>.Instance).IsRunning());
        Assert.Null(new GameProcess(new MobiMateOptions { GameProcessCheck = false }, NullLogger<GameProcess>.Instance).IsRunning());
    }
}
