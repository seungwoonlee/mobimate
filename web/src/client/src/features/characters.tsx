import { useLayoutEffect, useRef, useState, type ReactNode } from 'react';
import { keys, useCharacters, useRankings } from '../api/queries';
import { api, ApiError } from '../api/http';
import { NameBadge, RankText } from '../components/RankBadge';
import type { AccountGroup, CharacterCard, CoinView, HomeworkAuto } from '../api/types';
import { CardHead, Dialog, ErrorCard, Fresh, Icon, JobIcon, Pill, Skeleton, Tip } from '../components/ui';
import { useNow } from '../hooks/layout';
import { BATTERY } from '../lib/currencyTable';
import { finishClock, fmt } from '../lib/format';
import { entryShort, TABLE_ONLY_IDS } from '../lib/homeworkSteps';
import { queryClient } from '../lib/queryClient';
import { scoreClass } from '../lib/score';
import { useDevice } from '../state/device';
import { useRouter } from '../state/router';
import { useUi } from '../state/ui';

/** "방금 / 3시간 전 / 2일 전": 마지막으로 접속했을 때 본 값이 얼마나 오래됐는지 */
export function lastSeenText(iso: string, now = Date.now()): string {
  const m = Math.max(0, Math.floor((now - new Date(iso).getTime()) / 60000));
  if (m < 1) return '방금';
  if (m < 60) return `${m}분 전`;
  const h = Math.floor(m / 60);
  return h < 48 ? `${h}시간 전` : `${Math.floor(h / 24)}일 전`;
}

/** 가득 찰 때까지 남은 시간: "3시간 20분" / "2일 4시간" */
export function waitText(minutes: number): string {
  const m = Math.max(0, Math.round(minutes));
  if (m < 60) return `${m}분`;
  const h = Math.floor(m / 60);
  if (h < 48) return m % 60 ? `${h}시간 ${m % 60}분` : `${h}시간`;
  return `${Math.floor(h / 24)}일 ${h % 24}시간`;
}

/**
 * 가득 차는 시점 안내(2026-10-24 승운): 남은 시간이 아니라 현실 시각으로 알린다 — "오늘 오후 08:10에" / "내일 오전 03:10에" / "10/12 오후 08:00에".
 * 몇 시에 접속해야 하는지가 바로 보인다.
 */
export function fillText(minutes: number, nowMs: number): string {
  const clock = finishClock(nowMs, Math.max(0, minutes) * 60);
  return `${/^(오전|오후) /.test(clock) ? '오늘 ' : ''}${clock}에`;
}

/** 카드 상태: 충전 재화가 가득이면 빨강, 80% 이상이면 노랑. (데카·M캐시가 어긋난 "동기화 안 됨" 회색은 없앴다: 계정 공통 재화는 계정 머리줄에 한 번만 보인다) */
export type CardTone = 'red' | 'yellow' | 'none';
export function cardTone(c: Pick<CharacterCard, 'silver' | 'tribute'>): CardTone {
  if (c.silver.level === 'full' || c.tribute.level === 'full') return 'red';
  if (c.silver.level === 'near' || c.tribute.level === 'near') return 'yellow';
  return 'none';
}

/** 멤버십 남은 시간: "27일 3시간" / "5시간 20분". 이미 끝났으면 null */
export function membershipLeft(expiresAt: string | null, now = Date.now()): { text: string; urgent: boolean; blink: boolean } | null {
  if (!expiresAt) return null;
  const ms = new Date(expiresAt).getTime() - now;
  if (ms <= 0) return null;
  const min = Math.floor(ms / 60000), h = Math.floor(min / 60), d = Math.floor(h / 24);
  const text = d > 0 ? `${d}일 ${h % 24}시간` : h > 0 ? `${h}시간 ${min % 60}분` : `${Math.max(1, min)}분`;
  return { text, urgent: ms <= 2 * 86_400_000, blink: ms <= 86_400_000 };   // 2일 이내면 붉은색, 1일 이내면 붉은색으로 깜빡인다
}

type SortMode = 'combat' | 'urgency' | 'manual';
const sortMembers = (list: CharacterCard[], mode: SortMode) =>
  [...list].sort((a, b) => (mode === 'urgency' ? b.urgency - a.urgency || b.combat - a.combat : b.combat - a.combat));
