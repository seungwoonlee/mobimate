import { entryShort, leftUnit, nextStep, prevStep, STEP_GOALS, stepOf, TABLE_ONLY_IDS } from './homeworkSteps';
import { cellsOf, tally } from '../features/homework';

describe('숙제 수동 횟수 순환', () => {
  it('0 → 1 → 2 → 3(완료) → 0으로 돈다', () => {
    const seq = [0];
    for (let i = 0; i < 4; i++) seq.push(nextStep(seq[i], 3));
    expect(seq).toEqual([0, 1, 2, 3, 0]);
  });
  it('뱅가드는 주 1회라 횟수 칸이 아니다', () => expect(STEP_GOALS.weekly_vanguard_breach).toBeUndefined());
  it('은동전·마족 공물은 남은 개수, 나머지는 남은 횟수', () => expect([leftUnit('daily_silver_coin'), leftUnit('daily_deep_dungeon'), leftUnit('weekly_vanguard_breach')]).toEqual(['개', '개', '회']));
  it('현재 횟수: 완료면 목표, 남은 횟수가 있으면 목표에서 뺀 값, 모르면 0', () => {
    expect(stepOf(3, true, null)).toBe(3);
    expect(stepOf(3, false, 2)).toBe(1);
    expect(stepOf(3, false, 3)).toBe(0);
    expect(stepOf(3, false, null)).toBe(0);
    expect(stepOf(3, false, 9)).toBe(0);   // 이상한 값은 0 아래로 내려가지 않는다
  });
});

describe('단계 카운터와 뒤로 가기', () => {
  it('기본 목표: 소환의 결계는 7단계, 검은 구멍은 8회다(시즌3)', () => {
    expect(STEP_GOALS.weekly_barrier_1_7).toBe(7);
    expect(STEP_GOALS.weekly_black_hole_1_7).toBe(8);
    expect(TABLE_ONLY_IDS.has('weekly_barrier_1_7')).toBe(true);
    expect(TABLE_ONLY_IDS.has('weekly_vanguard_breach')).toBe(false);   // 뱅가드는 전체 탭 카드 칩에도 보인다
  });
  it('한 단계 뒤로는 0 아래로 내려가지 않는다', () => {
    expect(prevStep(3)).toBe(2);
    expect(prevStep(0)).toBe(0);
  });
  it('7단계는 7번 눌러야 완료이고 한 번 더 누르면 0', () => {
    let s = 0;
    for (let i = 0; i < 7; i++) s = nextStep(s, 7);
    expect(s).toBe(7);
    expect(nextStep(s, 7)).toBe(0);
  });
});

describe('입장 전투력 미달 비활성화', () => {
  const rec = [{ id: 'scars', name: '적월의 스카스', status: 'locked' as const, tier: null, maxEntry: null, entry: 104500, entryLevel: 0 }, { id: 'cavrak', name: '카브락', status: 'near' as const, tier: '입문', maxEntry: '입문', entry: 65000 }];
  it('입장 전투력에 못 미치면 필요한 전투력을 돌려준다', () => {
    expect(entryShort({ combat: 100000, recommend: rec }, 'raid_scars')).toBe('입장 전투력 104,500 필요 (현재 100,000)');
    expect(entryShort({ combat: 104500, recommend: rec }, 'raid_scars')).toBeNull();
    expect(entryShort({ combat: 100000, recommend: rec }, 'raid_cavrak')).toBeNull();
  });
  it('입장 레벨에 못 미쳐도 비활성화한다', () => {
    const ws = [{ id: 'airel', name: '에이렐', status: 'locked' as const, tier: null, maxEntry: null, entry: 27000, entryLevel: 65 }];
    expect(entryShort({ combat: 50000, level: 60, recommend: ws }, 'raid_airel')).toBe('입장 레벨 65 필요 (현재 60)');
    expect(entryShort({ combat: 50000, level: 65, recommend: ws }, 'raid_airel')).toBeNull();
  });
  it('전투력을 모르거나 전투력과 무관한 숙제는 건드리지 않는다', () => {
    expect(entryShort({ combat: 0, recommend: rec }, 'raid_scars')).toBeNull();
    expect(entryShort({ combat: 1, recommend: rec }, 'weekly_guild_regular')).toBeNull();
  });
});

