import { api, ApiError } from '../api/http';
import { keys } from '../api/queries';
import { queryClient } from './queryClient';
import { isOffline, useUi } from '../state/ui';
import { runExclusive } from './busy';
import { STEP_GOALS, VALUE_UNITS, MAX_VALUE } from './homeworkSteps';
import type { Characters, CustomHomework, Envelope, HomeworkBoard, Inventory, Life } from '../api/types';

const toast = (m: string, l?: 'ok' | 'warn' | 'danger' | 'info') => useUi.getState().toast(m, l);

/** 끊긴 동안에는 조작을 보내지 않는다. 보냈는지 헷갈리지 않게 알린다 (FR-MB-12). */
function blockedOffline(): boolean {
  if (!isOffline(useUi.getState())) return false;
  toast('PC와 연결이 끊겨 보내지 않았습니다. 다시 연결되면 눌러 주세요.', 'warn');
  return true;
}
const msg = (e: unknown) => (e instanceof ApiError ? e.message : '요청이 실패했습니다.');

/** 긴급 정지 (FR-AC-01): 확인 없이 바로 보낸다. 결과 토스트는 서버가 SSE로도 보낸다. */
export async function stopAction() {
  // 안전 기능이라 끊김 표시 중에도 막지 않고 보낸다. SSE만 끊기고 HTTP는 살아 있을 수 있다 (FR-AC-01, FR-MB-12 예외).
  const offline = isOffline(useUi.getState());
  try {
    await api.post('/api/actions/stop');
    toast('행동 정지를 요청했습니다', 'danger');
  } catch (e) {
    toast(offline ? '행동 정지를 보내지 못했습니다 · PC와 연결이 끊겨 있습니다. 게임에서 직접 멈춰 주세요.' : `행동 정지 실패: ${msg(e)}`, 'warn');
  }
}

/** 가공물 수거 (FR-DT-05). 이름이 없으면 완료된 첫 작업. 수거 중에는 다시 보내지 않는다(busy 'collect'). */
export async function collect(name?: string): Promise<boolean> {
  return (await runExclusive('collect', () => collectOne(name))) ?? false;
}

async function collectOne(name?: string): Promise<boolean> {
  if (blockedOffline()) return false;
  try {
    const r = await api.post<{ collected: string }>('/api/actions/collect', name ? { displayName: name } : {});
    toast(`${r.data.collected} 수거했습니다`, 'ok');
    return true;
  } catch (e) {
    toast(e instanceof ApiError && e.code === 'NOTHING_TO_COLLECT' ? '완료된 가공물이 없습니다' : `수거 실패: ${msg(e)}`, 'warn');
    return false;
  } finally {
    void queryClient.invalidateQueries({ queryKey: keys.life });
    void queryClient.invalidateQueries({ queryKey: keys.overview });
    void queryClient.invalidateQueries({ queryKey: keys.homework });
  }
}

/**
 * 시설마다 하나씩만 고른다: 게임의 수거 명령은 "그 시설의 완료된 가공물 전부"를 한 번에 거둔다.
 * 같은 시설의 두 번째 이름으로 또 보내면 거둘 게 없어 실패로 보이고, 이동 때문에 시간도 두 배가 든다.
 * 시설을 모르는 이름은 그대로 둔다.
 */
export function onePerFacility(names: string[], works: { name: string; facility?: string }[] | undefined): string[] {
  const seen = new Set<string>();
  return names.filter(n => {
    const f = works?.find(w => w.name === n)?.facility;
    if (!f) return true;
    if (seen.has(f)) return false;
    seen.add(f);
    return true;
  });
}

/** 완료된 가공물을 모두 수거한다 (퀵 액션 📥). 시설마다 한 번씩 차례로 보낸다. */
export async function collectAll(names: string[]): Promise<boolean> {
  if (!names.length) { toast('완료된 가공물이 없습니다', 'info'); return false; }
  const works = queryClient.getQueryData<Envelope<Life>>(keys.life)?.data.works ?? undefined;
  const picks = onePerFacility(names, works);
  return (await runExclusive('collect', async () => {
    let any = false;
    for (const n of picks) any = (await collectOne(n)) || any;
    return any;
  })) ?? false;
}

