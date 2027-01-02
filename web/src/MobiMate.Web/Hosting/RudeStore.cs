namespace MobiMate.Web.Hosting;

public sealed class RudeEntry
{
    public string Id { get; set; } = "";
    public string Realm { get; set; } = "";
    /// <summary>생활력·매력: 다시 알아볼 때마다 지금 값으로 바꿔 둔다.</summary>
    public long Living { get; set; }
    public long Attract { get; set; }
    /// <summary>찜할 때의 직업·칭호</summary>
    public string Job { get; set; } = "";
    public string Title { get; set; } = "";
    public string Memo { get; set; } = "";
    public DateTime MarkedAt { get; set; }
    /// <summary>비매너를 겪은 횟수(x2, x3). 이 값이 없던 기록은 1회다.</summary>
    public int Count { get; set; } = 1;
}

public sealed record RudeMatch(RudeEntry Entry, bool Unsure);

/// <summary>
/// 비매너 찜(2026-12-27, FR-DT-36). CLI가 이름을 주지 않아 "서버 + 생활력 + 매력"으로 알아본다: 칭호·직업·전투력과 달리 거의 변하지 않는다
/// (내 캐릭터 14일 변화 중간값: 생활력 0.8%, 매력 0.2%). 웹앱 전용 파일(rude_players.json).
/// </summary>
public sealed class RudeStore
{
    public const string FileName = "rude_players.json";
    public const int MaxMemo = 100;
    public const int MaxCount = 99;
    private readonly object _lock = new();
    private readonly string _path;
    private readonly JsonFileStore _store = new();
    private readonly List<RudeEntry> _data = [];

    public RudeStore(string storageDir)
    {
        _path = Path.Combine(storageDir, FileName);
        if (_store.TryLoad<List<RudeEntry>>(_path, out var d) == LoadStatus.Loaded && d != null) _data = d;
    }

    /// <summary>최근에 찜한 순</summary>
    public IReadOnlyList<RudeEntry> All() { lock (_lock) return _data.OrderByDescending(e => e.MarkedAt).Select(Copy).ToList(); }

    /// <summary>생활력이나 매력을 못 읽은 사람은 다시 알아볼 수 없어 찜하지 않는다. 같은 값의 찜이 있으면 메모만 바꾼다.</summary>
    public bool Add(string? realm, long living, long attract, string? job, string? title, string? memo)
    {
        if (string.IsNullOrWhiteSpace(realm) || living <= 0 || attract <= 0) return false;
        lock (_lock)
        {
            var e = _data.Find(x => x.Realm == realm.Trim() && x.Living == living && x.Attract == attract);
            if (e == null) _data.Add(e = new RudeEntry { Id = Guid.NewGuid().ToString("N"), Realm = realm.Trim(), Living = living, Attract = attract, Job = job?.Trim() ?? "", Title = title?.Trim() ?? "", MarkedAt = DateTime.UtcNow });
            e.Memo = Clean(memo);
            _store.Save(_path, _data);
            return true;
        }
    }

    /// <summary>메모를 바꾼다. 생활력·매력을 함께 주면 사용자가 같은 사람이라고 확인한 것이라 그 값으로 맞춘다. 횟수가 0이면 그대로 둔다.</summary>
    public bool Update(string id, string? memo, long living = 0, long attract = 0, int count = 0)
    {
        lock (_lock)
        {
            if (_data.Find(x => x.Id == id) is not { } e) return false;
            e.Memo = Clean(memo);
            if (living > 0 && attract > 0) (e.Living, e.Attract) = (living, attract);
            if (count > 0) e.Count = Math.Min(count, MaxCount);
            _store.Save(_path, _data);
            return true;
        }
    }

    public void Remove(string id) { lock (_lock) if (_data.RemoveAll(x => x.Id == id) > 0) _store.Save(_path, _data); }

    /// <summary>주변 사람마다 해당하는 찜(없으면 null). 확실히 한 사람이면 변한 값을 저장해 따라간다. 이미 떠난 사람은 옛 값이라 따라가지 않는다(follow = false).</summary>
    public IReadOnlyList<RudeMatch?> Match(IReadOnlyList<NearPcItem> pcs, bool follow = true)
    {
        var found = new RudeMatch?[pcs.Count];
        lock (_lock)
        {
            var changed = false;
            foreach (var e in _data)
            {
                var near = Enumerable.Range(0, pcs.Count).Select(i => (Index: i, Rank: Closeness(e, pcs[i]))).Where(x => x.Rank > 0).ToList();
                if (near.Count == 0) continue;
                var best = near.Max(x => x.Rank);
                near.RemoveAll(x => x.Rank < best);
                var unsure = best == 1 || near.Count > 1;
                if (follow && !unsure && pcs[near[0].Index] is var pc && (pc.LivingScore != e.Living || pc.AttractivenessScore != e.Attract))
                {
                    (e.Living, e.Attract) = (pc.LivingScore, pc.AttractivenessScore);
                    changed = true;
                }
                foreach (var (i, _) in near)
                    if (found[i] == null || found[i]!.Unsure && !unsure) found[i] = new RudeMatch(Copy(e), unsure);
            }
            if (changed) _store.Save(_path, _data);
        }
        return found;
    }

    /// <summary>3 = 값이 똑같음, 2 = 거의 같음, 1 = 꽤 변했지만 직업·칭호까지 같음(추정), 0 = 다른 사람</summary>
    private static int Closeness(RudeEntry e, NearPcItem p)
    {
        if (p.RealmName?.Trim() != e.Realm || p.LivingScore <= 0 || p.AttractivenessScore <= 0) return 0;
        if (p.LivingScore == e.Living && p.AttractivenessScore == e.Attract) return 3;
        double living = (double)p.LivingScore / e.Living - 1, attract = (double)p.AttractivenessScore / e.Attract - 1;
        if (living is >= -0.005 and <= 0.02 && Math.Abs(attract) <= 0.005) return 2;
        return living is >= -0.01 and <= 0.06 && Math.Abs(attract) <= 0.07 && e.Title != "" && p.Title?.Trim() == e.Title && p.JobName?.Trim() == e.Job ? 1 : 0;
    }

    private static string Clean(string? memo) { var m = memo?.Trim() ?? ""; return m.Length > MaxMemo ? m[..MaxMemo] : m; }
    private static RudeEntry Copy(RudeEntry e) => new() { Id = e.Id, Realm = e.Realm, Living = e.Living, Attract = e.Attract, Job = e.Job, Title = e.Title, Memo = e.Memo, MarkedAt = e.MarkedAt, Count = e.Count };
}
