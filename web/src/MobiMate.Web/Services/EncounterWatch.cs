using MobiMate.Web.Hosting;
using MobiMate.Web.Infrastructure;

namespace MobiMate.Web.Services;

/// <summary>던전에서 만난 사람. Left = 중간에 안 보이게 된 사람이면 그 의심(탈주·안 보임).</summary>
public sealed record Encounter(NearPcItem Pc, AutoSuspect? Left, DateTimeOffset FirstSeen, DateTimeOffset LastSeen);

/// <summary>
/// 던전·레이드·어비스에서 만난 사람을 기억한다 (FR-DT-37, 2027-01-02 승운).
/// - 막 만난 사람이 비매너 찜이나 오토 이력에 있으면 모든 화면에 경고를 띄운다. CLI는 "우연한 만남"으로 들어왔는지 알려 주지 않아 입장 방법은 가리지 않는다.
/// - 나온 뒤에도 주변 탭에서 찜할 수 있게 마지막 판의 사람을 한 시간 남긴다(메모리에만 둔다).
/// </summary>
public sealed class EncounterWatch(RudeStore rude, AutoHistoryStore history, SseHub hub, ILogger<EncounterWatch> log)
{
    /// <summary>이만큼 읽지 않다가 다시 읽으면 새 판이다</summary>
    private static readonly TimeSpan NewRunGap = TimeSpan.FromMinutes(2);
    /// <summary>처음 보인 뒤 이 동안만 경고한다: 생활력·매력이 늦게 읽히는 것은 기다리고, 판 도중에 직접 찜한 사람은 경고하지 않는다</summary>
    private static readonly TimeSpan MeetWindow = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan KeepFor = TimeSpan.FromHours(1);
    private const int WarnSeconds = 30;

    private readonly object _lock = new();
    private readonly Dictionary<string, Encounter> _met = new();
    private readonly HashSet<string> _warned = new();
    private DateTimeOffset _last = DateTimeOffset.MinValue;
    private volatile bool _inside;

    public bool Inside => _inside;

    /// <summary>나온 순간 화면이 상단 바와 주변을 바로 새로 받게 한다</summary>
    public void SetInside(bool inside)
    {
        var left = _inside && !inside;
        _inside = inside;
        if (left) hub.Broadcast("state.changed", new { keys = new[] { "header", "nearby" } });
    }

    /// <summary>던전 안에서 읽은 주변 사람을 넣는다. 돌려주는 값은 이번에 띄운 경고.</summary>
    public IReadOnlyList<string> Observe(DateTimeOffset now, IReadOnlyList<NearPcItem> pcs, IReadOnlyList<AutoSuspect>? suspects = null)
    {
        var warnings = new List<string>();
        lock (_lock)
        {
            if (now - _last > NewRunGap) { _met.Clear(); _warned.Clear(); }
            _last = now;
            var marks = rude.Match(pcs);
            var same = pcs.Select(HistoryKey).Where(k => k != null).GroupBy(k => k!).ToDictionary(g => g.Key, g => g.Count());
            for (var i = 0; i < pcs.Count; i++)
            {
                var pc = pcs[i];
                var key = WatchedPlayer.KeyOf(pc);
                var old = _met.GetValueOrDefault(key);
                if (old != null && (pc.LivingScore <= 0 || pc.AttractivenessScore <= 0)) pc = pc with { LivingScore = old.Pc.LivingScore, AttractivenessScore = old.Pc.AttractivenessScore };
                var met = _met[key] = new Encounter(pc, null, old?.FirstSeen ?? now, now);
                if (now - met.FirstSeen > MeetWindow || _warned.Contains(key)) continue;
                var auto = HistoryKey(pc) is { } hk && same[hk] == 1 && history.IsAuto(hk);   // 같은 표식이 둘이면 누구인지 모른다
                if (marks[i] is null && !auto) continue;
                _warned.Add(key);
                warnings.Add(Message(pc, marks[i], auto));
            }
            foreach (var s in suspects ?? [])
                if (s.Reason is AutoSuspicionReason.Missing or AutoSuspicionReason.Deserter && _met.TryGetValue(s.Key, out var gone)) _met[s.Key] = gone with { Left = s };
        }
        foreach (var message in warnings)
        {
            log.LogInformation("입장 경고: {Message}", message);
            hub.Broadcast("toast", new { level = "danger", message, seconds = WarnSeconds });
        }
        return warnings;
    }

    /// <summary>마지막 판에서 만난 사람(전투력 높은 순)</summary>
    public IReadOnlyList<Encounter> Recent(DateTimeOffset now)
    {
        lock (_lock) return now - _last > KeepFor ? [] : _met.Values.OrderByDescending(x => x.Pc.CombatScore).ToList();
    }

    private static string? HistoryKey(NearPcItem p) => WatchedPlayer.HistoryKey(p.RealmName, p.JobName, p.Title);

    private static string Message(NearPcItem p, RudeMatch? mark, bool auto)
    {
        var who = $"{p.JobName.Trim()} ({p.RealmName.Trim()}){(string.IsNullOrWhiteSpace(p.Title) ? "" : $" · {p.Title.Trim()}")}";
        if (mark == null) return $"오토 이력이 있는 사람을 만났어요: {who}";
        var e = mark.Entry;
        return $"{(mark.Unsure ? "비매너로 찜한 사람일 수 있어요" : "비매너로 찜한 사람을 만났어요")}: {who}{(e.Count > 1 ? $" x{e.Count}" : "")}{(e.Memo.Length > 0 ? $" — {e.Memo}" : "")}{(auto ? " (오토 이력도 있음)" : "")}";
    }
}
