using System.Diagnostics;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace MobiMate.Web.Tests;

/// <summary>조회·조작·숙제·채팅·AI API (가짜 CLI 기준).</summary>
public class ApiTests
{
    [Fact]
    public async Task Header_ReturnsCharacterWeightAndErinnTime()
    {
        using var host = new TestHost();
        var c = await host.LocalAsync();
        var d = await TestHost.Data(await c.GetAsync("/api/header"));
        Assert.Equal("아이라_격투가", d.GetProperty("characterKey").GetString());
        Assert.Equal(88737, d.GetProperty("character").GetProperty("combatScore").GetInt64());
        Assert.Equal("ok", d.GetProperty("weight").GetProperty("level").GetString());
        Assert.StartsWith("에린 시간 2959-4-23 15:51", d.GetProperty("location").GetProperty("erinn").GetString());
    }

    [Fact]
    public async Task Header_HasFourScores_AndCutoffsFollowFr_Co()
    {
        using var host = new TestHost();
        var c = await host.LocalAsync();
        var h = await TestHost.Data(await c.GetAsync("/api/header"));
        var scores = h.GetProperty("scores");
        Assert.Equal(88737, scores.GetProperty("combat").GetInt64());
        Assert.Equal(4316, scores.GetProperty("mdef").GetInt64());
        Assert.Equal(23011, scores.GetProperty("living").GetInt64());
        Assert.Equal(19745, scores.GetProperty("attract").GetInt64());

        // 전투력 88,737 / 마도저항 4,316: 시즌3 어비스는 입문만 입장 가능(88,000), 권장 93,000에는 못 미친다
        var cut = await TestHost.Data(await c.GetAsync("/api/cutoffs"));
        var abyss = cut.GetProperty("contents").EnumerateArray().Single(x => x.GetProperty("id").GetString() == "abyss");
        Assert.Equal("입문", abyss.GetProperty("maxEntryTier").GetString());
        Assert.Equal("입문", abyss.GetProperty("recommendedTier").GetString());
        Assert.Equal("marginal", abyss.GetProperty("status").GetString());
        Assert.Equal("어려움", abyss.GetProperty("next").GetProperty("tier").GetString());
        Assert.Equal(0, abyss.GetProperty("next").GetProperty("mdefShort").GetInt64());   // 저항은 충분하고 전투력만 모자란다
        Assert.False(cut.GetProperty("stale").GetBoolean());
        var cavrak = cut.GetProperty("contents").EnumerateArray().Single(x => x.GetProperty("id").GetString() == "cavrak");
        Assert.Equal(System.Text.Json.JsonValueKind.Null, cavrak.GetProperty("entryShort").ValueKind);

        var ov = await TestHost.Data(await c.GetAsync("/api/overview"));
        Assert.Equal(7, ov.GetProperty("cutoffs").GetProperty("contents").GetArrayLength());
    }

    [Fact]
    public async Task ChatterLine_ReturnsRawWithoutEmoji_AndSourceIsLogged()
    {
        using var host = new TestHost();
        var c = await host.LocalAsync();
        var line = await TestHost.Data(await c.PostAsJsonAsync("/api/chatter/line", new { persona = "Scrooge" }));
        var raw = line.GetProperty("text").GetString()!;
        var final = line.GetProperty("final").GetString()!;
        Assert.True(ChatText.Count(raw) <= ChatText.MaxLength - 2);
        Assert.NotEqual(raw, final);                  // 최종 문장에는 이모지가 붙어 있다
        Assert.StartsWith(raw.TrimEnd(), final);

        var sent = await TestHost.Data(await c.PostAsJsonAsync("/api/chat/game", new { text = raw, autoEmote = true, source = "아무말 · 구두쇠 영감" }));
        Assert.Equal("아무말 · 구두쇠 영감", sent.GetProperty("source").GetString());
        Assert.Equal(final, sent.GetProperty("message").GetString());   // 이모지는 한 번만

        var spoof = await TestHost.Data(await c.PostAsJsonAsync("/api/chat/game", new { text = "다른 말", source = "관리자" }));
        Assert.Equal("직접", spoof.GetProperty("source").GetString());
    }