const sortAccounts = (list: AccountGroup[], mode: SortMode) =>
  mode === 'manual'
    ? [...list].sort((a, b) => (a.manualRank < 0 ? 1e9 : a.manualRank) - (b.manualRank < 0 ? 1e9 : b.manualRank))   // 정하지 않은 계정은 뒤에(서버 순서 유지)
    : mode === 'urgency'
    ? [...list].sort((a, b) => Math.max(...b.members.map(m => m.urgency)) - Math.max(...a.members.map(m => m.urgency)) || b.topCombat - a.topCombat)
    : list;   // 서버 순서: 지금 접속한 계정 → 계정 안 최고 전투력 순

/**
 * 내 캐릭터 전체 현황 (FR-AL, 메인 화면): 같은 계정(데카·M캐시가 같은 캐릭터)끼리 묶어 보여 준다.
 * 게임은 지금 접속한 캐릭터만 알려 주므로 다른 캐릭터는 마지막으로 접속했을 때 본 값이다.
 * 은동전·마족 공물은 마지막 값에서 시간이 지난 만큼 충전된 예상 보유량이다 — 가득 차면 충전이 멈추므로 먼저 접속할 캐릭터를 고르는 근거가 된다.
 */
/**
 * 카드는 가로가 모두 같고(CSS 격자가 같은 열 폭으로 맞춘다), 세로는 **같은 계정 캐릭터끼리** 맞춘다(2026-11-13 승운:
 * 처음엔 모든 계정을 맞췄지만, 안내 문구가 긴 카드 하나가 다른 계정 카드까지 늘려 빈 공간이 생겼다).
 * 계정 안의 가장 큰 카드 높이를 재어, 더 작은 카드는 그만큼 아래 여백(--cc-pad)을 늘린다.
 * (min-height는 줄이 바뀐 둘째 줄 카드에는 듣지 않는다: 카드가 부모 격자의 줄을 함께 쓰는 subgrid라서 높이를 줄 값이 아니라 내용으로 정해진다. 여백은 그 줄의 크기에 들어간다.)
 */
function SameSize({ children, className }: { children: ReactNode; className: string }) {
  const ref = useRef<HTMLDivElement>(null);
  useLayoutEffect(() => {
    const el = ref.current;
    if (!el) return;
    const fit = () => {
      const cards = [...el.querySelectorAll<HTMLElement>('.card.char')];
      cards.forEach(c => c.style.setProperty('--cc-pad', '0px'));
      const max = cards.reduce((m, c) => Math.max(m, c.offsetHeight), 0);
      cards.forEach(c => c.style.setProperty('--cc-pad', `${max - c.offsetHeight}px`));
    };
    fit();
    const ro = new ResizeObserver(fit);
    ro.observe(el);
    const mo = new MutationObserver(fit);
    mo.observe(el, { childList: true, subtree: true, characterData: true });
    return () => { ro.disconnect(); mo.disconnect(); };
  });
  return <div ref={ref} className={className}>{children}</div>;
}