describe('게임의 잠금 안내가 입장 불가 이유가 된다', () => {
  const card = (locked: string | null) => ({ combat: 999999, level: 100, recommend: [], homework: [{ id: 'abyss_phantom_anchor', title: '광기', period: 'weekly' as const, state: 'unknown' as const, evidence: null, remaining: null, locked }] });
  it('잠금 안내가 있으면 전투력과 상관없이 그 문구를 보인다', () => {
    expect(entryShort(card('85레벨에 사용할 수 있습니다.'), 'abyss_phantom_anchor')).toBe('85레벨에 사용할 수 있습니다.');
  });
  it('잠금 안내가 없으면 기존 전투력 기준으로 간다', () => {
    expect(entryShort(card(null), 'abyss_phantom_anchor')).toBeNull();
  });
});

describe('cellsOf 단계 칸', () => {
  const cell = (remaining: number | null, state: 'todo' | 'done' | 'unknown', goal?: number) =>
    cellsOf({ homework: [{ id: 'weekly_black_hole_1_7', state, remaining, goal } as never], fieldBoss: { state: 'unknown' } as never })
      .find(x => x.key === 'weekly_black_hole_1_7')!;
  it('남은 1회(7/8)도 7단계로 보인다 (2026-11-30: 0으로 떨어지던 버그)', () => {
    expect(cell(1, 'todo').step).toBe(7);
    expect(cell(2, 'todo').step).toBe(6);
    expect(cell(null, 'done').step).toBe(8);
    expect(cell(null, 'unknown').step).toBe(0);
  });
  it('검은 구멍은 오늘 완료/오늘 가능/이번 주 가능으로 보이고, 누르면 오늘 완료 횟수가 돈다', () => {
    const c = cellsOf({ homework: [{ id: 'weekly_black_hole_1_7', state: 'todo', remaining: 4, goal: 8, entries: { doneToday: 2, today: 6, week: 14 } } as never], fieldBoss: { state: 'unknown' } as never })
      .find(x => x.key === 'weekly_black_hole_1_7')!;
    expect([c.step, c.steps, c.stepText]).toEqual([2, 6, '2/6/14']);
  });
  it('서버가 게임 최대 횟수(goal)를 주면 그 값을 목표로 쓴다', () => {
    const c = cell(4, 'todo', 10);
    expect(c.steps).toBe(10);
    expect(c.step).toBe(6);
    expect(cell(null, 'done', 10).step).toBe(10);
  });
});

describe('완료 확인 중 (접속 직후 3분)', () => {
  it('숙제 칸과 필드 보스 칸에 확인 중이 전달된다', () => {
    const cells = cellsOf({ homework: [{ id: 'daily_day_dungeon', state: 'unknown', checking: true } as never], fieldBoss: { state: 'unknown', checking: true } as never });
    expect(cells.filter(c => c.checking).map(c => c.key)).toEqual(['daily_day_dungeon', 'field_boss']);
  });
});

describe('어비스 할당량 (여섯 곳 중 3곳)', () => {
  const S3 = ['abyss_abandoned_temple', 'abyss_phantom_anchor', 'abyss_crimson_cradle'];
  const count = (homework: object[]) => tally(cellsOf({ homework: homework as never[], fieldBoss: { state: 'unknown' } as never }));
  it('어비스는 6칸이어도 3건으로 센다', () => {
    const none = count([]);
    expect(count([{ id: S3[0], state: 'done' }])).toEqual({ done: none.done + 1, total: none.total });
    expect(count([...S3, 'abyss_madness_cave'].map(id => ({ id, state: 'done' })))).toEqual({ done: none.done + 3, total: none.total });
  });
  it('적정 스펙 미달로 시즌3이 잠겨도 시즌2 3건이 남는다', () => {
    expect(count(S3.map(id => ({ id, state: 'unknown', locked: '적정 전투력 93,000 필요' })))).toEqual(count([]));
  });
});