/** 채집 시작 (FR-DT-07·08): 202로 바로 돌아오고 결과는 SSE "gather"로 온다. */
export async function startGather(name: string, count: number | null): Promise<boolean> {
  return (await runExclusive('gather', () => startGatherOnce(name, count))) ?? false;
}

async function startGatherOnce(name: string, count: number | null): Promise<boolean> {
  if (blockedOffline()) return false;
  try {
    await api.post('/api/actions/gather', { displayName: name, count: count ?? undefined });
    toast(`${name} 채집을 시작했습니다${count ? ` · 목표 ${count}개` : ''}`, 'info');
    return true;
  } catch (e) {
    toast(`채집을 시작하지 못했습니다: ${msg(e)}`, 'warn');
    return false;
  }
}

/** 채집 큐 시작: 고른 재료를 순서대로 목표 수량(count)만큼 채집한다. 서버가 이어서 진행하고 결과는 SSE "gather"로 온다. */
export async function startGatherQueue(items: { name: string; count: number }[]): Promise<boolean> {
  return (await runExclusive('gather', async () => {
    if (blockedOffline()) return false;
    try {
      await api.post('/api/actions/gather/queue', { items: items.map(i => ({ displayName: i.name, count: i.count })) });
      toast(items.length > 1 ? `채집을 시작했습니다 · ${items.length}종을 순서대로` : `${items[0]?.name} 채집을 시작했습니다 · 목표 ${items[0]?.count}개`, 'info');
      return true;
    } catch (e) {
      toast(`채집을 시작하지 못했습니다: ${msg(e)}`, 'warn');
      return false;
    }
  })) ?? false;
}

/**
 * 즐겨찾기 켜기·끄기 (FR-DT-15·21): 가방 아이템 / 채집물. 이름 기준이라 같은 이름은 모두 바뀐다.
 * 화면은 먼저 바꾸고(낙관적 갱신) 서버 저장이 실패하면 되돌린다.
 */
export async function setFavorite(kind: 'items' | 'gather', name: string, favorite: boolean): Promise<void> {
  if (blockedOffline()) return;
  const apply = (value: boolean) => {
    if (kind === 'items') {
      queryClient.setQueryData<Envelope<Inventory>>(keys.inventory, old => old && { ...old, data: { ...old.data, items: old.data.items.map(i => (i.name === name ? { ...i, favorite: value } : i)) } });
    } else {
      queryClient.setQueryData<Envelope<Life>>(keys.life, old => old && { ...old, data: { ...old.data, gatherables: old.data.gatherables?.map(g => (g.name === name ? { ...g, favorite: value } : g)) ?? null } });
    }
  };
  apply(favorite);
  try {
    await api.put(`/api/favorites/${kind}`, { name, favorite });
  } catch (e) {
    apply(!favorite);
    toast(`즐겨찾기를 저장하지 못했습니다: ${msg(e)}`, 'warn');
  }
}

/** 숙제 수동 설정 (FR-HW-08): 뒤집기가 아니라 목표 상태를 보낸다. */
let homeworkInFlight = 0;

