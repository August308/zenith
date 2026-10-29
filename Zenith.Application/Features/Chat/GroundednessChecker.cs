using Microsoft.Extensions.Logging;
using Zenith.Application.Common.Interfaces;

namespace Zenith.Application.Features.Chat;

/// <summary>
/// 🆕 (2026-09-03, đợt 5) Chạy việc kiểm chứng bám nguồn: tách mệnh đề (thuần) rồi chấm điểm
/// từng mệnh đề bằng bộ xếp hạng lại (có I/O).
///
/// ━━ VÌ SAO DÙNG LẠI IRerankService THAY VÌ GỌI MÔ HÌNH SINH VĂN BẢN ━━━━━━━━━━━━━━━━━━
/// Cách hay gặp trong tài liệu là hỏi chính mô hình sinh: "câu này có được các đoạn sau chống
/// lưng không?". Ba vấn đề, và cả ba đều nghiêm trọng ở đây:
///   ① Nhờ chính mô hình vừa viết câu trả lời tự chấm mình — nó có thiên kiến rõ ràng về phía
///     khẳng định là có nguồn.
///   ② Tốn thêm một lượt sinh văn bản cho mỗi mệnh đề, đắt và chậm.
///   ③ Kết quả là văn xuôi, phải phân tích lại, và có thể trả về thứ không đúng định dạng.
///
/// Cross-encoder rerank sinh ra để làm đúng việc này: nhìn CẢ hai đoạn văn bản cùng lúc rồi
/// trả về MỘT CON SỐ. Rẻ hơn, nhanh hơn, không có thiên kiến tự chấm, và đã có sẵn trong dự án.
///
/// ━━ BEST-EFFORT TUYỆT ĐỐI ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
/// Lớp này KHÔNG BAO GIỜ ném. Rerank là dịch vụ mạng ngoài, có thể hết hạn mức hoặc sập —
/// đúng rủi ro R-11 trong SRS. Kiểm chứng bám nguồn là phần TRANG TRÍ THÊM cho câu trả lời;
/// nếu nó hỏng thì câu trả lời vẫn phải được lưu và hiển thị bình thường. Trả null nghĩa là
/// "không kiểm được", khác hẳn với "kiểm rồi và không có nguồn".
/// </summary>
public class GroundednessChecker
{
    /// <summary>
    /// Trần thời gian cho TOÀN BỘ bước kiểm chứng.
    ///
    /// Đây là phần trang trí chạy SAU khi câu trả lời đã hiện xong; mỗi mili-giây ở đây là
    /// một mili-giây người dùng ngồi nhìn con trỏ nhấp nháy trước một câu trả lời đã hoàn
    /// chỉnh. 3 giây là ngưỡng người dùng còn coi là "đang xử lý nốt" chứ chưa nghĩ là treo.
    /// </summary>
    public static readonly TimeSpan TongThoiGianToiDa = TimeSpan.FromSeconds(3);

    /// <summary>
    /// Số lời gọi rerank chạy đồng thời. 4 là điểm cân bằng: nhanh gấp bốn so với tuần tự,
    /// mà không dội một lúc 12 request vào hạn mức của Cohere (khoá dùng thử ~10 request/phút)
    /// và làm hỏng luôn chất lượng truy hồi của những lượt hỏi ngay sau đó.
    /// </summary>
    public const int SoLoiGoiDongThoi = 4;

    private readonly IRerankService _rerank;
    private readonly ILogger<GroundednessChecker> _logger;

    public GroundednessChecker(IRerankService rerank, ILogger<GroundednessChecker> logger)
    {
        _rerank = rerank;
        _logger = logger;
    }

