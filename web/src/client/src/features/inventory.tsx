import { useDeferredValue, useMemo, useState } from 'react';
import { useCharacters, useCharacterWallets, useCurrencies, useHeader, useInventory, useNearby } from '../api/queries';
import type { InvItem, MissingPlayer, NearPlayer, RudeMark } from '../api/types';
import { Delta, Dialog, ErrorCard, Fresh, Gauge, Icon, JobIcon, LevelState, Pill, Skeleton } from '../components/ui';
import { addRude, removeRude, setAutoHistory, setFavorite, updateRude } from '../lib/actions';
import { accountColumns, BATTERY, buildCharacterTable } from '../lib/currencyTable';
import { ago, fmt, plain } from '../lib/format';
import { useRouter } from '../state/router';
import { batteryLevel } from './characters';
import { missionInfo } from './missionData';
import { StockView } from './stock';
import { AutoBadge, autoStyle, jobLabel, MissingLine, REL_TAG, REL_TEXT, RudeBadge } from './players';

export const LOC_SHORT: Record<string, string> = { bag: '가방', account: '계정', character: '캐릭터' };
export const LOC_KEYS = ['bag', 'account', 'character'] as const;
/** 같은 이름의 아이템을 한 카드로 합친 것. 위치별 개수와 총합을 가진다. */
export interface InvGroup { name: string; category: string; favorite: boolean; locked: boolean; sessionDelta: number; total: number; by: Record<string, number> }
export const SORTS: [string, string][] = [['count', '개수 많은 순'], ['countAsc', '개수 적은 순'], ['name', '이름순'], ['category', '카테고리순'], ['delta', '이번 접속 늘어난 순'], ['deltaAsc', '이번 접속 줄어든 순']];
/** 위치 구분. 무게가 걸리는 곳은 가방이라 가방이 기본이다. */
const DIET_SEGS: [string, string][] = [['bag', '가방'], ['all', '전체'], ['fav', '★ 다이어트 대상'], ['account', '계정 창고'], ['character', '캐릭터 창고']];

/**
 * 가방 탭 = 다이어트 보기 (2026-10-24: 임무용 아이템은 임무 탭으로 옮겼다).
 * 별(즐겨찾기)을 누른 것이 "다이어트 대상"이라 맨 위에 모인다. 게임은 아이템별 무게를 주지 않아(가방 전체 무게만 준다) 개수 순이 기본이다.
 */
/** 가방 탭: 기본은 계정 전체 재료 현황, "다이어트"는 지금 캐릭터의 가방 정리 보기 */
export function InventoryView() {
  const v = useRouter(s => s.loc.params.get('v'));
  const setParam = useRouter(s => s.setParam);
  const diet = v === 'diet';
  return (
    <>
      <div className="view-head">
        <h2>{diet ? '가방 다이어트' : '재료 현황'}</h2>
        <div className="seg" role="group" aria-label="가방 보기">
          <button type="button" aria-pressed={!diet} onClick={() => setParam('v', null)}>계정 재료 현황</button>
          <button type="button" aria-pressed={diet} onClick={() => setParam('v', 'diet')}>가방 다이어트</button>
        </div>
      </div>
      {diet ? <DietView /> : <StockView />}
    </>
  );
}

