namespace MobiMate.Web.Hosting;

/// <summary>캐릭터마다 다른 재화(골드·은동전·정령의 날개·토큰 …)를 캐릭터별로 마지막에 읽은 값 (이름 → 보유량)</summary>
public sealed class CharacterWalletData
{
    public Dictionary<string, WalletEntry> Characters { get; set; } = new(StringComparer.Ordinal);
    /// <summary>계정 창고에 든 재화(재화 이름과 같은 아이템 + "~ 주머니"×5)를 계정별로 마지막에 읽은 값</summary>
    public Dictionary<string, WalletEntry> AccountStorage { get; set; } = new(StringComparer.Ordinal);
    /// <summary>캐릭터별 가방 무게 최대치(스냅샷에는 현재 무게만 있어 최대치를 따로 남긴다)</summary>
    public Dictionary<string, double> WeightMax { get; set; } = new(StringComparer.Ordinal);
    /// <summary>키우기 모드를 켰다고 사용자가 표시한 캐릭터 (CLI가 알려 주지 않는다)</summary>
    public HashSet<string> AutoGrow { get; set; } = new(StringComparer.Ordinal);
}

/// <summary>get_items에서 재화로 칠 수 있는 창고 아이템을 뽑는다. 재화 이름과 같은 아이템은 그대로, "X 주머니"는 X 5개로 환산한다.</summary>
public static class StorageCurrencies
{
    public const int PouchYield = 5;

    public static Dictionary<string, long> Compute(IEnumerable<ItemData> items, ISet<string> currencyNames)
    {
        var sum = new Dictionary<string, long>(StringComparer.Ordinal);
        foreach (var i in items)
        {
            if (MobiMate.Web.Services.GameViews.NormalizeLocation(i.Location) != "account") continue;
            var name = (i.DisplayName ?? "").Trim();
            if (currencyNames.Contains(name)) sum[name] = sum.GetValueOrDefault(name) + i.Count;
            else if (name.EndsWith(" 주머니", StringComparison.Ordinal) && name[..^4].Trim() is var b && currencyNames.Contains(b))
                sum[b] = sum.GetValueOrDefault(b) + (long)i.Count * PouchYield;
        }
        return sum;
    }
}

/// <summary>
/// 캐릭터별 재화의 최신 값. 게임은 지금 접속한 캐릭터의 재화만 알려 주므로, 읽을 때마다 그 캐릭터의 값으로 남겨 두어 재화 탭이 모든 캐릭터를 한 표로 보인다.
/// 계정 공통 재화(<see cref="SharedCurrencies"/>)는 <see cref="AccountWalletStore"/>가 따로 기록하므로 여기에는 넣지 않는다.
/// 웹앱 전용 파일(character_wallet.json)이다. 값이 바뀌었을 때만 저장한다(같으면 1분에 한 번 "방금 확인" 시각만 남긴다).
/// </summary>
public sealed class CharacterWalletStore
{
    public const string FileName = "character_wallet.json";
    private readonly object _lock = new();
    private readonly string _path;
    private readonly JsonFileStore _store = new();
    private readonly Func<DateTime> _now;
    private CharacterWalletData _data = new();

    public CharacterWalletStore(string storageDir, Func<DateTime>? now = null)
    {
        _now = now ?? (() => DateTime.UtcNow);
        _path = Path.Combine(storageDir, FileName);
        _data = _store.Load<CharacterWalletData>(_path) ?? new();
    }

    /// <summary>방금 읽은 재화 중 캐릭터별인 것(계정 공통이 아닌 것)을 그 캐릭터의 최신 값으로 기록한다.</summary>
    public void Observe(string characterKey, IEnumerable<CurrencyItem>? currencies, string by)
    {
        if (string.IsNullOrEmpty(characterKey) || currencies == null) return;
        var read = new Dictionary<string, long>(StringComparer.Ordinal);
        foreach (var c in currencies)
            if (!string.IsNullOrWhiteSpace(c.DisplayName) && SharedCurrencies.RankOf(c.DisplayName) < 0) read[c.DisplayName!.Trim()] = c.Amount;
        if (read.Count == 0) return;
        lock (_lock)
        {
            _data.Characters.TryGetValue(characterKey, out var cur);
            var same = cur != null && cur.Items.Count == read.Count && read.All(kv => cur.Items.TryGetValue(kv.Key, out var v) && v == kv.Value);
            if (same && (_now() - cur!.AtUtc) < TimeSpan.FromMinutes(1) && cur.By == by) return;
            _data.Characters[characterKey] = new WalletEntry { AtUtc = _now(), By = by, Items = read };
            _store.Save(_path, _data);
        }
    }

