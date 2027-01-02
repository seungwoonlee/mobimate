using System.Collections.Concurrent;
using MobiMate.Web.Hosting;
using MobiMate.Web.Infrastructure;

namespace MobiMate.Web.Services;

/// <summary>
/// 화면용 조회 결과를 만든다 (§7 조회 API). CLI 호출은 모두 GameQueries(캐시·단일 비행)를 거친다.
/// 헤더를 읽을 때마다 GameStateCache·SnapshotManager(세션 변화량)를 갱신하고 SSE "header"로 다른 기기에도 알린다.
/// </summary>
public sealed class GameViews(GameQueries q, GameStateCache state, SnapshotManager snapshots, SseHub hub, CutoffCatalog cutoffs,
    FavoritesStore favorites, AccountStore accounts, HomeworkService homework, WorkCategoryCatalog workKinds, CombatScoreGuard guard, MobiMateOptions options, IHostApplicationLifetime life, ILogger<GameViews> log, RankingService rankings, AutoWatch autoWatch, AccountWalletStore wallet, CharacterWalletStore charWallet, CustomHomeworkStore customHomework, CoinPhaseStore coinPhase, RudeStore rude, EncounterWatch encounters)
{
    private readonly ConcurrentDictionary<string, Dictionary<string, int>> _bagBaselines = new(StringComparer.OrdinalIgnoreCase);
    private readonly ConcurrentDictionary<string, byte> _unclassifiedWorks = new();   // 분류표에 없는 가공품은 한 번만 기록한다 (FR-DT-20)

    public static string CharacterKey(CharacterInfo? ch) =>
        $"{(string.IsNullOrWhiteSpace(ch?.RealmName) ? "에린" : ch!.RealmName)}_{(string.IsNullOrWhiteSpace(ch?.JobName) ? "밀레시안" : ch!.JobName)}";

    /// <summary>
    /// 어비스·레이드 컷오프 추천 (FR-CO). 헤더가 오래됐으면 새로 읽고, 실패하면 마지막 값으로 계산한다(FR-CO-06).
    /// 캐릭터를 한 번도 읽지 못했으면 null.
    /// </summary>
    public async Task<CliData<object>> CutoffsAsync(CancellationToken ct)
    {
        CliFailure? failure = null;
        if (state.IsHeaderStale)
        {
            var h = await HeaderAsync(ct);
            if (!h.Ok) failure = h.Failure;
        }
        var ch = state.Character;
        if (ch == null) return new CliData<object>(null, failure ?? new CliFailure(CliFailureKind.Failed, "캐릭터 정보가 없습니다."), DateTimeOffset.UtcNow);
        // 신선도는 마지막으로 헤더를 받은 시각이다. 이번 갱신이 실패했으면 stale로 알린다 (FR-CO-06, FR-CN-03).
        return new CliData<object>(CutoffView(ch, stale: failure != null), null, state.HeaderFetchedAt ?? DateTimeOffset.UtcNow);
    }

    /// <summary>적정 스펙(RecommendCutoff의 가장 낮은 난이도)에 못 미쳐 숙제로 보이지 않을 이유. 해당 없으면 null.</summary>
    private string? SpecShort(HomeworkDefinition? d, long combat, long mdef) =>
        d?.RecommendCutoff is { } id && cutoffs.Contents.FirstOrDefault(c => c.Id == id)?.Tiers[0] is { } t && t.BelowRecommended(combat, mdef)
            ? $"적정 전투력 {t.RecCombat:N0}{(t.OverMdef > 0 ? $" · 마도저항 {t.OverMdef:N0}" : "")} 필요 (현재 {combat:N0} · {mdef:N0})" : null;

    /// <summary>숙제 보드(현재 캐릭터)에서 뺄 숙제: 적정 스펙 미달인 레이드·어비스.</summary>
    public Func<HomeworkDefinition, bool> HiddenHomework(string key)
    {
        var live = state.CurrentKey == key ? state.Character : null;
        var last = snapshots.GetProfileByKey(key)?.History.LastOrDefault();
        long combat = live?.CombatScore?.Value ?? last?.CombatScore ?? 0, mdef = live?.ArcaneResistance?.Value ?? last?.ArcaneResistance ?? 0;
        return d => SpecShort(d, combat, mdef) != null;
    }

    public object CutoffView(CharacterInfo ch, bool stale = false)
    {
        long combat = ch.CombatScore?.Value ?? 0, mdef = ch.ArcaneResistance?.Value ?? 0;
        return new
        {
            combat, mdef, stale,
            contents = CutoffEvaluator.EvaluateAll(cutoffs, combat, mdef).Select(r => new
            {
                r.Id, r.Name, r.Icon, r.MaxEntryTier, r.RecommendedTier,
                status = r.Status switch { CutoffStatus.Overwhelm => "overwhelm", CutoffStatus.Near => "near", CutoffStatus.Marginal => "marginal", _ => "locked" },
                r.OverwhelmPct, r.CombatToOverwhelm, r.MdefShort,
                // FR-CO-08: 최고 난이도면 next = null (화면은 "최고 난이도 도전 가능"), 입장 불가면 entryShort
                next = r.Next is { Top: false } n ? new { tier = n.Tier, combatShort = n.CombatShort, mdefShort = n.MdefShort, readyNow = n.ReadyNow } : null,
                entryShort = r.EntryShort == null ? null : new { tier = r.EntryTier, combatShort = r.EntryShort.Combat, mdefShort = r.EntryShort.Mdef },
            }),
        };
    }

    public static string WeightLevel(double pct) => pct >= 100 ? "danger" : pct >= 95 ? "warn" : "ok";

    /// <summary>
    /// 전투력 재확인 (FR-DT-10): 새로 읽은 전투력이 마지막으로 받아들인 값보다 낮으면 이전 값을 대신 보여 주고
    /// 잠시 뒤 다시 읽는다. 다시 읽어도 계속 낮으면 실제 하락으로 받아들인다.
    /// </summary>
    private CharacterInfo Stabilize(CharacterInfo ch, string key)
    {
        if (!SnapshotManager.IsRealCharacter(ch)) return ch;   // 캐릭터 선택창의 빈 정보는 재확인 대상이 아니다
        ch = KeepTitle(ch, key);
        if (snapshots.IsSubJob(key, ch)) return ch;             // 부직업으로 잠시 바꾼 전투력은 주직업 기록과 비교하지 않는다
        if (ch.CombatScore is not { } score) return ch;
        var saved = snapshots.GetSavedCombat(key);
        var v = guard.Evaluate(key, score.Value, saved);
        if (!v.Suspect) return ch;
        if (guard.TryBeginRecheck(key)) _ = Task.Run(() => RecheckCombatAsync(key, v.Value));
        return ch with { CombatScore = score with { Value = v.Value } };
    }

    /// <summary>칭호가 아직 안 불러와져 비어 있으면 알던 칭호(같은 캐릭터의 직전 읽기 → 저장된 기록)를 유지한다.</summary>
    private CharacterInfo KeepTitle(CharacterInfo ch, string key)
    {
        if (!string.IsNullOrWhiteSpace(ch.Title)) return ch;
        var known = state.CurrentKey == key ? state.Character?.Title : null;
        if (string.IsNullOrWhiteSpace(known))
            known = snapshots.GetProfileByKey(key)?.History.LastOrDefault(h => !string.IsNullOrWhiteSpace(h.Title))?.Title;
        return CharacterIdentity.KeepTitle(ch, known);
    }

    private async Task RecheckCombatAsync(string key, long known)
    {
        var stop = life.ApplicationStopping;   // 앱을 끄면 재확인도 멈춘다
        try
        {
            long best = 0;
            for (var i = 0; i < 2; i++)
            {
                await Task.Delay(options.CombatRecheckDelay, stop);
                q.Invalidate("get_my_info");
                var r = await q.Get<CharacterInfo>("get_my_info", stop);
                if (!r.Ok || r.Value == null || snapshots.ResolveKey(r.Value, state.Currencies) != key) continue;   // 읽지 못했거나 캐릭터가 바뀜
                var now = r.Value.CombatScore?.Value ?? 0;
                if (now >= known) { best = now; break; }
                best = Math.Max(best, now);
            }
            if (best > 0 && best < known) { guard.ConfirmLow(key, best); log.LogInformation("전투력 {Known} → {Now}: 다시 읽어도 같아 실제 값으로 받아들입니다 ({Key})", known, best, key); }
            await HeaderAsync(stop);   // 받아들인 값으로 화면을 갱신한다 (SSE header)
        }
        catch (OperationCanceledException) { }
        catch (Exception ex)
        {
            log.LogWarning(ex, "전투력 재확인 실패");
        }
        finally
        {
            guard.EndRecheck(key);
        }
    }

    public async Task<CliData<object>> HeaderAsync(CancellationToken ct)
    {
        var tCh = q.Get<CharacterInfo>("get_my_info", ct);
        var tAct = q.Get<ActivityInfo>("get_activity", ct);
        var tEnv = q.Get<EnvironmentInfo>("get_current_environment", ct);
        await Task.WhenAll(tCh, tAct, tEnv);
        var (ch, act, env) = (tCh.Result, tAct.Result, tEnv.Result);
        if (!ch.Ok) return new CliData<object>(null, ch.Failure, ch.FetchedAt);

        // 캐릭터 선택창: 서버·직업이 비고 레벨 0인 정보가 들어온다. 캐릭터로 치지 않고 마지막 실제 캐릭터를 흐리게 보여 준다.
        if (!SnapshotManager.IsRealCharacter(ch.Value))
        {
            if (state.Character is not { } last)
                return new CliData<object>(null, new CliFailure(CliFailureKind.Failed, "캐릭터를 선택하는 중입니다. 게임에서 캐릭터를 고르면 보입니다."), ch.FetchedAt);
            var emptySnap = new CharacterSnapshot();
            var held = BuildHeader(last, state.CurrentKey ?? CharacterKey(last), state.Activity, state.Environment, new SessionDelta(emptySnap, emptySnap), selecting: true);
            hub.Broadcast("header", held);
            return new CliData<object>(held, null, ch.FetchedAt);
        }
        // 같은 서버·직업의 캐릭터가 여럿일 수 있다: 이전 읽기와 달라 보이면 재화(데카·M캐시)를 새로 읽어 어느 캐릭터인지 정한다
        var key = await ResolveKeyAsync(ch.Value!, ct);
        if (ch.Value != null) ch = ch with { Value = Stabilize(ch.Value, key) };

        // 캐릭터가 바뀌었으면 캐시된 재화·미션은 이전 캐릭터 것이다: 새 캐릭터의 세션 기준값에 쓰지 않고 재화 캐시를 비운다
        var switched = state.Character != null && (state.CurrentKey ?? CharacterKey(state.Character)) != key;
        if (switched)
        {
            q.Invalidate("get_currencies", "get_daily_missions");
            state.ClearPerCharacter();
        }
        state.UpdateHeader(ch.Value, act.Value, env.Value);
        if (state.CurrentKey != null && state.CurrentKey != key) CaptureLoginBaseline(key);   // 접속 직후 몇 분은 게임이 은동전·마족 공물을 덜 알려 준다: 접속 전 기록을 기준으로 남긴다
        state.SetCurrentKey(key);
        if (!switched && IsMixedRead(key))
        {
            // 캐릭터를 바꾼 직후: 재화는 새 캐릭터 것인데 캐릭터 정보는 아직 이전 캐릭터다. 이전 캐릭터 기록을 더럽히지 않고 곧 다시 읽는다.
            var none = new CharacterSnapshot();
            var heldDto = BuildHeader(ch.Value!, key, act.Value, env.Value, new SessionDelta(none, none));   // 퀘스트는 이전 캐릭터 것일 수 있어 뺀다
            hub.Broadcast("header", heldDto);
            return new CliData<object>(heldDto, null, ch.FetchedAt);
        }
        var delta = snapshots.UpdateSnapshot(ch.Value, switched ? null : state.Currencies?.ToList(), switched ? null : state.DailyMissions?.ToList(), key);
        var dto = BuildHeader(ch.Value!, key, act.Value, env.Value, delta);
        hub.Broadcast("header", dto);
        return new CliData<object>(dto, null, ch.FetchedAt);
    }

    /// <summary>접속 직후의 은동전·마족 공물 기준: 접속 시각과 접속 전 마지막 기록(보유량·본 시각)</summary>
    private readonly System.Collections.Concurrent.ConcurrentDictionary<string, (DateTime Since, long Silver, long Tribute, DateTime LastSeenUtc)> _login = new();
    /// <summary>게임은 접속 후 몇 분 동안(관찰: 최대 약 3분) 오프라인 충전분이 아직 반영되지 않은 은동전·마족 공물을 준다. 이 시간 동안은 예상값이 더 크면 그것을 쓴다.</summary>
    private static readonly TimeSpan LoginGrace = TimeSpan.FromMinutes(10);

    private void CaptureLoginBaseline(string key)
    {
        var p = snapshots.GetAllProfiles().FirstOrDefault(x => x.CharacterKey == key);
        if (p?.History.LastOrDefault() is not { } last) { _login.TryRemove(key, out _); return; }
        _login[key] = (DateTime.UtcNow, last.SilverCoin, last.DemonTribute, p.LastSeen.ToUniversalTime());
        _graceFirst.Keys.Where(k => k.StartsWith(key + "|")).ToList().ForEach(k => _graceFirst.TryRemove(k, out _));
    }

    /// <summary>접속한 지 얼마 안 된 캐릭터면, 접속 전 기록으로 예상한 값이 지금 읽은 값보다 클 때 그 예상값을 쓴다.</summary>
    private readonly System.Collections.Concurrent.ConcurrentDictionary<string, long> _graceFirst = new();

    private CoinState WithLoginGrace(CoinState read, string key, string kind, DateTime nowUtc, Func<long, DateTime, CoinState> forecast, Func<(DateTime Since, long Silver, long Tribute, DateTime LastSeenUtc), long> held)
    {
        if (!_login.TryGetValue(key, out var lg) || nowUtc - lg.Since > LoginGrace) return read;
        var first = _graceFirst.GetOrAdd(key + "|" + kind, read.Held);
        return CoinForecast.AfterLogin(read, first, held(lg), forecast(held(lg), lg.LastSeenUtc));
    }

    /// <summary>캐시된 재화가 지금 캐릭터(key)가 아니라 다른 캐릭터의 것으로 보이면 true. 캐릭터 정보·재화 캐시를 비워 다시 읽게 한다.</summary>
    private bool IsMixedRead(string key)
    {
        if (state.Currencies == null || !snapshots.WalletBelongsToOther(key, state.Currencies)) return false;
        q.Invalidate("get_my_info", "get_currencies");
        state.ClearPerCharacter();
        return true;
    }

    /// <summary>지금 읽은 캐릭터의 기록 이름. 직전 읽기와 같아 보이면 그대로, 아니면 재화를 새로 읽어 정한다 (CharacterIdentity).</summary>
    private async Task<string> ResolveKeyAsync(CharacterInfo ch, CancellationToken ct)
    {
        if (state.CurrentKey is { } known && CharacterIdentity.SameReading(state.Character, ch)) return known;
        var before = state.Currencies;
        q.Invalidate("get_currencies");
        var cr = await q.Get<List<CurrencyItem>>("get_currencies", ct);
        // 주↔부직업 전환은 골드·데카·M캐시가 그대로이므로 다른 캐릭터로 접속한 것이 아니다
        return snapshots.DetectJobSwap(state.CurrentKey, ch, cr.Ok ? cr.Value : null, before)
            ?? snapshots.ResolveKey(ch, cr.Ok ? cr.Value : null);
    }

    /// <summary>지금 있는 지역이 레이드·어비스·요일 던전이면 "진행 중" 표시 정보(종류, 이름). 아니면 null.</summary>
    internal static object? InProgressOf(HomeworkCatalog catalog, EnvironmentInfo? env)
    {
        var def = catalog.FindByArea(env?.GameSpaceDisplayName);
        if (def == null) return null;
        var kind = def.Category switch { "raid" => "레이드", "abyss" => "어비스", "fieldBoss" => "필드 보스", _ => "요일 던전" };
        return new { kind, title = def.Title };
    }

    /// <summary>
    /// 게임이 로딩·전환 중에 가방 무게를 터무니없이 주는 때가 있다(최대치 3.4e38, 현재 0): 그 값은 "정보 없음"으로 보고 그대로 보여 주지 않는다.
    /// 실제 최대 무게는 수백~수천이다.
    /// </summary>
    internal static bool SaneWeight(VitalsInfo? v) => v != null && v.IsWeightSane();

    private object BuildHeader(CharacterInfo ch, string key, ActivityInfo? act, EnvironmentInfo? env, SessionDelta delta, bool selecting = false)
    {
        var v = ch.Vitals;
        var pct = v is { WeightMax: > 0 } ? v.WeightCurrent / v.WeightMax * 100 : 0;
        var profile = snapshots.GetProfileByKey(key);
        var lastRec = profile?.History.LastOrDefault();
        return new
        {
            characterKey = key,
            selecting,   // 캐릭터 선택창: 아래 값은 마지막으로 본 캐릭터의 것이다
            character = new
            {
                realm = ch.RealmName, job = ch.JobName, level = ch.Level, title = ch.Title,
                nickname = string.IsNullOrWhiteSpace(profile?.CustomName) ? null : profile!.CustomName,
                combatScore = ch.CombatScore?.Value ?? 0, combatDelta = delta.CombatScoreDiff,
            },
            // 4대 점수 (WPF판 v1.2.0): 전투력·마도저항은 세션 변화량 포함
            scores = new
            {
                combat = ch.CombatScore?.Value ?? 0, combatDelta = delta.CombatScoreDiff,
                mdef = ch.ArcaneResistance?.Value ?? 0, mdefDelta = delta.ArcaneResistanceDiff,
                living = ScoreReading.OrLast(ch.LivingScore?.Value, lastRec?.LivingScore), attract = ScoreReading.OrLast(ch.AttractivenessScore?.Value, lastRec?.AttractivenessScore),
            },
            rankBadge = rankings.NameBadgeOf(key),   // 인게임 딱지 예측(색 = 가장 높은 등급, 숫자 = 그 등급에 든 분류 수). 못 받으면 null
            autoWatching = autoWatch.InInstance(),   // 레이드·어비스 안이라 오토 의심을 보는 중: 화면이 "주변" 탭을 "파티"로 바꾸고 색을 달리한다
            inProgress = InProgressOf(homework.Catalog, env),
            activity = new { text = GameStateCache.DescribeActivity(act), inCombat = act?.IsInCombat ?? false, canStop = act?.CanStop() ?? false },
            location = new
            {
                channel = env?.ChannelName, space = env?.GameSpaceDisplayName, weather = env?.Weather,
                erinn = DisplayFormat.ErinnTime(env?.ErinnNow),
            },
            weight = !SaneWeight(v) ? null : new
            {
                current = Math.Round(v!.WeightCurrent, 1), max = v.WeightMax, pct = Math.Round(pct, 1),
                level = WeightLevel(pct), delta = Math.Round(delta.WeightDiff, 1),
            },
            session = new { gold = delta.GoldDiff, wings = delta.WingsDiff, nyang = delta.NyangDiff, dailyMissions = delta.MissionDiff },
        };
    }

    public async Task<CliData<object>> CharacterAsync(CancellationToken ct)
    {
        var tCh = q.Get<CharacterInfo>("get_my_info", ct);
        var tAct = q.Get<ActivityInfo>("get_activity", ct);
        await Task.WhenAll(tCh, tAct);
        if (!tCh.Result.Ok) return new CliData<object>(null, tCh.Result.Failure, tCh.Result.FetchedAt);
        var character = tCh.Result.Value;
        // 캐릭터를 바꾼 직후 헤더보다 먼저 불리면 CurrentKey는 아직 이전 캐릭터다: 헤더와 같은 방법으로 캐릭터를 정한 뒤 전투력을 확인한다
        if (SnapshotManager.IsRealCharacter(character)) character = Stabilize(character!, await ResolveKeyAsync(character!, ct));
        return new CliData<object>(new { character, activity = tAct.Result.Value }, null, tCh.Result.FetchedAt);
    }

    public async Task<CliData<object>> InventoryAsync(CancellationToken ct)
    {
        var tCh = q.Get<CharacterInfo>("get_my_info", ct);
        var tItems = q.Get<List<ItemData>>("get_items", ct);
        await Task.WhenAll(tCh, tItems);
        if (!tItems.Result.Ok) return new CliData<object>(null, tItems.Result.Failure, tItems.Result.FetchedAt);

        var items = tItems.Result.Value ?? new();
        // 이번 접속의 개수 변화: 위치(가방·계정 창고·캐릭터 창고)별로 처음 본 개수와 지금 개수의 차이. 늘어나면 +, 퀘스트 등으로 줄면 −.
        static string DeltaKey(ItemData i) => NormalizeLocation(i.Location) + "|" + i.DisplayName;
        var totals = items.GroupBy(DeltaKey).ToDictionary(g => g.Key, g => g.Sum(i => i.Count));
        var baseline = _bagBaselines.GetOrAdd(state.CurrentKey ?? CharacterKey(tCh.Result.Value), _ => new Dictionary<string, int>(totals));
        // 다 써서 목록에서 사라진 아이템도 0개로 남겨 줄어든 만큼 보이게 한다(목록 전체가 비어 온 때는 읽기 실패로 보고 만들지 않는다)
        var used = items.Count == 0 ? new() : baseline.Where(e => e.Value > 0 && !totals.ContainsKey(e.Key)).ToList();

        var v = tCh.Result.Value?.Vitals;
        var pct = v is { WeightMax: > 0 } ? v.WeightCurrent / v.WeightMax * 100 : 0;
        return new CliData<object>(new
        {
            weight = !SaneWeight(v) ? null : new { current = Math.Round(v!.WeightCurrent, 1), max = v.WeightMax, pct = Math.Round(pct, 1), level = WeightLevel(pct) },
            items = items.Select(i => new
            {
                location = NormalizeLocation(i.Location), name = i.DisplayName, category = i.CategoryName, count = i.Count, locked = i.IsLocked,
                favorite = favorites.IsItem(i.DisplayName),
                sessionDelta = totals[DeltaKey(i)] - baseline.GetValueOrDefault(DeltaKey(i)),
            }).Concat(used.Select(e =>
            {
                var cut = e.Key.IndexOf('|');
                var name = e.Key[(cut + 1)..];
                return new { location = e.Key[..cut], name, category = "", count = 0, locked = false, favorite = favorites.IsItem(name), sessionDelta = -e.Value };
            })),
        }, null, tItems.Result.FetchedAt);
    }

    public async Task<CliData<object>> CurrenciesAsync(CancellationToken ct)
    {
        var r = await q.Get<List<CurrencyItem>>("get_currencies", ct);
        if (!r.Ok) return new CliData<object>(null, r.Failure, r.FetchedAt);
        if (state.CurrentKey is { } curKey && snapshots.WalletBelongsToOther(curKey, r.Value))
        {
            // 위 헤더와 같은 경우: 캐릭터 정보가 따라올 때까지 기록하지 않는다
            q.Invalidate("get_my_info", "get_currencies");
            return new CliData<object>(new { items = r.Value, session = new { gold = 0L, wings = 0L, nyang = 0L } }, null, r.FetchedAt);
        }
        state.UpdateCurrencies(r.Value);
        ObserveWallet(r.Value);   // 계정 공통 재화(데카·M캐시·길드 토큰 …)의 최신 값을 그 계정에 기록한다
        _ = ObserveStorageAsync(r.Value);   // 계정 창고에 든 재화(응답이 커서 기다리지 않고 따로 읽는다)
        var delta = snapshots.UpdateSnapshot(state.Character, r.Value, state.DailyMissions?.ToList(), state.CurrentKey);
        return new CliData<object>(new
        {
            items = r.Value,
            session = new { gold = delta.GoldDiff, wings = delta.WingsDiff, nyang = delta.NyangDiff },
        }, null, r.FetchedAt);
    }

    public async Task<CliData<object>> MissionsAsync(CancellationToken ct)
    {
        var tD = q.Get<List<MissionItem>>("get_daily_missions", ct);
        var tW = q.Get<List<MissionItem>>("get_weekly_missions", ct);
        await Task.WhenAll(tD, tW);
        if (!tD.Result.Ok) return new CliData<object>(null, tD.Result.Failure, tD.Result.FetchedAt);
        state.UpdateDailyMissions(tD.Result.Value);
        return new CliData<object>(new { daily = Progress(tD.Result.Value), weekly = Progress(tW.Result.Value) }, null, tD.Result.FetchedAt);

        static object Progress(List<MissionItem>? list) => new
        {
            done = list?.Count(m => m.IsCompleted || (m.GoalCount > 0 && m.CurrentCount >= m.GoalCount)) ?? 0,
            total = list?.Count ?? 0,
            items = list ?? new(),
        };
    }

    public async Task<CliData<object>> LifeAsync(CancellationToken ct)
    {
        var tA = q.Get<AlteringWorksResponse>("get_altering_works", ct);
        var tG = q.Get<GatherableResponse>("get_gatherable_items", ct);
        var tI = q.Get<List<ItemData>>("get_items", ct);
        await Task.WhenAll(tA, tG, tI);
        if (!tA.Result.Ok && !tG.Result.Ok) return new CliData<object>(null, tA.Result.Failure, tA.Result.FetchedAt);

        state.UpdateGatherables(tG.Result.Value?.Items);
        var bag = (tI.Result.Value ?? new()).Where(i => IsBag(i.Location)).GroupBy(i => i.DisplayName).ToDictionary(g => g.Key, g => g.Sum(i => i.Count));
        return new CliData<object>(new
        {
            works = tA.Result.Value?.Works?.Select(w =>
            {
                var kind = workKinds.Classify(w.DisplayName, w.FacilityName);
                if (kind == WorkKinds.Other && w.DisplayName != null && _unclassifiedWorks.TryAdd(w.DisplayName, 0))
                    log.LogInformation("가공 분류표에 없는 가공품: {Name} (작업대 {Facility}) — work_categories.override.json에 더하면 분류됩니다", w.DisplayName, w.FacilityName);
                return new
                {
                    name = w.DisplayName, facility = w.FacilityName, remainingSeconds = w.RemainingSeconds,
                    done = w.IsCompleted || w.RemainingSeconds <= 0, remainingText = DisplayFormat.RemainingTime(w.RemainingSeconds),
                    kind, kindLabel = workKinds.LabelOf(kind),
                };
            }),
            gatherables = tG.Result.Value?.Items?.Select(g => new { name = g.DisplayName, toolOk = g.ToolOk, inBag = bag.GetValueOrDefault(g.DisplayName), favorite = favorites.IsGather(g.DisplayName) }),
            // 생활 스킬(지금 접속한 캐릭터, 헤더를 읽을 때 갱신된 값). 레벨이 높은 것부터
            skills = state.Character?.LivingSkills?.Where(s => !string.IsNullOrWhiteSpace(s.DisplayName)).OrderByDescending(s => s.Level).ThenByDescending(s => s.Exp)
                .Select(s => new { name = s.DisplayName, level = s.Level, exp = s.Exp, maxExp = s.MaxExp }),
        }, null, tA.Result.FetchedAt);
    }

    private static object RudeView(RudeEntry e, bool unsure) => new { id = e.Id, memo = e.Memo, realm = e.Realm, job = e.Job, title = e.Title, markedAt = e.MarkedAt, count = e.Count, unsure };

    private IEnumerable<object> Gone(List<(WatchedPlayer P, AutoSuspect? Left)> list)
    {
        var marks = rude.Match(list.Select(x => new NearPcItem(x.P.Realm, x.P.Title, 0, x.P.Level, x.P.Job, x.P.CombatScore, false, false, false, false, LivingScore: x.P.Living, AttractivenessScore: x.P.Attract)).ToList(), follow: false);
        return list.Select((x, i) => new
        {
            reason = x.Left?.Reason.ToString().ToLowerInvariant(),   // missing(안 보임) / deserter(탈주) / null(끝까지 함께함)
            job = x.P.Job, realm = x.P.Realm, level = x.P.Level, combatScore = x.P.CombatScore, title = x.P.Title,
            seconds = (int)(x.Left?.For.TotalSeconds ?? 0), intensity = Math.Round(x.Left?.Intensity ?? 0, 2),
            living = x.P.Living, attract = x.P.Attract, rude = marks[i] is { } m ? RudeView(m.Entry, m.Unsure) : null,
        }).ToList();
    }

    public async Task<CliData<object>> NearbyAsync(CancellationToken ct)
    {
        var r = await q.Get<List<NearPcItem>>("get_near_pcs", ct);
        if (!r.Ok) return new CliData<object>(null, r.Failure, r.FetchedAt);
        var my = state.Character?.CombatScore?.Value ?? 0;
        // 정렬(2026-10-24 승운): 던전(레이드·어비스 포함)이면 전투력 높은 순, 던전이 아니면(마을 등) 가까운 순
        var inDungeon = autoWatch.InInstance() || state.Activity?.Dungeon is { } dg && (dg.IsInside || dg.IsCleared);
        var ranked = (inDungeon
            ? NearbyRanker.Rank(r.Value, my).OrderByDescending(e => e.Pc.CombatScore).ThenBy(e => e.Pc.Distance)
            : NearbyRanker.Rank(r.Value, my).OrderBy(e => e.Pc.Distance).ThenByDescending(e => e.Pc.CombatScore)).ToList();
        if (autoWatch.InInstance()) autoWatch.Observe(DateTimeOffset.UtcNow, true, r.Value);   // 화면이 읽은 값도 평소 주기에 보탠다(추가 호출 없음)
        var suspects = autoWatch.Suspects();
        var absent = (Func<AutoSuspect, bool>)(x => x.Reason is AutoSuspicionReason.Missing or AutoSuspicionReason.Deserter);   // 안 보이는 사람(탈주 포함)은 목록에 없어 따로 보인다
        var present = suspects.Where(x => !absent(x)).ToDictionary(x => x.Key);
        // 지금 목록에 없는 사람: 던전 안이면 한동안 안 보이는 사람, 나온 뒤면 마지막 던전에서 만난 사람(FR-DT-37). 둘 다 그 자리에서 비매너로 찜할 수 있다
        var here = ranked.Select(e => WatchedPlayer.KeyOf(e.Pc)).ToHashSet();
        var recent = encounters.Inside || autoWatch.InInstance() ? [] : encounters.Recent(DateTimeOffset.UtcNow).Where(x => !here.Contains(WatchedPlayer.KeyOf(x.Pc))).Select(x => (WatchedPlayer.From(x.Pc), x.Left)).ToList();
        var hist = autoWatch.History;
        var rudes = rude.Match(ranked.Select(e => e.Pc).ToList());
        var sameCount = ranked.Select(e => WatchedPlayer.HistoryKey(e.Pc.RealmName, e.Pc.JobName, e.Pc.Title)).Where(k => k != null).GroupBy(k => k!).ToDictionary(g => g.Key, g => g.Count());
        return new CliData<object>(new
        {
            count = ranked.Count,
            inDungeon,
            myCombatScore = my,
            myRealm = state.Character?.RealmName,   // 화면은 서버가 다른 사람에게만 "직업 (서버)"로 서버를 붙인다
            // 오토 의심 표식: 상황 파악을 못 하는 듯한 사람 — 누워 있음(lying)·혼자 전투 안 함(idle)·혼자 연주(playing)·혼자 멀리(far) / 함께 보이다가 사라진 사람(missing, 목록에 없어 따로 준다).
            // seconds = 조건이 이어진 초 카운터, intensity = 짙기 0..1 (기준을 넘으면 켜지고 점점 짙어진다. 풀리면 목록에서 바로 빠진다)
            missing = Gone(suspects.Where(absent).Select(x => (x.Player, (AutoSuspect?)x)).ToList()),
            recent = Gone(recent),
            rudeList = rude.All().Select(e => RudeView(e, false)),
            players = ranked.Select((e, i) => new
            {
                autoSuspect = present.TryGetValue(WatchedPlayer.KeyOf(e.Pc), out var sus) ? new { reason = sus.Reason.ToString().ToLowerInvariant(), seconds = (int)sus.For.TotalSeconds, intensity = Math.Round(sus.Intensity, 2) } : null,
                // 오토 이력 버튼: markable = 칭호가 있고 한 화면에 같은 표식이 하나뿐이라 구분 가능, history = 이미 이력에 있음
                autoHistory = WatchedPlayer.HistoryKey(e.Pc.RealmName, e.Pc.JobName, e.Pc.Title) is { } hk && hist != null && hist.Has(hk),
                markable = hist != null && WatchedPlayer.HistoryKey(e.Pc.RealmName, e.Pc.JobName, e.Pc.Title) is { } mk && sameCount.GetValueOrDefault(mk) == 1,
                rude = rudes[i] is { } rm ? RudeView(rm.Entry, rm.Unsure) : null,
                title = e.Pc.Title, realm = e.Pc.RealmName, job = e.Pc.JobName, level = e.Pc.Level, combatScore = e.Pc.CombatScore,
                distance = Math.Round(e.Pc.Distance, 1), inCombat = e.Pc.IsInCombat, relation = e.Relation, relationLabel = e.RelationLabel,
                isStronger = e.IsStronger,
                living = e.Pc.LivingScore, attract = e.Pc.AttractivenessScore,
                clothes = e.Pc.ClothesCount, colors = e.Pc.ColorCount, robe = e.Pc.IsRobeWeared, hood = e.Pc.IsHoodOn, weaponHidden = e.Pc.IsWeaponHidden,
                performing = e.Pc.Performance is { IsPlaying: true } pf ? new { title = pf.MusicTitle, remaining = pf.RemainingSeconds is { } rs ? (int?)Math.Max(0, (int)Math.Round(rs)) : null, channels = pf.ChannelCount } : null,
            }),
        }, null, r.FetchedAt);
    }

    /// <summary>기록에 있는 캐릭터인가 (멤버십·계정 지정 같은 요청의 대상 확인)</summary>
    public bool IsKnownCharacter(string key) => snapshots.GetAllProfiles().Any(p => p.CharacterKey == key);

    /// <summary>지금 접속 중인 캐릭터인가 (접속 중인 캐릭터는 지울 수 없다: 곧바로 다시 기록된다)</summary>
    public bool IsCurrentCharacter(string key) => state.Character is { } c && SnapshotManager.IsRealCharacter(c) && (state.CurrentKey ?? CharacterKey(c)) == key;

    /// <summary>캐릭터 기록과 계정 정보를 지운다. 기록에 없으면 false.</summary>
    public bool RemoveCharacter(string key)
    {
        if (!snapshots.RemoveCharacter(key)) return false;
        // 계정 정보를 못 지워도(파일 잠김 등) 응답 형태는 그대로다: 기록은 이미 지웠으므로 경고만 남긴다
        if (!accounts.Update(d => { AccountGrouper.RemoveCharacter(d, key); return true; }))
            log.LogWarning("캐릭터 {Key}의 기록은 지웠지만 계정 정보를 갱신하지 못했습니다(accounts.json을 읽거나 쓸 수 없음).", key);
        ForExtras(key, () => charWallet.RemoveCharacter(key), () => customHomework.RemoveCharacter(key));
        return true;
    }

    /// <summary>합치기 뒤처리: 합치기(CharacterMerger)가 다루지 않는 웹앱 전용 값(재화·키우기 모드·사용자지정 체크)을 옮긴다.</summary>
    public void MoveCharacterExtras(string from, string into) =>
        ForExtras(from, () => charWallet.MoveCharacter(from, into), () => customHomework.MoveCharacter(from, into));

    /// <summary>캐릭터 기록은 이미 바뀌었으므로 여기서 저장에 실패해도 경고만 남긴다.</summary>
    private void ForExtras(string key, Func<bool> wallet, Action custom)
    {
        if (!wallet()) log.LogWarning("캐릭터 {Key}의 재화·키우기 모드 표시를 저장하지 못했습니다.", key);
        try { custom(); }
        catch (IOException ex) { log.LogWarning(ex, "캐릭터 {Key}의 사용자지정 체크를 저장하지 못했습니다.", key); }
    }

    /// <summary>지금 접속한 캐릭터가 읽은 재화 중 계정 공통인 것을 그 계정의 최신 값으로 남긴다. 캐릭터를 모르면 하지 않는다.</summary>
    private void ObserveWallet(IReadOnlyList<CurrencyItem>? currencies)
    {
        if (currencies == null || state.Character is not { } ch || !SnapshotManager.IsRealCharacter(ch)) return;
        var key = state.CurrentKey ?? CharacterKey(ch);
        var profile = snapshots.GetAllProfiles().FirstOrDefault(p => p.CharacterKey == key);
        var by = string.IsNullOrWhiteSpace(profile?.CustomName) ? $"{ch.RealmName} {ch.JobName}" : profile!.CustomName;
        wallet.Observe(AccountGrouper.AccountOf(accounts.Snapshot(), key), currencies, by);
        if (ch.Vitals is { } vit && vit.IsWeightSane()) charWallet.ObserveWeightMax(key, vit.WeightMax);   // 전체 탭 카드의 가방 무게 %
        charWallet.Observe(key, currencies, by);   // 캐릭터마다 다른 재화(골드·은동전·토큰 …)는 그 캐릭터의 값으로
    }

    private long _storageTick;
    private async Task ObserveStorageAsync(IReadOnlyList<CurrencyItem>? currencies)
    {
        if (currencies == null || state.Character is not { } ch || !SnapshotManager.IsRealCharacter(ch)) return;
        var now = Environment.TickCount64;
        if (now - Interlocked.Read(ref _storageTick) < 60_000) return;   // get_items는 응답이 커서 1분에 한 번만
        Interlocked.Exchange(ref _storageTick, now);
        try
        {
            var key = state.CurrentKey ?? CharacterKey(ch);
            var r = await q.Get<List<ItemData>>("get_items", CancellationToken.None);
            if (!r.Ok || r.Value is not { Count: > 0 } items) return;
            var names = currencies.Select(c => c.DisplayName?.Trim() ?? "").Where(n => n.Length > 0).ToHashSet(StringComparer.Ordinal);
            var profile = snapshots.GetAllProfiles().FirstOrDefault(p => p.CharacterKey == key);
            var by = string.IsNullOrWhiteSpace(profile?.CustomName) ? $"{ch.RealmName} {ch.JobName}" : profile!.CustomName;
            charWallet.ObserveStorage(AccountGrouper.AccountOf(accounts.Snapshot(), key), StorageCurrencies.Compute(items, names), by);
        }
        catch (Exception ex) { log.LogDebug(ex, "창고 재화 읽기 실패 (이전 값으로 보여 줍니다)"); }
    }

    /// <summary>모든 캐릭터가 마지막으로 읽은 캐릭터별 재화 (캐릭터 키 → 읽은 시각·재화 이름과 보유량). 재화 탭이 계정 표와 합쳐 보인다.</summary>
    public object CharacterWallets() => new
    {
        characters = charWallet.Snapshot().ToDictionary(kv => kv.Key, kv => new { at = new DateTimeOffset(DateTime.SpecifyKind(kv.Value.AtUtc, DateTimeKind.Utc)), items = kv.Value.Items }),
        storage = charWallet.StorageSnapshot().ToDictionary(kv => kv.Key, kv => new { at = new DateTimeOffset(DateTime.SpecifyKind(kv.Value.AtUtc, DateTimeKind.Utc)), items = kv.Value.Items }),
    };

    /// <summary>지금 접속 중인 캐릭터를 읽어 기록에 남긴다(헤더 + 재화). 캐릭터 선택창이면 아무것도 남기지 않는다.</summary>
    public async Task RecordNowAsync(CancellationToken ct)
    {
        var h = await HeaderAsync(ct);
        if (h.Ok && SnapshotManager.IsRealCharacter(state.Character)) await CurrenciesAsync(ct);
    }

    /// <summary>
    /// 내 캐릭터 전체 현황 (FR-AL): 화면이 열려 있는 동안 지금 캐릭터의 값을 새로 읽어 기록한 뒤 현황을 만든다.
    /// </summary>
    public async Task<object> CharactersAsync(CancellationToken ct)
    {
        try { await RecordNowAsync(ct); }
        catch (OperationCanceledException) { throw; }
        catch (Exception ex) { log.LogDebug(ex, "전체 현황 갱신 중 읽기 실패 (기록된 값으로 보여 줍니다)"); }
        return Characters();
    }

    /// <summary>
    /// 내 캐릭터 전체 현황: 캐릭터 기록(마지막으로 본 값)을 계정별로 묶는다. 게임은 지금 접속한 캐릭터만 알려 주므로
    /// 지금 캐릭터는 실시간 값, 나머지는 마지막으로 관찰한 값이다. 같은 계정은 데카·M캐시가 같았던 적이 있는 캐릭터끼리 묶는다.
    /// 은동전·마족 공물은 마지막으로 본 값에서 시간이 지난 만큼 충전된 예상 보유량이다 (CoinForecast).
    /// </summary>
    /// <summary>지금 로그인한 계정의 캐릭터 키들 (서버 순위 북마크릿이 이 계정만 조회한다).</summary>
    public IReadOnlySet<string> ActiveAccountKeys()
    {
        var currentKey = state.Character is { } cur && SnapshotManager.IsRealCharacter(cur) ? state.CurrentKey ?? CharacterKey(cur) : null;
        var chars = snapshots.GetAllProfiles()
            .Where(p => !(p.RealmName == "에린" && p.JobName == "밀레시안") && p.History.Any(h => h.Level > 0))
            .Select(p => (p.CharacterKey, p.LastSeen.ToUniversalTime())).ToList();
        return ActiveAccount.KeysOf(accounts.Snapshot(), chars, currentKey);
    }

    private IReadOnlyList<SharedCurrencyView> WalletView(string id, CharCard reference)
    {
        var w = wallet.Get(id);
        return SharedCurrencies.Ordered(w?.Items ?? new Dictionary<string, long> { ["M캐시"] = reference.MCash, ["데카"] = reference.Deca });
    }

    private DateTimeOffset WalletAt(string id, CharCard reference) =>
        wallet.Get(id) is { } w ? new DateTimeOffset(DateTime.SpecifyKind(w.AtUtc, DateTimeKind.Utc)) : new DateTimeOffset(DateTime.SpecifyKind(reference.LastSeenUtc, DateTimeKind.Utc));

    public object Characters()
    {
        var nowUtc = DateTime.UtcNow;
        var currentKey = state.Character is { } cur && SnapshotManager.IsRealCharacter(cur) ? state.CurrentKey ?? CharacterKey(cur) : null;
        var profiles = snapshots.GetAllProfiles()
            .Where(p => !(p.RealmName == "에린" && p.JobName == "밀레시안") && p.History.Any(h => h.Level > 0))   // 캐릭터 선택창에서 생긴 옛 가짜 기록은 숨긴다
            .ToList();

        // 같은 계정 묶기: 한 번 묶이면 이후 값이 어긋나도 유지된다
        var histories = profiles.Select(p => new CharacterCurrencyHistory(p.CharacterKey,
            p.History.TakeLast(400).Select(h => (h.Deca, h.MCash)).Distinct().ToList())).ToList();
        accounts.Update(d => AccountGrouper.Reconcile(d, histories));
        var data = accounts.Snapshot();
        ObserveWallet(state.Currencies);   // 방금 묶인 계정 id로도 기록한다

        var hwStatus = homework.GetAutoStatuses(profiles.Select(p => p.CharacterKey));
        var bossStatus = homework.GetFieldBossStatuses(profiles.Select(p => p.CharacterKey));
        var cards = profiles.Select(p =>
        {
            var last = p.History.LastOrDefault();
            var live = p.CharacterKey == currentKey ? state.Character : null;
            var curr = live != null ? state.Currencies : null;
            long Cur(string[] names, long? prev) => curr?.FirstOrDefault(c => names.Contains(c.DisplayName))?.Amount ?? prev ?? 0;
            var lastSeenUtc = live != null ? nowUtc : p.LastSeen.ToUniversalTime();
            return new CharCard(
                p.CharacterKey, p.RealmName, p.JobName, string.IsNullOrWhiteSpace(p.CustomName) ? null : p.CustomName, live != null,
                live?.Level ?? last?.Level ?? 0, live?.Title ?? last?.Title ?? "",
                live?.CombatScore?.Value ?? last?.CombatScore ?? 0, live?.ArcaneResistance?.Value ?? last?.ArcaneResistance ?? 0,
                ScoreReading.OrLast(live?.LivingScore?.Value, last?.LivingScore), ScoreReading.OrLast(live?.AttractivenessScore?.Value, last?.AttractivenessScore),
                Cur(new[] { "골드" }, last?.Gold), Cur(new[] { "데카" }, last?.Deca), Cur(new[] { "M캐시", "M캐쉬" }, last?.MCash),
                Cur(new[] { "은동전" }, last?.SilverCoin), Cur(new[] { "마족 공물", "마족공물" }, last?.DemonTribute), lastSeenUtc, StatsOf(live, p.History),
                live?.Vitals is { } lv && lv.IsWeightSane() ? lv.WeightCurrent : last?.WeightCurrent ?? 0,
                live?.Vitals is { } mv && mv.IsWeightSane() ? mv.WeightMax : charWallet.WeightMaxOf(p.CharacterKey));
        }).ToList();

        var groups = cards.GroupBy(c => AccountGrouper.AccountOf(data, c.Key)).Select(g =>
        {
            var id = g.Key;
            var member = AccountGrouper.IsMember(data, id, nowUtc);
            var reference = g.OrderByDescending(c => c.LastSeenUtc).First();   // 가장 최근에 본 캐릭터의 값이 계정의 최신 값이다
            data.Accounts.TryGetValue(id, out var info);
            var members = g.OrderByDescending(c => c.Combat).Select(c =>
            {
                var silverPhase = coinPhase.PhaseOf(c.Key, CoinKind.Silver);
                var tributePhase = coinPhase.PhaseOf(c.Key, CoinKind.Tribute);
                var silver = CoinForecast.Silver(c.Silver, c.LastSeenUtc, nowUtc, member, silverPhase);
                var tribute = CoinForecast.Tribute(c.Tribute, c.LastSeenUtc, nowUtc, member, tributePhase);
                var autoGrow = charWallet.IsAutoGrow(c.Key);
                if (autoGrow && !c.IsCurrent)
                {
                    // 키우기 모드가 미접속 중에 쓴다: 예상값은 상한일 뿐이라 가득 경고를 하지 않는다
                    silver = silver with { Level = CoinLevel.Ok };
                    tribute = tribute with { Level = CoinLevel.Ok };
                }
                if (c.IsCurrent && !autoGrow)
                {
                    silver = WithLoginGrace(silver, c.Key, "s", nowUtc, (h, seen) => CoinForecast.Silver(h, seen, nowUtc, member, silverPhase), l => l.Silver);
                    tribute = WithLoginGrace(tribute, c.Key, "t", nowUtc, (h, seen) => CoinForecast.Tribute(h, seen, nowUtc, member, tributePhase), l => l.Tribute);
                }
                var stale = g.Count() > 1 && c.Key != reference.Key && (c.Deca != reference.Deca || c.MCash != reference.MCash);
                return new
                {
                    key = c.Key, variant = VariantOf(c.Key), realm = c.Realm, job = c.Job, nickname = c.Nickname, isCurrent = c.IsCurrent, level = c.Level, title = c.Title,
                    combat = c.Combat, mdef = c.Mdef, living = c.Living, attract = c.Attract, gold = c.Gold, deca = c.Deca, mcash = c.MCash,
                    lastSeen = new DateTimeOffset(c.LastSeenUtc, TimeSpan.Zero),
                    silver = CoinView(silver), tribute = CoinView(tribute),
                    stale,   // 데카·M캐시가 계정의 최신 값과 다르다: 그 캐릭터는 마지막 접속 이후 동기화되지 않았다
                    autoGrow, urgency = autoGrow && !c.IsCurrent ? 0 : Math.Max(silver.Percent, tribute.Percent),
                    // 자동 판정되는 숙제의 현황 (요일 던전·카브락·정기 의뢰 등): done / todo(확인된 미완료) / unknown(아직 확인 못 함)
                    homework = (hwStatus.GetValueOrDefault(c.Key) ?? Array.Empty<HomeworkAutoStatus>()).Select(h => h.Locked == null && SpecShort(homework.Catalog.Find(h.Id), c.Combat, c.Mdef) is { } why ? h with { Locked = why } : h),
                    // 필드 보스 택1: 이번 주기에 넘긴 보스 (done이면 item에 보스 이름)
                    fieldBoss = bossStatus.GetValueOrDefault(c.Key) ?? new HomeworkPoolStatus("unknown", null),
                    rankBadge = rankings.NameBadgeOf(c.Key),   // 인게임 딱지 예측 (못 받으면 null)
                    stats = c.Stats,
                    weight = c.WeightMax > 0 && c.Weight > 0 ? new { current = Math.Round(c.Weight, 1), max = c.WeightMax, pct = Math.Round(c.Weight / c.WeightMax * 100, 1), level = WeightLevel(c.Weight / c.WeightMax * 100) } : null,   // 가방 무게(최대치를 아직 못 읽었으면 null)
                    // 어비스·레이드 추천(스탯 탭의 계정 표): 이 캐릭터의 전투력·마도저항 기준. 입장 불가면 tier가 null
                    recommend = CutoffEvaluator.EvaluateAll(cutoffs, c.Combat, c.Mdef).Select(r => new
                    {
                        r.Id, r.Name,
                        status = r.Status switch { CutoffStatus.Overwhelm => "overwhelm", CutoffStatus.Near => "near", CutoffStatus.Marginal => "marginal", _ => "locked" },
                        tier = r.RecommendedTier, maxEntry = r.MaxEntryTier,
                        entry = cutoffs.Contents.FirstOrDefault(x => x.Id == r.Id)?.Tiers.FirstOrDefault()?.MinCombat ?? 0,
                        entryLevel = cutoffs.Contents.FirstOrDefault(x => x.Id == r.Id)?.Tiers.FirstOrDefault()?.MinLevel ?? 0,   // 가장 낮은 단계의 입장 전투력 (숙제에서 미달 캐릭터를 비활성화하는 기준)
                    }),
                };
            }).ToList();
            return new
            {
                id,
                name = members[0].nickname ?? members[0].realm,   // 대표(전투력이 가장 높은) 캐릭터 이름
                solo = id.StartsWith("solo:", StringComparison.Ordinal),
                deca = reference.Deca, mcash = reference.MCash,
                // 계정 공통 재화: 우선순위 순(화면은 좁으면 뒤쪽을 자른다). 기록이 없으면 가장 최근에 본 캐릭터의 데카·M캐시로 채운다
                shared = WalletView(id, reference),
                sharedAt = WalletAt(id, reference),
                sharedBy = wallet.Get(id)?.By,
                membership = new { expiresAt = info?.MembershipExpiresAtUtc is { } e ? new DateTimeOffset(DateTime.SpecifyKind(e, DateTimeKind.Utc)) : (DateTimeOffset?)null, active = member },
                caps = new { silver = CoinForecast.SilverCap(member), tribute = CoinForecast.TributeCap(member), battery = SharedCurrencies.BatteryCap(member) },
                hasCurrent = members.Any(m => m.isCurrent),
                manualRank = data.Order.IndexOf(id),   // 사용자가 정한 순서(없으면 -1)
                topCombat = members.Max(m => m.combat),
                members,
            };
        })
        // 지금 접속한 캐릭터의 계정을 맨 위에, 나머지는 계정 안 최고 전투력 순
        .OrderByDescending(g => g.hasCurrent).ThenByDescending(g => g.topCombat).ToList();

        return new { nowUtc = new DateTimeOffset(nowUtc, TimeSpan.Zero), currentAccountId = groups.FirstOrDefault(g => g.hasCurrent)?.id, accounts = groups };
    }

    /// <summary>같은 서버·직업의 몇 번째 캐릭터인가 (기본 1, "…#2"는 2)</summary>
    private static int VariantOf(string key) => key.LastIndexOf('#') is var i and >= 0 && int.TryParse(key[(i + 1)..], out var n) ? n : 1;

    private sealed record CharCard(string Key, string Realm, string Job, string? Nickname, bool IsCurrent, int Level, string Title, long Combat, long Mdef, long Living, long Attract,
        long Gold, long Deca, long MCash, long Silver, long Tribute, DateTime LastSeenUtc, object Stats, double Weight, double WeightMax);

    /// <summary>스탯 탭용 값: 접속 중이면 지금 값, 아니면 기록에서 0이 아닌 가장 최근 값(0 = 아직 못 받음 → null).</summary>
    private static object StatsOf(CharacterInfo? live, IReadOnlyList<CharacterHistoryRecord> history)
    {
        long? Pick(long? now, Func<CharacterHistoryRecord, long> field)
        {
            if (now is > 0) return now;
            for (var i = history.Count - 1; i >= 0; i--) { var v = field(history[i]); if (v > 0) return v; }
            return null;
        }
        return new
        {
            str = Pick(live?.STR?.Value, h => h.Str), dex = Pick(live?.DEX?.Value, h => h.Dex), @int = Pick(live?.INT?.Value, h => h.Int),
            will = Pick(live?.WILL?.Value, h => h.Will), luck = Pick(live?.LUCK?.Value, h => h.Luck),
            attack = Pick(live?.AttackPower?.Value, h => h.AttackPower), defence = Pick(live?.DefencePower?.Value, h => h.DefencePower),
            health = Pick(live?.HealthMax?.Value, h => h.HealthMax), decor = Pick(live?.DecorScore?.Value, h => h.DecorScore),
        };
    }

    private static object CoinView(CoinState c) => new
    {
        held = c.Held, expected = c.Expected, cap = c.Cap, percent = Math.Round(c.Percent, 4),
        level = c.Level switch { CoinLevel.Full => "full", CoinLevel.Near => "near", _ => "ok" },
        minutesToFull = Math.Round(c.MinutesToFull),
    };

    public static bool IsBag(string? loc) => loc != null && (loc.Equals("Bag", StringComparison.OrdinalIgnoreCase) || loc.Equals("inventory", StringComparison.OrdinalIgnoreCase));

    public static string NormalizeLocation(string? loc) => loc?.ToLowerInvariant() switch
    {
        "bag" or "inventory" => "bag",
        "accountstorage" or "account_storage" => "account",
        "characterstorage" or "character_storage" => "character",
        _ => loc ?? "",
    };
}
