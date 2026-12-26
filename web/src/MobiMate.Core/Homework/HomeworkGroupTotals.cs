namespace MobiMate;

/// <summary>게임 성장 가이드가 준 묶음(레이드·어비스·필드 보스)의 이번 주 클리어 합계. Max는 그 주의 최대 횟수.</summary>
public sealed record GroupTotal(int Cleared, int Max, DateTimeOffset AsOfUtc);

/// <summary>묶음 합계를 믿을지 가리는 실행 중 기억(저장하지 않는다). 가이드는 접속 직후 옛 값을 줄 수 있어 큰 값은 바로 믿지 않는다.</summary>
public sealed class GroupWatch
{
    public int? LastRead { get; set; }
    public DateTimeOffset? LastReadUtc { get; set; }
    public int? Candidate { get; set; }
    public DateTimeOffset? CandidateSinceUtc { get; set; }
    /// <summary>가이드는 "했다"는데 주간 미션 카운터는 0인 상태가 이어진 시작 시각</summary>
    public DateTimeOffset? ContradictSinceUtc { get; set; }
}

/// <summary>
/// 다른 PC·모바일에서 한 클리어를 게임 성장 가이드의 이번 주 횟수로 알아내 장부(<see cref="HomeworkLedger.GroupTotals"/>)에 남긴다.
/// 작은 값(클리어 수가 줄거나 같음)은 바로 믿고, 큰 값은 직접 오르는 것을 봤거나 같은 값이 20초 이어질 때만 믿는다.
/// </summary>
public static class HomeworkGroupTotals
{
    /// <summary>묶음 키(clearGroup) → 성장 가이드 Target</summary>
    public static readonly IReadOnlyDictionary<string, string> GuideTargets = new Dictionary<string, string>
    {
        ["raid"] = "레이드",
        ["abyss"] = "어비스",
        ["fieldBoss"] = "필드 보스",
    };

    private static readonly TimeSpan AsOfRefresh = TimeSpan.FromMinutes(10);

    /// <summary>직전 읽기에서 이만큼 넘게 지나면 관찰이 끊긴 것(재접속·잠김·꺼짐): 짧은 확인 후보를 처음부터 다시 센다. 끊긴 사이 옛 값을 같은 값이라고 이어 세면 안 된다.</summary>
    private static readonly TimeSpan ObserveGap = TimeSpan.FromMinutes(2);

    /// <summary>가이드와 미션의 모순이 이만큼 이어지면 이번 주 내내 그 묶음의 가이드를 믿지 않는다(조회 캐시가 서로 어긋난 잠깐은 넘긴다).</summary>
    private static readonly TimeSpan ContradictConfirm = TimeSpan.FromMinutes(1);

    /// <summary>이번 주에는 이 묶음의 가이드를 쓰지 않는다</summary>
    internal static void Distrust(HomeworkLedger ledger, string group, DateTimeOffset now)
    {
        (ledger.GuideDistrustUtc ??= new())[group] = now;
        ledger.GroupTotals?.Remove(group);
    }