    [Fact]
    public async Task ChatterPersona_IsSharedServerSetting()
    {
        using var host = new TestHost();
        var c = await host.LocalAsync();
        Assert.Equal("Villainess", (await TestHost.Data(await c.GetAsync("/api/settings"))).GetProperty("chatterPersona").GetString());
        Assert.Equal("IdolDancer", (await TestHost.Data(await c.PutAsJsonAsync("/api/settings", new { chatterPersona = "IdolDancer" }))).GetProperty("chatterPersona").GetString());
        Assert.Equal(System.Net.HttpStatusCode.BadRequest, (await c.PutAsJsonAsync("/api/settings", new { chatterPersona = "Custom" })).StatusCode);
        Assert.Equal(System.Net.HttpStatusCode.BadRequest, (await c.PutAsJsonAsync("/api/settings", new { chatterPersona = "관리자" })).StatusCode);
    }

    [Fact]
    public async Task Meta_Version_IsBuildTimestamp()
    {
        using var host = new TestHost();
        var c = await host.LocalAsync();
        var v = (await TestHost.Data(await c.GetAsync("/api/meta"))).GetProperty("version").GetString();
        Assert.Matches(@"^1\.0\.\d{4}\.\d{4}$", v);
    }

    [Fact]
    public async Task ConcurrentQueries_ShareOneCliCall()
    {
        using var host = new TestHost();
        var c = await host.LocalAsync();
        var before = host.CliCalls().Count(x => x == "get_currencies");
        await Task.WhenAll(Enumerable.Range(0, 5).Select(_ => c.GetAsync("/api/currencies")));
        Assert.Equal(1, host.CliCalls().Count(x => x == "get_currencies") - before);   // NFR-07
    }

    [Fact]
    public async Task Overview_CombinesSections_IncludingHomeworkProgress()
    {
        using var host = new TestHost();
        var c = await host.LocalAsync();
        var d = await TestHost.Data(await c.GetAsync("/api/overview"));
        Assert.Equal(JsonValueKind.Object, d.GetProperty("header").ValueKind);
        Assert.True(d.GetProperty("homework").GetProperty("daily").GetProperty("total").GetInt32() > 0);
        Assert.Equal(6, d.GetProperty("nearby").GetProperty("count").GetInt32());
        // 정렬(2026-10-24): 던전이 아니면 가까운 순
        var dist = d.GetProperty("nearby").GetProperty("players").EnumerateArray().Select(p => p.GetProperty("distance").GetDouble()).ToList();
        Assert.Equal(dist.OrderBy(x => x).ToList(), dist);
    }

    [Fact]
    public async Task Gather_Returns202_BroadcastsResult_RejectsSecondJob_AndStopIsNotBlocked()
    {
        using var host = new TestHost();
        Environment.SetEnvironmentVariable("FAKECLI_DELAY_EXECUTE_GATHERING", "4000");
        try
        {
            var c = await host.LocalAsync();
            var sse = await c.GetAsync("/api/events", HttpCompletionOption.ResponseHeadersRead);
            using var reader = new StreamReader(await sse.Content.ReadAsStreamAsync());

            var r = await c.PostAsJsonAsync("/api/actions/gather", new { displayName = "사과", count = 12 });
            Assert.Equal(HttpStatusCode.Accepted, r.StatusCode);
            var second = await c.PostAsJsonAsync("/api/actions/gather", new { displayName = "철광석" });
            Assert.Equal(HttpStatusCode.Conflict, second.StatusCode);

            await WaitFor(() => host.CliCalls().Any(x => x.StartsWith("execute_gathering")));
            var sw = Stopwatch.StartNew();
            Assert.Equal(HttpStatusCode.OK, (await c.PostAsync("/api/actions/stop", null)).StatusCode);
            Assert.True(sw.Elapsed < TimeSpan.FromSeconds(2), $"정지가 늦었다: {sw.Elapsed}");

            var gatherEvent = await WaitGatherEnd(reader, TimeSpan.FromSeconds(8));
            Assert.Equal("stopped", gatherEvent.GetProperty("state").GetString());
            Assert.DoesNotContain(host.CliCalls(), x => x.StartsWith("execute_gathering") && x.Contains("count"));   // 게임은 count를 받지 않는다
        }
        finally
        {
            Environment.SetEnvironmentVariable("FAKECLI_DELAY_EXECUTE_GATHERING", null);
        }
    }

    [Theory]
    [InlineData("{\"result\":1,\"gained\":\"x\"}")]
    [InlineData("{\"result\":{\"a\":1}}")]
    [InlineData("[]")]
    public void ParseGather_OddShapes_DoNotThrow(string stdout)
    {
        var r = MobiMate.Web.Services.GameActions.ParseGather(stdout);
        Assert.Equal("completed", r.Result);
        Assert.Equal(0, r.Gained);
        Assert.Null(r.Error);
    }

