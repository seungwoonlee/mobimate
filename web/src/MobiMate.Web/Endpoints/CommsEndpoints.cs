using System.Collections.Concurrent;
using MobiMate.Web.Hosting;
using MobiMate.Web.Infrastructure;
using MobiMate.Web.Lan;
using MobiMate.Web.Services;
using MobiMate.Web.Voice;

namespace MobiMate.Web.Endpoints;

/// <summary>SttOriginal: 음성 초안을 고쳐 보낼 때 고치기 전 인식 글자. 누적 학습(V3)이 읽는다 — 로그·파일에는 남기지 않는다.</summary>
public sealed record ChatRequest(string? Text, bool? AutoEmote, string? Source = null, string? SttOriginal = null);
public sealed record ChatterRequest(string? Persona, string? CustomId);
public sealed record PersonaRequest(string? Name, string? Emoji, string? Prompt);
public sealed record PersonaGenerateRequest(string? Request);
public sealed record EngineSelectRequest(string? Id, bool? ConfirmPaid);
public sealed record AskRequest(string? Text);
public sealed record SettingsRequest(int? MaxRefreshSec, bool? AutoEmoteDefault, string? CliPath, string? ChatterPersona = null, bool? SmartEmote = null, bool? PersonaTone = null);
public sealed record ClientErrorRequest(string? Message, string? Source, string? Stack);

/// <summary>채팅·아무말·페르소나·AI·설정·SSE (요구사양서 §7).</summary>
public static class CommsEndpoints
{
    private const int MaxNameLength = 20;
    private const int MaxPromptLength = 300;
    private static readonly ConcurrentDictionary<string, (int Count, DateTimeOffset Window)> ClientErrorRate = new();

