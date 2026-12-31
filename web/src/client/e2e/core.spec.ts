import { expect, test, type Page } from '@playwright/test';
import { clearRanking, seedRanking } from './ranking-seed';

/** 도크(채팅·AI)를 연다: 옆 패널이 닫혀 있거나 시트면 레일·하단 탭의 "채팅"을 누른다 */
async function openDock(page: Page, tab: '게임 채팅' | 'AI 도우미') {
  // 닫힌 시트는 화면 밖으로 밀려나 있을 뿐이라 "보이는지"로는 판단할 수 없다. 앱의 도크 상태로 본다
  if ((await page.locator('.app').getAttribute('data-dock-open')) !== 'true') {
    await page.getByRole('button', { name: '채팅', exact: true }).filter({ visible: true }).first().click();
    await expect(page.locator('.app')).toHaveAttribute('data-dock-open', 'true');
  }
  await page.getByRole('tab', { name: tab }).click();
}

const toast = (page: Page, text: string | RegExp) => page.locator('.toasts').getByText(text).first();

test.beforeEach(async ({ page }) => {
  await page.goto('/overview');
  await expect(page.getByText(/88,737|89K/).filter({ visible: true }).first()).toBeVisible();   // 가짜 CLI 전투력 (좁은 화면은 축약)
});

test('개요: 4대 점수·가방·숙제·어비스/레이드 추천·일반 던전 추천이 보이고 카드로 이동한다 (FR-OV-01·02·23)', async ({ page }) => {
  await expect(page.getByText('마도저항').filter({ visible: true }).first()).toBeVisible();
  await expect(page.getByText(/83\.0/).filter({ visible: true }).first()).toBeVisible();
  if (!(await page.locator('.glance').count())) {
    await expect(page.locator('.main').getByText('어비스/레이드 추천')).toBeVisible();
    await expect(page.locator('.main').getByText('일반 던전 추천')).toBeVisible();
    await expect(page.locator('.main .dg-list li')).toHaveCount(4);   // 영혼석 4종
    await page.getByRole('link', { name: /가방 무게/ }).click();
    await expect(page).toHaveURL(/\/inventory/);
    await expect(page.getByRole('heading', { name: '재료 현황' })).toBeVisible();   // 가방 탭의 기본 보기 (2026-11-22)
  }
});

test('숙제: 지금 접속한 캐릭터의 칸을 누르면 수동 완료, 다시 누르면 되돌아간다 (FR-HW-08·12)', async ({ page }) => {
  await page.goto('/homework');
  const row = page.locator('.hw-row.current');
  const cell = row.getByRole('button', { name: /^카브락 / });
  await expect(cell).toHaveAttribute('aria-pressed', 'false');
  await cell.click();
  await expect(cell).toHaveAttribute('aria-pressed', 'true');
  await expect(cell).toContainText('완료');
  await cell.click();
  await expect(cell).toHaveAttribute('aria-pressed', 'false');
});

test('숙제: 뱅가드는 주 1회라 다른 1회성 숙제처럼 완료/미완료 토글이다 (2026-11-10)', async ({ page }) => {
  await page.goto('/homework');
  const cell = page.locator('.hw-row.current').getByRole('button', { name: /^뱅가드 / });
  if ((await cell.getAttribute('aria-pressed')) === 'true') await cell.click();
  await expect(cell).toHaveAttribute('aria-pressed', 'false');
  await expect(cell).not.toContainText('/3');   // 횟수 칸이 아니다
  await expect(cell).not.toContainText('남은');
  await cell.click();
  await expect(cell).toHaveAttribute('aria-pressed', 'true');
  await expect(cell).toContainText('완료');
  await cell.click();
  await expect(cell).toHaveAttribute('aria-pressed', 'false');
});

test('숙제: 소환의 결계(7단계)·검은 구멍(8회)은 눌러서 올리고 Shift+클릭으로 한 단계 뒤로 간다 (2026-10-24, 검은 구멍 남은 횟수 표시 2026-12-26)', async ({ page }) => {
  await page.goto('/homework');
  for (const [name, goal] of [['소환의 결계', 7], ['검은 구멍', 8]] as const) {
    const shown = (n: number) => name !== '검은 구멍' ? `${n}/${goal}` : n === goal ? '완료' : `${goal - n}회 남음`;
    const cell = page.locator('.hw-row.current').getByRole('button', { name: new RegExp(`^${name} `) });
    for (let i = 0; i < goal + 1 && !(await cell.textContent())!.includes(shown(0)); i++) await cell.click();   // 0으로 맞추고 시작
    await expect(cell).toContainText(shown(0));
    await cell.click(); await cell.click(); await cell.click();
    await expect(cell).toContainText(shown(3));
    await expect(cell).toHaveAttribute('aria-pressed', 'false');
    await cell.click({ modifiers: ['Shift'] });
    await expect(cell).toContainText(shown(2));
    for (let i = 0; i < goal - 2; i++) await cell.click();
    await expect(cell).toContainText(shown(goal));
    await expect(cell).toHaveAttribute('aria-pressed', 'true');
    await cell.click();
    await expect(cell).toContainText(shown(0));
  }
});

// 나이트메어 드릴·드릴 랭킹 칸은 시즌 초반 미운영이라 숨겼다(2026-12-19). 칸을 되살리면 다시 켠다.
test.skip('숙제: 나이트메어 드릴은 1~30구역을 눌러 올리고, 드릴 랭킹은 -에서 눌러 순위를 입력한다 (2026-11-02)', async ({ page }) => {
  await page.goto('/homework');
  const row = page.locator('.hw-row.current');
  const drill = row.getByRole('button', { name: /^나이트메어 드릴 / });
  for (let i = 0; i < 31 && !(await drill.textContent())!.includes('0구역'); i++) await drill.click();   // 0으로 맞추고 시작
  await expect(drill).toContainText('0구역');
  await drill.click(); await drill.click();
  await expect(drill).toContainText('2구역');
  await drill.click({ modifiers: ['Shift'] });
  await expect(drill).toContainText('1구역');
  await drill.click({ modifiers: ['Shift'] });
  await expect(drill).toContainText('0구역');

  for (const [name, rank] of [['드릴 랭킹', '12']]) {
    const cell = row.getByRole('button', { name: new RegExp(`^${name} `) });
    await expect(cell).toContainText('-');
    await cell.click();
    const input = row.getByRole('spinbutton', { name: `${name} 순위 입력` });
    await input.fill(rank);
    await input.press('Enter');   // Enter로 저장
    await expect(row.getByRole('button', { name: new RegExp(`^${name} `) })).toContainText(`${rank}위`);
    await expect(row.getByRole('button', { name: new RegExp(`^${name} `) })).toHaveClass(/done/);
  }
  // 다시 눌러 비우면 -로 돌아간다 (서버 상태를 공유하므로 되돌려 둔다)
  for (const name of ['드릴 랭킹']) {
    await row.getByRole('button', { name: new RegExp(`^${name} `) }).click();
    const input = row.getByRole('spinbutton', { name: `${name} 순위 입력` });
    await input.fill('');
    await page.locator('h2').first().click();   // 다른 곳을 눌러 저장
    await expect(row.getByRole('button', { name: new RegExp(`^${name} `) })).toContainText('-');
  }
});