    /// <summary>
    /// Kiểm chứng một câu trả lời so với các đoạn đã dùng làm ngữ cảnh.
    /// </summary>
    /// <param name="answer">Câu trả lời hoàn chỉnh của AI.</param>
    /// <param name="contextChunks">Nội dung các đoạn đã đưa vào prompt, theo đúng thứ tự.</param>
    /// <returns>Chuỗi JSON để lưu vào ChatMessage.GroundednessJson, hoặc null nếu không kiểm được.</returns>
    public async Task<string?> CheckAsync(
        string answer, IReadOnlyList<string> contextChunks, CancellationToken ct = default)
    {
        // Không có ngữ cảnh thì không có gì để đối chiếu. Đây là trường hợp bình thường: câu
        // trả lời "tài liệu không đề cập" đi qua đường DirectAnswer và không dùng đoạn nào.
        if (contextChunks.Count == 0) return null;
        if (!_rerank.IsEnabled) return null;

        // 🔧 (2026-09-03) Dùng bản trả kèm TỔNG số mệnh đề trước khi cắt — xem
        // GroundednessAnalyzer.Build: thiếu con số đó thì báo cáo ghi "12/12 ý = 100%" cho một
        // câu trả lời 40 ý mới kiểm được 12.
        var (menhDe, tongMenhDe) = GroundednessAnalyzer.SplitClaimsWithTotal(answer);
        if (menhDe.Count == 0) return null;

        // 🔧 (2026-09-03) CHẠY SONG SONG CÓ GIỚI HẠN + TRẦN THỜI GIAN TỔNG.
        //
        // Bản đầu gọi rerank TUẦN TỰ cho từng mệnh đề: 12 mệnh đề × 250–600 ms = 3–7 giây,
        // và toàn bộ khoảng đó nằm SAU khi chữ cuối cùng đã hiện — người dùng nhìn con trỏ
        // nhấp nháy sau một câu trả lời đã xong, trông y như AI bị treo. Mốc NF-P-02 của dự
        // án là 8 giây cho cả lượt, nên riêng bước trang trí này đã ăn gần hết ngân sách.
        //
        // Tệ hơn: FinalizeAsync được gọi với CancellationToken.None (đúng, để việc LƯU không
        // bị huỷ khi người dùng đóng tab), nên token đó cũng đi vào cả 12 lời gọi. Cohere treo
        // ⇒ 12 × 30 giây timeout = 6 PHÚT giữ kết nối SSE, giữ DbContext, và tin nhắn CHƯA
        // được lưu suốt thời gian đó.
        //
        // Hai lớp bảo vệ:
        //   ① SemaphoreSlim giới hạn 4 lời gọi đồng thời — nhanh gấp ~4 lần mà không dội một
        //      lúc 12 request vào hạn mức của Cohere.
        //   ② CancellationTokenSource riêng, trần 3 giây cho TOÀN BỘ bước kiểm chứng. Hết giờ
        //      thì trả null, đúng nghĩa "không kiểm được" — việc lưu tin nhắn đi tiếp ngay.
        using var hetGio = CancellationTokenSource.CreateLinkedTokenSource(ct);
        hetGio.CancelAfter(TongThoiGianToiDa);

        try
        {
            using var cong = new SemaphoreSlim(SoLoiGoiDongThoi);

            var congViec = menhDe.Select(async claim =>
            {
                await cong.WaitAsync(hetGio.Token);
                try
                {
                    // Mỗi mệnh đề là một truy vấn, các đoạn ngữ cảnh là tập tài liệu. topN = 1
                    // vì chỉ cần đoạn khớp NHẤT: một mệnh đề được chống lưng khi có ÍT NHẤT
                    // MỘT đoạn nói đúng điều đó — lấy thêm đoạn thứ hai không đổi kết luận.
                    var hits = await _rerank.RerankAsync(claim, contextChunks, topN: 1, hetGio.Token);

                    // Hợp đồng của IRerankService: rỗng nghĩa là KHÔNG RERANK ĐƯỢC, chứ không
                    // phải "không có đoạn nào liên quan". Nhầm hai thứ này sẽ gắn nhãn
                    // "AI suy luận thêm" cho toàn bộ câu trả lời chỉ vì dịch vụ đang hỏng —
                    // một lời buộc tội sai và rất khó gỡ niềm tin về sau.
                    if (hits.Count == 0) return (GroundednessAnalyzer.ScoredClaim?)null;

                    var top = hits[0];
                    return new GroundednessAnalyzer.ScoredClaim(claim, top.RelevanceScore, top.Index);
                }
                finally { cong.Release(); }
            }).ToList();

            var ketQua = await Task.WhenAll(congViec);

            // Chỉ một mệnh đề không chấm được cũng bỏ cả báo cáo: một bảng kiểm chứng thiếu
            // dòng còn khó hiểu hơn là không có bảng nào.
            if (ketQua.Any(x => x == null))
            {
                _logger.LogDebug("Không xếp hạng lại được khi kiểm chứng bám nguồn — bỏ qua");
                return null;
            }

            var daCham = ketQua.Select(x => x!.Value).ToList();

            return GroundednessAnalyzer.Serialize(GroundednessAnalyzer.Build(daCham, tongMenhDe));
        }
        catch (OperationCanceledException)
        {
            // Bắt CẢ HAI nguyên nhân huỷ, và cả hai đều KHÔNG phải lỗi:
            //   • ct bị huỷ  — người dùng đóng tab;
            //   • hetGio bị huỷ — vượt trần 3 giây.
            // Không dùng mệnh đề `when (ct.IsCancellationRequested)` như bản trước: khi trần
            // thời gian bật thì ct vẫn chưa bị huỷ, nên ngoại lệ rơi xuống catch tổng và bị
            // ghi log mức Warning — biến một cơ chế bảo vệ hoạt động ĐÚNG thành báo động giả
            // đầy trong nhật ký.
            _logger.LogDebug("Kiểm chứng bám nguồn dừng do huỷ hoặc quá {Giay} giây",
                TongThoiGianToiDa.TotalSeconds);
            return null;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Kiểm chứng bám nguồn thất bại — câu trả lời vẫn được lưu bình thường");
            return null;
        }
    }
}
