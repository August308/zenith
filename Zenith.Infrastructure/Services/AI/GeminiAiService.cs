using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Zenith.Application.Common.Interfaces;

namespace Zenith.Infrastructure.Services.AI;

// 🔧 (2026-08-25) QUYẾT ĐỊNH CUỐI (đồng bộ với SRS mục "Cập nhật AI provider 08/2026"):
// - Sinh văn bản/JSON (chat, summary, quiz, flashcard, CV grading): gọi Gemini QUA OPENROUTER
//   (OpenAI-compatible "/chat/completions") — KHÔNG gọi thẳng Google nữa.
// - Sinh embedding (RAG): gọi COHERE Embed v4.0 trực tiếp — KHÔNG dùng Gemini embedding.
//
// Lịch sử bug đã fix, theo thứ tự:
// 1. TextModel bị set nhầm giá trị dạng OpenRouter ("google/gemini-2.0-flash-exp:free" có
//    dấu "/") trong khi code build URL kiểu Google → 404.
// 2. Đổi qua OpenRouter free tier, nhưng model free bị OpenRouter rút/không ổn định
//    (nemotron trả lộ chain-of-thought + sai ngôn ngữ) → thử quay lại gọi Google trực tiếp.
// 3. Gọi Google trực tiếp: model "gemini-2.5-flash" bị ngừng cấp cho user mới → đổi
//    "gemini-3.6-flash", chạy OK vài phút... rồi Google trả 400 "API key not valid" dù
//    KHÔNG đổi gì — lỗi đã được xác nhận trên forum chính thức Google: key dạng "AQ."
//    (Authentication Key) mới đang trong giai đoạn migrate, auth chập chờn ngay cả khi dùng
//    đúng cách, chưa có fix từ phía Google.
// 4. QUYẾT ĐỊNH: quay lại OpenRouter cho text/JSON — key OpenRouter auth ổn định 100% các lần
//    test — dùng model Gemini PAID (rất rẻ, vd google/gemini-3.5-flash-lite) thay vì ":free".
// 5. Quiz/Flashcard fail âm thầm dù HTTP 200: model trả JSON kèm câu dẫn, code cũ chỉ cắt
//    phần thừa khi có dấu ``` → parse lỗi. Fix: ép response_format = json_object + luôn cắt
//    phần thừa quanh JSON bất kể có markdown hay không (xem GenerateJsonAsync).
// 6. OpenRouter KHÔNG có embedding API → dùng Cohere Embed v4.0 riêng cho phần này (free
//    Trial key, multilingual, hỗ trợ tiếng Việt tốt). Cohere output_dimension chỉ nhận
//    256/512/1024/1536 (KHÔNG có 768) → đổi VectorSize toàn hệ thống 768 → 1024.
//
// ⚠️ Gemini:ApiKey trong appsettings.json PHẢI là key OpenRouter (dạng "sk-or-v1-...") lấy
// tại https://openrouter.ai/keys — KHÔNG phải key Google (AIzaSy... / AQ....).
// ⚠️ Gemini:TextModel PHẢI là model id đầy đủ theo OpenRouter, có tiền tố provider
// (vd "google/gemini-3.5-flash-lite").
// ⚠️ Cohere:ApiKey PHẢI là key Cohere Trial lấy tại https://dashboard.cohere.com/api-keys.
public class GeminiAiService : IAiService
{
    private readonly IConfiguration _config;
    private readonly ILogger<GeminiAiService> _logger;
    private readonly HttpClient _openRouter;
    private readonly HttpClient _cohere;

    /// <summary>
    /// 🆕 (2026-12-17, đợt 55) Nơi báo số token sau MỖI lượt gọi OpenRouter — ví token trừ theo con số này. Tuỳ chọn
    /// (null ⇒ không đếm) để công cụ dòng lệnh / bộ đánh giá dựng dịch vụ này mà không cần cả hệ thống ví.
    /// </summary>
    private readonly IAiUsageRecorder? _usage;

    private string ApiKey       => _config["Gemini:ApiKey"] ?? throw new InvalidOperationException("Gemini:ApiKey missing");
    private string TextModel    => _config["Gemini:TextModel"] ?? "google/gemini-3.5-flash-lite";
    private string CohereApiKey => _config["Cohere:ApiKey"] ?? throw new InvalidOperationException("Cohere:ApiKey missing");
    private string CohereModel  => _config["Cohere:EmbedModel"] ?? "embed-v4.0";
    private int    OutputDim    => int.TryParse(_config["Cohere:OutputDimension"], out var d) ? d : 1024;

    public GeminiAiService(IConfiguration config, ILogger<GeminiAiService> logger, IHttpClientFactory factory,
        IAiUsageRecorder? usage = null)
    {
        _config = config; _logger = logger; _usage = usage;
        _openRouter = factory.CreateClient("Gemini"); // BaseAddress = https://openrouter.ai/api/v1/ (xem Program.cs)
        _cohere     = factory.CreateClient("Cohere");  // BaseAddress = https://api.cohere.com/v2/ (xem Program.cs)
    }