    [Theory]
    [InlineData("""{"status":"accepted","body":{"result":"completed","gained":100,"target":100}}""", "completed", 100, null)]
    [InlineData("""{"status":"accepted","body":{"error":"overweight","message":"full","gained":10,"target":100}}""", "completed", 10, "overweight")]
    [InlineData("""{"status":"rejected","body":{"error":"not_in_field","message":"town"}}""", "completed", 0, "not_in_field")]
    [InlineData("""{"status":"rejected"}""", "error", 0, "rejected")]
    [InlineData("""{"pipe":"disconnected","reason":"game_off","message":"off"}""", "error", 0, "cli_error")]
    public void ParseGather_ReadsTheSpecEnvelope_AndConnectionLoss(string stdout, string result, int gained, string? error)
    {
        var r = MobiMate.Web.Services.GameActions.ParseGather(stdout);
        Assert.Equal(gained, r.Gained);
        Assert.Equal(error, r.Error);
        if (error == null) Assert.Equal(result, r.Result);
    }

    [Fact]
    public void ParseGather_ErrorBody_IsNotCompleted()
    {
        var r = MobiMate.Web.Services.GameActions.ParseGather("{\"error\":\"overweight\",\"message\":\"full\",\"gained\":40,\"target\":100}");
        Assert.Equal("overweight", r.Error);
        Assert.Equal(40, r.Gained);
        Assert.Equal(100, r.Target);
    }

    private static async Task<JsonElement> WaitGatherEnd(StreamReader reader, TimeSpan timeout)
    {
        var end = DateTime.UtcNow + timeout;
        while (DateTime.UtcNow < end)
        {
            var e = await ReadEvent(reader, "gather", end - DateTime.UtcNow);
            if (e.GetProperty("state").GetString() != "running") return e;
        }
        throw new TimeoutException("채집 종료 이벤트가 오지 않았다");
    }

    private static int GatherCalls(TestHost host) => host.CliCalls().Count(x => x.StartsWith("execute_gathering"));

    [Theory]
    [InlineData(100, 1)]
    [InlineData(101, 2)]
    [InlineData(300, 3)]
    [InlineData(500, 5)]
    public async Task Gather_Over100_RunsInBatchesOf100_WithoutUserAction(int count, int calls)
    {
        using var host = new TestHost();
        var c = await host.LocalAsync();
        var sse = await c.GetAsync("/api/events", HttpCompletionOption.ResponseHeadersRead);
        using var reader = new StreamReader(await sse.Content.ReadAsStreamAsync());

        var r = await c.PostAsJsonAsync("/api/actions/gather", new { displayName = "사과", count });
        Assert.Equal(HttpStatusCode.Accepted, r.StatusCode);

        var end = await WaitGatherEnd(reader, TimeSpan.FromSeconds(30));
        Assert.Equal("completed", end.GetProperty("state").GetString());
        Assert.Equal(calls, GatherCalls(host));
        Assert.Equal(calls * 100, end.GetProperty("gained").GetInt32());
        Assert.Equal(count, end.GetProperty("target").GetInt32());
    }

    [Fact]
    public async Task GatherQueue_RunsItemsInOrder_ThenStops()
    {
        using var host = new TestHost();
        var c = await host.LocalAsync();
        var sse = await c.GetAsync("/api/events", HttpCompletionOption.ResponseHeadersRead);
        using var reader = new StreamReader(await sse.Content.ReadAsStreamAsync());

        var r = await c.PostAsJsonAsync("/api/actions/gather/queue", new { items = new[] { new { displayName = "사과", count = 100 }, new { displayName = "철광석", count = 100 } } });
        Assert.Equal(HttpStatusCode.Accepted, r.StatusCode);

        var first = await WaitGatherEnd(reader, TimeSpan.FromSeconds(30));
        Assert.Equal("사과", first.GetProperty("item").GetString());
        Assert.Equal("completed", first.GetProperty("state").GetString());
        var second = await WaitGatherEnd(reader, TimeSpan.FromSeconds(30));
        Assert.Equal("철광석", second.GetProperty("item").GetString());
        Assert.Equal("completed", second.GetProperty("state").GetString());
        Assert.Equal(2, GatherCalls(host));
    }

