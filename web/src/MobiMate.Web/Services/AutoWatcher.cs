using MobiMate.Web.Hosting;
using MobiMate.Web.Infrastructure;

namespace MobiMate.Web.Services;

/// <summary>
/// 오토 의심 초 단위 관찰(2026-10-22): 평소의 읽기는 기존 주기가 맡는다 — 캐릭터 감시(CharacterWatcher) 틱이 던전·레이드 안에서 주변을 읽고,
/// 화면이 주변을 조회할 때도 같은 값을 넣는다. 그러다 누군가의 의심 조건이 시작되면(<see cref="AutoWatch.NeedsFast"/>)
/// 이 서비스가 그때부터 <b>1초마다</b> get_near_pcs를 읽어 초 단위로 센다. 조건이 풀리면 멈추고 다시 평소 주기로 돌아간다.
/// 게임 CLI를 계속 두드리지 않으려는 목적이라 의심 조건이 없을 때는 아무것도 읽지 않는다.
/// </summary>
public sealed class AutoWatcher(GameQueries q, StatusMonitor status, MobiMateOptions options, AutoWatch auto, HomeworkWatcher homework, SseHub hub, ILogger<AutoWatcher> log) : BackgroundService
{
    private DateTimeOffset? _enteredAt;
    private bool _sawParty;

    public static readonly TimeSpan FastInterval = TimeSpan.FromSeconds(1);

    /// <summary>이 틱에 1초 읽기를 할 것인가: 게임에 연결돼 있고, 던전·레이드 안이며, 의심 조건이 도는 동안만.</summary>
    public static bool ShouldRead(bool connected, bool inInstance, bool needsFast) => connected && inInstance && needsFast;

    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        if (options.WatchInterval <= TimeSpan.Zero) return;   // 감시를 끈 설정(시험)에서는 돌지 않는다
        // 들어오면 상단 바(오토 감시 중 표시)를, 1초 읽기마다 파티 화면을 서버가 바로 밀어 준다(화면의 15~30초 갱신을 기다리지 않는다).
        auto.Entered += () => { _enteredAt = DateTimeOffset.UtcNow; _sawParty = false; log.LogInformation("진입 인식: 파티 검색 시작"); hub.Broadcast("state.changed", new { keys = new[] { "header", "nearby" } }); };
        using var timer = new PeriodicTimer(FastInterval);
        try
        {
            while (await timer.WaitForNextTickAsync(ct))
            {
                try { await TickAsync(DateTimeOffset.UtcNow, ct); }
                catch (OperationCanceledException) when (ct.IsCancellationRequested) { break; }
                catch (Exception ex) { log.LogDebug(ex, "오토 의심 관찰 실패"); }
            }
        }
        catch (OperationCanceledException) { }
    }

    /// <summary>던전 밖에서 진입을 살피는 간격: 캐릭터 감시(4초, get_my_info·활동을 먼저 읽느라 로딩 중엔 더 걸린다)에만 맡기면 들어온 걸 늦게 알았다(2026-12-07 승운).</summary>
    public static readonly TimeSpan EntryProbe = TimeSpan.FromSeconds(1);
    private DateTimeOffset _probedAt = DateTimeOffset.MinValue;

    internal async Task TickAsync(DateTimeOffset now, CancellationToken ct)
    {
        if (status.State == GameConnection.Connected && !auto.InInstance(now) && now - _probedAt >= EntryProbe)
        {
            _probedAt = now;
            q.Invalidate("get_current_environment");
            var e = await q.Get<EnvironmentInfo>("get_current_environment", ct);
            if (e.Ok && homework.Service.Catalog.IsAutoWatchArea(e.Value?.GameSpaceDisplayName)) auto.SetInstance(true, now, e.Value?.GameSpaceDisplayName);
        }
        if (!ShouldRead(status.State == GameConnection.Connected, auto.InInstance(now), auto.NeedsFast(now))) return;
        if (auto.EntryQuiet(now)) return;   // 들어온 직후 로딩 구간
        q.Invalidate("get_current_environment"); q.Invalidate("get_near_pcs");   // 캐시를 쓰지 않고 새로 읽는다
        var env = await q.Get<EnvironmentInfo>("get_current_environment", ct);   // 거리와 가까운 시각의 내 위치(삼각측량용)
        var near = await q.Get<List<NearPcItem>>("get_near_pcs", ct);
        if (near.Ok && near.Value != null)
        {
            auto.Observe(now, true, near.Value, env.Ok ? env.Value?.WorldPosition : null);
            hub.Broadcast("state.changed", new { keys = new[] { "nearby" } });   // 1초 읽기마다 화면이 파티를 바로 새로 받는다(이 읽기는 초당 한 번)
            if (!_sawParty && near.Value.Count > 0 && _enteredAt is { } at) { _sawParty = true; log.LogInformation("파티원 {Count}명 처음 보임: 진입 인식 후 {Sec:0.0}초", near.Value.Count, (now - at).TotalSeconds); }
        }
    }
}
