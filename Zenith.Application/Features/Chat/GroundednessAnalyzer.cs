using System.Text;
using System.Text.Json;

namespace Zenith.Application.Features.Chat;

/// <summary>
/// 🆕 (2026-09-03, đợt 5) KIỂM CHỨNG CÂU TRẢ LỜI CÓ BÁM NGUỒN KHÔNG.
///
/// ━━ VẤN ĐỀ ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
/// Trước đợt này, bằng chứng duy nhất cho việc "AI không bịa" là các chip nguồn hiện dưới câu
/// trả lời. Nhưng chip nguồn chỉ chứng minh hệ thống ĐÃ TÌM RA những đoạn đó — nó KHÔNG chứng
/// minh câu trả lời thật sự dùng chúng. Mô hình hoàn toàn có thể bỏ qua ngữ cảnh và trả lời
/// bằng kiến thức nội tại, mà giao diện vẫn trưng đủ chip nguồn như thường. Người học nhìn vào
/// sẽ tin nhầm.
///
/// Đây đúng là câu hỏi hội đồng chấm đồ án sẽ hỏi: "làm sao bạn biết AI không bịa?".
///
/// ━━ CÁCH LÀM: TÁCH MỆNH ĐỀ RỒI ĐỐI CHIẾU ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
/// ① Tách câu trả lời thành các MỆNH ĐỀ (xấp xỉ bằng câu văn).
/// ② Với mỗi mệnh đề, hỏi bộ xếp hạng lại: đoạn nào trong số đã truy hồi khớp nhất, điểm bao
///    nhiêu? (dùng lại chính Cohere rerank đã có ⇒ KHÔNG thêm dịch vụ, không thêm phụ thuộc)
/// ③ Gắn nhãn theo điểm cao nhất: có trong tài liệu / gần đúng / AI suy luận thêm.
///
/// ━━ VÌ SAO XẤP XỈ MỆNH ĐỀ BẰNG CÂU VĂN ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
/// Tách mệnh đề đúng nghĩa ngôn ngữ học cần phân tích cú pháp — một phụ thuộc nặng, và với
/// tiếng Việt thì chất lượng công cụ có sẵn còn kém. Câu văn là xấp xỉ đủ tốt: một câu trong
/// văn giải thích thường mang đúng một ý kiểm chứng được. Chỗ xấp xỉ này sai là câu ghép nhiều
/// vế, khi đó một vế có nguồn có thể kéo cả câu thành "có nguồn". Ghi rõ ở đây để người đọc mã
/// biết đó là giới hạn đã biết, không phải sơ suất.
///
/// ━━ LỚP THUẦN ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
/// Không gọi mạng. Việc chấm điểm do bên ngoài làm rồi truyền điểm vào — nhờ vậy toàn bộ luật
/// tách câu, lọc câu và gắn nhãn test được bằng dữ liệu cố định.
/// </summary>
public static class GroundednessAnalyzer
{
    /// <summary>
    /// Điểm liên quan tối thiểu để coi một mệnh đề là CÓ TRONG TÀI LIỆU.
    ///
    /// Cohere rerank trả điểm 0-1. Ngưỡng 0.55 chọn cao hơn hẳn ngưỡng truy hồi
    /// (RerankRelevanceThreshold của RagRetrievalService) là CÓ CHỦ Ý: truy hồi cần bao rộng
    /// để không bỏ sót đoạn có ích, còn kiểm chứng cần chặt để không cấp "giấy chứng nhận có
    /// nguồn" cho một câu chỉ liên quan mơ hồ. Hai việc khác nhau nên hai ngưỡng khác nhau.
    /// </summary>
    public const double SupportedThreshold = 0.55;

    /// <summary>Dưới ngưỡng trên nhưng trên ngưỡng này thì là "gần đúng" — có liên quan nhưng
    /// không đủ để khẳng định tài liệu nói đúng điều đó.</summary>
    public const double PartialThreshold = 0.30;

    /// <summary>
    /// Câu ngắn hơn mức này KHÔNG được đưa đi kiểm chứng.
    ///
    /// "Chào bạn.", "Đúng vậy.", "Ví dụ:" — những câu này không mang khẳng định nào về nội
    /// dung tài liệu, nên chấm điểm chúng vừa tốn một lượt gọi vừa làm loãng tỉ lệ chung.
    /// 25 ký tự là ranh giới thực nghiệm giữa câu xã giao và câu mang thông tin trong tiếng Việt.
    /// </summary>
    public const int MinClaimLength = 25;

