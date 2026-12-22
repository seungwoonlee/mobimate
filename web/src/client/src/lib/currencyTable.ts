import type { AccountGroup, CharacterCard, Currency } from '../api/types';

/** 서버가 캐릭터별로 마지막에 읽어 둔 재화 (GET /api/currencies/by-character) */
export interface CharWallet { at: string; items: Record<string, number> }
export type CharWallets = Record<string, CharWallet>;

export const BATTERY = '자동 나침반 배터리';

/**
 * 계정 공통 재화 이름: 서버 SharedCurrencies.Order와 같아야 한다(계정 표에 따로 보이므로 캐릭터 표에서는 뺀다).
 * 패키지 포인트는 시즌마다 뒤가 바뀌어 앞부분으로 찾는다. M캐쉬는 옛 표기.
 */
const SHARED = ['M캐시', 'M캐쉬', '데카', BATTERY, '길드 토큰', '캐시샵 포인트', '환생석', '웨카', '에린의 정수'];
export const isSharedCurrency = (name: string): boolean => SHARED.includes(name.trim()) || name.trim().startsWith('패키지 포인트');

/** 캐릭터 표의 열 순서(앞이 먼저). 여기 없는 재화는 뒤에 이름 순으로 붙는다. */
export const CHAR_COLUMN_ORDER = ['골드', '정령의 날개', '냥 토큰', '은동전', '마족 공물', '하트 토큰', '마물 퇴치 증표', '갱신권', '심해의 화석', '심연의 마석'];

export interface WalletRow {
  key: string; name: string; job: string; level: number; isCurrent: boolean;
  /** 마지막으로 읽은 시각 (접속 중이면 null = 실시간, 아직 읽은 적이 없으면 undefined) */
  at: string | null | undefined;
  amounts: Record<string, number>;
}
export interface WalletGroup {
  id: string; name: string; hasCurrent: boolean; rows: WalletRow[];
  /** 계정 창고에 든 재화(재화 이름과 같은 아이템 + "~ 주머니"×5)와 읽은 시각 */
  storage: Record<string, number>; storageAt: string | undefined;
}
export interface CharacterTable { columns: string[]; groups: WalletGroup[] }

const nameOf = (c: Pick<CharacterCard, 'nickname' | 'realm' | 'job' | 'variant'>) =>
  c.nickname ?? `${c.realm} · ${c.job}${c.variant > 1 ? ` #${c.variant}` : ''}`;

/**
 * 캐릭터별 재화 표를 만든다. 계정마다 묶고, 접속 중인 캐릭터는 지금 읽은 값(live)으로 덮는다.
 * 행(재화)은 한 번이라도 읽은 재화를 모두 보인다(모두 0이어도 뺀 것 없이). 아직 읽은 적 없는 캐릭터는 amounts가 비어 있다.
 */
export function buildCharacterTable(accounts: AccountGroup[], wallets: CharWallets, live: Currency[] | null | undefined, storage: CharWallets = {}): CharacterTable {
  const seen = new Set<string>();
  const groups: WalletGroup[] = accounts.map(a => ({
    id: a.id, name: a.name, hasCurrent: a.hasCurrent,
    storage: Object.fromEntries(Object.entries(storage[a.id]?.items ?? {}).filter(([n]) => !isSharedCurrency(n))), storageAt: storage[a.id]?.at,
    rows: a.members.map(m => {
      const w = wallets[m.key];
      // 저장된 값에 나중에 계정 공통으로 분류된 재화(예: 에린의 정수)가 남아 있어도 캐릭터 표에는 넣지 않는다
      const amounts: Record<string, number> = Object.fromEntries(Object.entries(w?.items ?? {}).filter(([n]) => !isSharedCurrency(n)));
      if (m.isCurrent && live) for (const c of live) if (!isSharedCurrency(c.DisplayName)) amounts[c.DisplayName] = c.Amount;
      for (const n of Object.keys(amounts)) seen.add(n);
      return { key: m.key, name: nameOf(m), job: m.job, level: m.level, isCurrent: m.isCurrent, at: m.isCurrent ? null : w?.at, amounts };
    }),
  })).filter(g => g.rows.length > 0);

  for (const g of groups) for (const n of Object.keys(g.storage)) seen.add(n);
  const rank = (n: string) => { const i = CHAR_COLUMN_ORDER.indexOf(n); return i < 0 ? CHAR_COLUMN_ORDER.length : i; };
  const byOrder = (a: string, b: string) => rank(a) - rank(b) || a.localeCompare(b, 'ko');
  return { columns: [...seen].sort(byOrder), groups };
}

/** 계정 표의 열: 계정마다 우선순위 순으로 오는 공통 재화 이름을 처음 나온 순서대로 합친다 */
export function accountColumns(accounts: AccountGroup[]): { name: string; label: string }[] {
  const out: { name: string; label: string }[] = [];
  for (const a of accounts) for (const s of a.shared) if (!out.some(o => o.name === s.name)) out.push({ name: s.name, label: s.label });
  return out;
}
