import { QueryClientProvider } from '@tanstack/react-query';
import { fireEvent, render, screen, within } from '@testing-library/react';
import { vi } from 'vitest';
import { queryClient } from '../lib/queryClient';
import type { MissingPlayer } from '../api/types';
import { useUi } from '../state/ui';
import { NearbyView } from './inventory';

const left: MissingPlayer = { reason: 'deserter', job: '빙결술사', realm: '데이안', level: 100, combatScore: 118794, title: '냉혈', seconds: 40, intensity: 1, living: 44000, attract: 40000 };
const show = (m: MissingPlayer, where: 'missing' | 'recent' = 'missing') => {
  const data = { count: 0, myCombatScore: 1, myRealm: '아이라', players: [], [where]: [m], rudeList: [] };
  vi.stubGlobal('fetch', vi.fn(async (url: string) => new Response(JSON.stringify({ ok: true, data: String(url).includes('nearby') ? data : {} }), { headers: { 'content-type': 'application/json' } })));
  queryClient.setQueryData(['nearby'], { ok: true, data });
  render(<QueryClientProvider client={queryClient}><NearbyView /></QueryClientProvider>);
  return within(screen.getByRole('listitem'));
};

// 2027-01-02 승운 요청: 탈주 의심으로 아래에 따로 보이는 사람도 그 자리에서 비매너로 찜한다
describe('한동안 안 보이는 사람의 비매너 찜', () => {
  // jsdom에는 dialog 여닫기가 없다
  beforeEach(() => { HTMLDialogElement.prototype.showModal = function () { this.open = true; }; HTMLDialogElement.prototype.close = function () { this.open = false; }; });
  afterEach(() => { queryClient.clear(); vi.unstubAllGlobals(); });

  it('버튼을 누르면 그 사람의 찜 창이 열린다', () => {
    fireEvent.click(show(left).getByRole('button', { name: '비매너 찜' }));
    expect(screen.getByText('데이안 · 빙결술사 · 냉혈')).toBeTruthy();
  });

  it('이미 찜한 사람은 배지와 횟수·수정 버튼을 보인다', () => {
    const row = show({ ...left, rude: { id: 'a', memo: '보스 앞 탈주', realm: '데이안', job: '빙결술사', title: '냉혈', markedAt: '2027-01-01T00:00:00Z', count: 2, unsure: false } });
    expect(row.getByText(/비매너 x2/)).toBeTruthy();
    expect(row.getByText('보스 앞 탈주')).toBeTruthy();
    expect(row.getByRole('button', { name: '또 비매너' })).toBeTruthy();
    expect(row.getByRole('button', { name: '찜 수정' })).toBeTruthy();
  });

  it('생활력·매력을 못 읽은 사람은 다시 알아볼 수 없어 버튼이 없다', () => {
    expect(show({ ...left, living: 0 }).queryByRole('button')).toBeNull();
  });

  it('던전에서 나온 뒤에도 최근 만난 사람을 찜한다', () => {
    const row = show({ ...left, reason: undefined }, 'recent');
    expect(screen.getByText('최근 던전에서 만난 사람')).toBeTruthy();
    expect(row.queryByText(/의심|안 보임/)).toBeNull();
    fireEvent.click(row.getByRole('button', { name: '비매너 찜' }));
    expect(screen.getByText('데이안 · 빙결술사 · 냉혈')).toBeTruthy();
  });
});

describe('입장 경고', () => {
  it('서버가 정한 시간 동안 떠 있는다', () => {
    vi.useFakeTimers();
    useUi.getState().toast('비매너로 찜한 사람을 만났어요', 'danger', 30);
    vi.advanceTimersByTime(29_000);
    expect(useUi.getState().toasts).toHaveLength(1);
    vi.advanceTimersByTime(1_000);
    expect(useUi.getState().toasts).toHaveLength(0);
    vi.useRealTimers();
  });
});
