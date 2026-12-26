import { useRef, useState, type CSSProperties, type MouseEvent } from 'react';
import { useCharacters, useCustomHomework, useHomework } from '../api/queries';
import type { AccountGroup, CharacterCard, CustomHomework, HomeworkAuto } from '../api/types';
import { Dialog, ErrorCard, Fresh, Icon, JobIcon, Pill, Skeleton } from '../components/ui';
import { useNow } from '../hooks/layout';
import { addCustomColumn, removeCustomColumn, renameCustomColumn, setCustomCheck, setHomework } from '../lib/actions';
import { entryShort, leftUnit, MAX_VALUE, nextStep, prevStep, SEASON_IDS, SEASON_NOTE, STEP_GOALS, STEP_UNITS, stepOf, VALUE_UNITS } from '../lib/homeworkSteps';
import { until } from '../lib/format';
import { charName } from './characters';

/**
 * 숙제 화면 (2026-10-11 개편): 계정의 캐릭터마다 가로로 긴 박스 한 줄, 그 안에 중요 숙제의 완료 여부.
 * 세로로 쌓아 두어 어떤 캐릭터가 어떤 숙제를 아직 못 했는지 한눈에 본다.
 * 칸을 누르면 미완료 ↔ 완료를 수동으로 바꾼다(캐릭터마다, 자동 판정이 놓친 경우). 접속 안 한 캐릭터는 마지막으로 본 값에 수동 체크가 겹친다.
 */
export const HW_GROUPS: { title: string; cells: { id: string; label: string }[] }[] = [
  { title: '일일·주간', cells: [{ id: 'daily_day_dungeon', label: '요일던전' }, { id: 'weekly_guild_regular', label: '길드의뢰' }, { id: 'weekly_vanguard_breach', label: '뱅가드' }, { id: 'weekly_barrier_1_7', label: '소환의 결계' }, { id: 'weekly_black_hole_1_7', label: '검은 구멍' }] },   // 나이트메어 드릴·드릴 랭킹: 시즌 초반 미운영이라 숨김(기록은 그대로, 다시 운영하면 칸만 되살린다)
  { title: '레이드', cells: [{ id: 'raid_crateya', label: '크라테야' }, { id: 'raid_scars', label: '적월의 스카스' }, { id: 'raid_cavrak', label: '카브락' }, { id: 'raid_airel', label: '에이렐' }] },
  { title: '어비스', cells: [{ id: 'abyss_abandoned_temple', label: '해저에 버려진 신전' }, { id: 'abyss_phantom_anchor', label: '환영의 닻' }, { id: 'abyss_crimson_cradle', label: '진홍의 요람' }, { id: 'abyss_illusory_anchorage', label: '허상의 정박지' }, { id: 'abyss_madness_cave', label: '광기의 동굴' }, { id: 'abyss_scattered_waterway', label: '흩어진 물길' }] },
];

type State = 'done' | 'todo' | 'unknown' | 'locked';

interface Cell { key: string; label: string; state: State; note?: string; /** 클리어 추정(미션 카운터는 올랐는데 어느 항목인지 모름): 눌러서 확인 */ guess?: boolean; /** 게임은 완료라는데 접속 직후라 잠깐 확인하는 중 */ checking?: boolean; guessLabel?: string; groupNote?: string; /** 남은 횟수 (뱅가드, 미완료일 때) */ left?: number; /** 여러 번 해야 끝나는 숙제의 목표 횟수와 지금 횟수: 누를 때마다 0→1→…→목표→0 */ steps?: number; step?: number; /** 검은 구멍: 게임이 준 남은 횟수 */ stepText?: string; /** 손으로 입력하는 수치 칸(랭킹): 단위와 지금 값 */ unit?: string; value?: number; toggleId?: string; boss?: boolean }

/** 게임이 준 남은 횟수를 그대로 보이는 칸 (다른 횟수 칸은 `한 횟수/최대`) */
const LEFT_IDS: ReadonlySet<string> = new Set(['weekly_black_hole_1_7']);
const leftText = (state: State, h?: HomeworkAuto): string => {
  if (state === 'done') return STATE_TEXT.done;
  return h?.remaining == null ? STATE_TEXT.unknown : `${h.remaining}회 남음`;
};

