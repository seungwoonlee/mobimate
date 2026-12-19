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
}

/// <summary>
/// 다른 PC·모바일에서 한 클리어를 게임 성장 가이드의 이번 주 횟수로 알아내 장부(<see cref="HomeworkLedger.GroupTotals"/>)에 남긴다.
/// 작은 값(클리어 수가 줄거나 같음)은 바로 믿고, 큰 값은 직접 오르는 것을 봤거나 같은 값이 3분 이어질 때만 믿는다.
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

    internal static void Observe(HomeworkLedger ledger, IReadOnlyList<GrowthGuideItem> guide, DateTimeOffset now)
    {
        var weekStart = KstClock.LastWeeklyReset(now);
        foreach (var (group, target) in GuideTargets)
        {
            var g = guide.FirstOrDefault(x => x.Target == target && x.DayType == "Weekly");
            if (g is not { IsUnlocked: true, MaxCount: > 0 }) continue;   // 항목이 없거나 잠겼으면 저장값을 그대로 둔다
            var max = g.MaxCount!.Value;
            var v = g.IsCompleted && group == "fieldBoss" ? max : Math.Clamp(max - (g.RemainingCount ?? max), 0, max);

            if (!ledger.GroupWatches.TryGetValue(group, out var w)) ledger.GroupWatches[group] = w = new GroupWatch();
            var stored = ledger.GroupTotals?.GetValueOrDefault(group);
            var s = stored is { } st && st.AsOfUtc >= weekStart ? st.Cleared : 0;

            var save = v <= s;
            if (!save)
            {
                // 이번 실행에서 더 작은 값을 본 뒤 올랐거나(직접 본 변화), 같은 큰 값이 3분 이어졌을 때만 믿는다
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
}
