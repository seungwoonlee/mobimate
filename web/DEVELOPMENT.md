# MobiMate Web 개발 안내

브랜치는 `main` 하나입니다. 작업 브랜치(`feat/…`, `fix/…`, `docs/…`)에서 고친 뒤 `main`에 병합합니다.

## 준비물

- Windows 10/11 x64, .NET 8 SDK, Node.js, Microsoft Edge(E2E용)
- 게임이 없어도 됩니다. 테스트는 가짜 CLI(`web/tools/FakeCli`)를 씁니다.

## 폴더

| 경로 | 내용 |
|---|---|
| `web/MobiMate.Web.sln` | 솔루션 (Core · 서버 · 가짜 CLI · 테스트) |
| `web/src/MobiMate.Core` | 게임 규칙과 계산: CLI 호출, 숙제 판정, 저장, AI 엔진 |
| `web/src/MobiMate.Web` | 로컬 서버: API, 감시, 음성 입력, LAN, 트레이 |
| `web/src/client` | 화면 (Vite + React + TypeScript). E2E는 `e2e/` |
| `web/tests` | xUnit 테스트 |
| `web/tools` | 가짜 CLI, CLI 조사(`CliResearch`), 오토 의심 기준 점검(`AutoReplay`), 아이콘 생성, 저장 폴더 동시 쓰기 시험 |
| `tools/deploy.ps1` | 이 PC에 배포하는 스크립트 |

문서는 [요구사양서](REQUIREMENTS.md), [상세설계서](DESIGN.md), [구조도](design/architecture.html), [실기 점검표](실기점검-체크리스트.md)가 있습니다.

## 빌드와 테스트

화면을 먼저 빌드합니다. 서버 빌드가 `web/src/client/dist`를 dll 안에 넣기 때문입니다.

```powershell
cd web/src/client
npm ci
npm run build
cd ../../..
dotnet build web/MobiMate.Web.sln
```

| 테스트 | 명령 | 실행 위치 |
|---|---|---|
| 서버·Core | `dotnet test web/MobiMate.Web.sln` | 저장소 루트 |
| 화면 단위 테스트 | `npm test` | `web/src/client` |
| 타입 검사 | `npm run typecheck` | `web/src/client` |
| E2E·접근성 | `npm run e2e` | `web/src/client` |

### E2E

`npm run e2e`는 화면 빌드 → 서버 빌드 → 테스트 순서로 돕니다. 이미 둘 다 빌드했으면 `npm run e2e:only`를 씁니다. 순서가 바뀌면 옛 화면으로 테스트됩니다.

- 설치된 Edge로 화면 크기 10종(반쪽 FHD·QHD, PC, 태블릿, 폴더블, 폰)을 검사합니다. 접근성(axe)은 PC와 아이폰 크기에서 봅니다.
- 서버는 가짜 CLI와 임시 저장 폴더로 자동으로 뜹니다. 실제 전역 단축키는 등록하지 않습니다.
- 한 크기만 돌리려면 `npx playwright test --project=pc-1440`을 씁니다.
- 여러 개를 동시에 돌릴 때는 프로세스마다 `E2E_PORT`를 다르게 줍니다. 포트가 같으면 서로의 서버를 끕니다.
- Safari 엔진은 `npx playwright install webkit`을 한 번 실행한 뒤 `E2E_WEBKIT=1`을 붙입니다.

### 화면 개발

`npm run dev`(포트 5173)는 `/api`를 `http://127.0.0.1:17800`으로 넘깁니다. 주소는 환경변수 `MOBIMATE_SERVER`로 바꿉니다.

## 실행 옵션

명령줄에서 `--MobiMate:이름=값`으로 줍니다. 전체 목록은 `src/MobiMate.Web/Hosting/MobiMateOptions.cs`에 있습니다.

| 이름 | 기본값 | 뜻 |
|---|---|---|
| `Port` | 17800 | 접속 포트 |
| `StorageDir` | `%APPDATA%\MobiMateWeb` | 저장 폴더. 시험할 때는 꼭 임시 폴더로 바꿉니다 |
| `CliPath` | 자동 | 게임 CLI 경로. 가짜 CLI를 쓸 때 지정합니다 |
| `OpenBrowser` | true | 끄면 기동 때도 게임이 켜질 때도 브라우저를 열지 않습니다 |
| `GameProcessCheck` | true | 끄면 게임 프로세스를 보지 않고 CLI 응답만으로 연결을 판정합니다 |
| `SingleInstance` | true | 끄면 여러 개를 동시에 띄울 수 있습니다 |

## 배포

```powershell
powershell -File tools\deploy.ps1
```

실행 중인 앱을 종료하고, `V:\workspace\MobiMate\MobiMateWeb.exe`를 덮어쓴 뒤 다시 실행합니다. `-NoLaunch`를 붙이면 실행하지 않습니다. 경로는 스크립트에 고정돼 있습니다.

배포물만 만들려면 `dotnet publish web/src/MobiMate.Web -c Release -o web/dist`를 씁니다. 화면까지 빌드해 단일 exe와 zip을 만듭니다. .NET 런타임이 들어 있어 받는 PC에 따로 설치할 것이 없습니다.

릴리스에는 배포한 `MobiMateWeb.exe`와 `allow-lan-firewall.bat`을 그대로 올립니다.

## 저장 데이터

- 웹앱은 `%APPDATA%\MobiMateWeb`에 저장합니다. 첫 실행 때 비어 있으면 옛 데스크톱판(`%APPDATA%\MobiMate`)의 기록을 복사해 오고, 그 폴더에는 쓰지 않습니다.
- `homework_records.json`, `accounts.json`, `character_snapshots.json`, `character_history_db.json`은 숙제 앱(`hw/`)과 같이 씁니다. 형식을 바꾸면 `hw/`의 Core에도 반영해야 합니다.

## 지킬 것

- 게임 정보는 공식 CLI로만 얻습니다. 패킷 캡처, 메모리 읽기, 입력 흉내는 하지 않습니다.
- CLI를 자주 부르면 게임이 끊길 수 있습니다. 새 기능이 호출 횟수를 늘리지 않는지 확인합니다.