    /// <summary>
    /// Trần số mệnh đề đem đi kiểm chứng.
    ///
    /// Mỗi mệnh đề là một lượt chấm; câu trả lời dài có thể có 30-40 câu. Trần 12 giữ chi phí
    /// và độ trễ trong tầm kiểm soát. Lấy 12 câu ĐẦU vì phần đầu câu trả lời mang khẳng định
    /// chính, phần cuối thường là mở rộng và gợi ý.
    /// </summary>
    public const int MaxClaims = 12;

    /// <summary>Mức độ được tài liệu chống lưng của một mệnh đề.</summary>
    public enum ClaimSupport
    {
        /// <summary>Tìm được đoạn nói đúng điều này.</summary>
        CoTrongTaiLieu = 0,
        /// <summary>Có đoạn liên quan nhưng không khẳng định được.</summary>
        GanDung = 1,
        /// <summary>Không đoạn nào chống lưng — AI tự suy luận hoặc dùng kiến thức ngoài.</summary>
        AiSuyLuan = 2
    }

    /// <summary>Một mệnh đề đã được chấm.</summary>
    public readonly record struct ScoredClaim(string Text, double BestScore, int BestChunkIndex);

    /// <summary>Kết quả kiểm chứng của một mệnh đề, kèm nhãn.</summary>
    public readonly record struct ClaimVerdict(string Text, ClaimSupport Support, double Score, int ChunkIndex);

    /// <summary>
    /// Báo cáo cho cả câu trả lời.
    /// </summary>
    /// <param name="GroundedPercent">Tỉ lệ phần trăm mệnh đề có trong tài liệu. Đây là con số
    /// hiện lên giao diện.</param>
    public readonly record struct GroundednessReport(
        IReadOnlyList<ClaimVerdict> Claims,
        double GroundedPercent,
        string Summary);

    /// <summary>
    /// Tách câu trả lời thành các mệnh đề đem đi kiểm chứng.
    ///
    /// Bỏ qua ba loại nội dung, mỗi loại vì một lý do riêng:
    ///   • KHỐI MÃ (```) — mã nguồn không phải khẳng định về tài liệu; chấm nó chỉ ra nhiễu.
    ///   • DÒNG TIÊU ĐỀ (#) — nhãn tổ chức, không mang nội dung kiểm chứng được.
    ///   • CÂU QUÁ NGẮN — xem MinClaimLength.
    /// </summary>
    public static IReadOnlyList<string> SplitClaims(string? answer)
        => SplitClaimsWithTotal(answer).Claims;

    /// <summary>Tách mệnh đề, KHÔNG cắt ở trần. Dùng chung cho hai hàm công khai ở trên.</summary>
    private static List<string> SplitClaimsAll(string? answer)
    {
        if (string.IsNullOrWhiteSpace(answer)) return new List<string>();

        // ── Bỏ khối mã trước khi làm bất cứ điều gì khác ────────────────────────────────
        // Phải làm ở bước này chứ không phải lúc lọc từng câu: dấu chấm bên trong một khối mã
        // sẽ cắt khối đó thành nhiều "câu" vô nghĩa, và lúc ấy không còn cách nào nhận ra
        // chúng vốn thuộc về một khối mã.
        var sach = XoaKhoiMa(answer);

        var menhDe = new List<string>();
        var dem = new StringBuilder();

        for (var i = 0; i < sach.Length; i++)
        {
            var ch = sach[i];
            dem.Append(ch);

            // Kết câu ở . ! ? hoặc xuống dòng. Dấu ba chấm và số thập phân được xử lý bên dưới.
            var ketCau = ch is '.' or '!' or '?' or '\n';
            if (!ketCau) continue;

            // 🔧 (2026-09-03) DẤU BA CHẤM là MỘT dấu kết câu, không phải ba.
            // Chú thích cũ nói "dấu ba chấm được xử lý bên dưới" nhưng không có mã nào làm.
            // Hậu quả: "…thứ tự gói tin... nhưng đánh đổi bằng độ trễ." tách thành mệnh đề
            // đầu, rồi hai mảnh "." vô nghĩa, rồi vế sau — vừa mất liên kết ngữ nghĩa vừa
            // tốn thêm lượt chấm điểm. Nuốt hết chuỗi dấu chấm liên tiếp vào cùng một câu.
            if (ch == '.')
            {
                while (i + 1 < sach.Length && sach[i + 1] == '.')
                {
                    i++;
                    dem.Append(sach[i]);
                }
            }

            // ⚠️ "3.14" và "mục 2.1" KHÔNG phải kết câu. Nhận ra bằng cách xét: chữ số ngay
            // trước dấu chấm VÀ chữ số ngay sau nó. Không xử lý thì mọi con số thập phân đều
            // cắt câu làm đôi, và câu trả lời kỹ thuật thì đầy số thập phân.
            if (ch == '.' && i > 0 && i + 1 < sach.Length
                && char.IsDigit(sach[i - 1]) && char.IsDigit(sach[i + 1]))
                continue;

            ThemNeuHopLe(menhDe, dem.ToString());
            dem.Clear();
        }
        ThemNeuHopLe(menhDe, dem.ToString());

        return menhDe;
    }

