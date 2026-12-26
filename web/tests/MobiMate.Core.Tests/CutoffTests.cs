namespace MobiMate.Tests;

/// <summary>TST-11 컷오프 판정: WPF판 v1.2.0 DungeonCutoffTests 사례 + 웹판 규칙(정수 달성률, 카탈로그 검증·덮어쓰기).</summary>
public class CutoffTests
{
    private static readonly CutoffCatalog Catalog = CutoffCatalog.Load();

    /// <summary>판정 규칙 시험용: 난이도가 8단계였던 시즌2 어비스</summary>
    private static readonly CutoffContent Season2Abyss = new("abyss", "어비스", "abyss", new CutoffTier[]
    {
        new("입문", 50000, 56000, 64500, 0, 1000), new("어려움", 63000, 66000, 75000, 1000, 1600),
        new("매우 어려움", 76000, 80000, 92000, 2200, 2700), new("매우 어려움 2", 82500, 87000, 100000, 2500, 3000),
        new("지옥 1", 87500, 92000, 105000, 3500, 4400), new("지옥 2", 95000, 100000, 115000, 6000, 6600),
        new("지옥 3", 102500, 108000, 124000, 7200, 7800), new("지옥 4", 110000, 116000, 133500, 8500, 9000),
    });

    private static CutoffResult Eval(string id, long combat, long mdef) =>
        CutoffEvaluator.Evaluate(id == "abyss" ? Season2Abyss : Catalog.Contents.Single(c => c.Id == id), combat, mdef);

    [Fact]
    public void Catalog_HasMeasuredStructure_AndNoWarnings()
    {
        Assert.Empty(Catalog.Warnings);
        Assert.Equal(new[] { "abyss", "abyss_s2", "airel", "scars", "cavrak", "vanguard_breach", "crateya" }, Catalog.Contents.Select(c => c.Id));
        Assert.Equal(new[] { new CutoffTier("입문", 88000, 93000, 106500, 1500, 2500), new CutoffTier("어려움", 105000, 111000, 127000, 2200, 3200) }, Catalog.Contents[0].Tiers);   // 시즌3 어비스 (공식 노트 2026-12-17)
        Assert.Equal(Season2Abyss.Tiers.Take(4), Catalog.Contents[1].Tiers);   // 시즌2 어비스: 지금은 네 단계만 열려 있다 (인게임 화면 2026-12-26)
        Assert.Equal(new CutoffTier("매우 어려움", 79000, 83000, 95500, 3000, 3500), Catalog.Contents[2].Tiers[1]);   // 에이렐 (인게임 화면 2026-12-26)
        Assert.Equal(new CutoffTier("매우 어려움", 109000, 115000, 126500, 3900, 4400), Catalog.Contents[4].Tiers[2]);   // 카브락 (인게임 화면 2026-12-26)
        Assert.Equal(new CutoffTier("매우 어려움", 104500, 110000, 126500, 3400, 4000), Catalog.Contents[3].Tiers.Single());   // 적월의 스카스 (승운 실측 2026-11-07)
        Assert.Equal(new CutoffTier("입문", 85500, 90000, 103500, 2000, 3000), Catalog.Contents[6].Tiers[0]);   // 크라테야 (공식 노트 2026-12-17)
        Assert.Equal(new CutoffTier("어려움", 112000, 118000, 135500, 2900, 3900), Catalog.Contents[6].Tiers[1]);
        Assert.Equal(3100, Catalog.Contents[4].Tiers[1].MinMdef);
        Assert.Equal(new CutoffTier("일반", 30000, 42900, 49300, 0, 0), Catalog.Contents[5].Tiers.Single());   // 뱅가드 브리치 여신의 뜰 (승운 실측 2026-11-10): 마도저항 제한 없음
    }

    [Theory]
    [InlineData(102832, 4736, 87500, 3500, true)]
    [InlineData(80000, 4736, 87500, 3500, false)]
    [InlineData(102832, 3000, 87500, 3500, false)]
    [InlineData(102832, 4736, 95000, 6000, false)]
    public void CanEnter_RequiresBothCombatAndMdef(long combat, long mdef, long reqCombat, long reqMdef, bool expected)
    {
        var tier = new CutoffTier("테스트", reqCombat, reqCombat + 5000, reqCombat + 15000, reqMdef, reqMdef + 1000);
        Assert.Equal(expected, tier.CanEnter(combat, mdef));
    }

    [Fact]
    public void MeasuredCharacter_102832_4736_MatchesWpfResults()
    {
        var abyss = Eval("abyss", 102832, 4736);
        Assert.Equal("지옥 1", abyss.MaxEntryTier);
        Assert.Equal("지옥 1", abyss.RecommendedTier);
        Assert.Equal(CutoffStatus.Near, abyss.Status);
        Assert.Equal(97, abyss.OverwhelmPct);
        Assert.Equal(2168, abyss.CombatToOverwhelm);
        Assert.Equal(new CutoffNext("지옥 2", 668, 1864, false), abyss.Next);

        var airel = Eval("airel", 102832, 4736);
        Assert.Equal("매우 어려움", airel.MaxEntryTier);
        Assert.Equal(CutoffStatus.Overwhelm, airel.Status);
        Assert.Equal(100, airel.OverwhelmPct);
        Assert.Equal(0, airel.CombatToOverwhelm);
        Assert.True(airel.Next!.Top);

        var cavrak = Eval("cavrak", 102832, 4736);
        Assert.Equal("어려움", cavrak.RecommendedTier);
        Assert.Equal(CutoffStatus.Near, cavrak.Status);
        Assert.Equal(94, cavrak.OverwhelmPct);
        Assert.Equal(6168, cavrak.CombatToOverwhelm);
    }

