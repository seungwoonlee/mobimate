using MobiMate.Web.Hosting;
using MobiMate.Web.Voice;

namespace MobiMate.Web.Services;

/// <summary>
/// 게임이 켜질 때 할 일 (FR-CN-06): 열린 탭이 없으면 브라우저를 열고, 음성 단축키를 다시 확인한다.
/// 첫 확인에서 바로 신호가 올 수 있으므로 StatusMonitor보다 먼저 등록한다.
/// </summary>
public sealed class GameStartActions(
    StatusMonitor status, BrowserLauncher browser, HotkeyService hotkey, MobiMateOptions options,
    IHostApplicationLifetime life, ILogger<GameStartActions> log) : IHostedService
{
    public Task StartAsync(CancellationToken ct) { status.GameStarted += OnGameStarted; return Task.CompletedTask; }
    public Task StopAsync(CancellationToken ct) { status.GameStarted -= OnGameStarted; return Task.CompletedTask; }

    private void OnGameStarted()
    {
        // 서버가 준비된 뒤에 연다. 이미 준비되었으면 바로 실행된다.
        if (options.OpenBrowser) life.ApplicationStarted.Register(() => _ = browser.OpenIfNoTabAsync(tellIfOpen: false, life.ApplicationStopping));
        _ = Task.Run(() =>
        {
            try { hotkey.RecheckOnGameStart(); }
            catch (Exception ex) { log.LogWarning(ex, "음성 단축키를 다시 확인하지 못했습니다"); }
        });
    }
}
