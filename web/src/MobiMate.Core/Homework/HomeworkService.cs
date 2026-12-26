namespace MobiMate;

public enum HomeworkCardStatus
{
    Pending,        // 미완료
    InProgress,     // 진행 신호 있음 (보스 교전·공간 입장), 완료 아님
    PoolDone,       // 같은 공유 풀의 다른 항목이 완료 (택1 완료), 또는 어비스 주 3회를 다른 곳에서 채움
    AutoDone,       // 자동 완료
    ManualDone      // 수동 완료
}

public sealed record HomeworkCard(
    string Id, string Category, string CategoryTitle, HomeworkPeriod Period, HomeworkShare Share, HomeworkMode Mode,
    string Title, string Subtitle, string Icon, int Count, int Goal, HomeworkCardStatus Status,
    string? Evidence, string? Pool, string? Reward, string? NeedsMeasurement, HomeworkSuggestion? Suggestion = null, int? Remaining = null, bool Maybe = false, bool Checking = false)
{
    public bool IsDone => Status is HomeworkCardStatus.AutoDone or HomeworkCardStatus.ManualDone or HomeworkCardStatus.PoolDone;
}

/// <summary>캐릭터 카드에 보여 줄 자동 판정 숙제 한 줄. State: done / todo / unknown.</summary>
/// <param name="Checking">게임은 완료라는데 접속 직후라 3분 확인하는 중("완료 확인 중"). 지금 접속한 캐릭터만, 완료가 아닐 때만 true.</param>
/// <param name="Guess">"클리어 추정": 주간 미션 카운터는 올랐는데 어느 항목인지 못 가렸다(눌러서 확인). 완료가 아닐 때만 true.</param>
public sealed record HomeworkAutoStatus(string Id, string Title, string Period, string State, string? Evidence, int? Remaining = null, string Category = "", bool Guess = false, int? Value = null, string? Locked = null, int? Goal = null, string? GuessLabel = null, string? GroupNote = null, HomeworkEntries? Entries = null, bool Checking = false);

/// <summary>주간 횟수에 매일 추가 횟수가 붙는 숙제(검은 구멍): 오늘 완료 / 오늘 가능(이미 한 것 포함) / 이번 주 가능(이미 한 것과 남은 날의 추가분 포함)</summary>
public sealed record HomeworkEntries(int DoneToday, int Today, int Week);

/// <summary>공유 풀(필드 보스 택1)의 캐릭터별 현황. State: done / todo / unknown, Item = 넘긴 보스 이름(완료일 때).</summary>
public sealed record HomeworkPoolStatus(string State, string? Item, bool Guess = false, bool Checking = false);

public sealed record HomeworkProgress(int Done, int Total);

/// <summary>게임 성장 가이드의 묶음(레이드·어비스·필드 보스) 이번 주 합계와, 그중 어느 칸인지 모르는 수.</summary>
public sealed record HomeworkGroupTotalView(string Group, string Title, int Cleared, int Max, int Unconfirmed, DateTimeOffset AsOfUtc);

public sealed record HomeworkBoard(
    IReadOnlyList<HomeworkCard> Cards, HomeworkProgress Daily, HomeworkProgress Weekly,
    DateTimeOffset NextDailyResetUtc, DateTimeOffset NextWeeklyResetUtc, IReadOnlyList<HomeworkGroupTotalView>? Groups = null);

public enum HomeworkChangeReason { Auto, Manual, Reset, External }

public sealed record HomeworkChange(string CharacterKey, IReadOnlyList<string> Ids, HomeworkChangeReason Reason);

/// <summary>
/// 스마트 숙제 트래커 (요구사양서 §5.11). 카탈로그·저장소·평가기를 묶는다. 스레드 안전(내부 잠금).
/// - 기록은 메모리에 두고, 바뀐 것이 있을 때만 저장한다. 같은 폴더를 다른 프로세스(숙제 앱)도 쓸 수 있으므로(공유 저장 패치)
///   모든 수정은 "공유 잠금 → 파일이 바뀌었으면 다시 읽기 → 변경 → 바뀐 때만 저장"으로 한다 (잠금 순서: 서비스 잠금 → 공유 잠금).
/// - 파일을 일시적으로 읽지 못하면 빈 기록으로 덮어쓰지 않는다: 판정은 건너뛰고, 수동 조작은 IOException으로 실패시킨다.
/// - 진행 통계: 공유 풀은 1건, 어비스는 3건(주 할당량)으로 센다.
/// </summary>
public sealed class HomeworkService
{
    public static readonly TimeSpan SignalLifetime = TimeSpan.FromMinutes(10);

    private readonly HomeworkCatalog _catalog;
    private readonly HomeworkStore _store;
    private readonly Func<DateTimeOffset> _now;
    private readonly object _lock = new();
    private readonly Dictionary<string, Dictionary<string, DateTimeOffset>> _signals = new(StringComparer.OrdinalIgnoreCase);
    private HomeworkFile? _file;
    private string? _lastEvaluatedCharacter;

    public HomeworkCatalog Catalog => _catalog;

    /// <summary>마지막으로 판정한 캐릭터 키 (캐릭터 전환 감지용).</summary>
    public string? LastObservedCharacter
    {
        get
        {
            lock (_lock)
            {
                EnsureFresh();
                return _file?.LastObservedCharacter ?? _lastEvaluatedCharacter;
            }
        }
    }

