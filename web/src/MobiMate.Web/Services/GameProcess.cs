using System.Diagnostics;
using MobiMate.Web.Hosting;
using MobiMate.Web.Voice;

namespace MobiMate.Web.Services;

/// <summary>게임 프로세스가 떠 있는지 본다 (FR-CN-05). 테스트는 바꿔 끼운다.</summary>
public interface IGameProcess
{
    /// <summary>true=실행 중, false=꺼짐, null=알 수 없음(조회 실패·확인 끔). 알 수 없으면 꺼졌다고 단정하지 말고 CLI로 확인한다.</summary>
    bool? IsRunning();
}

/// <summary>이름이 정확히 같은 프로세스만 게임으로 본다(같은 폴더의 MabinogiMobile_CLI는 제외). 실행 파일 경로는 권한 때문에 읽지 못한다.</summary>
public sealed class GameProcess(MobiMateOptions options, ILogger<GameProcess> log) : IGameProcess
{
    private const long CacheMs = 1000;   // 화면 조회가 몰려도 프로세스 목록은 1초에 한 번만 읽는다
    private readonly object _lock = new();
    private bool? _last;
    private long _readAt = long.MinValue / 2;

    public bool? IsRunning()
    {
        if (!options.GameProcessCheck) return null;
        lock (_lock)
        {
            var now = Environment.TickCount64;
            if (now - _readAt < CacheMs) return _last;
            _readAt = now;
            return _last = Read();
        }
    }

    private bool? Read()
    {
        try
        {
            var found = Process.GetProcessesByName(ElevationProbe.GameProcessName);
            foreach (var p in found) p.Dispose();
            return found.Length > 0;
        }
        catch (Exception ex)
        {
            log.LogDebug(ex, "게임 프로세스 조회 실패");
            return null;
        }
    }
}