    public static void Map(WebApplication app)
    {
        var api = app.MapGroup("/api");

        // ── 게임 채팅 (FR-GC) ──
        api.MapPost("/chat/game/preview", (ChatRequest req, WebSettingsStore s) =>
            ApiResults.Ok(ChatService.Preview(req.Text, req.AutoEmote ?? s.Current.AutoEmoteDefault)));

        api.MapPost("/chat/game", async (HttpContext ctx, ChatRequest req, ChatService chat, WebSettingsStore s, VoiceVocabulary vocab, CancellationToken ct) =>
        {
            // 출처는 "직접", "아무말 · <페르소나>", "음성"만 받는다 (FR-GC-05). 그 밖의 값은 "직접"으로 둔다
            var source = req.Source is { Length: <= 40 } src && (src == "음성" || src.StartsWith("아무말", StringComparison.Ordinal)) ? src : "직접";
            var (status, entry) = await chat.SendAsync(req.Text, req.AutoEmote ?? s.Current.AutoEmoteDefault, source, ClientId.Of(ctx), ct, sendBehaviour: source != "음성");
            // 누적 학습 (FR-VC-08): 사람이 쓴 글(직접·음성)만 배운다. 한마디(아무말) 대사는 생성된 글이라 배우지 않는다.
            // 고치기 전 인식 글자는 음성 초안일 때만 받고, 로그·파일에는 남기지 않는다.
            // 학습은 이 PC의 화면에서 온 요청만: 인증이 없는 LAN의 다른 기기나 다른 웹페이지가 sttOriginal을 실어 학습 쌍을 주입하지 못하게
            // (같은 쌍을 두 번 보내면 활성화되므로). 채팅 전송 자체는 어느 기기에서든 된다.
            var mayLearn = ClientId.IsLocal(ctx) && ctx.Request.Headers[SttGuard.HeaderName] == "1"
                && SttGuard.HostAllowed(ctx, ctx.RequestServices.GetRequiredService<ILanHosts>());
            if (mayLearn && status == ChatSendStatus.Sent && (source == "직접" || source == "음성"))
                vocab.Learn(req.Text ?? "", source == "음성" ? req.SttOriginal : null);
            return status switch
            {
                ChatSendStatus.Sent => ApiResults.Ok(entry),
                ChatSendStatus.Empty => ApiResults.Error(400, "VALIDATION", "보낼 내용이 없습니다."),
                ChatSendStatus.Duplicate => ApiResults.Error(409, "DUPLICATE", "같은 문장을 방금 보냈습니다."),
                _ => ApiResults.Error(502, "CLI_FAILED", entry?.Error ?? "채팅 전송 실패"),
            };
        });

        api.MapGet("/chat/game/log", (ChatService chat) => ApiResults.Ok(chat.Log()));

        // ── 아무말 한마디 (FR-CH-02) ──
        api.MapPost("/chatter/line", async (HttpContext ctx, ChatterRequest req, AiEngineManager engines, ChatterLineService lines, SnapshotManager snapshots, GameStateCache state, GameViews views, CancellationToken ct) =>
        {
            if (!Enum.TryParse<ChatterPersona>(req.Persona, ignoreCase: true, out var persona))
                return ApiResults.Error(400, "VALIDATION", "알 수 없는 페르소나입니다.");
            CustomPersona? custom = null;
            if (persona == ChatterPersona.Custom)
            {
                custom = snapshots.LoadCustomPersonas().FirstOrDefault(p => p.Id == req.CustomId);
                if (custom == null) return ApiResults.Error(404, "NOT_FOUND", "없는 커스텀 페르소나입니다.");
            }
            if (SttGuard.CheckPaidEngine(ctx, engines.CurrentEngine) is { } denied) return denied;
            if (state.IsHeaderStale) await views.HeaderAsync(ct);
            var line = await lines.GenerateLineAsync(persona, custom, state.BuildChatterContext(), ct);
            return ApiResults.Ok(new { text = line.Raw, final = line.Text, usedFallback = line.UsedFallback, count = ChatText.Count(line.Text) });
        });

        // ── 커스텀 페르소나 (FR-CH-04, FR-CH-07) ──
        api.MapGet("/personas", (SnapshotManager s) => ApiResults.Ok(s.LoadCustomPersonas()));

        api.MapPost("/personas", (PersonaRequest req, SnapshotManager s, SseHub hub) =>
        {
            if (Validate(req) is { } err) return err;
            var p = new CustomPersona { Name = req.Name!.Trim(), TagEmoji = Emoji(req.Emoji), SystemPrompt = req.Prompt!.Trim() };
            if (!s.SaveCustomPersona(p)) return ApiResults.Error(503, "STORAGE_UNAVAILABLE", "페르소나를 저장하지 못했습니다. 잠시 후 다시 시도하세요.");
            hub.Broadcast("state.changed", new { keys = new[] { "personas" } });
            return ApiResults.Ok(p);
        });

        api.MapPut("/personas/{id}", (string id, PersonaRequest req, SnapshotManager s, SseHub hub) =>
        {
            if (Validate(req) is { } err) return err;
            var p = s.LoadCustomPersonas().FirstOrDefault(x => x.Id == id);
            if (p == null) return ApiResults.Error(404, "NOT_FOUND", "없는 페르소나입니다.");
            p.Name = req.Name!.Trim();
            p.TagEmoji = Emoji(req.Emoji);
            p.SystemPrompt = req.Prompt!.Trim();
            if (!s.SaveCustomPersona(p)) return ApiResults.Error(503, "STORAGE_UNAVAILABLE", "페르소나를 저장하지 못했습니다. 잠시 후 다시 시도하세요.");
            hub.Broadcast("state.changed", new { keys = new[] { "personas" } });
            return ApiResults.Ok(p);
        });

        api.MapDelete("/personas/{id}", (string id, SnapshotManager s, SseHub hub) =>
        {
            if (!s.DeleteCustomPersona(id)) return ApiResults.Error(404, "NOT_FOUND", "없는 페르소나입니다.");
            hub.Broadcast("state.changed", new { keys = new[] { "personas" } });
            return ApiResults.Ok(new { deleted = id });
        });

        api.MapPost("/personas/generate", async (HttpContext ctx, PersonaGenerateRequest req, AiEngineManager engines, AiService ai, CancellationToken ct) =>
        {
            if (string.IsNullOrWhiteSpace(req.Request) || req.Request.Length > 200) return ApiResults.Error(400, "VALIDATION", "요청은 1~200자입니다.");
            await ai.EnsureDiscoveredAsync(ct);
            if (SttGuard.CheckPaidEngine(ctx, engines.CurrentEngine) is { } denied) return denied;
            var draft = await PersonaGenerator.GenerateAsync(req.Request, engines.CurrentEngine, ct);
            return ApiResults.Ok(draft);   // 초안만 돌려주고 저장하지 않는다
        });

        // ── AI 도우미 (FR-AI) ──
        api.MapGet("/ai/engines", async (AiService ai, CancellationToken ct) =>
        {
            await ai.EnsureDiscoveredAsync(ct);
            return ApiResults.Ok(ai.Describe());
        });

        api.MapPost("/ai/engines/discover", async (AiService ai, SseHub hub, CancellationToken ct) =>
        {
            await ai.DiscoverAsync(ct);
            hub.Broadcast("state.changed", new { keys = new[] { "engine" } });
            return ApiResults.Ok(ai.Describe());
        });

        // AI 한 번에 설치(winget → Ollama 켜기 → gemma4:e4b 받기 → 기본 엔진으로). 프로그램을 설치하는 요청이라 이 PC 본체에서, 앱 화면에서 온 것만 받는다(DNS 리바인딩 대비).
        api.MapGet("/ai/install", (OllamaInstaller i) => ApiResults.Ok(OllamaInstaller.Dto(i.State)));
        api.MapPost("/ai/install", (HttpContext ctx, OllamaInstaller i, ILanHosts lanHosts) =>
        {
            if (!SttGuard.HostAllowed(ctx, lanHosts)) return ApiResults.Error(403, "HOST_NOT_ALLOWED", "허용되지 않은 주소로 접속했습니다.");
            if (SttGuard.CheckWrite(ctx) is { } bad) return bad;
            if (SttGuard.CheckPcOnly(ctx) is { } notPc) return notPc;
            var started = i.Start();   // 이미 돌고 있어도 오류가 아니다: 현재 상태를 돌려준다
            return ApiResults.Ok(new { started, install = OllamaInstaller.Dto(i.State) });
        });

        api.MapPut("/ai/engines/current", async (HttpContext ctx, EngineSelectRequest req, AiEngineManager engines, AiService ai, CancellationToken ct) =>
        {
            await ai.EnsureDiscoveredAsync(ct);
            if (SttGuard.CheckPaidEngine(ctx, engines.AvailableEngines.FirstOrDefault(e => e.Info.Id == req.Id)) is { } denied) return denied;
            return ai.Select(req.Id ?? "", req.ConfirmPaid == true) switch
            {
                SelectEngineResult.Selected => ApiResults.Ok(ai.Describe()),
                SelectEngineResult.NotFound => ApiResults.Error(404, "NOT_FOUND", "없는 엔진입니다."),
                SelectEngineResult.NeedsPaidConfirmation => ApiResults.Error(409, "CONFIRM_PAID", "계정 과금 엔진입니다. 확인 후 다시 요청하세요."),
                _ => ApiResults.Error(503, "STORAGE_UNAVAILABLE", "설정을 저장하지 못했습니다."),
            };
        });

        api.MapPost("/ai/ask", async (HttpContext ctx, AskRequest req, AiService ai) =>
        {
            if (string.IsNullOrWhiteSpace(req.Text) || req.Text.Length > 500)
            {
                await ApiResults.Error(400, "VALIDATION", "질문은 1~500자입니다.").ExecuteAsync(ctx);
                return;
            }
            try
            {
                await ai.AskAsync(ctx, req.Text.Trim(), ctx.RequestAborted);
            }
            catch (OperationCanceledException) when (ctx.RequestAborted.IsCancellationRequested)
            {
                // 사용자가 중지함 (FR-AI-08)
            }
        });

        // ── 설정 (FR-ST) ──
        api.MapGet("/settings", (WebSettingsStore s, GameCli cli) => ApiResults.Ok(new
        {
            MaxRefreshSec = Math.Min(30, s.Current.MaxRefreshSec), s.Current.AutoEmoteDefault, s.Current.LanEnabled, s.Current.ChatterPersona, smartEmote = s.Current.ChatSmartEmote, personaTone = s.Current.ChatPersonaTone, cliPath = cli.CliPath, cliAvailable = cli.IsAvailable,
        }));

        api.MapPut("/settings", async (HttpContext ctx, SettingsRequest req, WebSettingsStore s, GameCli cli, StatusMonitor status, SseHub hub, ILanHosts lanHosts) =>
        {
            if (req.MaxRefreshSec is < 15 or > 30) return ApiResults.Error(400, "VALIDATION", "자동 갱신 최대 주기는 15~30초입니다.");
            if (req.ChatterPersona != null && !IsPersonaValue(req.ChatterPersona)) return ApiResults.Error(400, "VALIDATION", "알 수 없는 페르소나입니다.");
            if (req.CliPath != null)
            {
                if (!ClientId.IsLocal(ctx)) return ApiResults.Error(403, "LOOPBACK_ONLY", "CLI 경로는 게임 PC에서만 바꿀 수 있습니다.");
                // 실행 파일을 바꾸는 요청이라 원격 IP만으로는 부족하다: 다른 웹페이지가 도메인을 이 PC로 돌려 붙여도(DNS 리바인딩) 원격 IP는 루프백이다.
                // Host가 이 서버 주소여야 하고, 앱 화면만 보내는 헤더·JSON 형식·같은 Origin을 요구한다 (보안 감사 H-1, 음성 입력과 같은 가드).
                if (!SttGuard.HostAllowed(ctx, lanHosts)) return ApiResults.Error(403, "HOST_NOT_ALLOWED", "허용되지 않은 주소로 접속했습니다.");
                if (SttGuard.CheckWrite(ctx) is { } guard) return guard;
                if (CliPathValidator.Validate(req.CliPath) is { } why) return ApiResults.Error(400, "VALIDATION", why);
            }
            if (!s.Update(x =>
                {
                    if (req.MaxRefreshSec is { } m) x.MaxRefreshSec = m;
                    if (req.AutoEmoteDefault is { } a) x.AutoEmoteDefault = a;
                    if (req.SmartEmote is { } se) x.ChatSmartEmote = se;
                    if (req.PersonaTone is { } pt) x.ChatPersonaTone = pt;
                    if (req.CliPath != null) x.CliPath = req.CliPath;
                    if (req.ChatterPersona != null) x.ChatterPersona = req.ChatterPersona;
                }))
                return ApiResults.Error(503, "STORAGE_UNAVAILABLE", "설정을 저장하지 못했습니다.");

            if (req.CliPath != null)
            {
                cli.CliPath = req.CliPath;
                await status.CheckNowAsync(ctx.RequestAborted);
            }
            hub.Broadcast("state.changed", new { keys = new[] { "settings" } });
            return ApiResults.Ok(new { MaxRefreshSec = Math.Min(30, s.Current.MaxRefreshSec), s.Current.AutoEmoteDefault, s.Current.ChatterPersona, smartEmote = s.Current.ChatSmartEmote, personaTone = s.Current.ChatPersonaTone, cliPath = cli.CliPath, cliAvailable = cli.IsAvailable });
        });

        // ── 클라이언트 오류 보고 (FR-ST-03): 기기별 분당 10건 ──
        api.MapPost("/client-errors", (HttpContext ctx, ClientErrorRequest req, ILogger<ClientErrorRequest> log) =>
        {
            var id = ClientId.Of(ctx);
            var now = DateTimeOffset.UtcNow;
            var cur = ClientErrorRate.AddOrUpdate(id, _ => (1, now), (_, v) => now - v.Window > TimeSpan.FromMinutes(1) ? (1, now) : (v.Count + 1, v.Window));
            if (cur.Count > 10) return ApiResults.Error(429, "RATE_LIMITED", "오류 보고가 너무 많습니다.");
            log.LogWarning("클라이언트 오류 [{Device}] {Source}: {Message}", id, OneLine(Trim(req.Source, 100)), OneLine(Trim(req.Message, 300)));
            return ApiResults.Ok(new { received = true });
        });

        // ── SSE ──
        api.MapGet("/events", (HttpContext ctx, SseHub hub) => hub.Serve(ctx, ClientId.Of(ctx)));
    }

