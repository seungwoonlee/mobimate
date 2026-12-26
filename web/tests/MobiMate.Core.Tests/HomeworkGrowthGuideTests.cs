namespace MobiMate.Tests;

/// <summary>
/// 게임 성장 가이드(get_growth_guide, 2026-11-15) 판정: 게임이 직접 주는 완료·남은 횟수는 확정 근거다.
/// 소환의 결계·검은 구멍은 이제 수동이 아니라 게임의 남은 횟수를 그대로 따른다.
/// </summary>
public class HomeworkGrowthGuideTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "mm-hwgrowth-" + Guid.NewGuid().ToString("N"));
    // 은동전·심층 던전은 화면에서 잠시 껐다(active:false, 2026-12-19). 판정 기능은 그대로 두었으니 여기서만 다시 켜서 검증한다.
    private readonly HomeworkCatalog _catalog = HomeworkCatalog.Parse(new StreamReader(typeof(HomeworkCatalog).Assembly.GetManifestResourceStream("MobiMate.Homework.homework_catalog.json")!).ReadToEnd()
        .Replace("\"cardLabel\": \"은동전\", \"active\": false", "\"cardLabel\": \"은동전\"").Replace("\"cardLabel\": \"심층 던전\", \"active\": false", "\"cardLabel\": \"심층 던전\""));
    private DateTimeOffset _now = new DateTimeOffset(2026, 11, 12, 20, 0, 0, TimeSpan.FromHours(9)).ToUniversalTime();   // 목요일 저녁
    private const string Main = "아이라_화염술사";

    public HomeworkGrowthGuideTests() => Directory.CreateDirectory(_dir);
    public void Dispose() { try { Directory.Delete(_dir, true); } catch { } }

    private HomeworkService NewService() => new(_catalog, new HomeworkStore(_dir), () => _now);

    private static GrowthGuideItem G(string target, string day, bool done, int? remaining = null, bool unlocked = true, string? hint = null, int? max = null) =>
        new(target, day, unlocked, done, remaining, hint, max);

    /// <summary>첫 관찰은 "캐릭터를 바꾼 직후"라 가이드를 쓰지 않는다. 한 번 보게 한 뒤 가이드를 넣어 판정한다.</summary>
    private HomeworkService Observe(HomeworkService? svc, params GrowthGuideItem[] guide)
    {
        svc ??= NewService();
        svc.Evaluate(Main, new HomeworkObservation());
        _now += TimeSpan.FromSeconds(5);
        svc.Evaluate(Main, new HomeworkObservation(GrowthGuide: new GrowthGuideResponse(guide.ToList())));
        // 로그인 직후 가이드는 어제 값을 줄 수 있어, 변화를 못 본 "완료"는 3분 이어져야 믿는다: 같은 값이 충분히 이어진 뒤까지 본다
        _now += TimeSpan.FromMinutes(4);
        svc.Evaluate(Main, new HomeworkObservation(GrowthGuide: new GrowthGuideResponse(guide.ToList())));
        return svc;
    }

    /// <summary>같은 가이드를 한 번만 읽는다(안정 대기 없이).</summary>
    private HomeworkService ObserveOnce(params GrowthGuideItem[] guide)
    {
        var svc = NewService();
        svc.Evaluate(Main, new HomeworkObservation());
        _now += TimeSpan.FromSeconds(5);
        svc.Evaluate(Main, new HomeworkObservation(GrowthGuide: new GrowthGuideResponse(guide.ToList())));
        return svc;
    }

    private HomeworkCard Card(HomeworkService s, string id) => s.GetBoard(Main).Cards.Single(c => c.Id == id);
    private HomeworkAutoStatus Auto(HomeworkService s, string id) => s.GetAutoStatuses(new[] { Main })[Main].Single(x => x.Id == id);

    [Fact]
    public void DayDungeon_CompletedByTheGame_IsDone_WithTheGameAsEvidence()
    {
        var svc = Observe(null, G("요일 던전", "Daily", true));
        var card = Card(svc, "daily_day_dungeon");
        Assert.Equal(HomeworkCardStatus.AutoDone, card.Status);
        Assert.Contains("성장 가이드", card.Evidence);
    }

    [Fact]
    public void Vanguard_CompletedByTheGame_IsDone()
    {
        var svc = Observe(null, G("뱅가드 브리치", "Weekly", true, 0));
        Assert.Equal(HomeworkCardStatus.AutoDone, Card(svc, "weekly_vanguard_breach").Status);
    }

    [Fact]
    public void Counter_FollowsTheGamesRemainingCount()
    {
        var svc = Observe(null, G("소환의 결계", "Weekly", false, 4), G("검은 구멍", "Weekly", false, 5));
        Assert.Equal(3, Card(svc, "weekly_barrier_1_7").Count);          // 7 − 4
        Assert.Equal(3, Card(svc, "weekly_black_hole_1_7").Count);       // 8 − 5 (게임이 최대를 안 주면 카탈로그 기본 8)
        Assert.Equal(HomeworkCardStatus.Pending, Card(svc, "weekly_barrier_1_7").Status);
    }

    [Fact]
    public void Counter_ReachingZeroRemaining_Completes()
    {
        var svc = Observe(null, G("소환의 결계", "Weekly", false, 1));
        _now += TimeSpan.FromSeconds(5);
        svc.Evaluate(Main, new HomeworkObservation(GrowthGuide: new GrowthGuideResponse(new() { G("소환의 결계", "Weekly", true, 0) })));
        var card = Card(svc, "weekly_barrier_1_7");
        Assert.Equal(7, card.Count);
        Assert.True(card.Status is HomeworkCardStatus.AutoDone or HomeworkCardStatus.ManualDone);
    }

    [Fact]
    public void Counter_GameValueBeatsAManualCount()
    {
        var svc = NewService();
        svc.Set(Main, "weekly_barrier_1_7", count: 6);   // 손으로 6단계라고 적어 둔 상태
        Observe(svc, G("소환의 결계", "Weekly", false, 5));   // 게임은 2단계까지라고 한다
        Assert.Equal(2, Card(svc, "weekly_barrier_1_7").Count);
    }

    // ── 은동전·마족 공물 (시즌3 OwnedAmount, 2026-12-19) ──

    private static GrowthGuideItem Owned(string target, bool done, int owned) => new(target, "Daily", true, done, OwnedAmount: owned);

    [Fact]
    public void SilverCoin_NotDone_ShowsHowManyMoreToSpend()
    {
        var svc = Observe(null, Owned("던전과 사냥터", false, 43), Owned("심층 던전", false, 11));
        Assert.Equal(("todo", (int?)34), (Auto(svc, "daily_silver_coin").State, Auto(svc, "daily_silver_coin").Remaining));   // 43 → 9까지 34개
        Assert.Equal(("todo", (int?)11), (Auto(svc, "daily_deep_dungeon").State, Auto(svc, "daily_deep_dungeon").Remaining));   // 11 → 0까지
    }

    [Fact]
    public void SilverCoin_SpentDown_IsDone_AndStaysDoneAfterRecharge()
    {
        var svc = Observe(null, Owned("던전과 사냥터", false, 43));
        _now += TimeSpan.FromSeconds(10);
        svc.Evaluate(Main, new HomeworkObservation(GrowthGuide: new GrowthGuideResponse(new() { Owned("던전과 사냥터", true, 9) })));
        Assert.Equal(HomeworkCardStatus.AutoDone, Card(svc, "daily_silver_coin").Status);   // 미완료를 본 뒤 바뀌었으니 바로 믿는다
        _now += TimeSpan.FromMinutes(30);
        svc.Evaluate(Main, new HomeworkObservation(GrowthGuide: new GrowthGuideResponse(new() { Owned("던전과 사냥터", false, 10) })));   // 충전으로 10개
        Assert.Equal(HomeworkCardStatus.AutoDone, Card(svc, "daily_silver_coin").Status);
        Assert.Equal("done", Auto(svc, "daily_silver_coin").State);
    }

    [Fact]
    public void SilverCoin_DoneResetsAtTheDailyReset()
    {
        var svc = Observe(null, Owned("던전과 사냥터", false, 43));
        _now += TimeSpan.FromSeconds(10);
        svc.Evaluate(Main, new HomeworkObservation(GrowthGuide: new GrowthGuideResponse(new() { Owned("던전과 사냥터", true, 5) })));
        _now += TimeSpan.FromHours(11);   // 목요일 20시 → 금요일 07시 (06:00 리셋 지남)
        Assert.NotEqual("done", Auto(svc, "daily_silver_coin").State);
    }

    [Fact]
    public void GuideDone_StillTrustedAfterTheOtherAppRewritesTheFile()
    {
        // 앱이 켜지기 전에 이미 다 쓴 경우: 미완료를 본 적이 없어 "완료가 3분 이어짐"으로만 믿는다.
        // 그 사이 숙제 앱(다른 프로세스)이 공유 파일을 써서 다시 읽어도 이어 본 시간은 잃지 않아야 한다 (2026-12-19 실측).
        var web = NewService();
        web.Evaluate(Main, new HomeworkObservation());
        _now += TimeSpan.FromSeconds(5);
        var done = new HomeworkObservation(GrowthGuide: new GrowthGuideResponse(new() { Owned("던전과 사냥터", true, 1) }));
        web.Evaluate(Main, done);
        _now += TimeSpan.FromMinutes(1);
        System.Threading.Thread.Sleep(20);
        NewService().Set("몰리_힐러", "daily_tower", completed: true);   // 다른 앱이 파일을 쓴다
        _now += TimeSpan.FromMinutes(3);
        web.Evaluate(Main, done);
        Assert.Equal(HomeworkCardStatus.AutoDone, Card(web, "daily_silver_coin").Status);
    }

    [Fact]
    public void SeasonThreeGuide_DailyBlackHoleIsGone()
    {
        Assert.Null(_catalog.Find("daily_black_hole"));
        var svc = Observe(null, G("검은 구멍", "Weekly", false, 5, max: 8));
        Assert.Equal(3, Card(svc, "weekly_black_hole_1_7").Count);
    }

    [Fact]
    public void Counter_GoalFollowsTheGamesMaxCount()
    {
        // 2026-12-17 시즌3: 게임이 최대 횟수(MaxCount)를 준다. 카탈로그 목표(검은 구멍 8)가 아니라 게임 값을 따른다
        var svc = Observe(null, G("검은 구멍", "Weekly", false, 4, max: 10));
        var card = Card(svc, "weekly_black_hole_1_7");
        Assert.Equal(6, card.Count);   // 10 − 4
        Assert.Equal(10, card.Goal);
        var auto = svc.GetAutoStatuses(new[] { Main })[Main].Single(a => a.Id == "weekly_black_hole_1_7");
        Assert.Equal(10, auto.Goal);   // 화면이 단계를 계산할 목표
        Assert.Equal(4, auto.Remaining);
    }

    [Fact]
    public void ManualCount_UsesTheGamesMaxCount()
    {
        var svc = Observe(null, G("검은 구멍", "Weekly", false, 10, max: 10));
        svc.Set(Main, "weekly_black_hole_1_7", count: 9);   // 카탈로그 기본 8이었다면 완료로 잘렸을 값
        var card = Card(svc, "weekly_black_hole_1_7");
        Assert.Equal(9, card.Count);
        Assert.NotEqual(HomeworkCardStatus.ManualDone, card.Status);
        svc.Set(Main, "weekly_black_hole_1_7", count: 10);
        Assert.Equal(HomeworkCardStatus.ManualDone, Card(svc, "weekly_black_hole_1_7").Status);
    }

    [Theory]
    [InlineData(14, 6, "성장 가이드(게임): 6/14", null)]   // 옛 목표로 게임 값에서 계산한 횟수는 뜻이 달라 믿지 않는다
    [InlineData(8, 6, "성장 가이드(게임): 6/8", 6)]       // 지금 목표로 계산한 것은 그대로
    [InlineData(14, 5, null, 5)]                            // 손으로 적은 횟수는 목표가 바뀌어도 횟수 그대로
    [InlineData(14, 11, null, 8)]                           // 목표를 넘으면 목표로 자른다(완료)
    public void StepCountUnder_DistrustsGameCountsMadeUnderAnotherGoal(int savedGoal, int count, string? evidence, int? expected)
    {
        var st = new HomeworkItemState { Goal = savedGoal, Count = count, Evidence = evidence };
        Assert.Equal(expected, HomeworkEvaluator.StepCountUnder(st, 8));
    }

    [Fact]
    public void MaxCount_DoesNotChangeASingleRunItem()
    {
        // 요일 던전은 1/1 — 목표 1인 숙제는 게임 최대 횟수로 바꾸지 않는다
        var def = _catalog.Find("daily_day_dungeon")!;
        Assert.Equal(1, HomeworkEvaluator.GoalOf(def, new[] { G("요일 던전", "Daily", false, 1, max: 1) }));
        var barrier = _catalog.Find("weekly_barrier_1_7")!;
        Assert.Equal(7, HomeworkEvaluator.GoalOf(barrier, null));   // 가이드를 못 읽었으면 카탈로그 값
        Assert.Equal(7, HomeworkEvaluator.GoalOf(barrier, new[] { G("소환의 결계", "Weekly", false, 3, unlocked: false, max: 9) }));   // 잠긴 항목 값은 쓰지 않는다
    }

    [Fact]
    public void FirstDoneRead_RightAfterLogin_IsNotTrustedAtOnce()
    {
        // 2026-11-15 실측: 오늘 처음 접속했는데 가이드가 잠깐 어제의 "요일 던전 완료"를 줬다
        var svc = ObserveOnce(G("요일 던전", "Daily", true));
        Assert.NotEqual(HomeworkCardStatus.AutoDone, Card(svc, "daily_day_dungeon").Status);
    }

    [Fact]
    public void StaleDone_ThenNotDone_NeverBecomesDone()
    {
        var svc = ObserveOnce(G("요일 던전", "Daily", true));
        _now += TimeSpan.FromSeconds(30);
        svc.Evaluate(Main, new HomeworkObservation(GrowthGuide: new GrowthGuideResponse(new() { G("요일 던전", "Daily", false) })));   // 가이드가 오늘 값으로 갱신됨
        _now += TimeSpan.FromMinutes(5);
        svc.Evaluate(Main, new HomeworkObservation(GrowthGuide: new GrowthGuideResponse(new() { G("요일 던전", "Daily", false) })));
        Assert.NotEqual(HomeworkCardStatus.AutoDone, Card(svc, "daily_day_dungeon").Status);
    }

    [Fact]
    public void NotDoneThenDone_IsTrustedImmediately()
    {
        var svc = ObserveOnce(G("요일 던전", "Daily", false));
        _now += TimeSpan.FromSeconds(4);   // 클리어하고 몇 초 뒤 가이드가 갱신된다
        svc.Evaluate(Main, new HomeworkObservation(GrowthGuide: new GrowthGuideResponse(new() { G("요일 던전", "Daily", true) })));
        Assert.Equal(HomeworkCardStatus.AutoDone, Card(svc, "daily_day_dungeon").Status);
    }

    /// <summary>이번 주에 게임이 6/7이라 한 뒤 다른 기기에서 마저 하고 다시 접속 (2026-12-26 실측: 3분을 못 채우고 캐릭터를 바꿔 6/7로 남았다)</summary>
    private HomeworkService ReloginWithBarrierDone(TimeSpan away)
    {
        var svc = ObserveOnce(G("소환의 결계", "Weekly", false, 1, max: 7));
        Assert.Equal(6, Card(svc, "weekly_barrier_1_7").Count);
        svc.Evaluate("아이라_다른직업", new HomeworkObservation());
        _now += away;
        svc.Evaluate(Main, new HomeworkObservation());
        _now += TimeSpan.FromSeconds(5);
        See(svc, Main, G("소환의 결계", "Weekly", true, 0, max: 7));
        Assert.True(Card(svc, "weekly_barrier_1_7").Checking);   // 바로 믿지는 않는다: 이전 캐릭터 값일 수 있다
        _now += TimeSpan.FromSeconds(25);
        See(svc, Main, G("소환의 결계", "Weekly", true, 0, max: 7));
        return svc;
    }

    [Fact]
    public void CounterSeenUnfinishedThisWeek_ThenDoneAtLogin_IsTrustedQuickly()
    {
        var card = Card(ReloginWithBarrierDone(TimeSpan.FromMinutes(30)), "weekly_barrier_1_7");
        Assert.Equal((HomeworkCardStatus.AutoDone, 7, false), (card.Status, card.Count, card.Checking));
    }

    [Fact]
    public void CounterSeenUnfinishedOnlyLastWeek_StillWaitsTheFullConfirm()
    {
        var card = Card(ReloginWithBarrierDone(TimeSpan.FromDays(7)), "weekly_barrier_1_7");
        Assert.NotEqual(HomeworkCardStatus.AutoDone, card.Status);   // 지난주 완료가 남아 보이는 것일 수 있다
        Assert.True(card.Checking);
    }

    [Fact]
    public void GuideOnlyDone_IsWithdrawn_WhenTheGameLaterSaysNotDone()
    {
        var svc = Observe(null, G("요일 던전", "Daily", true));
        Assert.Equal(HomeworkCardStatus.AutoDone, Card(svc, "daily_day_dungeon").Status);
        _now += TimeSpan.FromSeconds(5);
        svc.Evaluate(Main, new HomeworkObservation(GrowthGuide: new GrowthGuideResponse(new() { G("요일 던전", "Daily", false, 1) })));
        Assert.NotEqual(HomeworkCardStatus.AutoDone, Card(svc, "daily_day_dungeon").Status);
    }

    [Fact]
    public void LockedContent_IsIgnored()
    {
        var svc = Observe(null, G("소환의 결계", "Weekly", false, 7, unlocked: false, hint: "레벨 30부터"));
        Assert.Equal(0, Card(svc, "weekly_barrier_1_7").Count);
    }

    [Fact]
    public void WithoutAGuide_NothingChanges()
    {
        var svc = NewService();
        svc.Set(Main, "weekly_barrier_1_7", count: 3);
        svc.Evaluate(Main, new HomeworkObservation());
        svc.Evaluate(Main, new HomeworkObservation(GrowthGuide: null));   // 가이드를 못 읽었다
        Assert.Equal(3, Card(svc, "weekly_barrier_1_7").Count);
    }

    [Fact]
    public void RightAfterACharacterSwitch_TheGuideIsNotUsed()
    {
        var svc = NewService();
        svc.Evaluate("아이라_다른직업", new HomeworkObservation());
        svc.Evaluate(Main, new HomeworkObservation(GrowthGuide: new GrowthGuideResponse(new() { G("요일 던전", "Daily", true) })));   // 캐릭터를 바꾼 직후의 값은 이전 캐릭터 것일 수 있다
        Assert.NotEqual(HomeworkCardStatus.AutoDone, Card(svc, "daily_day_dungeon").Status);
    }

    // ── 잠금 안내 (2026-11-15, 몰리 힐러 Lv.69 실측): 게임이 UnlockHint로 조건을 알려 준다 ──

    [Fact]
    public void LockedContent_ShowsTheGamesOwnHint()
    {
        var svc = Observe(null,
            G("어비스", "Weekly", false, null, unlocked: false, hint: "85레벨에 사용할 수 있습니다."),
            G("레이드", "Weekly", false, null, unlocked: false, hint: "'저 바다를 향하여' 퀘스트 완료 후 사용할 수 있습니다."));
        Assert.Equal("85레벨에 사용할 수 있습니다.", Auto(svc, "abyss_phantom_anchor").Locked);
        Assert.Equal("85레벨에 사용할 수 있습니다.", Auto(svc, "abyss_abandoned_temple").Locked);
        Assert.Equal("'저 바다를 향하여' 퀘스트 완료 후 사용할 수 있습니다.", Auto(svc, "raid_cavrak").Locked);
    }

    [Fact]
    public void UnlockedContent_IsNotLocked()
    {
        var svc = Observe(null, G("어비스", "Weekly", false, 3), G("레이드", "Weekly", false, 4));
        Assert.Null(Auto(svc, "abyss_phantom_anchor").Locked);
        Assert.Null(Auto(svc, "raid_airel").Locked);
    }

    [Fact]
    public void Vanguard_MissingFromTheGuide_MeansNotOpenYet()
    {
        var svc = Observe(null, G("어비스", "Weekly", false, 3));   // 뱅가드 항목이 목록에 없다
        Assert.Equal("아직 열리지 않았어요", Auto(svc, "weekly_vanguard_breach").Locked);
    }

    [Fact]
    public void Vanguard_PresentInTheGuide_IsNotLocked()
    {
        var svc = Observe(null, G("뱅가드 브리치", "Weekly", false, 1));
        Assert.Null(Auto(svc, "weekly_vanguard_breach").Locked);
    }

    [Fact]
    public void NeverReadTheGuide_NothingIsLocked()
    {
        var svc = NewService();
        svc.Evaluate(Main, new HomeworkObservation());
        Assert.Null(Auto(svc, "weekly_vanguard_breach").Locked);   // 모르는 것은 잠겼다고 하지 않는다
        Assert.Null(Auto(svc, "abyss_phantom_anchor").Locked);
    }

    [Fact]
    public void LocksAreRememberedPerCharacter_EvenWhileWatchingAnother()
    {
        var svc = NewService();
        svc.Evaluate("몰리_힐러", new HomeworkObservation());
        _now += TimeSpan.FromSeconds(5);
        svc.Evaluate("몰리_힐러", new HomeworkObservation(GrowthGuide: new GrowthGuideResponse(new() { G("어비스", "Weekly", false, null, unlocked: false, hint: "85레벨에 사용할 수 있습니다.") })));
        _now += TimeSpan.FromSeconds(5);
        svc.Evaluate(Main, new HomeworkObservation());   // 다른 캐릭터로 바뀜
        Assert.Equal("85레벨에 사용할 수 있습니다.", svc.GetAutoStatuses(new[] { "몰리_힐러" })["몰리_힐러"].Single(x => x.Id == "abyss_phantom_anchor").Locked);
    }

    [Fact]
    public void Catalog_LinksTheGrowthGuideEntries()
    {
        string? Of(string id) => _catalog.Items.Single(i => i.Id == id).GrowthTarget + "|" + _catalog.Items.Single(i => i.Id == id).GrowthDay;
        Assert.Equal("요일 던전|Daily", Of("daily_day_dungeon"));
        Assert.Equal("던전과 사냥터|Daily", Of("daily_silver_coin"));
        Assert.Equal("심층 던전|Daily", Of("daily_deep_dungeon"));
        Assert.Equal("소환의 결계|Weekly", Of("weekly_barrier_1_7"));
        Assert.Equal("검은 구멍|Weekly", Of("weekly_black_hole_1_7"));
        Assert.Equal("뱅가드 브리치|Weekly", Of("weekly_vanguard_breach"));
    }

    // ── 완료 확인 중 (접속 직후 3분, 2026-12-24) ──

    private HomeworkChange? See(HomeworkService svc, string who, params GrowthGuideItem[] guide) =>
        svc.Evaluate(who, new HomeworkObservation(GrowthGuide: new GrowthGuideResponse(guide.ToList())));

    [Fact]
    public void DoneRightAfterLogin_ShowsChecking_UntilItIsTrusted()
    {
        var done = new[] { G("요일 던전", "Daily", true, 0, max: 1), G("검은 구멍", "Weekly", true, 0, max: 8), G("필드 보스", "Weekly", true, 0, max: 1) };
        var svc = NewService();
        svc.Evaluate(Main, new HomeworkObservation());
        _now += TimeSpan.FromSeconds(5);
        var change = See(svc, Main, done);

        Assert.Contains("weekly_black_hole_1_7", change!.Ids);   // 화면이 바로 새로 읽도록 알린다
        foreach (var id in new[] { "daily_day_dungeon", "weekly_black_hole_1_7" })
        {
            Assert.True(Card(svc, id).Checking);
            Assert.True(Auto(svc, id).Checking);
            Assert.NotEqual("done", Auto(svc, id).State);        // 3분 규칙은 그대로다
        }
        Assert.True(svc.GetFieldBossStatuses(new[] { Main })[Main].Checking);
        _now += TimeSpan.FromSeconds(5);
        Assert.Null(See(svc, Main, done));                       // 확인하는 동안 매번 알리지는 않는다

        for (var i = 0; i < 19; i++) { _now += TimeSpan.FromSeconds(10); See(svc, Main, done); }   // 필드 보스 합계는 끊김 없이 읽어야 확인된다
        Assert.Equal("done", Auto(svc, "weekly_black_hole_1_7").State);
        Assert.False(Auto(svc, "weekly_black_hole_1_7").Checking);
        Assert.False(Card(svc, "daily_day_dungeon").Checking);
        Assert.Equal(("done", false), (svc.GetFieldBossStatuses(new[] { Main })[Main].State, svc.GetFieldBossStatuses(new[] { Main })[Main].Checking));
    }

    [Fact]
    public void Checking_EndsWhenTheGameSaysNotDone_OrTheCharacterLeaves_OrTheGameIsGone()
    {
        var svc = ObserveOnce(G("요일 던전", "Daily", true));
        Assert.True(Auto(svc, "daily_day_dungeon").Checking);
        _now += TimeSpan.FromSeconds(5);
        Assert.Contains("daily_day_dungeon", See(svc, Main, G("요일 던전", "Daily", false))!.Ids);
        Assert.False(Auto(svc, "daily_day_dungeon").Checking);

        svc.Evaluate("몰리_힐러", new HomeworkObservation());
        _now += TimeSpan.FromSeconds(5);
        See(svc, "몰리_힐러", G("요일 던전", "Daily", true));
        bool Healer() => svc.GetAutoStatuses(new[] { "몰리_힐러" })["몰리_힐러"].Single(x => x.Id == "daily_day_dungeon").Checking;
        Assert.True(Healer());
        var start = _now;
        _now += TimeSpan.FromMinutes(5);   // 게임이 꺼져 더 못 읽음
        Assert.False(Healer());
        _now = start + TimeSpan.FromSeconds(5);
        svc.Evaluate(Main, new HomeworkObservation());   // 다른 캐릭터로 바꿈
        Assert.False(Healer());
    }
}