    public HomeworkService(HomeworkCatalog catalog, HomeworkStore store, Func<DateTimeOffset>? utcNow = null)
    {
        _catalog = catalog;
        _store = store;
        _now = utcNow ?? (() => DateTimeOffset.UtcNow);
    }

    /// <summary>조회 결과로 자동 판정한다. 바뀐 항목(또는 진행 신호)이 있으면 변경을 돌려준다(없으면 null).</summary>
    public HomeworkChange? Evaluate(string characterKey, HomeworkObservation obs)
    {
        RequireKey(characterKey);
        lock (_lock) return _store.Lock.Run(() => EvaluateLocked(characterKey, obs));
    }

    private HomeworkChange? EvaluateLocked(string characterKey, HomeworkObservation obs)
    {
        {
            if (!Refresh(out HomeworkFile file)) return null;   // 읽기 실패: 이번 판정 건너뜀 (빈 기록으로 덮어쓰지 않음)
            var before = Json(file);   // 저장할지는 "내용이 실제로 바뀌었는가"로 가른다(관찰 시각·목격 기록 포함)
            var now = _now();
            var (character, resetIds, created) = Prepare(file, characterKey, now);

            // 파일에 남긴 마지막 관찰 캐릭터와 비교한다(재기동 뒤에도 "사이에 다른 캐릭터"를 안다, H2)
            var last = file.LastObservedCharacter ?? _lastEvaluatedCharacter;
            var switched = last != null && !last.Equals(characterKey, StringComparison.OrdinalIgnoreCase);
            _lastEvaluatedCharacter = characterKey;
            var lastChanged = !characterKey.Equals(file.LastObservedCharacter, StringComparison.OrdinalIgnoreCase);
            // 캐릭터를 바꿨으면 이전 캐릭터를 끊김 없이 지켜본 것이 아니다: 끊김 없는 관찰이 필요한 항목에 표시만 남긴다
            // (목격 기록은 그대로 둔다: 카드에는 마지막으로 본 "미완료·남은 횟수"가 계속 보인다)
            var continuityBroken = false;
            if (switched && last != null && file.Characters.TryGetValue(last, out var prevLedger) && prevLedger.QuestSightings is { Count: > 0 } prevSightings)
                foreach (var d in _catalog.Items.Where(d => d.Continuous && prevSightings.ContainsKey(d.Id)))
                    continuityBroken |= (prevLedger.QuestContinuityBroken ??= new HashSet<string>(StringComparer.OrdinalIgnoreCase)).Add(d.Id);
            file.LastObservedCharacter = characterKey;

            var checkingBefore = CheckingIds(file, character, now);
            var result = HomeworkEvaluator.Evaluate(character, file.Account, _catalog, obs, now, switched);
            var checkingAfter = CheckingIds(file, character, now);

            var signals = SignalsFor(characterKey);
            foreach (var id in result.InProgressIds) signals[id] = now;

            // 판정에 쓰는 관찰 시각(RaidTokensObservedUtc·AlteringObservedUtc)도 저장 대상이다: 다른 프로세스가 이 값으로 판정한다 (공유 저장 패치).
            // 같은 내용이면 저장하지 않는다(4초 주기 감시가 파일을 갈아 쓰지 않게).
            var dirty = created || resetIds.Count > 0 || result.ChangedIds.Count > 0 || continuityBroken || lastChanged || Json(file) != before;
            if (dirty) SaveLocked(file);

            var ids = resetIds.Concat(result.ChangedIds).Concat(result.InProgressIds)
                .Concat(checkingAfter.Except(checkingBefore)).Concat(checkingBefore.Except(checkingAfter)).Distinct().ToList();   // "완료 확인 중"이 켜지고 꺼지는 것도 화면에 알린다
            if (ids.Count == 0) return null;
            var reason = result.ChangedIds.Count == 0 && resetIds.Count > 0 ? HomeworkChangeReason.Reset : HomeworkChangeReason.Auto;
            return new HomeworkChange(characterKey, ids, reason);
        }
    }

    private List<string> CheckingIds(HomeworkFile file, HomeworkLedger character, DateTimeOffset now) =>
        _catalog.Items.Where(d => d.Active && HomeworkEvaluator.IsChecking(d, d.Share == HomeworkShare.Account ? file.Account : character, now)).Select(d => d.Id).ToList();

