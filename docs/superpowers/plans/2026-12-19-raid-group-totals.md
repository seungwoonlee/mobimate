# P2 레이드·어비스·필드 보스 묶음 합계 구현 계획

> **에이전트 작업자용:** 필수 하위 스킬: 이 계획은 superpowers:subagent-driven-development 또는 superpowers:executing-plans로 작업 단위마다 구현한다. 단계는 체크박스(`- [ ]`)로 추적한다.

**목표:** 게임 성장 가이드의 레이드·어비스·필드 보스 이번 주 횟수를 근거로, 다른 PC·모바일에서 한 클리어를 숙제 화면에 "끝" 또는 "?"로 보여 준다.

**구조:** 관찰할 때(`HomeworkEvaluator.Evaluate`) 가이드 값을 믿을지 판정해 장부의 `GroupTotals`에 저장한다. 화면 쪽 읽기 경로(`GetAutoStatuses`·`GetFieldBossStatuses`·`GetBoard`)는 저장값만 읽어 계산한다. "?" 칸은 이미 있는 "클리어 추정" 칸 모양(`guess`)을 재사용하고 글자만 "?"로 바꾼다.

**기술:** .NET(C#) `MobiMate.Core`(web·hw 두 벌), xUnit, React+TypeScript(vitest), WPF 숙제 앱.

**설계 문서:** `docs/superpowers/specs/2026-12-19-raid-group-totals-design.md` (구현자는 이 계획과 함께 읽는다)

## 전체 제약

- 공식 CLI 공개 명령만 쓴다. CLI가 준 사실만 확정으로 쓰고, 어느 레이드인지 추측하지 않는다.
- 공유 데이터 형식이 바뀌므로 `web/src/MobiMate.Core`와 `hw/src/MobiMate.Core`에 같은 변경을 넣는다. 테스트도 `web/tests/MobiMate.Core.Tests`와 `hw/tests/MobiMate.Core.Tests` 양쪽에 둔다.
- `main`에 직접 커밋하지 않는다. 작업 브랜치 `feat/p2-raid-group-totals`에서 한다. `legacy-wpf/`는 건드리지 않는다.
- 가이드 `Target` 이름: `레이드`·`어비스`·`필드 보스`(`DayType` `Weekly`). 짝: `raid`→`레이드`, `abyss`→`어비스`, `fieldBoss`→`필드 보스`.
- 3분 확인: 기존 `HomeworkEvaluator.GuideConfirm`(3분)을 그대로 쓴다.
- `AsOfUtc`는 같은 값이면 10분에 한 번만 갱신한다.
- 이번 주 판정은 `KstClock.LastWeeklyReset(now)` 기준이다(장부의 `LastWeeklyResetUtc` 아님).
- 화면 문구: 필드 보스 끝(이름 모름) = `끝 · 다른 곳에서 함`, "?" 칸 글자 = `?`, 머리줄 = `레이드 2/4 · 15:07 기준`, 미확인 안내 = `1개는 다른 곳에서 깸, 어느 것인지 눌러 주세요`.
- UI는 FHD(1920×1080)에서 잘림·겹침·가로 스크롤이 없어야 한다.

## 설계 문서와 달라지는 점 (코드를 읽고 정함)

1. **"?" 칸은 새 상태가 아니라 기존 "클리어 추정"(`Guess`) 모양을 쓴다.** 웹 `hw-cell guess`와 숙제 앱 `HomeworkSuggestion("missionCleared")` 칸이 이미 "했을 수도 있음, 눌러서 확인"을 강조색으로 보여 준다. 그래서 `HomeworkCardStatus.Unconfirmed` 대신 상태(`HomeworkAutoStatus`)에 `GuessLabel`(`"?"`)만 더한다.
2. **"확인된 미완료"가 새로 생긴다.** 지금은 레이드·어비스 칸이 완료가 아니면 늘 "미확인"(흐림 ·)이다. 이번 주 가이드 값이 있고 미확인 수가 0이면, 체크 안 된 칸은 게임이 확인한 미완료라 `todo`(○)로 보여 줄 수 있다. 필드 보스도 가이드가 "아직"이면 `todo`다. 목적(한 것·안 한 것을 한눈에)에 맞아서 넣는다.
3. **머리줄 숫자는 개요(현재 캐릭터 체크 목록)에만 넣는다.** 숙제 표·격자는 열 머리가 모든 캐릭터 공용이라 캐릭터별 숫자를 넣을 머리줄이 없다. 그래서 칸 툴팁에 `게임: 이번 주 2/4 · 15:07 기준`을 넣는다(설계 5.5의 "자리가 있을 때만"에 해당).

## 리뷰 집중점

1. **주간 초기화 직후 첫 접속**: 지난주 값이 저장돼 있고 앱이 초기화를 넘겨 꺼져 있었다. 기대: 묶음 기능이 꺼지고, 지난주 4/4로 칸이 완료되지 않는다. → 작업 1·3의 테스트.
2. **접속 직후 옛 값이 실제보다 큼**: 3분 안에 값이 내려간다. 기대: 큰 값은 저장되지 않고, 낮은 값만 남는다. → 작업 1의 테스트.
3. **웹과 숙제 앱이 같은 파일을 번갈아 씀**: 한쪽 프로세스가 저장한 `GroupTotals`를 다른 쪽이 그대로 읽는다. 기대: 같은 "?" 결과, 저장 충돌 없음. → 작업 3의 테스트(서비스 두 개, 같은 폴더).
4. **수동 체크가 게임보다 많음**: 기대: 체크 유지, "?" 없음, 나머지는 `todo`. → 작업 3의 테스트.
5. **닫힌 시즌으로 가이드에서 항목이 빠짐**: 기대: 묶음 값이 갱신되지 않는다. 이번 주 저장값이 있으면 그대로 쓰고, 잠김으로 보지 않는다. → 작업 1의 테스트.

---

### 작업 1: 묶음 합계 저장과 믿음 판정 (web Core)

**파일:**
- 새로 만듦: `web/src/MobiMate.Core/Homework/HomeworkGroupTotals.cs`
- 고침: `web/src/MobiMate.Core/Homework/HomeworkRecords.cs` (`HomeworkLedger`에 필드 2개), `web/src/MobiMate.Core/Homework/HomeworkEvaluator.cs` (60행 근처에서 호출)
- 테스트: `web/tests/MobiMate.Core.Tests/HomeworkGroupTotalsTests.cs` (새로 만듦. 형식은 `HomeworkGrowthGuideTests.cs`의 `NewService`·`G(...)` 헬퍼를 따른다)

**인터페이스:**
- 만드는 것:
  - `public sealed record GroupTotal(int Cleared, int Max, DateTimeOffset AsOfUtc)`
  - `HomeworkLedger.GroupTotals`: `Dictionary<string, GroupTotal>?` (저장됨, 키 = `clearGroup`)
  - `HomeworkLedger.GroupWatches`: `[JsonIgnore] Dictionary<string, GroupWatch>` (메모리, `GuideWatches`와 같은 방식). `GroupWatch { int? LastRead; int? Candidate; DateTimeOffset? CandidateSinceUtc }`
  - `public static class HomeworkGroupTotals`
    - `public static readonly IReadOnlyDictionary<string, string> GuideTargets` — 위 짝 3개
    - `internal static void Observe(HomeworkLedger ledger, IReadOnlyList<GrowthGuideItem> guide, DateTimeOffset now)`
    - `public static GroupTotal? Current(HomeworkLedger? ledger, string group, DateTimeOffset now)` — 없거나 `AsOfUtc < KstClock.LastWeeklyReset(now)`이면 null

- [ ] **1단계: 실패하는 테스트 쓰기.** `HomeworkGroupTotalsTests`에 아래 테스트를 쓴다. 각 테스트는 `Evaluate`로 가이드를 넣고 `Current(ledger, "raid", now)`를 확인한다. 장부는 `HomeworkStore`로 다시 읽어 확인한다.
  - `낮은값은_바로_저장`: 레이드 `Max 4, Remaining 4` → `Cleared 0`, 즉시 저장.
  - `큰값은_3분_이어져야_저장`: 저장값 0인 상태에서 `Remaining 2` 첫 관찰 → `Cleared 0` 유지. 4분 뒤 같은 값 → `Cleared 2`.
  - `작은값을_본_뒤_오르면_바로_저장`: `Remaining 4` 관찰 → 5초 뒤 `Remaining 3` → `Cleared 1` 즉시.
  - `접속직후_큰값이_내려가면_큰값은_버림`: 첫 관찰 `Remaining 0`(지난주 값) → 1분 뒤 `Remaining 4` → `Cleared 0`. 4분 뒤에도 `Remaining 4`면 계속 0.
  - `지난주_저장값은_Current가_null`: 저장 뒤 `_now`를 다음 월요일 06:00 KST 넘어로 옮기면 `Current == null`.
  - `캐릭터_바꾼_직후는_무시`: 첫 `Evaluate`(전환 직후)의 가이드는 저장되지 않는다.
  - `항목이_빠지면_저장값_유지`: 저장 뒤 가이드에 `레이드`가 없는 관찰 → `Current`는 그대로이고, `GrowthLockHint`는 null이다.
  - `같은값_AsOf는_10분에_한번`: 같은 값을 5분 뒤 읽으면 `AsOfUtc` 그대로, 11분 뒤 읽으면 갱신.
  - `필드보스_끝`: `G("필드 보스","Weekly", done:true, remaining:0, max:1)` → `Cleared 1, Max 1`.
- [ ] **2단계: 실행해서 실패 확인.** `dotnet test web/tests/MobiMate.Core.Tests --filter HomeworkGroupTotalsTests` → 형식이 없어 컴파일 실패.
- [ ] **3단계: 구현.**
  - `Observe` 규칙(설계 5.1):
    - `GuideTargets`마다 `Weekly` 항목을 찾는다. `IsUnlocked && MaxCount > 0`일 때만 `v = Max − Remaining`을 0..Max로 자른다. 필드 보스는 `IsCompleted`면 `v = Max`.
    - 저장값 `s`(이번 주가 아니면 0으로 본다)와 비교한다.
      - `v <= s`이면 저장.
      - `v > s`이면 다음 중 하나일 때만 저장한다: `watch.LastRead`가 이번 실행에서 읽은 값이고 `< v`, 또는 `Candidate == v`이고 `now − CandidateSinceUtc >= GuideConfirm`. 아니면 `Candidate = v`, `CandidateSinceUtc = now`.
    - 저장할 때 같은 `Cleared·Max`이고 `now − AsOfUtc < 10분`이면 건드리지 않는다.
    - 마지막에 `watch.LastRead = v`.
  - `Evaluate`의 가이드 저장 줄(60행) 바로 뒤에서, `!characterJustSwitched && obs.GrowthGuide?.Contents is { Count: > 0 }`일 때 호출한다. 캐릭터를 바꾼 직후에는 `GroupWatches.Clear()`(64행과 같은 자리).
  - 저장은 기존 서비스가 JSON 차이로 하므로 따로 할 일이 없다.
- [ ] **4단계: 실행해서 통과 확인.** 같은 명령 → 모두 PASS. 이어서 `dotnet test web/MobiMate.Web.sln` → 기존 테스트 포함 모두 PASS.
- [ ] **5단계: 커밋.** `git commit -m "숙제: 성장 가이드의 레이드·어비스·필드 보스 이번 주 횟수를 믿을 때만 장부에 저장" -- <위 파일들>`

### 작업 2: 전부 끝이면 자동 완료 (web Core)

**파일:**
- 고침: `web/src/MobiMate.Core/Homework/HomeworkEvaluator.cs` (`Evaluate`의 항목 루프 앞)
- 테스트: `web/tests/MobiMate.Core.Tests/HomeworkGroupTotalsTests.cs`

**인터페이스:**
- 쓰는 것: 작업 1의 `HomeworkGroupTotals.Current`
- 만드는 것: `internal const string GroupAllDoneEvidence = "성장 가이드(게임): 이번 주 모두 끝"`

- [ ] **1단계: 실패하는 테스트 쓰기.**
  - `레이드_4of4면_열린칸_모두_자동완료`: `Remaining 0, Max 4`가 믿어진 뒤, 체크 안 된 4칸(`raid_scars`·`raid_cavrak`·`raid_airel`·`raid_white_succubus`)이 모두 `AutoDone`이고 `Evidence == GroupAllDoneEvidence`.
  - `수동_미완료도_이김`: 그중 한 칸을 `svc.Set(Main, id, completed: false)`로 수동 미완료로 둔 뒤에도 완료.
  - `닫힌_레이드는_안_건드림`: `raid_glasgivnen`(`active: false`)은 장부에 없다.
  - `Max와_열린칸수가_다르면_안함`: `Max 5, Remaining 0` → 자동 완료 없음.
  - `어비스_3of3`: 어비스 3칸 모두 완료.
  - `필드보스는_칸을_완료로_만들지_않음`: 필드 보스 6칸 모두 장부에 완료 없음.
- [ ] **2단계: 실패 확인.** `dotnet test web/tests/MobiMate.Core.Tests --filter HomeworkGroupTotalsTests` → 새 테스트 FAIL.
- [ ] **3단계: `private static void CompleteAllWhenGroupDone(HomeworkLedger character, HomeworkCatalog catalog, DateTimeOffset now, ICollection<string> changed)` 구현.**
  - 대상 묶음은 `raid`·`abyss`(필드 보스 제외).
  - `Current(...)`가 있고 `Cleared == Max`이며 `Max == 열린 칸 수(Active && ClearGroup == 묶음)`일 때, 완료 아닌 칸을 `ManualOverride = false`로 바꾸고 기존 `Complete(st, def.Goal, GroupAllDoneEvidence, now)`로 완료한다.
  - 루프 앞, 작업 1의 `Observe` 호출 뒤에 부른다.
- [ ] **4단계: 통과 확인.** 같은 필터 PASS, 전체 `dotnet test web/MobiMate.Web.sln` PASS.
- [ ] **5단계: 커밋.** `"숙제: 게임이 레이드·어비스를 이번 주 모두 끝냈다고 하면 칸을 모두 완료"`

### 작업 3: 읽기 경로 — "?"·확인된 미완료·필드 보스·묶음 요약 (web Core)

**파일:**
- 고침: `web/src/MobiMate.Core/Homework/HomeworkService.cs` (`HomeworkAutoStatus`·`HomeworkBoard` 레코드, `GetAutoStatuses`·`GetFieldBossStatuses`·`GetBoard`·`ToCard`)
- 고침: `web/src/MobiMate.Core/Homework/HomeworkGroupTotals.cs`
- 테스트: `web/tests/MobiMate.Core.Tests/HomeworkGroupTotalsTests.cs`

**인터페이스:**
- 쓰는 것: 작업 1의 `Current`
- 만드는 것:
  - `public static int Unconfirmed(HomeworkLedger ledger, HomeworkCatalog catalog, string group, DateTimeOffset now)` — `Current`가 없으면 0. 있으면 `max(0, Cleared − 완료 체크된 열린 칸 수)`.
  - `HomeworkAutoStatus`에 마지막 선택 인자 `string? GuessLabel = null`, `string? GroupNote = null`을 추가한다(`GroupNote` 예: `게임: 이번 주 2/4 · 15:07 기준`, 시각은 KST `HH:mm`).
  - `public sealed record HomeworkGroupTotalView(string Group, string Title, int Cleared, int Max, int Unconfirmed, DateTimeOffset AsOfUtc)`
  - `HomeworkBoard`에 마지막 선택 인자 `IReadOnlyList<HomeworkGroupTotalView>? Groups = null`. `Title`은 `HomeworkCatalog.CategoryTitles`에서 가져온다.
  - `HomeworkCard`에 마지막 선택 인자 `bool Maybe = false` (개요 체크 목록용 "?").

- [ ] **1단계: 실패하는 테스트 쓰기.**
  - `게임1_체크1이면_나머지는_todo`: 화이트 서큐버스 완료 + 게임 `Cleared 1` → 나머지 3칸 `State == "todo"`, `Guess == false`, `GroupNote`에 `1/4`.
  - `게임2_체크1이면_나머지는_물음표`: 나머지 3칸 `State == "unknown"`, `Guess == true`, `GuessLabel == "?"`. 한 칸을 체크하면 남은 2칸은 `todo`.
  - `체크가_게임보다_많으면_체크유지_물음표없음`: 체크 3, 게임 1 → 체크 3 유지, 나머지 `todo`.
  - `가이드_없으면_지금처럼_unknown`: `GroupTotals` 없음 → 레이드 칸 `unknown`, `Guess == false`.
  - `필드보스_게임끝_체크없음은_done_이름없음`: `GetFieldBossStatuses` → `("done", null)`.
  - `필드보스_게임아직은_todo`: 게임 `Cleared 0` → `("todo", null)`.
  - `필드보스_이PC에서_잡은칸이_있으면_그이름`: 기존 동작 유지.
  - `지난주_값이면_모두_지금처럼`: `Current == null`이면 위 결과가 모두 기존 동작으로 돌아간다.
  - `보드에_묶음요약`: `GetBoard(Main).Groups`에 `raid` `(Cleared 2, Max 4, Unconfirmed 1)`, 체크 안 된 레이드 카드 `Maybe == true`.
  - `두_서비스가_같은_파일`: 같은 폴더의 서비스 A가 저장한 `GroupTotals`로 서비스 B의 `GetAutoStatuses`가 같은 결과를 낸다.
- [ ] **2단계: 실패 확인.** 필터 실행 → FAIL.
- [ ] **3단계: 구현.**
  - `GetAutoStatuses`: `def.ClearGroup is "raid" or "abyss"`이고 `Current`가 있을 때만 바꾼다. 완료 아님 + `Unconfirmed > 0` → `unknown` + `Guess = true` + `GuessLabel = "?"`. 완료 아님 + `Unconfirmed == 0` → `todo`. 모든 칸에 `GroupNote`. `Current`가 없으면 351행 기존 동작.
  - `GetFieldBossStatuses`: 이 PC에서 완료한 칸이 없을 때, `Current("fieldBoss")`가 `Cleared >= Max`면 `("done", null)`. `Cleared == 0`이면 `("todo", null)`. 기존 `missionCleared` 근거는 그대로 둔다.
  - `GetBoard`: `Groups`를 채운다(`Current`가 있는 `raid`·`abyss`·`fieldBoss`). `ToCard`: 위와 같은 조건이면 `Maybe = true`.
  - 웹 API는 레코드를 그대로 JSON으로 내보내므로 엔드포인트 수정은 필요 없다. 직렬화 이름(camelCase `groups`·`maybe`·`guessLabel`·`groupNote`)을 테스트 하나로 확인한다: `web/tests/MobiMate.Web.Tests`에서 보드 응답 JSON에 `"groups"` 키가 있는지.
- [ ] **4단계: 통과 확인.** `dotnet test web/MobiMate.Web.sln` 전체 PASS.
- [ ] **5단계: 커밋.** `"숙제: 게임 횟수로 레이드 칸을 ?·확인된 미완료로, 필드 보스는 다른 곳에서 끝낸 것도 완료로"`

### 작업 4: hw Core에 같은 변경 옮기기

**파일:**
- 고침: `hw/src/MobiMate.Core/Homework/{HomeworkRecords,HomeworkEvaluator,HomeworkService}.cs`
- 새로 만듦: `hw/src/MobiMate.Core/Homework/HomeworkGroupTotals.cs`
- 테스트: `hw/tests/MobiMate.Core.Tests/HomeworkGroupTotalsTests.cs` (web 것을 그대로 복사)

**인터페이스:** 작업 1~3과 같은 이름·형식. 두 Core는 줄바꿈 등 작은 차이만 있으니, 파일을 통째로 덮어쓰지 말고 작업 1~3의 diff를 같은 자리에 넣는다.

- [ ] **1단계: 테스트 파일 복사 → `dotnet test hw/MobiMateHomeWork.sln --filter HomeworkGroupTotalsTests` 실패 확인.**
- [ ] **2단계: 작업 1~3의 Core 변경을 hw에 적용.**
- [ ] **3단계: `dotnet test hw/MobiMateHomeWork.sln` 전체 PASS.**
- [ ] **4단계: 커밋.** `"숙제 앱 Core: 레이드·어비스·필드 보스 묶음 합계(웹과 같은 변경)"`

### 작업 5: 웹 화면

**파일:**
- 고침: `web/src/client/src/api/types.ts`, `web/src/client/src/features/homework.tsx`, `web/src/client/src/features/overview.tsx`
- 테스트: `web/src/client/src/features/fieldboss-pool.test.ts`에 이어 쓰거나 `raid-group.test.ts`를 새로 만든다

**인터페이스:**
- 쓰는 것: `HomeworkAuto.guessLabel?: string`, `HomeworkAuto.groupNote?: string`, `HomeworkCard.maybe?: boolean`, `HomeworkBoard.groups?: { group: string; title: string; cleared: number; max: number; unconfirmed: number; asOfUtc: string }[]`
- 만드는 것: `checklistRows(cards, groups?)` — 두 번째 인자를 선택으로 더한다.

- [ ] **1단계: 실패하는 테스트 쓰기.**
  - `checklistRows`에 `groups`를 주면 레이드 첫 카드 앞에 머리줄 `{ key: 'group:raid', title: '레이드 2/4 · 15:07 기준', ... }`이 생긴다. `unconfirmed 1`이면 `right`가 `1개는 다른 곳에서 깸, 어느 것인지 눌러 주세요`.
  - `maybe` 카드 줄은 `cls 'guess'`, `right '?'`.
  - 필드 보스 택1 줄이 완료이고 이름이 없으면 `right '끝 · 다른 곳에서 함'`.
  - 셀 글자: `guess && guessLabel`이면 `'?'`, `guessLabel`이 없으면 기존 `'클리어 추정'`. 툴팁(`title`)에 `groupNote`가 붙는다.
- [ ] **2단계: 실패 확인.** `cd web/src/client && npx vitest run` → FAIL.
- [ ] **3단계: 구현.** 시각은 브라우저 로컬 `HH:mm`(KST 사용자). 새 CSS는 만들지 않고 기존 `.guess` 모양을 쓴다.
- [ ] **4단계: 통과 확인.** `npx tsc --noEmit` 오류 0, `npx vitest run` PASS.
- [ ] **5단계: 커밋.** `"웹: 레이드 묶음 머리줄·? 칸·필드 보스 다른 곳에서 끝냄 표시"`

### 작업 6: 숙제 앱 화면

**파일:**
- 고침: `hw/src/MobiMateHomeWork/ViewModels/HomeworkBoardModel.cs`, `hw/src/MobiMateHomeWork/ViewModels/BoardViewModels.cs`
- 테스트: `hw/tests/MobiMateHomeWork.Tests/BoardIntegrationTests.cs`

**인터페이스:**
- 쓰는 것: `HomeworkAutoStatus.Guess`·`GuessLabel`·`GroupNote`, `HomeworkPoolStatus`
- 만드는 것: 셀의 `StatusText`가 `GuessLabel`을 쓰게 한다.

- [ ] **1단계: 실패하는 테스트 쓰기.**
  - `Guess`이고 `GuessLabel "?"`인 레이드 상태 → 칸 `StatusText == "?"`, 클리어 추정 강조 모양.
  - `todo` 레이드 → `CellState.Todo`.
  - 필드 보스 `("done", null)` → `StatusText == "끝 · 다른 곳에서 함"`(칸에 다 안 들어가면 `"다른 곳"`으로 줄이고 툴팁에 전체 문구).
  - 툴팁에 `GroupNote`.
- [ ] **2단계: 실패 확인.** `dotnet test hw/MobiMateHomeWork.sln --filter BoardIntegrationTests` → FAIL.
- [ ] **3단계: 구현.** 기존 레이드 칸 `Guess` 처리(102행 필드 보스와 같은 방식)를 레이드·어비스 칸에도 적용한다.
- [ ] **4단계: 통과 확인.** `dotnet test hw/MobiMateHomeWork.sln` 전체 PASS.
- [ ] **5단계: 커밋.** `"숙제 앱: 레이드 ? 칸·확인된 미완료·필드 보스 다른 곳에서 끝냄"`

### 작업 7: 최종 확인과 배포

- [ ] **1단계: 빌드·전체 테스트.** `dotnet build web/MobiMate.Web.sln`(경고 0), `dotnet test web/MobiMate.Web.sln`, `dotnet test hw/MobiMateHomeWork.sln`, 클라이언트 `npx tsc --noEmit`·`npx vitest run` 모두 통과.
- [ ] **2단계: FHD 확인.** 1920×1080에서 웹 개요·숙제 표, 숙제 앱 격자를 스크린샷으로 확인한다. 잘림·겹침·가로 스크롤이 없어야 한다.
- [ ] **3단계: 실제 데이터 확인.** 아이라 궁수로 접속해 3분 뒤 필드 보스가 `끝 · 다른 곳에서 함`, 레이드는 `1/4`이고 나머지 3칸이 `todo`인지 본다.
- [ ] **4단계: `graphify update .`**
- [ ] **5단계: `main`에 병합 → 푸시 → `powershell -File tools\deploy.ps1`.**