function DietView() {
  const q = useInventory();
  const params = useRouter(s => s.loc.params);
  const setParam = useRouter(s => s.setParam);
  const rawLoc = params.get('loc');
  const loc = DIET_SEGS.some(([k]) => k === rawLoc) ? rawLoc! : 'bag';
  const [text, setText] = useState(params.get('q') ?? '');
  const search = useDeferredValue(text.trim());   // 입력 중 화면이 버벅이지 않게 (디바운스 대신)
  const rawSort = params.get('sort');
  const sort = SORTS.some(([k]) => k === rawSort) ? rawSort! : 'count';

  const rows = useMemo(() => {
    const items = q.data?.data.items ?? [];
    let r = groupItems(LOC_KEYS.includes(loc as never) ? items.filter(x => x.location === loc) : items);
    if (loc === 'fav') r = r.filter(x => x.favorite);
    r = r.sort(SORT_FN[sort] ?? SORT_FN.count);
    if (search) r = r.filter(x => plain(x.name).includes(search) || x.category.includes(search));
    return r;
  }, [q.data, loc, search, sort]);

  if (q.isPending) return <Skeleton lines={6} />;
  if (q.isError && !q.data) return <ErrorCard error={q.error} onRetry={() => q.refetch()} />;
  const w = q.data.data.weight;

  // 다이어트 대상(별)을 먼저 모아 보이고, 나머지는 그 아래에 둔다.
  const targets = loc === 'fav' ? [] : rows.filter(r => r.favorite);
  const others = loc === 'fav' ? rows : rows.filter(r => !r.favorite);
  return (
    <>
      <div className="view-head">
        <span className="sub num">{w && <>{w.current.toFixed(1)} / {fmt(w.max)} · <LevelState level={w.level} /> {w.pct.toFixed(1)}% · </>}<Fresh at={q.dataUpdatedAt} /></span>
      </div>
      {w && <Gauge pct={w.pct} level={w.level} label="가방 무게" />}
      <div className="toolbar">
        <div className="seg" role="group" aria-label="보관 위치">
          {DIET_SEGS.map(([k, l]) => (
            <button key={k} type="button" aria-pressed={loc === k} onClick={() => setParam('loc', k === 'bag' ? null : k)}>{l}</button>
          ))}
        </div>
        <label className="search">
          <Icon name="search" />
          <input type="search" placeholder="이름·카테고리 검색" value={text} aria-label="아이템 검색"
            onChange={e => { setText(e.target.value); setParam('q', e.target.value || null); }} />
        </label>
        <label className="inv-sort">정렬
          <select value={sort} aria-label="정렬 순서" onChange={e => setParam('sort', e.target.value === 'count' ? null : e.target.value)}>
            {SORTS.map(([k, l]) => <option key={k} value={k}>{l}</option>)}
          </select>
        </label>
      </div>
      <p className="muted small m0">게임이 아이템별 무게를 알려 주지 않아 <b>개수 순</b>으로 보여 줍니다. 버릴·팔 아이템은 별을 눌러 <b>다이어트 대상</b>으로 표시하면 맨 위에 모입니다.</p>
      {rows.length === 0 ? <div className="card muted">{loc === 'fav' ? '다이어트 대상이 없습니다. 아이템 옆 별을 눌러 추가하세요.' : '조건에 맞는 아이템이 없습니다.'}</div> : (
        <>
          {targets.length > 0 && (
            <>
              <h3 className="group-h">다이어트 대상 <span className="num muted small">({fmt(targets.length)}종)</span></h3>
              <ItemList rows={targets} diet />
            </>
          )}
          {others.length > 0 && (
            <>
              {targets.length > 0 && <h3 className="group-h">그 외 <span className="num muted small">({fmt(others.length)}종)</span></h3>}
              <ItemList rows={others} diet />
            </>
          )}
        </>
      )}
      <p className="faint small m0">{fmt(rows.length)}종 표시</p>
    </>
  );
}


