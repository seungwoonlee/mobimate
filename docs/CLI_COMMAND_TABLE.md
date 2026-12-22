# 게임 CLI 명령 표 (MabinogiMobile_CLI)

> 자동 생성: `web/tools/CliResearch/make_doc.py` — 마지막 생성 2026-12-19 20:39 (게임에서 새로 읽음). CLI 실행 파일 2026-12-19 01:06.
> 손으로 쓰는 실측 메모는 `notes.json`에 더하고 다시 생성한다. 게임하는 동안 `record.py`(녹화기)를 켜 두면 값이 바뀐 필드가 `records/`에 쌓인다.

## 개요

- CLI(`MabinogiMobile_CLI.exe`)는 .NET 10 NativeAOT로 만든 얇은 중계기다. 명령 이름·응답은 게임 클라이언트가 정한다(모르는 명령은 게임이 `unknown_command`로 거절). 사용법: `MabinogiMobile_CLI <dispatch-command> [body]`, `capabilities`, `status`.
- `status`는 게임 연결만 알려 준다: `{"pipe":"connected"}` 또는 `{"pipe":"disconnected","reason":"game_off",...}`. 게임이 꺼져 있으면 모든 명령이 약 5.03초 기다린 뒤 이 응답을 준다(2026-10-22 실측).
- 응답 시간은 보통 약 93ms, 20개를 동시에 불러도 문제없다(2026-10-22 실측).
- 파이프로 받은 출력은 대개 UTF-8이고 한글은 \uXXXX로 이스케이프된다. 콘솔에 바로 찍으면 cp949로 나올 수 있다.
- CLI 실행 파일은 게임 업데이트 없이도 갱신된다(2026-10-22 09:25 갱신, 명령 목록은 그대로 28개). 2026-11-05에 31개(성장 가이드·거래소 시세 2개 추가), 2026-12-17 시즌3 업데이트 뒤에도 31개.
- 게임 데이터(global-metadata.dat 문자열 표)에는 공개 명령 외에 조회형 명령 이름이 더 있다. 2026-12-17 현재 모두 unknown_command — 아래 '숨은 명령' 표 참조. 녹화기(record.py)가 CLI가 바뀔 때마다 다시 확인한다.
- 랭킹·서버 순위·랭킹 딱지 정보는 어느 공개 명령에도 없다(2026-10-22 전수 조사). `Title`은 칭호 문자열뿐이다.
- 게임의 '남은 클리어 전리품'(레이드 화면의 1/1·0/1)은 CLI에 없다. 그래서 앱이 보기 전에 깬 레이드는 알 수 없고, 레이드·어비스·필드 보스는 완료를 본 게 아니면 '미확인'으로 둔다(2026-10-22). 2026-11-05부터 `get_growth_guide`가 콘텐츠 가이드 판의 남은 횟수(RemainingCount)를 주고, 2026-12-17부터 최대 횟수(MaxCount)·보유량(OwnedAmount)도 준다.

## 명령 목록 (31개)

| 명령 | 범위 | 종류 | 앱 사용 | 설명 |
|---|---|---|---|---|
| `capabilities` | - | 조회 |  | 사용할 수 있는 명령 목록 |
| `get_current_environment` | 캐릭터(현재 위치) | 조회 | ✓ | 현재 위치·날씨·시간 조회 |
| `write_chat` | - | 변경 |  | 채팅 메시지 보내기 |
| `get_activity` | 캐릭터 | 조회 | ✓ | 현재 자동 진행·자동 이동·전투·행동 상태 조회 |
| `get_my_info` | 캐릭터 | 조회 | ✓ | 내 캐릭터의 기본 정보·능력치·현재 상태·생활 스킬 레벨 조회 |
| `get_quests` | 캐릭터 | 조회 | ✓ | 퀘스트 트래커 항목 목록 |
| `get_currencies` | 캐릭터 | 조회 | ✓ | 주요 재화 보유량 조회 |
| `get_near_npcs` | - | 조회 |  | 근처의 대화할 수 있는 NPC 조회 |
| `get_near_pcs` | - | 조회 | ✓ | 근처 플레이어 조회 |
| `get_inventory` | 캐릭터 | 조회 |  | 가방 현재/최대 무게 조회 |
| `get_music_scores` | 캐릭터 | 조회 |  | 보유한 게임 제공 악보 목록 |
| `play_music_score` | - | 변경 |  | 악보 연주 시작 |
| `get_instruments` | 캐릭터 | 조회 |  | 보유 악기 목록 |
| `change_instrument` | - | 변경 |  | 보유 악기 장착(바꾸기) |
| `get_items` | 캐릭터+계정 창고 | 조회 | ✓ | 보유 아이템과 개수 목록(가방·계정 창고·캐릭터 창고), 채집 재료·음식 포함 |
| `get_social_actions` | - | 조회 |  | 행동(Behaviours)과 표정(Facials) 목록 |
| `stop_action` | - | 변경 | ✓ | 멈출 수 있는 현재 행동 멈추기(악기 연주·의자 앉기·자동 진행·운반·채집) |
| `stand_up` | - | 변경 | ✓ | 앉은 상태(/앉기)에서 일어나기 |
| `get_daily_missions` | **캐릭터**(명세: for my character) | 조회 | ✓ | 내 캐릭터의 진행 중인 일일 미션 목록(목표·진행도·완료 여부) |
| `get_weekly_missions` | **계정**(명세: for my account) | 조회 | ✓ | 내 계정의 진행 중인 주간 미션 목록(목표·진행도·완료 여부) |
| `get_growth_guide` | 캐릭터 | 조회 | ✓ | 일일·주간 성장 가이드(콘텐츠 가이드) 항목 목록: 열림 여부·완료 여부·남은 횟수 |
| `get_gatherable_items` | 캐릭터 | 조회 | ✓ | 생활 스킬 레벨 조건을 채운 채집 가능 아이템 전부와 도구 준비 여부 |
| `execute_gathering` | - | 변경 | ✓ | 지정한 아이템을 목표 수량까지 채집, 낚시 전용 아이템이면 자동 낚시 시작 |
| `get_alterable_items` | 캐릭터 | 조회 |  | 가공 레시피 목록(가공 가능 여부·모자란 재료). 가공은 제작(get_craftable_items)과 별개이고, 추출액·포자·가루·실크·목재는 여기서 만든다 |
| `get_altering_works` | 캐릭터 | 조회 | ✓ | 진행 중·완료된 가공 작업과 남은 시간 조회 |
| `execute_altering` | - | 변경 |  | 지정한 가공 레시피를 대기열에 넣기(시설까지 이동 포함) |
| `complete_altering_work` | - | 변경 | ✓ | 한 시설의 완료된 가공 작업을 모두 받기(시설까지 이동 포함) |
| `get_craftable_items` | 캐릭터 | 조회 |  | 제작 레시피 목록(제작 가능 여부·전체 재료·성공률). 가공 레시피는 get_alterable_items에 있다 |
| `execute_crafting` | - | 변경 |  | 지정한 레시피 제작(시설까지 이동·결과 수령 포함) |
| `get_market_prices` | 계정(거래소) | 조회 |  | 거래소 항목과 최저 단가 조회: 아이템 이름으로, 분류/하위 분류로, 또는 내 관심 목록 |
| `get_market_price_detail` | 계정(거래소) | 조회 |  | 거래소 항목 하나의 상세 가격 요약과 가격대(최저 단가 3개까지와 수량) 조회 |

## 명령별 상세

### `capabilities`

- 설명: 사용할 수 있는 명령 목록
- 출력(명세): { commands: [...] }. loading: true가 함께 오면 목록이 아직 다 준비되지 않은 것이다. 사용자가 게임에 들어온 뒤 다시 조회한다.
- 실측: 명령 목록·설명·예시. `loading: true`면 아직 준비 중이니 게임 접속 뒤 다시 읽는다.

| 필드 | 타입 | 녹화 중 바뀐 횟수 |
|---|---|---|
| `commands[]` | array |  |
| `commands[].Command` | string |  |
| `commands[].Description` | string |  |
| `commands[].BodyExample` | string |  |
| `commands[].OutputExample` | string |  |
| `commands[].Note` | string |  |
| `commands[].Metadata.requiresConfirm` | string |  |

### `get_current_environment`

- 설명: 현재 위치·날씨·시간 조회
- 출력(명세): { ChannelDisplayName, GameSpaceDisplayName, WorldPosition, Weather, ErinnNow, Housing: { IsInHousing, IsOwnedHousing, CanEnterHousing, CannotEnterHousingReason, CanExitHousing } }. Housing = 마이홈 안에 있는지, 내 집인지, 지금 내 마이홈으로 갈 수 있는지, 지금 집에서 나갈 수 있는지.
- 명세 메모: ErinnNow는 게임 안 시간(에린 달력)이다.
- 실측: `GameSpaceDisplayName`이 지역 판정의 핵심(레이드·어비스 전용 지역 이름, 요일 던전 'OO V' 등). 로딩·맵 이동 중엔 빈 값.
- 실측: 레이드 지역 실측: 카브락 어려움 `먼 바다의 바위 협곡`, 에이렐 어려움 `먼 바다의 춤추는 바람`, 서큐버스 매우 어려움 `먼 바다의 빛바랜 환영`. 클리어 뒤 '콜헨'으로 바뀐다.
- 실측: 어비스: `허상의 정박지`·`광기의 동굴`·`흩어진 물길`(지역 이름 = 어비스 이름).

| 필드 | 타입 | 녹화 중 바뀐 횟수 |
|---|---|---|
| `ChannelDisplayName` | string | 212 |
| `GameSpaceDisplayName` | string | 211 |
| `WorldPosition.X` | number | 880 |
| `WorldPosition.Y` | number | 883 |
| `Weather` | string | 158 |
| `ErinnNow` | string | 3069 |
| `Housing.IsInHousing` | bool | 381 |
| `Housing.IsOwnedHousing` | bool | 107 |
| `Housing.CanEnterHousing` | bool | 380 |
| `Housing.CannotEnterHousingReason` | string | 108 |
| `Housing.CanExitHousing` | bool | 107 |

### `write_chat`

