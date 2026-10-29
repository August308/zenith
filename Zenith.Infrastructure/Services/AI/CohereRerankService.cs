using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Zenith.Application.Common.Interfaces;

namespace Zenith.Infrastructure.Services.AI;

/// <summary>
/// 🆕 (2026-09-01) Cài đặt <see cref="IRerankService"/> bằng Cohere Rerank.
///
/// ━━ VÌ SAO CHỌN COHERE ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
/// Dự án ĐÃ có khoá Cohere và HttpClient "Cohere" (đang dùng cho Embed v4.0), và rerank nằm
/// trên CÙNG một khoá, cùng một tên miền, cùng một hạn mức dùng thử. Nghĩa là nâng cấp này
/// không thêm bất kỳ nhà cung cấp mới, khoá mới hay khoản phí mới nào — chỉ thêm một lời gọi
/// tới một endpoint khác của dịch vụ đã dùng. Đó là lý do nó khả thi trong phạm vi đồ án.
///
/// ━━ NGUYÊN TẮC: HỎNG THÌ IM LẶNG SUY BIẾN ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
/// Mọi lỗi (hết hạn mức 429, mạng đứt, JSON đổi hình dạng) đều bị NUỐT ở đây và trả về danh
/// sách rỗng — theo đúng hợp đồng ghi trong IRerankService. Người gọi hiểu "rỗng = không
/// rerank được" và giữ nguyên thứ tự từ bước tìm kiếm lai. Nếu để lỗi văng ra, một sự cố của
/// dịch vụ phụ trợ sẽ làm chết cả tính năng chat — đúng rủi ro R-11 mà SRS yêu cầu tránh.
///
/// KHÔNG thử lại nhiều lần như embed: rerank nằm trên đường đi của một request người dùng
/// đang chờ, mà mốc NF-P-02 cho cả lượt chat chỉ có 8 giây. Thử lại 3 lần × chờ 1–2 giây sẽ
/// ăn hết ngân sách đó để đổi lấy một cải thiện *không bắt buộc*. Hỏng thì bỏ qua luôn.
/// </summary>
public class CohereRerankService : IRerankService
{
    private readonly HttpClient _cohere;
    private readonly ILogger<CohereRerankService> _logger;
    private readonly string? _apiKey;
    private readonly string _model;
    private readonly bool _enabled;

    /// <summary>
    /// 🆕 (2026-09-13, đợt 10) VAN TIẾT LƯU theo phút cho rerank.
    ///
    /// ━━ VÌ SAO CẦN ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
    /// Khoá dùng thử của Cohere cho 10 lời gọi mỗi phút. MỘT lượt chat tiêu tới 13: một lần
    /// xếp hạng lại khi truy hồi, cộng tối đa 12 lần khi kiểm chứng bám nguồn (mỗi mệnh đề một
    /// lần — xem GroundednessChecker). Nhật ký chạy thật cho thấy đúng điều đó: một loạt 429
    /// ngay sau khi trả lời xong.
    ///
    /// Hậu quả không chỉ là mất bảng kiểm chứng: hạn mức đã cạn thì lượt chat KẾ TIẾP mất luôn
    /// bước xếp hạng lại khi truy hồi — tức là mất phần quan trọng để giữ phần phụ.
    ///
    /// Đếm ở phía mình rồi tự bỏ qua khi hết ngân sách thì thứ tự gọi quyết định ai được phục
    /// vụ: truy hồi chạy TRƯỚC nên luôn có suất, kiểm chứng bám nguồn ăn phần còn lại. Đổi một
    /// lỗi 429 (tốn một vòng mạng, đầy log) lấy một lần bỏ qua im lặng và tức thì.
    ///
    /// static: hạn mức tính theo KHOÁ API, không theo instance — lớp này đăng ký Scoped nên
    /// biến thường sẽ được reset mỗi request và không đếm được gì.
    /// </summary>
    private static readonly object _khoaNhipDo = new();
    private static readonly Queue<DateTime> _lanGoiGanDay = new();
    private static DateTime _lanCanhBaoCuoi = DateTime.MinValue;
    private readonly int _soLoiGoiMoiPhut;