/** 아이템 목록(작은 카드 격자). 카드 하나가 이름이 같은 아이템 전체이고, 위치별 개수와 총합을 보인다. 0개 카드는 흐리게. */
export function ItemList({ rows, diet = false, tall = false, picked, onPick }: { rows: InvGroup[]; diet?: boolean; tall?: boolean; /** 고른 카드(이름) */ picked?: ReadonlySet<string>; /** 주어지면 카드를 눌러 고를 수 있다 */ onPick?: (name: string) => void }) {
  return (
    <div className={`inv-grid ${tall ? 'tall' : ''}`} role="list">
      {rows.map(r => {
        const parts = LOC_KEYS.filter(k => (r.by[k] ?? 0) > 0);
        const info = missionInfo(r.name);
        const detail = parts.map(k => `${LOC_SHORT[k]} ${fmt(r.by[k])}`).join(', ');
        const body = (
          <>
            <div className="t">
              {diet && <button type="button" className="star" aria-pressed={r.favorite} aria-label={`${plain(r.name)} 다이어트 대상`} title={r.favorite ? '다이어트 대상 해제' : '다이어트 대상으로 표시'}
                onClick={() => void setFavorite('items', r.name, !r.favorite)}>{r.favorite ? '★' : '☆'}</button>}
              {r.locked && <Icon name="lock" label="잠금" />}<span>{plain(r.name)}</span>
              {diet && info && <span className="mis-tag" title="임무에 쓰는 아이템">임무</span>}
            </div>
            <div className="tot">
              <span className="num strong">{fmt(r.total)}</span>
              {r.sessionDelta !== 0 && <Pill tone={r.sessionDelta > 0 ? 'warn' : 'danger'} title={`이번 접속에 ${r.sessionDelta > 0 ? '늘어난' : '줄어든'} 개수`}>{r.sessionDelta > 0 ? '+' : '−'}{fmt(Math.abs(r.sessionDelta))}</Pill>}
              {!tall && <span className="by">{parts.length === 0 ? '없음' : parts.map(k => `${LOC_SHORT[k]} ${fmt(r.by[k])}`).join(' · ')}</span>}
            </div>
            {tall && <div className="by">{parts.length === 0 ? '없음' : parts.map(k => `${LOC_SHORT[k]} ${fmt(r.by[k])}`).join(' · ')}</div>}
          </>
        );
        return (
          <div className={`inv-card ${r.favorite && diet ? 'fav' : ''} ${r.total === 0 ? 'zero' : ''} ${picked?.has(r.name) ? 'sel' : ''}`} role="listitem" key={r.name}
            title={`${plain(r.name)} · ${info ? `${info.town} ${info.kind}` : r.category} · 총 ${fmt(r.total)}개${detail ? ` (${detail})` : ''}`}>
            {onPick
              ? <button type="button" className="inv-pick" aria-pressed={picked?.has(r.name) ?? false} onClick={() => onPick(r.name)}>{body}</button>
              : body}
          </div>
        );
      })}
    </div>
  );
}

export const byName = (a: InvGroup, b: InvGroup) => plain(a.name).localeCompare(plain(b.name), 'ko');
export const SORT_FN: Record<string, (a: InvGroup, b: InvGroup) => number> = {
  table: () => 0,   // 안정 정렬이라 넘겨 받은 순서(마을 목록 순)가 그대로 남는다
  count: (a, b) => b.total - a.total || byName(a, b),
  countAsc: (a, b) => a.total - b.total || byName(a, b),
  name: byName,
  category: (a, b) => a.category.localeCompare(b.category, 'ko') || byName(a, b),
  deltaAsc: (a, b) => a.sessionDelta - b.sessionDelta || a.total - b.total || byName(a, b),
  delta: (a, b) => b.sessionDelta - a.sessionDelta || b.total - a.total || byName(a, b),
};

/** 이름이 같은 아이템(여러 칸·여러 위치)을 한 카드로 합친다. 잠금은 하나라도 잠겼으면 잠금, 즐겨찾기도 하나라도 있으면 즐겨찾기로 본다. */
export function groupItems(items: InvItem[]): InvGroup[] {
  const m = new Map<string, InvGroup>();
  const perLoc = new Map<string, Record<string, number>>();
  for (const i of items) {
    const k = plain(i.name).trim();
    const e = m.get(k);
    if (e) {
      e.total += i.count; e.by[i.location] = (e.by[i.location] ?? 0) + i.count;
      e.locked ||= i.locked; e.favorite ||= i.favorite;
      if (!e.category) e.category = i.category;
    } else m.set(k, { name: i.name, category: i.category, favorite: i.favorite, locked: i.locked, sessionDelta: 0, total: i.count, by: { [i.location]: i.count } });
    // 변화량은 (위치, 이름)마다 한 값이고 같은 이름의 여러 칸이 같은 값을 들고 오므로, 위치마다 한 번만 더한다
    const seen = (perLoc.get(k) ?? perLoc.set(k, {}).get(k)!);
    if (!(i.location in seen)) { seen[i.location] = i.sessionDelta; m.get(k)!.sessionDelta += i.sessionDelta; }
  }
  return [...m.values()];
}


/** 재화 묶음 (FR-DT-17): 골드·데카·M캐시 다음의 재화를 종류별로 묶는다. 분류는 이름 규칙(초안)이다. */
function Tabs({ label, tabs, value, onChange }: { label: string; tabs: { id: string; text: string; live?: boolean }[]; value: string; onChange: (id: string) => void }) {
  return (
    <div className="cur-tabs" role="tablist" aria-label={label}>
      {tabs.map(t => (
        <button key={t.id} type="button" role="tab" id={`cur-tab-${t.id}`} aria-selected={value === t.id} aria-controls="cur-panel" onClick={() => onChange(t.id)}>
          {t.text}{t.live && <span className="cur-live">접속 중</span>}
        </button>
      ))}
    </div>
  );
}

