namespace MobiMate.Tests;

/// <summary>
/// 성장 가이드의 레이드·어비스·필드 보스 이번 주 횟수를 믿을 때만 장부에 저장하는 판정.
/// 작은 값은 바로 저장하고, 큰 값은 직접 오르는 것을 봤거나 3분 이어질 때만 저장한다.
/// </summary>
public class HomeworkGroupTotalsTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "mm-hwgroup-" + Guid.NewGuid().ToString("N"));
    private readonly HomeworkCatalog _catalog = HomeworkCatalog.LoadEmbedded();
    private DateTimeOffset _now = new DateTimeOffset(2026, 11, 12, 20, 0, 0, TimeSpan.FromHours(9)).ToUniversalTime();   // 목요일 저녁
    private const string Main = "아이라_화염술사";

    public HomeworkGroupTotalsTests() => Directory.CreateDirectory(_dir);
    public void Dispose() { try { Directory.Delete(_dir, true); } catch { } }

    private HomeworkService NewService() => new(_catalog, new HomeworkStore(_dir), () => _now);

    private static GrowthGuideItem G(string target, string day, bool done, int? remaining = null, int? max = null) =>
        new(target, day, true, done, remaining, null, max);

    private static GrowthGuideItem Raid(int remaining) => G("레이드", "Weekly", false, remaining, 4);

    private static HomeworkObservation Obs(params GrowthGuideItem[] guide) => new(GrowthGuide: new GrowthGuideResponse(guide.ToList()));

    /// <summary>캐릭터 전환 직후 첫 관찰은 쓰지 않으므로 빈 관찰로 먼저 본다.</summary>
    private HomeworkService Start()
    {
        var svc = NewService();
        svc.Evaluate(Main, new HomeworkObservation());
        _now += TimeSpan.FromSeconds(5);
        return svc;
    }

    private GroupTotal? Saved(string group = "raid")
    {
        var file = new HomeworkStore(_dir).Load();
        return HomeworkGroupTotals.Current(file.Characters.GetValueOrDefault(Main), group, _now);
    }

    [Fact]
    public void LowValue_IsSavedAtOnce()
    {
        var svc = Start();
        svc.Evaluate(Main, Obs(Raid(4)));
        var t = Saved();
        Assert.Equal(0, t!.Cleared);
        Assert.Equal(4, t.Max);
    }

    [Fact]
    public void HighValue_IsSavedOnlyAfterThreeMinutes()
    {
        var first = Start();
        first.Evaluate(Main, Obs(Raid(4)));   // 저장값 0
        var svc = NewService();               // 다시 켠 앱: 직접 본 값이 없다
        _now += TimeSpan.FromSeconds(5);
        svc.Evaluate(Main, Obs(Raid(2)));
        Assert.Equal(0, Saved()!.Cleared);
        _now += TimeSpan.FromMinutes(4);
        svc.Evaluate(Main, Obs(Raid(2)));
        Assert.Equal(2, Saved()!.Cleared);
    }

    [Fact]
    public void RiseSeenDirectly_IsSavedAtOnce()
    {
        var svc = Start();
        svc.Evaluate(Main, Obs(Raid(4)));
        _now += TimeSpan.FromSeconds(5);
        svc.Evaluate(Main, Obs(Raid(3)));
        Assert.Equal(1, Saved()!.Cleared);
    }

    [Fact]
    public void StaleHighValueRightAfterLogin_IsDropped()
    {
        var svc = Start();
        svc.Evaluate(Main, Obs(Raid(0)));     // 지난주 값(4/4)
        Assert.Null(Saved());
        _now += TimeSpan.FromMinutes(1);
        svc.Evaluate(Main, Obs(Raid(4)));     // 실제 값
        Assert.Equal(0, Saved()!.Cleared);
        _now += TimeSpan.FromMinutes(4);
        svc.Evaluate(Main, Obs(Raid(4)));
        Assert.Equal(0, Saved()!.Cleared);
    }

    [Fact]
    public void LastWeeksValue_IsNotCurrent()
    {
        var svc = Start();
        svc.Evaluate(Main, Obs(Raid(4)));
        Assert.NotNull(Saved());
        _now = new DateTimeOffset(2026, 11, 16, 6, 30, 0, TimeSpan.FromHours(9)).ToUniversalTime();   // 다음 월요일 초기화 뒤
        Assert.Null(Saved());
    }

    [Fact]
    public void LastWeeksMemory_DoesNotLetBigValueThroughAtOnce()
    {
        var svc = Start();
        svc.Evaluate(Main, Obs(Raid(4)));
        _now = new DateTimeOffset(2026, 11, 16, 6, 30, 0, TimeSpan.FromHours(9)).ToUniversalTime();
        svc.Evaluate(Main, Obs(Raid(0)));     // 지난주 메모리 값(0)이 있어도 이번 주 큰 값은 바로 믿지 않는다
        Assert.Null(Saved());
        _now += TimeSpan.FromMinutes(4);
        svc.Evaluate(Main, Obs(Raid(0)));
        Assert.Equal(4, Saved()!.Cleared);
    }

    [Fact]
    public void FirstObservationAfterCharacterSwitch_IsIgnored()
    {
        var svc = NewService();
        svc.Evaluate("다른_캐릭터", new HomeworkObservation());
        svc.Evaluate(Main, Obs(Raid(4)));     // 첫 관찰(전환 직후)
        Assert.Null(Saved());
    }

    [Fact]
    public void MissingEntry_KeepsSavedValue_AndDoesNotLock()
    {
        var svc = Start();
        svc.Evaluate(Main, Obs(Raid(4)));
        _now += TimeSpan.FromSeconds(5);
        svc.Evaluate(Main, Obs(G("어비스", "Weekly", false, 2, 2)));   // 레이드 항목이 빠진 가이드(시즌 종료)
        Assert.Equal(0, Saved()!.Cleared);
        var raidDef = _catalog.Items.First(d => d.ClearGroup == "raid");
        var ledger = new HomeworkStore(_dir).Load().Characters[Main];
        Assert.Null(HomeworkEvaluator.GrowthLockHint(raidDef, ledger.GrowthGuide));
    }

    [Fact]
    public void SameValue_AsOfRefreshesOnlyEveryTenMinutes()
    {
        var svc = Start();
        svc.Evaluate(Main, Obs(Raid(4)));
        var asOf = Saved()!.AsOfUtc;
        _now += TimeSpan.FromMinutes(5);
        svc.Evaluate(Main, Obs(Raid(4)));
        Assert.Equal(asOf, Saved()!.AsOfUtc);
        _now += TimeSpan.FromMinutes(6);
        svc.Evaluate(Main, Obs(Raid(4)));
        Assert.True(Saved()!.AsOfUtc > asOf);
    }

    [Fact]
    public void FieldBoss_Done_IsOneOfOne()
    {
        var svc = Start();
        svc.Evaluate(Main, Obs(G("필드 보스", "Weekly", false, 1, 1)));
        _now += TimeSpan.FromSeconds(5);
        svc.Evaluate(Main, Obs(G("필드 보스", "Weekly", true, 0, 1)));
        var t = Saved("fieldBoss")!;
        Assert.Equal(1, t.Cleared);
        Assert.Equal(1, t.Max);
    }

    private HomeworkItemState? Item(string id) =>
        new HomeworkStore(_dir).Load().Characters.GetValueOrDefault(Main)?.Items.GetValueOrDefault(id);

    private static readonly string[] RaidIds = { "raid_scars", "raid_cavrak", "raid_airel", "raid_white_succubus" };
    private static readonly string[] AbyssIds = { "abyss_illusory_anchorage", "abyss_madness_cave", "abyss_scattered_waterway" };

    private HomeworkService WithGroup(string target, int max, int remaining)
    {
        var svc = Start();
        svc.Evaluate(Main, Obs(G(target, "Weekly", false, max, max)));
        _now += TimeSpan.FromSeconds(5);
        svc.Evaluate(Main, Obs(G(target, "Weekly", false, remaining, max)));
        return svc;
    }

    [Fact]
    public void 레이드_4of4면_열린칸_모두_자동완료()
    {
        WithGroup("레이드", 4, 0);
        foreach (var id in RaidIds)
        {
            Assert.True(Item(id)!.Completed, id);
            Assert.Equal(HomeworkEvaluator.GroupAllDoneEvidence, Item(id)!.Evidence);
        }
    }

    [Fact]
    public void 수동_미완료도_이김()
    {
        var svc = Start();
        svc.Evaluate(Main, Obs(Raid(4)));
        svc.Set(Main, "raid_scars", completed: false);
        _now += TimeSpan.FromSeconds(5);
        svc.Evaluate(Main, Obs(Raid(0)));
        Assert.True(Item("raid_scars")!.Completed);
    }

    [Fact]
    public void 닫힌_레이드는_안_건드림()
    {
        WithGroup("레이드", 4, 0);
        Assert.Null(Item("raid_glasgivnen"));
    }

    [Fact]
    public void Max와_열린칸수가_다르면_안함()
    {
        WithGroup("레이드", 5, 0);
        foreach (var id in RaidIds) Assert.False(Item(id)?.Completed ?? false, id);
    }

    [Fact]
    public void 어비스_3of3()
    {
        WithGroup("어비스", 3, 0);
        foreach (var id in AbyssIds) Assert.True(Item(id)!.Completed, id);
    }

    [Fact]
    public void 필드보스는_칸을_완료로_만들지_않음()
    {
        var svc = Start();
        svc.Evaluate(Main, Obs(G("필드 보스", "Weekly", false, 1, 1)));
        _now += TimeSpan.FromSeconds(5);
        svc.Evaluate(Main, Obs(G("필드 보스", "Weekly", true, 0, 1)));
        var items = new HomeworkStore(_dir).Load().Characters[Main].Items;
        foreach (var d in _catalog.Items.Where(d => d.ClearGroup == "fieldBoss"))
            Assert.False(items.GetValueOrDefault(d.Id)?.Completed ?? false, d.Id);
    }
}