    /// <summary>확인 기억은 떠난 캐릭터에도 남아 있으므로 지금 접속한 캐릭터만 "확인 중"으로 본다.</summary>
    private static bool IsCurrent(HomeworkFile file, string key) => key.Equals(file.LastObservedCharacter, StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// 수동 설정 (FR-HW-08). 뒤집기가 아니라 목표 상태를 지정한다(여러 기기에서 동시에 눌러도 결과가 같다).
    /// 단계 카운터 항목은 count로, 나머지는 completed로 지정한다.
    /// </summary>
    public HomeworkChange Set(string characterKey, string id, bool? completed = null, int? count = null)
    {
        RequireKey(characterKey);
        var def = _catalog.Find(id) ?? throw new KeyNotFoundException($"알 수 없는 숙제: {id}");
        if (completed == null && count == null) throw new ArgumentException("completed 또는 count가 필요합니다.");

        lock (_lock) return _store.Lock.Run(() => SetLocked(characterKey, def, completed, count));
    }

    private HomeworkChange SetLocked(string characterKey, HomeworkDefinition def, bool? completed, int? count)
    {
        {
            var file = LoadOrThrow();
            var now = _now();
            var (character, _, _) = Prepare(file, characterKey, now);
            var ledger = def.Share == HomeworkShare.Account ? file.Account : character;
            var st = ledger.Items.GetValueOrDefault(def.Id) ?? new HomeworkItemState();

            if (def.EffectiveMode == HomeworkMode.ManualValue)
            {
                // 수치 입력(랭킹 등): count가 값이다. 1 이상이면 입력된 것(완료 표시), 0이면 지운다(-).
                var value = count.HasValue ? Math.Clamp(count.Value, 0, def.Goal) : completed == true ? 1 : 0;
                if (value == 0) ledger.Items.Remove(def.Id);
                else
                {
                    st.Count = value;
                    st.Goal = def.Goal;
                    st.Completed = true;
                    st.CompletedAtUtc = now;
                    st.Auto = false;
                    st.Evidence = $"수동 입력: {value}";
                    st.Suggestion = null;
                    st.ManualOverride = true;
                    st.ManualAtUtc = now;
                    ledger.Items[def.Id] = st;
                }
                SaveOrThrow(file);
                return new HomeworkChange(characterKey, new[] { def.Id }, HomeworkChangeReason.Manual);
            }

            if (def.RunGoal > 0 && def.Share == HomeworkShare.Character)
            {
                // 여러 번 깨는 콘텐츠(RunGoal): 횟수(0~RunGoal)를 손으로 맞춘다. 횟수를 주면 그 값으로, 완료/미완료만 주면 끝/0으로 본다.
                // 일부만 한 상태(횟수 < 목표)는 수동 고정(ManualOverride)을 걸지 않는다: 이어서 자동 판정이 횟수를 세게 하려는 것이다
                // (퀘스트가 보이면 게임의 N/M이, 전용 지역 보상이 들어오면 +1이 이 값에서 이어진다).
                var run = count.HasValue ? Math.Clamp(count.Value, 0, def.RunGoal) : completed == true ? def.RunGoal : 0;
                var runDone = run >= def.RunGoal;
                // 목표에 닿은 수동 완료는 횟수를 남기지 않는다(퀘스트가 다시 보이면 게임의 N/M이 이긴다: 수동 완료는 퀘스트가 보이면 취소되는 기존 규칙 그대로)
                if (runDone) character.RunCounts?.Remove(def.Id);
                else (character.RunCounts ??= new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase))[def.Id] = run;
                st.Count = runDone ? def.Goal : 0;
                st.Goal = def.Goal;
                st.Completed = runDone;
                st.CompletedAtUtc = runDone ? now : null;
                st.Auto = false;
                st.Suggestion = null;
                st.RemainingCount = runDone || def.RunGoal <= 1 ? null : def.RunGoal - run;
                st.Evidence = $"수동 설정: 이번 주 {run}/{def.RunGoal}";   // 미완료 확인으로도 쓰인다(전체 탭 카드가 "남은 N회"를 보인다)
                st.ManualOverride = runDone;
                st.ManualAtUtc = now;
                ledger.Items[def.Id] = st;
                SaveOrThrow(file);
                return new HomeworkChange(characterKey, new[] { def.Id }, HomeworkChangeReason.Manual);
            }

            var goal = HomeworkEvaluator.GoalOf(def, character.GrowthGuide);   // 횟수 숙제는 게임의 최대 횟수(MaxCount)를 따른다
            var before = def.DailyExtra > 0 ? goal - (st.DayStartLeft ?? goal) : 0;   // 매일 횟수가 더해지는 숙제의 count는 오늘 한 횟수다
            var newCount = count.HasValue ? before + Math.Clamp(count.Value, 0, goal - before) : completed == true ? goal : before;
            var done = count.HasValue ? newCount >= goal : completed == true;

            st.Count = newCount;
            st.Goal = goal;
            st.Completed = done;
            st.CompletedAtUtc = done ? now : null;
            st.Auto = false;
            st.Evidence = null;
            st.Suggestion = null;
            st.ManualOverride = true;
            st.ManualAtUtc = now;
            ledger.Items[def.Id] = st;
            // 게임 합계는 "모두 끝"인데 사용자가 안 했다고 했다: 합계가 틀린 것이므로 이번 주에는 쓰지 않는다
            if (!done && def.ClearGroup is { } group && HomeworkGroupTotals.Current(character, group, now) is { } total && total.Cleared >= total.Max)
                HomeworkGroupTotals.Distrust(character, group, now);
            SaveOrThrow(file);
            return new HomeworkChange(characterKey, new[] { def.Id }, HomeworkChangeReason.Manual);
        }
    }

    /// <summary>사용자가 이번 주기에 직접 "안 했다"고 정한 상태. 어느 칸인지 모르는 게임 합계("?")보다 우선한다.</summary>
    private static bool SaidNotDone(HomeworkItemState? st) => st is { ManualOverride: true, Completed: false, Suggestion: null };