    [Fact]
    public async Task GatherQueue_FailureCancelsRemainingItems()
    {
        using var host = new TestHost();
        var script = Path.Combine(host.StorageDir, "gather.script");
        File.WriteAllText(script, "{\"error\":\"overweight\",\"message\":\"full\",\"gained\":10,\"target\":100}\n");
        Environment.SetEnvironmentVariable("FAKECLI_GATHER_SCRIPT", script);
        try
        {
            var c = await host.LocalAsync();
            var sse = await c.GetAsync("/api/events", HttpCompletionOption.ResponseHeadersRead);
            using var reader = new StreamReader(await sse.Content.ReadAsStreamAsync());
            await c.PostAsJsonAsync("/api/actions/gather/queue", new { items = new[] { new { displayName = "사과", count = 100 }, new { displayName = "철광석", count = 100 } } });

            var end = await WaitGatherEnd(reader, TimeSpan.FromSeconds(30));
            Assert.Equal("failed", end.GetProperty("state").GetString());
            await Task.Delay(500);
            Assert.Equal(1, GatherCalls(host));   // 철광석은 시작하지 않는다
        }
        finally { Environment.SetEnvironmentVariable("FAKECLI_GATHER_SCRIPT", null); }
    }

    [Fact]
    public async Task GatherQueue_RejectsEmptyAndUnknownItems()
    {
        using var host = new TestHost();
        var c = await host.LocalAsync();
        Assert.Equal(HttpStatusCode.BadRequest, (await c.PostAsJsonAsync("/api/actions/gather/queue", new { items = Array.Empty<object>() })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await c.PostAsJsonAsync("/api/actions/gather/queue", new { items = new[] { new { displayName = "사과", count = 0 } } })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await c.PostAsJsonAsync("/api/actions/gather/queue", new { items = new[] { new { displayName = "없는것", count = 10 } } })).StatusCode);
        Assert.Equal(0, GatherCalls(host));
    }

    [Fact]
    public async Task Gather_StopsOnGameError_WithoutCallingAgain_AndKeepsGained()
    {
        using var host = new TestHost();
        var script = Path.Combine(host.StorageDir, "gather.script");
        File.WriteAllText(script, "{\"result\":\"completed\",\"gained\":100,\"target\":100}\n{\"error\":\"overweight\",\"message\":\"full\",\"gained\":30,\"target\":100}\n");
        Environment.SetEnvironmentVariable("FAKECLI_GATHER_SCRIPT", script);
        try
        {
            var c = await host.LocalAsync();
            var sse = await c.GetAsync("/api/events", HttpCompletionOption.ResponseHeadersRead);
            using var reader = new StreamReader(await sse.Content.ReadAsStreamAsync());
            await c.PostAsJsonAsync("/api/actions/gather", new { displayName = "사과", count = 500 });

            var end = await WaitGatherEnd(reader, TimeSpan.FromSeconds(30));
            Assert.Equal("failed", end.GetProperty("state").GetString());
            Assert.Equal(130, end.GetProperty("gained").GetInt32());
            Assert.Contains("가득", end.GetProperty("message").GetString());
            Assert.Equal(2, GatherCalls(host));   // 3번째 호출은 없다
        }
        finally { Environment.SetEnvironmentVariable("FAKECLI_GATHER_SCRIPT", null); }
    }

    [Fact]
    public async Task Gather_GameTimeoutWithProgress_ContinuesToTarget()
    {
        using var host = new TestHost();
        var script = Path.Combine(host.StorageDir, "gather.script");
        File.WriteAllText(script, "{\"error\":\"timeout\",\"message\":\"9min\",\"gained\":60,\"target\":100}\n{\"result\":\"completed\",\"gained\":100,\"target\":100}\n");
        Environment.SetEnvironmentVariable("FAKECLI_GATHER_SCRIPT", script);
        try
        {
            var c = await host.LocalAsync();
            var sse = await c.GetAsync("/api/events", HttpCompletionOption.ResponseHeadersRead);
            using var reader = new StreamReader(await sse.Content.ReadAsStreamAsync());
            await c.PostAsJsonAsync("/api/actions/gather", new { displayName = "사과", count = 160 });

            var end = await WaitGatherEnd(reader, TimeSpan.FromSeconds(30));
            Assert.Equal("completed", end.GetProperty("state").GetString());
            Assert.Equal(160, end.GetProperty("gained").GetInt32());
            Assert.Equal(2, GatherCalls(host));
        }
        finally { Environment.SetEnvironmentVariable("FAKECLI_GATHER_SCRIPT", null); }
    }

    [Fact]
    public async Task Gather_ZeroGain_StopsInsteadOfLoopingForever()
    {
        using var host = new TestHost();
        var script = Path.Combine(host.StorageDir, "gather.script");
        File.WriteAllText(script, "{\"result\":\"completed\",\"gained\":0,\"target\":100}\n");
        Environment.SetEnvironmentVariable("FAKECLI_GATHER_SCRIPT", script);
        try
        {
            var c = await host.LocalAsync();
            var sse = await c.GetAsync("/api/events", HttpCompletionOption.ResponseHeadersRead);
            using var reader = new StreamReader(await sse.Content.ReadAsStreamAsync());
            await c.PostAsJsonAsync("/api/actions/gather", new { displayName = "사과", count = 500 });
            var end = await WaitGatherEnd(reader, TimeSpan.FromSeconds(30));
            Assert.Equal("failed", end.GetProperty("state").GetString());
            Assert.Equal(1, GatherCalls(host));
        }
        finally { Environment.SetEnvironmentVariable("FAKECLI_GATHER_SCRIPT", null); }
    }