    private static bool IsPersonaValue(string v) =>
        (v.StartsWith("custom:", StringComparison.Ordinal) && v.Length is > 7 and <= 64)
        || (Enum.TryParse<ChatterPersona>(v, out var p) && p != ChatterPersona.Custom);

    private static IResult? Validate(PersonaRequest req)
    {
        if (string.IsNullOrWhiteSpace(req.Name) || req.Name.Trim().Length > MaxNameLength) return ApiResults.Error(400, "VALIDATION", $"이름은 1~{MaxNameLength}자입니다.");
        if (string.IsNullOrWhiteSpace(req.Prompt) || req.Prompt.Trim().Length > MaxPromptLength) return ApiResults.Error(400, "VALIDATION", $"말투 지침은 1~{MaxPromptLength}자입니다.");
        return null;
    }

    private static string Emoji(string? e) => string.IsNullOrWhiteSpace(e) ? "🎭" : ChatText.Truncate(e.Trim(), 4);

    /// <summary>제어 문자(줄바꿈 등)를 공백으로: 같은 LAN 기기가 로그 줄을 위조하지 못하게 한다 (보안 감사 L-2)</summary>
    internal static string OneLine(string s) => new(s.Select(c => char.IsControl(c) ? ' ' : c).ToArray());

    private static string Trim(string? s, int max) => string.IsNullOrEmpty(s) ? "" : s.Length <= max ? s : s[..max];
}