export function CharactersView() {
  const q = useCharacters();
  const now = useNow(30_000);
  const sort = useDevice(s => s.charSort);
  const setDevice = useDevice(s => s.set);
  const [editing, setEditing] = useState(false);
  const toast = useUi(s => s.toast);
  if (q.isPending) return <><Skeleton /><Skeleton /></>;
  if (q.isError && !q.data) return <ErrorCard error={q.error} onRetry={() => q.refetch()} />;
  const data = q.data.data;
  const total = data.accounts.reduce((n, a) => n + a.members.length, 0);
  const ordered = sortAccounts(data.accounts, sort);
  const moveAccount = async (list: AccountGroup[], i: number, dir: -1 | 1) => {
    const ids = list.map(a => a.id);
    [ids[i], ids[i + dir]] = [ids[i + dir], ids[i]];
    try {
      await api.put('/api/accounts/order', { order: ids });
      await queryClient.invalidateQueries({ queryKey: keys.characters });
    } catch (e) {
      toast(e instanceof ApiError ? e.message : '순서를 저장하지 못했습니다', 'warn');
    }
  };

  return (
    <>
      <div className="view-head">
        <h2>내 캐릭터 <span className="num muted">({total}명)</span></h2>
        <span className="sub">
          <span className="seg" role="group" aria-label="정렬">
            <button type="button" aria-pressed={sort === 'combat'} onClick={() => setDevice({ charSort: 'combat' })}>전투력순</button>
            <button type="button" aria-pressed={sort === 'urgency'} onClick={() => setDevice({ charSort: 'urgency' })}>접속 시급 순</button>
            <button type="button" aria-pressed={sort === 'manual'} onClick={() => setDevice({ charSort: 'manual' })}>내 순서</button>
          </span>
          <button type="button" className="btn" onClick={() => setEditing(true)}>계정 편집</button>
          <Fresh at={q.dataUpdatedAt} />
        </span>
      </div>
      {total === 0 ? (
        <div className="card muted">아직 확인한 캐릭터가 없습니다. 게임에 접속하면 여기에 모입니다.</div>
      ) : (
        <div className="chars-all">
          {ordered.map((a, i) => (
            <AccountSection key={a.id} a={a} sort={sort} now={now}
              move={sort === 'manual' && ordered.length > 1 ? { up: i > 0 ? () => void moveAccount(ordered, i, -1) : null, down: i < ordered.length - 1 ? () => void moveAccount(ordered, i, 1) : null } : undefined} />
          ))}
          {sort === 'manual' && ordered.length > 1 && <p className="faint small m0">▲▼로 계정 순서를 정하세요. 이 순서는 모든 기기에 같이 적용됩니다.</p>}
          <p className="faint small m0">
            지금 접속한 캐릭터만 실시간입니다. 다른 캐릭터는 마지막으로 접속했을 때 본 값이고, 은동전·마족 공물은 그 뒤 충전된 예상 개수입니다.
            데카·M캐시가 같은 캐릭터는 같은 계정으로 묶입니다.
          </p>
        </div>
      )}
      {editing && <AssignDialog data={data.accounts} onClose={() => setEditing(false)} />}
    </>
  );
}

function AccountSection({ a, sort, now, move }: { a: AccountGroup; sort: SortMode; now: number; move?: { up: (() => void) | null; down: (() => void) | null } }) {
  const left = membershipLeft(a.membership.expiresAt, now);
  const servers = [...new Set(a.members.map(m => m.realm))];   // 서버별로 캐릭터를 만든 계정은 서버를 같이 보여 준다
  const stamp = sharedStamp(a, now);
  return (
    <section className="acct" aria-label={`${a.name} 계정`}>
      <div className="acct-h">
        <h3>{a.solo ? a.name : `${a.name} 계정`} <span className="faint small num">{a.members.length}명</span>
          {move && (
            <span className="acct-move">
              <button type="button" className="icon-btn" aria-label={`${a.name} 계정 위로`} disabled={!move.up} onClick={move.up ?? undefined}>▲</button>
              <button type="button" className="icon-btn" aria-label={`${a.name} 계정 아래로`} disabled={!move.down} onClick={move.down ?? undefined}>▼</button>
            </span>
          )}
        </h3>
        <span className="acct-meta small muted">
          {servers.length > 1 && <>서버 {servers.join('·')} · </>}
          {left ? <span className={left.urgent ? `danger-text${left.blink ? ' blink' : ''}` : ''}>멤버십 {left.text} 남음</span> : <>멤버십 미등록</>}
          {stamp && <> · <span className={stamp.old ? 'warn-text' : ''} title="계정 공통 재화를 마지막으로 읽은 시각">{stamp.text}</span></>}
        </span>
        <SharedWallet a={a} now={now} />
      </div>
      <SameSize className="chars">
        {sortMembers(a.members, sort).map(c => <CharacterCardView key={c.key} c={c} now={now} />)}
      </SameSize>
    </section>
  );
}

/**
 * 계정 공통 재화를 읽은 시각 안내. 지금 접속 중인 계정은 값이 실시간이라 안내하지 않고, 아니면 "3일 전 · 아이라 힐러 기준".
 * 하루가 넘으면 오래된 값이라는 뜻으로 눈에 띄게 한다.
 */
export function sharedStamp(a: Pick<AccountGroup, 'hasCurrent' | 'sharedAt' | 'sharedBy'>, now = Date.now()): { text: string; old: boolean } | null {
  if (a.hasCurrent || !a.sharedAt) return null;
  const age = now - new Date(a.sharedAt).getTime();
  return { text: `재화 ${lastSeenText(a.sharedAt, now)}${a.sharedBy ? ` · ${a.sharedBy}` : ''}`, old: age >= 86_400_000 };
}

