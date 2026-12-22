# 자동 나침반 배터리 구현 계획

**목표:** 배터리를 계정 공통 재화로 옮기고 계정 머리줄에 최대치와 경고를 붙인다.
**설계:** `docs/superpowers/specs/2026-12-22-compass-battery-design.md`
**방법:** 서버는 `caps.battery`(850 / 멤버십 1,150)만 내려 준다. 경고 단계와 설명은 화면의 순수 함수로 계산한다. 저장 파일 형식은 바꾸지 않는다.

## 작업 1: 서버
- [x] 테스트: `SharedCurrencies.Order` 9종, 배터리 순위 2, `caps.battery` 멤버십 1,150 / 해제 850
- [x] `SharedCurrencies.Order`에 데카 다음으로 추가, `SharedCurrencies.BatteryCap(bool member)`, `GameViews`의 `caps`에 `battery`

## 작업 2: 화면
- [x] 테스트: `isSharedCurrency('자동 나침반 배터리')`, `batteryLevel(amount, cap)` 경계(남은 200 = ok, 199 = near, 0·초과 = full), `batteryTip` 횟수와 미접속 안내
- [x] `currencyTable.ts`의 `SHARED`로 이동, `characters.tsx`의 `SharedWallet`에 배터리 칩, `membership.tsx` 문구

## 작업 3: 마무리
- [x] 가짜 CLI 표본, `REQUIREMENTS.md`, CLI 명령표 메모
- [x] 전체 테스트, 1920×1080·모바일 화면 확인

## 특히 볼 것
- 멤버십이 끝나 보유량이 최대치를 넘은 계정(예: 1,100/850): 가득으로 보인다.
- 아직 배터리를 읽은 적 없는 계정: 칩이 없다(0으로 보이지 않는다).
- 예전 캐릭터별 저장 값: 캐릭터 표에 다시 나오지 않는다.
