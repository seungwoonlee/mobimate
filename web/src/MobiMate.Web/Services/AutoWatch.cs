using MobiMate.Web.Hosting;

namespace MobiMate.Web.Services;

/// <summary>
/// 오토 의심 표식을 쌓는 서비스(2026-10-22). 던전·레이드 안에서는 <see cref="AutoWatcher"/>가 1초마다 주변 플레이어를 넣고,
/// 주변 화면(GameViews.NearbyAsync)이 의심 중인 사람을 꺼내 표식을 붙인다. 판정은 순수 클래스 <see cref="AutoSuspicionTracker"/>가 한다.
/// 던전·레이드 안인지는 캐릭터 감시(CharacterWatcher, 4초)가 알려 준다.
/// </summary>
public sealed class AutoWatch
{
    /// <summary>"안"이라는 알림이 이 시간보다 오래되면 밖으로 본다(감시가 멈췄을 때 계속 읽지 않게).</summary>
    public static readonly TimeSpan InstanceFreshFor = TimeSpan.FromSeconds(15);

    private readonly object _lock = new();
    private readonly AutoSuspicionTracker _tracker = new();
    private bool _inInstance;
    private DateTimeOffset _instanceAt = DateTimeOffset.MinValue;
    private string? _space;
    private DateTimeOffset _enteredAt = DateTimeOffset.MinValue;

    /// <summary>들어온 직후 이 시간 동안은 의심 조건이 없어도 1초마다 읽는다: 파티원이 로딩되는 대로 바로 잡고, 처음 보인 때(합류 시각)를 정확히 남긴다.</summary>
    public static readonly TimeSpan EntryBurst = TimeSpan.FromSeconds(40);   // 레이드 파티원은 입장 후 30초 가까이 늦게 보이기도 한다(2026-12-07 실측)
    /// <summary>들어온 직후 이 시간은 읽지 않는다: 로딩 중이라 거의 0명이다(2초로 해 보니 너무 늦다는 승운 말에 0으로: 로딩 중 읽기는 0명이 올 뿐 해롭지 않다. 값은 경험칙으로 조정). 이 뒤로 1초 읽기가 시작된다.</summary>
    public static readonly TimeSpan EntryDelay = TimeSpan.Zero;

    /// <summary>들어온 직후 로딩을 기다리는 구간인가</summary>
    public bool EntryQuiet(DateTimeOffset? now = null) { lock (_lock) return (now ?? DateTimeOffset.UtcNow) - _enteredAt < EntryDelay; }
    private readonly AutoWatchRecorder? _recorder;

    private readonly AutoHistoryStore? _history;

    public AutoWatch(AutoWatchRecorder? recorder = null, AutoHistoryStore? history = null)
    {
        _recorder = recorder; _history = history;
        if (history != null) _tracker.KnownAuto = history.IsAuto;
    }

    /// <summary>오토 이력(없으면 null)</summary>
    public AutoHistoryStore? History => _history;

    /// <summary>
    /// 감시가 던전·레이드 안인지 알린다(4초마다). space는 지금 맵 이름.
    /// 어비스에서 어비스로 옮기면 "밖으로 나갔다 들어옴"이 없어 이전 방 파티원이 "안 보임"으로 남았다(2026-10-23): 맵이 바뀌면 처음부터 다시 쌓는다.
    /// 맵 이름이 비는 로딩 중에는 바뀐 것으로 보지 않는다.
    /// </summary>
    /// <summary>던전·레이드에 막 들어왔다(화면 상단 바를 바로 갱신하게 알린다)</summary>
    public event Action? Entered;

    public void SetInstance(bool inside, DateTimeOffset? now = null, string? space = null)
    {
        var entered = false;
        lock (_lock)
        {
            var at = now ?? DateTimeOffset.UtcNow;
            var wasInside = _inInstance && at - _instanceAt < InstanceFreshFor;
            _inInstance = inside; _instanceAt = at;
            var s = space?.Trim();
            if (!inside) { _space = null; return; }
            if (!wasInside) { _enteredAt = at; entered = true; }   // 막 들어왔다
            if (string.IsNullOrEmpty(s)) return;
            if (_space != null && _space != s) { _tracker.Reset(); _enteredAt = at; }
            _space = s;
        }
        if (entered) Entered?.Invoke();
    }

    /// <summary>지금 감시 중인 지역의 이름인가. 막 나와 마을 사람을 읽은 값을 던전에서 만난 사람으로 넣지 않게 한다.</summary>
    public bool IsSpace(string? space) { lock (_lock) return _space != null && _space == space?.Trim(); }

    public bool InInstance(DateTimeOffset? now = null)
    {
        lock (_lock) return _inInstance && (now ?? DateTimeOffset.UtcNow) - _instanceAt < InstanceFreshFor;
    }

    /// <param name="inInstance">던전·레이드 안인가. 밖이면 쌓아 둔 것을 지운다.</param>
    /// <param name="me">거리를 읽은 때의 내 위치(없으면 거리 변화로만 어림한다)</param>
    public void Observe(DateTimeOffset now, bool inInstance, IEnumerable<NearPcItem>? players, WorldPos? me = null)
    {
        var list = (players ?? Enumerable.Empty<NearPcItem>()).ToList();
        lock (_lock)
        {
            var watched = list.Select(WatchedPlayer.From).ToList();
            if (inInstance && _history != null)   // 같은 "서버|직업|칭호"가 동시에 둘 이상: 이력으로 구분할 수 없다
                _history.NoteAmbiguous(watched.Select(w => w.HistoryKeyOf).Where(k => k != null).GroupBy(k => k!).Where(g => g.Count() > 1).Select(g => g.Key!));
            _tracker.Observe(now, inInstance, watched, me);
            if (inInstance) _recorder?.Record(now, _space, me, list, _tracker.Suspects);   // 판이 끝난 뒤 기준을 다시 돌려 볼 수 있게 늘 남긴다
        }
    }

    public void Reset() { lock (_lock) _tracker.Reset(); }

    /// <summary>의심 조건이 시작되어 1초 간격으로 읽어야 하는가(아니면 평소의 드문 간격).</summary>
    public bool NeedsFast(DateTimeOffset? now = null) { lock (_lock) return _tracker.NeedsFastSampling || (now ?? DateTimeOffset.UtcNow) - _enteredAt < EntryDelay + EntryBurst; }

    public IReadOnlyList<AutoSuspect> Suspects() { lock (_lock) return _tracker.Suspects; }
}