    /// <summary>전체 체크 초기화 (FR-HW-11). 이번 주기 상태를 모두 지운다. 되돌릴 수 없으므로 호출 전에 사용자 확인을 받는다.</summary>
    public HomeworkChange ResetAll(string characterKey, bool includeAccount)
    {
        RequireKey(characterKey);
        lock (_lock) return _store.Lock.Run(() => ResetAllLocked(characterKey, includeAccount));
    }

    private HomeworkChange ResetAllLocked(string characterKey, bool includeAccount)
    {
        {
            var file = LoadOrThrow();
            var (character, _, _) = Prepare(file, characterKey, _now());
            // 시즌제 항목(나이트메어 드릴·랭킹)은 이번 주기 체크가 아니므로 남긴다
            var season = _catalog.Items.Where(d => d.SeasonReset).Select(d => d.Id).ToHashSet(StringComparer.OrdinalIgnoreCase);
            var ids = character.Items.Keys.Where(k => !season.Contains(k)).ToList();
            foreach (var k in ids) character.Items.Remove(k);
            character.AlteringDoneCounts = null;
            character.AlteringObservedUtc = null;
            if (includeAccount)
            {
                ids.AddRange(file.Account.Items.Keys);
                file.Account.Items.Clear();
            }
            _signals.Remove(characterKey);
            SaveOrThrow(file);
            return new HomeworkChange(characterKey, ids, HomeworkChangeReason.Reset);
        }
    }

    /// <summary>나이트메어 드릴 시즌 초기화에 쓰는 항목 (구역 횟수와 랭킹).</summary>
    public static readonly IReadOnlyList<string> DrillIds = new[] { "weekly_nightmare_drill", "weekly_nightmare_rank" };

    /// <summary>
    /// 나이트메어 드릴 점수(구역·랭킹)를 **모든 캐릭터**에서 지운다. 시즌이 바뀌었을 때 캐릭터마다 하나씩 되돌리는 수고를 없앤다.
    /// 되돌릴 수 없으므로 호출 전에 사용자 확인을 받는다. 지운 캐릭터 수를 돌려준다.
    /// </summary>
    public (int Characters, HomeworkChange? Change) ResetDrillAllCharacters(string currentKey) => ResetSeasonAllCharacters(DrillIds, currentKey);

    private (int Characters, HomeworkChange? Change) ResetSeasonAllCharacters(IReadOnlyList<string> ids, string currentKey)
    {
        lock (_lock) return _store.Lock.Run(() =>
        {
            var file = LoadOrThrow();
            var cleared = new List<string>();
            foreach (var (key, ledger) in file.Characters)
            {
                var any = false;
                foreach (var id in ids) any |= ledger.Items.Remove(id);
                if (any) cleared.Add(key);
            }
            if (cleared.Count > 0) SaveOrThrow(file);
            return (cleared.Count, cleared.Count > 0 ? new HomeworkChange(currentKey, ids, HomeworkChangeReason.Reset) : null);
        });
    }

    /// <param name="hidden">이 캐릭터에게 보이지 않을 숙제(적정 스펙 미달인 레이드·시즌3 어비스). 진행 통계에서도 빠진다.</param>
    public HomeworkBoard GetBoard(string characterKey, string? category = null, Func<HomeworkDefinition, bool>? hidden = null)
    {
        RequireKey(characterKey);
        lock (_lock)
        {
            var now = _now();
            // 리셋·새 장부 생성이 필요하면 공유 잠금 안에서 "다시 읽기 → Prepare → 바뀐 때만 저장"을 한 묶음으로 한다(EvaluateLocked와 같은 형태).
            var current = false;
            try
            {
                current = _store.Lock.Run(() =>
                {
                    if (!Refresh(out HomeworkFile f)) return false;
                    var before = Json(f);
                    Prepare(f, characterKey, now);
                    if (Json(f) != before) SaveLocked(f);
                    return _file != null;
                });
            }
            catch (IOException) { /* 잠금을 못 얻으면 아래 복사본으로 화면만 만든다 */ }

            HomeworkFile file;
            HomeworkLedger character;
            if (current)
            {
                file = _file!;   // 방금 잠금 안에서 맞춘 최신 기록: 여기서는 읽기만 한다
                character = file.Characters[characterKey];
            }
            else
            {
                // 최신으로 읽지 못했다: 살아 있는 기록은 건드리지 않고, 메모리 값(없으면 빈 기록)의 복사본으로만 화면을 만든다(저장 없음)
                file = _file != null ? HomeworkStore.Clone(_file) : new HomeworkFile();
                character = Prepare(file, characterKey, now).Character;
            }

            var signals = _signals.GetValueOrDefault(characterKey);
            var all = _catalog.Items.Where(d => d.Active && d.EffectiveMode != HomeworkMode.ManualValue && !d.SeasonReset && hidden?.Invoke(d) != true).Select(def => ToCard(def, file, character, signals, now)).ToList();   // 수치 입력(랭킹)·시즌제(드릴) 항목은 숙제 카드·진행 통계에 넣지 않는다

            var order = _catalog.Items.Select((d, i) => (d.Id, i)).ToDictionary(x => x.Id, x => x.i);
            var cards = all
                .Where(c => category == null || c.Category.Equals(category, StringComparison.OrdinalIgnoreCase))
                .OrderBy(c => c.IsDone)
                .ThenBy(c => order[c.Id])
                .ToList();

            var groups = HomeworkGroupTotals.GuideTargets.Keys
                .Select(g => HomeworkGroupTotals.Current(character, g, now) is { } t
                    ? new HomeworkGroupTotalView(g, HomeworkCatalog.CategoryTitles.GetValueOrDefault(g, g), t.Cleared, t.Max,
                        HomeworkGroupTotals.Unconfirmed(character, _catalog, g, now), t.AsOfUtc)
                    : null)
                .OfType<HomeworkGroupTotalView>().ToList();
            return new HomeworkBoard(cards, Progress(all, HomeworkPeriod.Daily), Progress(all, HomeworkPeriod.Weekly),
                KstClock.NextDailyReset(now), KstClock.NextWeeklyReset(now), groups);
        }
    }

