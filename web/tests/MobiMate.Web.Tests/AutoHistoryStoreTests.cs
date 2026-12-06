using MobiMate.Web.Hosting;
using Xunit;

namespace MobiMate.Web.Tests;

public class AutoHistoryStoreTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "mm-hist-" + Guid.NewGuid().ToString("N"));
    public AutoHistoryStoreTests() => Directory.CreateDirectory(_dir);
    public void Dispose() { try { Directory.Delete(_dir, true); } catch { } }

    [Fact]
    public void MarkPersists_NoTitleRefused_AmbiguousDisablesAndUnmarkRemoves()
    {
        var s = new AutoHistoryStore(_dir);
        Assert.False(s.Mark("아이라", "마법사", " "));
        Assert.True(s.Mark("아이라", "마법사", "냉혈"));
        Assert.True(new AutoHistoryStore(_dir).IsAuto("아이라|마법사|냉혈"));   // 다시 읽어도 남는다

        s.NoteAmbiguous(new[] { "아이라|마법사|냉혈" });
        Assert.False(s.IsAuto("아이라|마법사|냉혈"));
        Assert.False(s.Mark("아이라", "마법사", "냉혈"));

        Assert.True(s.Unmark("아이라", "마법사", "냉혈"));
        Assert.False(s.Has("아이라|마법사|냉혈"));
    }
}