/// <summary>CLI 경로 검증 (SEC-09): 로컬 고정 드라이브의 존재하는 .exe만. UNC·네트워크 드라이브·상대 경로·링크 우회 거부.</summary>
public static class CliPathValidator
{
    /// <summary>인자를 명령으로 해석하는 프로그램: CLI 자리에 두면 채팅 본문 같은 인자가 명령이 된다 (보안 감사 H-1)</summary>
    private static readonly HashSet<string> Interpreters = new(StringComparer.OrdinalIgnoreCase)
    {
        "powershell", "pwsh", "cmd", "wscript", "cscript", "mshta", "wsl", "bash", "sh", "python", "pythonw", "py", "node", "java", "javaw",
        "rundll32", "regsvr32", "msiexec", "cmstp", "certutil", "bitsadmin", "msbuild", "installutil", "forfiles", "pcalua", "explorer",
    };

    public static string? Validate(string path)
    {
        if (string.IsNullOrWhiteSpace(path) || path.StartsWith(@"\\") || path.StartsWith("//") || !Path.IsPathFullyQualified(path))
            return "로컬 드라이브의 절대 경로만 쓸 수 있습니다.";
        if (!path.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) return ".exe 파일만 지정할 수 있습니다.";
        if (Interpreters.Contains(Path.GetFileNameWithoutExtension(path))) return "명령을 해석하는 프로그램은 CLI로 지정할 수 없습니다.";
        try
        {
            var root = Path.GetPathRoot(path);
            if (root == null || new DriveInfo(root).DriveType != DriveType.Fixed) return "로컬 고정 드라이브만 쓸 수 있습니다.";
            var info = new FileInfo(path);
            if (!info.Exists) return "파일이 없습니다.";
            if (info.LinkTarget != null)
            {
                var target = info.ResolveLinkTarget(returnFinalTarget: true)?.FullName;
                if (target == null || Validate(target) is { } why) return $"링크 대상이 허용되지 않습니다: {target}";
            }
            return null;
        }
        catch (Exception ex) when (ex is ArgumentException or IOException or UnauthorizedAccessException)
        {
            return "경로를 확인할 수 없습니다.";
        }
    }
}