    /// <summary>
    /// 자동 판정되는 숙제(AutoCheck)의 캐릭터별 현황: 전체 탭의 캐릭터 카드용. 읽기 전용이다(리셋을 적용해 저장하지 않고, 지난 주기의 값은 없는 것으로 본다).
    /// done = 완료, todo = 이번 주기에 직접 확인한 미완료, unknown = 이번 주기에 아직 확인하지 못함(미완료로 보여 준다).
    /// </summary>
    public IReadOnlyDictionary<string, IReadOnlyList<HomeworkAutoStatus>> GetAutoStatuses(IEnumerable<string> characterKeys)
    {
        lock (_lock)
        {
            var now = _now();
            TryLoad(out var file);
            var lastDaily = KstClock.LastDailyReset(now);
            var lastWeekly = KstClock.LastWeeklyReset(now);
            // 단계 카운터(소환의 결계·검은 구멍 주간)는 자동 판정은 없지만 숙제 화면 칸에 단계가 보여야 해서 함께 준다(전체 탭 카드의 칩에서는 화면이 뺀다).
            var defs = _catalog.Items.Where(d => d.Active && (d.AutoCheck || d.EffectiveMode is HomeworkMode.ManualStepCounter or HomeworkMode.ManualValue) && d.Share == HomeworkShare.Character).ToList();
            var result = new Dictionary<string, IReadOnlyList<HomeworkAutoStatus>>(StringComparer.OrdinalIgnoreCase);
            foreach (var key in characterKeys)
            {
                file.Characters.TryGetValue(key, out var ledger);
                var list = new List<HomeworkAutoStatus>();
                var totals = new Dictionary<string, (GroupTotal T, int Unconfirmed)>(StringComparer.OrdinalIgnoreCase);   // 이번 주 게임 합계가 있는 레이드·어비스 묶음
                if (ledger != null)
                    foreach (var g in new[] { "raid", "abyss" })
                        if (HomeworkGroupTotals.Current(ledger, g, now) is { } gt) totals[g] = (gt, HomeworkGroupTotals.Unconfirmed(ledger, _catalog, g, now));
                foreach (var def in defs)
                {
                    var cycleStart = def.Period == HomeworkPeriod.Daily ? lastDaily : lastWeekly;
                    var fresh = ledger != null && (def.SeasonReset || (def.Period == HomeworkPeriod.Daily ? ledger.LastDailyResetUtc : ledger.LastWeeklyResetUtc) >= cycleStart);   // 시즌제는 주기 리셋이 없다
                    var st = fresh ? ledger!.Items.GetValueOrDefault(def.Id) : null;
                    var goal = HomeworkEvaluator.GoalOf(def, ledger?.GrowthGuide);   // 단계 카운터의 목표: 게임의 최대 횟수, 모르면 카탈로그 값
                    if (def.DailyExtra > 0 && st != null && ledger!.LastDailyResetUtc < lastDaily) st = HomeworkEvaluator.RollDay(def, st, goal);   // 접속 안 한 캐릭터도 06:00에 하루를 넘겨 보인다
                    var stepN = st == null ? null : HomeworkEvaluator.StepCountUnder(st, goal);
                    string state;
                    if (st?.Completed == true) state = "done";
                    else if (def.EffectiveMode == HomeworkMode.ManualValue) state = "unknown";   // 입력 전: 값이 없다(-)
                    else if (def.EffectiveMode == HomeworkMode.ManualStepCounter) state = stepN >= goal ? "done" : stepN > 0 ? "todo" : "unknown";   // 1단계 이상 눌러 둔 것만 "확인된 미완료"
                    else if (def.EffectiveMode == HomeworkMode.QuestVanish) state = fresh && (ledger!.QuestSightings?.GetValueOrDefault(def.Id) >= cycleStart || st?.Evidence != null) ? "todo" : "unknown";
                    else if (def.EffectiveMode == HomeworkMode.QuestSuffix) state = st?.Evidence != null ? "todo" : "unknown";
                    // 레이드·어비스·필드 보스는 "아직 안 깼다"를 CLI로 확인할 길이 없다(게임의 "남은 클리어 전리품"은 CLI에 없음, 2026-10-22).
                    // 앱이 보기 전에 깼을 수 있으므로 완료를 본 게 아니면 미확인으로 둔다(근거 없이 "확인된 미완료"라 하지 않는다).
                    else if (def.OwnedDoneBelow > 0) state = st?.Evidence != null ? "todo" : "unknown";   // 은동전·마족 공물: 이번 주기에 가이드로 보유량을 읽었으면 확인된 미완료(남은 = 더 쓸 개수)
                    else if (def.ClearGroup != null) state = SaidNotDone(st) ? "todo" : "unknown";
                    else if (!string.IsNullOrWhiteSpace(def.TokenCurrency)) state = fresh && ledger!.RaidTokensObservedUtc >= cycleStart ? "todo" : "unknown";
                    else state = "unknown";
                    var guess = state != "done" && st?.Suggestion is { Code: "missionCleared" };
                    string? guessLabel = null, groupNote = null, evidence = st?.Evidence;
                    if (def.ClearGroup != null && totals.TryGetValue(def.ClearGroup, out var gi))
                    {
                        groupNote = HomeworkGroupTotals.Note(gi.T);
                        if (state != "done" && !SaidNotDone(st))
                        {
                            // 게임 합계가 있으면: 어느 칸인지 모르는 몫이 남았으면 "?", 다 가렸으면 게임이 확인한 미완료
                            state = gi.Unconfirmed > 0 ? "unknown" : "todo";
                            guess = gi.Unconfirmed > 0;
                            if (guess) guessLabel = "?";
                        }
                    }
                    if (state != "done" && HomeworkGroupTotals.QuotaDone(ledger, _catalog, def.ClearGroup, now))
                    {
                        (state, guess, guessLabel) = ("done", false, null);
                        evidence = groupNote = HomeworkGroupTotals.AbyssQuotaEvidence;
                    }
                    list.Add(new HomeworkAutoStatus(def.Id, def.CardLabel ?? def.Title, def.Period == HomeworkPeriod.Daily ? "daily" : "weekly", state, evidence,
                        def.EffectiveMode == HomeworkMode.ManualStepCounter ? (state == "todo" ? Math.Max(0, goal - (stepN ?? 0)) : null) : state == "todo" ? st?.RemainingCount : null,   // 단계 카운터: 남은 단계 = 목표 − 지금 단계
                        def.Category, guess, def.EffectiveMode == HomeworkMode.ManualValue && st?.Completed == true ? st.Count : null,
                        HomeworkEvaluator.GrowthLockHint(def, ledger?.GrowthGuide),   // 게임의 잠금 안내(레벨·퀘스트 조건): 입장 불가 표시에 쓴다
                        def.EffectiveMode == HomeworkMode.ManualStepCounter ? goal : null,   // 단계 카운터의 목표(게임 최대 횟수): 화면이 단계를 계산한다
                        guessLabel, groupNote,
                        def.DailyExtra > 0 ? HomeworkEvaluator.EntriesOf(def, st, goal, now) : null,
                        state != "done" && ledger != null && IsCurrent(file, key) && HomeworkEvaluator.IsChecking(def, ledger, now)));
                }
                result[key] = list;
            }
            return result;
        }
    }

