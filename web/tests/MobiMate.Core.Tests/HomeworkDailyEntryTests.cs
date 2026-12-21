namespace MobiMate.Tests;

/// <summary>
/// 검은 구멍 = 주간 7회(월 06:00 초기화) + 매일 1회(안 쓰면 06:00에 사라짐), 한 주 누적 최대 14회 (2026-12-21 승운).
/// 게임은 "지금 남은 횟수"만 주므로 오늘 완료 / 오늘 가능 / 이번 주 가능은 앱이 계산한다.
/// </summary>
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
        for (var i = 0; i < 2; i++)   // 처음 본 "완료"는 3분 이어져야 믿는다
        {
            _now += TimeSpan.FromMinutes(4);
            svc.Evaluate(Main, new HomeworkObservation(GrowthGuide: guide));
        }
    }

    private HomeworkAutoStatus Status() => Service().GetAutoStatuses(new[] { Main })[Main].Single(x => x.Id == Id);
    private string Shown() => Status().Entries is { } e ? $"{e.DoneToday}/{e.Today}/{e.Week}" : "없음";

    [Fact]
    public void MondayAfterThreeRuns() { Read(5); Assert.Equal("3/8/14", Shown()); }

    [Fact]
    public void NextDay_OneEntryIsAdded_EvenBeforeTheCharacterLogsIn()
    {
        Read(5);
        Day(22);
        Assert.Equal("0/6/14", Shown());
        Read(6);
        Assert.Equal("0/6/14", Shown());
        Read(4);
        Assert.Equal("2/6/14", Shown());
        Day(23);
        Assert.Equal("0/5/14", Shown());
    }

    [Fact]
    public void ASkippedDayLosesItsEntry()
    {
        Read(8);
        Day(22);
        Assert.Equal("0/8/13", Shown());
        Read(7);
        Assert.Equal("1/8/13", Shown());
        Day(25);   // 수·목은 접속하지 않았다
        Assert.Equal("0/8/11", Shown());
    }

    [Fact]
    public void AllDoneToday_ReopensTheNextDay()
    {
        Read(0);
        Assert.Equal("done", Status().State);
        Assert.Equal("8/8/14", Shown());
        Day(22);
        Assert.NotEqual("done", Status().State);
        Assert.Equal("0/1/14", Shown());
        Read(0);
        Assert.Equal("done", Status().State);
        Assert.Equal("1/1/14", Shown());
        Day(27); Read(0);
        Assert.Equal("1/1/10", Shown());   // 화 뒤로 수~토 4회를 놓쳤다
    }

    [Fact]
    public void TheNewWeekStartsOver()
    {
        Read(2);
        Day(28);
        Assert.Equal("0/8/14", Shown());
    }

    [Fact]
    public void BeforeSixTheDayHasNotChanged()
    {
        Read(5);
        Day(22, 5);
        Assert.Equal("3/8/14", Shown());
    }

    [Fact]
    public void ManualCountIsTodaysCount()
    {
        Read(5);
        Day(22);
        Service().Set(Main, Id, count: 2);
        Assert.Equal("2/6/14", Shown());
        Service().Set(Main, Id, count: 6);
        Assert.Equal("done", Status().State);
        Service().Set(Main, Id, count: 0);
        Assert.Equal("0/6/14", Shown());
    }

    [Fact]
    public void TheBarrierHasNoDailyEntry() =>
        Assert.Null(Service().GetAutoStatuses(new[] { Main })[Main].Single(x => x.Id == "weekly_barrier_1_7").Entries);
}