    private HttpRequestMessage BuildOpenRouterRequest(string path, object body)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, path);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", ApiKey);
        request.Headers.TryAddWithoutValidation("HTTP-Referer", "https://zenith.local");
        request.Headers.TryAddWithoutValidation("X-Title", "Zenith AI Student OS");
        request.Content = JsonContent.Create(body);
        return request;
    }

    public async Task<string> GenerateTextAsync(string prompt, string? systemPrompt = null, CancellationToken ct = default)
    {
        var messages = new List<object>();
        if (!string.IsNullOrWhiteSpace(systemPrompt))
            messages.Add(new { role = "system", content = systemPrompt });
        messages.Add(new { role = "user", content = prompt });

        var body = new Dictionary<string, object>
        {
            ["model"] = TextModel,
            ["messages"] = messages,
            ["temperature"] = 0.7,
            ["max_tokens"] = 2048
        };

        return await SendChatCompletionAsync(body, ct);
    }

    /// <summary>
    /// 🆕 (2026-08-27) Streaming qua OpenRouter. OpenRouter tương thích OpenAI nên bật streaming
    /// chỉ cần thêm "stream": true; server trả về SSE, mỗi dòng dạng:
    ///     data: {"choices":[{"delta":{"content":"…"}}]}
    /// và kết thúc bằng: data: [DONE]
    ///
    /// 3 điểm bắt buộc phải chú ý, đều đã xử lý bên dưới:
    /// 1. HttpCompletionOption.ResponseHeadersRead — BẮT BUỘC. Mặc định HttpClient đợi tải xong
    ///    TOÀN BỘ body rồi mới trả về, tức là mất sạch ý nghĩa của streaming (vẫn chờ như cũ).
    /// 2. KHÔNG retry ở đây (khác SendChatCompletionAsync có 3 lần thử). Khi đã bắt đầu đẩy chữ
    ///    ra màn hình mà retry thì người dùng sẽ thấy câu trả lời bị lặp/nhảy lung tung — thà
    ///    hỏng dứt khoát để client tự lùi về đường không streaming (/chat/send).
    /// 3. "yield return" KHÔNG được nằm trong try/catch (C# cấm) — nên phần parse JSON tách ra
    ///    hàm riêng DocKhung, còn vòng lặp ở đây không có try/catch nào.
    /// </summary>
    public async IAsyncEnumerable<string> GenerateTextStreamAsync(
        string prompt,
        string? systemPrompt = null,
        [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken ct = default)
    {
        var messages = new List<object>();
        if (!string.IsNullOrWhiteSpace(systemPrompt))
            messages.Add(new { role = "system", content = systemPrompt });
        messages.Add(new { role = "user", content = prompt });

        var body = new Dictionary<string, object>
        {
            ["model"] = TextModel,
            ["messages"] = messages,
            ["temperature"] = 0.7,
            ["max_tokens"] = 2048,
            ["stream"] = true
        };

        using var request = BuildOpenRouterRequest("chat/completions", body);
        using var resp = await _openRouter.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct);

        if (!resp.IsSuccessStatusCode)
        {
            var err = await resp.Content.ReadAsStringAsync(ct);
            _logger.LogWarning("OpenRouter stream trả lỗi {Status}: {Body}", (int)resp.StatusCode, err);
            throw new HttpRequestException($"OpenRouter stream lỗi {(int)resp.StatusCode}");
        }

        using var stream = await resp.Content.ReadAsStreamAsync(ct);
        using var reader = new StreamReader(stream);

        // 🆕 (2026-12-17, đợt 55) Số token của lượt streaming tới trong khung SSE CUỐI (OpenRouter luôn gửi, không cần
        // tham số). Đếm thêm số ký tự đã nhận để ƯỚC LƯỢNG khi luồng đứt trước khung đó (người dùng đóng tab, mạng rớt):
        // phần đã sinh vẫn bị nhà cung cấp tính tiền, nên không được thành miễn phí. Ghi sổ trong finally để chạy cả khi
        // vòng lặp dừng giữa chừng — kể cả khi bên đọc dừng lấy chữ (dispose enumerator).
        AiUsage? soToken = null;
        long soKyTuTraLoi = 0;
        // 🔧 (2026-12-24, đợt 63) Chỉ coi là TRẢ LỜI XONG khi mô hình nói là xong: có [DONE] hoặc finish_reason bình thường.
        // Nhà cung cấp hỏng giữa chừng thì mã HTTP đã gửi đi là 200, nên lỗi tới dưới dạng một khung SSE mang "error" (kèm
        // finish_reason = "error"), hoặc luồng đơn giản là đóng. Bản cũ bỏ qua cả hai ⇒ nửa câu được lưu, được kiểm chứng "bám
        // nguồn" và đưa vào bộ nhớ đệm như câu hoàn chỉnh — hỏi lại vẫn ra nửa câu. Ném lỗi ở đây thì đường báo lỗi có sẵn
        // (SendMessageStreamCommand) lo phần còn lại.
        var daXong = false;
        try
        {
            while (true)
            {
                var line = await reader.ReadLineAsync(ct);
                if (line == null) break;                       // hết luồng
                if (!line.StartsWith("data:")) continue;       // bỏ dòng trống / comment giữ kết nối

                var payload = line[5..].Trim();
                if (payload.Length == 0) continue;
                if (payload == "[DONE]") { daXong = true; break; }

                soToken = TryReadUsage(payload) ?? soToken;
                var khung = DocKhung(payload);
                if (!string.IsNullOrEmpty(khung.Chu))
                {
                    soKyTuTraLoi += khung.Chu.Length;
                    yield return khung.Chu;
                }
                if (khung.Loi is { } loi)
                {
                    _logger.LogWarning("OpenRouter báo lỗi giữa luồng sau {N} ký tự: {Loi}", soKyTuTraLoi, loi);
                    throw new HttpRequestException("OpenRouter đứt giữa luồng trả lời");
                }
                daXong |= khung.KetThuc;
            }
            if (!daXong)
            {
                _logger.LogWarning("OpenRouter đóng luồng sau {N} ký tự mà không có [DONE]", soKyTuTraLoi);
                throw new HttpRequestException("OpenRouter đóng luồng trước khi trả lời xong");
            }
        }
        finally
        {
            await GhiSoTokenAsync(soToken ?? UocLuong(DoDaiPrompt(prompt, systemPrompt), soKyTuTraLoi));
        }
    }

    /// <summary>
    /// 🆕 (2026-12-17, đợt 55) Đọc khối "usage" (prompt_tokens, completion_tokens) từ một phản hồi hoặc một khung SSE.
    /// Không có / hỏng ⇒ null — nơi gọi tự ước lượng, không bao giờ coi là 0 token.
    /// </summary>
    private static AiUsage? TryReadUsage(string json)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            return ReadUsage(doc.RootElement);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static AiUsage? ReadUsage(JsonElement root)
    {
        if (root.ValueKind != JsonValueKind.Object
            || !root.TryGetProperty("usage", out var u) || u.ValueKind != JsonValueKind.Object) return null;
        static int So(JsonElement e, string ten)
            => e.TryGetProperty(ten, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetInt32(out var n) ? Math.Max(0, n) : 0;
        var vao = So(u, "prompt_tokens");
        var ra = So(u, "completion_tokens");
        if (vao + ra == 0)
        {
            // Vài nhà cung cấp chỉ báo total_tokens: tính hết vào phần vào cho đủ tổng.
            var tong = So(u, "total_tokens");
            if (tong == 0) return null;
            vao = tong;
        }
        return new AiUsage(vao, ra);
    }

    /// <summary>Ước lượng khi không có số thật — xem TokenBudget.EstimateTokens.</summary>
    private static AiUsage UocLuong(long kyTuVao, long kyTuRa)
        => new(Zenith.Application.Features.Tokens.TokenBudget.EstimateTokens(kyTuVao),
               Zenith.Application.Features.Tokens.TokenBudget.EstimateTokens(kyTuRa), Estimated: true);

    private static long DoDaiPrompt(string prompt, string? systemPrompt) => (prompt?.Length ?? 0) + (systemPrompt?.Length ?? 0);

    /// <summary>Độ dài prompt của một thân yêu cầu (đếm mọi chuỗi trong "messages") — dùng cho ước lượng.</summary>
    private static long DoDaiPrompt(object body)
    {
        try
        {
            using var doc = JsonDocument.Parse(JsonSerializer.Serialize(body));
            if (!doc.RootElement.TryGetProperty("messages", out var ms)) return 0;
            long tong = 0;
            void Dem(JsonElement e)
            {
                switch (e.ValueKind)
                {
                    case JsonValueKind.String: tong += e.GetString()?.Length ?? 0; break;
                    case JsonValueKind.Array: foreach (var x in e.EnumerateArray()) Dem(x); break;
                    case JsonValueKind.Object:
                        foreach (var p in e.EnumerateObject())
                            // Ảnh gửi dạng data URL base64: mô hình tính ảnh theo ô ảnh chứ không theo ký tự base64 —
                            // đếm chuỗi đó là ước lượng ra hàng trăm nghìn token cho một hình.
                            if (p.Name != "image_url") Dem(p.Value);
                        break;
                }
            }
            Dem(ms);
            return tong;
        }
        catch (Exception)
        {
            return 0;
        }
    }

    /// <summary>Báo số token cho ví. Hợp đồng IAiUsageRecorder là không ném; bọc thêm một lớp để chắc chắn.</summary>
    private async Task GhiSoTokenAsync(AiUsage usage)
    {
        if (_usage == null || usage.TotalTokens <= 0) return;
        try { await _usage.RecordAsync(usage); }
        catch (Exception ex) { _logger.LogWarning(ex, "Không ghi được số token của lượt gọi AI"); }
    }

    /// <summary>Nội dung có ích của một khung SSE. Loi khác null ⇒ nhà cung cấp hỏng giữa chừng.</summary>
    private readonly record struct KhungSse(string? Chu, bool KetThuc, string? Loi);

    /// <summary>
    /// Đọc một khung SSE: phần chữ mới, đã kết thúc bình thường chưa, có báo lỗi không. JSON hỏng hoặc khung chỉ mang
    /// role/usage ⇒ khung rỗng — bỏ qua chứ không làm đứt cả luồng.
    /// </summary>
    private static KhungSse DocKhung(string payload)
    {
        try
        {
            using var doc = JsonDocument.Parse(payload);
            var goc = doc.RootElement;
            if (goc.ValueKind != JsonValueKind.Object) return default;
            var loi = DocLoi(goc);
            if (!goc.TryGetProperty("choices", out var choices)
                || choices.ValueKind != JsonValueKind.Array
                || choices.GetArrayLength() == 0) return new KhungSse(null, false, loi);
            var dau = choices[0];
            loi ??= DocLoi(dau);
            var chu = dau.TryGetProperty("delta", out var delta) && delta.ValueKind == JsonValueKind.Object
                      && delta.TryGetProperty("content", out var content) && content.ValueKind == JsonValueKind.String
                ? content.GetString() : null;
            var ketThuc = dau.TryGetProperty("finish_reason", out var fr) && fr.ValueKind == JsonValueKind.String && fr.GetString() != "error";
            return new KhungSse(chu, ketThuc, loi);
        }
        catch (JsonException)
        {
            return default;
        }
    }

    /// <summary>
    /// Lỗi OpenRouter đặt TRONG một phản hồi HTTP 200: trường "error" hoặc finish_reason = "error". Trả phần mô tả để ghi nhật
    /// ký (không bao giờ hiện cho người dùng); null khi không có lỗi.
    /// </summary>
    private static string? DocLoi(JsonElement e)
    {
        if (e.ValueKind != JsonValueKind.Object) return null;
        if (e.TryGetProperty("error", out var err) && err.ValueKind is JsonValueKind.Object or JsonValueKind.String) return err.ToString();
        return e.TryGetProperty("finish_reason", out var fr) && fr.ValueKind == JsonValueKind.String && fr.GetString() == "error"
            ? "finish_reason = error" : null;
    }

    /// <summary>
    /// 🆕 (2026-10-22, đợt 27) Xem hợp đồng ở IAiService.GenerateStructuredJsonAsync. jsonMode: false ở lời
    /// gọi gửi đi là CÓ CHỦ Ý: chế độ đó kiểm JSON rồi thử lại tới 3 lần — với đầu ra 8 000 token, một
    /// lần cắt cụt sẽ thành ba lần trả tiền, trong khi AudioOverview.Parse tự vá được bản bị cắt.
    /// response_format vẫn bật để mô hình viết JSON thuần ngay từ đầu.
    /// </summary>
    public async Task<string> GenerateStructuredJsonAsync(string prompt, string? systemPrompt = null, int maxTokens = 8192, CancellationToken ct = default)
    {
        var messages = new List<object>();
        if (!string.IsNullOrWhiteSpace(systemPrompt))
            messages.Add(new { role = "system", content = systemPrompt });
        messages.Add(new { role = "user", content = prompt });

        var body = new Dictionary<string, object>
        {
            ["model"] = TextModel,
            ["messages"] = messages,
            // Cao hơn mức 0,7 thường dùng một chút: hội thoại hai người cần giọng tự nhiên, đa dạng câu.
            ["temperature"] = 0.85,
            ["max_tokens"] = Math.Clamp(maxTokens, 256, 8192),
            ["response_format"] = new { type = "json_object" }
        };

        return await SendChatCompletionAsync(body, ct, jsonMode: false);
    }

    // Dùng cho các tác vụ cần trả JSON đúng cấu trúc (quiz, flashcard, CV grading) — ép
    // response_format = json_object để model không chèn câu dẫn/markdown quanh JSON, cộng
    // thêm bước cắt phần thừa (ExtractJson) làm lớp an toàn thứ 2.
    // 🔧 (2026-11-30, đợt 46) Trần token theo tham số (mặc định 4096 như cũ) — xem QuizJsonMaxTokens.
    private async Task<string> GenerateJsonAsync(string prompt, CancellationToken ct = default, int maxTokens = 4096)
    {
        var body = new Dictionary<string, object>
        {
            ["model"] = TextModel,
            ["messages"] = new object[] { new { role = "user", content = prompt } },
            ["temperature"] = 0.7,
            ["max_tokens"] = maxTokens,
            ["response_format"] = new { type = "json_object" }
        };

        var raw = await SendChatCompletionAsync(body, ct, jsonMode: true);
        return ExtractJson(raw);
    }

    private async Task<string> SendChatCompletionAsync(object body, CancellationToken ct, bool jsonMode = false)
    {
        Exception? lastError = null;
        for (int attempt = 0; attempt < 3; attempt++)
        {
            try
            {
                // 🔧 (2026-09-03) `using`: HttpResponseMessage giữ luồng nội dung và bộ đệm
                // của nó; không dispose thì kết nối không được trả về pool đúng lúc.
                // 🔧 (2026-10-21, đợt 25) Giữ yêu cầu trong biến `using` để giải phóng nội dung JSON
                // đã tạo ngay sau khi gửi xong, thay vì chờ bộ dọn rác. Mỗi lượt gọi AI tạo một
                // bản sao prompt (có thể vài nghìn ký tự) — chat nhiều thì rác dồn lại đáng kể.
                using var request = BuildOpenRouterRequest("chat/completions", body);
                using var resp = await _openRouter.SendAsync(request, ct);
                var json = await resp.Content.ReadAsStringAsync(ct);

                if (!resp.IsSuccessStatusCode)
                {
                    _logger.LogWarning("OpenRouter trả lỗi {Status}: {Body}", (int)resp.StatusCode, json);
                    throw new HttpRequestException($"OpenRouter API lỗi {(int)resp.StatusCode}: {json}", null, resp.StatusCode);
                }

                // 🔧 (2026-09-03) `using`: JsonDocument mượn bộ đệm từ ArrayPool.
                using var doc = JsonDocument.Parse(json);

                // 🆕 (2026-12-17, đợt 55) Ghi số token NGAY khi có phản hồi thành công — TRƯỚC bước kiểm JSON bên dưới.
                // Lần thử bị trả JSON hỏng rồi phải gọi lại vẫn bị nhà cung cấp tính tiền; ghi sau bước kiểm thì ba lần
                // thử chỉ được tính một.
                await GhiSoTokenAsync(ReadUsage(doc.RootElement) ?? UocLuong(DoDaiPrompt(body), json.Length));

                // 🔧 (2026-12-24, đợt 63) HTTP 200 vẫn có thể mang lỗi trong thân (nhà cung cấp hỏng khi đang viết) kèm nửa câu.
                // Coi là một lần thử hỏng — đi vào vòng thử lại bên dưới — thay vì trả nửa câu đó như kết quả.
                var luaChon = doc.RootElement.GetProperty("choices")[0];
                if ((DocLoi(doc.RootElement) ?? DocLoi(luaChon)) is { } loiTrongThan)
                {
                    _logger.LogWarning("OpenRouter trả 200 nhưng báo lỗi trong thân: {Loi}", loiTrongThan);
                    throw new HttpRequestException("OpenRouter báo lỗi trong phản hồi 200");
                }

                var text = luaChon
                    .GetProperty("message")
                    .GetProperty("content")
                    .GetString() ?? "";

                if (jsonMode)
                {
                    // validate ngay để retry nếu model lỡ trả sai format
                    using var validate = JsonDocument.Parse(ExtractJson(text));
                }

                return text;
            }
            // 🔧 (2026-09-03) HUỶ thì NÉM TIẾP, không tính là một lần thử hỏng.
            //
            // `catch (Exception)` bên dưới bắt luôn TaskCanceledException do ct sinh ra. Hệ
            // quả: người dùng đóng tab, vòng lặp vẫn chạy tiếp lần thử 2 và 3 (Task.Delay(ct)
            // ném ngay rồi cũng bị nuốt tiếp), rồi cuối cùng ném "failed after 3 attempts" —
            // che mất nguyên nhân thật là "đã bị huỷ", nên `catch (OperationCanceledException)`
            // ở ChatController KHÔNG BAO GIỜ khớp và lỗi huỷ bình thường bị ghi log như lỗi hệ
            // thống. Mệnh đề `when` để không nuốt nhầm timeout nội bộ của HttpClient (cũng là
            // TaskCanceledException nhưng ct chưa hề được yêu cầu huỷ) — ca đó vẫn đáng thử lại.
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                lastError = ex;
                // 🔧 (2026-10-21, đợt 25) Lỗi "vĩnh viễn" (khoá sai 401, hết quyền 403, yêu cầu sai 400…)
                // thì gọi lại bao nhiêu lần cũng ra đúng lỗi đó — chỉ làm người học chờ thêm 3 giây.
                // Chỉ thử lại lỗi tạm thời: mạng, hết thời gian chờ, 408, 429 (quá tải) và 5xx.
                if (!NenThuLai(ex)) break;
                if (attempt < 2)
                {
                    _logger.LogWarning(ex, "OpenRouter attempt {A} failed", attempt + 1);
                    await Task.Delay(1000 * (attempt + 1), ct);
                }
            }
        }
        // 🔧 (2026-09-03) KHÔNG trả "[]" nữa khi ở chế độ JSON.
        //
        // Bản cũ biến "gọi AI thất bại 3 lần" thành "mảng rỗng, thành công". Bên gọi
        // (GenerateQuizCommand, GenerateFlashcardsCommand…) không có cách nào phân biệt được
        // "mô hình trả về 0 câu hỏi" với "API chết", nên người dùng nhận thông báo XANH
        // "Đã tạo quiz thành công" kèm 0 câu hỏi, không một dấu hiệu nào cho biết có lỗi —
        // loại hỏng tệ nhất, vì nó im lặng và đổ lỗi cho người dùng.
        //
        // Ném ra thì handler dịch được thành Result.Failure với thông báo thật.
        _logger.LogError(lastError, "OpenRouter thất bại sau 3 lần thử (jsonMode={JsonMode})", jsonMode);
        throw new Exception("OpenRouter API failed after 3 attempts", lastError);
    }

    // Cắt bỏ text thừa quanh JSON (phòng khi model vẫn chèn câu dẫn dù đã bật json_object).
    private static string ExtractJson(string raw)
    {
        raw = raw.Trim();
        if (raw.StartsWith("[") || raw.StartsWith("{")) return raw;

        var startArr = raw.IndexOf('[');
        var endArr   = raw.LastIndexOf(']');
        if (startArr >= 0 && endArr > startArr) return raw[startArr..(endArr + 1)];

        var startObj = raw.IndexOf('{');
        var endObj   = raw.LastIndexOf('}');
        if (startObj >= 0 && endObj > startObj) return raw[startObj..(endObj + 1)];

        return raw;
    }

    // Gọi Cohere Embed v4.0 trực tiếp (OpenRouter không có embedding API).
    // inputType: "search_document" khi index chunk tài liệu, "search_query" khi embed câu hỏi
    // người dùng lúc chat — dùng đúng loại giúp Cohere tối ưu chất lượng retrieval.
    /// <summary>
    /// 🆕 (2026-09-03) Nhúng NHIỀU đoạn trong MỘT lời gọi.
    ///
    /// ━━ VÌ SAO CẦN ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
    /// Trước bản này, DocumentProcessingJob gọi GenerateEmbeddingAsync cho TỪNG đoạn một. Một
    /// PDF 20 trang cho khoảng 60–100 đoạn, mỗi lượt gọi mạng mất 300–800ms ⇒ riêng bước nhúng
    /// đã ngốn 30–80 giây, trong khi mốc NF-P-04 cho cả quá trình xử lý tài liệu chỉ là 60
    /// giây. Đây là nút thắt cổ chai lớn nhất của toàn hệ thống.
    ///
    /// Điều đáng nói là API của Cohere VỐN ĐÃ nhận một MẢNG text — bản cũ chỉ truyền vào đúng
    /// một phần tử, tức là trả tiền cho một round-trip mạng đầy đủ để làm một phần trăm công
    /// việc mà nó có thể làm. Gộp thành lô 96 đoạn hạ 60–100 lượt gọi xuống còn 1–2 lượt.
    ///
    /// ━━ VÌ SAO 96 ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
    /// Đây là giới hạn số text mỗi lời gọi mà Cohere công bố cho endpoint embed. Bên GỌI chịu
    /// trách nhiệm chia lô — hàm này cố tình KHÔNG tự chia, để nơi gọi tự quyết định làm gì
    /// khi một lô hỏng (bỏ cả tài liệu, hay bỏ riêng lô đó).
    ///
    /// Thứ tự vector trả về khớp ĐÚNG thứ tự text đưa vào — đây là điều kiện bắt buộc, vì bên
    /// gọi ghép vector với đoạn theo chỉ số.
    /// </summary>
    public async Task<IReadOnlyList<float[]>> GenerateEmbeddingsAsync(
        IReadOnlyList<string> texts, string inputType = "search_document", CancellationToken ct = default)
    {
        if (texts.Count == 0) return Array.Empty<float[]>();

        var body = new Dictionary<string, object>
        {
            ["model"] = CohereModel,
            ["texts"] = texts.ToArray(),
            ["input_type"] = inputType,
            ["output_dimension"] = OutputDim,
            ["embedding_types"] = new[] { "float" },
            ["truncate"] = "END"
        };

        Exception? lastError = null;
        for (int attempt = 0; attempt < 3; attempt++)
        {
            try
            {
                using var request = new HttpRequestMessage(HttpMethod.Post, "embed");   // 🔧 (đợt 25) giải phóng nội dung sau khi gửi
                request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", CohereApiKey);
                request.Content = JsonContent.Create(body);

                // 🔧 (2026-09-03) `using` cho cả request lẫn response — vòng lặp này chạy
                // hàng chục lượt cho mỗi tài liệu, rác tích luỹ ở đây là rác thật.
                using var resp = await _cohere.SendAsync(request, ct);
                var json = await resp.Content.ReadAsStringAsync(ct);

                if (!resp.IsSuccessStatusCode)
                {
                    _logger.LogWarning("Cohere embed trả lỗi {Status}: {Body}", (int)resp.StatusCode, json);
                    throw new HttpRequestException($"Cohere embed lỗi {(int)resp.StatusCode}: {json}", null, resp.StatusCode);
                }

                // 🔧 (2026-09-03) `using` — JsonDocument mượn bộ đệm từ ArrayPool.
                using var doc = JsonDocument.Parse(json);
                // Response v2 shape: { "embeddings": { "float": [[...]] }, ... }
                var mang = doc.RootElement
                    .GetProperty("embeddings")
                    .GetProperty("float");

                var ketQua = new List<float[]>(texts.Count);
                foreach (var vec in mang.EnumerateArray())
                    ketQua.Add(vec.EnumerateArray().Select(v => v.GetSingle()).ToArray());

                // Bảo vệ điều kiện tiên quyết của bên gọi: nó ghép vector với đoạn THEO CHỈ SỐ.
                // Lệch số lượng mà cứ đi tiếp thì mọi đoạn sẽ mang vector của đoạn khác — tìm
                // kiếm hỏng hoàn toàn nhưng KHÔNG có lỗi nào được ném ra. Thà chết ở đây.
                if (ketQua.Count != texts.Count)
                    throw new InvalidOperationException(
                        $"Cohere trả về {ketQua.Count} vector cho {texts.Count} đoạn — không ghép được theo chỉ số");

                return ketQua;
            }
            // 🔧 (2026-09-03) Huỷ thì ném tiếp, không tính là một lần thử hỏng — xem chú thích
            // đầy đủ ở SendChatCompletionAsync.
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                lastError = ex;
                // 🔧 (2026-10-21, đợt 25) Lỗi "vĩnh viễn" (khoá sai 401, hết quyền 403, yêu cầu sai 400…)
                // thì gọi lại bao nhiêu lần cũng ra đúng lỗi đó — chỉ làm người học chờ thêm 3 giây.
                // Chỉ thử lại lỗi tạm thời: mạng, hết thời gian chờ, 408, 429 (quá tải) và 5xx.
                if (!NenThuLai(ex)) break;
                if (attempt < 2)
                {
                    _logger.LogWarning(ex, "Cohere embed attempt {A} failed", attempt + 1);
                    await Task.Delay(1000 * (attempt + 1), ct);
                }
            }
        }
        throw new Exception("Cohere embed API failed after 3 attempts", lastError);
    }

    /// <summary>
    /// Nhúng MỘT đoạn. Giữ lại để phục vụ đường hỏi đáp (mỗi câu hỏi chỉ có một chuỗi), và để
    /// không phải sửa mọi nơi gọi cũ. Uỷ nhiệm thẳng cho bản nhiều đoạn nên chỉ có MỘT chỗ
    /// chứa logic gọi Cohere — hai bản sao của cùng một đoạn mã gọi mạng là cách chắc chắn để
    /// sau này chúng lệch nhau.
    /// </summary>
    public async Task<float[]> GenerateEmbeddingAsync(string text, string inputType = "search_document", CancellationToken ct = default)
    {
        var ketQua = await GenerateEmbeddingsAsync(new[] { text }, inputType, ct);
        return ketQua[0];
    }

    public async Task<string> SummarizeDocumentAsync(string content, CancellationToken ct = default)
    {
        var prompt = "Tom tat tai lieu sau trong 150-200 tu bang tieng Viet:\n\n"
                   + content[..Math.Min(content.Length, 8000)];
        return await GenerateTextAsync(prompt, null, ct);
    }

    /// <summary>
    /// 🆕 (2026-11-30, đợt 46) Trần token cho một lượt sinh quiz, tăng theo số câu. Mỗi câu trắc nghiệm tiếng Việt (đề, 4
    /// phương án, giải thích, và từ đợt này thêm nhãn hiểu nhầm cho 3 phương án sai) tốn khoảng 250–300 token đầu ra; trần
    /// cố định 4096 đủ cho bài 10 câu mặc định nhưng cắt cụt JSON của bài 20–30 câu (kho câu thích ứng lấy tới 30) ⇒ không
    /// đọc được ⇒ cả lượt sinh hỏng. Bài 10 câu giữ nguyên 4096; trần trên 12 000 vẫn dưới giới hạn đầu ra của các mô hình
    /// Gemini Flash dùng qua OpenRouter.
    /// </summary>
    public static int QuizJsonMaxTokens(int count) => Math.Clamp(300 * Math.Max(1, count) + 800, 4096, 12000);

    public async Task<string> GenerateQuizJsonAsync(string content, int count, string questionType = "multiple_choice", string difficulty = "medium", string? focusTopic = null, CancellationToken ct = default)
    {
        // 🔧 (2026-08-25) FIX: trước đây tham số questionType hoàn toàn bị bỏ qua — dù chọn
        // "Đúng / Sai" trên UI thì Gemini vẫn luôn được yêu cầu sinh trắc nghiệm 4 đáp án
        // (và GenerateQuizCommandHandler ép cứng Type=MultipleChoice). Giờ rẽ nhánh prompt
        // thật theo questionType; Take.cshtml đã render options theo OptionsJson nên câu
        // Đúng/Sai (2 lựa chọn) hiển thị và chấm điểm đúng mà không cần đổi UI.
        //
        // 🆕 (2026-08-25) Difficulty: radio "Độ khó" trên UI Quiz/Create trước đây không tồn
        // tại — thêm thật, chèn 1 dòng hướng dẫn độ khó vào prompt (không đổi format JSON nên
        // không ảnh hưởng phần parse ở GenerateQuizCommandHandler).
        //
        // 🆕 (2026-09-01) Thêm giá trị "adaptive". Khác biệt căn bản so với 3 giá trị kia:
        // easy/medium/hard yêu cầu MỌI câu cùng một mức, còn adaptive yêu cầu một kho câu hỏi
        // TRẢI ĐỀU cả ba mức — vì quiz thích ứng cần có sẵn câu ở mọi mức để chọn theo năng
        // lực người làm (xem AdaptiveQuizEngine). Kho toàn câu trung bình thì không thích ứng
        // được gì cả.
        var difficultyInstruction = difficulty switch
        {
            "easy" => "Độ khó: DỄ — câu hỏi kiểm tra khái niệm cơ bản, định nghĩa trực tiếp có trong tài liệu, đáp án sai rõ ràng khác biệt. ",
            "hard" => "Độ khó: KHÓ — câu hỏi yêu cầu suy luận, so sánh hoặc áp dụng kiến thức (không chỉ nhớ máy móc), các đáp án sai phải hợp lý/dễ nhầm lẫn. ",
            "adaptive" => "Độ khó: TRẢI ĐỀU ba mức — khoảng 1/3 số câu mức 'de' (khái niệm cơ bản, định nghĩa trực tiếp), "
                        + "1/3 mức 'trung binh' (hiểu bản chất), 1/3 mức 'kho' (suy luận, so sánh, áp dụng; đáp án sai phải hợp lý dễ nhầm). "
                        + "Mỗi câu PHẢI ghi đúng mức của nó vào trường difficulty. ",
            _ => "Độ khó: TRUNG BÌNH — cân bằng giữa ghi nhớ và hiểu bản chất. "
        };

        // 🆕 (2026-09-01) Trường "difficulty" được yêu cầu cho MỌI chế độ, không riêng adaptive:
        // biết mức của từng câu thì trang Kết quả mới nói được "bạn sai ở câu khó, đúng ở câu dễ".
        // Phần đọc JSON có nhánh dự phòng nếu mô hình bỏ sót trường này.
        const string difficultyField = "\"difficulty\":\"de|trung binh|kho\"";

        // 🆕 (2026-09-02, đợt 3) RÀNG BUỘC CHỦ ĐỀ.
        //
        // Khi bài quiz được sinh ra từ kế hoạch ôn tập ("bạn đang yếu chủ đề X"), nhãn topic
        // của câu hỏi KHÔNG còn là chuyện trang trí nữa mà là khoá nối cả vòng lặp: lần đo
        // sau, WeaknessEngine gom câu hỏi theo đúng chuỗi topic. Mô hình đặt "Giao thuc TCP"
        // trong khi chủ đề cũ là "Giao thức TCP" là đủ để hệ thống tưởng đây là chủ đề mới
        // toanh, chủ đề cũ mãi mãi đứng yên ở con số cũ, và biểu đồ xu hướng không bao giờ
        // cho thấy người học đã tiến bộ ở chỗ họ vừa ôn.
        //
        // Vì vậy prompt yêu cầu ghi LẠI NGUYÊN VĂN chuỗi được truyền vào. Không tin hoàn toàn
        // vào việc mô hình tuân thủ — phía gọi (GenerateTargetedPracticeCommandHandler) vẫn
        // ép lại nhãn này một lần nữa sau khi đọc JSON.
        // 🔧 (2026-10-26, đợt 29) Topic phải là một KHÁI NIỆM của môn học, không phải nhãn của tài liệu. Ảnh August gửi
        // trang Phân tích: chủ đề yếu nhất là "Thông tin tài liệu" — một nhãn vô nghĩa, không chữa được. TopicFilter lọc
        // các nhãn đó ở phía chẩn đoán; dòng dặn này giảm chúng ngay từ lúc sinh câu.
        // 🔧 (2026-12-02, đợt 47) Topic phải viết TIẾNG VIỆT CÓ DẤU. Chạy thử trên web thật: mọi chủ đề ra "Mo hinh quan he",
        // "Chuan hoa", "Giao tac"… — mô hình chép đúng kiểu hai ví dụ không dấu cũ ("Khoa ngoai", "Bat tay ba buoc"). Hậu quả
        // không chỉ là xấu ở trang Điểm yếu: DocumentOutline khớp chủ đề với tiêu đề mục CÓ GIỮ DẤU (xem chú thích lớp đó), nên
        // Lộ trình học không bao giờ đo được tiến độ; và cùng một khái niệm tách làm hai chủ đề khi câu khác có dấu. Ví dụ giờ
        // viết có dấu (chuỗi Unicode đi qua JSON UTF-8 bình thường — nhánh Đúng/Sai bên dưới vẫn gửi "Đúng"/"Sai" từ lâu).
        var topicInstruction = string.IsNullOrWhiteSpace(focusTopic)
            ? "Topic toi da 4 tu, la TEN MOT KHAI NIEM cu the cua mon hoc ma cau hoi kiem tra, viet bang tieng Viet CO DAU dung chinh ta "
              + "nhu trong tai lieu (vi du: \"Khoá ngoại\", \"Bắt tay ba bước\", \"Chuẩn hoá dữ liệu\"). "
              + "KHONG dung nhan chung chung nhu \"Thong tin tai lieu\", \"Gioi thieu\", \"Tong quan\", \"Muc luc\", \"Chuong 1\". "
              + "Cac cau ve cung mot khai niem phai dung CUNG mot chuoi topic. "
            : "TAT CA cau hoi PHAI xoay quanh dung chu de: \"" + focusTopic + "\". "
              + "Truong topic cua MOI cau PHAI ghi chinh xac nguyen van chuoi: \"" + focusTopic + "\" "
              + "(khong dich, khong viet tat, khong doi dau cach). "
              + "Neu noi dung duoi day co phan khong lien quan den chu de do thi BO QUA phan ay. ";

        // 🆕 (2026-09-02, đợt 4) DẠNG ĐIỀN KHUYẾT.
        //
        // Vì sao thêm dạng này: trắc nghiệm 4 lựa chọn kiểm tra khả năng NHẬN RA đáp án đúng
        // khi nhìn thấy nó. Điền khuyết bắt phải TỰ NHỚ RA — hai mức độ ghi nhớ khác hẳn nhau,
        // và mức thứ hai mới là thứ cần trong phòng thi. Đây cũng chính là cơ chế mà flashcard
        // dựa vào (active recall), nên bổ sung nó làm cho phần Quiz và phần Flashcard đo cùng
        // một loại trí nhớ thay vì hai loại rời rạc.
        //
        // Yêu cầu mô hình liệt kê các cách viết chấp nhận được, ngăn bằng "|" — người học gõ
        // "TCP" hay "giao thức TCP" đều đúng. AnswerMatcher còn khoan dung thêm về hoa/thường,
        // dấu tiếng Việt và khoảng trắng.
        if (questionType == "fill_blank")
        {
            var promptDien = "Tao " + count + " cau hoi DIEN VAO CHO TRONG bang tieng Viet tu noi dung sau. "
                + difficultyInstruction + topicInstruction
                + "Moi cau la MOT CAU van co dung MOT cho trong duoc danh dau bang ba dau gach duoi ___ . "
                + "Cho trong phai la mot THUAT NGU hoac con so quan trong, KHONG duoc la tu noi chung chung. "
                + "Truong options de MANG RONG []. "
                + "Truong correctAnswer ghi tu can dien; neu co nhieu cach viet chap nhan duoc thi "
                + "ngan cach bang dau gach dung, vi du: \"giao thuc TCP|TCP\". "
                + "Tra ve JSON THUAN TUY (khong markdown, khong giai thich them) dang: "
                + "{\"questions\":[{\"content\":\"... ___ ...\",\"options\":[],"
                + "\"correctAnswer\":\"...\",\"explanation\":\"...\",\"topic\":\"tên khái niệm có dấu, tối đa 4 từ\"," + difficultyField + "}]}\n\n"
                + content[..Math.Min(content.Length, 6000)];

            return NormalizeToArray(await GenerateJsonAsync(promptDien, ct, QuizJsonMaxTokens(count)), "questions");
        }

        // 🔧 (2026-10-04, đợt 22) Hai phương án mẫu ghi CÓ DẤU: "Đúng" / "Sai".
        //
        // Phần chỉ dẫn của lời nhắc viết không dấu là cố ý (tiết kiệm token, mô hình vẫn hiểu).
        // Nhưng hai chuỗi trong mảng options KHÔNG phải chỉ dẫn — mô hình chép chúng nguyên văn
        // vào JSON, và chúng đi thẳng lên màn hình làm bài thành hai nút bấm. Bản cũ ghi "Dung",
        // nên người học thấy nút "Dung" / "Sai" giữa một trang toàn tiếng Việt có dấu.
        var prompt = questionType == "true_false"
            ? "Tao " + count + " cau hoi Dung/Sai bang tieng Viet tu noi dung sau. " + difficultyInstruction + topicInstruction
              + "Moi cau co dung 2 dap an, ghi CO DAU chinh xac la: \"Đúng\" va \"Sai\", chi 1 dap an dung. "
              + "Tra ve JSON THUAN TUY (khong markdown, khong giai thich them) dang: "
              + "{\"questions\":[{\"content\":\"...\",\"options\":[\"Đúng\",\"Sai\"],"
              + "\"correctAnswer\":\"Đúng\",\"explanation\":\"...\",\"topic\":\"tên khái niệm có dấu, tối đa 4 từ\"," + difficultyField + "}]}\n\n"
              + content[..Math.Min(content.Length, 6000)]
            : "Tao " + count + " cau hoi trac nghiem bang tieng Viet tu noi dung sau. " + difficultyInstruction + topicInstruction
              + "Moi cau co dung 4 dap an A/B/C/D (dap an bat dau bang 'A. ', 'B. ', v.v.), chi 1 dap an dung. "
              // 🆕 (2026-11-30, đợt 46) PHƯƠNG ÁN NHIỄU CÓ CHỦ ĐÍCH (kiểu Eedi): mỗi phương án sai phải là MỘT cách hiểu sai
              // cụ thể, và gắn nhãn cách hiểu đó. Nhãn là thứ cho phép phân tích điểm yếu nói "bạn đang nhầm X với Y" khi
              // người học chọn hai phương án KHÁC CHỮ ở hai câu khác nhau nhưng cùng một lối nghĩ sai — điều mà so khớp
              // văn bản phương án không bao giờ làm được. Nhãn ngắn, viết như một nhận định về cách hiểu, không phải lời
              // giải. Thiếu hoặc hỏng thì bỏ qua (DistractorNotes.FromAi), câu vẫn dùng được như cũ.
              + "Moi dap an SAI phai la mot cach hieu sai cu the, thuong gap (khong ghi 'tat ca deu dung'/'ca A va B'). "
              + "Truong misconceptions: mang 4 phan tu theo dung thu tu options; dap an dung ghi null, dap an sai ghi "
              + "nhan ngan (toi da 10 tu, co dau) mo ta cach hieu sai, vd \"Nhầm TCP với UDP\". "
              + "Tra ve JSON THUAN TUY (khong markdown, khong giai thich them) dang: "
              + "{\"questions\":[{\"content\":\"...\",\"options\":[\"A. ...\",\"B. ...\",\"C. ...\",\"D. ...\"],"
              + "\"correctAnswer\":\"A. ...\",\"misconceptions\":[null,\"...\",\"...\",\"...\"],\"explanation\":\"...\",\"topic\":\"tên khái niệm có dấu, tối đa 4 từ\"," + difficultyField + "}]}\n\n"
              + content[..Math.Min(content.Length, 6000)];

        var raw = await GenerateJsonAsync(prompt, ct, QuizJsonMaxTokens(count));
        return NormalizeToArray(raw, "questions");
    }

    public async Task<string> GenerateFlashcardsJsonAsync(string content, int count, string? focusTopic = null, CancellationToken ct = default)
    {
        // 🆕 (2026-09-02, đợt 3) Ràng buộc chủ đề — cùng lý do như bên quiz, nhưng nhẹ hơn:
        // flashcard không mang nhãn topic nên không ảnh hưởng vòng đo lại, chỉ cần nội dung
        // đúng trọng tâm để buổi ôn không lan man sang phần người học vốn đã nắm chắc.
        var focus = string.IsNullOrWhiteSpace(focusTopic)
            ? ""
            : "CHI lay cac thuat ngu thuoc chu de \"" + focusTopic + "\"; bo qua phan noi dung khong lien quan. ";

        var prompt = "Tao " + count + " flashcard bang tieng Viet (thuat ngu - dinh nghia ngan gon) tu noi dung sau. " + focus
            + "Tra ve JSON THUAN TUY (khong markdown) dang: {\"flashcards\":[{\"front\":\"...\",\"back\":\"...\"}]}\n\n"
            + content[..Math.Min(content.Length, 6000)];

        var raw = await GenerateJsonAsync(prompt, ct);
        return NormalizeToArray(raw, "flashcards");
    }

    /// <summary>
    /// 🆕 (2026-09-29, đợt 20) Bộ thẻ game Bắn Chữ — xem IAiService.GenerateWordPackJsonAsync.
    ///
    /// ━━ VÌ SAO XIN NHIỀU HƠN SỐ CẦN ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
    /// Bộ lọc WordPackExtraction loại thẻ có đáp án quá dài, thẻ trùng và thẻ mà gợi nhắc đã
    /// chứa sẵn đáp án. Với tài liệu học thuật, tỉ lệ bị loại thường 30–60% — xin đúng số cần
    /// thì người dùng bấm "sinh 20 thẻ" và nhận về 8. Xin gấp rưỡi (trần 60 = MaxCardsPerPack)
    /// để phần lớn trường hợp còn đủ sau lọc.
    ///
    /// Đã loại phương án "gọi lại AI khi thiếu": mỗi lượt gọi là 5–10 giây chờ và thêm tiền, mà
    /// lượt thứ hai trên cùng tài liệu sẽ sinh phần lớn là thẻ trùng — vừa chậm vừa không giải
    /// quyết được gì.
    ///
    /// ━━ VÌ SAO NÓI RÕ SỐ KÝ TỰ TRONG PROMPT ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
    /// "Đáp án ngắn gọn" là chỉ thị mà mô hình hiểu rất rộng — nó trả về cả câu 60 ký tự và tự
    /// coi là ngắn gọn. Nói thẳng con số thì tỉ lệ lọt qua bộ lọc cao hơn hẳn. Con số này PHẢI
    /// khớp WordShooterRules.MaxAnswerChars; lệch thì AI sinh thẻ bị chính hệ thống loại.
    /// </summary>
    public async Task<string> GenerateWordPackJsonAsync(
        string content, int count, string? request = null, CancellationToken ct = default)
    {
        var xin = Math.Min((int)Math.Ceiling(count * 1.5), 60);

        var yeuCau = string.IsNullOrWhiteSpace(request)
            ? "Tu chon phan dang hoc nhat trong tai lieu. "
            // Yêu cầu của người dùng đi vào NGUYÊN VĂN. Diễn giải lại hộ họ thì "chỉ chương 3"
            // thành "các chủ đề chính" và thẻ sinh ra không đúng thứ họ muốn ôn.
            : "Yeu cau cua nguoi dung (tuan thu dung): \"" + request.Trim() + "\". ";

        var prompt = "Tao " + xin + " the hoc dang CAP GOI NHAC -> DAP AN NGAN tu noi dung sau. " + yeuCau
            + "QUY TAC BAT BUOC: "
            + "(1) \"answer\" toi da 20 ky tu, la mot tu hoac mot cum rat ngan (vi du \"n log n\", \"1954\", \"photosynthesis\"); "
            + "(2) TUYET DOI KHONG dua \"answer\" vao trong \"prompt\" — nguoi hoc phai tu nho ra dap an; "
            + "(3) \"prompt\" la loi mo ta hoac nghia, dai 3-25 tu, khong chua dap an; "
            + "(4) neu mot khai niem khong the rut thanh dap an ngan thi BO QUA khai niem do, dung co nhoi vao; "
            + "(5) khong tao hai the co cung \"answer\". "
            + "\"hint\" la goi y ngan (co the de chuoi rong neu khong co goi y huu ich). "
            + "Tra ve JSON THUAN TUY (khong markdown, khong giai thich them) dang: "
            + "{\"cards\":[{\"prompt\":\"...\",\"answer\":\"...\",\"hint\":\"...\"}]}\n\n"
            + content[..Math.Min(content.Length, 6000)];

        var raw = await GenerateJsonAsync(prompt, ct);
        return NormalizeToArray(raw, "cards");
    }

    /// <summary>
    /// 🆕 (2026-09-02, đợt 4) Mô tả ảnh — xem IAiService.DescribeImageAsync.
    ///
    /// OpenRouter theo chuẩn OpenAI: nội dung tin nhắn là một MẢNG các phần, mỗi phần có
    /// "type" riêng. Ảnh đi kèm dưới dạng data URL base64 thay vì một địa chỉ http, vì ảnh
    /// này nằm bên trong file PDF của người dùng — không có URL công khai nào để trỏ tới, và
    /// tạo một URL công khai cho nó là làm lộ nội dung tài liệu riêng tư ra Internet.
    ///
    /// temperature = 0.2 (thấp hơn hẳn mức 0.7 dùng cho chat) có chủ ý: đây là việc CHÉP LẠI
    /// những gì nhìn thấy, không phải việc sáng tạo. Nhiệt độ cao ở đây chỉ làm tăng nguy cơ
    /// mô hình thêm thắt chi tiết không có trong hình — mà nội dung bịa đó sẽ được đánh chỉ
    /// mục và trở thành "nguồn tài liệu" cho những câu trả lời sau.
    /// </summary>
    public async Task<string> DescribeImageAsync(
        IReadOnlyList<byte> imageBytes, string mimeType, string prompt, CancellationToken ct = default)
    {
        var bytes = imageBytes as byte[] ?? imageBytes.ToArray();
        var dataUrl = "data:" + mimeType + ";base64," + Convert.ToBase64String(bytes);

        var body = new Dictionary<string, object>
        {
            ["model"] = TextModel,
            ["messages"] = new List<object>
            {
                new
                {
                    role = "user",
                    content = new object[]
                    {
                        new { type = "text", text = prompt },
                        new { type = "image_url", image_url = new { url = dataUrl } }
                    }
                }
            },
            ["temperature"] = 0.2,
            ["max_tokens"] = 512
        };

        return await SendChatCompletionAsync(body, ct);
    }

    // response_format=json_object của OpenRouter/OpenAI CHỈ chấp nhận JSON object ở root
    // (không cho phép array trần) — nên prompt yêu cầu model bọc trong {"questions":[...]}
    // / {"flashcards":[...]}. Hàm này bóc mảng bên trong ra để trả về đúng dạng JSON array
    // như GenerateQuizCommandHandler / GenerateFlashcardsCommandHandler đang parse.
    /// <summary>
    /// 🆕 (2026-10-21, đợt 25) Lỗi này có đáng THỬ LẠI không?
    /// Có: lỗi mạng, hết thời gian chờ, mã 408 (chờ quá lâu), 429 (gọi quá nhanh) và mọi mã 5xx
    /// (máy chủ bên kia đang trục trặc, lát nữa có thể ổn). Không: các mã 4xx còn lại — khoá API
    /// sai, hết quyền, yêu cầu sai cấu trúc — vì gửi lại y nguyên thì kết quả vẫn y nguyên.
    /// </summary>
    private static bool NenThuLai(Exception ex)
    {
        if (ex is HttpRequestException { StatusCode: { } ma })
        {
            var so = (int)ma;
            return so == 408 || so == 429 || so >= 500;
        }
        return true;   // không có mã HTTP (mất mạng, JSON hỏng, hết thời gian chờ…) ⇒ thử lại
    }

    private static string NormalizeToArray(string json, string wrapperKey)
    {
        try
        {
            // 🔧 (2026-10-21, đợt 25) `using`: JsonDocument mượn bộ đệm từ ArrayPool, không dispose
            // thì bộ đệm không được trả lại. GetRawText() bên dưới tạo chuỗi MỚI nên an toàn khi
            // tài liệu được giải phóng ngay sau khi hàm trả về.
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            if (root.ValueKind == JsonValueKind.Array) return json;
            if (root.ValueKind == JsonValueKind.Object && root.TryGetProperty(wrapperKey, out var arr) && arr.ValueKind == JsonValueKind.Array)
                return arr.GetRawText();
        }
        catch { /* rơi xuống trả "[]" bên dưới */ }
        return "[]";
    }
}