    /// <summary>
    /// 🔧 (2026-09-03) Như <see cref="SplitClaims"/> nhưng trả kèm TỔNG SỐ mệnh đề TRƯỚC khi
    /// bị cắt ở trần <see cref="MaxClaims"/>.
    ///
    /// ━━ VÌ SAO CẦN ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
    /// Bản trước tính tỉ lệ bám nguồn trên mẫu ĐÃ BỊ CẮT. Câu trả lời 40 ý mà 12 ý đầu bám
    /// tài liệu, 28 ý sau AI bịa ⇒ báo cáo ghi "12/12 ý được tìm thấy trong tài liệu" = 100%.
    /// Đúng thứ mà chú thích của Build tuyên bố là không được làm ("làm con số đẹp lên một
    /// cách không trung thực"), và nó phá hỏng toàn bộ lý do tồn tại của lớp này.
    ///
    /// Có con số tổng thì câu tóm tắt nói rõ được là chỉ kiểm 12 ý ĐẦU.
    /// </summary>
    public static (IReadOnlyList<string> Claims, int TotalBeforeCap) SplitClaimsWithTotal(string? answer)
    {
        var tatCa = SplitClaimsAll(answer);
        return (tatCa.Count <= MaxClaims ? tatCa : tatCa.Take(MaxClaims).ToList(), tatCa.Count);
    }

    private static void ThemNeuHopLe(List<string> ra, string tho)
    {
        var s = tho.Trim();
        if (s.Length < MinClaimLength) return;

        // Dòng tiêu đề Markdown — nhãn tổ chức, không phải khẳng định.
        if (s.StartsWith('#')) return;

        // Bỏ ký hiệu đầu mục để mệnh đề đem đi so khớp là chữ thuần. Giữ nguyên phần còn lại.
        s = s.TrimStart('-', '*', '+', '•', ' ', '\t');

        // Bỏ số thứ tự đầu dòng dạng "1. " / "2) ".
        //
        // 🔧 (2026-09-03) BA điều kiện, thiếu bất kỳ điều nào cũng cắt cụt mệnh đề thật:
        //   • j <= 2      — số thứ tự danh sách không bao giờ dài quá hai chữ số;
        //   • có dấu . )  — đúng dạng đánh số;
        //   • SAU đó là HẾT CHUỖI hoặc KHOẢNG TRẮNG — đây là điều kiện bị thiếu ở bản trước.
        //
        // Thiếu điều kiện thứ ba thì "3.14 là giá trị xấp xỉ của số pi." biến thành
        // "14 là giá trị xấp xỉ của số pi." — mệnh đề méo đó vừa được gửi cho bộ xếp hạng
        // (⇒ điểm bám nguồn sai), vừa hiện nguyên văn lên giao diện.
        //
        // ⚠️ (2026-09-04) CHỈ xử lý dạng "2)" — dạng "1." KHÔNG BAO GIỜ tới được đây.
        //
        // Dấu chấm sau số đã kết thúc mệnh đề ở vòng tách phía trên, nên mảnh "1." tách ra
        // riêng và bị loại vì ngắn hơn MinClaimLength. Test DauDauMucVaSoThuTu_BiCatBo xanh là
        // nhờ cơ chế đó, KHÔNG phải nhờ luật này — một sự trùng hợp dễ gây hiểu nhầm cho người
        // sửa sau. Giữ điều kiện '.' làm lưới an toàn phòng khi luật tách câu đổi, nhưng ghi
        // rõ ở đây là nó hiện không có đường chạy.
        var j = 0;
        while (j < s.Length && char.IsDigit(s[j])) j++;
        if (j is > 0 and <= 2 && j < s.Length && (s[j] == '.' || s[j] == ')')
            && (j + 1 >= s.Length || char.IsWhiteSpace(s[j + 1])))
        {
            s = s[(j + 1)..].TrimStart();
        }

        s = s.Trim();
        if (s.Length >= MinClaimLength) ra.Add(s);
    }