/** 한 캐릭터의 칸들: 일반 숙제 8개 + 필드 보스 1개 */
export function cellsOf(c: Pick<CharacterCard, 'homework' | 'fieldBoss'> & Partial<Pick<CharacterCard, 'combat' | 'level' | 'recommend'>>): Cell[] {
  const byId = new Map<string, HomeworkAuto>(c.homework.map(h => [h.id, h]));
  const cells: Cell[] = HW_GROUPS.flatMap(g => g.cells.map(x => {
    const h = byId.get(x.id);
    const why = entryShort(c, x.id);
    if (why != null) return { key: x.id, label: x.label, state: 'locked', note: why } as Cell;
    const state = h?.state ?? 'unknown';
    const steps = STEP_GOALS[x.id] ? (h?.goal ?? STEP_GOALS[x.id]) : undefined;   // 서버가 게임 최대 횟수를 주면 그 값
    // 단계 칸의 현재 단계는 남은 횟수 그대로 쓴다(남은 1회=7/8을 0으로 읽으면 안 된다). 아래 left는 칩 표시용이라 1회는 뺀다
    const left = state === 'todo' && h?.remaining != null && h.remaining > 1 ? h.remaining : undefined;   // "남은 1회"는 보이지 않는다
    const unit = VALUE_UNITS[x.id];
    return { key: x.id, label: x.label, state, left, guess: h?.guess, checking: h?.checking, guessLabel: h?.guessLabel, groupNote: h?.groupNote, toggleId: x.id, steps, stepText: LEFT_IDS.has(x.id) ? leftText(state, h) : undefined, step: steps ? stepOf(steps, state === 'done', state === 'todo' ? h?.remaining : undefined) : undefined, unit, value: unit ? (h?.value ?? 0) : undefined } as Cell;
  }));
  cells.push({ key: 'field_boss', label: '필드보스', state: c.fieldBoss.state, note: c.fieldBoss.item ?? undefined, guess: c.fieldBoss.guess, checking: c.fieldBoss.checking, boss: true });
  return cells;
}

/** 어비스는 여섯 곳 중 아무 데나 이만큼 하면 끝난다 (서버 HomeworkGroupTotals.AbyssGoal과 같은 값) */
const ABYSS_GOAL = 3;

/** 완료 수 / 할 수: 수치 입력 칸과 입장 불가 칸은 빼고, 어비스는 할당량(3)으로 센다 */
export function tally(cells: Cell[]): { done: number; total: number } {
  const counted = cells.filter(x => x.unit == null && x.state !== 'locked');
  const isAbyss = (x: Cell) => x.key.startsWith('abyss_');
  const doneOf = (list: Cell[]) => list.filter(x => x.state === 'done').length;
  const abyss = counted.filter(isAbyss), rest = counted.filter(x => !isAbyss(x));
  const goal = Math.min(ABYSS_GOAL, abyss.length);
  return { done: doneOf(rest) + Math.min(goal, doneOf(abyss)), total: rest.length + goal };
}

/** 게임이 끝냈다고 알려 주지만 어느 보스인지는 모를 때(다른 PC·모바일에서 한 것) */
const OTHER_PC = '끝 · 다른 곳에서 함';
/** 접속 직후 게임이 어제 값을 줄 수 있어 완료를 잠깐 확인하는 동안의 글자와 설명 */
export const CHECKING_TEXT = '완료 확인 중';
const CHECKING_NOTE = '게임은 완료라고 합니다. 접속 직후에는 어제 값일 수 있어 20초쯤 확인한 뒤 완료로 바꿉니다.';
const STATE_TEXT: Record<State, string> = { done: '완료', todo: '미완료', unknown: '미확인', locked: '입장 불가' };

/** 필드 보스 목록 (카탈로그 `field_boss_weekly` 풀). 다른 캐릭터도 고칠 수 있어야 해서 숙제 보드(현재 캐릭터)와 별개로 둔다 */
export const BOSSES: { id: string; title: string }[] = [
  { id: 'fieldboss_peri', title: '페리' }, { id: 'fieldboss_crabbach', title: '크라브바흐' }, { id: 'fieldboss_krama', title: '크라마' },
  { id: 'fieldboss_drochenem', title: '드로흐에넴' }, { id: 'fieldboss_tormog', title: '토르모그' }, { id: 'fieldboss_angrbahan', title: '앙그르바한' },
  { id: 'fieldboss_aerakan', title: '아에라칸' },
];

