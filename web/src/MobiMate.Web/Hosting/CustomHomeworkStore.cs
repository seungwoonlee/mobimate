using System.Text.Json;

namespace MobiMate.Web.Hosting;

public sealed class CustomColumn
{
    public string Id { get; set; } = "";
    public string Title { get; set; } = "";
}

public sealed class CustomHomeworkData
{
    public List<CustomColumn> Columns { get; set; } = new();
    /// <summary>캐릭터 키 → (켜 둔 사용자지정 칸 id → 켠 시각 UTC). 켠 시각이 이번 주 리셋 이전이면 꺼진 것으로 본다.</summary>
    public Dictionary<string, Dictionary<string, DateTime>> CheckedAt { get; set; } = new(StringComparer.Ordinal);
}

/// <summary>
/// 숙제 탭의 사용자지정 칸. 게임이 알려 주지 않는 개인 숙제를 손으로 켜고 끈다. 매주 월요일 06:00(KST, 주간 숙제 리셋)에 모두 꺼진다.
/// 칸 목록과 이름은 모든 캐릭터가 같이 쓰고, 켜짐은 캐릭터마다 따로다. 웹앱 전용 파일(custom_homework.json)이다.
/// 바꾸는 메서드는 저장까지 끝나야 반영하고, 저장하지 못하면 아무것도 바꾸지 않고 IOException을 던진다.
/// </summary>
public sealed class CustomHomeworkStore
{
    public const string FileName = "custom_homework.json";
    public const int MaxColumns = 12, MaxTitle = 12;
    private readonly object _lock = new();
    private readonly string _path;
    private readonly JsonFileStore _store = new();
    private readonly Func<DateTime> _now;
    private CustomHomeworkData _data = new();

    public CustomHomeworkStore(string storageDir, Func<DateTime>? now = null)
    {
        _now = now ?? (() => DateTime.UtcNow);
        _path = Path.Combine(storageDir, FileName);
        _data = _store.Load<CustomHomeworkData>(_path) ?? new();
        if (_data.Columns.Count == 0) _data.Columns.Add(new CustomColumn { Id = "c1", Title = "사용자지정1" });
    }

    /// <summary>now 이전(같은 시각 포함) 가장 최근 주간 리셋(월요일 06:00 KST, 게임 주간 숙제와 같다) (UTC)</summary>
    public static DateTime LastReset(DateTime nowUtc) => KstClock.LastWeeklyReset(new DateTimeOffset(DateTime.SpecifyKind(nowUtc, DateTimeKind.Utc))).UtcDateTime;

    /// <summary>리셋 전에 켠 기록을 지운다. 지운 것은 시각으로 다시 계산되므로 따로 저장하지 않는다. 호출하는 쪽이 lock을 잡고 있어야 한다.</summary>
    private void Expire()
    {
        var cut = LastReset(_now());
        foreach (var l in _data.CheckedAt.Values)
            foreach (var id in l.Where(kv => kv.Value < cut).Select(kv => kv.Key).ToList()) l.Remove(id);
    }

    /// <summary>복사본을 고쳐 저장한 뒤에만 반영한다. 호출하는 쪽이 lock을 잡고 있어야 한다.</summary>
    private void Commit(Action<CustomHomeworkData> edit)
    {
        var next = JsonSerializer.Deserialize<CustomHomeworkData>(JsonSerializer.Serialize(_data))!;
        edit(next);
        if (!_store.Save(_path, next)) throw new IOException("사용자지정 숙제를 저장하지 못했습니다. 잠시 후 다시 시도하세요.");
        _data = next;
    }

    public object Snapshot()
    {
        lock (_lock)
        {
            Expire();
            return new
            {
                columns = _data.Columns.Select(c => new { id = c.Id, title = c.Title }).ToList(),
                checks = _data.CheckedAt.ToDictionary(kv => kv.Key, kv => kv.Value.Keys.ToList()),
                nextResetUtc = LastReset(_now()).AddDays(7),
            };
        }
    }

    /// <summary>새 칸을 끝에 붙인다. 이름은 "사용자지정N"(N은 안 쓰는 가장 작은 번호). 한도에 닿으면 false.</summary>
    public bool Add()
    {
        lock (_lock)
        {
            if (_data.Columns.Count >= MaxColumns) return false;
            var n = 1;
            while (_data.Columns.Any(c => c.Title == $"사용자지정{n}")) n++;
            var id = 1;
            while (_data.Columns.Any(c => c.Id == $"c{id}")) id++;
            Commit(d => d.Columns.Add(new CustomColumn { Id = $"c{id}", Title = $"사용자지정{n}" }));
            return true;
        }
    }

    public bool Rename(string id, string title)
    {
        title = (title ?? "").Trim();
        if (title.Length == 0) return false;
        if (title.Length > MaxTitle) title = title[..MaxTitle];
        lock (_lock)
        {
            if (!_data.Columns.Any(c => c.Id == id)) return false;
            Commit(d => d.Columns.First(c => c.Id == id).Title = title);
            return true;
        }
    }

    /// <summary>칸을 지운다(마지막 한 칸은 남긴다). 켜 둔 기록도 같이 지운다.</summary>
    public bool Remove(string id)
    {
        lock (_lock)
        {
            if (_data.Columns.Count <= 1 || !_data.Columns.Any(c => c.Id == id)) return false;
            Commit(d =>
            {
                d.Columns.RemoveAll(c => c.Id == id);
                foreach (var l in d.CheckedAt.Values) l.Remove(id);
            });
            return true;
        }
    }

    public bool Set(string characterKey, string id, bool on)
    {
        if (string.IsNullOrWhiteSpace(characterKey)) return false;
        lock (_lock)
        {
            if (!_data.Columns.Any(c => c.Id == id)) return false;
            Expire();
            if (on == (_data.CheckedAt.GetValueOrDefault(characterKey)?.ContainsKey(id) ?? false)) return true;
            Commit(d =>
            {
                if (!d.CheckedAt.TryGetValue(characterKey, out var l)) d.CheckedAt[characterKey] = l = new();
                if (on) l[id] = _now(); else l.Remove(id);
            });
            return true;
        }
    }

    /// <summary>캐릭터 합치기: from에 켜 둔 칸을 into에도 켜고 from은 지운다.</summary>
    public void MoveCharacter(string from, string into)
    {
        lock (_lock)
        {
            if (!_data.CheckedAt.ContainsKey(from)) return;
            Commit(d =>
            {
                d.CheckedAt.Remove(from, out var moved);
                if (!d.CheckedAt.TryGetValue(into, out var l)) d.CheckedAt[into] = l = new();
                foreach (var (id, at) in moved!) if (!l.TryGetValue(id, out var have) || at > have) l[id] = at;
            });
        }
    }

    public void RemoveCharacter(string characterKey)
    {
        lock (_lock) if (_data.CheckedAt.ContainsKey(characterKey)) Commit(d => d.CheckedAt.Remove(characterKey));
    }
}