/**
 * 재화 (FR-DT-03·17): 계정별 탭 안에 표 하나. 열은 그 계정의 캐릭터, 행은 재화다.
 * 표 위쪽은 캐릭터마다 다른 값, 굵은 구분선 아래는 계정 공통(같은 계정의 캐릭터가 모두 같은 값이라 캐릭터 열 전체에 걸친 한 칸)이다. 구역 제목·설명 줄은 두지 않는다.
 * 게임은 지금 접속한 캐릭터의 재화만 알려 주므로, 접속하지 않은 캐릭터는 마지막으로 읽은 값과 시각을 보인다.
 */
export function CurrenciesView() {
  const cur = useCurrencies();
  const chars = useCharacters();
  const wallets = useCharacterWallets();
  const [acctId, setAcctId] = useState<string | null>(null);
  if (chars.isPending) return <Skeleton lines={4} />;
  if (chars.isError && !chars.data) return <ErrorCard error={chars.error} onRetry={() => chars.refetch()} />;
  const accounts = chars.data.data.accounts;
  const live = cur.data?.data.items ?? null;
  const session = cur.data?.data.session;
  const sharedCols = accountColumns(accounts).filter(c => c.name !== BATTERY);   // 배터리는 표 맨 위에 따로 보인다
  const table = buildCharacterTable(accounts, wallets.data?.data.characters ?? {}, live, wallets.data?.data.storage ?? {});
  const selected = table.groups.find(g => g.id === acctId) ?? table.groups.find(g => g.hasCurrent) ?? table.groups[0];
  const account = selected ? accounts.find(a => a.id === selected.id) : undefined;
  const battery = account?.shared.find(x => x.name === BATTERY);
  const now = Date.now();
  const span = selected ? selected.rows.length : 1;
  const sharedAt = account?.sharedAt ? `${ago(account.sharedAt, now)}${account.sharedBy ? ` · ${account.sharedBy}` : ''}` : '–';
  return (
    <>
      <div className="view-head">
        <h2>재화</h2>
        <span className="sub">
          {session && <>이번 접속 · 골드 <Delta value={session.gold} unit=" G" /> 날개 <Delta value={session.wings} /> 냥 <Delta value={session.nyang} /> · </>}
          {cur.isError ? <span className="warn-text">게임에 연결되지 않아 마지막으로 읽은 값입니다</span> : <Fresh at={cur.dataUpdatedAt} />}
        </span>
      </div>
      {!selected || !account ? <div className="card muted">표시할 계정이 없습니다. 게임에 접속하면 채워집니다.</div> : (
        <section className="card cur-card" id="cur-panel" role="tabpanel" aria-labelledby={`cur-tab-${selected.id}`}>
          {table.groups.length > 1 && (
            <Tabs label="계정" value={selected.id} onChange={setAcctId} tabs={table.groups.map(g => ({ id: g.id, text: g.name, live: g.hasCurrent }))} />
          )}
          <div className="cur-scroll" tabIndex={0} role="region" aria-label={`${selected.name} 재화 표`}>
            <table className="cur-table">
              <thead>
                <tr>
                  <th scope="col" className="cur-name">재화</th>
                  <th scope="col" className="cur-n cur-common" title="같은 계정의 캐릭터가 모두 같은 값인 재화와, 계정 창고에 든 재화(주머니는 5개로 환산)">계정 공용</th>
                  {selected.rows.map(r => (
                    <th key={r.key} scope="col" className={`cur-n cur-char${r.isCurrent ? ' cur-now' : ''}`}>{r.name}</th>
                  ))}
                </tr>
              </thead>
              <tbody>
                {battery && (
                  <tr className={`batt ${batteryLevel(battery.amount, account.caps.battery)}`}>
                    <th scope="row" className="cur-name">배터리</th>
                    <td className="cur-n cur-common num" title={BATTERY}>{fmt(battery.amount)}<span className="cap">/{fmt(account.caps.battery)}</span></td>
                    <td colSpan={span} className="cur-blank" aria-hidden="true" />
                  </tr>
                )}
                {table.columns.length === 0 && <tr><td colSpan={span + 2} className="muted small">아직 읽어 둔 캐릭터별 재화가 없습니다. 게임에 접속하면 채워집니다.</td></tr>}
                {table.columns.map(n => (
                  <tr key={n}>
                    <th scope="row" className="cur-name">{n}</th>
                    <td className={`cur-n cur-common num${selected.storage[n] === undefined || selected.storage[n] === 0 ? ' cur-zero' : ''}`} title={selected.storage[n] ? '계정 창고에 든 양' : undefined}>{selected.storage[n] === undefined ? '–' : fmt(selected.storage[n])}</td>
                    {selected.rows.map(r => {
                      const v = r.amounts[n];
                      return <td key={r.key} className={`cur-n num${r.isCurrent ? ' cur-now' : ''}${v === 0 ? ' cur-zero' : ''}`}>{v === undefined ? '–' : fmt(v)}</td>;
                    })}
                  </tr>
                ))}
                {sharedCols.map((c, i) => {
                  const v = account.shared.find(x => x.name === c.name);
                  return (
                    <tr key={c.name} className={i === 0 ? 'cur-split' : undefined}>
                      <th scope="row" className="cur-name">{c.label}</th>
                      <td className={`cur-n cur-common num${v && v.amount === 0 ? ' cur-zero' : ''}`} title={v?.sub ?? undefined}>{v ? fmt(v.amount) : '–'}</td>
                      <td colSpan={span} className="cur-blank" aria-hidden="true" />
                    </tr>
                  );
                })}
                <tr className="cur-foot cur-split">
                  <th scope="row" className="cur-name">확인</th>
                  <td className="cur-n cur-common faint small">{sharedAt}</td>
                  {selected.rows.map(r => (
                    <td key={r.key} className={`cur-n faint small${r.isCurrent ? ' cur-now' : ''}`}>{r.isCurrent ? <span className="cur-live">접속 중</span> : r.at ? ago(r.at, now) : '기록 없음'}</td>
                  ))}
                </tr>
              </tbody>
            </table>
          </div>
        </section>
      )}
    </>
  );
}