test('숙제 화면: 캐릭터마다 가로 박스 한 줄에 중요 숙제가 보이고 세로로 쌓인다 (2026-10-11)', async ({ page }) => {
  await page.goto('/homework');
  await expect(page.locator('.hw-row:not(.hw-head)').first()).toBeVisible();
  const table = page.locator('.hw-table');   // 숙제 이름은 넓은 화면에서는 머리줄에, 좁은 화면에서는 칸마다 있다
  for (const name of ['요일던전', '길드의뢰', '뱅가드', '소환의 결계', '검은 구멍', '카브락', '에이렐', '크라테야', '해저에 버려진 신전', '환영의 닻', '진홍의 요람', '필드보스'])
    await expect(table.getByText(name, { exact: true }).filter({ visible: true }).first()).toBeVisible();
  await expect(table.getByText('적월의 스카스', { exact: true }).first()).toBeAttached();   // 입장 전투력(104,500)이 모자라면 칸을 숨긴다
  // 옛 화면 요소(상점·교환·인게임 미션 탭, 카드 그리드)는 없다
  await expect(page.getByRole('tab', { name: '상점·교환' })).toHaveCount(0);
  await expect(page.getByRole('tab', { name: '인게임 미션' })).toHaveCount(0);
  await expect(page.locator('.hw-grid')).toHaveCount(0);
});

test('좌측 바: 숙제가 전체 바로 아래, 그 다음이 "캐릭"(옛 개요)이다 (2026-10-11)', async ({ page }) => {
  const names = await page.locator('nav a, nav button').allInnerTexts();
  const flat = names.map(t => t.trim()).filter(Boolean).join('|');
  const idx = (n: string) => flat.indexOf(n);
  expect(idx('전체')).toBeGreaterThanOrEqual(0);
  expect(idx('숙제')).toBeGreaterThan(idx('전체'));
  expect(idx('캐릭')).toBeGreaterThan(idx('숙제'));
  expect(idx('개요')).toBe(-1);
});

test('게임 채팅: 미리보기 후 전송하면 로그에 이모지·행동과 함께 남는다 (FR-GC-03·04·05)', async ({ page }, info) => {
  await openDock(page, '게임 채팅');
  const input = page.locator('#chatIn');
  const text = `안녕하세요 ${info.project.name}`;
  await page.getByRole('checkbox', { name: '자동 이모티콘' }).check();   // 기본은 꺼짐 (2026-11-06)
  await input.fill(text);
  await expect(page.locator('.comp-meta')).toContainText('/손인사1');
  await input.press('Enter');
  await expect(page.locator('.panel.game .msg').filter({ hasText: text }).first()).toContainText('✓ 전송');
  await expect(input).toHaveValue('');
});

test('긴급 정지: Esc 한 번으로 바로 요청된다 (FR-AC-01·03)', async ({ page }) => {
  await page.locator('body').click({ position: { x: 5, y: 5 } }).catch(() => {});
  await page.keyboard.press('Escape');
  await expect(toast(page, '행동 정지를 요청했습니다')).toBeVisible();
});

test('AI 도우미: 채집 명령은 확인 카드 없이 바로 시작되고, 무엇을 하는지만 알린다', async ({ page }) => {
  await openDock(page, 'AI 도우미');
  const input = page.locator('#aiIn');
  await input.fill('사과 20개 채집해줘');
  await input.press('Enter');
  await expect(page.locator('.ai-note').filter({ hasText: '사과 채집 시작' }).last()).toContainText('정령의 날개 5개');
  await expect(page.locator('.intent')).toHaveCount(0);   // 확인 카드는 없다
  await expect(toast(page, /사과 채집/)).toBeVisible();
});

// 연결 끊김 배너·조작 차단(FR-MB-12)은 브라우저 오프라인 전환이 이미 열린 SSE를 끊지 않아 E2E로 재현되지 않는다.
// 같은 규칙을 src/state/offline.test.ts(단위 테스트)에서 검증한다.

// ── v1.5 화면 (요구사양 §11) ──

test('첫 화면은 내 캐릭터 전체 현황이다 (FR-AL-01·02)', async ({ page }) => {
  await page.goto('/');
  await expect(page.getByRole('heading', { name: /내 캐릭터/ })).toBeVisible();
  const card = page.locator('.card.char.cur');
  await expect(card).toContainText('아이라');
  await expect(card).toContainText('접속 중');
  await expect(card).toContainText('88,737');
});

test('주변: 던전이 아니면 가까운 순, 직업 - 칭호 - 전투력 - 거리 - 상태 - 레벨·생활력·매력 순서의 표 (FR-DT-30~34)', async ({ page }) => {
  await page.goto('/nearby');
  await expect(page.getByText('마법사').filter({ visible: true }).first()).toBeVisible();
  const rows = page.locator('.pl-row');
  const dist = (await rows.locator('[data-label="거리"]').allTextContents()).map(t => parseFloat(t));
  expect(dist.length).toBeGreaterThan(1);
  expect([...dist].sort((a, b) => a - b)).toEqual(dist);        // 가까운 순
  const mage = rows.filter({ has: page.locator('.pl-job', { hasText: '마법사' }) }).first();
  await expect(mage).toContainText('(친구)');                   // 친구·길드원은 직업 앞 표식
  await expect(mage.locator('[data-label="칭호"]')).toContainText('던바튼 요리사');
  await expect(mage.locator('[data-label="전투력"]')).toContainText('32,100');
  await expect(mage.locator('[data-label="레벨"]')).toHaveText('72');
  const tags = await rows.locator('.pl-tag').allTextContents();
  expect(tags.join('')).not.toContain('파티원');          // 게임 정보로는 내 파티원을 알 수 없다 (파티 없이도 파티원으로 오던 오류)
  await expect(page.locator('.pill', { hasText: '강함' })).toHaveCount(0);   // 눈에 보이는 배지는 없다
  await expect(page.getByText(/기준 ·/)).toHaveCount(0);
});