    /// <summary>
    /// <paramref name="missionCounts"/>: 묶음별 이번 주 "N회 토벌" 미션 카운터(계정 공유). 0이면 계정의 누구도 이번 주에 깨지 않았다는 뜻이라 가이드보다 우선한다.
    /// 지난주 어비스 보상을 이번 주에 받으면 가이드가 3/3 끝으로 바뀐다(2026-12-21 실측 2회).
    /// </summary>
    internal static void Observe(HomeworkLedger ledger, IReadOnlyList<GrowthGuideItem> guide, IReadOnlyDictionary<string, int> missionCounts, DateTimeOffset now)
    {
        var weekStart = KstClock.LastWeeklyReset(now);
        foreach (var (group, target) in GuideTargets)
        {
            var g = guide.FirstOrDefault(x => x.Target == target && x.DayType == "Weekly");
            if (g is not { IsUnlocked: true, MaxCount: > 0 })   // 항목이 없거나 잠겼으면 저장값은 그대로 두되 짧은 확인 후보는 끊는다
            {
                if (ledger.GroupWatches.TryGetValue(group, out var gone)) { gone.Candidate = null; gone.CandidateSinceUtc = null; }
                continue;
            }
            var max = g.MaxCount!.Value;
            var v = g.IsCompleted && group == "fieldBoss" ? max : Math.Clamp(max - (g.RemainingCount ?? max), 0, max);

            if (!ledger.GroupWatches.TryGetValue(group, out var w)) ledger.GroupWatches[group] = w = new GroupWatch();
            if (w.LastReadUtc is { } lr && now - lr > ObserveGap) { w.Candidate = null; w.CandidateSinceUtc = null; w.ContradictSinceUtc = null; }

            int? mission = missionCounts.TryGetValue(group, out var mc) ? mc : null;
            if (v > 0 && mission == 0)
            {
                w.ContradictSinceUtc ??= now;
                if (now - w.ContradictSinceUtc >= ContradictConfirm) (ledger.GuideDistrustUtc ??= new())[group] = now;
                v = 0;
            }
            else
            {
                w.ContradictSinceUtc = null;
                if (v > 0 && ledger.GuideDistrustUtc?.GetValueOrDefault(group) is { } bad && bad >= weekStart)
                {
                    ledger.GroupTotals?.Remove(group);   // 계정의 누군가 깼지만 이 캐릭터가 했는지는 가이드로 알 수 없다
                    w.LastRead = null; w.LastReadUtc = now;
                    continue;
                }
            }
            var stored = ledger.GroupTotals?.GetValueOrDefault(group);
            var s = stored is { } st && st.AsOfUtc >= weekStart ? st.Cleared : 0;

            var save = v <= s;
            if (!save)
            {
                // 이번 실행에서 더 작은 값을 본 뒤 올랐거나(직접 본 변화), 같은 큰 값이 20초 이어졌을 때만 믿는다
                var sawRise = w.LastRead is { } last && last < v && w.LastReadUtc >= weekStart;
                var stable = w.Candidate == v && w.CandidateSinceUtc is { } since && now - since >= HomeworkEvaluator.GuideConfirm;
                save = sawRise || stable;
                if (!save && w.Candidate != v) { w.Candidate = v; w.CandidateSinceUtc = now; }
            }
            if (save)
            {
                w.Candidate = null; w.CandidateSinceUtc = null;
                var same = stored is { } p && p.AsOfUtc >= weekStart && p.Cleared == v && p.Max == max;
                if (!(same && now - stored!.AsOfUtc < AsOfRefresh))
                    (ledger.GroupTotals ??= new())[group] = new GroupTotal(v, max, now);
            }
            w.LastRead = v;
            w.LastReadUtc = now;
        }
    }

    /// <summary>이번 주에 남긴 합계. 없거나 지난주 것이면 null.</summary>
    public static GroupTotal? Current(HomeworkLedger? ledger, string group, DateTimeOffset now) =>
        ledger?.GroupTotals?.GetValueOrDefault(group) is { } t && t.AsOfUtc >= KstClock.LastWeeklyReset(now) ? t : null;

    /// <summary>게임 합계 중 어느 칸인지 모르는 수 = 게임 클리어 수 − 이 PC에서 본 완료 수(숙제에서 뺀 콘텐츠 포함)(0 미만 없음). 이번 주 합계가 없으면 0.</summary>
    public static int Unconfirmed(HomeworkLedger ledger, HomeworkCatalog catalog, string group, DateTimeOffset now)
    {
        if (Current(ledger, group, now) is not { } t) return 0;
        return Math.Max(0, t.Cleared - CheckedCount(ledger, catalog, group, now));
    }

    private static int CheckedCount(HomeworkLedger ledger, HomeworkCatalog catalog, string group, DateTimeOffset now) =>
        ledger.LastWeeklyResetUtc < KstClock.LastWeeklyReset(now) ? 0   // 지난주 체크는 세지 않는다
            : catalog.Items.Count(d => d.Watched && d.Share == HomeworkShare.Character
                && string.Equals(d.ClearGroup, group, StringComparison.OrdinalIgnoreCase)
                && ledger.Items.GetValueOrDefault(d.Id)?.Completed == true);

    /// <summary>어비스는 시즌3·시즌2 여섯 곳 중 아무 데나 이만큼 깨면 이번 주 숙제가 끝난다.</summary>
    public const int AbyssGoal = 3;

    internal const string AbyssQuotaEvidence = "이번 주 어비스 3회를 채움: 나머지는 안 해도 됩니다";

    /// <summary>
    /// 이번 주 어비스 할당량을 채웠는가: 체크된 곳이 3개 이상이거나 게임 합계가 최대. 나머지 칸에 저장하지 않고 매번 계산한다(체크 하나를 풀면 함께 풀린다).
    /// </summary>
    public static bool QuotaDone(HomeworkLedger? ledger, HomeworkCatalog catalog, string? group, DateTimeOffset now) =>
        ledger != null && group == "abyss"
        && (CheckedCount(ledger, catalog, group, now) >= AbyssGoal || Current(ledger, group, now) is { } t && t.Cleared >= t.Max);

    /// <summary>칸 툴팁용: "게임: 이번 주 2/4 · 15:07 기준" (시각은 KST).</summary>
    public static string Note(GroupTotal t) =>
        $"게임: 이번 주 {t.Cleared}/{t.Max} · {t.AsOfUtc.ToOffset(TimeSpan.FromHours(9)):HH:mm} 기준";
}