/**
 * 주변 (FR-DT-06·30~34): 파티원 > 친구 > 길드원 > 그 외(서버 정렬)를 표로 보인다. 열: 직업(친구·길드원 표식 포함) · 칭호 · 전투력 · 거리 · 상태 · 레벨 · 생활력 · 매력 · 복장. 던전이면 전투력 순, 아니면 가까운 순.
 * 게임은 캐릭터 이름을 주지 않아 이름 열은 없다. 친구·길드원은 색과 굵은 글씨, 나보다 강하면 전투력 숫자의 색으로만 알린다. 길드원만 보기 필터.
 */
const mmss = (s: number) => `${Math.floor(s / 60)}:${String(s % 60).padStart(2, '0')}`;

type RudeTarget = NearPlayer | MissingPlayer;

/** 비매너 찜 넣기·고치기 (FR-DT-36): 주변 사람(player)이나 찜 목록의 한 사람(mark)을 연다 */
function RudeDialog({ player, mark, onClose }: { player?: RudeTarget; mark?: RudeMark | null; onClose: () => void }) {
  const [memo, setMemo] = useState(mark?.memo ?? '');
  const [count, setCount] = useState(mark?.count ?? 1);
  const who = mark ?? player!;
  const save = () => { void (mark ? updateRude(mark.id, memo, count, player) : addRude(player!, memo)); onClose(); };
  return (
    <Dialog title="비매너 찜" onClose={onClose}
      actions={<>
        {mark && <button type="button" className="btn danger" onClick={() => { void removeRude(mark.id); onClose(); }}>찜 빼기</button>}
        <button type="button" className="btn" onClick={onClose}>취소</button>
        <button type="button" className="btn primary" onClick={save}>{mark?.unsure ? '같은 사람으로 저장' : '저장'}</button>
      </>}>
      <p className="m0">{[who.realm, who.job, who.title].map(s => s?.trim()).filter(Boolean).join(' · ')}{mark && <span className="muted"> ({new Date(mark.markedAt).toLocaleDateString('ko-KR')}에 찜함)</span>}</p>
      <input type="text" className="hw-custom-input" autoFocus maxLength={100} value={memo} aria-label="메모" placeholder="메모 (예: 보스 앞에서 탈주)" onChange={e => setMemo(e.target.value)}
        onKeyDown={e => { if (e.key === 'Enter' && !e.nativeEvent.isComposing) save(); }} />
      {mark && (
        <div className="stepper" role="group" aria-label="비매너 횟수">
          <button type="button" aria-label="횟수 줄이기" disabled={count <= 1} onClick={() => setCount(n => n - 1)}>−</button>
          <span className="v num" aria-live="polite">x{count}</span>
          <button type="button" aria-label="횟수 늘리기" disabled={count >= 99} onClick={() => setCount(n => n + 1)}>+</button>
        </div>
      )}
      <p className="small muted m0">{mark?.unsure ? '비슷하지만 다른 사람일 수 있어요. 같은 사람이 맞을 때만 저장하세요.' : '이름을 알 수 없어 서버·생활력·매력으로 기억해요. 드물게 다른 사람일 수 있어요.'}</p>
    </Dialog>
  );
}

