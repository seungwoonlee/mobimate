import { QueryClientProvider } from '@tanstack/react-query';
import { render, screen } from '@testing-library/react';
import { vi } from 'vitest';
import { queryClient } from '../lib/queryClient';
import { StockView } from './stock';

// 2027-01-02 승운: 거래소 시세 조회가 게임을 멈춰(30개에 0.7초) 모두 뺐다. 기본 정렬은 이름순
describe('재료 현황', () => {
  afterEach(() => { queryClient.clear(); vi.unstubAllGlobals(); });

  it('기본은 이름순이고 거래소 가격을 보이거나 묻지 않는다', () => {
    const fetch = vi.fn(async () => new Response('{}', { headers: { 'content-type': 'application/json' } }));
    vi.stubGlobal('fetch', fetch);
    const row = (name: string, total: number) => ({ name, category: '시험', total, account: total, holders: [] });
    const data = { currentAccount: 'a', accounts: [{ id: 'a', characters: [], rows: [row('하늘 시험재료', 9), row('가람 시험재료', 1), row('나무 시험재료', 5)] }], prefs: { targets: {} }, favorites: [] };
    queryClient.setQueryData(['stock'], { data });
    render(<QueryClientProvider client={queryClient}><StockView /></QueryClientProvider>);

    expect((screen.getByLabelText('정렬 순서') as HTMLSelectElement).value).toBe('name');
    const names = [...document.querySelectorAll('.stock-name')].map(e => e.textContent!);
    expect(names.filter(n => n.endsWith('시험재료'))).toEqual(['가람 시험재료', '나무 시험재료', '하늘 시험재료']);
    expect(names).toEqual([...names].sort((a, b) => a.localeCompare(b, 'ko')));
    expect(screen.queryByText(/거래소/)).toBeNull();
    expect(fetch.mock.calls.filter(c => String((c as unknown[])[0]).includes('prices'))).toEqual([]);
  });
});