    public CohereRerankService(IConfiguration config, ILogger<CohereRerankService> logger, IHttpClientFactory factory)
    {
        _logger = logger;
        _cohere = factory.CreateClient("Cohere");   // BaseAddress = https://api.cohere.com/v2/ (xem Program.cs)
        _apiKey = config["Cohere:ApiKey"];
        _model  = config["Cohere:RerankModel"] ?? "rerank-v3.5";
        // Mặc định 10 = đúng hạn mức khoá dùng thử. Nâng khoá Production thì chỉnh trong
        // appsettings.json ("Cohere:RerankCallsPerMinute"), không phải sửa mã.
        _soLoiGoiMoiPhut = int.TryParse(config["Cohere:RerankCallsPerMinute"], out var n) && n > 0 ? n : 10;

        // Cho phép tắt hẳn bằng cấu hình mà không phải sửa mã — hữu ích khi hạn mức dùng thử
        // đã cạn hoặc khi muốn đo xem rerank đóng góp bao nhiêu.
        var configured = config["Cohere:EnableRerank"];
        var enabledByConfig = string.IsNullOrWhiteSpace(configured) || bool.TryParse(configured, out var e) && e;

        _enabled = enabledByConfig && !string.IsNullOrWhiteSpace(_apiKey);

        if (!_enabled)
            _logger.LogInformation("Rerank đang TẮT (thiếu Cohere:ApiKey hoặc Cohere:EnableRerank=false) — RAG vẫn chạy, chỉ bỏ bước xếp hạng lại");
    }

    public bool IsEnabled => _enabled;

    /// <summary>
    /// Xin một suất trong cửa sổ trượt 60 giây. False = hết ngân sách phút này.
    /// Cảnh báo tối đa một lần mỗi phút: hết hạn mức thì hàng chục lời gọi cùng bị chặn, ghi
    /// log tất cả chỉ làm nhật ký không đọc được — đúng cái đã thấy trong lần chạy thật.
    /// </summary>
    private bool XinLuotGoi()
    {
        lock (_khoaNhipDo)
        {
            var bayGio = DateTime.UtcNow;
            while (_lanGoiGanDay.Count > 0 && bayGio - _lanGoiGanDay.Peek() > TimeSpan.FromMinutes(1))
                _lanGoiGanDay.Dequeue();

            if (_lanGoiGanDay.Count >= _soLoiGoiMoiPhut)
            {
                if (bayGio - _lanCanhBaoCuoi > TimeSpan.FromMinutes(1))
                {
                    _lanCanhBaoCuoi = bayGio;
                    _logger.LogWarning(
                        "Đã dùng hết {Max} lượt rerank trong phút này — tạm bỏ qua bước xếp hạng lại. "
                        + "Chất lượng câu trả lời giảm nhẹ, không ảnh hưởng gì khác.", _soLoiGoiMoiPhut);
                }
                return false;
            }

            _lanGoiGanDay.Enqueue(bayGio);
            return true;
        }
    }