test('주변: 비매너 찜 — 메모를 남기면 배지와 목록에 보이고 뺄 수 있다 (FR-DT-36)', async ({ page }) => {
  await page.goto('/nearby');
  const row = page.locator('.pl-row').filter({ hasText: '이름 없는 방랑자' });
  await row.getByRole('button', { name: '비매너 찜' }).click();
  await page.getByLabel('메모', { exact: true }).fill('보스 앞에서 탈주');
  await page.getByRole('button', { name: '저장', exact: true }).click();
  await expect(row.locator('.rude-badge')).toHaveText('비매너');
  await expect(row).toContainText('보스 앞에서 탈주');
  await expect(page.locator('.rude-list')).toContainText('이름 없는 방랑자');
  await page.screenshot({ path: test.info().outputPath('rude.png'), fullPage: true });
  await row.getByRole('button', { name: '또 비매너' }).click();
  await expect(row.locator('.rude-badge')).toHaveText('비매너 x2');
  await row.getByRole('button', { name: '또 비매너' }).click();
  await expect(row.locator('.rude-badge')).toHaveText('비매너 x3');
  await expect(page.locator('.rude-list')).toContainText('x3');
  await row.getByRole('button', { name: '찜 수정' }).click();
  await page.getByRole('button', { name: '횟수 줄이기' }).click();
  await page.screenshot({ path: test.info().outputPath('dialog.png') });
  await page.getByRole('button', { name: '저장', exact: true }).click();
  await expect(row.locator('.rude-badge')).toHaveText('비매너 x2');
  await row.getByRole('button', { name: '찜 수정' }).click();
  await page.getByRole('button', { name: '찜 빼기' }).click();
  await expect(row.locator('.rude-badge')).toHaveCount(0);
  await expect(page.locator('.rude-list')).toHaveCount(0);
});

test('생활: 채집 목표 수량 기본값은 100개 (FR-DT-22)', async ({ page }) => {
  await page.goto('/life');
  await expect(page.locator('.stepper .v')).toHaveText('100');
  await expect(page.getByRole('heading', { name: /금속 가공|가죽 가공|옷감 가공/ }).first()).toBeVisible();   // 종류별 묶음 (FR-DT-20)
  for (const k of ['금속', '목재', '가죽', '옷감', '약품', '식재료']) await expect(page.getByRole('heading', { name: new RegExp(`${k} 가공`) })).toBeVisible();   // 비어 있어도 여섯 종류 모두
});

test('다이어트 보기: 별을 누르면 다이어트 대상으로 맨 위에 모이고 대상 보기에 모인다 (FR-DT-15)', async ({ page }) => {
  await page.goto('/inventory?v=diet');
  const cards = page.locator('.inv-card');
  await expect(cards.first()).toBeVisible();
  const last = cards.last();
  const name = (await last.locator('.t span').last().textContent())!.trim();
  await last.getByRole('button', { name: `${name} 다이어트 대상` }).click();
  await expect(cards.first()).toContainText(name);   // 다이어트 대상이 맨 위
  await page.getByRole('button', { name: '★ 다이어트 대상' }).click();
  await expect(cards).toHaveCount(1);
  await cards.first().getByRole('button', { name: `${name} 다이어트 대상` }).click();   // 되돌려 두기 (서버 상태를 공유한다)
  await expect(page.getByText('다이어트 대상이 없습니다')).toBeVisible();
});

test('임무 탭: 채집 모드는 채집 임무용 아이템 20종을 0개도 마을별로 모두 보여 준다 (2026-10-24)', async ({ page }) => {
  await page.goto('/mission');
  await expect(page.getByRole('heading', { name: '채집 임무' })).toBeVisible();
  await expect(page.locator('.inv-card')).toHaveCount(20);
  await expect(page.locator('h4.town-h')).toHaveCount(5);
  await expect(page.locator('.inv-card').first()).toContainText('거미줄');   // 가짜 게임 가방의 임무용 아이템
  await expect(page.locator('.inv-card.zero').first()).toBeVisible();        // 없는 것은 흐리게 0개로
  await page.getByRole('button', { name: '요리', exact: true }).click();
  await expect(page.getByRole('heading', { name: '요리 계산' })).toBeVisible();
  await expect(page.locator('.rc-card')).toHaveCount(5);
  await expect(page.locator('.rc-card.pending')).toHaveCount(0);   // 레시피 확정(2026-10-24)
  await page.getByLabel('조개찜 목표 개수').fill('500');   // 가진 재료를 넉넉히 넘는 목표 → 반드시 모자란다
  await expect(page.locator('.craft-sum').getByText(/모자란 (원)?재료 \d+종/)).toBeVisible();
  await page.getByRole('button', { name: '목표 모두 지우기' }).click();
});

test('임무 탭 제작: 목표 개수를 넣으면 필요한 재료 합계와 모자란 만큼이 계산된다 (2026-10-24)', async ({ page }) => {
  await page.goto('/mission?mode=craft');
  await expect(page.locator('.rc-card')).toHaveCount(14);
  await expect(page.getByText('목표 개수(퀘스트가 요구하는 개수)를 넣으면')).toBeVisible();
  const goal = page.getByLabel('크레센트 엣지소드 목표 개수');
  await goal.fill('500');   // 재료를 넉넉히 넘는 목표 → 반드시 모자란다
  const sum = page.locator('.craft-sum');
  await expect(sum.getByText(/모자란 (원)?재료 \d+종/)).toBeVisible();
  await expect(sum.locator('tr.bad').first()).toBeVisible();
  await expect(page.locator('.rc-card.blocked')).toHaveCount(1);
  await page.getByRole('button', { name: '목표 모두 지우기' }).click();
  await expect(page.getByText('목표 개수(퀘스트가 요구하는 개수)를 넣으면')).toBeVisible();
});