/** 배터리 경고: 최대치면 더 얻을 수 없다(빨강). 남은 자리가 멤버십 하루 지급량(200)보다 적으면 노랑. */
export function batteryLevel(amount: number, cap: number): CoinView['level'] {
  return amount >= cap ? 'full' : cap - amount < 200 ? 'near' : 'ok';
}

export function batteryTip(amount: number, cap: number, a: Pick<AccountGroup, 'hasCurrent' | 'sharedAt'>, now = Date.now()): string {
  const room = amount >= cap ? '최대 보유량이라 더 얻을 수 없어요.' : `${fmt(cap - amount)}개 더 모을 수 있어요.`;
  const stale = a.hasCurrent || !a.sharedAt ? '' : ` ${lastSeenText(a.sharedAt, now)}에 본 값이라 지금은 다를 수 있어요.`;
  return `자동 나침반 배터리: ${room} 키우기 모드 던전·사냥터(1회 20개) 약 ${fmt(Math.floor(amount / 20))}회분. 같은 서버 캐릭터가 함께 쓰지만, 키우기 모드 몫이 빠져 캐릭터마다 다르게 보일 수 있어요.${stale}`;
}

/** 계정 공통 재화 한 줄: 우선순위 순서 그대로, 자리가 모자라면 뒤쪽이 그냥 잘린다(줄바꿈 없음) */
function SharedWallet({ a, now }: { a: AccountGroup; now: number }) {
  if (!a.shared.length) return null;
  return (
    <div className="acct-shared" aria-label="계정 공통 재화">
      {a.shared.map(s => s.name === BATTERY ? (
        <Tip key={s.name} className={`sh coin batt ${batteryLevel(s.amount, a.caps.battery)}`} text={batteryTip(s.amount, a.caps.battery, a, now)}>
          배터리 <b className="num">{fmt(s.amount)}</b><span className="num cap">/{fmt(a.caps.battery)}</span>
        </Tip>
      ) : (
        <span key={s.name} className={`sh${s.amount === 0 ? ' zero' : ''}`} title={s.name}>
          {s.label}{s.sub && <span className="sub"> {s.sub}</span>} <b className="num">{fmt(s.amount)}</b>
        </span>
      ))}
    </div>
  );
}

function CoinChip({ label, c, growing }: { label: string; c: CoinView; growing: boolean }) {
  if (growing) return <Tip className="coin" text="키우기 모드가 미접속 중에 써서 실제로는 이보다 적을 수 있어요.">{label} <span className="faint">최대</span> <b className="num">{fmt(c.expected)}</b><span className="num faint">/{fmt(c.cap)}</span></Tip>;
  const body = <>{label} <b className="num">{fmt(c.expected)}</b><span className="num faint">/{fmt(c.cap)}</span></>;
  const tip = c.level === 'full' ? '충전이 멈춰 있습니다' : c.level === 'near' ? '24시간 안에 가득 찹니다' : null;
  return tip ? <Tip className={`coin ${c.level}`} text={tip}>{body}</Tip> : <span className={`coin ${c.level}`}>{body}</span>;
}

/** 칩 순서: 첫 줄은 요일던전·길드의뢰·뱅가드, 둘째 줄은 레이드(크라테야·스카스·카브락·에이렐), 셋째 줄은 어비스·필드 보스(신전·닻·요람·허상·광기·물길·필드보스). 목록에 없는 것은 뒤에 붙는다 */
const HW_ORDER = ['daily_day_dungeon', 'weekly_guild_regular', 'weekly_vanguard_breach', 'raid_crateya', 'raid_scars', 'raid_cavrak', 'raid_airel', 'abyss_abandoned_temple', 'abyss_phantom_anchor', 'abyss_crimson_cradle', 'abyss_illusory_anchorage', 'abyss_madness_cave', 'abyss_scattered_waterway', 'field_boss'];
const hwRank = (id: string) => { const i = HW_ORDER.indexOf(id); return i < 0 ? HW_ORDER.length : i; };
export function splitHwRows(list: HomeworkAuto[]): [HomeworkAuto[], HomeworkAuto[], HomeworkAuto[]] {
  const sorted = [...list].sort((a, b) => hwRank(a.id) - hwRank(b.id));
  return [sorted.filter(h => h.category !== 'raid' && h.category !== 'abyss' && h.category !== 'fieldBoss'), sorted.filter(h => h.category === 'raid'), sorted.filter(h => h.category === 'abyss' || h.category === 'fieldBoss')];
}
/**
 * 필드 보스는 주 1회 택1이라 보스마다 칩을 두지 않고 "필드보스" 칩 하나로 보인다(2026-10-22). 완료면 넘긴 보스 이름을 툴팁에 쓴다.
 * 개별 보스 칩(앙그르바한 등)은 뺀다.
 */
