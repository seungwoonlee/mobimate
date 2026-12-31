using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Win32;
using MobiMate.Web.Hosting;
using MobiMate.Web.Infrastructure;
using MobiMate.Web.Services;
using MobiMate.Web.Voice;

namespace MobiMate.Web.Tests;

/// <summary>게임이 켜질 때의 동작과 자동 시작 등록 (FR-CN-06)</summary>
public class GameStartTests
{
    private sealed class ListLogger<T> : ILogger<T>
    {
        public readonly List<string> Lines = new();
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel level) => true;
        public void Log<TState>(LogLevel level, EventId id, TState state, Exception? ex, Func<TState, Exception?, string> format) { lock (Lines) Lines.Add(format(state, ex)); }
        public bool Has(string part) { lock (Lines) return Lines.Any(l => l.Contains(part)); }
    }

    private static BrowserLauncher Browser(TestHost h, List<string> opened) =>
        new(h.Services.GetRequiredService<ServerIdentity>(), h.Services.GetRequiredService<SseHub>(), NullLogger<BrowserLauncher>.Instance, u => { lock (opened) opened.Add(u); });

    private static HotkeyService Hotkey(TestHost h, ILogger<HotkeyService> log, bool gameElevated = false) =>
        ActivatorUtilities.CreateInstance<HotkeyService>(h.Services, log, (Func<ElevationInfo>)(() => new ElevationInfo(false, gameElevated)));

    [Fact]
    public async Task StartupAndGameStart_TogetherOpenOneTab_ButAnExplicitRunStillOpens()
    {
        using var h = new TestHost();
        var opened = new List<string>();
        var b = Browser(h, opened);
        await Task.WhenAll(b.OpenIfNoTabAsync(false), b.OpenIfNoTabAsync(false));
        Assert.Single(opened);
        await b.OpenIfNoTabAsync(tellIfOpen: true);
        Assert.Equal(2, opened.Count);
    }

    [Theory]
    [InlineData(true, false, 1)]
    [InlineData(true, true, 1)]     // 자동 시작이어도 게임이 켜지면 연다
    [InlineData(false, false, 0)]   // 절대 열지 않기
    public async Task WhenTheGameStarts_TheBrowserOpens_UnlessTurnedOff(bool openBrowser, bool autoStarted, int expected)
    {
        using var h = new TestHost();
        var opened = new List<string>();
        var options = new MobiMateOptions { OpenBrowser = openBrowser, AutoStarted = autoStarted };
        var game = new FakeGameProcess();
        var status = new StatusMonitor(h.Services.GetRequiredService<IGameCli>(), game, h.Services.GetRequiredService<SseHub>(), options, NullLogger<StatusMonitor>.Instance);
        var actions = new GameStartActions(status, Browser(h, opened), Hotkey(h, NullLogger<HotkeyService>.Instance), options,
            h.Services.GetRequiredService<IHostApplicationLifetime>(), NullLogger<GameStartActions>.Instance);
        await actions.StartAsync(default);
        await status.TickAsync(DateTimeOffset.UtcNow, default);
        await Task.Delay(100);
        Assert.Equal(expected, opened.Count);
        await actions.StopAsync(default);
    }

    [Fact]
    public void AHotkeyThatFailedAtStartup_IsRegisteredWhenTheGameStarts_AndAWorkingOneIsLeftAlone()
    {
        using var h = new TestHost();
        h.Services.GetRequiredService<WebSettingsStore>().Update(s => s.SttHotkey = "F9");
        var log = new ListLogger<HotkeyService>();
        var hotkey = Hotkey(h, log);
        h.Hotkeys.FailWith = "이미 쓰는 중";
        hotkey.Apply("F9");
        Assert.False(hotkey.Status.Registered);
        Assert.True(log.Has("이미 쓰는 중"));   // 실패 이유가 로그에 남는다

        h.Hotkeys.FailWith = null;
        hotkey.RecheckOnGameStart();
        Assert.True(hotkey.Status.Registered);
        var count = h.Hotkeys.RegisterCount;
        hotkey.RecheckOnGameStart();
        Assert.Equal(count, h.Hotkeys.RegisterCount);
    }

    [Fact]
    public void NoHotkey_MeansNothingToRetry()
    {
        using var h = new TestHost();
        var hotkey = Hotkey(h, NullLogger<HotkeyService>.Instance);
        var count = h.Hotkeys.RegisterCount;
        hotkey.RecheckOnGameStart();
        Assert.Equal(count, h.Hotkeys.RegisterCount);
    }

    [Theory]
    [InlineData("LCtrl+Space", "toggle", true)]
    [InlineData("F9", "hold", true)]
    [InlineData("Ctrl+Alt+Shift+Space", "toggle", false)]   // 누름 이벤트만 쓰면 관리자 권한 게임에서도 동작한다
    public void AnElevatedGame_IsReportedWhenItStarts_OnlyIfTheHotkeyReadsKeyState(string key, string mode, bool warns)
    {
        using var h = new TestHost();
        h.Services.GetRequiredService<WebSettingsStore>().Update(s => s.SttHotkeyMode = mode);
        var log = new ListLogger<HotkeyService>();
        var elevated = false;
        var hotkey = ActivatorUtilities.CreateInstance<HotkeyService>(h.Services, (ILogger<HotkeyService>)log, (Func<ElevationInfo>)(() => new ElevationInfo(false, elevated)));
        hotkey.Apply(key);
        Assert.False(log.Has("관리자 권한"));
        elevated = true;   // 등록한 뒤에 게임이 관리자 권한으로 켜졌다
        hotkey.RecheckOnGameStart();
        Assert.Equal(warns, log.Has("관리자 권한"));
    }

    [Fact]
    public void AutoStart_ReadsTheRealRegistration_IncludingTheWindowsSettingsSwitch()
    {
        var root = @"Software\MobiMateTest-" + Guid.NewGuid().ToString("N");
        const string exe = @"V:\some folder\MobiMateWeb.exe";
        try
        {
            using var user = Registry.CurrentUser.CreateSubKey(root);
            Assert.False(AutoStart.IsEnabled(user, exe));

            AutoStart.Set(user, exe, true);
            Assert.True(AutoStart.IsEnabled(user, exe));
            Assert.False(AutoStart.IsEnabled(user, @"C:\other\MobiMateWeb.exe"));
            using (var run = user.OpenSubKey(AutoStart.RunKey)!)
                Assert.Equal("\"" + exe + "\" --MobiMate:AutoStarted=true", run.GetValue(AutoStart.ValueName));

            using (var approved = user.CreateSubKey(AutoStart.ApprovedKey)) approved.SetValue(AutoStart.ValueName, new byte[] { 3, 0, 0, 0, 1, 2, 3, 4, 5, 6, 7, 8 });
            Assert.False(AutoStart.IsEnabled(user, exe));   // Windows 설정에서 껐다
            AutoStart.Set(user, exe, true);
            Assert.True(AutoStart.IsEnabled(user, exe));

            AutoStart.Set(user, exe, false);
            Assert.False(AutoStart.IsEnabled(user, exe));
            using (var run = user.OpenSubKey(AutoStart.RunKey)!) Assert.Null(run.GetValue(AutoStart.ValueName));
        }
        finally { Registry.CurrentUser.DeleteSubKeyTree(root, throwOnMissingSubKey: false); }
    }
}