test('AI 도우미 빠른 실행: 최대 5개, 한 줄에 하나, 가로 스크롤 없이 게임 동작만 있다', async ({ page }) => {
  await openDock(page, 'AI 도우미');
  const nav = page.getByRole('navigation', { name: '빠른 실행' });
  await expect(nav).toBeVisible();
  const box = await nav.evaluate(el => ({ sw: el.scrollWidth, cw: el.clientWidth }));
  expect(box.sw).toBeLessThanOrEqual(box.cw);                           // 가로 스크롤 없음
  expect(await nav.locator('button').count()).toBeLessThanOrEqual(5);
  const lefts = await nav.locator('button').evaluateAll(bs => bs.map(b => Math.round(b.getBoundingClientRect().left)));
  expect(new Set(lefts).size).toBe(1);                                  // 모두 같은 열 = 한 줄에 하나
  await expect(nav.getByRole('button', { name: /행동 정지/ })).toBeVisible();
  await expect(nav.getByRole('button', { name: /^재화/ })).toHaveCount(0);   // 앱 안 화면으로 가는 버튼은 없다
});

test('다크 모드 색상 패턴을 고를 수 있다 (FR-LY-05)', async ({ page }) => {
  await page.emulateMedia({ colorScheme: 'dark' });
  await page.goto('/settings');
  await page.getByRole('button', { name: '보라' }).click();
  await expect(page.locator('html')).toHaveAttribute('data-palette', 'violet');
  await page.getByRole('button', { name: '바다' }).click();
  await expect(page.locator('html')).not.toHaveAttribute('data-palette', /.+/);
});

test('별칭: 이름 옆 연필로 그 자리에서 고치고 지울 수 있다 (P1)', async ({ page }) => {
  await page.goto('/overview');
  await page.getByRole('button', { name: '캐릭터명 바꾸기' }).click();
  const input = page.getByLabel('캐릭터명', { exact: true });
  await input.fill('모험가 테스트');
  await input.press('Enter');
  await expect(page.locator('.who-name .nm')).toHaveText('모험가 테스트');
  await page.getByRole('button', { name: '캐릭터명 바꾸기' }).click();   // 되돌려 두기 (서버 상태를 공유한다)
  await page.getByLabel('캐릭터명', { exact: true }).fill('');
  await page.getByLabel('캐릭터명', { exact: true }).press('Enter');
  await expect(page.locator('.who-name .nm')).toHaveText('아이라');
});

test('빠른 실행: Ctrl+K로 열고 검색해서 화면으로 이동한다 (FR-AC-04)', async ({ page }) => {
  await page.keyboard.press('Control+k');
  const dlg = page.getByRole('dialog', { name: '빠른 실행' });
  await expect(dlg).toBeVisible();
  await page.getByLabel('빠른 실행 검색').fill('재화');
  await page.keyboard.press('Enter');
  await expect(page).toHaveURL(/\/currencies/);
  await expect(dlg).toHaveCount(0);
});

test('빠른 실행: 채집 재료를 고르면 채집 확인 창이 열린다', async ({ page }) => {
  await page.keyboard.press('Control+k');
  await page.getByLabel('빠른 실행 검색').fill('사과');
  await expect(page.getByRole('option', { name: /채집: 사과/ })).toBeVisible();   // 채집 목록을 받은 뒤에 고른다
  await page.keyboard.press('Enter');
  await expect(page).toHaveURL(/\/life/);
  await expect(page.getByRole('dialog', { name: '채집 시작' })).toBeVisible();
  await page.getByRole('button', { name: '취소' }).click();
});