    [Fact]
    public void LowSpec_40000_0_IsLockedWhereEntryNotMet()
    {
        var abyss = Eval("abyss", 40000, 0);
        Assert.Equal(CutoffStatus.Locked, abyss.Status);
        Assert.Null(abyss.MaxEntryTier);
        Assert.Equal("입문", abyss.EntryTier);
        Assert.Equal(new CutoffShort(10000, 0), abyss.EntryShort);

        Assert.Equal("어려움", Eval("airel", 40000, 0).EntryTier);
        var cavrak = Eval("cavrak", 40000, 0);
        Assert.Equal(new CutoffShort(25000, 2000), cavrak.EntryShort);
    }

    [Fact]
    public void MdefOneShort_DemotesRecommendation()
    {
        // 지옥 1 압도 마도저항 4,400 → 4,399면 지옥 1 추천 불가, 매우 어려움 2로 강등
        Assert.Equal("지옥 1", Eval("abyss", 102832, 4400).RecommendedTier);
        Assert.Equal("매우 어려움 2", Eval("abyss", 102832, 4399).RecommendedTier);
        // 매우 어려움 2 압도 마도저항 3,000 → 2,999면 매우 어려움으로 한 단계 더 강등
        Assert.Equal("매우 어려움", Eval("abyss", 102832, 2999).RecommendedTier);
    }

    [Fact]
    public void CombatBelowNinetyPct_DemotesRecommendation()
    {
        // 지옥 1 압도 105,000의 90% = 94,500 (권장 92,000보다 큼)
        Assert.Equal("지옥 1", Eval("abyss", 94500, 4400).RecommendedTier);
        Assert.Equal("매우 어려움 2", Eval("abyss", 94499, 4400).RecommendedTier);
    }

    [Fact]
    public void NoQualifyingTier_FallsBackToMdefSafe_ThenMaxEntry()
    {
        // ② 입문 입장·마도저항 압도(1,000)는 되지만 권장 56,000 미달 → 마도저항 압도만 충족한 최고 = 입문, 턱걸이
        var r = Eval("abyss", 55000, 1000);
        Assert.Equal("입문", r.RecommendedTier);
        Assert.Equal(CutoffStatus.Marginal, r.Status);
        Assert.Equal(85, r.OverwhelmPct);
        // ③ 카브락 입문 입장(2,000)은 되지만 압도 마도저항 2,500 미달 → 입장 가능한 최고, 저항 부족 표시
        var m = Eval("cavrak", 91000, 2400);
        Assert.Equal("입문", m.MaxEntryTier);
        Assert.Equal("입문", m.RecommendedTier);
        Assert.Equal(CutoffStatus.Marginal, m.Status);
        Assert.Equal(100, m.MdefShort);
    }

    [Fact]
    public void Pct_IsCappedAt99_AndUsesExactIntegerDivision()
    {
        Assert.Equal(99, Eval("abyss", 104999, 4400).OverwhelmPct);   // 99.999% → 99, 압도 아님
        Assert.Equal(CutoffStatus.Overwhelm, Eval("abyss", 105000, 4400).Status);
        // 42,750 / 75,000 = 57% (WPF판은 실수 계산으로 56%)
        var t = new CutoffTier("t", 0, 0, 75000, 0, 0);
        var r = CutoffEvaluator.Evaluate(new CutoffContent("x", "x", "", new[] { t }), 42750, 0);
        Assert.Equal(57, r.OverwhelmPct);
    }

    [Fact]
    public void NextTier_ReadyNow_WhenBothMet()
    {
        var c = new CutoffContent("x", "x", "", new[]
        {
            new CutoffTier("a", 0, 10, 100, 0, 0),
            new CutoffTier("b", 1000, 2000, 3000, 0, 50),
        });
        // a 추천 조건은 충족하지만 b는 입장 불가(1,000 미만)
        var r = CutoffEvaluator.Evaluate(c, 999, 60);
        Assert.Equal("a", r.RecommendedTier);
        Assert.Equal(new CutoffNext("b", 1701, 0, false), r.Next);   // max(권장 2,000, 90% 2,700) - 999
        Assert.False(r.Next!.ReadyNow);
    }

    [Theory]
    [InlineData(0, 0, 0, "압도 전투력은 0보다")]
    [InlineData(100, 50, 200, "입장 ≤ 권장 ≤ 압도")]
    public void Validate_RejectsBadTiers(long min, long rec, long over, string reason)
    {
        var c = new CutoffContent("x", "x", "", new[] { new CutoffTier("t", min, rec, over, 0, 0) });
        Assert.Contains(reason, CutoffCatalog.Validate(c));
    }

