import { describe, expect, it } from 'vitest';
import type { AccountGroup, CharacterCard } from '../api/types';
import { accountColumns, buildCharacterTable, isSharedCurrency } from './currencyTable';

const member = (key: string, over: Partial<CharacterCard> = {}) =>
  ({ key, variant: 1, realm: '아이라', job: key, nickname: null, isCurrent: false, level: 100, ...over }) as CharacterCard;
const account = (id: string, members: CharacterCard[], hasCurrent = false) =>
  ({ id, name: id, hasCurrent, members, shared: [{ name: '데카', label: '데카', sub: null, amount: 1 }, { name: '길드 토큰', label: '길드 토큰', sub: null, amount: 2 }] }) as unknown as AccountGroup;

describe('isSharedCurrency', () => {
  it('계정 공통 재화와 패키지 포인트(시즌 이름 포함)는 공통, 골드·토큰은 아니다', () => {
    for (const n of ['M캐시', 'M캐쉬', '데카', '자동 나침반 배터리', '길드 토큰', '캐시샵 포인트', '환생석', '웨카', '에린의 정수', '패키지 포인트: 그랜드 앙상블']) expect(isSharedCurrency(n)).toBe(true);
    for (const n of ['골드', '하트 토큰', '냥 토큰', '은동전', '클래스 마스터 메달']) expect(isSharedCurrency(n)).toBe(false);
  });
});

describe('buildCharacterTable', () => {
  const accounts = [account('acc-1', [member('힐러', { isCurrent: true }), member('궁수')], true), account('acc-2', [member('도적')])];

  it('계정마다 묶고, 읽은 재화는 모두 0이어도 정해진 순서로 모두 보인다', () => {
    const t = buildCharacterTable(accounts, {
      궁수: { at: '2026-11-30T01:00:00Z', items: { 골드: 5, '하트 토큰': 3, 심해의_화석: 0 } },
      도적: { at: '2026-11-30T02:00:00Z', items: { 골드: 9, '정령의 날개': 7 } },
    }, null);
    expect(t.columns).toEqual(['골드', '정령의 날개', '하트 토큰', '심해의_화석']);   // 심해의_화석은 모두 0이어도 뺀 것이 없다
    expect(t.groups.map(g => g.rows.map(r => r.key))).toEqual([['힐러', '궁수'], ['도적']]);
  });

  it('접속 중인 캐릭터는 지금 읽은 값(공통 재화는 뺌)으로 덮고 시각은 null(실시간)이다', () => {
    const t = buildCharacterTable(accounts, { 힐러: { at: 'old', items: { 골드: 1 } } }, [{ DisplayName: '골드', Amount: 100 }, { DisplayName: '데카', Amount: 9999 }]);
    const row = t.groups[0].rows[0];
    expect(row.amounts).toEqual({ 골드: 100 });
    expect(row.at).toBeNull();
    expect(t.columns).toEqual(['골드']);
  });

  it('저장돼 있던 값이라도 지금은 계정 공통인 재화는 캐릭터 표에서 뺀다', () => {
    const t = buildCharacterTable(accounts, { 궁수: { at: 'x', items: { 골드: 5, '에린의 정수': 37, '자동 나침반 배터리': 720, 데카: 9 } } }, null);
    expect(t.columns).toEqual(['골드']);
    expect(t.groups[0].rows[1].amounts).toEqual({ 골드: 5 });
  });

  it('아직 읽은 적 없는 캐릭터는 빈 값과 undefined 시각이다', () => {
    const t = buildCharacterTable(accounts, {}, null);
    expect(t.groups[1].rows[0]).toMatchObject({ amounts: {}, at: undefined });
    expect(t.columns).toEqual([]);
  });

  it('같은 서버·직업이 둘이면 이름에 #번호를 붙인다', () => {
    const t = buildCharacterTable([account('a', [member('x', { variant: 2 })])], {}, null);
    expect(t.groups[0].rows[0].name).toBe('아이라 · x #2');
  });
});

describe('accountColumns', () => {
  it('계정마다의 공통 재화 이름을 중복 없이 처음 나온 순서로 합친다', () => {
    expect(accountColumns([account('a', []), account('b', [])]).map(c => c.name)).toEqual(['데카', '길드 토큰']);
  });
});
