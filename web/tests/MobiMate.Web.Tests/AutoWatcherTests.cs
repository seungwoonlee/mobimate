using Microsoft.Extensions.Hosting.Internal;
using Microsoft.Extensions.Logging.Abstractions;
using MobiMate.Web.Hosting;
using MobiMate.Web.Infrastructure;
using MobiMate.Web.Services;

namespace MobiMate.Web.Tests;

/// <summary>던전 밖에서는 1초 읽기 서비스가 CLI를 부르지 않는다: 약 2초마다 부르던 진입 확인은 게임 끊김 신고로 없앴다(2026-12-30 승운).</summary>
public class AutoWatcherTests
{
    private sealed class RecordingCli : IGameCli
    {
        public readonly List<string> Calls = new();
        public bool IsAvailable => true;
        public string CliPath => "stub";
        public Task<CliResult> RunAsync(CliCommand cmd, CancellationToken ct = default)
        {
            Calls.Add(cmd.Name);
            var output = cmd.Name == "get_near_pcs" ? "[]" : """{"pipe":"connected"}""";
            return Task.FromResult(new CliResult(true, output, null, TimeSpan.Zero, TimeSpan.Zero));
        }
    }

    [Fact]
    public async Task OutsideAnInstance_TicksDoNotCallTheCli_InsideTheyStillDo()
    {
        var cli = new RecordingCli();
        var options = new MobiMateOptions();
        var life = new ApplicationLifetime(NullLogger<ApplicationLifetime>.Instance);
        var hub = new SseHub(null!, options, life, NullLogger<SseHub>.Instance);
        var status = new StatusMonitor(cli, new FakeGameProcess(), hub, options, NullLogger<StatusMonitor>.Instance);
        Assert.Equal(GameConnection.Connected, await status.CheckNowAsync());
        var auto = new AutoWatch();
        var dir = Path.Combine(Path.GetTempPath(), "mm-none-" + Guid.NewGuid().ToString("N"));   // 저장하지 않으므로 만들지 않는다
        var watcher = new AutoWatcher(new GameQueries(cli, new FakeGameProcess(), new QueryCache(), options), status, options, auto, new EncounterWatch(new RudeStore(dir), new AutoHistoryStore(dir), hub, NullLogger<EncounterWatch>.Instance), hub, NullLogger<AutoWatcher>.Instance);
        cli.Calls.Clear();

        var now = DateTimeOffset.UtcNow;
        for (var i = 0; i < 10; i++) await watcher.TickAsync(now.AddSeconds(i), default);
        Assert.Empty(cli.Calls);

        now = now.AddSeconds(10);
        auto.SetInstance(true, now, "레이드");   // 캐릭터 감시(4초)가 알려 준 진입
        await watcher.TickAsync(now.AddSeconds(3), default);
        Assert.Contains("get_near_pcs", cli.Calls);
    }
}
