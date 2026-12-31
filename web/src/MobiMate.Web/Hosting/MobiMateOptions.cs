using System.Security.Cryptography;

namespace MobiMate.Web.Hosting;

/// <summary>서버 설정 (구성 섹션 "MobiMate"). 테스트는 이 값을 바꿔 임시 폴더·가짜 CLI를 쓴다.</summary>
public sealed class MobiMateOptions
{
    public const string Section = "MobiMate";

    /// <summary>웹앱 저장 폴더. 기본 %APPDATA%\MobiMateWeb (NFR-13).</summary>
    public string StorageDir { get; set; } = SnapshotManager.DefaultStorageDirectory;

    /// <summary>WPF판 저장 폴더(가져오기 원본, 읽기 전용). 비우면 가져오지 않는다.</summary>
    public string? WpfStorageDir { get; set; } = SnapshotManager.WpfStorageDirectory;

    /// <summary>게임 CLI 경로. 비우면 설정 파일 → 환경변수 → 기본 경로 순으로 정한다.</summary>
    public string? CliPath { get; set; }

    public int Port { get; set; } = 17800;
    /// <summary>브라우저를 자동으로 열지. false면 기동 때도 게임이 켜질 때도 열지 않는다(테스트).</summary>
    public bool OpenBrowser { get; set; } = true;

    /// <summary>Windows 시작 때 자동 실행됨(등록 명령이 넘긴다): 기동할 때만 브라우저를 열지 않고, 게임이 켜질 때는 연다 (FR-CN-06).</summary>
    public bool AutoStarted { get; set; }

    /// <summary>게임 프로세스가 있는지 볼지 (FR-CN-05). 끄면 예전처럼 CLI 응답만으로 판정한다(가짜 CLI를 쓰는 테스트).</summary>
    public bool GameProcessCheck { get; set; } = true;

    /// <summary>트레이 아이콘 (테스트에서 끈다).</summary>
    public bool Tray { get; set; } = true;

    /// <summary>LAN 모드에서 mDNS 이름 광고 (FR-MB-13).</summary>
    public bool Mdns { get; set; } = true;

    /// <summary>LAN을 올리기 전 개인 네트워크 판정을 두 번 하는 간격, 네트워크 변경 이벤트 디바운스 (NFR-03).</summary>
    public TimeSpan LanConfirmDelay { get; set; } = TimeSpan.FromSeconds(2);

    /// <summary>
    /// 단일 인스턴스 검사. 호스트를 만들기 전에 판단하므로 환경변수 MobiMate__SingleInstance로만 끈다(테스트).
    /// </summary>
    public bool SingleInstance { get; set; } = true;

    /// <summary>게임 상태(status) 확인 주기 (FR-CN-01).</summary>
    public TimeSpan StatusInterval { get; set; } = TimeSpan.FromSeconds(10);

    /// <summary>전투력이 낮게 읽혔을 때 다시 읽기까지의 간격 (FR-DT-10). 최대 두 번 다시 읽는다.</summary>
    public TimeSpan CombatRecheckDelay { get; set; } = TimeSpan.FromSeconds(5);

    /// <summary>클래스 이미지를 첫 실행 때 내려받을지 (v1.5). 테스트에서 끈다.</summary>
    public bool ClassImageDownload { get; set; } = true;

    /// <summary>접속 중인 캐릭터를 읽어 기록하는 간격 (v1.5). 0이면 끈다.</summary>
    public TimeSpan RecordInterval { get; set; } = TimeSpan.FromSeconds(60);

    /// <summary>캐릭터 전환 감시 간격 (v1.6). 0이면 끈다(테스트).</summary>
    public TimeSpan WatchInterval { get; set; } = TimeSpan.FromSeconds(4);

    /// <summary>
    /// 같은 저장 폴더를 쓰는 다른 프로그램(숙제 앱)의 변경을 감지해 화면에 알린다 (공유 저장 패치). 테스트 호스트는 끈다.
    /// </summary>
    public bool ExternalWatch { get; set; } = true;

    /// <summary>외부 변경 이벤트를 묶는 시간 (파일이 여러 번 바뀌어도 마지막 이벤트 뒤 한 번만 처리).</summary>
    public TimeSpan ExternalWatchDebounce { get; set; } = TimeSpan.FromMilliseconds(300);

    /// <summary>폴더 감시가 끊겨도 변경을 따라가기 위한 폴링 간격.</summary>
    public TimeSpan ExternalWatchPoll { get; set; } = TimeSpan.FromSeconds(10);

    public TimeSpan QueryCacheTtl { get; set; } = TimeSpan.FromSeconds(3);
    public TimeSpan SsePingInterval { get; set; } = TimeSpan.FromSeconds(20);
}

/// <summary>서버 인스턴스 식별자. 기동할 때마다 새로 만든다 (/api/ping, SSE hello).</summary>
public sealed class ServerIdentity
{
    public string ServerId { get; } = Convert.ToHexString(RandomNumberGenerator.GetBytes(8)).ToLowerInvariant();
    public DateTimeOffset StartedAt { get; } = DateTimeOffset.UtcNow;
    /// <summary>빌드 버전 원문 "0.9.MMdd.HHmm" (NFR-16). 네 자리를 모두 쓰고 앞자리 0을 살린다.</summary>
    public string Version { get; } =
        (System.Reflection.CustomAttributeExtensions.GetCustomAttribute<System.Reflection.AssemblyInformationalVersionAttribute>(typeof(ServerIdentity).Assembly)
            ?.InformationalVersion ?? "0.0.0").Split('+')[0];

    /// <summary>실제로 듣고 있는 루프백 포트 (빈 포트 자동 선택 결과).</summary>
    public int Port { get; set; }

    /// <summary>설정 포트. Port와 다르면 로컬 전용 대체 기동 중이라 LAN을 열지 않는다 (NFR-04).</summary>
    public int PreferredPort { get; set; }
}