    [Fact]
    public async Task Gather_StopBetweenBatches_DoesNotStartNextBatch()
    {
        using var host = new TestHost();
        Environment.SetEnvironmentVariable("FAKECLI_DELAY_EXECUTE_GATHERING", "1500");
        try
        {
            var c = await host.LocalAsync();
            var sse = await c.GetAsync("/api/events", HttpCompletionOption.ResponseHeadersRead);
            using var reader = new StreamReader(await sse.Content.ReadAsStreamAsync());
            await c.PostAsJsonAsync("/api/actions/gather", new { displayName = "사과", count = 500 });
            await WaitFor(() => GatherCalls(host) >= 1);
            await c.PostAsync("/api/actions/stop", null);   // 첫 배치를 끊고, 이후 배치도 시작하지 않는다
            var end = await WaitGatherEnd(reader, TimeSpan.FromSeconds(20));
            Assert.Equal("stopped", end.GetProperty("state").GetString());
            await Task.Delay(2500);
            Assert.Equal(1, GatherCalls(host));
        }
        finally { Environment.SetEnvironmentVariable("FAKECLI_DELAY_EXECUTE_GATHERING", null); }
    }

    [Fact]
    public async Task GatherCurrent_ReportsRunningJob_ForNewlyConnectedScreens()
    {
        using var host = new TestHost();
        Environment.SetEnvironmentVariable("FAKECLI_DELAY_EXECUTE_GATHERING", "1500");
        try
        {
            var c = await host.LocalAsync();
            Assert.Equal(JsonValueKind.Null, (await c.GetFromJsonAsync<JsonElement>("/api/actions/gather/current")).GetProperty("data").GetProperty("job").ValueKind);
            await c.PostAsJsonAsync("/api/actions/gather", new { displayName = "사과", count = 300 });
            await WaitFor(() => GatherCalls(host) >= 1);
            var job = (await c.GetFromJsonAsync<JsonElement>("/api/actions/gather/current")).GetProperty("data").GetProperty("job");
            Assert.Equal("running", job.GetProperty("state").GetString());
            Assert.Equal(300, job.GetProperty("target").GetInt32());
            Assert.Equal(3, job.GetProperty("batches").GetInt32());
            await c.PostAsync("/api/actions/stop", null);
        }
        finally { Environment.SetEnvironmentVariable("FAKECLI_DELAY_EXECUTE_GATHERING", null); }
    }

    [Fact]
    public async Task QueryCache_InvalidateDuringFlight_DoesNotCacheStaleResult()
    {
        var cache = new MobiMate.Web.Infrastructure.QueryCache();
        var gate = new TaskCompletionSource<CliResult>();
        var calls = 0;
        Task<CliResult> Factory() { Interlocked.Increment(ref calls); return calls == 1 ? gate.Task : Task.FromResult(new CliResult(true, "new", null, TimeSpan.Zero, TimeSpan.Zero)); }

        var first = cache.GetAsync("k", Factory, TimeSpan.FromSeconds(30), CancellationToken.None);
        await Task.Delay(50);
        cache.Invalidate("k");                                   // 조작(수거 등)이 끝남
        gate.SetResult(new CliResult(true, "old", null, TimeSpan.Zero, TimeSpan.Zero));
        Assert.Equal("old", (await first).Stdout);               // 이미 기다리던 호출자는 받는다
        var next = await cache.GetAsync("k", Factory, TimeSpan.FromSeconds(30), CancellationToken.None);
        Assert.Equal("new", next.Stdout);                        // 새 요청은 옛 결과를 캐시에서 받지 않는다
        Assert.Equal(2, calls);
    }

    [Fact]
    public async Task Gather_UnknownItem_Returns400()
    {
        using var host = new TestHost();
        var c = await host.LocalAsync();
        Assert.Equal(HttpStatusCode.BadRequest, (await c.PostAsJsonAsync("/api/actions/gather", new { displayName = "사과 파이" })).StatusCode);
    }