    /// <summary>
    /// 필드 보스 택1의 캐릭터별 현황: 이번 주기에 넘긴 보스가 있으면 done(보스 이름), 이번 주기 기록이 있는데 없으면 todo, 기록이 없으면 unknown.
    /// 읽기 전용(리셋을 적용해 저장하지 않고, 지난 주기의 값은 없는 것으로 본다).
    /// </summary>
    public IReadOnlyDictionary<string, HomeworkPoolStatus> GetFieldBossStatuses(IEnumerable<string> characterKeys, string pool = "field_boss_weekly")
    {
        lock (_lock)
        {
            TryLoad(out var file);
            var now = _now();
            var lastWeekly = KstClock.LastWeeklyReset(now);
            var defs = _catalog.Items.Where(d => d.Active && d.Pool == pool && d.Share == HomeworkShare.Character).ToList();
            var result = new Dictionary<string, HomeworkPoolStatus>(StringComparer.OrdinalIgnoreCase);
            foreach (var key in characterKeys)
            {
                file.Characters.TryGetValue(key, out var ledger);
                var fresh = ledger != null && ledger.LastWeeklyResetUtc >= lastWeekly;
                var cleared = fresh ? defs.FirstOrDefault(d => ledger!.Items.GetValueOrDefault(d.Id)?.Completed == true) : null;
                // 택1이라 주간 미션 카운터가 오른 것만으로 이번 주는 끝났다: 어느 보스인지 몰라도 완료(보스 이름 없음)
                var counted = cleared == null && fresh && defs.Any(d => ledger!.Items.GetValueOrDefault(d.Id)?.Suggestion is { Code: "missionCleared" });
                result[key] = cleared != null ? new HomeworkPoolStatus("done", cleared.Title)
                    : counted ? new HomeworkPoolStatus("done", null)
                    : HomeworkGroupTotals.Current(ledger, "fieldBoss", now) is { } gt   // 다른 PC·모바일에서 한 것도 게임 성장 가이드의 이번 주 횟수로 안다
                        ? new HomeworkPoolStatus(gt.Cleared >= gt.Max ? "done" : gt.Cleared == 0 ? "todo" : "unknown", null)
                    : new HomeworkPoolStatus(fresh && defs.Any(d => SaidNotDone(ledger!.Items.GetValueOrDefault(d.Id))) ? "todo" : "unknown", null);   // 게임 합계가 없으면 미완료는 CLI로 확인할 수 없다(위 GetAutoStatuses 참고)
                if (result[key].State != "done" && ledger != null && IsCurrent(file, key) && defs.Any(d => HomeworkEvaluator.IsChecking(d, ledger, now)))
                    result[key] = result[key] with { Checking = true };
            }
            return result;
        }
    }