    public async Task<IReadOnlyList<RerankHit>> RerankAsync(
        string query,
        IReadOnlyList<string> documents,
        int topN,
        CancellationToken ct = default)
    {
        if (!_enabled || documents.Count == 0 || string.IsNullOrWhiteSpace(query))
            return Array.Empty<RerankHit>();

        if (!XinLuotGoi())
        {
            // Rỗng = "không rerank được", đúng hợp đồng của IRerankService — người gọi giữ
            // nguyên thứ tự của bước tìm kiếm lai và đi tiếp.
            return Array.Empty<RerankHit>();
        }

        // 🔧 (2026-09-03) ĐÃ BỎ lối tắt `if (documents.Count == 1) return RerankHit(0, 1.0)`.
        //
        // Lối tắt đó tiết kiệm một lời gọi mạng nhưng BỊA RA một điểm số. Với việc xếp hạng
        // thì vô hại (một ứng viên thì thứ tự nào cũng vậy), nhưng có hai nơi dùng ĐIỂM SỐ chứ
        // không dùng thứ tự, và cả hai đều sai vì nó:
        //
        //   ① GroundednessChecker (đợt 5): khi truy hồi chỉ trả về MỘT đoạn, mọi mệnh đề đều
        //      nhận điểm 1.0 mà không mô hình nào được hỏi ⇒ giao diện hiện "100% bám nguồn"
        //      cho một câu trả lời chưa hề được kiểm chứng. Đây là kiểu hỏng nguy hiểm nhất:
        //      nó TẠO NIỀM TIN SAI, tệ hơn hẳn việc không hiện gì.
        //   ② RagRetrievalService lọc theo `RelevanceScore >= RerankRelevanceThreshold`. Với
        //      lối tắt, một đoạn DUY NHẤT và hoàn toàn không liên quan vẫn luôn vượt ngưỡng và
        //      được nhét vào prompt — đúng thứ mà bước xếp hạng lại sinh ra để loại bỏ.
        //
        // Một lời gọi mạng thừa trên đường hiếm gặp là cái giá rẻ hơn nhiều so với một con số
        // bịa đi thẳng lên màn hình người dùng.

        var body = new Dictionary<string, object>
        {
            ["model"]     = _model,
            ["query"]     = query,
            ["documents"] = documents,
            ["top_n"]     = Math.Clamp(topN, 1, documents.Count)
        };

        try
        {
            // 🔧 (2026-10-21, đợt 25) `using` cho cả yêu cầu lẫn phản hồi: trả kết nối về kho của
            // HttpClient và giải phóng bộ đệm ngay khi đọc xong, không chờ bộ dọn rác. Mỗi lượt chat
            // gọi rerank một lần, nên rò ở đây là rò theo đúng nhịp người dùng hỏi.
            using var request = new HttpRequestMessage(HttpMethod.Post, "rerank");
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _apiKey);
            request.Content = JsonContent.Create(body);

            using var resp = await _cohere.SendAsync(request, ct);
            var json = await resp.Content.ReadAsStringAsync(ct);

            if (!resp.IsSuccessStatusCode)
            {
                _logger.LogWarning("Cohere rerank trả lỗi {Status}: {Body} — bỏ qua bước rerank",
                    (int)resp.StatusCode, Shorten(json));
                return Array.Empty<RerankHit>();
            }

            // Hình dạng phản hồi v2: { "results": [ { "index": 3, "relevance_score": 0.97 }, ... ] }
            using var doc = JsonDocument.Parse(json);
            if (!doc.RootElement.TryGetProperty("results", out var results))
            {
                _logger.LogWarning("Cohere rerank trả JSON không có trường 'results' — bỏ qua bước rerank");
                return Array.Empty<RerankHit>();
            }

            var hits = new List<RerankHit>();
            foreach (var item in results.EnumerateArray())
            {
                if (!item.TryGetProperty("index", out var indexProp)) continue;
                var index = indexProp.GetInt32();

                // Chỉ số ngoài phạm vi thì bỏ — phòng trường hợp API đổi hành vi, tránh
                // IndexOutOfRangeException ở phía người gọi.
                if (index < 0 || index >= documents.Count) continue;

                var score = item.TryGetProperty("relevance_score", out var scoreProp)
                    ? scoreProp.GetDouble()
                    : 0d;

                hits.Add(new RerankHit(index, score));
            }

            return hits;
        }
        // 🔧 (2026-09-04) BẮT OperationCanceledException TRƯỚC catch tổng.
        //
        // GroundednessChecker đặt trần 3 giây cho việc kiểm chứng bám nguồn. Khi trần đó bật,
        // 4 lời gọi đang bay bị huỷ — và catch tổng bên dưới ghi 4 dòng LogWarning kèm stack
        // trace cho MỖI lượt chat. Một cơ chế bảo vệ chạy ĐÚNG lại làm bẩn nhật ký, đúng thứ
        // mà chú thích trong GroundednessChecker tuyên bố đã tránh được — nó chỉ tránh ở tầng
        // trên, còn tiếng ồn phát ra ở tầng này.
        //
        // Trả mảng rỗng đúng theo hợp đồng của IRerankService: rỗng = KHÔNG XẾP HẠNG ĐƯỢC,
        // bên gọi giữ nguyên thứ tự cũ (với truy hồi) hoặc bỏ báo cáo (với kiểm chứng).
        catch (OperationCanceledException)
        {
            return Array.Empty<RerankHit>();
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Cohere rerank thất bại — giữ nguyên thứ tự từ bước tìm kiếm lai");
            return Array.Empty<RerankHit>();
        }
    }

    private static string Shorten(string text) => text.Length <= 300 ? text : text[..300] + "…";
}