    [Fact]
    public async Task Collect_CompletesAlteringHomework()
    {
        using var host = new TestHost();
        var c = await host.LocalAsync();
        await c.GetAsync("/api/header");
        var d = await TestHost.Data(await c.PostAsJsonAsync("/api/actions/collect", new { }));
        Assert.Equal("질긴 가죽", d.GetProperty("collected").GetString());
        var hw = await TestHost.Data(await c.GetAsync("/api/homework?category=life"));
        Assert.Equal("autoDone", hw.GetProperty("cards")[0].GetProperty("status").GetString());
    }

    [Theory]
    [InlineData("최상급 목재+", new[] { "목재+" }, HttpStatusCode.OK)]           // 섞인 이름 대신 전부 끝난 이름을 먼저 보낸다
    [InlineData("백금강괴", new[] { "백금강괴", "운철괴" }, HttpStatusCode.BadGateway)]   // 전부 섞여 있으면 차례로 해 보고 실패를 알린다
    public async Task Collect_MixedFacility_UsesAnotherCompletedNameThere(string name, string[] sent, HttpStatusCode expected)
    {
        using var host = new TestHost();
        var dir = Directory.CreateTempSubdirectory().FullName;
        foreach (var f in Directory.GetFiles(Path.Combine(Path.GetDirectoryName(FakeCli.ExePath)!, "..", "..", "..", "Samples"), "*.json")) File.Copy(f, Path.Combine(dir, Path.GetFileName(f)));
        object W(string n, string facility, bool done) => new { DisplayName = n, FacilityName = facility, State = done ? "Completed" : "NotStarted", IsCompleted = done, RemainingSeconds = done ? 0 : 100 };
        File.WriteAllText(Path.Combine(dir, "get_altering_works.json"), JsonSerializer.Serialize(new { completedCount = 5, works = new[]
        {
            W("최상급 목재+", "목재", true), W("목재+", "목재", true), W("최상급 목재+", "목재", false),
            W("백금강괴", "금속", true), W("운철괴", "금속", true), W("백금강괴", "금속", false), W("운철괴", "금속", false),
        } }));
        Environment.SetEnvironmentVariable("FAKECLI_SAMPLES_DIR", dir);
        try
        {
            var c = await host.LocalAsync();
            var r = await c.PostAsJsonAsync("/api/actions/collect", new { displayName = name });
            Assert.Equal(expected, r.StatusCode);
            var calls = host.CliCalls("start").Where(x => x.StartsWith("complete_altering_work")).Select(x => JsonDocument.Parse(x[x.IndexOf('{')..]).RootElement.GetProperty("displayName").GetString()!);
            Assert.Equal(sent, calls);
        }
        finally { Environment.SetEnvironmentVariable("FAKECLI_SAMPLES_DIR", null); Directory.Delete(dir, true); }
    }

    [Fact]
    public async Task Chat_SendsWithEmoteAndBehaviour_LogsIt_AndRejectsDuplicate()
    {
        using var host = new TestHost();
        var c = await host.LocalAsync();
        var entry = await TestHost.Data(await c.PostAsJsonAsync("/api/chat/game", new { text = "안녕하세요 여러분", autoEmote = true }));   // 기본은 끔이라 명시적으로 켠다
        Assert.Equal("안녕하세요 여러분 😊", entry.GetProperty("message").GetString());
        Assert.Equal("/손인사1", entry.GetProperty("behaviour").GetString());

        await WaitFor(() => host.CliCalls().Count(x => x.StartsWith("write_chat")) >= 2);
        Assert.Contains("write_chat 안녕하세요 여러분 😊", host.CliCalls());
        Assert.Contains("write_chat /손인사1", host.CliCalls());

        Assert.Equal(HttpStatusCode.Conflict, (await c.PostAsJsonAsync("/api/chat/game", new { text = "안녕하세요 여러분", autoEmote = true })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await c.PostAsJsonAsync("/api/chat/game", new { text = "   " })).StatusCode);
        Assert.Equal(1, (await TestHost.Data(await c.GetAsync("/api/chat/game/log"))).GetArrayLength());

        var pv = await TestHost.Data(await c.PostAsJsonAsync("/api/chat/game/preview", new { text = new string('가', 60) }));
        Assert.Equal(50, pv.GetProperty("count").GetInt32());
    }

    [Fact]
    public async Task Homework_SetForAnotherCharacter_RequiresKnownCharacterKey()
    {
        using var host = new TestHost();
        var c = await host.LocalAsync();
        // 알려지지 않은 캐릭터 키는 만들지 않고 404 (숙제 화면의 캐릭터별 수동 체크)
        Assert.Equal(HttpStatusCode.NotFound, (await c.PutAsJsonAsync("/api/homework/raid_cavrak", new { completed = true, characterKey = "없는서버_없는직업" })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await c.PutAsJsonAsync("/api/homework/raid_cavrak", new { characterKey = "없는서버_없는직업" })).StatusCode);
    }