    /// <summary>
    /// Cắt bỏ mọi khối mã ``` và mã nội tuyến `…`.
    /// Khối mã chưa đóng thì cắt tới hết chuỗi — mô hình bị cắt giữa chừng là chuyện có thật
    /// khi luồng stream đứt, và để nguyên phần đuôi sẽ tạo ra hàng loạt mệnh đề rác.
    /// </summary>
    private static string XoaKhoiMa(string s)
    {
        var ra = new StringBuilder(s.Length);
        var i = 0;
        while (i < s.Length)
        {
            if (i + 2 < s.Length && s[i] == '`' && s[i + 1] == '`' && s[i + 2] == '`')
            {
                var dong = s.IndexOf("```", i + 3, StringComparison.Ordinal);
                if (dong < 0) break;          // khối chưa đóng ⇒ bỏ phần còn lại
                i = dong + 3;
                continue;
            }
            if (s[i] == '`')
            {
                var dong = s.IndexOf('`', i + 1);
                if (dong < 0) { i++; continue; }
                // Giữ lại nội dung mã nội tuyến: nó thường là một thuật ngữ nằm giữa câu, xoá
                // đi sẽ làm câu mất nghĩa. Chỉ bỏ dấu nháy ngược.
                ra.Append(s, i + 1, dong - i - 1);
                i = dong + 1;
                continue;
            }
            ra.Append(s[i]);
            i++;
        }
        return ra.ToString();
    }

    /// <summary>Gắn nhãn cho một điểm số.</summary>
    public static ClaimSupport Classify(double score)
        => score >= SupportedThreshold ? ClaimSupport.CoTrongTaiLieu
         : score >= PartialThreshold   ? ClaimSupport.GanDung
         : ClaimSupport.AiSuyLuan;

    /// <summary>
    /// Dựng báo cáo từ các mệnh đề đã được chấm điểm.
    ///
    /// Tỉ lệ bám nguồn tính trên số mệnh đề CÓ TRONG TÀI LIỆU, không tính "gần đúng" — vì mục
    /// đích của con số này là nói với người học "bao nhiêu phần câu trả lời bạn kiểm chứng
    /// được trong tài liệu của mình". Đếm cả phần mơ hồ vào đó là làm con số đẹp lên một cách
    /// không trung thực.
    /// </summary>
    /// <param name="totalClaimsBeforeCap">
    /// 🔧 (2026-09-03) Tổng số mệnh đề TRƯỚC khi cắt ở trần MaxClaims. Bỏ trống (hoặc 0) thì
    /// hiểu là không bị cắt. Cần tham số này để câu tóm tắt nói THẬT: câu trả lời 40 ý mà chỉ
    /// kiểm 12 ý đầu thì "12/12 ý được tìm thấy" là một con số 100% gây hiểu nhầm nghiêm trọng.
    /// </param>
    public static GroundednessReport Build(IReadOnlyList<ScoredClaim> scored, int totalClaimsBeforeCap = 0)
    {
        if (scored.Count == 0)
            return new GroundednessReport(
                Array.Empty<ClaimVerdict>(), 0,
                "Không có mệnh đề nào cần kiểm chứng.");

        var verdicts = scored
            .Select(c => new ClaimVerdict(c.Text, Classify(c.BestScore),
                                          Math.Round(c.BestScore, 3), c.BestChunkIndex))
            .ToList();

        var coNguon = verdicts.Count(v => v.Support == ClaimSupport.CoTrongTaiLieu);
        var phanTram = Math.Round((double)coNguon / verdicts.Count * 100, 0);

        // Tỉ lệ vẫn tính trên số mệnh đề ĐÃ KIỂM (không thể tính khác được — 28 ý còn lại chưa
        // ai chấm), nhưng câu TÓM TẮT phải nói rõ là chỉ kiểm một phần.
        var tong = totalClaimsBeforeCap > verdicts.Count ? totalClaimsBeforeCap : 0;

        return new GroundednessReport(verdicts, phanTram, BuildSummary(phanTram, verdicts.Count, coNguon, tong));
    }