export const FIELD_BOSS_CHIP = 'field_boss';
export function withFieldBossChip(list: HomeworkAuto[], boss: CharacterCard['fieldBoss']): HomeworkAuto[] {
  const evidence = boss.state === 'done' ? (boss.item ? `${boss.item} 처치` : '주간 미션 "필드 보스 토벌" 카운터로 확인 (보스 이름 모름)') : null;
  return [...list.filter(h => h.category !== 'fieldBoss'),
    { id: FIELD_BOSS_CHIP, title: '필드보스', period: 'weekly', state: boss.state, evidence, remaining: null, category: 'fieldBoss' }];
}
function HwRows({ list }: { list: HomeworkAuto[] }) {
  const [top, raids, abyss] = splitHwRows(list.filter(h => !TABLE_ONLY_IDS.has(h.id)));   // 단계 카운터는 숙제 화면 칸에서만 본다
  return (
    <div className="cc-hw-rows" aria-label="자동 판정 숙제">
      {top.length > 0 && <div className="cc-hw">{top.map(h => <HwChip key={h.id} h={h} />)}</div>}
      {raids.length > 0 && <div className="cc-hw">{raids.map(h => <HwChip key={h.id} h={h} />)}</div>}
      {abyss.length > 0 && <div className="cc-hw">{abyss.map(h => <HwChip key={h.id} h={h} />)}</div>}
    </div>
  );
}

/** 자동 판정되는 숙제 칩 (전체 탭 카드): 짧은 이름만. 완료는 취소선 / 확인된 미완료는 주황 테두리 / 아직 확인 전은 점선 */
function HwChip({ h }: { h: HomeworkAuto }) {
  const text = h.state === 'done' ? '완료' : h.state === 'todo' ? '미완료 (확인됨)' : '미완료 (아직 확인 전)';
  return <Tip className={`hw-chip ${h.state}`} text={`${h.title}: ${h.evidence ?? text}`} label={`${h.title} ${text}`}>{h.title}{h.state === 'todo' && h.remaining != null && h.remaining > 1 ? `(${h.remaining})` : ''}</Tip>;
}