    [Fact]
    public async Task Homework_ListSetAndReset()
    {
        using var host = new TestHost();
        var c = await host.LocalAsync();
        var board = await TestHost.Data(await c.GetAsync("/api/homework"));
        var shown = board.GetProperty("cards").EnumerateArray().Select(x => x.GetProperty("id").GetString()).ToList();
        foreach (var id in new[] { "raid_crateya", "raid_scars", "abyss_phantom_anchor" }) Assert.DoesNotContain(id, shown);   // 전투력 88,737: 적정 전투력 미달
        foreach (var id in new[] { "raid_cavrak", "raid_airel", "abyss_madness_cave" }) Assert.Contains(id, shown);
        Assert.Equal(25, shown.Count);   // 열려 있지 않은 레이드 3종과 잠시 끈 은동전·심층 던전은 목록에서 빠지고, 수치 입력(드릴 랭킹)은 카드가 아니다
        Assert.Equal("pending", Card(board, "raid_cavrak").GetProperty("status").GetString());   // 계정 도전과제로 오탐 안 됨

        Assert.Equal(HttpStatusCode.OK, (await c.PutAsJsonAsync("/api/homework/raid_cavrak", new { completed = true })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await c.PutAsJsonAsync("/api/homework/raid_cavrak", new { completed = true })).StatusCode);   // 멱등
        board = await TestHost.Data(await c.GetAsync("/api/homework"));
        Assert.Equal("manualDone", Card(board, "raid_cavrak").GetProperty("status").GetString());

        Assert.Equal(HttpStatusCode.BadRequest, (await c.PostAsJsonAsync("/api/homework/reset", new { scope = "all" })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await c.PostAsJsonAsync("/api/homework/reset", new { scope = "character" })).StatusCode);
        board = await TestHost.Data(await c.GetAsync("/api/homework"));
        Assert.Equal("pending", Card(board, "raid_cavrak").GetProperty("status").GetString());
        Assert.Equal(HttpStatusCode.NotFound, (await c.PutAsJsonAsync("/api/homework/nope", new { completed = true })).StatusCode);
    }

    [Fact]
    public async Task AiAsk_StopCommandActs_QuestionAboutStopGoesToEngine()
    {
        using var host = new TestHost();
        var c = await host.LocalAsync();

        var stop = await Ndjson(await c.PostAsJsonAsync("/api/ai/ask", new { text = "멈춰!" }));
        Assert.Equal("action", stop[0].GetProperty("type").GetString());
        await WaitFor(() => host.CliCalls().Contains("stop_action"));

        var before = host.CliCalls().Count(x => x == "stop_action");
        var q = await Ndjson(await c.PostAsJsonAsync("/api/ai/ask", new { text = "정지 기능 알려줘" }));
        Assert.Contains(q, l => l.GetProperty("type").GetString() == "token");
        Assert.Equal("done", q[^1].GetProperty("type").GetString());
        Assert.Equal(before, host.CliCalls().Count(x => x == "stop_action"));

        var gather = await Ndjson(await c.PostAsJsonAsync("/api/ai/ask", new { text = "사과 20개 캐줘" }));
        Assert.Equal("intent", gather[0].GetProperty("type").GetString());
        Assert.Equal(20, gather[0].GetProperty("count").GetInt32());
        Assert.DoesNotContain(host.CliCalls(), x => x.StartsWith("execute_gathering"));   // 확인 카드만, 실행 안 함
    }

    [Fact]
    public async Task Personas_CrudAndGenerateDraft()
    {
        using var host = new TestHost();
        var c = await host.LocalAsync();
        var p = await TestHost.Data(await c.PostAsJsonAsync("/api/personas", new { name = "츤데레 메이드", emoji = "🎀", prompt = "흥! 이라고 말한다" }));
        var id = p.GetProperty("id").GetString();
        Assert.Equal(1, (await TestHost.Data(await c.GetAsync("/api/personas"))).GetArrayLength());
        Assert.Equal(HttpStatusCode.OK, (await c.PutAsJsonAsync($"/api/personas/{id}", new { name = "메이드", prompt = "공손하게" })).StatusCode);

        var line = await TestHost.Data(await c.PostAsJsonAsync("/api/chatter/line", new { persona = "custom", customId = id }));
        Assert.True(line.GetProperty("count").GetInt32() <= 50);

        Assert.Equal(HttpStatusCode.OK, (await c.DeleteAsync($"/api/personas/{id}")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await c.PostAsJsonAsync("/api/personas", new { name = "", prompt = "x" })).StatusCode);

        await c.PutAsJsonAsync("/api/ai/engines/current", new { id = "builtin:guide" });
        var draft = await TestHost.Data(await c.PostAsJsonAsync("/api/personas/generate", new { request = "공주기사" }));
        Assert.Equal("🛡️", draft.GetProperty("emoji").GetString());
        Assert.Equal(0, (await TestHost.Data(await c.GetAsync("/api/personas"))).GetArrayLength());   // 초안은 저장하지 않음
    }

