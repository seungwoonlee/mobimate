using System.Net.Http.Json;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Hosting.Internal;
using Microsoft.Extensions.Logging.Abstractions;
using MobiMate.Web.Hosting;
using MobiMate.Web.Infrastructure;
using MobiMate.Web.Services;

namespace MobiMate.Web.Tests;

/// <summary>던전에서 만난 사람 기억과 입장 경고 (FR-DT-37, 2027-01-02 승운)</summary>
public class EncounterWatchTests : IDisposable
{
    private static readonly DateTimeOffset T0 = new(2027, 1, 2, 12, 0, 0, TimeSpan.Zero);
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "mm-enc-" + Guid.NewGuid().ToString("N"));
    private readonly RudeStore _rude;
    private readonly AutoHistoryStore _history;
    private readonly EncounterWatch _watch;

    public EncounterWatchTests()
    {
        Directory.CreateDirectory(_dir);
        _rude = new RudeStore(_dir);
        _history = new AutoHistoryStore(_dir);
        var hub = new SseHub(null!, new MobiMateOptions(), new ApplicationLifetime(NullLogger<ApplicationLifetime>.Instance), NullLogger<SseHub>.Instance);
        _watch = new EncounterWatch(_rude, _history, hub, NullLogger<EncounterWatch>.Instance);
    }
    public void Dispose() => Directory.Delete(_dir, true);

    private static NearPcItem Pc(string job, string title, long living = 20000, long attract = 30000) =>
        new("아이라", title, 5, 100, job, 90000, false, true, false, false, LivingScore: living, AttractivenessScore: attract);

    [Fact]
    public void MeetingAMarkedPerson_WarnsOnce_WithTheMemo()
    {
        _rude.Add("아이라", 20000, 30000, "전사", "냉혈", "보스 앞 탈주");
        var party = new[] { Pc("전사", "냉혈"), Pc("궁수", "별", 50000, 60000) };
        var msg = Assert.Single(_watch.Observe(T0, party));
        Assert.Contains("비매너", msg);
        Assert.Contains("전사", msg);
        Assert.Contains("보스 앞 탈주", msg);
        for (var s = 1; s < 90; s++) Assert.Empty(_watch.Observe(T0.AddSeconds(s), party));
    }

    [Fact]
    public void MeetingSomeoneWithAutoHistory_Warns_ButNotWhenTwoPeopleLookTheSame()
    {
        _history.Mark("아이라", "전사", "냉혈");
        Assert.Empty(_watch.Observe(T0, new[] { Pc("전사", "냉혈"), Pc("전사", "냉혈", 50000, 60000) }));
        Assert.Contains("오토 이력", Assert.Single(_watch.Observe(T0.AddMinutes(10), new[] { Pc("전사", "냉혈") })));
    }

    [Fact]
    public void ScoresThatLoadLate_StillWarn()
    {
        _rude.Add("아이라", 20000, 30000, "전사", "냉혈", "");
        Assert.Empty(_watch.Observe(T0, new[] { Pc("전사", "냉혈", 0, 0) }));
        Assert.Single(_watch.Observe(T0.AddSeconds(2), new[] { Pc("전사", "냉혈") }));
    }

    [Fact]
    public void MarkingSomeoneDuringTheRun_DoesNotWarnAboutThem_ButTheNextRunDoes()
    {
        var party = new[] { Pc("전사", "냉혈") };
        for (var s = 0; s <= 60; s += 4) _watch.Observe(T0.AddSeconds(s), party);
        _rude.Add("아이라", 20000, 30000, "전사", "냉혈", "");
        Assert.Empty(_watch.Observe(T0.AddSeconds(64), party));
        Assert.Single(_watch.Observe(T0.AddMinutes(8), party));
    }

    [Fact]
    public void Recent_KeepsWhoLeftEarly_UntilTheNextRunOrAnHour()
    {
        _watch.Observe(T0, new[] { Pc("전사", "냉혈"), Pc("궁수", "별") });
        var left = new AutoSuspect(WatchedPlayer.KeyOf(Pc("전사", "냉혈")), AutoSuspicionReason.Deserter, TimeSpan.FromSeconds(40), WatchedPlayer.From(Pc("전사", "냉혈")), 1);
        _watch.Observe(T0.AddSeconds(60), new[] { Pc("궁수", "별", 0, 0) }, new[] { left });
        var r = _watch.Recent(T0.AddMinutes(30));
        Assert.Equal(AutoSuspicionReason.Deserter, r.Single(x => x.Pc.JobName == "전사").Left?.Reason);
        var archer = r.Single(x => x.Pc.JobName == "궁수");
        Assert.Null(archer.Left);
        Assert.Equal(20000, archer.Pc.LivingScore);   // 한 번 읽은 값은 0으로 지우지 않는다
        Assert.Empty(_watch.Recent(T0.AddMinutes(62)));
        _watch.Observe(T0.AddMinutes(40), new[] { Pc("힐러", "달") });
        Assert.Equal("힐러", Assert.Single(_watch.Recent(T0.AddMinutes(41))).Pc.JobName);
    }

    /// <summary>일반 던전에 들어갔다 나오면, 이미 흩어진 사람을 주변 탭에서 찜할 수 있다.</summary>
    [Fact]
    public async Task AfterLeavingADungeon_NearbyListsThePeopleMet_AndTheyCanBeMarked()
    {
        var src = new DirectoryInfo(AppContext.BaseDirectory);
        while (!Directory.Exists(Path.Combine(src!.FullName, "tools", "FakeCli", "Samples"))) src = src.Parent;
        var dir = Path.Combine(_dir, "samples");
        Directory.CreateDirectory(dir);
        foreach (var f in Directory.GetFiles(Path.Combine(src.FullName, "tools", "FakeCli", "Samples"), "*.json")) File.Copy(f, Path.Combine(dir, Path.GetFileName(f)));
        void Put(string name, Func<string, string> edit)
        {
            var p = Path.Combine(dir, name + ".json");
            File.WriteAllText(p + ".tmp", edit(File.ReadAllText(p)));
            File.Move(p + ".tmp", p, true);
        }
        void Map(string m) => Put("get_current_environment", s => Regex.Replace(s, @"""GameSpaceDisplayName""\s*:\s*""[^""]*""", $"\"GameSpaceDisplayName\": \"{m}\""));
        void State(string v) => Put("get_activity", s => Regex.Replace(s, @"""State""\s*:\s*""[^""]*""", $"\"State\": \"{v}\""));
        Map("시험 던전 1층"); State("InProgress");
        Environment.SetEnvironmentVariable("FAKECLI_SAMPLES_DIR", dir);
        Environment.SetEnvironmentVariable("MobiMate__QueryCacheTtl", "00:00:00");
        try
        {
            using var host = new TestHost { WatchInterval = "00:00:00.200" };
            var c = await host.LocalAsync();
            var met = Microsoft.Extensions.DependencyInjection.ServiceProviderServiceExtensions.GetRequiredService<EncounterWatch>(host.Services);
            async Task Until(Func<Task<bool>> ok, string what)
            {
                for (var end = DateTime.UtcNow.AddSeconds(15); !await ok(); await Task.Delay(50)) if (DateTime.UtcNow > end) throw new TimeoutException(what);
            }
            await Until(() => Task.FromResult(met.Recent(DateTimeOffset.UtcNow).Count > 0), "던전에서 만난 사람을 기억");
            async Task<List<System.Text.Json.JsonElement>> Recent() => (await TestHost.Data(await c.GetAsync("/api/nearby"))).GetProperty("recent").EnumerateArray().ToList();
            Assert.Empty(await Recent());   // 던전 안에서는 따로 보이지 않는다

            Put("get_near_pcs", _ => "[]"); Map("티르코네일"); State("NotInDungeon");
            await Until(async () => (await Recent()).Count > 0, "나온 뒤 목록");
            var p = (await Recent()).First(x => x.GetProperty("job").GetString() == "대검전사");
            (await c.PostAsJsonAsync("/api/rude", new { realm = p.GetProperty("realm").GetString(), living = p.GetProperty("living").GetInt64(), attract = p.GetProperty("attract").GetInt64(), job = "대검전사", title = p.GetProperty("title").GetString(), memo = "욕설" })).EnsureSuccessStatusCode();
            Assert.Equal("욕설", (await Recent()).First(x => x.GetProperty("job").GetString() == "대검전사").GetProperty("rude").GetProperty("memo").GetString());
        }
        finally
        {
            Environment.SetEnvironmentVariable("FAKECLI_SAMPLES_DIR", null);
            Environment.SetEnvironmentVariable("MobiMate__QueryCacheTtl", null);
        }
    }
}
