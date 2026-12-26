namespace MobiMate.Tests;

/// <summary>검은 구멍은 게임이 준 남은 횟수를 그대로 쓴다. 오늘·이번 주 횟수나 매일 늘어나는 횟수를 앱이 계산하지 않는다 (2026-12-26 승운).</summary>
public class HomeworkDailyEntryTests : IDisposable
{
    private const string Main = "에린_궁수", Id = "weekly_black_hole_1_7";
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "mm-hwentry-" + Guid.NewGuid().ToString("N"));
    private readonly HomeworkCatalog _catalog = HomeworkCatalog.LoadEmbedded();
    private DateTimeOffset _now;

    public HomeworkDailyEntryTests() { Directory.CreateDirectory(_dir); Day(21); }
    public void Dispose() { try { Directory.Delete(_dir, true); } catch { } }

    /// <summary>2026-12-21이 월요일이다</summary>
    private void Day(int day, int hour = 20) => _now = new DateTimeOffset(2026, 12, day, hour, 0, 0, TimeSpan.FromHours(9)).ToUniversalTime();
    private HomeworkService Service() => new(_catalog, new HomeworkStore(_dir), () => _now);

    private void Read(int left)
    {
        var svc = Service();
        svc.Evaluate(Main, new HomeworkObservation());   // 캐릭터를 바꾼 직후 첫 관찰은 쓰지 않는다
        var guide = new GrowthGuideResponse(new() { new("검은 구멍", "Weekly", true, left == 0, left, MaxCount: 8) });
        for (var i = 0; i < 2; i++)   // 처음 본 "완료"는 잠깐 이어져야 믿는다
        {
            _now += TimeSpan.FromMinutes(4);
            svc.Evaluate(Main, new HomeworkObservation(GrowthGuide: guide));
        }
    }

    private HomeworkAutoStatus Status() => Service().GetAutoStatuses(new[] { Main })[Main].Single(x => x.Id == Id);

    [Theory]
    [InlineData(21, 23)]   // 같은 날
    [InlineData(22, 7)]    // 06:00을 넘겨도 다시 읽기 전에는 마지막으로 읽은 값
    [InlineData(27, 20)]
    public void ShowsTheLastValueTheGameGave(int day, int hour)
    {
        Read(5);
        Day(day, hour);
        Assert.Equal(("todo", 5, 8), (Status().State, Status().Remaining, Status().Goal));
    }

    [Fact]
    public void DoneStaysDone_UntilTheGameSaysThereIsMoreLeft()
    {
        Read(0);
        Day(22);
        Assert.Equal("done", Status().State);
        Read(1);
        Assert.Equal(("todo", 1), (Status().State, Status().Remaining));
    }

    [Fact]
    public void TheNewWeekStartsUnknown()
    {
        Read(5);
        Day(28);
        Assert.Equal(("unknown", null), (Status().State, Status().Evidence));
    }

    [Fact]
    public void ManualCount_IsTheWholeCount_AndTheGameWins()
    {
        Read(5);
        Day(22);
        Service().Set(Main, Id, count: 6);
        Assert.Equal(2, Status().Remaining);
        Read(4);
        Assert.Equal(4, Status().Remaining);
    }
}
