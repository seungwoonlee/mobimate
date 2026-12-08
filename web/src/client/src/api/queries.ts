import { useQuery, type UseQueryOptions } from '@tanstack/react-query';
import { api } from './http';
import type {
  Characters, CharacterView, Currencies, CustomHomework, Cutoffs, Envelope, Header, HomeworkBoard, Inventory, Life, Stock, Meta, Nearby, Overview, RankingSetup, Rankings, Status, SttStatus,
} from './types';

/** 쿼리 키 (상세설계 §4.3). SSE 이벤트가 이 키들을 무효화한다. */
export const keys = {
  header: ['header'] as const,
  overview: ['overview'] as const,
  character: ['character'] as const,
  inventory: ['inventory'] as const,
  stock: ['stock'] as const,
  currencies: ['currencies'] as const,
  life: ['life'] as const,
  nearby: ['nearby'] as const,
  cutoffs: ['cutoffs'] as const,
  homework: ['homework'] as const,
  customHomework: ['customHomework'] as const,
  meta: ['meta'] as const,
  status: ['status'] as const,
  settings: ['settings'] as const,
  characters: ['characters'] as const,
  rankings: ['rankings'] as const,
};

function q<T>(key: readonly string[], path: string, opts?: Partial<UseQueryOptions<Envelope<T>>>) {
  return useQuery<Envelope<T>>({ queryKey: key, queryFn: ({ signal }) => api.get<T>(path, signal), ...opts });
}

export const useHeader = () => q<Header>(keys.header, '/api/header');
export const useOverview = () => q<Overview>(keys.overview, '/api/overview');
export const useCharacter = () => q<CharacterView>(keys.character, '/api/character');
export const useInventory = () => q<Inventory>(keys.inventory, '/api/inventory');
export const useStock = () => q<Stock>(keys.stock, '/api/stock', { refetchInterval: 60_000 });
export const useCurrencies = () => q<Currencies>(keys.currencies, '/api/currencies');
/** 캐릭터별 재화(마지막으로 읽은 값). 키가 ['currencies', …]라 재화를 새로 읽으면 같이 갱신된다 */
export const useCharacterWallets = () => q<{ characters: CharWallets; storage: CharWallets }>([...keys.currencies, 'by-character'], '/api/currencies/by-character');
export const useLife = () => q<Life>(keys.life, '/api/life');
/** 레이드·어비스 안(오토 의심 감시 중)이면 2초마다 새로 받는다: 그 밖에는 화면의 적응형 갱신(15~30초)에 맡긴다. 상단 바는 서버가 밀어 줘서 빨리 바뀌는데 파티만 한참 뒤에 갱신되던 것을 맞춘다. */
export const useNearby = (enabled = true) => {
  const watching = useHeader().data?.data.autoWatching === true;
  return q<Nearby>(keys.nearby, '/api/nearby', { enabled, refetchInterval: watching ? 2000 : false });
};
export const useCutoffs = () => q<Cutoffs>(keys.cutoffs, '/api/cutoffs');
export const useCustomHomework = () => q<CustomHomework>(keys.customHomework, '/api/custom-homework');
export const useHomework = () => q<HomeworkBoard>(keys.homework, '/api/homework');
export const useMeta = () => q<Meta>(keys.meta, '/api/meta', { staleTime: 30_000 });
export const useStatus = () => q<Status>(keys.status, '/api/status');
export const useCharacters = () => q<Characters>(keys.characters, '/api/characters');
export const useRankings = () => q<Rankings>(keys.rankings, '/api/rankings');
export const useRankingSetup = (enabled: boolean) => q<RankingSetup>(['rankings', 'setup'], '/api/rankings/setup', { enabled, staleTime: Infinity });

// ── S5 ──
import type { AiInstall, ChatLogEntry, CustomPersona, Engines, Session, Settings } from './types';
import { session } from './http';
import type { CharWallets } from '../lib/currencyTable';

export const keys5 = {
  chatLog: ['chatLog'] as const,
  personas: ['personas'] as const,
  engines: ['engines'] as const,
  session: ['session'] as const,
  stt: ['stt'] as const,
  aiInstall: ['aiInstall'] as const,
};

/** 음성 입력은 게임 PC에서만 쓴다: 폰·태블릿(LAN)은 서버가 거절하므로 조회하지 않는다 */
export const useSttStatus = (enabled = true) => q<SttStatus>(keys5.stt, '/api/stt/status', { staleTime: 30_000, enabled });
export const useChatLog = () => q<ChatLogEntry[]>(keys5.chatLog, '/api/chat/game/log');
export const usePersonas = () => q<CustomPersona[]>(keys5.personas, '/api/personas', { staleTime: 60_000 });
export const useAiInstall = (enabled = true) => q<AiInstall>(keys5.aiInstall, '/api/ai/install', { staleTime: 30_000, enabled });
export const useEngines = () => q<Engines>(keys5.engines, '/api/ai/engines', { staleTime: 60_000 });
export const useSettings = () => q<Settings>(keys.settings, '/api/settings', { staleTime: 60_000 });
export const useSession = () => useQuery<Session>({ queryKey: keys5.session, queryFn: () => session(), staleTime: Infinity });
