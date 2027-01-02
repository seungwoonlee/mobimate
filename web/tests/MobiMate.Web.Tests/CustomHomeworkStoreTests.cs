using MobiMate.Web.Hosting;
using Xunit;

namespace MobiMate.Web.Tests;

public class CustomHomeworkStoreTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "mm-custom-" + Guid.NewGuid().ToString("N"));
    private DateTime _now = new(2026, 12, 6, 12, 0, 0, DateTimeKind.Utc);   // 일요일
    public CustomHomeworkStoreTests() => Directory.CreateDirectory(_dir);
    public void Dispose() { try { Directory.Delete(_dir, true); } catch { } }

    private static string Json(object o) => System.Text.Json.JsonSerializer.Serialize(o, new System.Text.Json.JsonSerializerOptions { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping });

    [Fact]
    public void StartsWithOneColumnAndKeepsChecksPerCharacterAcrossRestart()
    {
        var s = new CustomHomeworkStore(_dir, () => _now);
        Assert.Contains("사용자지정1", Json(s.Snapshot()));
        Assert.True(s.Add());                       // 사용자지정2
        Assert.True(s.Rename("c2", "  주말 이벤트  "));
        Assert.True(s.Set("몰리_힐러", "c2", true));
        var again = Json(new CustomHomeworkStore(_dir, () => _now).Snapshot());
        Assert.Contains("주말 이벤트", again);
        Assert.Contains("\"몰리_힐러\":[\"c2\"]", again);
    }

    [Fact]
    public void RemovingAColumnDropsItsChecksAndTheLastColumnStays()
    {
        var s = new CustomHomeworkStore(_dir, () => _now);
        s.Add(); s.Set("a", "c2", true);
        Assert.True(s.Remove("c2"));
        Assert.DoesNotContain("c2", Json(s.Snapshot()));
        Assert.False(s.Remove("c1"));               // 마지막 한 칸
        Assert.False(s.Set("a", "nope", true));
        Assert.False(s.Rename("c1", "   "));
    }

    [Fact]
    public void ChecksClearAtMonday6amKst()
    {
        var s = new CustomHomeworkStore(_dir, () => _now);
        s.Set("a", "c1", true);                                     // 일요일 21:00 KST
        _now = new(2026, 12, 6, 20, 59, 0, DateTimeKind.Utc);       // 월요일 05:59 KST: 아직 이번 주기
        Assert.Contains("\"a\":[\"c1\"]", Json(s.Snapshot()));
        _now = new(2026, 12, 6, 21, 0, 0, DateTimeKind.Utc);        // 월요일 06:00 KST: 리셋
        Assert.Contains("\"a\":[]", Json(s.Snapshot()));
        Assert.Equal(new DateTime(2026, 12, 6, 21, 0, 0, DateTimeKind.Utc), CustomHomeworkStore.LastReset(_now));
    }

    private string FilePath => Path.Combine(_dir, CustomHomeworkStore.FileName);

    [Fact]
    public void WhenTheFileCannotBeReadAtStart_NothingOverwritesIt()
    {
        Assert.True(new CustomHomeworkStore(_dir).Rename("c1", "내숙제"));
        var original = File.ReadAllText(FilePath);
        CustomHomeworkStore s;
        using (new FileStream(FilePath, FileMode.Open, FileAccess.Read, FileShare.None)) s = new CustomHomeworkStore(_dir);
        Assert.Throws<IOException>(() => s.Add());
        Assert.Throws<IOException>(() => s.Add());
        Assert.Equal(original, File.ReadAllText(FilePath));
    }

    [Fact]
    public async Task AFileLockedForAMoment_IsReadAgain()
    {
        Assert.True(new CustomHomeworkStore(_dir).Rename("c1", "내숙제"));
        var hold = new FileStream(FilePath, FileMode.Open, FileAccess.Read, FileShare.None);
        var release = Task.Run(async () => { await Task.Delay(100); hold.Dispose(); });
        var s = new CustomHomeworkStore(_dir);
        await release;
        Assert.Contains("내숙제", Json(s.Snapshot()));
    }

    [Fact]
    public void ADamagedFile_IsRestoredFromTheBackup()
    {
        var s = new CustomHomeworkStore(_dir);
        s.Rename("c1", "내숙제");
        s.Add();   // 직전 내용이 .bak에 남는다
        File.WriteAllText(FilePath, "{ 깨짐");
        Assert.Contains("내숙제", Json(new CustomHomeworkStore(_dir).Snapshot()));
    }

    [Fact]
    public void WhenSavingFails_TheChangeIsNotShown()
    {
        var s = new CustomHomeworkStore(_dir, () => _now);
        s.Rename("c1", "내숙제");
        using (new FileStream(FilePath, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            Assert.Throws<IOException>(() => s.Set("몰리_힐러", "c1", true));
            Assert.Throws<IOException>(() => s.Rename("c1", "바뀜"));
        }
        Assert.DoesNotContain("몰리_힐러", Json(s.Snapshot()));
        Assert.Contains("내숙제", Json(s.Snapshot()));
        Assert.True(s.Set("몰리_힐러", "c1", true));
    }
}