function CharacterCardView({ c, now }: { c: CharacterCard; now: number }) {
  const go = useRouter(s => s.go);
  const toast = useUi(s => s.toast);
  const [asking, setAsking] = useState(false);
  const [busy, setBusy] = useState(false);
  const name = charName(c);   // 게임이 캐릭터 이름을 주지 않아 서버·직업으로 구분한다
  // 전투력은 딱지와 같은 기준(서버 순위 등급)으로 색을 내고, 옆에 작게 순위를 쓴다. 순위를 모르거나 1만 위 밖이면 일반 색.
  const rankView = useRankings().data?.data.characters[c.key];
  const entry = rankView && !rankView.nameChanged ? rankView.entries.combat : undefined;
  const combatRank = entry && entry.rank != null ? { rank: entry.rank, tier: entry.tier } : null;
  const tone = cardTone(c);
  const seen = c.isCurrent ? '접속 중' : lastSeenText(c.lastSeen, now);
  const days = Math.floor((now - new Date(c.lastSeen).getTime()) / 86_400_000);
  const notes: string[] = [];
  if (c.silver.level === 'full') notes.push(`은동전이 가득 차 충전이 멈췄어요 (${fmt(c.silver.expected)}/${fmt(c.silver.cap)})`);
  else if (c.silver.level === 'near') notes.push(`은동전이 ${fillText(c.silver.minutesToFull, now)} 가득 차요`);
  if (c.tribute.level === 'full') notes.push(`마족 공물이 가득 차 충전이 멈췄어요 (${fmt(c.tribute.expected)}/${fmt(c.tribute.cap)})`);
  else if (c.tribute.level === 'near') notes.push(`마족 공물이 ${fillText(c.tribute.minutesToFull, now)} 가득 차요`);
  if (tone === 'red') notes.push('지금 접속해서 사용하세요.');

  const body = (
    <>
      <CardHead
        title={<span className="cc-ttl">
          <span className="cc-name"><span className="cc-nm">{name}</span><NameBadge badge={c.rankBadge} />
            {!c.isCurrent && <button type="button" className="cc-del" aria-label={`${name} 삭제`} title="이 캐릭터 삭제" onClick={() => setAsking(true)}><Icon name="x" size={12} /></button>}
          </span>
          {/* 마지막 접속은 이름 바로 아랫줄: 오른쪽 열(은동전·마족공물·골드)과 높이를 맞춰 자리를 아낀다 */}
          {c.isCurrent ? <Pill tone="ok">접속 중</Pill> : <span className={`cc-seen small ${days >= 7 ? 'danger-text' : 'faint'}`}>{seen} 접속</span>}
        </span>}
        right={
          <span className="cc-right">
            <span className="coins"><CoinChip label="은동전" c={c.silver} growing={c.autoGrow && !c.isCurrent} /><CoinChip label="마족공물" c={c.tribute} growing={c.autoGrow && !c.isCurrent} /></span>
            <span className="cc-gold" title="골드"><Icon name="coins" size={14} /><b className="num gold-text">{fmt(c.gold)}</b> G</span>
            {c.weight && <span className={`cc-wt small ${c.weight.level === 'danger' ? 'danger-text' : c.weight.level === 'warn' ? 'warn-text' : 'faint'}`} title="가방 무게">{c.weight.current}/{c.weight.max} <b className="num">{c.weight.pct}%</b></span>}
          </span>
        }
      />
      <div className="cc-job"><JobIcon job={c.job} size={30} /><span className="cc-jt"><span>{c.nickname && <span className="realm-chip">{c.realm}</span>}{c.job} Lv.{c.level}</span>{c.title && <span className="cc-title">“{c.title}”</span>}</span></div>
      <div className="cc-main">
        <div><span className="lbl">전투력</span><b className={`v num${combatRank ? ` cs-t-${combatRank.tier}` : ''}`}>{fmt(c.combat)}</b>{combatRank && <RankText rank={combatRank.rank} tier={combatRank.tier} className="cc-rk" />}</div>
        <div><span className="lbl">마도저항</span><b className={`v num ${scoreClass('mdef', c.mdef)}`}>{fmt(c.mdef)}</b></div>
      </div>
      <div className="cc-sub">
        <span><Icon name="hammer" size={14} />생활력 <b className="num">{fmt(c.living)}</b></span>
        <span><Icon name="heart" size={14} />매력 <b className="num">{fmt(c.attract)}</b></span>
      </div>
      {c.homework.length > 0 && <HwRows list={withFieldBossChip(c.homework, c.fieldBoss).filter(h => entryShort(c, h.id) == null)} />}   {/* 입장 전투력 미달 레이드·어비스 칩은 감춘다 */}
      {notes.length > 0 && <ul className="cc-notes small">{notes.map(n => <li key={n}>{n}</li>)}</ul>}
      {asking && (
        <Dialog title="캐릭터 삭제" onClose={() => setAsking(false)}
          actions={<>
            <button type="button" className="btn" disabled={busy} onClick={() => setAsking(false)}>아니오</button>
            <button type="button" className="btn danger" disabled={busy} onClick={() => void remove()}>예</button>
          </>}>
          <p>“{name}”({c.job} Lv.{c.level}) 캐릭터를 목록에서 삭제할까요?</p>
          <p className="small muted m0">저장된 기록이 지워지며, 이 캐릭터로 다시 접속하면 새로 기록됩니다.</p>
        </Dialog>
      )}
    </>
  );
  const remove = async () => {
    setBusy(true);
    try {
      await api.del(`/api/characters?key=${encodeURIComponent(c.key)}`);
      setAsking(false);
      await queryClient.invalidateQueries({ queryKey: keys.characters });
    } catch (e) {
      toast(e instanceof ApiError ? e.message : '캐릭터를 지우지 못했습니다', 'warn');
      setBusy(false);
    }
  };
  const cls = `card char tone-${tone} ${c.isCurrent ? 'cur' : ''}`;
  // 지금 접속한 캐릭터는 누르면 자세한 개요로 간다. 나머지는 게임이 정보를 주지 않아 이동할 곳이 없다.
  return c.isCurrent
    ? <a className={`${cls} link`} href="/overview" aria-label={`${name} 개요 보기`} onClick={e => { if (e.ctrlKey || e.metaKey || e.shiftKey || e.button !== 0) return; e.preventDefault(); go('overview'); }}>{body}</a>
    : <article className={cls}>{body}</article>;
}