/** 찜 버튼: 주변 사람과 한동안 안 보이는 사람이 함께 쓴다 */
function RudeButtons({ p, onRude }: { p: RudeTarget; onRude: () => void }) {
  return (
    <>
      {p.rude && !p.rude.unsure && p.rude.count < 99 && <button type="button" className="chip hist-btn" title="또 비매너 행동을 했을 때 누르면 횟수가 쌓여요. 잘못 눌렀으면 찜 수정에서 줄일 수 있어요"
        onClick={() => void updateRude(p.rude!.id, p.rude!.memo, p.rude!.count + 1)}>또 비매너</button>}
      {(p.rude || (p.living > 0 && p.attract > 0)) && <button type="button" className="chip hist-btn" onClick={onRude}>{p.rude ? '찜 수정' : '비매너 찜'}</button>}
    </>
  );
}

function Status({ p, inDungeon, onRude }: { p: NearPlayer; inDungeon?: boolean; onRude: () => void }) {
  const perf = p.performing;
  return (
    <span className="nb-c nb-st" data-label="상태">
      {p.inCombat && <span className="pl-combat">전투 중</span>}
      {perf && <span className="nb-play" title={perf.title ?? undefined}>연주 중{perf.title ? ` · ${perf.title}` : ''}{perf.remaining != null ? ` (${mmss(perf.remaining)})` : ''}</span>}
      {p.rude && <><RudeBadge mark={p.rude} />{p.rude.memo && <span className="rude-memo">{p.rude.memo}</span>}</>}
      {p.autoSuspect && <AutoBadge reason={p.autoSuspect.reason} seconds={p.autoSuspect.seconds} intensity={p.autoSuspect.intensity} />}
      {inDungeon && (p.autoHistory || p.markable) && (
        <button type="button" className="chip hist-btn" aria-pressed={!!p.autoHistory} title="이름을 알 수 없어 서버·직업·칭호로 기억해요. 칭호를 바꾸면 알아보지 못해요"
          onClick={() => void setAutoHistory(p, !p.autoHistory)}>{p.autoHistory ? '오토 이력 빼기' : '오토로 표시'}</button>
      )}
      <RudeButtons p={p} onRude={onRude} />
    </span>
  );
}

