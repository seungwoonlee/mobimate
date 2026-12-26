namespace MobiMate.Tests;

/// <summary>
/// 성장 가이드의 레이드·어비스·필드 보스 이번 주 횟수를 믿을 때만 장부에 저장하는 판정.
/// 작은 값은 바로 저장하고, 큰 값은 직접 오르는 것을 봤거나 20초 이어질 때만 저장한다.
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
        _now += TimeSpan.FromMinutes(2);   // 관찰이 이어지는 간격(2분 넘게 끊기면 후보를 다시 센다)
        svc.Evaluate(Main, Obs(Raid(2)));
        _now += TimeSpan.FromMinutes(2);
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
        _now += TimeSpan.FromMinutes(2);
        svc.Evaluate(Main, Obs(Raid(0)));
        _now += TimeSpan.FromMinutes(2);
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

    private static readonly string[] RaidIds = { "raid_crateya", "raid_scars", "raid_cavrak", "raid_airel" };
    private static readonly string[] AbyssIds = { "abyss_abandoned_temple", "abyss_phantom_anchor", "abyss_crimson_cradle" };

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
        var svc = WithGroup("어비스", 3, 0);
        foreach (var d in _catalog.Items.Where(d => d.ClearGroup == "abyss"))   // 시즌3·시즌2 여섯 칸 모두 끝으로 보이되 저장하지는 않는다
        {
            Assert.Equal("done", Cell(svc, d.Id).State);
            Assert.False(Item(d.Id)?.Completed ?? false, d.Id);
        }
    }

    [Fact]
    public void 어비스는_여섯곳중_아무데나_3곳을_하면_나머지도_끝()
    {
        var svc = Start();
        var before = svc.GetBoard(Main).Weekly;
        svc.Set(Main, "abyss_madness_cave", completed: true);
        svc.Set(Main, "abyss_scattered_waterway", completed: true);
        Assert.NotEqual("done", Cell(svc, "abyss_phantom_anchor").State);
        svc.Set(Main, "abyss_abandoned_temple", completed: true);

        Assert.Equal(6, svc.GetAutoStatuses(new[] { Main })[Main].Count(x => x.Category == "abyss" && x.State == "done"));
        var board = svc.GetBoard(Main);
        Assert.Equal(HomeworkCardStatus.PoolDone, board.Cards.Single(c => c.Id == "abyss_phantom_anchor").Status);
        Assert.Equal(new HomeworkProgress(before.Done + 3, before.Total), board.Weekly);

        svc.Set(Main, "abyss_madness_cave", completed: false);   // 하나를 풀면 나머지도 함께 풀린다
        Assert.NotEqual("done", Cell(svc, "abyss_phantom_anchor").State);
        svc.Set(Main, "abyss_madness_cave", completed: true);
        _now += TimeSpan.FromDays(7);                            // 지난주 3곳은 이번 주 할당량이 아니다
        Assert.NotEqual("done", Cell(svc, "abyss_phantom_anchor").State);
    }

    [Fact]
    public void 적정스펙_미달이면_시즌3이_빠지고_시즌2_세곳이_할당량()
    {
        var svc = Start();
        var full = svc.GetBoard(Main).Weekly.Total;
        var low = svc.GetBoard(Main, hidden: d => d.RecommendCutoff == "abyss");
        Assert.Equal(new[] { "abyss_illusory_anchorage", "abyss_madness_cave", "abyss_scattered_waterway" }, low.Cards.Where(c => c.Category == "abyss").Select(c => c.Id));
        Assert.Equal(full, low.Weekly.Total);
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

    // ---- 어비스 지난주 보상 수령(2026-12-21): 가이드는 3/3 끝이라는데 이번 주 미션 카운터는 0 ----

    private static HomeworkObservation AbyssObs(int remaining, int missionCount) =>
        Obs(G("어비스", "Weekly", remaining == 0, remaining, 3)) with
        {
            WeeklyMissions = new List<MissionItem> { new("심연이 나를 부른다", "어비스 1회 토벌", missionCount, 1, missionCount >= 1, false) },
        };

    private void Watch(HomeworkService svc, HomeworkObservation obs, int minutes)
    {
        for (var i = 0; i < minutes * 2; i++) { svc.Evaluate(Main, obs); _now += TimeSpan.FromSeconds(30); }
    }

    [Fact]
    public void 미션이_0이면_가이드의_어비스_끝을_믿지_않음()
    {
        var svc = Start();
        Watch(svc, AbyssObs(0, 0), 5);
        foreach (var id in AbyssIds) { Assert.False(Item(id)?.Completed ?? false, id); Assert.Equal("todo", Cell(svc, id).State); Assert.False(Cell(svc, id).Guess); }
    }

    [Fact]
    public void 이미_잘못_완료된_어비스는_되돌리고_다른캐릭터가_미션을_올려도_다시_믿지_않음()
    {
        var svc = Start();
        svc.Evaluate(Main, Obs(G("어비스", "Weekly", false, 3, 3)));
        _now += TimeSpan.FromSeconds(5);
        svc.Evaluate(Main, Obs(G("어비스", "Weekly", true, 0, 3)));   // 미션 목록 없이 믿어 버린 상태
        Assert.Equal("done", Cell(svc, AbyssIds[0]).State);
        _now += TimeSpan.FromSeconds(5);
        Watch(svc, AbyssObs(0, 0), 2);
        Assert.NotEqual("done", Cell(svc, AbyssIds[0]).State);

        var later = NewService();                                    // 앱을 다시 켜도 기억한다
        _now += TimeSpan.FromHours(1);
        Watch(later, AbyssObs(0, 1), 5);                             // 같은 계정의 다른 캐릭터가 깨서 미션(계정 공유)이 1
        foreach (var id in AbyssIds) { Assert.NotEqual("done", Cell(later, id).State); Assert.False(Cell(later, id).Guess); }
    }

    [Fact]
    public void 미션이_가이드보다_잠깐_늦으면_진짜_클리어는_그대로_인정()
    {
        var svc = Start();
        svc.Evaluate(Main, AbyssObs(3, 0));
        _now += TimeSpan.FromSeconds(20);
        svc.Evaluate(Main, AbyssObs(2, 0));
        _now += TimeSpan.FromSeconds(20);
        svc.Evaluate(Main, AbyssObs(2, 1));
        Assert.Equal(1, Saved("abyss")!.Cleared);
    }

    // ---- 직접 미완료로 바꾸면 게임 합계보다 사용자의 말을 따른다 (승운 2026-12-21) ----

    [Fact]
    public void 직접_미완료로_바꾼_칸은_물음표로_돌아가지_않음()
    {
        var svc = WithGroup("레이드", 4, 2);
        svc.Set(Main, "raid_scars", completed: false);
        Assert.Equal("todo", Cell(svc, "raid_scars").State);
        Assert.False(Cell(svc, "raid_scars").Guess);
        Assert.False(svc.GetBoard(Main).Cards.First(c => c.Id == "raid_scars").Maybe);
        Assert.Equal("?", Cell(svc, "raid_cavrak").GuessLabel);   // 손대지 않은 칸은 그대로
    }

    [Fact]
    public void 게임이_모두_끝이라는데_미완료로_바꾸면_그_주에는_게임_합계를_믿지_않음()
    {
        var svc = WithGroup("어비스", 3, 0);
        svc.Set(Main, AbyssIds[0], completed: false);
        Assert.Equal("todo", Cell(svc, AbyssIds[0]).State);
        Watch(svc, AbyssObs(0, 1), 5);
        Assert.False(Item(AbyssIds[0])!.Completed);
        Assert.Equal("todo", Cell(svc, AbyssIds[0]).State);
    }

    [Fact]
    public void 필드보스도_직접_미완료로_바꾸면_다른_곳으로_돌아가지_않음()
    {
        var svc = WithGroup("필드 보스", 1, 0);
        Assert.Equal("done", svc.GetFieldBossStatuses(new[] { Main })[Main].State);
        foreach (var d in _catalog.Items.Where(d => d.Pool == "field_boss_weekly")) svc.Set(Main, d.Id, completed: false);
        svc.Evaluate(Main, Obs(G("필드 보스", "Weekly", true, 0, 1)));
        Assert.Equal("todo", svc.GetFieldBossStatuses(new[] { Main })[Main].State);
        Assert.Equal(HomeworkCardStatus.Pending, svc.GetBoard(Main).Cards.First(c => c.Id == "fieldboss_peri").Status);
        svc.Set(Main, "fieldboss_aerakan", completed: true);
        Assert.Equal("아에라칸", svc.GetFieldBossStatuses(new[] { Main })[Main].Item);
    }

    // ---- 읽기 경로(작업 3): "?"·확인된 미완료·필드 보스·묶음 요약 ----

    private HomeworkAutoStatus Cell(HomeworkService svc, string id) =>
        svc.GetAutoStatuses(new[] { Main })[Main].First(x => x.Id == id);

    private HomeworkAutoStatus[] Raids(HomeworkService svc) => RaidIds.Select(id => Cell(svc, id)).ToArray();

    [Fact]
    public void 게임1_체크1이면_나머지는_todo()
    {
        var svc = WithGroup("레이드", 4, 3);
        svc.Set(Main, "raid_crateya", completed: true);
        foreach (var c in Raids(svc).Where(c => c.Id != "raid_crateya"))
        {
            Assert.Equal("todo", c.State);
            Assert.False(c.Guess);
            Assert.Contains("1/4", c.GroupNote);
        }
    }

    [Fact]
    public void 게임2_체크1이면_나머지는_물음표()
    {
        var svc = WithGroup("레이드", 4, 2);
        svc.Set(Main, "raid_crateya", completed: true);
        var rest = Raids(svc).Where(c => c.Id != "raid_crateya").ToArray();
        Assert.All(rest, c => { Assert.Equal("unknown", c.State); Assert.True(c.Guess); Assert.Equal("?", c.GuessLabel); });
        svc.Set(Main, "raid_scars", completed: true);
        Assert.All(Raids(svc).Where(c => c.Id is not ("raid_crateya" or "raid_scars")), c => Assert.Equal("todo", c.State));
    }

    [Fact]
    public void 체크가_게임보다_많으면_체크유지_물음표없음()
    {
        var svc = WithGroup("레이드", 4, 3);
        foreach (var id in RaidIds.Take(3)) svc.Set(Main, id, completed: true);
        var cells = Raids(svc);
        Assert.Equal(3, cells.Count(c => c.State == "done"));
        Assert.All(cells.Where(c => c.State != "done"), c => { Assert.Equal("todo", c.State); Assert.False(c.Guess); });
    }

    [Fact]
    public void 가이드_없으면_지금처럼_unknown()
    {
        var svc = Start();
        Assert.All(Raids(svc), c => { Assert.Equal("unknown", c.State); Assert.False(c.Guess); Assert.Null(c.GroupNote); });
    }

    [Fact]
    public void 필드보스_게임끝_체크없음은_done_이름없음()
    {
        var svc = WithGroup("필드 보스", 1, 0);
        var s = svc.GetFieldBossStatuses(new[] { Main })[Main];
        Assert.Equal("done", s.State);
        Assert.Null(s.Item);
    }

    [Fact]
    public void 필드보스_게임아직은_todo()
    {
        var svc = WithGroup("필드 보스", 1, 1);
        var s = svc.GetFieldBossStatuses(new[] { Main })[Main];
        Assert.Equal("todo", s.State);
        Assert.Null(s.Item);
    }

    [Fact]
    public void 필드보스_이PC에서_잡은칸이_있으면_그이름()
    {
        var svc = WithGroup("필드 보스", 1, 0);
        svc.Set(Main, "fieldboss_peri", completed: true);
        var s = svc.GetFieldBossStatuses(new[] { Main })[Main];
        Assert.Equal("done", s.State);
        Assert.Equal(_catalog.Items.First(d => d.Id == "fieldboss_peri").Title, s.Item);
    }

    [Fact]
    public void 지난주_값이면_모두_지금처럼()
    {
        var svc = WithGroup("레이드", 4, 2);
        WithGroup("필드 보스", 1, 0);
        _now += TimeSpan.FromDays(8);   // 다음 주(초기화 지남), 앱은 아무것도 관찰하지 못함
        Assert.All(Raids(svc), c => { Assert.Equal("unknown", c.State); Assert.False(c.Guess); Assert.Null(c.GroupNote); });
        Assert.Equal("unknown", svc.GetFieldBossStatuses(new[] { Main })[Main].State);
        Assert.Empty(svc.GetBoard(Main).Groups!);
    }

    [Fact]
    public void 보드에_묶음요약()
    {
        var svc = WithGroup("레이드", 4, 2);
        svc.Set(Main, "raid_crateya", completed: true);
        var board = svc.GetBoard(Main);
        var g = Assert.Single(board.Groups!);
        Assert.Equal(("raid", 2, 4, 1), (g.Group, g.Cleared, g.Max, g.Unconfirmed));
        Assert.Equal("레이드", g.Title);
        Assert.All(board.Cards.Where(c => c.Id is "raid_scars" or "raid_cavrak" or "raid_airel"), c => Assert.True(c.Maybe));
        Assert.False(board.Cards.First(c => c.Id == "raid_crateya").Maybe);
    }

    [Fact]
    public void 두_서비스가_같은_파일()
    {
        var a = WithGroup("레이드", 4, 2);
        a.Set(Main, "raid_crateya", completed: true);
        var b = NewService();
        Assert.Equal(Raids(a).Select(c => (c.State, c.Guess)), Raids(b).Select(c => (c.State, c.Guess)));
        Assert.Equal(1, b.GetBoard(Main).Groups!.Single().Unconfirmed);
    }

    [Fact]
    public void 웹_JSON에_groups_maybe_guessLabel_groupNote_키()
    {
        var svc = WithGroup("레이드", 4, 2);
        var json = System.Text.Json.JsonSerializer.Serialize(svc.GetBoard(Main), new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web));
        Assert.Contains("\"groups\":[{\"group\":\"raid\"", json);
        Assert.Contains("\"maybe\":true", json);
        var cell = System.Text.Json.JsonSerializer.Serialize(Cell(svc, "raid_scars"), new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web));
        Assert.Contains("\"guessLabel\":\"?\"", cell);
        Assert.Contains("\"groupNote\":", cell);
    }

    [Fact]
    public void 필드보스_게임끝_체크없음이면_보드_필드보스_카드가_PoolDone()
    {
        var svc = WithGroup("필드 보스", 1, 0);
        var board = svc.GetBoard(Main);
        var fb = board.Cards.Where(c => c.Pool == "field_boss_weekly").ToList();
        Assert.NotEmpty(fb);
        Assert.All(fb, c => Assert.Equal(HomeworkCardStatus.PoolDone, c.Status));
        Assert.True(board.Weekly.Done >= 1);
    }

    [Fact]
    public void 게임_4of4가_2of4로_정정되면_이_근거로_된_완료만_풀림()
    {
        var svc = Start();
        svc.Evaluate(Main, Obs(Raid(4)));
        svc.Set(Main, "raid_scars", completed: true);   // 수동 완료
        _now += TimeSpan.FromSeconds(5);
        svc.Evaluate(Main, Obs(Raid(0)));
        Assert.Equal(HomeworkEvaluator.GroupAllDoneEvidence, Item("raid_cavrak")!.Evidence);
        _now += TimeSpan.FromSeconds(5);
        svc.Evaluate(Main, Obs(Raid(2)));
        Assert.Equal(2, Saved()!.Cleared);
        Assert.True(Item("raid_scars")!.Completed);
        foreach (var id in new[] { "raid_cavrak", "raid_airel", "raid_crateya" })
        {
            Assert.False(Item(id)!.Completed, id);
            Assert.Null(Item(id)!.Evidence);
        }
    }

    [Fact]
    public void 관찰이_끊긴_뒤_같은_옛_값은_처음부터_다시_센다()
    {
        var first = Start();
        first.Evaluate(Main, Obs(Raid(4)));   // 저장값 0
        var svc = NewService();               // 직접 본 값이 없는 앱
        _now += TimeSpan.FromSeconds(5);
        svc.Evaluate(Main, Obs(Raid(0)));     // 옛 4/4: 후보
        Assert.Equal(0, Saved()!.Cleared);
        _now += TimeSpan.FromMinutes(61);
        svc.Evaluate(Main, Obs(Raid(0)));     // 끊긴 뒤 첫 관찰: 바로 저장되면 안 된다
        Assert.Equal(0, Saved()!.Cleared);
        _now += TimeSpan.FromSeconds(10);
        svc.Evaluate(Main, Obs(Raid(0)));
        Assert.Equal(0, Saved()!.Cleared);
        _now += TimeSpan.FromMinutes(1);
        svc.Evaluate(Main, Obs(Raid(0)));
        _now += TimeSpan.FromMinutes(1);
        svc.Evaluate(Main, Obs(Raid(0)));
        _now += TimeSpan.FromMinutes(1);
        svc.Evaluate(Main, Obs(Raid(0)));
        Assert.Equal(4, Saved()!.Cleared);
    }

    [Fact]
    public void 후보_뒤_항목이_빠졌다_같은_값이_다시_나오면_저장_안_됨()
    {
        var first = Start();
        first.Evaluate(Main, Obs(Raid(4)));
        var svc = NewService();
        _now += TimeSpan.FromSeconds(5);
        svc.Evaluate(Main, Obs(Raid(0)));     // 후보
        _now += TimeSpan.FromMinutes(1);
        svc.Evaluate(Main, Obs(G("어비스", "Weekly", false, 2, 2)));   // 레이드 항목 빠짐
        _now += TimeSpan.FromMinutes(1);
        svc.Evaluate(Main, Obs(Raid(0)));
        _now += TimeSpan.FromSeconds(10);      // 처음 본 지 20초가 넘었어도 후보는 다시 시작이다
        svc.Evaluate(Main, Obs(Raid(0)));
        Assert.Equal(0, Saved()!.Cleared);
    }
}
