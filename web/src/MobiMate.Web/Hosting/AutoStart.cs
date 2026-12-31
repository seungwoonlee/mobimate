using Microsoft.Win32;

namespace MobiMate.Web.Hosting;

/// <summary>
/// Windows 시작 시 실행 (FR-CN-06). 상태를 따로 저장하지 않고 실제 등록을 읽는다.
/// Windows 설정에서 끄면 Run 값은 남고 StartupApproved에 꺼짐이 따로 기록되므로 두 곳을 모두 본다.
/// </summary>
public static class AutoStart
{
    public const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    public const string ApprovedKey = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run";
    public const string ValueName = "MobiMateWeb";

    public static string Command(string exe) => $"\"{exe}\" --{MobiMateOptions.Section}:{nameof(MobiMateOptions.AutoStarted)}=true";

    /// <summary>이 exe가 시작할 때 실행되는가. 다른 경로로 등록되어 있으면 false다(다시 켜면 이 경로로 바뀐다).</summary>
    public static bool IsEnabled(RegistryKey user, string exe)
    {
        using var run = user.OpenSubKey(RunKey);
        if (!string.Equals(run?.GetValue(ValueName) as string, Command(exe), StringComparison.OrdinalIgnoreCase)) return false;
        using var approved = user.OpenSubKey(ApprovedKey);
        return approved?.GetValue(ValueName) is not byte[] { Length: > 0 } b || (b[0] & 1) == 0;   // 첫 바이트가 홀수면 사용자가 끈 것
    }

    public static void Set(RegistryKey user, string exe, bool on)
    {
        using var run = user.CreateSubKey(RunKey);
        if (on) run.SetValue(ValueName, Command(exe));
        else run.DeleteValue(ValueName, throwOnMissingValue: false);
        using var approved = user.OpenSubKey(ApprovedKey, writable: true);
        approved?.DeleteValue(ValueName, throwOnMissingValue: false);   // 남은 꺼짐 표시가 새 등록을 막지 않게
    }
}