    private HomeworkCard ToCard(HomeworkDefinition def, HomeworkFile file, HomeworkLedger character,
        Dictionary<string, DateTimeOffset>? signals, DateTimeOffset now)
    {
        var st = (def.Share == HomeworkShare.Account ? file.Account : character).Items.GetValueOrDefault(def.Id);
        HomeworkCardStatus status;
        if (st?.Completed == true) status = st.Auto ? HomeworkCardStatus.AutoDone : HomeworkCardStatus.ManualDone;
        else if (def.Pool != null && PoolDone(def.Pool, file, character, now)) status = HomeworkCardStatus.PoolDone;
        else if (HomeworkGroupTotals.QuotaDone(character, _catalog, def.ClearGroup, now)) status = HomeworkCardStatus.PoolDone;
        else if (signals != null && signals.TryGetValue(def.Id, out var at) && now - at <= SignalLifetime) status = HomeworkCardStatus.InProgress;
        else status = HomeworkCardStatus.Pending;

        return new HomeworkCard(def.Id, def.Category, HomeworkCatalog.CategoryTitles.GetValueOrDefault(def.Category, def.Category),
            def.Period, def.Share, def.EffectiveMode, def.Title, def.Subtitle, def.Icon,
            st?.Count ?? 0, st?.Goal ?? def.Goal, status, st?.Evidence, def.Pool, def.Reward, def.NeedsMeasurement,
            status is HomeworkCardStatus.Pending or HomeworkCardStatus.InProgress ? st?.Suggestion : null,
            status is HomeworkCardStatus.Pending or HomeworkCardStatus.InProgress ? st?.RemainingCount : null,
            status is HomeworkCardStatus.Pending or HomeworkCardStatus.InProgress && def.Share == HomeworkShare.Character
                && def.ClearGroup is "raid" or "abyss" && !SaidNotDone(st) && HomeworkGroupTotals.Unconfirmed(character, _catalog, def.ClearGroup, now) > 0,
            status is HomeworkCardStatus.Pending or HomeworkCardStatus.InProgress
                && HomeworkEvaluator.IsChecking(def, def.Share == HomeworkShare.Account ? file.Account : character, now));
    }

    /// <summary>
    /// 공유 풀 완료 = 풀 안 항목 중 하나라도 완료, 또는 클리어 미션 카운터가 올랐는데 어느 항목인지 못 가린 경우("클리어 추정").
    /// 택1 풀(필드 보스)은 카운터가 오른 것만으로 이번 주기가 끝났다(2026-10-22 승운 결정). 형제 상태를 복사하지 않고 매번 계산한다.
    /// </summary>
    private bool PoolDone(string pool, HomeworkFile file, HomeworkLedger character, DateTimeOffset now) =>
        _catalog.Items.Where(d => d.Pool == pool)
            .Any(d => (d.Share == HomeworkShare.Account ? file.Account : character).Items.GetValueOrDefault(d.Id) is { } st
                && (st.Completed || st.Suggestion is { Code: "missionCleared" })
                || d.ClearGroup is "fieldBoss" && HomeworkGroupTotals.Current(character, "fieldBoss", now) is { } t && t.Cleared >= t.Max);   // 게임 합계가 필드 보스를 다 끝냈다고 하면 체크가 없어도 풀 완료

    private static HomeworkProgress Progress(IReadOnlyList<HomeworkCard> cards, HomeworkPeriod period)
    {
        var relevant = cards.Where(c => c.Period == period).ToList();
        var abyss = relevant.Where(c => c.Category == "abyss").ToList();   // 여섯 곳 중 3곳만 하면 되므로 3건으로 센다
        var abyssGoal = Math.Min(HomeworkGroupTotals.AbyssGoal, abyss.Count);
        var singles = relevant.Where(c => c.Pool == null && c.Category != "abyss").ToList();
        var pools = relevant.Where(c => c.Pool != null).GroupBy(c => c.Pool!).ToList();
        var done = singles.Count(c => c.IsDone) + pools.Count(g => g.Any(c => c.IsDone)) + Math.Min(abyssGoal, abyss.Count(c => c.IsDone));
        return new HomeworkProgress(done, singles.Count + pools.Count + abyssGoal);
    }

    /// <summary>
    /// 읽기용: 파일이 바뀌었으면 다시 읽고(공유 잠금 안), 최신 기록이면 true. 읽지 못하면 false(file은 메모리 값 또는 빈 기록).
    /// 수정 경로는 이 메서드가 아니라 공유 잠금 안에서 <see cref="Refresh(out HomeworkFile)"/>를 쓴다.
    /// </summary>
    private bool TryLoad(out HomeworkFile file)
    {
        var ok = true;
        if (_file == null || _store.IsStale) ok = _store.Lock.Run(() => Refresh(out _));
        file = _file ?? new HomeworkFile();
        return ok && _file != null;
    }

    /// <summary>바뀌었으면 다시 읽는다(실패는 무시: 메모리 값을 그대로 쓴다). 서비스 잠금 안에서 부른다.</summary>
    private void EnsureFresh()
    {
        if (_file != null && !_store.IsStale) return;
        try { _store.Lock.Run(() => Refresh(out _)); }
        catch (IOException) { /* 잠금을 못 얻으면 메모리 값으로 */ }
    }

