namespace MobiMate.Web.Hosting;

public sealed class AutoHistoryEntry
{
    public string Realm { get; set; } = "";
    public string Job { get; set; } = "";
    public string Title { get; set; } = "";
    public DateTime MarkedAt { get; set; }
    /// <summary>seed(정답 기록에서 채움) / manual(주변 탭 버튼)</summary>
    public string Source { get; set; } = "manual";
    /// <summary>같은 표식의 사람이 한 화면에 둘 이상 보인 적이 있다: 흔한 칭호라 누구인지 알 수 없어 이력으로 쓰지 않는다.</summary>
    public bool Ambiguous { get; set; }
}

/// <summary>
/// 오토 이력(2026-12-06). 캐릭터 이름을 알 수 없어 "서버|직업|칭호"를 임시 식별표로 쓴다(<see cref="WatchedPlayer.HistoryKey"/>).
/// 이력에 있는 표식이 다시 보이면 처음부터 옅은 "오토 이력" 표시로 시작한다. 칭호가 같은 사람이 동시에 둘 보이면 그 표식은 영구히 제외한다.
/// 웹앱 전용 파일(auto_history.json).
/// </summary>
public sealed class AutoHistoryStore
{
    public const string FileName = "auto_history.json";
    private readonly object _lock = new();
    private readonly string _path;
    private readonly JsonFileStore _store = new();
    private Dictionary<string, AutoHistoryEntry> _data = new(StringComparer.Ordinal);

    public AutoHistoryStore(string storageDir)
    {
        _path = Path.Combine(storageDir, FileName);
        if (_store.TryLoad<Dictionary<string, AutoHistoryEntry>>(_path, out var d) == LoadStatus.Loaded && d != null) _data = new(d, StringComparer.Ordinal);
    }

    /// <summary>쓸 수 있는 이력인가(애매하다고 표시된 표식은 아니다)</summary>
    public bool IsAuto(string historyKey) { lock (_lock) return _data.TryGetValue(historyKey, out var e) && !e.Ambiguous; }

    /// <summary>화면에 보이는 사람의 오토 이력 여부(애매한 표식 포함해 있으면 true)</summary>
    public bool Has(string historyKey) { lock (_lock) return _data.ContainsKey(historyKey); }

    public bool Mark(string? realm, string? job, string? title, string source = "manual")
    {
        var k = WatchedPlayer.HistoryKey(realm, job, title);
        if (k == null) return false;
        lock (_lock)
        {
            if (_data.TryGetValue(k, out var e)) { if (e.Ambiguous) return false; return true; }
            _data[k] = new AutoHistoryEntry { Realm = realm!.Trim(), Job = job!.Trim(), Title = title!.Trim(), MarkedAt = DateTime.UtcNow, Source = source };
            _store.Save(_path, _data);
            return true;
        }
    }

    public bool Unmark(string? realm, string? job, string? title)
    {
        var k = WatchedPlayer.HistoryKey(realm, job, title);
        if (k == null) return false;
        lock (_lock)
        {
            if (!_data.Remove(k)) return true;
            _store.Save(_path, _data);
            return true;
        }
    }

    /// <summary>한 화면에 같은 표식이 둘 이상 보인 표식들. 이력에 있는 것만 애매함으로 표시한다.</summary>
    public void NoteAmbiguous(IEnumerable<string> keys)
    {
        lock (_lock)
        {
            var changed = false;
            foreach (var k in keys)
                if (_data.TryGetValue(k, out var e) && !e.Ambiguous) { e.Ambiguous = true; changed = true; }
            if (changed) _store.Save(_path, _data);
        }
    }

    public int Count { get { lock (_lock) return _data.Count(kv => !kv.Value.Ambiguous); } }
}