    /// <summary>
    /// Câu tóm tắt tiếng Việt hiện dưới câu trả lời.
    ///
    /// Cố ý KHÔNG dùng chữ "chính xác": hệ thống chỉ kiểm được câu trả lời có bám vào tài liệu
    /// hay không, chứ không kiểm được TÀI LIỆU có đúng hay không. Nói quá phạm vi mình kiểm
    /// được là một dạng bịa khác, chỉ là do hệ thống bịa chứ không phải mô hình.
    /// </summary>
    /// <param name="totalBeforeCap">
    /// Tổng số mệnh đề trước khi cắt; 0 nghĩa là không bị cắt. Khi có cắt, câu tóm tắt PHẢI
    /// nói rõ — nếu không thì "12/12 ý được tìm thấy" là một khẳng định 100% cho một câu trả
    /// lời mới chỉ kiểm được chưa tới một phần ba.
    /// </param>
    public static string BuildSummary(double groundedPercent, int total, int grounded, int totalBeforeCap = 0)
    {
        var phamVi = totalBeforeCap > total
            ? $" (mới kiểm {total} ý đầu trong tổng {totalBeforeCap} ý)"
            : string.Empty;

        return groundedPercent >= 80
            ? $"{grounded}/{total} ý được tìm thấy trong tài liệu của bạn{phamVi}."
            : groundedPercent >= 50
                ? $"{grounded}/{total} ý có trong tài liệu{phamVi}; phần còn lại là AI suy luận thêm — nên đối chiếu lại."
                : $"Chỉ {grounded}/{total} ý tìm được trong tài liệu{phamVi}. Phần lớn câu trả lời này nằm ngoài tài liệu bạn đã tải lên.";
    }

    /// <summary>Nhãn tiếng Việt hiện trên từng ý.</summary>
    public static string SupportLabel(ClaimSupport support) => support switch
    {
        ClaimSupport.CoTrongTaiLieu => "Có trong tài liệu",
        ClaimSupport.GanDung        => "Gần đúng",
        _                           => "AI suy luận thêm"
    };

    /// <summary>Tên lớp CSS cho từng mức — giữ cạnh nhãn để hai thứ không bao giờ lệch nhau.</summary>
    public static string SupportCssClass(ClaimSupport support) => support switch
    {
        ClaimSupport.CoTrongTaiLieu => "ground-ok",
        ClaimSupport.GanDung        => "ground-partial",
        _                           => "ground-inferred"
    };

    // ── Lưu trữ ────────────────────────────────────────────────────────────────────────

    private static readonly JsonSerializerOptions JsonOpts = new() { WriteIndented = false };

    /// <summary>Ghi báo cáo thành JSON để lưu vào ChatMessage.GroundednessJson.</summary>
    public static string Serialize(GroundednessReport report)
        => JsonSerializer.Serialize(new
        {
            percent = report.GroundedPercent,
            summary = report.Summary,
            claims = report.Claims.Select(c => new
            {
                text = c.Text,
                support = (int)c.Support,
                score = c.Score,
                chunk = c.ChunkIndex
            })
        }, JsonOpts);

    /// <summary>
    /// Đọc lại báo cáo đã lưu. KHÔNG BAO GIỜ ném: dữ liệu cũ có thể ở định dạng khác, hoặc
    /// cột có thể chứa JSON hỏng do một lần ghi dở. Tính năng này là phần trang trí thêm cho
    /// câu trả lời — nó tuyệt đối không được phép làm sập trang lịch sử hội thoại.
    /// </summary>
    public static GroundednessReport? Parse(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return null;
        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;

            var claims = new List<ClaimVerdict>();
            if (root.TryGetProperty("claims", out var arr) && arr.ValueKind == JsonValueKind.Array)
            {
                foreach (var c in arr.EnumerateArray())
                {
                    var text = c.TryGetProperty("text", out var t) ? t.GetString() ?? "" : "";
                    if (text.Length == 0) continue;

                    var support = c.TryGetProperty("support", out var s) && s.TryGetInt32(out var si)
                        ? (ClaimSupport)Math.Clamp(si, 0, 2)
                        : ClaimSupport.AiSuyLuan;
                    var score = c.TryGetProperty("score", out var sc) && sc.TryGetDouble(out var sd) ? sd : 0;
                    var chunk = c.TryGetProperty("chunk", out var ck) && ck.TryGetInt32(out var ci) ? ci : -1;

                    claims.Add(new ClaimVerdict(text, support, score, chunk));
                }
            }

            var percent = root.TryGetProperty("percent", out var p) && p.TryGetDouble(out var pd) ? pd : 0;
            var summary = root.TryGetProperty("summary", out var sm) ? sm.GetString() ?? "" : "";

            return new GroundednessReport(claims, percent, summary);
        }
        catch (JsonException) { return null; }
        catch (InvalidOperationException) { return null; }   // kiểu JSON không như mong đợi
    }
}