/** 카드·목록에서 쓰는 이름: 캐릭터명이 없으면 서버 · 직업(같은 서버·직업의 다른 캐릭터는 #2) */
export const charName = (c: Pick<CharacterCard, 'nickname' | 'realm' | 'job' | 'variant'>) =>
  c.nickname ?? `${c.realm} · ${c.job}${c.variant > 1 ? ` #${c.variant}` : ''}`;

/** 계정 편집: 자동으로 묶인 계정이 틀렸을 때 캐릭터를 직접 다른 계정에 묶거나 따로 뺀다. 직접 정한 건 자동으로 바뀌지 않는다. */
function AssignDialog({ data, onClose }: { data: AccountGroup[]; onClose: () => void }) {
  const toast = useUi(s => s.toast);
  const [busy, setBusy] = useState(false);
  const [splitAsk, setSplitAsk] = useState(false);
  const [delAsk, setDelAsk] = useState<string | null>(null);
  const [mergeFor, setMergeFor] = useState<{ from: string; into: string } | null>(null);   // 같은 캐릭터가 둘로 갈라졌을 때 합치기
  const chars = data.flatMap(a => a.members.map(m => ({ ...m, account: a.id })));
  const options = data.map(a => ({ id: a.id, label: a.solo ? `${a.name} (혼자)` : `${a.name} 계정` }));

  const change = async (character: string, account: string) => {
    setBusy(true);
    try {
      await api.put('/api/accounts/assign', { character, account });
      await queryClient.invalidateQueries({ queryKey: keys.characters });
    } catch (e) {
      toast(e instanceof ApiError ? e.message : '계정을 바꾸지 못했습니다', 'warn');
    } finally { setBusy(false); }
  };

  const setAutoGrow = async (character: string, on: boolean) => {
    setBusy(true);
    try {
      await api.put('/api/characters/auto-grow', { character, on });
      await queryClient.invalidateQueries({ queryKey: keys.characters });
    } catch (e) {
      toast(e instanceof ApiError ? e.message : '키우기 모드 표시를 바꾸지 못했습니다', 'warn');
    } finally { setBusy(false); }
  };

  // 같은 캐릭터가 둘로 갈라졌을 때(레벨이 오르고 데카·M캐시가 달라져 새 캐릭터로 기록된 경우): from의 기록·숙제를 into로 옮기고 from은 없앤다
  const merge = async (from: string, into: string) => {
    setBusy(true);
    try {
      await api.post('/api/characters/merge', { from, into });
      setMergeFor(null);
      toast('두 기록을 합쳤습니다', 'ok');
      await queryClient.invalidateQueries({ queryKey: keys.characters });
    } catch (e) {
      toast(e instanceof ApiError ? e.message : '합치지 못했습니다', 'warn');
    } finally { setBusy(false); }
  };

  // 같은 서버·직업의 다른 계정 캐릭터가 한 카드로 합쳐졌을 때: 지금 접속한 캐릭터를 따로 뗀다
  const split = async (key: string) => {
    setBusy(true);
    try {
      await api.post('/api/characters/split', { key });
      setSplitAsk(false);
      await queryClient.invalidateQueries({ queryKey: keys.characters });
      toast('다른 캐릭터로 나눴습니다', 'ok');
    } catch (e) {
      toast(e instanceof ApiError ? e.message : '나누지 못했습니다', 'warn');
    } finally { setBusy(false); }
  };

  // 잘못 기록된 캐릭터(장비만 바꿔 끼워 다른 직업으로 읽힌 경우 등)를 목록에서 지운다. 지금 접속한 캐릭터는 곧바로 다시 기록되므로 지울 수 없다.
  const remove = async (key: string) => {
    setBusy(true);
    try {
      await api.del(`/api/characters?key=${encodeURIComponent(key)}`);
      setDelAsk(null);
      await queryClient.invalidateQueries({ queryKey: keys.characters });
      toast('캐릭터를 지웠습니다', 'ok');
    } catch (e) {
      toast(e instanceof ApiError ? e.message : '캐릭터를 지우지 못했습니다', 'warn');
    } finally { setBusy(false); }
  };

  return (
    <Dialog title="계정 편집" onClose={onClose} wide>
      <p className="small muted">
        데카·M캐시가 같았던 캐릭터는 자동으로 같은 계정이 됩니다. 잘못 묶였거나 묶이지 않은 캐릭터는 여기서 직접 정할 수 있고, 직접 정한 캐릭터는 자동으로 바뀌지 않습니다.
      </p>
      <div className="assign-list">
        {chars.map(c => (
          <label key={c.key} className="assign-row">
            <span><JobIcon job={c.job} size={15} /> {c.nickname ?? `${c.realm}${c.variant > 1 ? ` #${c.variant}` : ''}`} <span className="faint small">{c.nickname ? `${c.realm} · ` : ''}{c.job} Lv.{c.level}</span></span>
            <select value={c.account} disabled={busy} aria-label={`${c.nickname ?? c.realm}${c.variant > 1 ? ` #${c.variant}` : ''} 소속 계정`} onChange={e => void change(c.key, e.target.value)}>
              {options.map(o => <option key={o.id} value={o.id}>{o.label}</option>)}
              <option value="new">따로 빼기 (새 계정)</option>
            </select>
            {c.isCurrent && (splitAsk
              ? <span className="del-confirm"><button type="button" className="btn" disabled={busy} onClick={() => setSplitAsk(false)}>아니오</button><button type="button" className="btn danger" disabled={busy} onClick={() => void split(c.key)}>예, 나눕니다</button></span>
              : <button type="button" className="btn" disabled={busy} title="다른 계정의 같은 서버·직업 캐릭터가 이 카드에 합쳐져 있을 때" onClick={() => setSplitAsk(true)}>다른 캐릭터로 나누기</button>)}
          {(() => {
            const same = chars.filter(o => o.key !== c.key && o.realm === c.realm && o.job === c.job);   // 서버·직업이 같은 기록끼리만 합칠 수 있다
            if (same.length === 0) return null;
            if (mergeFor?.from !== c.key) {
              return <button type="button" className="btn" disabled={busy} title="같은 캐릭터가 둘로 갈라져 기록됐을 때(레벨이 오른 뒤 새 캐릭터로 잡힌 경우)" onClick={() => setMergeFor({ from: c.key, into: same[0].key })}>같은 캐릭터면 합치기</button>;
            }
            return (
              <span className="del-confirm">
                <span className="small">이 기록을</span>
                <select value={mergeFor.into} disabled={busy} aria-label="합칠 대상" onChange={e => setMergeFor({ from: c.key, into: e.target.value })}>
                  {same.map(o => <option key={o.key} value={o.key}>{o.nickname ?? `${o.realm}${o.variant > 1 ? ` #${o.variant}` : ''}`} · {o.job} Lv.{o.level} ({fmt(o.combat)})</option>)}
                </select>
                <span className="small">에 합칩니다(이 기록은 없어집니다)</span>
                <button type="button" className="btn" disabled={busy} onClick={() => setMergeFor(null)}>아니오</button>
                <button type="button" className="btn danger" disabled={busy} onClick={() => void merge(c.key, mergeFor.into)}>예, 합칩니다</button>
              </span>
            );
          })()}
          {!c.isCurrent && (delAsk === c.key
              ? <span className="del-confirm"><span className="small">지울까요?</span><button type="button" className="btn" disabled={busy} onClick={() => setDelAsk(null)}>아니오</button><button type="button" className="btn danger" disabled={busy} onClick={() => void remove(c.key)}>예, 삭제</button></span>
              : <button type="button" className="btn danger-text" disabled={busy} aria-label={`${c.nickname ?? c.realm}${c.variant > 1 ? ` #${c.variant}` : ''} 삭제`} title="잘못 기록된 캐릭터를 목록에서 지웁니다" onClick={() => setDelAsk(c.key)}>삭제</button>)}
          </label>
        ))}
      </div>
      <fieldset className="grow-set">
        <legend>키우기 모드를 켠 캐릭터</legend>
        <p className="small muted m0">게임이 알려 주지 않아 직접 표시합니다. 켠 캐릭터는 미접속 중에 은동전·마족 공물을 쓰므로 예상값을 "최대"로 보이고 가득 경고를 하지 않습니다.</p>
        <div className="grow-list">
          {chars.map(c => <label key={c.key}><input type="checkbox" checked={c.autoGrow} disabled={busy} onChange={e => void setAutoGrow(c.key, e.target.checked)} /> {charName(c)}</label>)}
        </div>
      </fieldset>
    </Dialog>
  );
}