export function NearbyView() {
  const q = useNearby();
  const watching = useHeader().data?.data.autoWatching === true;   // 레이드·어비스 안: 탭 이름 "파티"
  const [guildOnly, setGuildOnly] = useState(false);
  const [rude, setRude] = useState<{ player?: RudeTarget; mark?: RudeMark | null } | null>(null);   // 연 순간의 값: 목록이 새로 와도 다른 사람으로 바뀌지 않는다
  if (q.isPending) return <Skeleton lines={5} />;
  if (q.isError && !q.data) return <ErrorCard error={q.error} onRetry={() => q.refetch()} />;
  const d = q.data.data;
  const rows = d.players.filter(p => !guildOnly || p.relation === 'guild');
  return (
    <>
      <div className="view-head">
        <h2>{watching ? '파티' : '주변'} <span className="num muted">({d.count}명)</span>{watching && <span className="watch-pill" title="레이드·어비스 안이라 오토 의심을 보는 중이에요">오토 의심 감시 중</span>}</h2>
        <span className="sub"><Fresh at={q.dataUpdatedAt} /> <button type="button" className="chip" aria-pressed={guildOnly} onClick={() => setGuildOnly(v => !v)}>길드원만</button></span>
      </div>
      {rows.length === 0 ? <div className="card muted">주변에 표시할 플레이어가 없습니다.</div> : (
        <section className="card nb-table" aria-label="주변 플레이어">
          <div className="nb-grid">
          <div className="nb-row nb-head" aria-hidden="true">
            <span>직업</span><span>칭호</span><span className="nb-n">전투력</span><span className="nb-n">거리</span><span>상태</span><span className="nb-lo nb-n">레벨</span><span className="nb-lo nb-n">생활력</span><span className="nb-lo nb-n">매력</span>
          </div>
          <ul className="nb-body">
            {rows.map((p, i) => (
              <li className={`nb-row pl-row ${p.relation}${p.autoSuspect ? ' auto-suspect' : ''}`} style={p.autoSuspect ? autoStyle(p.autoSuspect.intensity) : undefined} key={`${p.job}|${p.level}|${p.combatScore}|${i}`}>
                <span className={`nb-c nb-job pl ${p.relation}`} data-label="직업">
                  {REL_TAG[p.relation] && <span className="pl-tag" aria-label={REL_TEXT[p.relation]}>{REL_TAG[p.relation]}</span>}
                  <span className="pl-job"><JobIcon job={p.job} size={22} />{jobLabel(p.job.trim(), p.realm?.trim(), d.myRealm)}</span>
                </span>
                <span className={`nb-c nb-title pl ${p.relation}`} data-label="칭호"><span className="pl-title">{p.title?.trim() || <span className="faint">–</span>}</span></span>
                <span className={`nb-c nb-n num pl-cs ${p.isStronger ? 'stronger' : ''}`} data-label="전투력">{fmt(p.combatScore)}{p.isStronger && <span className="sr-only"> (나보다 강함)</span>}</span>
                <span className="nb-c nb-n num nb-dist" data-label="거리">{p.distance.toFixed(1)}m</span>
                <Status p={p} inDungeon={d.inDungeon} onRude={() => setRude({ player: p, mark: p.rude })} />
                <span className="nb-c nb-n nb-lo num" data-label="레벨">{p.level}</span>
                <span className="nb-c nb-n nb-lo num" data-label="생활력">{p.living > 0 ? fmt(p.living) : '–'}</span>
                <span className="nb-c nb-n nb-lo num" data-label="매력">{p.attract > 0 ? fmt(p.attract) : '–'}</span>
              </li>
            ))}
          </ul>
          </div>
        </section>
      )}
      {([['한동안 안 보이는 사람', d.missing, true], ['최근 던전에서 만난 사람', d.recent, false]] as const).map(([title, list, alert]) => (list?.length ?? 0) > 0 && (
        <div className="card" key={title}>
          <h3 className="m0">{title}</h3>
          <div className="pl-list big" role="list">
            {list!.map((m, i) => (
              <div className={`pl-row${alert ? ' auto-suspect' : ''}`} style={alert ? autoStyle(m.intensity) : undefined} role="listitem" key={`${m.job}|${m.level}|${m.combatScore}|${i}`}>
                <MissingLine m={m} myRealm={d.myRealm} />
                {m.rude?.memo && <span className="rude-memo small">{m.rude.memo}</span>}
                <RudeButtons p={m} onRude={() => setRude({ player: m, mark: m.rude })} />
              </div>
            ))}
          </div>
        </div>
      ))}
      {(d.rudeList?.length ?? 0) > 0 && (
        <section className="card rude-list" aria-label="비매너 찜 목록">
          <h3 className="m0">비매너 찜 <span className="num muted">({d.rudeList!.length}명)</span></h3>
          <ul>
            {d.rudeList!.map(m => (
              <li key={m.id}>
                <span>{[m.realm, m.job, m.title].filter(Boolean).join(' · ')}</span>
                {m.count > 1 && <b className="num">x{m.count}</b>}
                <span className="rude-memo">{m.memo}</span>
                <span className="small muted">{new Date(m.markedAt).toLocaleDateString('ko-KR')}</span>
                <button type="button" className="chip hist-btn" aria-label={`찜 수정: ${m.job} ${m.title}`} onClick={() => setRude({ mark: m })}>찜 수정</button>
              </li>
            ))}
          </ul>
        </section>
      )}
      {rude && <RudeDialog {...rude} onClose={() => setRude(null)} />}
    </>
  );
}