    public void ObserveWeightMax(string characterKey, double max)
    {
        if (string.IsNullOrEmpty(characterKey) || !(max > 0)) return;
        lock (_lock)
        {
            if (_data.WeightMax.TryGetValue(characterKey, out var v) && v == max) return;
            _data.WeightMax[characterKey] = max;
            _store.Save(_path, _data);
        }
    }

    public double WeightMaxOf(string characterKey) { lock (_lock) return _data.WeightMax.GetValueOrDefault(characterKey); }

    public bool IsAutoGrow(string characterKey) { lock (_lock) return _data.AutoGrow.Contains(characterKey); }

    /// <returns>저장하지 못했으면 false</returns>
    public bool SetAutoGrow(string characterKey, bool on)
    {
        lock (_lock)
        {
            if (on) _data.AutoGrow.Add(characterKey); else _data.AutoGrow.Remove(characterKey);
            return _store.Save(_path, _data);
        }
    }

    /// <summary>캐릭터 합치기: from의 값을 into로 옮긴다. 둘 다 있으면 재화는 더 최근에 읽은 쪽, 키우기 모드는 하나라도 켜져 있으면 켠다.</summary>
    /// <returns>저장하지 못했으면 false</returns>
    public bool MoveCharacter(string from, string into)
    {
        lock (_lock)
        {
            var newer = _data.Characters.TryGetValue(from, out var f) && (!_data.Characters.TryGetValue(into, out var i) || f.AtUtc > i.AtUtc);
            if (newer) _data.Characters[into] = f!;
            if (_data.WeightMax.TryGetValue(from, out var w) && (newer || !_data.WeightMax.ContainsKey(into))) _data.WeightMax[into] = w;
            if (_data.AutoGrow.Contains(from)) _data.AutoGrow.Add(into);
            return RemoveCharacter(from);
        }
    }

    /// <returns>저장하지 못했으면 false</returns>
    public bool RemoveCharacter(string characterKey)
    {
        lock (_lock)
        {
            var changed = _data.Characters.Remove(characterKey) | _data.WeightMax.Remove(characterKey) | _data.AutoGrow.Remove(characterKey);
            return !changed || _store.Save(_path, _data);
        }
    }

    /// <summary>계정 창고의 재화를 그 계정의 최신 값으로 기록한다(같으면 저장하지 않는다).</summary>
    public void ObserveStorage(string accountId, Dictionary<string, long> read, string by)
    {
        if (string.IsNullOrEmpty(accountId)) return;
        lock (_lock)
        {
            _data.AccountStorage.TryGetValue(accountId, out var cur);
            if (cur != null && cur.Items.Count == read.Count && read.All(kv => cur.Items.TryGetValue(kv.Key, out var v) && v == kv.Value) && (_now() - cur.AtUtc) < TimeSpan.FromMinutes(1)) return;
            _data.AccountStorage[accountId] = new WalletEntry { AtUtc = _now(), By = by, Items = read };
            _store.Save(_path, _data);
        }
    }

    /// <summary>계정별 창고 재화의 마지막 값(복사본)</summary>
    public IReadOnlyDictionary<string, WalletEntry> StorageSnapshot()
    {
        lock (_lock) return _data.AccountStorage.ToDictionary(kv => kv.Key, kv => new WalletEntry { AtUtc = kv.Value.AtUtc, By = kv.Value.By, Items = new(kv.Value.Items) }, StringComparer.Ordinal);
    }

    /// <summary>모든 캐릭터의 마지막 값(복사본)</summary>
    public IReadOnlyDictionary<string, WalletEntry> Snapshot()
    {
        lock (_lock) return _data.Characters.ToDictionary(kv => kv.Key, kv => new WalletEntry { AtUtc = kv.Value.AtUtc, By = kv.Value.By, Items = new(kv.Value.Items) }, StringComparer.Ordinal);
    }
}