/** characterKey가 없으면 지금 접속한 캐릭터, 있으면 그 캐릭터의 숙제를 수동으로 고친다 */
export async function setHomework(id: string, body: { completed?: boolean; count?: number; characterKey?: string }) {
  if (blockedOffline()) return;
  // 낙관적 갱신: 연달아 눌러도 다음 목표 상태를 최신 값에서 계산하게 한다.
  // 진행 중인 재조회는 취소한다(늦게 온 옛 값이 낙관적 값을 덮지 않게). 신선도 시각은 서버 확인 전이므로 그대로 둔다.
  await queryClient.cancelQueries({ queryKey: keys.homework });
  const updatedAt = queryClient.getQueryState(keys.homework)?.dataUpdatedAt;
  homeworkInFlight++;
  // 캐릭터별 숙제 현황(숙제 화면)도 바로 바꿔 보인다
  const steps = STEP_GOALS[id];   // 여러 번 해야 끝나는 숙제(뱅가드 3회): 횟수로 지정하고, 목표 횟수에 닿아야 완료다
  const stepCount = steps && body.count !== undefined ? Math.min(steps, Math.max(0, body.count)) : undefined;
  const valued = id in VALUE_UNITS && body.count !== undefined ? Math.min(MAX_VALUE, Math.max(0, Math.floor(body.count))) : undefined;   // 수치 입력 칸(랭킹)
  if (body.completed !== undefined || stepCount !== undefined || valued !== undefined) {
    queryClient.setQueryData<Envelope<Characters>>(keys.characters, old => old && {
      ...old,
      data: {
        ...old.data,
        accounts: old.data.accounts.map(a => ({
          ...a,
          members: a.members.map(m => (body.characterKey ? m.key === body.characterKey : m.isCurrent)
            ? {
              ...m,
              homework: m.homework.map(h => {
                if (h.id !== id) return h;
                if (valued !== undefined) return { ...h, state: valued > 0 ? 'done' as const : 'unknown' as const, value: valued > 0 ? valued : null };
                if (stepCount !== undefined) return { ...h, state: stepCount >= steps! ? 'done' as const : 'todo' as const, remaining: stepCount >= steps! ? null : steps! - stepCount };
                return { ...h, state: body.completed ? 'done' as const : 'todo' as const, remaining: steps ? (body.completed ? null : steps) : h.remaining };
              }),
            }
            : m),
        })),
      },
    });
  }
  if (!body.characterKey) queryClient.setQueryData<Envelope<HomeworkBoard>>(keys.homework, old => old && {
    ...old,
    data: {
      ...old.data,
      cards: old.data.cards.map(c => {
        if (c.id !== id) return c;
        if (stepCount !== undefined) {   // 횟수로 지정한 숙제: 목표 횟수 전에는 미완료(남은 횟수만 줄어든다)
          const done = stepCount >= steps!;
          return { ...c, count: c.goal === steps ? stepCount : done ? c.goal : 0, isDone: done, status: done ? 'manualDone' as const : 'pending' as const, suggestion: null, remaining: done ? null : steps! - stepCount };
        }
        const count = body.count ?? (body.completed ? c.goal : body.completed === false ? 0 : c.count);
        const done = body.count !== undefined ? count >= c.goal : !!body.completed;
        return { ...c, count, isDone: done, status: done ? 'manualDone' as const : 'pending' as const, suggestion: null };
      }),
    },
  }, { updatedAt });
  try {
    await api.put(`/api/homework/${encodeURIComponent(id)}`, body);
  } catch (e) {
    toast(`숙제를 바꾸지 못했습니다: ${msg(e)}`, 'warn');
  } finally {
    // 마지막 체크가 끝났을 때만 서버 값으로 맞춘다(중간 재조회가 연속 입력을 되돌리지 않게)
    if (--homeworkInFlight === 0) {
      void queryClient.invalidateQueries({ queryKey: keys.homework });
      void queryClient.invalidateQueries({ queryKey: keys.overview });
      void queryClient.invalidateQueries({ queryKey: keys.characters });   // 숙제 화면은 캐릭터별 현황을 쓴다
    }
  }
}

export async function resetHomework(scope: 'character' | 'characterAndAccount') {
  await runExclusive('hw-reset', () => resetHomeworkOnce(scope));
}

async function resetHomeworkOnce(scope: 'character' | 'characterAndAccount') {
  try {
    await api.post('/api/homework/reset', { scope });
    toast('이번 주기 체크를 모두 지웠습니다', 'ok');
  } catch (e) {
    toast(`초기화하지 못했습니다: ${msg(e)}`, 'warn');
  } finally {
    void queryClient.invalidateQueries({ queryKey: keys.homework });
    void queryClient.invalidateQueries({ queryKey: keys.overview });
    void queryClient.invalidateQueries({ queryKey: keys.characters });
  }
}

/** 나이트메어 드릴 점수(구역·랭킹)만 모든 캐릭터에서 지운다 (시즌이 바뀔 때). 호출 전에 확인 대화상자를 띄운다. */
export const resetDrillAll = async () => {
  const name = '나이트메어 드릴';
  await runExclusive('hw-reset-drill', async () => {
    try {
      const r = await api.post<{ characters: number }>('/api/homework/reset-drill', {});
      toast(r.data.characters > 0 ? `${name}를 ${r.data.characters}개 캐릭터에서 초기화했습니다` : `초기화할 ${name} 기록이 없습니다`, 'ok');
    } catch (e) {
      toast(`초기화하지 못했습니다: ${msg(e)}`, 'warn');
    } finally {
      void queryClient.invalidateQueries({ queryKey: keys.homework });
      void queryClient.invalidateQueries({ queryKey: keys.overview });
      void queryClient.invalidateQueries({ queryKey: keys.characters });
    }
  });
}