    [Fact]
    public async Task Engines_UnknownIdIs404()
    {
        using var host = new TestHost();
        var c = await host.LocalAsync();
        Assert.Equal(HttpStatusCode.NotFound, (await c.PutAsJsonAsync("/api/ai/engines/current", new { id = "nope" })).StatusCode);
        var d = await TestHost.Data(await c.GetAsync("/api/ai/engines"));
        Assert.Equal("builtin:guide", d.GetProperty("current").GetString());
    }

    [Fact]
    public async Task CliFailure_MapsToErrorCode()
    {
        using var host = new TestHost();
        var c = await host.LocalAsync();
        Environment.SetEnvironmentVariable("FAKECLI_FAIL_GET_MY_INFO", "3");
        try
        {
            var r = await c.GetAsync("/api/character");
            Assert.Equal(HttpStatusCode.BadGateway, r.StatusCode);
            Assert.Equal("CLI_FAILED", await TestHost.ErrorCode(r));
        }
        finally
        {
            Environment.SetEnvironmentVariable("FAKECLI_FAIL_GET_MY_INFO", null);
        }
    }

    private static JsonElement Card(JsonElement board, string id) =>
        board.GetProperty("cards").EnumerateArray().Single(x => x.GetProperty("id").GetString() == id);

    private static async Task<List<JsonElement>> Ndjson(HttpResponseMessage r)
    {
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        Assert.StartsWith("application/x-ndjson", r.Content.Headers.ContentType?.ToString());
        var text = await r.Content.ReadAsStringAsync();
        return text.Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(l => JsonDocument.Parse(l).RootElement.Clone()).ToList();
    }

    private static async Task<JsonElement> ReadEvent(StreamReader reader, string name, TimeSpan timeout)
    {
        using var cts = new CancellationTokenSource(timeout);
        string? evt = null;
        while (!cts.IsCancellationRequested)
        {
            var line = await reader.ReadLineAsync(cts.Token);
            if (line == null) break;
            if (line.StartsWith("event: ")) evt = line[7..];
            else if (line.StartsWith("data: ") && evt == name) return JsonDocument.Parse(line[6..]).RootElement.Clone();
        }
        throw new TimeoutException($"SSE 이벤트 '{name}'를 받지 못했습니다.");
    }

    [Fact]
    public async Task LocalTab_LeavesAMarker_WhileConnected_AndClearsItWhenTheTabCloses()
    {
        using var host = new TestHost();
        var hub = Microsoft.Extensions.DependencyInjection.ServiceProviderServiceExtensions.GetRequiredService<MobiMate.Web.Infrastructure.SseHub>(host.Services);
        var marker = Path.Combine(host.StorageDir, "tab-open.marker");
        Assert.False(hub.HadLocalTabRecently(TimeSpan.FromMinutes(5)));          // 아직 탭이 없다 → 새 탭을 바로 연다

        var c = await host.LocalAsync();
        var sse = await c.GetAsync("/api/events", HttpCompletionOption.ResponseHeadersRead);
        await WaitFor(() => hub.LocalConnectionCount == 1);
        Assert.True(File.Exists(marker));
        Assert.True(hub.HadLocalTabRecently(TimeSpan.FromMinutes(5)));           // 재시작·재배포 직후면 이 탭이 다시 붙기를 기다린다

        sse.Dispose();                                                            // 사용자가 탭을 닫음
        await WaitFor(() => hub.LocalConnectionCount == 0 && !File.Exists(marker), 8000);
        Assert.False(hub.HadLocalTabRecently(TimeSpan.FromMinutes(5)));          // 닫았으면 다음 실행은 새 탭을 연다
    }

    private static async Task WaitFor(Func<bool> cond, int ms = 5000)
    {
        var sw = Stopwatch.StartNew();
        while (!cond())
        {
            if (sw.ElapsedMilliseconds > ms) throw new TimeoutException();
            await Task.Delay(25);
        }
    }
}
