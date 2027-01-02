using System.Net;
using System.Net.Http.Json;
using MobiMate.Web.Hosting;

namespace MobiMate.Web.Tests;

/// <summary>비매너 찜 (FR-DT-36): 이름이 없어 서버 + 생활력 + 매력으로 알아본다</summary>
public class RudeStoreTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "mm-rude-" + Guid.NewGuid().ToString("N"));
    public RudeStoreTests() => Directory.CreateDirectory(_dir);
    public void Dispose() => Directory.Delete(_dir, true);

    private static NearPcItem Pc(long living, long attract, string title = "냉혈", string job = "전사", string realm = "아이라") =>
        new(realm, title, 5, 100, job, 90000, false, false, false, false, LivingScore: living, AttractivenessScore: attract);

    private RudeStore Marked()
    {
        var s = new RudeStore(_dir);
        Assert.True(s.Add("아이라", 20000, 30000, "전사", "냉혈", " 탈주 "));
        return s;
    }

    [Fact]
    public void RecognizedAfterTitleAndJobChange_AndFollowsTheNewValues()
    {
        var s = Marked();
        var m = s.Match([Pc(20200, 30050, "새 칭호", "힐러")])[0]!;
        Assert.False(m.Unsure);
        Assert.Equal("탈주", m.Entry.Memo);
        Assert.Equal("냉혈", m.Entry.Title);            // 찜할 때의 칭호를 보여 준다
        Assert.Equal(20200, new RudeStore(_dir).All()[0].Living);   // 변한 값이 저장된다
    }

    [Theory]
    [InlineData(20000, 30000, "몰리", "냉혈")]     // 다른 서버
    [InlineData(23000, 30000, "아이라", "냉혈")]   // 생활력이 크게 다름
    [InlineData(20900, 31500, "아이라", "다른 칭호")]   // 꽤 변했고 칭호도 다름
    [InlineData(0, 0, "아이라", "냉혈")]           // 못 읽은 값
    public void OthersAreNotRecognized(long living, long attract, string realm, string title)
        => Assert.Null(Marked().Match([Pc(living, attract, title, realm: realm)])[0]);

    [Fact]
    public void DriftedButSameJobAndTitle_IsUnsure_UntilTheUserConfirms()
    {
        var s = Marked();
        var m = s.Match([Pc(20900, 31500)])[0]!;
        Assert.True(m.Unsure);
        Assert.Equal(20000, s.All()[0].Living);         // 추정만으로는 값을 바꾸지 않는다
        Assert.True(s.Update(m.Entry.Id, "탈주", 20900, 31500));
        Assert.False(s.Match([Pc(20900, 31500)])[0]!.Unsure);
    }

    [Fact]
    public void TwoSimilarPeople_AreBothUnsure_ButAnExactMatchWins()
    {
        var s = Marked();
        Assert.All(s.Match([Pc(20010, 30010), Pc(20020, 30020)]), m => Assert.True(m!.Unsure));
        var r = s.Match([Pc(20010, 30010), Pc(20000, 30000)]);
        Assert.Null(r[0]);
        Assert.False(r[1]!.Unsure);
    }

    [Fact]
    public void UnreadableValuesCannotBeMarked_AndSamePersonIsNotAddedTwice()
    {
        var s = Marked();
        Assert.False(s.Add("아이라", 20000, 0, "전사", "냉혈", ""));
        Assert.True(s.Add("아이라", 20000, 30000, "전사", "냉혈", "새 메모"));
        Assert.Equal("새 메모", Assert.Single(s.All()).Memo);
        s.Remove(s.All()[0].Id);
        Assert.Empty(new RudeStore(_dir).All());
    }

    [Fact]
    public void RepeatOffences_AreCounted_AndOldRecordsStartAtOne()
    {
        File.WriteAllText(Path.Combine(_dir, RudeStore.FileName), """[{"Id":"a","Realm":"아이라","Living":20000,"Attract":30000,"Memo":"탈주"}]""");
        var s = new RudeStore(_dir);
        Assert.Equal(1, s.All()[0].Count);
        s.Update("a", "탈주", count: 2);
        s.Update("a", "소음");                         // 메모만 고치면 횟수는 그대로
        Assert.Equal(2, new RudeStore(_dir).All()[0].Count);
        Assert.Equal(2, s.Match([Pc(20000, 30000)])[0]!.Entry.Count);
        s.Update("a", "소음", count: 1000);
        Assert.Equal(RudeStore.MaxCount, s.All()[0].Count);
    }

    [Fact]
    public async Task Api_MarksEditsAndRemoves_AndNearbyShowsTheMark()
    {
        using var host = new TestHost();
        var c = await host.LocalAsync();
        async Task<System.Text.Json.JsonElement> Near() => await TestHost.Data(await c.GetAsync("/api/nearby"));
        static System.Text.Json.JsonElement First(System.Text.Json.JsonElement n) => n.GetProperty("players").EnumerateArray().First(p => p.GetProperty("attract").GetInt64() > 0);

        var p = First(await Near());
        Assert.Equal(System.Text.Json.JsonValueKind.Null, p.GetProperty("rude").ValueKind);
        var body = new { realm = p.GetProperty("realm").GetString(), living = p.GetProperty("living").GetInt64(), attract = p.GetProperty("attract").GetInt64(), job = p.GetProperty("job").GetString(), title = p.GetProperty("title").GetString(), memo = "욕설" };
        Assert.Equal(HttpStatusCode.OK, (await c.PostAsJsonAsync("/api/rude", body)).StatusCode);

        var near = await Near();
        var rude = First(near).GetProperty("rude");
        Assert.Equal("욕설", rude.GetProperty("memo").GetString());
        Assert.False(rude.GetProperty("unsure").GetBoolean());
        Assert.Equal(1, near.GetProperty("rudeList").GetArrayLength());

        var id = rude.GetProperty("id").GetString();
        Assert.Equal(HttpStatusCode.OK, (await c.PutAsJsonAsync($"/api/rude/{id}", new { memo = "탈주", count = 2 })).StatusCode);
        rude = First(await Near()).GetProperty("rude");
        Assert.Equal("탈주", rude.GetProperty("memo").GetString());
        Assert.Equal(2, rude.GetProperty("count").GetInt32());
        Assert.Equal(HttpStatusCode.OK, (await c.DeleteAsync($"/api/rude/{id}")).StatusCode);
        Assert.Equal(System.Text.Json.JsonValueKind.Null, First(await Near()).GetProperty("rude").ValueKind);
        Assert.Equal(HttpStatusCode.BadRequest, (await c.PostAsJsonAsync("/api/rude", new { realm = "아이라", living = 0, attract = 0 })).StatusCode);
    }

    [Fact]
    public async Task Nearby_SomeoneWhoLeft_CanBeMarked_AndShowsTheMark()
    {
        using var host = new TestHost();
        var c = await host.LocalAsync();
        // 4인 파티가 싸우는 도중 전사만 사라졌다
        var auto = Microsoft.Extensions.DependencyInjection.ServiceProviderServiceExtensions.GetRequiredService<MobiMate.Web.Services.AutoWatch>(host.Services);
        var t0 = DateTimeOffset.UtcNow.AddSeconds(-80);
        for (var s = 0; s <= 80; s++)
            auto.Observe(t0.AddSeconds(s), true, new[] { Pc(20000, 30000), Pc(21000, 31000, "별", "궁수"), Pc(22000, 32000, "달", "힐러") }
                .Where(p => p.JobName != "전사" || s < 40).Select((p, i) => p with { IsInCombat = true, Distance = 4 + i + Math.Sin(s / 2.0) }));
        async Task<System.Text.Json.JsonElement> Left() => Assert.Single((await TestHost.Data(await c.GetAsync("/api/nearby"))).GetProperty("missing").EnumerateArray());

        var m = await Left();
        Assert.Equal(20000, m.GetProperty("living").GetInt64());
        Assert.Equal(30000, m.GetProperty("attract").GetInt64());
        Assert.Equal(System.Text.Json.JsonValueKind.Null, m.GetProperty("rude").ValueKind);

        Assert.Equal(HttpStatusCode.OK, (await c.PostAsJsonAsync("/api/rude", new { realm = "아이라", living = 20000, attract = 30000, job = "전사", title = "냉혈", memo = "탈주" })).StatusCode);
        Assert.Equal("탈주", (await Left()).GetProperty("rude").GetProperty("memo").GetString());
    }

    [Fact]
    public void Match_WithoutFollowing_KeepsTheSavedValues()
    {
        var s = new RudeStore(_dir);
        s.Add("아이라", 20000, 30000, "전사", "냉혈", "");
        Assert.NotNull(s.Match(new[] { Pc(20100, 30000) }, follow: false)[0]);
        Assert.Equal(20000, s.All()[0].Living);   // 떠난 사람의 값은 옛 값이라 저장값을 되돌리면 안 된다
    }
}