export function HomeworkView() {
  const q = useCharacters();
  const hw = useHomework();
  const now = useNow(30_000);
  const [bossFor, setBossFor] = useState<CharacterCard | null>(null);
  const custom = useCustomHomework().data?.data ?? { columns: [], checks: {} };
  const [renaming, setRenaming] = useState<{ id: string; title: string } | null>(null);

  const accounts: AccountGroup[] = q.data ? [...q.data.data.accounts].sort((a, b) => Number(b.hasCurrent) - Number(a.hasCurrent)) : [];
  const total = accounts.reduce((n, a) => n + a.members.length, 0);

  return (
    <>
      <div className="view-head">
        <h2>숙제 <span className="num muted">({total}명)</span></h2>
        <span className="sub"><Fresh at={q.dataUpdatedAt} /></span>
      </div>
      {hw.data && (
        <p className="hw-resets faint small m0">
          <span><Icon name="clock" size={13} /> 일일 리셋 {until(hw.data.data.nextDailyResetUtc, now)}</span>
          <span><Icon name="clock" size={13} /> 주간 리셋 {until(hw.data.data.nextWeeklyResetUtc, now)}</span>
        </p>
      )}
      {q.isPending ? <Skeleton lines={6} /> : q.isError && !q.data ? <ErrorCard error={q.error} onRetry={() => q.refetch()} /> : total === 0 ? (
        <div className="card muted">아직 확인한 캐릭터가 없습니다. 게임에 접속하면 여기에 모입니다.</div>
      ) : (
        <>
          <section className="card hw-table" aria-label="캐릭터별 숙제">
            <div className="hw-all" style={{ '--hwcols': orderedCells(cellsOf(accounts[0].members[0])).length + custom.columns.length + 1 } as CSSProperties}>
              <div className="hw-row hw-head">
                <span>캐릭터</span>
                {orderedCells(cellsOf(accounts[0].members[0])).map(x => <span key={x.key}>{x.label}</span>)}
                {custom.columns.map(col => (
                  <span key={col.id}><button type="button" className="hw-custom-title" title="눌러서 이름 바꾸기" onClick={() => setRenaming(col)}>{col.title}</button></span>
                ))}
                <span><button type="button" className="hw-custom-add" aria-label="사용자지정 칸 추가" title="사용자지정 칸 추가" onClick={() => void addCustomColumn()}>＋</button></span>
              </div>
              {accounts.map(a => <AccountBoard key={a.id} a={a} onBoss={setBossFor} showName={accounts.length > 1} custom={custom} />)}
            </div>
            <p className="hw-custom-manage small" aria-label="사용자지정 관리">
              <span className="muted">사용자지정</span>
              {custom.columns.map(col => <button key={col.id} type="button" className="btn" title="눌러서 이름 바꾸기" onClick={() => setRenaming(col)}>{col.title}</button>)}
              <button type="button" className="btn" onClick={() => void addCustomColumn()}>＋ 추가</button>
            </p>
          </section>
          <p className="faint small m0">
            칸을 누르면 <b>미완료 ↔ 완료</b>가 바뀝니다(수동 체크).<br />
            <b>사용자지정</b> 칸은 내가 정하는 숙제입니다. 머리글을 누르면 이름을 바꾸고, ＋로 칸을 더합니다. 누르면 켜짐/꺼짐이 바뀌고, <b>매주 월요일 06시</b>에 모두 꺼집니다{custom.nextResetUtc && <> (리셋까지 {until(custom.nextResetUtc, now)})</>}.<br />
            횟수 칸(소환의 결계 7단계, 검은 구멍)은 누를 때마다 <b>0 → 1 → 2 → … → 완료 → 0</b>으로 돕니다. 한 단계 뒤로는 Shift+클릭이나 우클릭입니다.<br />
            검은 구멍은 게임이 알려 준 <b>남은 횟수</b>입니다. 접속하지 않은 캐릭터는 마지막으로 읽은 값입니다.<br />
            어비스는 시즌3·시즌2 중 <b>아무 데나 3곳</b>을 하면 나머지도 완료로 보입니다. 레이드와 어비스는 시즌마다 가장 낮은 난이도의 적정 전투력·압도 마도저항을 채운 캐릭터에게만 보입니다.<br />
            <span className="hw-legend done">✓ 완료</span> <span className="hw-legend todo">○ 미완료(이번 주기에 확인)</span> <span className="hw-legend unknown">· 미확인(아직 확인 전, 미완료로 봅니다)</span> ·
            입장 조건(전투력·레벨·퀘스트)이 안 되는 캐릭터의 칸은 비워 둡니다. 지금 접속한 캐릭터만 실시간이고, 다른 캐릭터는 마지막으로 접속했을 때 본 값입니다.
          </p>
        </>
      )}
      {bossFor && <BossDialog c={bossFor} onClose={() => setBossFor(null)} />}
      {renaming && <CustomTitleDialog col={renaming} canRemove={custom.columns.length > 1} onClose={() => setRenaming(null)} />}
    </>
  );
}