    /// <summary>
    /// 공유 잠금 안에서 메모리 기록을 최신으로 맞춘다. 다시 읽기는 TryLoad만 쓴다(Failed·교체 중이면 메모리 유지, 이번 작업 보류).
    /// 쓸 수 있는 최신 기록이 있으면 true.
    /// </summary>
    private bool Refresh(out HomeworkFile file) => Refresh(out file, out _);

    /// <summary>
    /// 성장 가이드 신뢰 기억(메모리에만 있다)을 다시 읽은 기록으로 옮긴다. 다른 앱이 공유 파일을 쓸 때마다 잃으면
    /// "완료가 3분 이어짐"이 끝내 채워지지 않는다(앱이 켜지기 전에 끝낸 숙제가 미확인으로 남던 문제, 2026-12-19).
    /// </summary>
    private static void KeepGuideWatches(HomeworkFile from, HomeworkFile to)
    {
        static void Copy(HomeworkLedger a, HomeworkLedger b) { foreach (var (k, w) in a.GuideWatches) b.GuideWatches.TryAdd(k, w); foreach (var (k, w) in a.GroupWatches) b.GroupWatches.TryAdd(k, w); }
        Copy(from.Account, to.Account);
        foreach (var (key, ledger) in from.Characters)
            if (to.Characters.TryGetValue(key, out var next)) Copy(ledger, next);
    }

    private bool Refresh(out HomeworkFile file, out bool reloaded)
    {
        reloaded = false;
        var r = _store.Refresh(_file != null, out var loaded);
        if (r == RefreshResult.Unavailable)
        {
            file = _file ?? new HomeworkFile();
            return false;
        }
        if (r == RefreshResult.Reloaded)
        {
            var old = _file;
            _file = loaded ?? new HomeworkFile();
            if (old != null) KeepGuideWatches(old, _file);
            reloaded = true;
        }
        file = _file ??= new HomeworkFile();
        return true;
    }

    /// <summary>
    /// 다른 프로세스가 파일을 바꿨으면 다시 읽고, 내용이 실제로 달라졌으면 true. 변경 감지기가 부른다. 자기 쓰기는 바뀐 것으로 치지 않는다.
    /// </summary>
    public bool RefreshExternal()
    {
        lock (_lock)
        {
            if (_file != null && !_store.IsStale) return false;
            return _store.Lock.Run(() =>
            {
                var before = _file == null ? null : Json(_file);
                Refresh(out var f, out var reloaded);
                return reloaded && before != null && Json(f) != before;
            });
        }
    }

    private static string Json(HomeworkFile file) => System.Text.Json.JsonSerializer.Serialize(file);

    private HomeworkFile LoadOrThrow() =>
        Refresh(out HomeworkFile f) ? f : throw new IOException("숙제 기록 파일을 읽을 수 없어 변경하지 않았습니다. 잠시 후 다시 시도하세요.");

    private bool SaveLocked(HomeworkFile file)
    {
        if (_store.Save(file)) return true;
        _file = null;   // 저장 실패: 메모리 변경을 버리고 다음 호출에서 파일을 다시 읽는다
        return false;
    }

    private void SaveOrThrow(HomeworkFile file)
    {
        if (SaveLocked(file)) return;   // 실패하면 사용자에게 알리고 메모리 변경도 버린다(다음 호출에서 파일을 다시 읽음)
        throw new IOException("숙제 기록을 저장하지 못했습니다.");
    }

    private Dictionary<string, DateTimeOffset> SignalsFor(string characterKey) =>
        _signals.TryGetValue(characterKey, out var s) ? s : _signals[characterKey] = new(StringComparer.OrdinalIgnoreCase);

    /// <returns>캐릭터 장부, 리셋된 항목 ID, 새 장부를 만들었는지</returns>
    private (HomeworkLedger Character, List<string> ResetIds, bool Created) Prepare(HomeworkFile file, string characterKey, DateTimeOffset now)
    {
        var created = false;
        if (file.Account.LastDailyResetUtc == default)
        {
            Stamp(file.Account, now);
            created = true;
        }
        if (!file.Characters.TryGetValue(characterKey, out var character))
        {
            file.Characters[characterKey] = character = new HomeworkLedger();
            Stamp(character, now);
            created = true;
        }

        var reset = HomeworkEvaluator.ApplyResets(file.Account, _catalog, HomeworkShare.Account, now);
        reset.AddRange(HomeworkEvaluator.ApplyResets(character, _catalog, HomeworkShare.Character, now));
        if (reset.Count > 0 && _signals.TryGetValue(characterKey, out var sig)) foreach (var id in reset) sig.Remove(id);
        return (character, reset, created);
    }

    private static void Stamp(HomeworkLedger ledger, DateTimeOffset now)
    {
        ledger.LastDailyResetUtc = KstClock.LastDailyReset(now);
        ledger.LastWeeklyResetUtc = KstClock.LastWeeklyReset(now);
    }

    private static void RequireKey(string characterKey)
    {
        if (string.IsNullOrWhiteSpace(characterKey)) throw new ArgumentException("캐릭터 키가 필요합니다.", nameof(characterKey));
    }
}
