using MobiMate.Web.Hosting;
using Xunit;

namespace MobiMate.Web.Tests;

public class CharacterWalletTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "mm-charwallet-" + Guid.NewGuid().ToString("N"));
    private DateTime _now = new(2026, 11, 30, 12, 0, 0, DateTimeKind.Utc);
    public CharacterWalletTests() => Directory.CreateDirectory(_dir);
    public void Dispose() { try { Directory.Delete(_dir, true); } catch { } }
    private CharacterWalletStore Make() => new(_dir, () => _now);
    private static CurrencyItem C(string n, long a) => new(n, a);

    [Fact]
    public void Observe_KeepsOnlyCharacterCurrencies_NotTheAccountOnes()
    {
        var w = Make();
        w.Observe("아이라_힐러", new[] { C("골드", 99), C("은동전", 83), C("데카", 3202), C("M캐시", 2109), C("패키지 포인트: 그랜드 앙상블", 1) }, "힐러");
        var e = w.Snapshot()["아이라_힐러"];
        Assert.Equal(new[] { "골드", "은동전" }.OrderBy(x => x), e.Items.Keys.OrderBy(x => x));
        Assert.Equal(_now, e.AtUtc);
    }

    [Fact]
    public void Observe_KeepsEachCharactersOwnValues()
    {
        var w = Make();
        w.Observe("a", new[] { C("골드", 100) }, "a");
        w.Observe("b", new[] { C("골드", 7) }, "b");
        var s = w.Snapshot();
        Assert.Equal(100, s["a"].Items["골드"]);
        Assert.Equal(7, s["b"].Items["골드"]);
    }

    [Fact]
    public void Observe_SameValuesWithinAMinute_DoNotRewrite_ButChangesAreSavedAtOnce()
    {
        var w = Make();
        w.Observe("a", new[] { C("골드", 100) }, "a");
        var first = w.Snapshot()["a"].AtUtc;
        _now = _now.AddSeconds(20);
        w.Observe("a", new[] { C("골드", 100) }, "a");
        Assert.Equal(first, w.Snapshot()["a"].AtUtc);        // 같은 값이면 시각도 그대로
        w.Observe("a", new[] { C("골드", 120) }, "a");
        Assert.Equal(120, w.Snapshot()["a"].Items["골드"]);   // 값이 바뀌면 바로 저장
        Assert.Equal(_now, w.Snapshot()["a"].AtUtc);
    }

    [Fact]
    public void Observe_WithNothingToRecord_DoesNothing()
    {
        var w = Make();
        w.Observe("a", new[] { C("데카", 5) }, "a");   // 계정 공통만 있으면 캐릭터 기록은 만들지 않는다
        w.Observe("", new[] { C("골드", 1) }, "x");
        w.Observe("b", null, "b");
        Assert.Empty(w.Snapshot());
    }

    [Fact]
    public void Observe_SurvivesARestart()
    {
        Make().Observe("a", new[] { C("하트 토큰", 2877) }, "a");
        Assert.Equal(2877, Make().Snapshot()["a"].Items["하트 토큰"]);
    }
}

public class StorageCurrenciesTests
{
    [Fact]
    public void Pouches_AreFiveEach_AndCurrencyNamedItemsCountAsIs_OnlyFromAccountStorage()
    {
        var names = new HashSet<string> { "심해의 화석", "클래스 마스터 메달" };
        var items = new List<ItemData>
        {
            new("account_storage", "심해의 화석 주머니", "상자", 99, false),
            new("account_storage", "클래스 마스터 메달", "재화", 50, false),
            new("inventory", "심해의 화석 주머니", "상자", 7, false),
            new("account_storage", "펫 먹이", "기타", 5840, false),
        };
        var r = StorageCurrencies.Compute(items, names);
        Assert.Equal(495, r["심해의 화석"]);
        Assert.Equal(50, r["클래스 마스터 메달"]);
        Assert.Equal(2, r.Count);
    }
}