function AccountBoard({ a, onBoss, showName, custom }: { a: AccountGroup; onBoss: (c: CharacterCard) => void; showName: boolean; custom: CustomHomework }) {
  const left = a.members.reduce((n, m) => { const t = tally(cellsOf(m)); return n + t.total - t.done; }, 0);
  return (
    <section className="hw-acct" aria-label={`${a.name} 계정 숙제`}>
      {showName && (
        <div className="hw-acct-h">
          <h3>{a.name} 계정 {a.hasCurrent && <Pill tone="ok">접속 중</Pill>}</h3>
          <span className="small muted">{left === 0 ? '모두 완료' : `남은 숙제 ${left}개`}</span>
        </div>
      )}
      <div className="hw-rows">
        {a.members.map(m => <CharacterRow key={m.key} c={m} onBoss={onBoss} custom={custom} />)}
      </div>
    </section>
  );
}

/** 칸 순서: 묶음(요일던전·길드의뢰·뱅가드 …) 순서대로, 필드 보스는 맨 끝 */
function orderedCells(cells: Cell[]): Cell[] {
  return [...HW_GROUPS.flatMap(g => cells.filter(x => g.cells.some(y => y.id === x.key))), ...cells.filter(x => x.boss)];
}

function CharacterRow({ c, onBoss, custom }: { c: CharacterCard; onBoss: (c: CharacterCard) => void; custom: CustomHomework }) {
  const cells = cellsOf(c);
  const { done, total } = tally(cells);
  const all = done === total;
  const name = charName(c);
  return (
    <div className={`hw-row ${all ? 'all-done' : ''} ${c.isCurrent ? 'current' : ''}`} role="group" aria-label={`${name} 숙제 ${done}/${total} 완료`}>
      <div className="hw-who">
        <JobIcon job={c.job} size={22} />
        <span className="hw-who-t">
          <span className="hw-who-name">{name}{c.isCurrent && <Pill tone="ok">접속 중</Pill>}</span>
          <span className="small muted">{c.job} Lv.{c.level}</span>
        </span>
        <span className={`hw-count num ${all ? 'ok' : ''}`} aria-hidden="true">{done}/{total}</span>
      </div>
      <div className="hw-cells">
        {orderedCells(cells).map(x => <CellView key={x.key} x={x} c={c} onBoss={onBoss} />)}
        {custom.columns.map(col => {
          const on = custom.checks[c.key]?.includes(col.id) ?? false;
          return (
            <button key={col.id} type="button" className={`hw-cell ${on ? 'done' : 'unknown'} btn-cell`} aria-pressed={on} aria-label={`${col.title} ${on ? '켜짐' : '꺼짐'} — 눌러서 ${on ? '끄기' : '켜기'}`} onClick={() => void setCustomCheck(c.key, col.id, !on)}>
              <span className="hw-cell-name">{col.title}</span>
              <span className="hw-cell-state">{on ? <><Icon name="check" size={13} /> 켜짐</> : '○ 꺼짐'}</span>
            </button>
          );
        })}
        <span className="hw-add-spacer" aria-hidden="true" />
      </div>
    </div>
  );
}