- 설명: 채팅 메시지 보내기
- 입력(body) 예: `안녕하세요`
- 출력(명세): 성공: status accepted, body { message } / 실패: status invalid_body, body { error, message } (message_too_long이면 length도 포함) / 실패: status rejected, body { error: unsupported_command, message } — 행동·표정이 아닌 '/'·'#' 예약 명령 / 실패: status rejected, body { error: rate_limited, message, retryAfterSeconds } — retryAfterSeconds 뒤 다시 시도 / 실패: status rejected, body { error: inappropriate_text | user_declined | confirm_timeout | blocked | not_enough_currency, message }
- 명세 메모: 호출할 때마다 게임 안에 보낼 문장을 그대로 보여 주는 확인 창이 뜬다. 사용자가 게임 창에서 보내기를 눌러야 전송되고, 사용자가 답할 때까지(최대 몇 분) 이 호출은 끝나지 않으니 사용자에게 게임을 확인하라고 알린다. user_declined는 사용자가 취소를 누른 것이다. 사용자가 다시 요청하지 않는 한 같은 문장을 다시 보내지 않는다. 확인 창 전에 서버 금칙어 검사를 거친다. 욕설·비방·개인정보는 inappropriate_text로 거절되니 그대로 재시도하지 말고 문장을 고친다. 최대 50자, JSON이 아닌 문자열 그대로. 일반 채팅, get_social_actions의 ChatCommands에 나온 행동 명령 그대로(예: /전통댄스, /손인사1 — /춤·/인사 같은 표시 이름은 명령이 아님), 표정의 EmojiText를 받는다. 그 밖의 예약 명령(/지역·/파티 같은 채널 전환, 긴급 탈출, 암호 #...)과 모르는 '/' 명령은 unsupported_command로 거절된다. rate_limited면 retryAfterSeconds만큼 기다린 뒤 다시 시도한다. 행동·표정 명령은 채팅으로 보이지 않고 실행된다. 관련: get_social_actions
- 실측: 매번 게임 안 확인 창이 뜬다. 앱은 사용자가 누를 때만 쓴다.

### `get_activity`

- 설명: 현재 자동 진행·자동 이동·전투·행동 상태 조회
- 출력(명세): autoPlay: { IsAutoPlaying, CanStartAutoPlay, AutoPlayTarget, AutoPlayTargetDisplayName }. AutoPlayTarget = none, quest, goddess_mission, shortcut, division_objective, recommended_activity, guide_mission. 대상 분류를 말할 때는 AutoPlayTargetDisplayName을 그대로 쓰고, 없으면 AutoPlayTarget을 번역하지 말고 분류를 생략한다 / autoTravel: { IsAutoTraveling, AutoTravelRemainingPositionCount } / combatState: { IsDead, IsInCombat } / dialogue: { IsDialoguePlaying, IsDialogueNextAvailable, IsWaitingForSelection } / Dungeon: { State, IsBossBattleInProgress }. State = NotInDungeon, Entering, InProgress, Cleared / Battlefield: { IsInBattleField } / IsAbyssResultSequencePlaying / Tutorial: { IsPlaying } / Scenario: { IsInScenario, IsSequencePlaying } / Performance: { IsPlaying, InstrumentName, MusicTitle, IsCopyingAllowed, IsLoop, StartAt, TotalDurationSeconds, ElapsedSeconds, RemainingSeconds, ChannelCount }. InstrumentName = 장착한 악기 표시 이름, 없으면 빈 값 / Interaction: { HasTarget, IsTargetAttackable, AvailableInteractionType, LastRunningInteractionType, TargetKind }. 캐릭터가 지금 상호작용할 수 있는 것. HasTarget = 앞에 대상이 잡혀 있음. AvailableInteractionType = 예: Gathering, Talk, 또는 None. TargetKind = DungeonEntrance, Elevator, Fountain, CutscenePlayProp, Gimmick, Prop, Actor, None / Mode: { MainButtonState, MountPartState, SitState, IsPlayingMiniGame, IsHousingEditMode }. MainButtonState = Hide, Stop, Combat, Interaction, Compass, ScenarioQTE, Fishing, FishingPull, Housing. MountPartState = None, Mounted, Dismounted, Spawned. SitState = None, Sitting. Sitting은 의자에 앉은 상태로 stop_action으로 멈춘다. /앉기는 SitState에 나타나지 않는다
- 실측: 2026-10-15 게임 업데이트로 IsGathering·IsAltering·IsCrafting·IsPlayingInstrument·IsSitting·IsOverweight·CurrentAction·CanStopCurrentAction이 빠지고 Mode·Performance·Interaction·IsReviving이 생겼다.
- 실측: `Dungeon.State`: 요일 던전 처치 순간부터 약 17초 `Cleared`(2026-10-12 실측). 레이드 중에는 계속 `NotInDungeon`(2026-10-22 서큐버스 실측).
- 실측: 판정 후보(실측 필요): `Dungeon.IsBossBattleInProgress`, `IsAbyssResultSequencePlaying`(어비스 결과 연출), `Battlefield.IsInBattleField`, `Scenario.*`, `IsDialoguePlaying`.
- 실측: 레이드 중(에이렐, 2026-10-22): `Dungeon.State`는 계속 `NotInDungeon`, `Dungeon.IsBossBattleInProgress`도 바뀌지 않았다. 레이드 판정에는 쓸 수 없다. 요일 던전·심층 던전은 처치 순간 `State`가 `Cleared`, `IsBossBattleInProgress`가 true로 바뀐다(나갈 때까지 유지).
- 실측: **어비스 클리어 순간**(2026-10-23 09:54:15, 광기의 동굴 매우 어려움): `IsAbyssResultSequencePlaying`이 false→true가 되고(약 47초 뒤 09:55:02 true→false), 같은 순간 보상 재화가 들어오고 진행 퀘스트가 사라진다. 어비스 결과 연출이 나오는 동안만 true라 클리어 직후를 알 수 있다. 실패했을 때도 true가 되는지는 아직 못 봤다(실측 필요) — 그래서 앱은 아직 이 값만으로 완료하지 않고 재화(마물 퇴치 증표) 판정을 쓴다.

| 필드 | 타입 | 녹화 중 바뀐 횟수 |
|---|---|---|
| `IsAutoPlaying` | bool | 625 |
| `CanStartAutoPlay` | bool | 113 |
| `AutoPlayTarget` | string | 360 |
| `AutoPlayTargetDisplayName` | string | 344 |
| `IsAutoTraveling` | bool | 996 |
| `AutoTravelRemainingPositionCount` | int | 1696 |
| `IsDead` | bool | 111 |
| `IsInCombat` | bool | 475 |
| `IsDialoguePlaying` | bool | 326 |
| `IsDialogueNextAvailable` | bool | 283 |
| `IsWaitingForSelection` | bool | 206 |
| `Dungeon.State` | string | 228 |
| `Dungeon.IsBossBattleInProgress` | bool | 174 |
| `Battlefield.IsInBattleField` | bool | 127 |
| `IsAbyssResultSequencePlaying` | bool | 111 |
| `Tutorial.IsPlaying` | bool | 111 |
| `Scenario.IsInScenario` | bool | 201 |
| `Scenario.IsSequencePlaying` | bool | 259 |
| `Performance.IsPlaying` | bool | 111 |
| `Performance.InstrumentName` | string | 115 |
| `Performance.MusicTitle` | string | 111 |
| `Performance.IsCopyingAllowed` | bool | 111 |
| `Performance.IsLoop` | bool | 111 |
| `Performance.StartAt` | string | 111 |
| `Performance.TotalDurationSeconds` | number | 111 |
| `Performance.ElapsedSeconds` | number | 111 |
| `Performance.RemainingSeconds` | number | 111 |
| `Performance.ChannelCount` | int | 111 |
| `Interaction.HasTarget` | bool | 938 |
| `Interaction.IsTargetAttackable` | bool | 542 |
| `Interaction.AvailableInteractionType` | string | 512 |
| `Interaction.LastRunningInteractionType` | string | 269 |
| `Interaction.TargetKind` | string | 946 |
| `Mode.MainButtonState` | string | 1430 |
| `Mode.MountPartState` | string | 521 |
| `Mode.SitState` | string | 111 |
| `Mode.IsPlayingMiniGame` | bool | 111 |
| `Mode.IsHousingEditMode` | bool | 111 |

### `get_my_info`

- 설명: 내 캐릭터의 기본 정보·능력치·현재 상태·생활 스킬 레벨 조회
- 출력(명세): { Title, RealmName, Level, EnabledCombatJobDisplayName, CombatScore, LivingScore, AttractivenessScore, DecorScore, HealthMax, AttackPower, DefencePower, STR, DEX, INT, LUCK, WILL, ArcaneResistance, PaladinStats: { PaladinAttackPower, PaladinDefencePower, JusticePower, JudgementPower, OrderPower, BlessingPower }, Vitals: { HealthCurrent, HealthMax, ShieldAmount, ShieldMax, SatietyValue, SatietyMax, SatietyRatio, InventoryWeightCurrent, InventoryWeightMax, ActiveBuffCount }, LivingSkills: [{ DisplayName, Level, Exp, MaxExp }] }. 능력치 필드는 모두 { DisplayName, Value } 객체이고 능력치 이름은 DisplayName을 그대로 쓴다. Vitals = 현재 상태(생명력·보호막·포만감·가방 무게·적용 중인 버프 수). LivingSkills = 생활 스킬 레벨과 다음 레벨까지의 현재/필요 경험치(최고 레벨이면 Exp·MaxExp 생략). 위치·날씨·마이홈은 get_current_environment, 연주 등 진행 중인 활동은 get_activity에 있다.
- 실측: `Title` = 칭호(랭킹 딱지 아님). 전투력·마도저항·스탯·가방 무게(Vitals.InventoryWeight*).
- 실측: 가방 최대 무게가 3.4e38(float 최대)로 오는 때가 있다 → 앱은 비정상 값으로 거른다.

| 필드 | 타입 | 녹화 중 바뀐 횟수 |
|---|---|---|
| `Title` | string | 181 |
| `RealmName` | string | 61 |
| `Level` | int | 61 |
| `EnabledCombatJobDisplayName` | string | 62 |
| `CombatScore.DisplayName` | string | 61 |
| `CombatScore.Value` | int | 206 |
| `LivingScore.DisplayName` | string | 61 |
| `LivingScore.Value` | int | 75 |
| `AttractivenessScore.DisplayName` | string | 61 |
| `AttractivenessScore.Value` | int | 182 |
| `DecorScore.DisplayName` | string | 61 |
| `DecorScore.Value` | int | 63 |
| `HealthMax.DisplayName` | string | 61 |
| `HealthMax.Value` | int | 431 |
| `AttackPower.DisplayName` | string | 61 |
| `AttackPower.Value` | int | 447 |
| `DefencePower.DisplayName` | string | 61 |
| `DefencePower.Value` | int | 207 |
| `ArcaneResistance.DisplayName` | string | 61 |
| `ArcaneResistance.Value` | int | 71 |
| `STR.DisplayName` | string | 61 |
| `STR.Value` | int | 205 |
| `DEX.DisplayName` | string | 61 |
| `DEX.Value` | int | 204 |
| `INT.DisplayName` | string | 61 |
| `INT.Value` | int | 206 |
| `LUCK.DisplayName` | string | 61 |
| `LUCK.Value` | int | 228 |
| `WILL.DisplayName` | string | 61 |
| `WILL.Value` | int | 198 |
| `PaladinStats.PaladinAttackPower.DisplayName` | string | 61 |
| `PaladinStats.PaladinAttackPower.Value` | int | 62 |
| `PaladinStats.PaladinDefencePower.DisplayName` | string | 61 |
| `PaladinStats.PaladinDefencePower.Value` | int | 62 |
| `PaladinStats.JusticePower.DisplayName` | string | 61 |
| `PaladinStats.JusticePower.Value` | int | 62 |
| `PaladinStats.JudgementPower.DisplayName` | string | 61 |
| `PaladinStats.JudgementPower.Value` | int | 62 |
| `PaladinStats.OrderPower.DisplayName` | string | 61 |
| `PaladinStats.OrderPower.Value` | int | 62 |
| `PaladinStats.BlessingPower.DisplayName` | string | 61 |
| `PaladinStats.BlessingPower.Value` | int | 62 |
| `Vitals.HealthCurrent` | int | 462 |
| `Vitals.HealthMax` | int | 431 |
| `Vitals.ShieldAmount` | int | 174 |
| `Vitals.ShieldMax` | int | 172 |
| `Vitals.SatietyValue` | int | 1313 |
| `Vitals.SatietyMax` | int | 61 |
| `Vitals.SatietyRatio` | number | 1313 |
| `Vitals.InventoryWeightCurrent` | number | 461 |
| `Vitals.InventoryWeightMax` | number | 189 |
| `Vitals.ActiveBuffCount` | int | 614 |
| `LivingSkills[]` | array |  |
| `LivingSkills[].DisplayName` | string | 1220 |
| `LivingSkills[].Level` | int | 1220 |
| `LivingSkills[].Exp` | int | 1126 |
| `LivingSkills[].MaxExp` | int | 1111 |

### `get_quests`

- 설명: 퀘스트 트래커 항목 목록
- 출력(명세): { QuestTitle, Source, SourceDisplayName, Objectives[] } 배열. 지금 보이고 실행할 수 있는 퀘스트 트래커 항목만 준다. Source: main, pinned_sub, auto_register_sub, auto_register_candidate_sub, event, goddess_mission, shortcut, division_objective, guide_mission, recommended_activity. 분류를 말할 때는 SourceDisplayName을 그대로 쓰고, 없는 항목은 Source를 번역하지 말고 퀘스트 제목으로만 말한다. Objectives: { Description, IsCompleted, Count, Goal }
- 명세 메모: 활성화된 퀘스트 트래커 탭의 항목만 준다.
- 실측: 퀘스트 트래커의 **현재 탭**에 보이는 것만 준다. 길드 의뢰 등은 트래커에 걸려 있어야 보인다.
- 실측: Source `recommended_activity`(추천, 예: '요일 던전 소탕')·`guide_mission`도 온다.
- 실측: 필드 보스 앙그르바한: 처치하면 '토벌' 퀘스트가 '영역 나가기'로 바뀐다(2026-10-05). 처치 순간 목록이 잠깐 빈다.
- 실측: 코드에 `includeTrackerId` 입력이 있지만 공개 채널에서 `{"includeTrackerId":true}`를 줘도 ID가 붙지 않는다(2026-10-22). 잠긴 `execute_quest_tracker`(QuestTrackerId로 트래커 퀘스트 실행)용으로 보인다.
- 실측: **레이드 클리어 = 퀘스트**(2026-10-22 에이렐 매우 어려움 실측): 레이드 지역에 들어가면 `[에이렐] 클리어`(목표: 파티의 남은 부활 횟수 5/5)가 뜨고, 처치 약 10초 뒤 `[에이렐] 토벌 완료`(목표: 포탈을 사용하여 출항선으로 이동)로 바뀐다. 앱은 `<보스> 토벌 완료`가 보이면 그 레이드를 완료로 본다(카브락·서큐버스 이름은 같은 형식으로 추정, 실측 필요).
- 실측: **뱅가드 브리치**(2026-10-22 힐러#2 1회 실측): 평소 트래커에 `[긴급 의뢰] 뱅가드 브리치`(목표 `작전 장소로 이동 N/3`, 캐릭터별 진행)가 있다. 안에 들어가면 `뱅가드 브리치 클리어`(목표가 단계별로 바뀜: 소환의 결계 활성화 → 적 처치 → 캠프파이어 → 지름길 → 이동 → 보스 처치하기)로 바뀌고, 처치 순간 목록이 잠깐 빈 뒤 `[긴급 의뢰]`가 돌아오면서 `0/3 → 1/3`이 된다. 지역 이름 `뱅가드 브리치 • 늑대의 숲`. 앱은 이 N/3으로 남은 횟수를 센다.
- 실측: 뱅가드 처치 순간마다 퀘스트 목록이 잠깐 빈다. 3/3을 채운 뒤 `[긴급 의뢰]`가 어떻게 남는지는 아직 못 봤다(바로 이벤트 맵으로 이동해 목록이 비어 있었다).
- 실측: **어비스 진행 퀘스트**: 어비스 지역에 들어가면 `[<던전 이름>] 클리어`(예: `[광기의 동굴] 클리어`)가 트래커에 뜨고, 클리어 순간(결과 연출이 시작될 때) 사라진다. 연출이 끝나면(약 47초 뒤) 다시 뜬다. 던전 안에서는 목록이 자주 잠깐 빈다(몬스터 처치 등 퀘스트 갱신). 난이도는 퀘스트 이름에 없다.

| 필드 | 타입 | 녹화 중 바뀐 횟수 |
|---|---|---|
| `[]` | array | 1245 |
| `[].QuestTitle` | string | 6322 |
| `[].Source` | string | 6326 |
| `[].SourceDisplayName` | string | 5893 |
| `[].Objectives[]` | array | 6 |
| `[].Objectives[].Description` | string | 7468 |
| `[].Objectives[].IsCompleted` | bool | 7486 |
| `[].Objectives[].Count` | int | 7471 |
| `[].Objectives[].Goal` | int | 7468 |

### `get_currencies`

- 설명: 주요 재화 보유량 조회
- 출력(명세): { DisplayName, Amount } 배열
- 실측: 레이드 클리어 보상(실측): 에이렐·서큐버스 골드 약 +101,100~101,200·하트 토큰 +3, 카브락 골드 +1,100·하트 +3·원정의 증거 +24(어려움). 어비스(매우 어려움) 마물 퇴치 증표 +300·골드 +100,200·하트 +1.
- 실측: 에이렐 매우 어려움(2026-10-22 22:55:05): 골드 +101,200, 하트 토큰 +3 — 토벌 완료 퀘스트보다 약 10초 먼저 들어온다.
- 실측: 뱅가드 브리치 1회(2026-10-22): 골드 +100,000, 마물 퇴치 증표 +10, 정령의 날개 +300.
- 실측: 뱅가드 브리치 2·3회(2026-10-22): 2회째 골드 +100,000, 3회째 +120,000(정령의 날개 +300·증표 +10은 같다). 던전 안 몹 골드는 +99 수준.
- 실측: **어비스 클리어 보상 4건**(2026-10-23, 결과 연출이 시작되는 순간 한꺼번에): 허상의 정박지 골드 +140,250·증표 +300·심해의 화석 +20·하트 +1(난이도 미확인) / 광기의 동굴 매우 어려움 +100,200·증표 +300·화석 없음·하트 +1 / 광기의 동굴 매우 어려움 2 +140,250·+300·화석 +20·+1 / 흩어진 물길 매우 어려움 2 +40,250·+300·화석 +20·+1. 해석: 매우 어려움 2의 기본 골드는 +40,250이고 앞의 세 판에 +100,000이 더 붙었다(140,250=40,250+100,000, 100,200=100,000+200). 네 번째 판에는 그 +100,000이 없었다 → 하루 3회 보너스일 가능성(추측, 2026-10-04에 3곳 모두 +100,200이었던 것과 맞음). **골드 총액으로 난이도를 구분하면 안 된다.** 난이도 신호 후보는 심해의 화석 +20(매우 어려움 2에만 붙음). 증표 +300·하트 +1은 난이도와 무관하다. 앱의 어비스 완료 판정(지역 안 증표 +200 이상)은 어느 난이도에서도 맞다.
- 실측: 2026-12-17 시즌3: 새 재화 `자동 나침반 배터리`(상시 재화로 보임)·`겨울 냥 발바닥 스탬프`(이벤트)가 목록에 생김. 배터리는 같은 서버 캐릭터가 함께 쓰며(최대 850, 멤버십 1,150) 2026-12-22부터 앱에서 계정 공통 재화로 보인다.

| 필드 | 타입 | 녹화 중 바뀐 횟수 |
|---|---|---|
| `[]` | array |  |
| `[].DisplayName` | string | 3219 |
| `[].Amount` | int | 4023 |

### `get_near_npcs`

- 설명: 근처의 대화할 수 있는 NPC 조회
- 출력(명세): { Name, Title, DisplayName, Distance } 배열
- 명세 메모: 검색 반경 30. 대화할 수 있는 NPC와 NPC 동료만 준다.

| 필드 | 타입 | 녹화 중 바뀐 횟수 |
|---|---|---|
| `[]` | array | 87 |

### `get_near_pcs`

- 설명: 근처 플레이어 조회
- 출력(명세): { RealmName, Title, Distance, ClothesCount, CrowdAppearanceColorCount, IsRobeWeared, IsHoodOn, IsWeaponHidden, Level, EnabledCombatJobDisplayName, CombatScore, LivingScore, AttractivenessScore, IsFriend, IsInParty, HasGuild, IsSameGuild, IsCoOwner, IsInCombat, Performance } 배열. IsCoOwner = 지금 있는 마이홈의 공동 소유자, 마이홈 밖에서는 항상 false. Performance: { IsPlaying, MusicTitle, IsCopyingAllowed, IsLoop, StartAt, TotalDurationSeconds, ElapsedSeconds, RemainingSeconds, ChannelCount }. IsLoop는 현재 반복 설정. MusicTitle·IsCopyingAllowed·StartAt·TotalDurationSeconds·ElapsedSeconds는 IsPlaying이 true일 때만, RemainingSeconds는 TotalDurationSeconds > 0일 때만 온다
- 명세 메모: 검색 반경 30. 관련: write_chat
- 실측: 반경 약 30m만. 이름·사망 여부는 없다. `Performance.IsPlaying`(연주 중)은 있다.
- 실측: `Title`은 칭호. 랭킹 딱지 없음.

| 필드 | 타입 | 녹화 중 바뀐 횟수 |
|---|---|---|
| `[]` | array | 343 |
| `[].RealmName` | string | 7731 |
| `[].Title` | string | 7726 |
| `[].Distance` | number | 11026 |
| `[].ClothesCount` | int | 8232 |
| `[].CrowdAppearanceColorCount` | int | 7726 |
| `[].IsRobeWeared` | bool | 7987 |
| `[].IsHoodOn` | bool | 8062 |
| `[].IsWeaponHidden` | bool | 7972 |
| `[].Performance.IsPlaying` | bool | 7740 |
| `[].Performance.MusicTitle` | string | 7740 |
| `[].Performance.IsCopyingAllowed` | bool | 7740 |
| `[].Performance.IsLoop` | bool | 7734 |
| `[].Performance.StartAt` | string | 7740 |
| `[].Performance.TotalDurationSeconds` | number | 7740 |
| `[].Performance.ElapsedSeconds` | number | 7795 |
| `[].Performance.RemainingSeconds` | number | 7795 |
| `[].Performance.ChannelCount` | int | 7740 |
| `[].Level` | int | 7748 |
| `[].EnabledCombatJobDisplayName` | string | 8313 |
| `[].CombatScore` | int | 8515 |
| `[].LivingScore` | int | 8393 |
| `[].AttractivenessScore` | int | 8406 |
| `[].IsFriend` | bool | 7727 |
| `[].IsInParty` | bool | 7755 |
| `[].HasGuild` | bool | 7844 |
| `[].IsSameGuild` | bool | 7739 |
| `[].IsCoOwner` | bool | 7726 |
| `[].IsInCombat` | bool | 8040 |

### `get_inventory`

- 설명: 가방 현재/최대 무게 조회
- 출력(명세): { CurrentInventoryWeight, CurrentInventoryWeightAsDecimal, MaxInventoryWeight, MaxInventoryWeightAsDecimal }
- 명세 메모: 아이템 목록은 get_items. 관련: get_items, get_music_scores
- 실측: 가방 무게 현재/최대. Decimal 판도 같이 온다.

| 필드 | 타입 | 녹화 중 바뀐 횟수 |
|---|---|---|
| `CurrentInventoryWeight` | number | 465 |
| `CurrentInventoryWeightAsDecimal` | int | 406 |
| `MaxInventoryWeight` | number | 193 |
| `MaxInventoryWeightAsDecimal` | int | 193 |

### `get_music_scores`

- 설명: 보유한 게임 제공 악보 목록
- 출력(명세): { Location, DisplayTitle, IsCopyingAllowed, IsLocked } 배열. Location: inventory, account_storage, character_storage
- 명세 메모: body(문자열 그대로)는 제목 부분 일치 필터(대소문자 무시). 비우면 전부. 게임이 준 악보(NPC 상점·보상)만 나온다. 플레이어가 작곡·복사한 악보는 빠지고 AI 커넥터로 연주할 수 없다. 관련: play_music_score, get_inventory

| 필드 | 타입 | 녹화 중 바뀐 횟수 |
|---|---|---|
| `[]` | array |  |
| `[].Location` | string | 74 |
| `[].DisplayTitle` | string | 74 |
| `[].IsCopyingAllowed` | bool | 74 |
| `[].IsLocked` | bool | 74 |

### `play_music_score`

- 설명: 악보 연주 시작
- 입력(body) 예: `{"title":"<DisplayTitle from get_music_scores>"}`
- 출력(명세): 성공: status accepted / 실패: status invalid_body (title 없음), rejected (error: not_found | user_composed_not_allowed | no_instrument | not_available_on_combat | not_available_on_riding | not_available_on_dead | system_error)
- 명세 메모: title: 문자열(get_music_scores의 DisplayTitle). 같은 제목이 여럿이면 그중 하나를 연주한다. 게임이 준 악보(NPC 상점·보상)만 연주할 수 있고, 플레이어가 작곡·복사한 악보에만 맞는 제목은 user_composed_not_allowed로 거절된다. 연주할 수 없으면 no_instrument / not_available_on_combat / not_available_on_riding / not_available_on_dead, 그 밖의 실패는 system_error. 관련: get_music_scores

### `get_instruments`

- 설명: 보유 악기 목록
- 출력(명세): { Name, Durability, IsEquipped } 배열. IsEquipped는 지금 장착해 악보 연주에 쓰는 악기
- 명세 메모: body(문자열 그대로)는 이름 부분 일치 필터(대소문자 무시). 비우면 전부. 악보를 연주하려면 장착한 악기(IsEquipped)가 있어야 한다. 없으면 play_music_score가 no_instrument로 거절되니 change_instrument로 먼저 장착한다. 관련: change_instrument, play_music_score

| 필드 | 타입 | 녹화 중 바뀐 횟수 |
|---|---|---|
| `[]` | array |  |
| `[].Name` | string | 195 |
| `[].Durability` | int | 195 |
| `[].IsEquipped` | bool | 206 |

### `change_instrument`

- 설명: 보유 악기 장착(바꾸기)
- 입력(body) 예: `{"name":"<Name from get_instruments>"}`
- 출력(명세): 성공: status accepted / 실패: status invalid_body (name 없음), rejected (error: not_found | is_playing_instrument | not_available_on_dead | level_requirement | invalid_target | failed_unequip | system_error)
- 명세 메모: name: 문자열(get_instruments의 Name). 같은 이름이 여럿이면 그중 하나를 장착한다. 연주 중이면 is_playing_instrument, 사망 중이면 not_available_on_dead, 레벨이 모자라면 level_requirement로 거절된다. 이미 장착한 악기를 요청하면 accepted. 관련: get_instruments, play_music_score

### `get_items`

- 설명: 보유 아이템과 개수 목록(가방·계정 창고·캐릭터 창고), 채집 재료·음식 포함
- 입력(body) 예: `{"category":"Ingredient","name":"<part of the name, optional>"}`
- 출력(명세): { DisplayName, Category, CategoryDisplayName, Count, Location, IsLocked } 배열. Location: inventory, account_storage, character_storage. Category 예: Food, Ingredient, Consumable, Consumable_Box, Consumable_Growth, Quest. 분류를 말할 때는 CategoryDisplayName을 그대로 쓴다.
- 명세 메모: 소비 분류 아이템(음식·재료·채집물 등)만 다룬다. 장비·의상·펫은 없다. 선택 필터 둘 다 부분 일치·대소문자 무시: 'category'는 가방 하위 분류 코드(영어 Category 값), 'name'은 표시 이름. body를 빼면 전체 목록. 관련: get_inventory
- 실측: Location: inventory·account_storage·character_storage. 응답이 커서 앱은 시간 제한 10초.
- 실측: 레이드 고유 조각: 에이렐 '선율을 품은 하프 조각', 서큐버스 '꿈을 비추는 거울 조각'. 100개 모이면 자동으로 합쳐지는 조각(정수·열쇠)은 개수가 줄어 보인다.

| 필드 | 타입 | 녹화 중 바뀐 횟수 |
|---|---|---|
| `[]` | array |  |
| `[].Location` | string | 12392 |
| `[].DisplayName` | string | 12392 |
| `[].Category` | string | 12392 |
| `[].CategoryDisplayName` | string | 12392 |
| `[].Count` | int | 15428 |
| `[].IsLocked` | bool | 12401 |

### `get_social_actions`

- 설명: 행동(Behaviours)과 표정(Facials) 목록
- 출력(명세): { Behaviours: [ { DisplayName, ChatCommands: [] } ], Facials: [ { DisplayName, EmojiText } ] }
- 명세 메모: body(문자열 그대로)는 행동의 이름·ChatCommands 또는 표정의 이름·EmojiText 부분 일치 필터(대소문자 무시). 비우면 전부. 행동의 ChatCommands나 표정의 EmojiText를 write_chat으로 보내면 실행된다. 관련: write_chat

| 필드 | 타입 | 녹화 중 바뀐 횟수 |
|---|---|---|
| `Behaviours[]` | array |  |
| `Behaviours[].DisplayName` | string | 1621 |
| `Behaviours[].ChatCommands[]` | string | 1875 |
| `Facials[]` | array |  |
| `Facials[].DisplayName` | string | 350 |
| `Facials[].EmojiText` | string | 350 |

### `stop_action`

- 설명: 멈출 수 있는 현재 행동 멈추기(악기 연주·의자 앉기·자동 진행·운반·채집)
- 출력(명세): 성공: status accepted, body { message } / 실패: status rejected, body { error, message }. error: invalid_state (멈출 행동이 없음), timeout
- 명세 메모: 멈출 수 있는 행동 중일 때(게임에 멈춤 버튼이 보일 때)만 동작하고, 아니면 invalid_state로 거절된다. /앉기는 멈춤 버튼이 없으니 stand_up을 쓴다. 관련: stand_up, get_activity

### `stand_up`

- 설명: 앉은 상태(/앉기)에서 일어나기
- 출력(명세): 성공: status accepted, body { message } / 실패: status rejected, body { error, message }. error: not_sitting, no_control_object, timeout
- 명세 메모: /앉기로 앉아 있을 때만 동작하고, 아니면 not_sitting으로 거절된다. get_activity의 SitState는 /앉기를 나타내지 않는다. 앉는 동작이 끝나기 전에는 일어날 수 없으니 앉은 직후 timeout이 나면 잠시 뒤 다시 시도한다. 다른 행동(악기·자동 진행·운반)을 멈추려면 stop_action. 관련: stop_action

### `get_daily_missions`

- 설명: 내 캐릭터의 진행 중인 일일 미션 목록(목표·진행도·완료 여부)
- 출력(명세): 성공: status accepted, body: { Title, Description, CurrentCount, GoalCount, IsCompleted, IsRewardReceived, HasShortcut } 배열 / 실패: status rejected, body { error, message }
- 명세 메모: HasShortcut은 그 미션이 자동 진행 바로가기를 지원하는지. 관련: get_weekly_missions
- 실측: 2026-10-22: 같은 계정의 전사 '던전 3회 토벌' 3/3, 듀얼블레이드 0/3.

| 필드 | 타입 | 녹화 중 바뀐 횟수 |
|---|---|---|
| `[]` | array |  |
| `[].Title` | string | 649 |
| `[].Description` | string | 649 |
| `[].CurrentCount` | int | 857 |
| `[].GoalCount` | int | 649 |
| `[].IsCompleted` | bool | 730 |
| `[].IsRewardReceived` | bool | 785 |
| `[].HasShortcut` | bool | 649 |

### `get_weekly_missions`

- 설명: 내 계정의 진행 중인 주간 미션 목록(목표·진행도·완료 여부)
- 출력(명세): 성공: status accepted, body: { Title, Description, CurrentCount, GoalCount, IsCompleted, IsRewardReceived, HasShortcut } 배열 / 실패: status rejected, body { error, message }
- 명세 메모: HasShortcut은 그 미션이 자동 진행 바로가기를 지원하는지. 관련: get_daily_missions
- 실측: 2026-10-22: 같은 계정 전사·듀얼블레이드의 15개 값이 모두 같다. 레이드·어비스는 '1회 토벌'(목표 1)이라 계정에서 첫 클리어 한 번만 오른다.
- 실측: 서큐버스 처치 순간 '레이드 1회 토벌' 0→1(2026-10-22 09:32:40, 진입 약 1분 50초 뒤).
- 실측: 앱 규칙: 이 캐릭터로 지켜보던 중(직전 읽기 10분 안)에 오른 것만 그 캐릭터의 근거.
- 실측: 뱅가드 1회 클리어(2026-10-22 23:00:57) 뒤 약 4초 만에 계정 미션 `우리 집에 왜 왔니?`(뱅가드 브리치 3회 토벌) 0→1.
- 실측: 뱅가드 3회째(23:14:57) 뒤 `우리 집에 왜 왔니?` 2→3, IsCompleted true.

| 필드 | 타입 | 녹화 중 바뀐 횟수 |
|---|---|---|
| `[]` | array |  |
| `[].Title` | string | 854 |
| `[].Description` | string | 854 |
| `[].CurrentCount` | int | 859 |
| `[].GoalCount` | int | 854 |
| `[].IsCompleted` | bool | 856 |
| `[].IsRewardReceived` | bool | 859 |
| `[].HasShortcut` | bool | 854 |

### `get_growth_guide`

- 설명: 일일·주간 성장 가이드(콘텐츠 가이드) 항목 목록: 열림 여부·완료 여부·남은 횟수
- 출력(명세): 성공: status accepted, body { Contents: [{ Target, DayType, IsUnlocked, IsCompleted, RemainingCount, MaxCount, OwnedAmount, UnlockHint }] } / 실패: status rejected, body { error, message, unlockHint }
- 명세 메모: 게임 안 콘텐츠 가이드가 열린 뒤에만 동작한다. 그 전에는 guide_locked로 거절되고 unlockHint가 게임 안 해금 조건이다. DayType은 Daily 또는 Weekly. 잠긴 콘텐츠는 IsUnlocked false와 UnlockHint(게임 가이드의 잠긴 버튼 문구와 같음)로 나오고 IsCompleted·RemainingCount·MaxCount·OwnedAmount는 빠진다. 숫자는 게임 안 콘텐츠 가이드 판에 보이는 것과 같다. 던전과 사냥터, 심층 던전은 OwnedAmount(보유한 은동전·심층 공물)가 있고, 은동전 10개 미만 또는 심층 공물 1개 미만이면 완료다. 나머지 콘텐츠는 RemainingCount(그 기간에 남은 입장·보상 횟수)가 있고, 기간 최대치가 정해져 있으면 MaxCount도 있다. 요일 던전은 요일 아르바이트 진행 중이면 1/1, 아니면 0/1. 검은 구멍(차원의 구멍)은 RemainingCount가 지금 입장 가능한 횟수, MaxCount가 일일+주간 입장 한도다. 게임 가이드가 지금 숨기는 콘텐츠(예: 닫힌 레이드·어비스 시즌, 내 레벨에 추천 뱅가드 브리치 없음)는 나오지 않는다. 관련: get_daily_missions, get_weekly_missions
- 실측: 2026-12-17 시즌3: 9개 항목 — 던전과 사냥터(OwnedAmount 129)·심층 던전(OwnedAmount 9)·요일 던전 1/1(Daily), 소환의 결계 7/7·검은 구멍 8/8·필드 보스 0/1 완료·레이드 2/4·어비스 3/3·뱅가드 브리치 완료(MaxCount 없음)(Weekly). 숫자는 RemainingCount/MaxCount.
- 실측: 앱은 RemainingCount를 숙제 판정에 쓰고, MaxCount·OwnedAmount는 아직 쓰지 않는다(2026-12-17).
- 실측: 2026-12-19 실측: 심층 던전의 OwnedAmount(심층 공물)는 같은 순간 `get_currencies`의 `마족 공물` 값과 같다. 던전과 사냥터의 OwnedAmount는 `은동전`과 같다.
- 실측: 앱 사용(2026-12-19): 레이드·어비스·필드 보스의 MaxCount − RemainingCount를 '이번 주 게임 합계'로 저장해, 다른 PC·모바일에서 한 판을 '?'로 보인다. 은동전·심층 던전 숙제는 같은 날 화면에서 껐다(판정 기능은 남아 있음).

| 필드 | 타입 | 녹화 중 바뀐 횟수 |
|---|---|---|
| `Contents[]` | array |  |
| `Contents[].Target` | string | 549 |
| `Contents[].DayType` | string | 549 |
| `Contents[].IsUnlocked` | bool | 549 |
| `Contents[].IsCompleted` | bool | 581 |
| `Contents[].OwnedAmount` | int | 186 |
| `Contents[].RemainingCount` | int | 455 |
| `Contents[].MaxCount` | int | 366 |

### `get_gatherable_items`

- 설명: 생활 스킬 레벨 조건을 채운 채집 가능 아이템 전부와 도구 준비 여부
- 입력(body) 예: `통나무`
- 출력(명세): { items: [{ DisplayName, ToolOk }] }
- 명세 메모: 생활 스킬 레벨 조건을 이미 채운 아이템만 나온다. 잠긴 아이템은 숨겨지고, execute_gathering에 그 이름을 주면 필요 레벨과 함께 insufficient_living_skill_level이 온다. ToolOk=false는 필요한 도구가 없거나 내구도가 0. body(문자열 그대로)는 아이템 이름 부분 일치 필터(대소문자 무시). 비우면 전부. 관련: execute_gathering

| 필드 | 타입 | 녹화 중 바뀐 횟수 |
|---|---|---|
| `items[]` | array |  |
| `items[].DisplayName` | string | 2455 |
| `items[].ToolOk` | bool | 2525 |

### `execute_gathering`

- 설명: 지정한 아이템을 목표 수량까지 채집, 낚시 전용 아이템이면 자동 낚시 시작
- 입력(body) 예: `{"displayName":"<DisplayName from get_gatherable_items>"}`
- 출력(명세): 채집 성공: status accepted, body { result: completed, gained, target } (목표 도달 뒤) / 낚시 성공: status accepted, body { result: started } (자동 낚시 시작 뒤, 목표가 없어 gained·target 없음) / 일찍 끝남: status accepted, body { result: stopped, gained, target, message } / 시작 뒤 중단: status accepted, body { error: blocked | overweight | timeout | canceled | tool_broken | required_consumable_missing | interrupted_by_attack, message, gained, target }; 낚시는 멈춤·오류 응답 모두 gained·target이 없다; blocked에는 kind(사용자가 풀어야 할 UI·상태)도 있다 / 시작 전 거절: status rejected, body { error, message }. errors: not_found, no_route, insufficient_living_skill_level, overweight, tool_missing, tool_broken, required_consumable_missing, not_in_field, blocked / 잘못된 body (displayName 없음): status invalid_body
- 명세 메모: displayName은 get_gatherable_items의 이름과 정확히 같아야 한다. 한 번 호출에 최대 100개까지 채집하고 멈춘다. 더 필요하면 다시 호출한다. 시도마다 소모되는 아이템(예: 빈 병)이 목표 전에 떨어지면 required_consumable_missing으로 일찍 멈춘다. 채집 장소는 갈 수 있는 가장 가까운 곳으로 자동 선택된다. 그곳의 다른 획득물도 나오지만 gained·target은 지정한 아이템만 센다. 낚시 전용 아이템이면 낚시터로 이동해 자동 낚시를 켜고, 낚시가 시작되자마자 응답한다. 자동 낚시는 목표가 없고 저절로 끝나지 않으니 충분하면 stop_action으로 끝낸다. 자동 낚시 설정은 그 뒤에도 켜진 채로 남는다. 채집 전이나 중에 사용자 입력이 필요한 UI·상태가 뜨면 멈추고 kind와 함께 blocked를 준다. 다시 시도하기 전에 무엇을 풀어야 하는지 사용자에게 알린다. 관련: get_gatherable_items, get_activity, get_quests, stop_action. 실행할 때마다 정령의 날개 5개를 쓴다. 모자라면 not_enough_currency, 결제가 실패하면 cost_payment_failed로 거절되고, 성공 응답에는 쓴 양과 남은 양을 적은 문장 cost가 들어 있다.

### `get_alterable_items`

- 설명: 가공 레시피 목록(가공 가능 여부·모자란 재료). 가공은 제작(get_craftable_items)과 별개이고, 추출액·포자·가루·실크·목재는 여기서 만든다
- 입력(body) 예: `버섯`
- 출력(명세): { items: [{ DisplayName, Alterable, ProducedPerWork, Reason, MissingIngredients: [{ DisplayName, Required, Owned }] }] }. ProducedPerWork = 가공 1회에 나오는 개수. Reason: queue_full, insufficient_facility_level, not_enough_ingredient, ingredient_locked, insufficient_transfer_cost
- 명세 메모: body(문자열 그대로)는 레시피 이름 또는 재료 이름 부분 일치 필터(대소문자 무시). 비우면 전부. 가공은 대기열 방식이다: execute_altering으로 시작하고, get_altering_works로 진행을 보고, complete_altering_work로 받는다. 받은 DisplayName을 그대로 execute_altering에 넘긴다. 관련: execute_altering, get_altering_works
- 실측: 입력은 JSON이 아니라 날것의 문자열(예: `버섯`)이다. 레시피 이름이나 재료 이름에 부분 일치. JSON을 주면 빈 목록이 온다(2026-10-22).

| 필드 | 타입 | 녹화 중 바뀐 횟수 |
|---|---|---|
| `items[]` | array |  |
| `items[].DisplayName` | string | 1372 |
| `items[].Alterable` | bool | 1517 |
| `items[].ProducedPerWork` | int | 1372 |
| `items[].Reason` | string | 1431 |
| `items[].MissingIngredients[]` | array |  |
| `items[].MissingIngredients[].DisplayName` | string | 1918 |
| `items[].MissingIngredients[].Required` | int | 1925 |
| `items[].MissingIngredients[].Owned` | int | 2185 |

### `get_altering_works`

- 설명: 진행 중·완료된 가공 작업과 남은 시간 조회
- 출력(명세): { completedCount, works: [{ DisplayName, FacilityName, State, IsCompleted, RemainingSeconds }] }. FacilityName = 시설 표시 이름, 같은 시설의 작업은 complete_altering_work 한 번에 함께 받는다. State: NotStarted, InProgress, Completed. 완료되면 RemainingSeconds는 0. completedCount = 받을 수 있는 작업 수.
- 명세 메모: 모든 시설의 가공 대기열을 보여 준다. 완료된 작업이 있으면(completedCount > 0) complete_altering_work로 받는다. 관련: execute_altering, complete_altering_work
- 실측: 가공 대기열·남은 시간.

| 필드 | 타입 | 녹화 중 바뀐 횟수 |
|---|---|---|
| `completedCount` | int | 41 |
| `works[]` | array |  |
| `works[].DisplayName` | string | 169 |
| `works[].FacilityName` | string | 169 |
| `works[].State` | string | 199 |
| `works[].IsCompleted` | bool | 186 |
| `works[].RemainingSeconds` | int | 504 |

### `execute_altering`

- 설명: 지정한 가공 레시피를 대기열에 넣기(시설까지 이동 포함)
- 입력(body) 예: `{"displayName":"<DisplayName from get_alterable_items>"}`
- 출력(명세): 성공: status accepted, 작업이 대기열에 들어가면 body.result 'started', 시설 UI는 자동으로 닫힘 / 중단: status accepted, body { error, message }; blocked에는 kind(사용자가 풀어야 할 UI·상태)도 있다 / 시작 전 거절: status rejected, body { error, message }. errors: not_found, not_available, requires_user_interaction (이 명령으로는 넣을 수 없는 레시피, 사용자에게 게임에서 시작해 달라고 한다), queue_full, insufficient_facility_level, not_enough_ingredient, ingredient_locked, insufficient_transfer_cost, blocked, overweight, not_in_field, facility_not_found / 시작 뒤 오류: status accepted, body { error: component_not_found | facility_not_found | queue_full | blocked | timeout | canceled, message } 또는 시설 도착 전 이동이 멈추면 body { result: stopped_by_user } / 잘못된 body (displayName 없음): status invalid_body
- 명세 메모: displayName은 get_alterable_items의 항목과 정확히 같아야 한다. 가공은 비동기·대기열 방식이라 성공하면 작업 하나가 대기열에 들어갈 뿐 아이템이 바로 나오지 않는다. 이동과 대기열 등록이 끝날 때까지 호출이 이어지고, 그 뒤 시설 UI를 닫는다. 남은 시간과 완료는 get_altering_works로 보고 complete_altering_work로 받는다. 행동 전이나 중에 사용자 입력이 필요한 UI·상태가 뜨면 멈추고 kind와 함께 blocked를 준다. 다시 시도하기 전에 무엇을 풀어야 하는지 사용자에게 알린다. N개를 넣으려면 started 응답마다 다시 호출한다. 관련: get_alterable_items, get_altering_works, complete_altering_work, get_activity. 실행할 때마다 정령의 날개 5개를 쓴다. 모자라면 not_enough_currency, 결제가 실패하면 cost_payment_failed로 거절되고, 성공 응답에는 쓴 양과 남은 양을 적은 문장 cost가 들어 있다.

### `complete_altering_work`

- 설명: 한 시설의 완료된 가공 작업을 모두 받기(시설까지 이동 포함)
- 입력(body) 예: `{"displayName":"<DisplayName from get_altering_works>"}`
- 출력(명세): 성공: status accepted, body { collected, rewards, criticalRewards, message } (선택한 시설의 완료 작업을 모두 받은 뒤, 보상·시설 UI는 자동으로 닫힘) / 기다려도 수령이 확인되지 않음: status accepted, body { error: timeout, message }, get_altering_works로 다시 확인 / 중단: status accepted, body { error, message } (blocked | timeout | canceled; blocked에는 kind(사용자가 풀어야 할 UI·상태)도 있다) 또는 도착 전 이동이 멈추면 body { result: stopped_by_user } / 시작 전 거절: status rejected, body { error, message }. errors: no_altering, no_completed_work, not_found, no_completed_work_at_facility, not_completed_yet, blocked, overweight, not_in_field, facility_not_found / 잘못된 body (displayName 없음): status invalid_body
- 명세 메모: 시설 한 곳의 완료 작업만 받는다. 이동·수령·보상 처리가 끝날 때까지 호출이 이어지고, 받은 뒤 보상·시설 UI는 자동으로 닫힌다. body의 displayName이 시설을 고른다: 그 아이템을 만드는 시설의 완료 작업을 모두 받고, 그 아이템 자체가 아직 진행 중이면 not_completed_yet으로 거절된다. 여러 시설에서 받으려면 시설마다 한 번씩 호출한다. 행동 전이나 중에 사용자 입력이 필요한 UI·상태가 뜨면 멈추고 kind와 함께 blocked를 준다. 다시 시도하기 전에 무엇을 풀어야 하는지 사용자에게 알린다. 관련: get_altering_works, execute_altering.
- 실측: 시설까지 이동이 포함돼 오래 걸린다(앱 시간 제한 12초).

### `get_craftable_items`

- 설명: 제작 레시피 목록(제작 가능 여부·전체 재료·성공률). 가공 레시피는 get_alterable_items에 있다
- 입력(body) 예: `거미줄`
- 출력(명세): { craftingUnlocked: bool, items: [{ DisplayName, Variant, Craftable, ProducedPerCraft, SuccessRate, CriticalSuccessRate, Reason, Ingredients: [{ DisplayName, Required, Owned }] }] }. craftingUnlocked가 false면 제작이 아직 열리지 않았고 items는 비어 있다. Variant는 같은 DisplayName의 레시피가 여럿일 때만 나온다. ProducedPerCraft = 제작 1회(craftCount 1)에 나오는 개수. Ingredients는 제작 1회의 모든 재료와 필요량·보유량이며 제작 가능 여부와 상관없이 나온다. SuccessRate·CriticalSuccessRate는 현재 생활 스킬 레벨·시설 레벨 기준으로 게임 제작 창에 보이는 백분율(0~100)이고, 시설을 짓지 않았으면 CriticalSuccessRate는 빠진다. Reason: insufficient_living_skill_level, insufficient_facility_level, insufficient_decor_score, not_enough_ingredient, ingredient_locked, insufficient_transfer_cost
- 명세 메모: body(문자열 그대로)는 레시피 이름 또는 재료 이름 부분 일치 필터(대소문자 무시)라서 '거미줄'을 보내면 거미줄을 재료로 쓰는 레시피도 나온다. 비우면 전부. Craftable은 생활 스킬 레벨·시설 레벨·꾸미기 점수·재료 수량·재료 이동 비용을 반영한다. 퀘스트 중이거나 레시피 아이템을 가진 동안만 게임에 보이는 레시피는 게임처럼 그동안만 나온다. 받은 DisplayName을 그대로(Variant가 있으면 함께) execute_crafting에 넘긴다. 재료 시세는 재료 이름을 get_market_prices에 넘겨 본다. 관련: execute_crafting, get_market_prices

| 필드 | 타입 | 녹화 중 바뀐 횟수 |
|---|---|---|
| `craftingUnlocked` | bool | 14 |
| `items[]` | array |  |
| `items[].DisplayName` | string | 26850 |
| `items[].Craftable` | bool | 30767 |
| `items[].ProducedPerCraft` | int | 26850 |
| `items[].Reason` | string | 26648 |
| `items[].SuccessRate` | number | 26850 |
| `items[].CriticalSuccessRate` | number | 26850 |
| `items[].Ingredients[]` | array | 8 |
| `items[].Ingredients[].DisplayName` | string | 107094 |
| `items[].Ingredients[].Required` | int | 107094 |
| `items[].Ingredients[].Owned` | int | 166806 |
| `items[].Variant` | int | 3238 |

### `execute_crafting`

- 설명: 지정한 레시피 제작(시설까지 이동·결과 수령 포함)
- 입력(body) 예: `{"displayName":"<DisplayName from get_craftable_items>","variant":2,"craftCount":1}`
- 출력(명세): 성공: status accepted, body.result는 'completed'(제작 완료, 결과·시설 UI는 자동으로 닫힘, body에 craftCount·rewards·criticalRewards도 있음) 또는 'stopped_by_user'(완료 전에 사용자가 게임에서 제작을 끝냄, 새로 만든 것 없음) / 시작 뒤 중단·시간 초과: status accepted, body { error, message }; blocked에는 kind(사용자가 풀어야 할 UI·상태)도 있다; timeout은 행동이 멈춘 것; canceled는 다른 명령이 이 행동을 대신한 것 / 시작 전 거절: status rejected, body { error, message }. errors: crafting_locked, not_found, not_available, ambiguous_recipe, invalid_count, insufficient_living_skill_level, insufficient_facility_level, insufficient_decor_score, not_enough_ingredient, ingredient_locked, insufficient_transfer_cost, blocked, overweight, not_in_field, facility_not_found. ambiguous_recipe에는 variants, invalid_count에는 maxCount도 있다. / 잘못된 body (displayName 없음): status invalid_body
- 명세 메모: displayName은 get_craftable_items의 항목과 정확히 같아야 한다. 게임에 지금 보이는 레시피 중 같은 이름이 여럿이면 variant(get_craftable_items의 Variant 번호, Variant가 없는 아이템이면 생략)를 넘긴다. 없으면 후보 variant와 함께 ambiguous_recipe로 거절된다. craftCount는 결과물 개수가 아니라 제작 횟수다. 제작 1회마다 get_craftable_items.ProducedPerCraft개가 나온다. craftCount 기본값은 1이고 시설마다 상한이 있어, 넘으면 maxCount와 함께 invalid_count로 거절된다. 이동·제작·결과 수령이 끝날 때까지 호출이 이어진다. 완료 뒤 결과·시설 UI는 자동으로 닫힌다. 행동 전이나 중에 사용자 입력이 필요한 UI·상태가 뜨면 제작이 멈추고 kind와 함께 blocked를 준다. 다시 시도하기 전에 무엇을 풀어야 하는지 사용자에게 알린다. 더 만들려면 completed 응답 뒤에 다시 호출한다. 관련: get_craftable_items, get_activity, get_quests. 실행할 때마다 정령의 날개 5개를 쓴다. 모자라면 not_enough_currency, 결제가 실패하면 cost_payment_failed로 거절되고, 성공 응답에는 쓴 양과 남은 양을 적은 문장 cost가 들어 있다.

### `get_market_prices`

- 설명: 거래소 항목과 최저 단가 조회: 아이템 이름으로, 분류/하위 분류로, 또는 내 관심 목록
- 입력(body) 예: `{"names":["거미줄"]}`
- 출력(명세): 이름 모드는 { Results: [{ Query, Matched, Rows: [{ DisplayName, Rarity, Star, Season, MainAttributeRange, Favorite, InStock, MinUnitPrice }] }] }, 분류 모드는 { Category, SubCategory, Rows }, 관심 목록은 { Rows }. 가격은 거래소 화폐 데카 단위 개당 가격. Rows는 게임 거래소 목록처럼 모든 항목을 준다: 미감정 장비는 Star 없이 한 줄, 각인 장비는 Rarity·Star·Season마다 한 줄. MainAttributeRange는 아이템 아이콘에 보이는 장비 주능력치 범위. Favorite은 내 거래소 관심 목록에 있으면 true. InStock은 게임 목록의 재고 표시이고 MinUnitPrice는 InStock이 true일 때만 온다. Matched false는 거래 가능한 아이템이 이름에 맞지 않은 것. Rarity·Star·Season·MainAttributeRange는 없으면 빠진다. errors: invalid_body, name_too_short, category_not_found (후보 포함), market_locked, market_unavailable
- 명세 메모: 모드는 정확히 하나만: {"names":["..."]}, {"category":"...","subCategory":"..."} (subCategory는 선택), {"favorites":true}. 이름 모드는 게임 거래소 검색창처럼 맞춘다: 공백·대소문자 무시 부분 일치, 한글 초성도 맞는다. 정확히 맞추려면 이름을 큰따옴표로 감싼다(JSON 안에서는 이스케이프). 이름은 2글자 이상. 분류 모드의 category는 거래소 최상위 탭 이름, subCategory는 중간·하위 분류 이름이고, 이름이 없으면 category_not_found가 올바른 후보를 준다. Star는 게임에서 별과 숫자로 보이는 룬 등급, Season은 룬 시즌(게임에서는 별 색으로만 보임). 거래소 가격은 서버에서 최대 5초에 한 번 새로 받고 그 사이에는 그 스냅샷으로 답한다. 가격대별 수량은 get_market_price_detail. 관련: get_market_price_detail, get_craftable_items

| 필드 | 타입 | 녹화 중 바뀐 횟수 |
|---|---|---|
| `error` | string |  |
| `message` | string |  |

### `get_market_price_detail`

- 설명: 거래소 항목 하나의 상세 가격 요약과 가격대(최저 단가 3개까지와 수량) 조회
- 입력(body) 예: `{"displayName":"<DisplayName from get_market_prices>","rarity":"<Rarity of the row, if any>","star":1,"season":"<Season of the row, if any>"}`
- 출력(명세): { DisplayName, Rarity, Star, Season, MainAttributeRange, MinAskUnitPrice, MaxAskUnitPrice, AverageUnitPrice, PriceTiers: [{ UnitPrice, Count }] }. 가격은 데카 단위 개당 가격. 게임 거래소 구매 창에 보이는 값이다: MinAskUnitPrice·MaxAskUnitPrice는 지금 등록된 최저·최고 단가(품절이면 빠짐), AverageUnitPrice는 최근 평균 거래가, PriceTiers는 최저 단가 3개까지와 그 수량(거래소는 그 너머 가격대를 알려 주지 않음). errors: invalid_body, market_locked, rate_limited (retryAfterSeconds 포함), not_found, ambiguous_item (후보 포함), market_unavailable
- 명세 메모: get_market_prices에서 한 줄을 골라 그 DisplayName과, 구분이 필요하면 Rarity·Star·Season을 넘긴다. rarity·star·season을 빼면 아무 값이나 맞는다. 각인하지 않은 장비 항목은 star: 0. 그래도 여럿이 맞으면 후보와 함께 ambiguous_item으로 거절된다. 조회는 1초에 한 번으로 제한되고, 그 안에 다시 부르면 retryAfterSeconds와 함께 rate_limited로 거절된다. PriceTiers의 단가는 그 Count만큼에만 적용된다. 필요한 수량이 알려 준 가격대를 넘으면 나머지 구매 비용은 알 수 없으니 가격이 나온 부분 합계만 하한으로 말하고, 단가를 Count 너머로 곱하지 않는다. 관련: get_market_prices

| 필드 | 타입 | 녹화 중 바뀐 횟수 |
|---|---|---|
| `error` | string |  |
| `message` | string |  |

## 숨은 명령 (게임 데이터에 이름만 있음)

게임의 IL2CPP 문자열 표(`MabinogiMobile_Data/il2cpp_data/Metadata/global-metadata.dat`)에서 뽑은 이름이다. 공개 목록(capabilities)에는 없다. 조회형만 실제로 불러 확인한다.

| 명령 | 상태 (확인 2026-12-19T20:39) |
|---|---|
| `game_list_destinations` | 닫힘(unknown_command) |
| `get_camera_state` | 닫힘(unknown_command) |
| `get_chats` | 닫힘(unknown_command) |
| `get_dialogue_host_state` | 닫힘(unknown_command) |
| `get_guild_info` | 닫힘(unknown_command) |
| `get_housing_inventory` | 닫힘(unknown_command) |
| `get_housing_layout` | 닫힘(unknown_command) |
| `get_housing_placement_mode_state` | 닫힘(unknown_command) |
| `get_housing_placements` | 닫힘(unknown_command) |
| `get_login_state` | 닫힘(unknown_command) |
| `get_photo_mode_state` | 닫힘(unknown_command) |
| `get_quick_navigation_shortcuts` | 닫힘(unknown_command) |
| `list_commands` | 닫힘(unknown_command) |
| `list_dev_actions` | 닫힘(unknown_command) |

상태를 바꾸는 것으로 보이는 후보(호출하지 않음): `execute_mission_shortcut`, `execute_quest_tracker`, `execute_quick_navigation_shortcut`, `run_dev_action`, `game_move_to_named_location`, `start_housing_edit_mode`, `end_housing_edit_mode`, `move_housing_prop`, `cancel_housing_placement`, `set_photo_mode_blur`, `set_photo_mode_zoom`, `take_photo`, `set_camera`, `create_guild`, `exit_to_title`

## 게임 코드 안의 명령 클래스 전체 (정적 분석)

게임 코드(`MM.Client.Game.Integration.MCP.Commands` 이름공간)에 있는 `Mcp…Command` 클래스다. 공개 여부는 게임 데이터 표(`cliForAiCommandSheetId`)와 등급(`McpCliTier`: CliChannel / Dev)으로 정해진다(`McpCommandCatalog.IsCommandEnabled`). 그래서 잠긴 명령은 게임 업데이트 없이 서버 데이터만으로 열릴 수 있다. 명령 이름은 클래스 이름에서 만든 추정이라 실제와 다를 수 있다. 오른쪽 열은 그 클래스 근처의 필드·메서드 이름(응답 구조의 단서)이다.

| 구분 | 명령(추정) | 상태 | 관련 이름 |
|---|---|---|---|
| 잠김 | `cancel_housing_placement` | 확인 안 함(상태 변경형) | McpCategoryLabels GetQuestSourceDisplayName |
| 공개 | `change_instrument` | 공개 | BuildEquipErrorBody TryParseName alreadyEquipped foundTool TryFindInstrumentByName TryGetLocalBlockReason McpChangeInstrumentBody |
| 잠김 | `close_photo_mode` | 확인 안 함(상태 변경형) | McpCommandCost cliForAiCommandSheetId BuildNote AppendNote payment AppendSpent Payment errorBody spent Free usedAmount ownedBeforePay Paid ErrorBody Spent |
| 공개 | `complete_altering_work` | 공개 | TryGetOpenAlteringFacility bodyStr TryParseBody CompleteAlteringWorkBody arrivedNow sheets targetFacility |
| 잠김 | `connect_to_gateway` | 확인 안 함(상태 변경형) | ConnectBody server BeginRun EndRun CheckExceeded OpenConfirmPopup accumulatedSeconds runStartedAt activeRunCount isConfirming LimitSeconds TotalSeconds |
| 잠김 | `create_character_from_preset` | 확인 안 함(상태 변경형) | TryResolvePresetSheetId wantedNames MakePresetNotResolvedBody ToErrorCode MaxCandidates CreateBody |
| 잠김 | `create_guild` | 확인 안 함(상태 변경형) | MakeRandomName RandomNameAttempts CreateGuildBody freeJoin CreatedBody fee |
| 잠김 | `dialogue_next` | 확인 안 함(상태 변경형) |  |
| 잠김 | `end_housing_edit_mode` | 확인 안 함(상태 변경형) |  |
| 잠김 | `enter_my_housing` | 확인 안 함(상태 변경형) |  |
| 공개 | `execute_altering` | 공개 | alteringData EnqueueAtFacility IsAtFacilityInProductionMode McpExecuteAlteringBody enqueueFailBody targetQueueId beforeCount |
| 공개 | `execute_crafting` | 공개 | TryResolveRecipe McpExecuteCraftingBody |
| 공개 | `execute_gathering` | 공개 | ExecuteGatheringAsync eligiblePairs BuildStoppedBody missingConsumableName missingConsumableAmount CheckRequiredConsumablesMissing BuildRequiredConsumableMissingBody BuildNonCombatAttackedBody IsKnockedDownInNonCombat objectiveCap AppendProgress CountGained CountOwned ExecuteFishingAsync fisheryGroup IsInFisheryRegion rejectionBody TryFindFishingCandidate TryFindGatheringPairsByDisplayName DefaultObjectiveCount McpExecuteGatheringBody fishingRequested wasInterruptedByNonCombatAttack McpExecuteGuards CheckBlocked |
| 잠김 | `execute_mission_shortcut` | 확인 안 함(상태 변경형) | McpShortcutBody |
| 잠김 | `execute_quest_tracker` | 확인 안 함(상태 변경형) | requestBody executeResponse TryExecuteQuestTracker McpExecutedQuestTrackerItem QuestTrackerId |
| 잠김 | `execute_quick_navigation_shortcut` | 확인 안 함(상태 변경형) | TryParseShortcutId McpExecuteQuickNavigationShortcutBody |
| 잠김 | `exit_housing` | 확인 안 함(상태 변경형) |  |
| 잠김 | `exit_to_title` | 확인 안 함(상태 변경형) | McpFishingGathering FindCandidates fishery FindCandidatesForFishery hasLivingSkill hasToolInventory toolInventoryComponent GetToolStatus IsFishingActive GetAutomaticFishingRewardIds |
| 잠김 | `game_list_destinations` | 닫힘(unknown_command) | ParseListDestinationsFilter FormatNavigationError CreateNavigationService NavigationService |
| 잠김 | `game_move_to_named_location` | 확인 안 함(상태 변경형) | TryParseMoveToNamedLocationBody |
| 공개 | `get_activity` | 공개 | BuildActivityJson BuildInteraction ResolveTargetKind GetAutoPlayTargetLabel BuildPerformanceInfo McpActivity CanStartAutoPlay AutoPlayTargetDisplayName IsAutoTraveling AutoTravelRemainingPositionCount IsDialogueNextAvailable IsWaitingForSelection IsAbyssResultSequencePlaying McpMode MountPartState IsPlayingMiniGame IsHousingEditMode |
| 공개 | `get_alterable_items` | 공개 | BuildAlterableItemsJson MatchesFilter IsFacilityQueueFull TryValidateAltering TryFindAlteringByDisplayName BuildMissingIngredients McpAlterableItem Alterable ProducedPerWork MissingIngredients McpMissingIngredient |
| 공개 | `get_altering_works` | 공개 | BuildWorksJson McpAlteringWork |
| 잠김 | `get_chats` | 닫힘(unknown_command) | MakeChatResponse returnChats hasThreshold maxFetchedChatId hasMaxFetchedChatId AddChatLogs lastFetchedChatId hasFetchedChatId McpFetchedChat SentAtRawValue SentAtKst ChannelDisplayName Caller Sender LocalChatGameSpaceName |
| 공개 | `get_craftable_items` | 공개 | BuildCraftableItemsJson visibilityComponent CanDisplayRecipe GetControlObjectDecorScore GetMaxCraftCount IsCraftingSystemUnlocked EvaluateRecipe criticalRate TryGetCriticalRate ToPercent TryValidateRecipe BuildRecipeVariants BuildIngredients McpCraftableItem Craftable ProducedPerCraft CriticalSuccessRate McpIngredient |
| 공개 | `get_currencies` | 공개 | BuildCurrenciesJson EnumerateSheetIdsToShow McpCurrencyInfo |
| 공개 | `get_current_environment` | 공개 | BuildCurrentEnvironmentJson BuildHousingInfo McpCurrentEnvironment GameSpaceDisplayName ErinnNow McpHousingInfo IsInHousing CanEnterHousing CannotEnterHousingReason CanExitHousing |
| 공개 | `get_daily_missions` | 공개 | McpMissionProgress HasShortcut |
| 잠김 | `get_dialogue_host_state` | 닫힘(unknown_command) | ReadBool ExtractLastLine ReadChoiceDisplayNames Attr_IsVisibleDialogueHost Attr_IsHostTurn Attr_AllowGuestFreeInput Attr_DialogueHistoryText Attr_GuestSpeakerName Attr_GuestDialogueText Attr_Choices Attr_DisplayName StateNotActive StateHostTurn StateGuestTurn McpDialogueHostState IsHostTurn IsGuestTurn AllowGuestFreeInput DialogueHistory LastLine GuestSpeaker GuestPrompt Choices |
| 공개 | `get_gatherable_items` | 공개 | BuildGatherableItemsJson HasUsableTool FindNearbyGatherableProps NearbySearchDistance NearbySearchDistanceSquared ToolStatus Usable Missing McpNearbyGatherableProp McpGatherableItem ToolOk |
| 공개 | `get_growth_guide` | 공개 | BuildContents TryGetTargetName GetUnlockHint McpGrowthGuideResult McpGrowthGuideContent UnlockHint McpGrowthGuideLockedError unlockHint |
| 잠김 | `get_guild_info` | 닫힘(unknown_command) | McpGuildInfo IsGuildManager |
| 잠김 | `get_housing_inventory` | 닫힘(unknown_command) | AddStacks McpPropItem PropStackKey TileWidth TileDepth |
| 잠김 | `get_housing_layout` | 닫힘(unknown_command) | ResolveRange gridMap cells BuildMap mark DefaultWidth DefaultHeight Aliases LayoutBody all LayoutResult Legend WallDecors McpItem Alias SnapPointCount McpChild McpWallDecor McpRect |
| 잠김 | `get_housing_placement_mode_state` | 닫힘(unknown_command) |  |
| 잠김 | `get_housing_placements` | 닫힘(unknown_command) | McpPlacedProp WallBias McpGridRect McpWallBias |
| 공개 | `get_instruments` | 공개 | BuildInstrumentsJson McpInstrument |
| 공개 | `get_inventory` | 공개 | BuildInventoryJson McpInventoryWeight CurrentInventoryWeightAsDecimal MaxInventoryWeightAsDecimal |
| 공개 | `get_items` | 공개 | nameFilter categoryFilter ParseFilters BuildItemsJson haystack CategoryDisplayName McpGetItemsBody |
| 잠김 | `get_login_state` | 닫힘(unknown_command) | MapScreen |
| 공개 | `get_market_price_detail` | 공개 | BuildBody tiers AddTier nextAllowedTime McpGetMarketPriceDetailBody star McpMarketPriceDetail MainAttributeRange MinAskUnitPrice MaxAskUnitPrice AverageUnitPrice PriceTiers McpMarketPriceTier |
| 공개 | `get_market_prices` | 공개 | IsMarketAvailable FetchBoard GetOpenedParentCategories subCategoryName TryResolveCategory BuildCategoryNotFoundBody BuildSearchBody BuildCategoryBody GetCategoryItemKindKeys CollectParentCategoryKeys BuildFavoritesBody GetFavoriteSummary CompareRows minUnitPrice totalStock BuildRow GetMainAttributeRange GetPlainDisplayName parsed board RefreshInterval ParsedBody Queries Favorites CategorySelection |
| 공개 | `get_music_scores` | 공개 | BuildMusicScoresJson AddMusicScores McpMusicScore |
| 공개 | `get_my_info` | 공개 | BuildMyInfoJson MakeStat MakeScore McpMyInfo EnabledCombatJobDisplayName DecorScore DefencePower STR DEX INT LUCK WILL PaladinStats Vitals LivingSkills McpLivingSkillLevel McpLabeledStat McpPaladinStats McpVitals |
| 공개 | `get_near_npcs` | 공개 | BuildNearNPCsJson BuildTitledName McpNearbyNpc |
| 공개 | `get_near_pcs` | 공개 | BuildNearPCsJsonAsync McpNearbyPc ClothesCount CrowdAppearanceColorCount IsInParty IsSameGuild |
| 잠김 | `get_photo_mode_state` | 닫힘(unknown_command) | GetStageObjectDirectionDegree |
| 공개 | `get_quests` | 공개 | questTrackerUIComponent includeTrackerId MakeQuestTrackerResponse GetSource MakeQuestObjectives McpFetchedQuestTrackerItem SourceDisplayName McpFetchedQuestObjective |
| 잠김 | `get_quick_navigation_shortcuts` | 닫힘(unknown_command) | BuildQuickNavigationShortcutsJson GetQuickNavigationShortcuts markerType GetShortcutType McpQuickNavigationShortcutsResponse shortcuts McpQuickNavigationShortcut |
| 공개 | `get_social_actions` | 공개 | BuildSocialActionsJson MatchesBehaviour McpSocialActionsResult Behaviours Facials McpBehaviourInfo McpFacialInfo EmojiText |
| 공개 | `get_weekly_missions` | 공개 | McpHousingPlacementSupport TryParseSource TryBuildLocation ConfirmAsync policyCode WaitPlacementModeEnabledAsync RequestPlaceAsync RequestDevPlaceAsync ReadPolicyCode SourceNote LocationNote PlacementModeWaitSeconds PollSeconds LocationBody WallBiasBody ErrorBodyData McpInteractionLabels ResolveInteractionType McpItemNameMatching |
| 잠김 | `list_commands` | 닫힘(unknown_command) | BuildCommandListJson BuildLoadingCommandListJson LoadingSafeCommandTypes McpLoginProgressWaiter WaitForInGameAsync WaitForMainMenuAsync isReached isReturned WaitAsync TryGetAlertPopup DefaultTimeoutSeconds |
| 잠김 | `login_with_webo` | 확인 안 함(상태 변경형) | ResolveDefaultAccountName FallbackAccountName LoginWithWeboBody |
| 잠김 | `logout` | 확인 안 함(상태 변경형) |  |
| 잠김 | `move_housing_prop` | 확인 안 함(상태 변경형) | McpMoveBody |
| 잠김 | `open_photo_mode` | 확인 안 함(상태 변경형) | OpenBody McpPhotoModeSupport recognized ParseCropRatio ToTakingOptions |
| 잠김 | `pickup_housing_prop` | 확인 안 함(상태 변경형) | McpPickupBody |
| 공개 | `play_music_score` | 공개 | BuildPlayErrorBody TryParseTitle TryFindMusicNoteItemByTitle TryFindInCollection McpPlayMusicScoreBody |
| 잠김 | `press_login_button` | 확인 안 함(상태 변경형) | McpRewardEntry McpRewardSummary ResolveName |
| 잠김 | `select_character` | 확인 안 함(상태 변경형) | ToErrorBody SelectBody |
| 잠김 | `set_housing_room_setting` | 확인 안 함(상태 변경형) | BuildErrorBody McpSetRoomSettingBody propStackKey |
| 잠김 | `set_photo_mode_blur` | 확인 안 함(상태 변경형) | MinBlurStep MaxBlurStep BlurBody blurStep |
| 잠김 | `set_photo_mode_studio` | 확인 안 함(상태 변경형) | SetStudioBody |
| 잠김 | `set_photo_mode_zoom` | 확인 안 함(상태 변경형) | MinZoomIndex MaxZoomIndex ZoomBody |
| 잠김 | `stand_toward_photo_mode` | 확인 안 함(상태 변경형) |  |
| 공개 | `stand_up` | 공개 | ConfirmPollIntervalSeconds ConfirmTimeoutSeconds |
| 잠김 | `start_compass` | 확인 안 함(상태 변경형) |  |
| 잠김 | `start_housing_edit_mode` | 확인 안 함(상태 변경형) | EditModeWaitSeconds |
| 잠김 | `stash_housing_prop` | 확인 안 함(상태 변경형) | McpStashBody |
| 공개 | `stop_action` | 공개 |  |
| 잠김 | `submit_dialogue_host` | 확인 안 함(상태 변경형) | choices SetHostChoices TryReadEvent Attr_HostDialogueTextChanged Attr_ToggleAllowGuestFreeInput Attr_SubmitEvent Attr_EndEvent Attr_InputTextChanged McpSubmitDialogueHostBody AllowFreeInput |
| 잠김 | `take_photo` | 확인 안 함(상태 변경형) | TakeBody |
| 잠김 | `try_to_place_housing_prop` | 확인 안 함(상태 변경형) | McpPlacementBody |
| 공개 | `write_chat` | 공개 | CheckTextRejectedAsync ConfirmWithUserAsync WriteChatCooldown Approved TimedOut ChatConfirmPopupHandler TimeOut SendButtonIndex CheatMcpSupport LoadCheatInfosAsync ParseCommandName TryFindByCommandName badCommandName Suggest CalculateScore MatchScore CheatInfosLoad cheatDisabled CheatDisabled HasList McpCameraControl followCamera TryGetFollowCamera rig TryGetOnScreenRig |
| 개발·테스트 | `capture_screen` | - |  |
| 개발·테스트 | `check_u_i_blocked` | - |  |
| 개발·테스트 | `click_screen` | - | IsWorldTouchReceiver ClickRequest |
| 개발·테스트 | `click_ui` | - | Matches nodePath want MatchesPath nodeText MatchesText ClickUiRequest nth |
| 개발·테스트 | `dismiss_ingame_blockers` | - | DefaultQuietSeconds DefaultMaxSeconds MinSecondsLimit MaxSecondsLimit DismissBody quietSeconds maxSeconds |
| 개발·테스트 | `drag_screen` | - | DescribeFingerMove DragRequest fromX fromY toX toY |
| 개발·테스트 | `dump_u_i_hierarchy` | - | dynTexMap BuildRoots ScanInteractables FindOwningNode CollectSortedRootCanvases ScanFlatNodes isOccluded FlattenAll enclosingControlKind MarkListed hasInputSpot PruneSilentRaycasts HasInputUpToListedAncestor CarriesText IsOnScreen FlattenListed MakeListedNode ScrollbarValue bar FindScrollbarOwner imgs texs binds hiddenTexts CollectOwned |
| 개발·테스트 | `dump_world_objects` | - | rawBody onScreenOnly noRadiusLimit ParseFlags BuildWorldObjectsJson Round DefaultRadius MaxProbeObjects McpWorldDump excluded excludedImpls probeCapped selectCapped McpDumpCamera halfFovV halfFovH screenW screenH McpWorldObject |
| 개발·테스트 | `get_camera_state` | 닫힘(unknown_command) |  |
| 개발·테스트 | `get_channel_load_status` | - | MarkChannelEntered |
| 개발·테스트 | `get_cheat_arguments` | - | argIndex DefaultLimit MaxLimit MaxSuggestions McpArgResult ArgIndex ArgName ArgType McpArgCandidate McpArgErrorResult McpGetCheatArgumentsBody |
| 개발·테스트 | `get_cheats` | - | ParseBody BuildCheatInfo McpGetCheatsResult ReturnedCount Cheats McpCheatInfo McpCheatArgumentInfo McpGetCheatsBody |
| 개발·테스트 | `get_profiling` | - | GetPlayingCutscene |
| 개발·테스트 | `get_timeline` | - | cursor since |
| 개발·테스트 | `input_text` | - | InputTextRequest |
| 개발·테스트 | `interact_world_object` | - | select targetLabel ExplainSelectBlock InteractionWaitSeconds InteractRequest expect |
| 개발·테스트 | `list_dev_actions` | 닫힘(unknown_command) | ListBody |
| 개발·테스트 | `look_at_world_object` | - | LookAtRequest |
| 개발·테스트 | `rec_step` | - | CaptureShot NormalizeResult RecStepBody ShotResult RelativePath |
| 개발·테스트 | `run_cheat` | - | ExecuteOne TryParseCommands MaxCommandCount McpRunCheatResult AllSuccess McpRunCheatResultItem |
| 개발·테스트 | `run_dev_action` | - | RunBody |
| 개발·테스트 | `set_camera` | - | TryValidate currentYaw ResolveYaw currentPitch hasOrbitLimits ResolvePitch currentDistance ResolveDistance SetCameraRequest yawDelta pitchDelta distanceDelta |
| 개발·테스트 | `set_camera_mode` | - | ManualMode AutoMode CameraButtonPathSuffix SetCameraModeRequest |
| 개발·테스트 | `start_profiling` | - |  |
| 개발·테스트 | `stop_profiling` | - | McpUiInputProbe BuildPenetrationChecker BuildRelayResolver touchBeginSpot FindRelayAreas BuildInputHandlerChecker BuildTouchControlLookup GetEventSpotPicker picker spotTypeName MakeSpotLookup ReadField screenPos PickReceiver TryPickReceiver penetrationTrackerField tryGetPenetrationCheckerMethod isPenetrableProp eventSpotPickerField tryGetTouchBeginSpotMethod tryGetClickSpotMethod tryGetBeginDragSpotMethod TouchBeginSpotTypeName ClickSpotTypeName BeginDragSpotTypeName |
| 개발·테스트 | `virtual_gamepad_attach` | - | AttachRequest |
| 개발·테스트 | `virtual_gamepad_detach` | - |  |
| 개발·테스트 | `virtual_gamepad_set` | - | applyRequest invalidMessage TryBuildRequest stick TryParseStick TryParseTrigger TryParseButtons TimedControls HasAnyTimer InvalidBody MaxFramesToWaitForRelease SetRequest press release releaseAll wait |
| 개발·테스트 | `virtual_gamepad_state` | - | McpVirtualGamepadSupport TryParseStyle StyleName NotAttached NotSupported StyleNames |
| 개발·테스트 | `get_world_data_overrides` | - |  |
| 개발·테스트 | `reset_world_data_override` | - |  |
| 개발·테스트 | `set_world_data_override` | - | McpWorldDataOverrideSupport directory ExecuteOnServerAsync SetCommand ResetCommand ServerCheatName serializerSettings |
| 개발·테스트 | `get_s_n_l_reload_state` | - |  |
| 개발·테스트 | `reload_s_n_l` | - | McpSNLSupport ReloadCommand GetStateCommand ServerCommandReload ServerCommandGet |
| 개발·테스트 | `reload_q_d_b_l` | - | ReloadClient ReloadServerAsync TargetClient TargetServer TargetBoth McpGeoDataOverrideSupport ExecuteOnClient |
| 개발·테스트 | `get_geo_data_overrides` | - |  |
| 개발·테스트 | `reset_geo_data_override` | - |  |
| 개발·테스트 | `set_geo_data_override` | - | McpBehaviorTreeSupport SetVariableCommand CallMethodCommand LoadCommand SwapCommand RevertCommand MonsterNote |
| 개발·테스트 | `call_behavior_tree_method` | - |  |
| 개발·테스트 | `get_behavior_tree_state` | - |  |
| 개발·테스트 | `load_behavior_tree` | - |  |
| 개발·테스트 | `revert_behavior_tree` | - |  |
| 개발·테스트 | `set_behavior_tree_variable` | - |  |
| 개발·테스트 | `swap_behavior_tree` | - | LogOverlay PushError PushFatal LogOverlayIgnoreRules ShouldIgnore EditorMediaStackFrames EditorMediaMessages LogOverlayType Fatal LogOverlayIMGUI BuildBoxTexture PushLog OnGUI BuildGUIScalingMatrix originalLog LogEntry VirtualScreenSize logMessages currentLogOverlayType currentLogMessage styleInitialized boxTexture BoxStyle TextStyle ButtonStyle |

### 정적 분석으로 본 공통 구조

- 명령 목록(`McpCommandCatalog`): 명령마다 등급(`McpCliTier`: CliChannel=공개 채널, Dev=개발)과 데이터 표 항목(`cliForAiCommandSheetId`)이 있고 `IsCommandEnabled`로 켜고 끈다. `capabilities`(=`McpListCommandsCommand`)는 켜진 것만 보여 주고, 로딩 중엔 `LoadingSafeCommandTypes`만 보여 준다.
- 비용(`McpCommandCost`): 일부 명령은 재화를 쓴다(Free/Paid, 지불 전 보유량·사용량을 응답에 적는다). 부족하면 `not_enough_currency`.
- 실행 전 검사(`McpExecuteGuards`): 가방 무게 초과, 채널 이동 필요, 시설 없음, 비용 부족, 다른 동작 중(선점), 시간 초과, 사용자가 멈춤 → 각각 오류 응답. 실행형 명령은 '이동 → 실행 → 결과 표시' 단계를 기다린다(`WaitPhase`: Traveling·Running).
- 연속 실행 제한(`McpContinuousRunLimit`, `CheckExceeded`, `OpenConfirmPopup`): 자동 실행이 일정 시간 넘게 이어지면 게임이 확인 창을 띄운다.
- 설정: 게임 설정의 'Mabinogi Mobile AI Connector'(`UseCliForAi`)는 마지막 사용 뒤 일정 기간이 지나면 만료된다(`IsCliForAiExpired`, `cliForAiExpirationDuration`). 켤 때 확인 창(`CliForAiActivatePopup`)이 뜬다.
- 통신: CLI(`MabinogiMobile_CLI.exe`)가 네임드 파이프 서버(Bridge)이고 게임이 붙는다. 게임이 TCP 포트를 열지는 않는다(2026-10-22 확인). 코드에 `McpEndpointConfig`(Host·Port·RequestPath)·`DefaultMcpServerPort`·`McpConnectToGatewayCommand`가 있어 다른 연결 방식(게이트웨이)도 준비돼 있다.
- 녹화(`MM.Client.Game.Integration.MCP.Recording`): 설치 폴더에 '무장(armed)' 파일이 있으면 명령 세션을 이벤트·스크린샷으로 기록하는 개발 기능이 있다. 건드리지 않는다.
- 잠긴 명령 중 활용 가치가 큰 것(2026-10-22 기준, `get_growth_guide`는 2026-11-05에 열림): `get_growth_guide`(콘텐츠 가이드: 레벨/콘텐츠/매력 가이드, 추천 우선순위, 콘텐츠 목표 ContentType·DayType → 숙제 목록 그 자체), `get_chats`(채팅 로그: 보낸 시각 KST·채널·보낸 사람, 마지막으로 읽은 ID 이후만), `get_dialogue_host_state`(대화 진행 상태·선택지), `get_quick_navigation_shortcuts`(빠른 이동 목록), `game_list_destinations`(이동 가능한 장소 목록), `get_login_state`(로그인 화면 상태). 상태 변경형으로는 `execute_quest_tracker`(트래커 퀘스트 실행), `execute_mission_shortcut`(미션 바로가기), `play_growth_guide`(가이드 콘텐츠 실행), `game_move_to_named_location`(이름으로 이동).

## 변경 이력

- 2026-10-22: 문서 신설. 공개 28개 명령 전수 조회·필드 목록, 게임 데이터에서 숨은 명령 이름 추출(조회형 12개 모두 unknown_command), 주간 미션=계정·일일 미션=캐릭터 확인, 녹화기(record.py) 가동.
- 2026-10-22: 게임 코드 이름 표(IL2CPP 식별자 40만 개) 분석 — 명령 클래스 86개(공개 28·잠김·개발용) 확인, 공개 여부는 서버 데이터 표로 결정됨, 비용·실행 검사·연속 실행 제한·AI Connector 만료 구조 파악.
- 2026-10-22: 레이드 클리어를 CLI로 직접 확인하는 방법 발견 — `get_quests`의 `<보스> 토벌 완료` 퀘스트. 녹화기로 에이렐 매우 어려움 한 판을 기록해 확인.
- 2026-10-22: 뱅가드 브리치 1회 녹화 — 캐릭터별 진행은 `[긴급 의뢰] 뱅가드 브리치`의 목표 N/3, 던전 안 퀘스트 `뱅가드 브리치 클리어`, 지역 이름 확인.
- 2026-10-22: 뱅가드 3회 연속 녹화 — 매 판 처치 순간 골드 +10만~12만으로 클리어를 셀 수 있음 확인. 앱은 퀘스트 N/3 + 지역 안 골드로 횟수를 세도록 변경.
- 2026-10-23: 어비스 2곳 연속 클리어 녹화 — 결과 연출 플래그(IsAbyssResultSequencePlaying)·진행 퀘스트 `[<던전>] 클리어`의 사라짐·보상 재화가 같은 순간에 일어남. 어비스에서 어비스로 옮길 때 맵 이름만 바뀌고 주변 파티원이 전부 바뀐다(오토 의심 초기화 버그의 원인).
- 2026-10-23: 어비스 4판 연속 녹화(허상·광기 2판·물길) — 연출 플래그·퀘스트 사라짐·보상이 같은 순간. 골드 +100,000 보너스가 앞 세 판에만 붙은 것을 보고, 먼저 적었던 '골드로 난이도 구분'을 정정함.
- 2026-11-05: 공개 명령 28 → 31개. `get_growth_guide`(콘텐츠 가이드)가 열리고 `get_market_prices`·`get_market_price_detail`(거래소 시세)이 새로 생김. `get_craftable_items`에 CriticalSuccessRate·Ingredients·SuccessRate·Variant, `get_my_info`에 Exp·LivingSkills·MaxExp가 생기고 `get_activity`의 IsReviving이 빠짐(앱 변경 감시 기록).
- 2026-12-17: 시즌3 대규모 업데이트(CLI 실행 파일 09:42 갱신). 공개 명령은 31개 그대로, 설명·메모도 그대로. `get_growth_guide` 출력에 MaxCount·OwnedAmount가 생김 — 소환의 결계·검은 구멍 주간 총횟수, 던전과 사냥터·심층 던전의 은동전·심층 공물 보유량을 CLI로 읽을 수 있게 됨. 게임 코드의 명령 클래스는 86 → 118개: 공개 대상 후보로 `get_guild_info`·`get_housing_layout`·`create_guild`·`exit_to_title`, 나머지는 개발·테스트용(가상 게임패드·프로파일링·비헤이비어 트리·월드/지형 데이터 덮어쓰기·SNL/QDBL 다시 읽기·`click_ui` 등). `play_growth_guide` 클래스는 사라짐. 조회형 숨은 명령 21개를 불러 보니 모두 unknown_command(길드·랭킹 정보는 여전히 없음).
- 2026-12-19: CLI 실행 파일이 다시 배포됐지만 기능 변화는 없음 — 공개 명령 31개, 출력 필드, 숨은 명령(모두 unknown_command) 그대로(재조사).
