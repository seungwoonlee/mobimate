import { describe, expect, it } from 'vitest';
import type { HomeworkAuto, HomeworkCard } from '../api/types';
import { withFieldBossChip, splitHwRows } from './characters';
import { checklistRows } from './overview';
import { BOSSES } from './homework';
import catalogText from '../../../MobiMate.Core/Homework/homework_catalog.json?raw';

const card = (id: string, status: HomeworkCard['status'], pool: string | null = null, extra: Partial<HomeworkCard> = {}): HomeworkCard => ({
  id, category: pool ? 'fieldBoss' : 'raid', categoryTitle: pool ? '필드 보스' : '레이드', period: 'weekly', share: 'character', mode: 'manual',
  title: id, subtitle: '', icon: '', count: 0, goal: 1, status, evidence: null, pool, reward: null, needsMeasurement: null, suggestion: null,
  isDone: status === 'autoDone' || status === 'manualDone' || status === 'poolDone', remaining: null, ...extra,
});

describe('필드 보스 택1 (2026-10-22)', () => {
  it('보스 고르기 창에는 카탈로그의 필드 보스가 모두 있다', () => {
    const items = (JSON.parse(catalogText) as { items: { id: string; title: string; pool?: string }[] }).items;
    expect(BOSSES).toEqual(items.filter(i => i.pool === 'field_boss_weekly').map(({ id, title }) => ({ id, title })));
  });
  it('체크 목록은 모든 보스를 한 줄로 묶고 넘긴 보스 이름을 보여 준다', () => {
    const rows = checklistRows([card('raid_a', 'pending'), card('크라마', 'autoDone', 'p'), card('페리', 'poolDone', 'p'), card('토르모그', 'poolDone', 'p')]);
    expect(rows.map(r => r.title)).toEqual(['raid_a', '필드 보스 (택1)']);
    expect(rows[1]).toMatchObject({ done: true, right: '크라마' });
  });
  it('카운터로만 확인돼 보스를 모르면 완료지만 이름은 비운다', () => {
    const rows = checklistRows([card('페리', 'poolDone', 'p'), card('크라마', 'poolDone', 'p')]);
    expect(rows).toHaveLength(1);
    expect(rows[0]).toMatchObject({ done: true, right: '끝 · 다른 곳에서 함' });
  });
  it('미완료에 한 보스와 싸우는 중이면 진행 중', () => {
    const rows = checklistRows([card('페리', 'pending', 'p'), card('크라마', 'inProgress', 'p')]);
    expect(rows[0]).toMatchObject({ done: false, cls: 'doing', right: '진행 중' });
  });
  it('레이드 묶음 머리줄은 첫 레이드 카드 앞에 생기고, 미확인이 있으면 안내가 붙는다', () => {
    const asOfUtc = '2026-12-19T06:07:00Z';
    const hm = new Date(asOfUtc);
    const at = `${String(hm.getHours()).padStart(2, '0')}:${String(hm.getMinutes()).padStart(2, '0')}`;
    const g = (unconfirmed: number) => [{ group: 'raid', title: '레이드', cleared: 2, max: 4, unconfirmed, asOfUtc }];
    const cards = [card('raid_a', 'pending'), card('raid_b', 'pending', null, { maybe: true })];
    const rows = checklistRows(cards, g(1));
    expect(rows.map(r => r.key)).toEqual(['group:raid', 'raid_a', 'raid_b']);
    expect(rows[0]).toMatchObject({ title: `레이드 2/4 · ${at} 기준`, cls: 'head', right: '', note: '1개는 다른 곳에서 깸, 어느 것인지 눌러 주세요' });
    expect(checklistRows(cards, g(0))[0].note).toBeUndefined();
    expect(rows[2]).toMatchObject({ cls: 'guess', right: '?' });
    expect(checklistRows(cards).map(r => r.key)).toEqual(['raid_a', 'raid_b']);
  });
  it('캐릭터 카드는 개별 보스 칩 대신 "필드보스" 칩 하나', () => {
    const hw: HomeworkAuto[] = [
      { id: 'abyss_phantom_anchor', title: '광기', period: 'weekly', state: 'todo', evidence: null, remaining: null, category: 'abyss' },
      { id: 'fieldboss_angrbahan', title: '앙그르바한', period: 'weekly', state: 'todo', evidence: null, remaining: null, category: 'fieldBoss' },
    ];
    const list = withFieldBossChip(hw, { state: 'done', item: null });
    expect(list.map(h => h.title)).toEqual(['광기', '필드보스']);
    expect(list[1].state).toBe('done');
    expect(splitHwRows(list)[2].map(h => h.title)).toEqual(['광기', '필드보스']);
  });
  it('접속 직후 확인하는 동안은 남은 횟수 대신 "완료 확인 중"을 보여 준다', () => {
    const rows = checklistRows([card('a', 'pending', null, { checking: true, remaining: 2 }), card('크라마', 'pending', 'p', { checking: true })]);
    expect(rows.map(r => [r.done, r.right])).toEqual([[false, '완료 확인 중'], [false, '완료 확인 중']]);
  });
});