test('생활: 카드를 고르면 채집 순서에 쌓이고, 채집 시작은 확인 창을 거쳐 큐로 시작한다', async ({ page }) => {
  await page.goto('/life');
  const list = page.locator('.gx-list');
  await expect(list.locator('.gx-card').first()).toBeVisible();
  await expect(page.getByRole('button', { name: /^채집 시작/ })).toBeDisabled();   // 고른 재료가 없으면 못 누른다
  await list.locator('.pick:not(:disabled)').nth(0).click();
  await list.locator('.pick:not(:disabled)').nth(1).click();
  await expect(page.locator('.gx-chip')).toHaveCount(2);
  await expect(page.locator('.gx-chip').first()).toContainText('부족');
  await page.getByRole('button', { name: /^채집 시작 \(/ }).click();
  const dlg = page.getByRole('dialog', { name: '채집 시작' });
  await expect(dlg).toContainText('정령의 날개');
  await dlg.getByRole('button', { name: '채집 시작' }).click();
  await expect(toast(page, /순서대로/)).toBeVisible();
  await expect(page.locator('.gx-status')).toBeVisible();   // 채집 현황이 도우미 안에 바로 보인다
  await expect(page.locator('.gx-status')).toContainText(/채집/);
});

test('직업별 아이콘이 레이더 줄에 붙는다', async ({ page }) => {
  await page.goto('/nearby');
  await expect(page.locator('.pl-row').first().locator('.pl-job svg')).toHaveCount(1);
});

test('상단 에린 날짜에 0월이 나오지 않고 "N월 D일"로 보인다', async ({ page }) => {
  test.skip(page.viewportSize()!.width < 600, '폰 폭에서는 그림을 접는다');
  await expect(page.locator('.scene .date')).toHaveText(/에린 \d{1,2}월 \d{1,2}일 · (낮|밤)/);
  await expect(page.locator('.scene .date')).not.toContainText('0월');
});

test('호버하면 QR·빠른 실행 말풍선이 뜬다', async ({ page }, info) => {
  test.skip(info.project.name !== 'pc-1440', '마우스 호버는 PC에서만');
  const qr = page.getByRole('button', { name: '폰·태블릿으로 보기' });
  await expect(qr).toHaveAttribute('data-tip', /QR코드로 모바일 접속이 가능합니다/);
  await qr.hover();
  await page.waitForTimeout(450);
  const shown = await qr.evaluate(el => getComputedStyle(el, '::after').opacity);
  expect(Number(shown)).toBeGreaterThan(0.9);
  await expect(page.getByRole('button', { name: '빠른 실행' })).toHaveAttribute('data-tip', /Ctrl\+K/);
});

test('채팅 기본값: 가로 화면은 열려 있고 세로 화면·폰은 닫혀 있다, 채팅 아이콘으로 열고 닫는다', async ({ page }, info) => {
  await page.evaluate(() => localStorage.removeItem('mobimate.dock.v1'));
  await page.reload();
  const w = page.viewportSize()!;
  const phone = w.width < 600;
  const portrait = w.width <= w.height;
  const app = page.locator('.app');
  await expect(app).toHaveAttribute('data-dock-mode', /side|sheet|split/);
  const mode = await app.getAttribute('data-dock-mode');
  const wantOpen = mode === 'side' && !portrait && !phone;
  await expect(app).toHaveAttribute('data-dock-open', String(wantOpen));
  if (mode !== 'side') return;   // 시트 모드(폰·낮은 가로 화면)는 아래 토글 확인을 건너뛴다
  const toggle = page.getByRole('button', { name: '채팅', exact: true }).filter({ visible: true }).first();
  await expect(toggle).toBeVisible();                                   // 열려 있어도 아이콘이 보인다
  await toggle.click();
  await expect(app).toHaveAttribute('data-dock-open', String(!wantOpen));
  await toggle.click();
  await expect(app).toHaveAttribute('data-dock-open', String(wantOpen));
});

// ── 전체 현황: 계정 묶음·충전 재화·멤버십 (v1.5 요청 3·5) ──

test('전체 현황: 같은 계정끼리 묶고 계정 머리글에 공통 재화를 우선순위 순으로 보인다', async ({ page }) => {
  await page.goto('/');
  const sections = page.locator('section.acct');
  await expect(sections.first().locator('.acct-shared .sh').first()).toBeVisible();   // 데이터가 올 때까지 기다린다
  const shared = await sections.first().locator('.acct-shared .sh').allTextContents();
  expect(shared[0]).toContain('배터리');   // 우선순위: 배터리(2026-12-24), M캐시, 데카, 길드 토큰, 패키지 포인트, 캐시샵 포인트, 환생석, 웨카
  expect(shared[1]).toContain('M캐시');
  expect(shared[2]).toContain('데카');
  await expect(sections.first().locator('.acct-shared')).toHaveCSS('flex-wrap', 'nowrap');   // 줄바꿈 없이 뒤쪽이 잘린다
  await expect(sections.first()).toContainText('데카');
  await expect(sections.first()).toContainText('10,285');
  await expect(sections.first()).toContainText('5,619');
  // 지금 접속한 캐릭터의 계정(아이라·도적·마법사)이 맨 위, 계정 안에서는 전투력 순 (도적 99,000 > 마법사 80,000 > 아이라 88,737 → 도적, 아이라, 마법사)
  const names = await sections.first().locator('.cc-name').allTextContents();
  expect(names).toEqual(['바람 · 도적', '아이라 · 격투가', '바람 · 마법사']);
  const jobs = await sections.first().locator('.cc-job').allTextContents();
  expect(jobs.map(j => j.trim().split(' ')[0])).toEqual(['도적', '격투가', '마법사']);
  await expect(sections.nth(1)).toContainText('사제');   // 다른 계정
});

test('전체 현황: 가득 = 빨강 + 설명, 80% 이상 = 노랑, 데카·M캐시가 어긋나도 카드는 평범하다', async ({ page }) => {
  await page.goto('/');
  const rogue = page.locator('.card.char', { hasText: '도적' });
  await expect(rogue).toHaveClass(/tone-red/);
  await expect(rogue).toContainText('충전이 멈췄어요');
  await expect(rogue).toContainText('지금 접속해서 사용하세요');
  await expect(rogue).not.toContainText('동기화');
  const mage = page.locator('.card.char', { hasText: '마법사' });   // 값이 어긋난 계정원: 이제 카드를 칠하거나 경고하지 않는다 (계정 공통 재화는 계정 머리줄에 한 번만)
  await expect(mage).not.toHaveClass(/tone-(gray|red|yellow)/);
  await expect(mage).not.toContainText('동기화');
  await expect(mage).not.toContainText('데카');
  const priest = page.locator('.card.char', { hasText: '사제' });
  await expect(priest).toHaveClass(/tone-yellow/);
  await expect(priest).toContainText(/은동전이 .*(뒤|에) 가득 차요/);
  await expect(priest.locator('.coins')).toContainText(/은동전 8\d\/100/);   // 82 + 2시간분 = 약 84
});

test('전체 현황: 카드 높이는 같은 계정 캐릭터끼리 같고, 안내가 긴 카드가 다른 계정 카드를 늘리지 않는다 (2026-11-13)', async ({ page }) => {
  await page.goto('/');
  await expect(page.locator('section.acct').first()).toBeVisible();
  const read = () => page.locator('section.acct').evaluateAll(secs => secs.map(s => [...s.querySelectorAll('.card.char')].map(c => Math.round(c.getBoundingClientRect().height))));
  // 값이 들어오고 높이가 맞춰질 때까지 기다린다(ResizeObserver가 한 박자 늦게 맞춘다)
  await expect.poll(async () => (await read()).every(hs => new Set(hs).size === 1)).toBe(true);   // 같은 계정은 모두 같다
  const heights = await read();
  expect(heights.length).toBeGreaterThan(1);
  // 안내가 많은 도적(빨강) 계정과 안내가 없는 계정은 높이가 다를 수 있다 = 계정 사이를 억지로 맞추지 않는다
  expect(new Set(heights.map(h => h[0])).size).toBeGreaterThan(1);
});

test('전체 현황: 접속 시급 순으로 바꾸면 가득 찬 캐릭터가 먼저 온다', async ({ page }) => {
  await page.goto('/');
  await page.getByRole('button', { name: '접속 시급 순' }).click();
  await expect(page.getByRole('button', { name: '접속 시급 순' })).toHaveAttribute('aria-pressed', 'true');
  await expect(page.locator('section.acct').first().locator('.card.char').first()).toHaveClass(/tone-red/);
  await page.getByRole('button', { name: '전투력순' }).click();   // 되돌려 둔다
});

test('멤버십: 상단에 남은 시간이 보이고, 3일 이내면 붉게, 등록·해제할 수 있다', async ({ page }) => {
  await page.goto('/overview');
  const chip = page.locator('.mem-chip');
  await expect(chip).toContainText('멤버십 미등록');
  await chip.click();
  const dlg = page.getByRole('dialog', { name: '멤버십 남은 일수 등록' });
  await expect(dlg).toContainText('캐시샵');                    // 입력할 곳을 안내한다
  await expect(dlg.getByLabel('남은 시간')).toHaveCount(0);   // 남은 일수만 입력한다
  await expect(dlg).toContainText('새벽 6시');
  await dlg.getByLabel('남은 일수').fill('27');
  await dlg.getByRole('button', { name: '저장' }).click();
  await expect(chip).toContainText(/멤버십 2[78]일 \d+시간/);       // (오늘 + 27일) 다음 새벽 6시까지: 시각에 따라 27~28일 (2026-11-08에 하루 늘렸다)
  await expect(chip).not.toHaveClass(/urgent/);
  await chip.click();
  await page.getByRole('dialog').getByLabel('남은 일수').fill('1');
  await page.getByRole('dialog').getByRole('button', { name: '저장' }).click();
  await expect(chip).toHaveClass(/urgent/);                     // 2일 이내 = 붉은 경고 (1일 입력 → 1일 N시간)
  await chip.click();
  await page.getByRole('dialog').getByRole('button', { name: '등록 해제' }).click();
  await expect(chip).toContainText('멤버십 미등록');
});

test('계정 편집: 캐릭터를 따로 빼면 계정이 나뉜다', async ({ page }) => {
  await page.goto('/');
  await page.getByRole('button', { name: '계정 편집' }).click();
  const count = await page.locator('section.acct').count();
  expect(count).toBe(2);
  // 아이라(격투가) 소속을 직접 새 계정으로 뺐다가 되돌린다
  const me = page.getByLabel('아이라 소속 계정');
  const original = await me.inputValue();
  await me.selectOption('new');
  await page.getByRole('dialog').getByRole('button', { name: '닫기', exact: true }).click();
  await expect(page.locator('section.acct')).toHaveCount(3);
  await page.getByRole('button', { name: '계정 편집' }).click();
  await page.getByLabel('아이라 소속 계정').selectOption(original.startsWith('solo:') ? 'new' : original);
  await page.getByRole('dialog').getByRole('button', { name: '닫기', exact: true }).click();
  await expect(page.locator('section.acct')).toHaveCount(2);
});

test('직업 이미지: 내려받아 둔 직업은 상반신 이미지로, 없는 직업은 SVG 아이콘으로 보인다 (v1.5)', async ({ page }) => {
  await page.goto('/nearby');
  await expect(page.locator('.pl-row').first()).toBeVisible();
  // 격투가는 이미지가 있다 (높이에 맞춘 상반신, 2026-10-24)
  const rogue = page.locator('.pl-row', { hasText: '격투가' }).locator('.pl-job');
  await expect(rogue.locator('.jobimg')).toHaveCount(1);
  await expect(rogue.locator('.jobimg')).toHaveCSS('background-image', /\/api\/class-image\/thief_3/);
  await expect(rogue.locator('.jobimg')).toHaveCSS('background-size', 'auto 100%');
  // 대검전사는 이미지를 아직 못 받아 SVG 아이콘이다
  const warrior = page.locator('.pl-row', { hasText: '대검전사' }).locator('.pl-job');
  await expect(warrior.locator('svg.ic')).toHaveCount(1);
  await expect(warrior.locator('.jobimg')).toHaveCount(0);
});

test('빠른 실행·폰 연결은 좌측 바 아이콘이고 긴급 정지가 가장 아래, 새로고침은 상단 초록 버튼이다 (폰 제외)', async ({ page }) => {
  const w = page.viewportSize()!.width;
  test.skip(w < 600, '폰은 좌측 바가 없어 상단에 둔다');
  const rail = page.locator('nav.rail');
  await expect(rail.getByRole('button', { name: /지금 새로고침/ })).toHaveCount(0);                 // 좌측 바에서는 뺐다
  await expect(page.locator('header.top .top-actions').getByRole('button', { name: /지금 새로고침/ })).toBeVisible();   // 상단 날씨 옆 초록 아이콘 버튼
  await expect(rail.getByRole('button', { name: '빠른 실행' })).toBeVisible();
  await expect(rail.getByRole('button', { name: '폰·태블릿으로 보기' })).toBeVisible();
  await expect(page.locator('header.top .top-actions').getByRole('button')).toHaveCount(1);   // 상단에는 새로고침 하나뿐(나머지는 좌측 바)
  const labels = await rail.locator('button').evaluateAll(bs => bs.map(b => b.getAttribute('aria-label') ?? b.textContent?.trim() ?? ''));
  expect(labels.at(-1)).toBe('긴급 정지');                                    // 가장 아래
  const ys = await rail.locator('button').evaluateAll(bs => bs.map(b => Math.round(b.getBoundingClientRect().bottom)));
  expect(ys.at(-1)).toBe(Math.max(...ys));
});

test('상단 멤버십은 칭호 다음에 오고, 글자는 기본 크기다', async ({ page }) => {
  test.skip(page.viewportSize()!.width < 840, '넓은 화면에서만 확인');
  const name = Number((await page.locator('.who-name .nm').evaluate(e => parseFloat(getComputedStyle(e).fontSize))));
  expect(name).toBeLessThan(50);                                              // 1.5배 확대를 되돌렸다
  const order = await page.locator('.who-name').evaluate(el => [...el.children].map(c => c.className.split(' ')[0]));
  if (order.includes('mem-chip')) expect(order.indexOf('who-title')).toBeLessThan(order.indexOf('mem-chip'));   // 칭호 → 멤버십
  expect(order.indexOf('job')).toBeLessThan(order.indexOf('who-title'));
});

test('이름 편집 입력칸은 "캐릭터명"이라고 부른다', async ({ page }) => {
  await page.goto('/');
  await page.getByRole('button', { name: '캐릭터명 바꾸기' }).click();
  await expect(page.getByPlaceholder('캐릭터명')).toBeVisible();
  await expect(page.locator('body')).not.toContainText('별칭');
});

test('전체 탭: 내 순서로 계정 순서를 직접 정한다', async ({ page }) => {
  await page.goto('/');
  await page.getByRole('group', { name: '정렬' }).getByRole('button', { name: '내 순서' }).click();
  const heads = page.locator('section.acct .acct-h h3');
  const before = await heads.allTextContents();
  expect(before.length).toBeGreaterThanOrEqual(2);
  await page.locator('section.acct').nth(1).getByRole('button', { name: /위로/ }).click();
  await expect.poll(async () => (await heads.allTextContents())[0]).toBe(before[1]);
  await page.reload();                                                         // 서버에 저장되어 유지된다
  await page.getByRole('group', { name: '정렬' }).getByRole('button', { name: '내 순서' }).click();
  await expect.poll(async () => (await heads.allTextContents())[0]).toBe(before[1]);
  await page.locator('section.acct').nth(1).getByRole('button', { name: /위로/ }).click();   // 되돌려 두기
  await expect.poll(async () => (await heads.allTextContents())[0]).toBe(before[0]);
});

test('전체 탭: 카드의 x 아이콘으로 캐릭터를 삭제한다 (예/아니오, 기본 아니오, 접속 중은 x 없음)', async ({ page }, info) => {
  test.skip(info.project.name !== 'pc-1440', '한 번만 지울 수 있어 한 화면에서만 확인');
  await page.goto('/');
  const bard = page.locator('.card.char', { hasText: '음유시인' });
  await expect(bard).toHaveCount(1);
  await expect(page.locator('.card.char.cur .cc-del')).toHaveCount(0);          // 접속 중인 캐릭터는 x가 없다
  await bard.locator('.cc-del').click();
  const dlg = page.getByRole('dialog', { name: '캐릭터 삭제' });
  await expect(dlg.getByRole('button', { name: '아니오' })).toBeFocused();       // 기본값은 아니오
  await page.keyboard.press('Enter');
  await expect(dlg).toHaveCount(0);
  await expect(bard).toHaveCount(1);                                            // 아니오 = 그대로
  await bard.locator('.cc-del').click();
  await dlg.getByRole('button', { name: '예' }).click();
  await expect(page.locator('.card.char', { hasText: '음유시인' })).toHaveCount(0);
});

test('전체 탭: 이름이 길어도 카드의 삭제 x가 보인다', async ({ page }, info) => {
  test.skip(info.project.name !== 'iphone-390' && info.project.name !== 'pc-1440', '좁은 폰과 PC에서 확인');
  await page.goto('/');
  // 가짜 데이터에는 긴 이름이 없어, 화면에서 한 카드의 이름을 아주 길게 바꿔 본다 (서버 값은 건드리지 않는다)
  const card = page.locator('.card.char:not(.cur)').first();
  await card.locator('.cc-nm').evaluate(el => { el.textContent = '아주아주아주긴캐릭터이름이라서한줄에다들어가지않는이름'; });
  const del = card.locator('.cc-del');
  await expect(del).toBeVisible();
  const box = await del.boundingBox();
  const cardBox = await card.boundingBox();
  expect(box!.x + box!.width).toBeLessThanOrEqual(cardBox!.x + cardBox!.width);   // 카드 안에 들어 있다
  expect(box!.width).toBeGreaterThan(0);
});

test('계정 편집: 캐릭터를 삭제할 수 있다 (접속 중은 삭제 버튼 없음, 기본은 취소)', async ({ page, request }, info) => {
  test.skip(info.project.name !== 'pc-1440', '한 번만 지울 수 있어 한 화면에서만 확인');
  // 지울 캐릭터: 시험 데이터에 따로 둔 화염술사 (다른 시험이 쓰지 않는다)
  await page.goto('/');
  await page.getByRole('button', { name: '계정 편집' }).click();
  const dlg = page.getByRole('dialog', { name: '계정 편집' });
  await expect(dlg).toBeVisible();
  const rows = dlg.locator('.assign-row');
  const cur = rows.filter({ hasText: '격투가' }).first();
  await expect(cur.getByRole('button', { name: /삭제$/ })).toHaveCount(0);   // 접속 중인 캐릭터는 지울 수 없다
  const target = rows.filter({ hasText: '화염술사' });
  await expect(target).toHaveCount(1);
  await target.getByRole('button', { name: /삭제$/ }).click();
  await target.getByRole('button', { name: '아니오' }).click();               // 취소하면 그대로
  await expect(rows.filter({ hasText: '화염술사' })).toHaveCount(1);
  await target.getByRole('button', { name: /삭제$/ }).click();
  await target.getByRole('button', { name: '예, 삭제' }).click();
  await expect(rows.filter({ hasText: '화염술사' })).toHaveCount(0);
  await page.keyboard.press('Escape');
  await expect(page.locator('.card.char', { hasText: '화염술사' })).toHaveCount(0);
});

test('전체 탭: 서버가 여러 곳인 계정은 헤더에 서버를 함께 보여 준다', async ({ page }) => {
  await page.goto('/');
  const first = page.locator('section.acct').first();                    // 아이라(격투가) + 바람(도적·마법사)
  await expect(first.locator('.acct-meta')).toContainText(/서버 .*아이라.*바람|서버 .*바람.*아이라/);
  await expect(page.locator('section.acct').nth(1).locator('.acct-meta')).not.toContainText('서버');   // 한 서버만
});

test('새로고침은 누른 뒤 3초 동안 눌리지 않는다', async ({ page }) => {
  const btn = page.locator('header.top').getByRole('button', { name: /지금 새로고침/ });
  await btn.click();
  await expect(btn).toBeDisabled();
  await expect(btn).toBeEnabled({ timeout: 5000 });
});

test('전체 탭 카드의 자동 판정 칩은 세 줄(숙제 / 레이드 / 어비스)로 잘리지 않고 보인다', async ({ page }) => {
  await page.goto('/characters');
  const rows = page.locator('.cc-hw-rows').first();
  await expect(rows).toBeVisible();
  const lines = rows.locator('.cc-hw');
  expect(await lines.count()).toBeLessThanOrEqual(3);
  for (const line of await lines.all()) {
    const clipped = await line.evaluate(el => el.scrollWidth > el.clientWidth + 1);
    expect(clipped).toBe(false);   // nowrap + overflow hidden이라 넘치면 칩이 잘린다
  }
});

test('서버 랭킹: 캐릭터 이름 옆에 딱지가 하나 붙고, 개요 탭에 4종 순위와 등급 점이 보인다 (v0.3)', async ({ page, request }) => {
  await seedRanking(request);
  // 전투력 523위 = 핑크. 상단 점수 칩과 전체 탭 카드의 "전투력" 옆에 뱃지만 달린다
  await page.goto('/characters');
  const badge = page.getByRole('img', { name: '예상 딱지 핑크 2' }).filter({ visible: true });   // 전투력 523·종합 612가 핑크(1000위 이내), 생활력·매력은 보라 → 핑크 Ⅱ
  await expect(badge.first()).toBeVisible();
  await expect(page.locator('.card.char .rank-badge.pink').first()).toBeVisible();

  for (const path of ['/overview']) {
    await page.goto(path);
    const panel = page.locator('.rank-panel');
    await expect(panel).toBeVisible();
    await expect(panel.getByText('612위')).toBeVisible();     // 종합
    await expect(panel.getByText('523위')).toBeVisible();     // 전투력
    await expect(panel.getByText('2,400위')).toBeVisible();   // 생활력
    await expect(panel.getByText('8,800위')).toBeVisible();   // 매력
    await expect(panel.locator('.rank-badge.pink')).toHaveCount(1);   // 딱지는 캐릭터당 하나: 핑크 Ⅱ
    await expect(panel.locator('.rank-badge')).toHaveText('Ⅱ');
    await expect(panel.locator('.rk-n.t-pink')).toHaveCount(2);        // 전투력 523위·종합 612위: 숫자 자체가 핑크
    await expect(panel.locator('.rk-n.t-purple')).toHaveCount(2);      // 생활력 2,400위·매력 8,800위: 숫자 자체가 보라
    await expect(panel.getByText('오래됨')).toHaveCount(0);   // 오래됨 표시는 없다
    await expect(panel.getByText(/종합 = 전투력 \+ 생활력 \+ 매력/)).toBeVisible();
  }
});

test('스탯 탭: 계정의 캐릭터 표에 점수·서버 순위·추천이 한 줄로 보인다 (2026-10-23)', async ({ page, request }) => {
  await seedRanking(request);
  await page.goto('/stats');
  const table = page.locator('.st-table');
  await expect(table).toBeVisible();
  const row = table.locator('.st-row.current');
  await expect(row).toContainText('접속 중');
  await expect(row).toContainText('523위');      // 전투력 서버 순위
  await expect(row).toContainText('2,400위');    // 생활력
  await expect(row).toContainText('8,800위');    // 매력
  await expect(row).toContainText('612위');      // 종합
  await expect(row).toContainText('어비스');     // 어비스·레이드 추천
  await expect(row.locator('.rank-badge')).toHaveCount(1);   // 딱지는 캐릭터당 하나: 가장 높은 등급 핑크, 핑크에 든 분류 둘(전투력 523·종합 612) → Ⅱ
  await expect(row.locator('.rank-badge.pink')).toHaveText('Ⅱ');
  await expect(row.locator('.rk-n.t-pink')).toHaveCount(2);   // 전투력 523위·종합 612위: 순위 숫자 자체가 핑크
  await expect(row.locator('.rk-n.t-purple')).toHaveCount(2); // 생활력·매력 순위 숫자는 보라
  await expect(row.locator('.st-s b.cs-t-pink')).toHaveCount(2);   // 값도 같은 등급 색: 전투력·종합
  await expect(row.locator('.st-s b.cs-t-purple')).toHaveCount(2); // 생활력·매력
  await expect(page.locator('.st-note')).toContainText('종합 = 전투력 + 생활력 + 매력');
  expect(await page.evaluate(() => document.documentElement.scrollWidth <= document.documentElement.clientWidth + 1)).toBe(true);   // 옆 스크롤 없음
});

test('서버 랭킹: 랭킹 갱신 창에 북마크릿 안내만 있고 직접 입력은 없다', async ({ page, request }) => {
  await seedRanking(request);
  await page.goto('/stats');
  await page.getByRole('button', { name: '랭킹 갱신' }).click();
  const dlg = page.getByRole('dialog', { name: '서버 랭킹 갱신' });
  await expect(dlg).toContainText('버튼을 누를 때만');
  await expect(dlg.getByRole('link', { name: 'MobiMate 순위 북마크릿. 즐겨찾기 막대로 끌어 놓으세요' })).toHaveAttribute('href', /^javascript:/);
  await expect(dlg.getByRole('link', { name: '넥슨 랭킹 페이지 열기' })).toHaveAttribute('href', /mabinogimobile\.nexon\.com\/Ranking/);
  await expect(dlg.getByRole('button', { name: '입력한 순위 저장' })).toHaveCount(0);   // 직접 입력 삭제
  await expect(dlg.getByLabel('전투력')).toHaveCount(0);
});

test.afterEach(async ({ request }, info) => { if (info.title.startsWith('서버 랭킹:')) await clearRanking(request); });

test('전체 탭 카드: 전투력 숫자가 딱지와 같은 순위 등급 색이고 옆에 작게 순위가 있다 (2026-10-24)', async ({ page, request }) => {
  await seedRanking(request);                       // 전투력 523위 = 핑크
  await page.goto('/');
  const card = page.locator('.card.char.cur').first();
  await expect(card.locator('.cc-rk')).toHaveText('523위');
  await expect(card.locator('.cc-rk.t-pink')).toHaveCount(1);
  await expect(card.locator('.cc-main .v.cs-t-pink').first()).toBeVisible();
  await clearRanking(request);
});

test('임무 탭 채집: 카드를 고르면 준비 계획에 쌓이고 목표를 넣으면 창고에서 꺼낼 것과 더 채집할 것이 계산된다 (2026-11-01)', async ({ page }) => {
  await page.goto('/mission');
  const cards = page.locator('.inv-card');
  await expect(cards.first()).toBeVisible();
  await expect(page.getByText('임무 준비 계획')).toBeVisible();
  await cards.first().getByRole('button').click();
  const row = page.locator('.gp-table tbody tr').first();
  await expect(row).toBeVisible();
  const input = row.getByRole('spinbutton');
  await input.fill('500');
  await expect(input).toHaveValue('500');
  await expect(row.locator('.bad-text')).toBeVisible();   // 가방·창고에 없는 만큼은 "더 채집"으로 나온다
  await expect(page.locator('.gp-table')).toBeVisible();
  await page.getByRole('button', { name: '계획 비우기' }).click();
  await expect(page.locator('.gp-table')).toHaveCount(0);
});
