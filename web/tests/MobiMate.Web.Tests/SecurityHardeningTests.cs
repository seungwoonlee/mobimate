using System.Net;
using System.Text;
using System.Text.Json;
using MobiMate.Web.Endpoints;
using Xunit;

namespace MobiMate.Web.Tests;

/// <summary>보안 감사(2026-11-12) 후속: CLI 경로 변경 가드, 해석기 거부, LAN 모드 PC 전용, 로그 한 줄화</summary>
public class SecurityHardeningTests
{
    private static HttpRequestMessage Put(string url, object body, bool header = true, string? host = null, string? origin = null)
    {
        var r = new HttpRequestMessage(HttpMethod.Put, url) { Content = new StringContent(JsonSerializer.Serialize(body), Encoding.UTF8, "application/json") };
        if (header) r.Headers.Add("X-MobiMate-Req", "1");
        if (host != null) r.Headers.Host = host;
        if (origin != null) r.Headers.Add("Origin", origin);
        return r;
    }

    [Theory]
    [InlineData(@"C:\Windows\System32\WindowsPowerShell\v1.0\powershell.exe")]
    [InlineData(@"C:\Windows\System32\cmd.exe")]
    [InlineData(@"C:\Windows\System32\mshta.exe")]
    public void Validator_RejectsInterpreters(string path) =>
        Assert.Equal("명령을 해석하는 프로그램은 CLI로 지정할 수 없습니다.", CliPathValidator.Validate(path));

    [Fact]
    public async Task CliPath_FromLoopbackButWithoutTheAppHeader_IsRejected()
    {
        using var host = new TestHost();
        var local = await host.LocalAsync();
        var r = await local.SendAsync(Put("/api/settings", new { cliPath = @"C:\Windows\System32\cmd.exe" }, header: false));
        Assert.Equal(HttpStatusCode.Forbidden, r.StatusCode);   // 다른 웹페이지가 보낼 수 없는 형식이다
    }

    [Fact]
    public async Task CliPath_WithAForeignHostName_IsRejected_EvenFromLoopback()
    {
        using var host = new TestHost();
        var local = await host.LocalAsync();
        var r = await local.SendAsync(Put("/api/settings", new { cliPath = @"C:\Windows\System32\cmd.exe" }, host: "attacker.example:17800"));
        Assert.Equal(HttpStatusCode.Forbidden, r.StatusCode);   // DNS 리바인딩: 원격 IP는 루프백이지만 Host가 다르다
        Assert.Equal("HOST_NOT_ALLOWED", await TestHost.ErrorCode(r));
    }

    [Fact]
    public async Task CliPath_RealRequestFromTheApp_StillReachesTheValidator()
    {
        using var host = new TestHost();
        var local = await host.LocalAsync();
        var r = await local.SendAsync(Put("/api/settings", new { cliPath = @"C:\Windows\System32\cmd.exe" }));
        Assert.Equal(HttpStatusCode.BadRequest, r.StatusCode);   // 가드는 통과하고 해석기라서 검증에서 거절
    }

    [Fact]
    public async Task LanMode_CannotBeSwitchedFromAPhone()
    {
        using var host = new TestHost();
        var local = await host.LocalAsync();
        var phone = await host.LanAsync(local);
        var r = await phone.SendAsync(Put("/api/lan", new { enabled = false }));
        Assert.Equal(HttpStatusCode.Forbidden, r.StatusCode);
        Assert.Equal("PC_ONLY", await TestHost.ErrorCode(r));
    }

    [Fact]
    public async Task PaidAiEngine_IsForThePcOnly()
    {
        using var host = new TestHost { ClaudePath = @"C:\없는폴더\claude.exe" };
        var local = await host.LocalAsync();
        var phone = await host.LanAsync(local);
        var pick = new { id = "cli:claude", confirmPaid = true };

        Assert.Equal("PC_ONLY", await TestHost.ErrorCode(await phone.SendAsync(Put("/api/ai/engines/current", pick))));
        Assert.Equal(HttpStatusCode.Forbidden, (await local.SendAsync(Put("/api/ai/engines/current", pick, header: false))).StatusCode);   // 다른 웹페이지
        Assert.Equal(HttpStatusCode.Forbidden, (await local.SendAsync(Put("/api/ai/engines/current", pick, host: "attacker.example:17800"))).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await phone.SendAsync(Put("/api/ai/engines/current", new { id = "builtin:guide" }))).StatusCode);   // 무료는 폰에서도 된다
        Assert.Equal(HttpStatusCode.OK, (await local.SendAsync(Put("/api/ai/engines/current", pick))).StatusCode);

        // PC에서 유료로 골라 둔 동안에도 폰의 요청은 유료 엔진에 닿지 않는다
        async Task<string> Post(HttpClient c, string url, object body)
        {
            var r = Put(url, body);
            r.Method = HttpMethod.Post;
            return await (await c.SendAsync(r)).Content.ReadAsStringAsync();
        }
        Assert.Contains("PC 본체에서만", await Post(phone, "/api/ai/ask", new { text = "골드 버는 법" }));
        Assert.Contains("PC_ONLY", await Post(phone, "/api/personas/generate", new { request = "공주기사" }));
        Assert.Contains("PC_ONLY", await Post(phone, "/api/chatter/line", new { persona = "Scrooge" }));
        Assert.Contains("\"stop\"", await Post(phone, "/api/ai/ask", new { text = "멈춰!" }));   // 게임 명령은 폰에서도 그대로 된다
        Assert.Contains("시작 실패", await Post(local, "/api/ai/ask", new { text = "골드 버는 법" }));   // PC에서는 엔진까지 간다
    }

    [Fact]
    public void ClientErrorLog_LineBreaksBecomeSpaces() =>
        Assert.Equal("a  b c", CommsEndpoints.OneLine("a\r\nb\tc"));
}