/** 계정 재료 현황의 목표 개수(0이면 지운다) */
export async function setStockTarget(name: string, target: number): Promise<void> {
  if (blockedOffline()) return;
  try {
    await api.put('/api/stock/target', { name, target });
    await queryClient.invalidateQueries({ queryKey: keys.stock });
  } catch (e) {
    toast(`목표를 저장하지 못했습니다: ${msg(e)}`, 'warn');
  }
}

/** 숙제 탭 사용자지정 칸: 서버가 돌려준 최신 목록으로 바로 바꿔 보인다 */
async function customCall(run: () => Promise<{ data: CustomHomework }>, fail: string) {
  if (blockedOffline()) return;
  try {
    queryClient.setQueryData(keys.customHomework, await run().then(r => ({ data: r.data, fetchedAt: new Date().toISOString() })));
  } catch (e) {
    toast(`${fail}: ${msg(e)}`, 'warn');
    void queryClient.invalidateQueries({ queryKey: keys.customHomework });
  }
}
export const addCustomColumn = () => customCall(() => api.post<CustomHomework>('/api/custom-homework/columns'), '추가하지 못했습니다');
export const renameCustomColumn = (id: string, title: string) => customCall(() => api.put<CustomHomework>(`/api/custom-homework/columns/${id}`, { title }), '이름을 바꾸지 못했습니다');
export const removeCustomColumn = (id: string) => customCall(() => api.del<CustomHomework>(`/api/custom-homework/columns/${id}`), '지우지 못했습니다');
export function setCustomCheck(characterKey: string, id: string, on: boolean) {
  // 낙관적 갱신: 켜짐을 바로 보이고, 실패하면 다시 읽는다
  queryClient.setQueryData<Envelope<CustomHomework>>(keys.customHomework, old => old && ({ ...old, data: { ...old.data, checks: { ...old.data.checks, [characterKey]: [...(old.data.checks[characterKey] ?? []).filter(x => x !== id), ...(on ? [id] : [])] } } }));
  return customCall(() => api.put<CustomHomework>('/api/custom-homework/checks', { characterKey, id, on }), '저장하지 못했습니다');
}

/** 비매너 찜 넣기·고치기·빼기 (FR-DT-36) */
async function rudeCall(run: () => Promise<unknown>, done: string) {
  if (blockedOffline()) return;
  try { await run(); toast(done, 'info'); } catch (e) { toast(`비매너 찜을 바꾸지 못했습니다: ${msg(e)}`, 'warn'); }
  void queryClient.invalidateQueries({ queryKey: keys.nearby });
  void queryClient.invalidateQueries({ queryKey: keys.overview });
}
export const addRude = (p: { realm?: string; living: number; attract: number; job: string; title: string | null }, memo: string) =>
  rudeCall(() => api.post('/api/rude', { realm: p.realm, living: p.living, attract: p.attract, job: p.job, title: p.title, memo }), '비매너로 찜했어요');
/** now를 주면 같은 사람이라고 확인한 것이라 지금 생활력·매력으로 맞춘다 */
export const updateRude = (id: string, memo: string, count: number, now?: { living: number; attract: number }) =>
  rudeCall(() => api.put(`/api/rude/${id}`, { memo, count, living: now?.living ?? 0, attract: now?.attract ?? 0 }), `비매너 찜을 저장했어요${count > 1 ? ` (x${count})` : ''}`);
export const removeRude = (id: string) => rudeCall(() => api.del(`/api/rude/${id}`), '비매너 찜을 뺐어요');

/** 주변 탭: 이 사람(서버·직업·칭호)을 오토 이력에 넣거나 뺀다 */
export async function setAutoHistory(p: { realm: string; job: string; title: string }, on: boolean) {
  if (blockedOffline()) return;
  try {
    await api.put('/api/auto-history', { realm: p.realm, job: p.job, title: p.title, on });
    toast(on ? '오토 이력에 넣었어요. 다음 판부터 옅게 표시해요' : '오토 이력에서 뺐어요', 'info');
  } catch (e) {
    toast(`오토 이력을 바꾸지 못했습니다: ${msg(e)}`, 'warn');
  }
  void queryClient.invalidateQueries({ queryKey: keys.nearby });
}