    [Fact]
    public void Validate_RejectsUnorderedTiers_AndMdefAboveOverwhelm()
    {
        Assert.NotNull(CutoffCatalog.Validate(new CutoffContent("x", "x", "", new[] { new CutoffTier("a", 100, 100, 200, 0, 0), new CutoffTier("b", 50, 60, 70, 0, 0) })));
        Assert.NotNull(CutoffCatalog.Validate(new CutoffContent("x", "x", "", new[] { new CutoffTier("a", 0, 0, 10, 500, 400) })));
    }

    [Fact]
    public void GameStateCache_ClearPerCharacter_DropsCurrenciesAndMissions()
    {
        var s = new GameStateCache();
        s.UpdateCurrencies(new[] { new CurrencyItem("골드", 1) });
        s.UpdateDailyMissions(new[] { new MissionItem("m", "", 1, 1, true, true) });
        s.ClearPerCharacter();
        Assert.Null(s.Currencies);
        Assert.Null(s.DailyMissions);
    }

    [Fact]
    public void Override_ReplacesContentById_AndBadOverrideIsIgnored()
    {
        var dir = Path.Combine(Path.GetTempPath(), "mm-cutoff-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            File.WriteAllText(Path.Combine(dir, CutoffCatalog.OverrideFileName), """
                { "contents": [
                  { "id": "cavrak", "name": "카브락", "tiers": [ { "name": "입문", "minCombat": 1, "recCombat": 2, "overCombat": 3, "minMdef": 0, "overMdef": 0 } ] },
                  { "id": "broken", "name": "깨짐", "tiers": [ { "name": "t", "minCombat": 5, "recCombat": 1, "overCombat": 9 } ] }
                ] }
                """);
            var cat = CutoffCatalog.Load(dir);
            Assert.Single(cat.Contents.Single(c => c.Id == "cavrak").Tiers);
            Assert.DoesNotContain(cat.Contents, c => c.Id == "broken");
            Assert.Contains(cat.Warnings, w => w.Contains("broken"));
            Assert.Equal(2, cat.Contents.Single(c => c.Id == "abyss").Tiers.Count);   // 나머지는 내장 그대로

            File.WriteAllText(Path.Combine(dir, CutoffCatalog.OverrideFileName), "{ 깨진 json");
            var fallback = CutoffCatalog.Load(dir);
            Assert.Equal(3, fallback.Contents.Single(c => c.Id == "cavrak").Tiers.Count);
            Assert.NotEmpty(fallback.Warnings);
        }
        finally
        {
            Directory.Delete(dir, true);
        }
    }

    [Theory]
    [InlineData(82500, 2500, "매우 어려움 2", "어려움")]    // 매우 어려움 2 입장선: 마도저항이 압도 기준(3,000·2,700)에 못 미쳐 추천은 어려움
    [InlineData(110000, 8500, "지옥 4", "지옥 2")]          // 지옥 4 입장선: 지옥 3 압도 90%(111,600) 미달이라 추천은 지옥 2
    [InlineData(133500, 9000, "지옥 4", "지옥 4")]          // 지옥 4 압도
    [InlineData(110000, 8499, "지옥 3", "지옥 2")]          // 마도저항 1 부족: 지옥 4 입장 불가
    public void NewAbyssTiers_AreJudgedByTheirOwnThresholds(long combat, long mdef, string maxEntry, string recommended)
    {
        var r = Eval("abyss", combat, mdef);
        Assert.Equal(maxEntry, r.MaxEntryTier);
        Assert.Equal(recommended, r.RecommendedTier);
    }

    [Theory]   // 어비스 입문: 적정 전투력 93,000 · 압도 마도저항 2,500
    [InlineData(93000, 2500, false)]
    [InlineData(92999, 9999, true)]
    [InlineData(99999, 2499, true)]
    [InlineData(93000, 0, false)]   // 마도저항을 아직 모른다
    [InlineData(0, 0, false)]       // 전투력을 아직 모른다
    public void BelowRecommended_DecidesSeason3Abyss(long combat, long mdef, bool below) =>
        Assert.Equal(below, CutoffCatalog.Load().Contents.Single(c => c.Id == "abyss").Tiers[0].BelowRecommended(combat, mdef));

    [Fact]   // 숙제 노출 기준: 오타로 없는 콘텐츠를 가리키면 조용히 모두에게 보이게 된다
    public void HomeworkRecommendCutoffs_PointToExistingContents()
    {
        var ids = CutoffCatalog.Load().Contents.Select(c => c.Id).ToHashSet();
        var items = HomeworkCatalog.LoadEmbedded().Items;
        Assert.All(items.Where(d => d.RecommendCutoff != null), d => Assert.Contains(d.RecommendCutoff!, ids));
        Assert.All(items.Where(d => d.Active && d.Category is "raid" or "abyss"), d => Assert.NotNull(d.RecommendCutoff));
    }
}