/** 칸을 누르면 미완료 ↔ 완료를 바꾼다. 필드 보스는 완료로 바꿀 때 어느 보스인지 고른다. */
function CellView({ x, c, onBoss }: { x: Cell; c: CharacterCard; onBoss: (c: CharacterCard) => void }) {
  if (x.unit != null) return <ValueCell x={x} c={c} />;
  if (x.state === 'locked') return <span className="hw-cell locked" aria-hidden="true" />;   // 이 캐릭터는 입장 불가: 목록에서 빼되 표의 열은 맞춘다
  const done = x.state === 'done';
  const guess = !!x.guess && !done;   // 미션 카운터는 올랐는데 어느 항목인지 못 가렸다
  const stepped = x.steps != null && x.step != null;
  const stepUnit = STEP_UNITS[x.key];
  const checking = !!x.checking && !done;
  const text = checking ? CHECKING_TEXT : x.stepText ?? (stepped ? (stepUnit ? `${x.step}${stepUnit}` : `${x.step}/${x.steps}`) : guess ? (x.guessLabel === '?' ? '?' : '클리어 추정') : x.left != null ? `남은 ${x.left}${leftUnit(x.key)}` : STATE_TEXT[x.state]);
  const otherPc = x.boss && done && !x.note;   // 필드 보스를 다른 곳에서 끝냈고 이름은 모른다
  const checkingTip = checking ? CHECKING_NOTE : undefined;
  const label = `${x.label} ${text}${x.note ? ` (${x.note})` : ''}`;
  const characterKey = c.isCurrent ? undefined : c.key;
  const onClick = (e: MouseEvent<HTMLButtonElement>) => {
    if (stepped) {   // 일부만 했을 수 있어 0→1→2→…→목표(완료)→0. Shift를 누르고 누르면 한 단계 뒤로
      void setHomework(x.toggleId!, { count: e.shiftKey ? prevStep(x.step!) : nextStep(x.step!, x.steps!), characterKey });
      return;
    }
    if (!x.boss) { void setHomework(x.toggleId!, { completed: !done, characterKey }); return; }
    if (!done) { onBoss(c); return; }
    // 완료 → 미완료: 넘긴 보스의 체크를 거둔다 (이름을 모르면 여섯 모두)
    const cleared = BOSSES.filter(b => b.title === x.note);
    for (const b of cleared.length ? cleared : BOSSES) void setHomework(b.id, { completed: false, characterKey });
  };
  return (
    <button type="button" className={`hw-cell ${x.state}${guess || checking ? ' guess' : ''}${SEASON_IDS.has(x.key) ? ' season' : ''} btn-cell`} title={SEASON_IDS.has(x.key) ? SEASON_NOTE : otherPc ? OTHER_PC : checkingTip ?? x.groupNote} aria-pressed={done} onContextMenu={stepped ? (e => { e.preventDefault(); void setHomework(x.toggleId!, { count: prevStep(x.step!), characterKey }); }) : undefined} aria-label={`${label} — 눌러서 ${stepped ? `${nextStep(x.step!, x.steps!)}/${x.steps}회로` : done ? '미완료로' : '완료로'} 바꾸기`} onClick={onClick}>
      <span className="hw-cell-name">{x.label}</span>
      <span className="hw-cell-state">{done ? <Icon name="check" size={13} /> : x.state === 'todo' ? '○' : '·'} {x.note && done ? x.note : otherPc ? '다른 곳' : text}</span>
    </button>
  );
}

/** 사용자지정 칸 이름 바꾸기(와 지우기) */
function CustomTitleDialog({ col, canRemove, onClose }: { col: { id: string; title: string }; canRemove: boolean; onClose: () => void }) {
  const [title, setTitle] = useState(col.title);
  const save = () => { if (title.trim()) void renameCustomColumn(col.id, title); onClose(); };
  return (
    <Dialog title="사용자지정 이름" onClose={onClose}
      actions={<>
        {canRemove && <button type="button" className="btn danger" onClick={() => { void removeCustomColumn(col.id); onClose(); }}>이 칸 지우기</button>}
        <button type="button" className="btn" onClick={onClose}>취소</button>
        <button type="button" className="btn primary" onClick={save} disabled={!title.trim()}>저장</button>
      </>}>
      <input type="text" className="hw-custom-input" autoFocus maxLength={12} value={title} aria-label="사용자지정 이름" onChange={e => setTitle(e.target.value)}
        onKeyDown={e => { if (e.key === 'Enter') save(); }} />
      <p className="small muted m0">모든 캐릭터에 같은 이름으로 보입니다(최대 12자). 지우면 켜 둔 기록도 함께 지워집니다.</p>
    </Dialog>
  );
}

/** 필드 보스: 하나만 넘기면 된다. 이번 주에 넘긴 보스를 고른다. */
function BossDialog({ c, onClose }: { c: CharacterCard; onClose: () => void }) {
  const characterKey = c.isCurrent ? undefined : c.key;
  return (
    <Dialog title={`필드 보스 (주 1회, 택1) — ${charName(c)}`} onClose={onClose}
      actions={<button type="button" className="btn" onClick={onClose}>닫기</button>}>
      <p className="small muted m0">이번 주에 넘긴 보스를 고르세요. 하나만 넘기면 됩니다.</p>
      <div className="hw-boss-list">
        {BOSSES.map(b => (
          <button key={b.id} type="button" className="btn" onClick={() => { void setHomework(b.id, { completed: true, characterKey }); onClose(); }}>{b.title}</button>
        ))}
      </div>
    </Dialog>
  );
}

/**
 * 손으로 입력하는 수치 칸(드릴 랭킹): 처음엔 `-`이고, 누르면 그 자리에서 순위를 입력한다.
 * Enter나 다른 곳을 누르면 저장해 `✓ N위`(완료)로 보이고, 비우거나 0이면 다시 `-`이다. Esc는 입력을 버린다.
 */
function ValueCell({ x, c }: { x: Cell; c: CharacterCard }) {
  return <RankCell x={x} c={c} />;
}

/** 드릴 랭킹: 눌러서 순위를 직접 입력한다 */
function RankCell({ x, c }: { x: Cell; c: CharacterCard }) {
  const characterKey = c.isCurrent ? undefined : c.key;
  const done = x.state === 'done' && (x.value ?? 0) > 0;
  const [editing, setEditing] = useState(false);
  const [draft, setDraft] = useState('');
  const skip = useRef(false);   // Esc로 버릴 때 blur가 저장하지 않게 한다
  const start = () => { setDraft(done ? String(x.value) : ''); skip.current = false; setEditing(true); };
  const commit = () => {
    setEditing(false);
    if (skip.current) return;
    const n = Math.min(MAX_VALUE, Math.max(0, Math.floor(Number(draft) || 0)));
    if (n !== (done ? x.value : 0)) void setHomework(x.toggleId!, { count: n, characterKey });
  };
  if (!editing) {
    return (
      <button type="button" className={`hw-cell ${done ? 'done' : 'unknown'} btn-cell value-cell`} title={SEASON_NOTE} aria-label={`${x.label} ${done ? `${x.value}${x.unit}` : '입력 전'} — 눌러서 ${x.unit === '층' ? '층 수' : '순위'} 입력`} onClick={start}>
        <span className="hw-cell-name">{x.label}</span>
        <span className="hw-cell-state">{done ? <><Icon name="check" size={13} /> {x.value}{x.unit}</> : '-'}</span>
      </button>
    );
  }
  return (
    <div className={`hw-cell ${done ? 'done' : 'unknown'} value-cell editing`} title={SEASON_NOTE}>
      <span className="hw-cell-name">{x.label}</span>
      <span className="hw-cell-state">
        <input type="number" inputMode="numeric" min={0} max={MAX_VALUE} autoFocus value={draft} aria-label={`${x.label} ${x.unit === '층' ? '층 수' : '순위'} 입력`}
          onChange={e => setDraft(e.target.value)} onBlur={commit}
          onKeyDown={e => { if (e.key === 'Enter') e.currentTarget.blur(); else if (e.key === 'Escape') { skip.current = true; e.currentTarget.blur(); } }} />{x.unit}
      </span>
    </div>
  );
}
