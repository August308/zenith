namespace Zenith.Application.Features.Documents;

/// <summary>
/// 🆕 (2026-09-18, đợt 15) LẤY MẪU TÀI LIỆU CHO CÁC LỆNH GỌI AI.
///
/// ━━ VẤN ĐỀ ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
/// Trước đây bên gọi nối TOÀN BỘ đoạn của tài liệu thành một chuỗi, rồi tầng AI cắt lấy 6000
/// ký tự ĐẦU. Hai hậu quả, cái sau nghiêm trọng hơn nhiều:
///   ① Một giáo trình 300 trang bị dựng thành chuỗi vài megabyte rồi vứt đi 99%.
///   ② Quiz "sinh từ tài liệu của bạn" thực chất CHỈ hỏi về hai trang đầu — thường là bìa,
///      mục lục và lời nói đầu. Người dùng không có cách nào biết, vì màn hình vẫn ra đủ câu
///      hỏi. Đây đúng kiểu hỏng âm thầm mà dự án này luôn tránh.
///
/// ━━ CÁCH LÀM ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
/// Rải đều: chọn các đoạn CÁCH ĐỀU NHAU theo chỉ số cho tới khi đầy hạn mức ký tự. Đoạn đầu
/// luôn được lấy (phần mở đầu thường định nghĩa thuật ngữ), phần còn lại trải khắp tài liệu.
/// Không xáo trộn ngẫu nhiên: cùng một tài liệu phải cho cùng một mẫu, nếu không hai lần sinh
/// quiz ra hai kết quả khác nhau mà không ai giải thích được.
///
/// Hàm thuần, không I/O ⇒ test trực tiếp.
/// </summary>
public static class DocumentSampler
{
    /// <summary>Hạn mức ký tự mặc định — khớp với mức mà tầng AI vẫn cắt (6000).</summary>
    public const int DefaultBudget = 6000;

    /// <summary>
    /// Chọn các đoạn rải đều rồi nối lại, tổng độ dài không vượt <paramref name="budget"/>.
    /// </summary>
    /// <param name="chunks">Nội dung các đoạn, ĐÃ theo đúng thứ tự trong tài liệu.</param>
    public static string Sample(IReadOnlyList<string>? chunks, int budget = DefaultBudget)
    {
        if (chunks == null || chunks.Count == 0) return string.Empty;
        if (budget <= 0) return string.Empty;

        // Ước lượng số đoạn lấy được: tổng ngân sách chia cho độ dài trung bình. Ít nhất 1.
        var doDaiTb = Math.Max(1, (int)chunks.Where(c => c != null).DefaultIfEmpty("").Average(c => (c ?? "").Length));
        var soLay = Math.Clamp(budget / doDaiTb, 1, chunks.Count);

        // Bước nhảy để các đoạn được chọn trải đều từ đầu tới cuối tài liệu.
        var buoc = (double)chunks.Count / soLay;

        var da = new HashSet<int>();
        var phan = new List<string>();
        var tong = 0;

        for (var i = 0; i < soLay; i++)
        {
            var idx = Math.Min(chunks.Count - 1, (int)Math.Floor(i * buoc));
            if (!da.Add(idx)) continue;

            var noi = chunks[idx] ?? string.Empty;
            if (noi.Length == 0) continue;

            // Đoạn cuối cùng có thể phải cắt bớt cho vừa hạn mức. Cắt ở đây chứ không để tầng
            // AI cắt, vì cắt ở đó sẽ chặt mất phần đuôi của MẪU ĐÃ RẢI ĐỀU và ta lại quay về
            // đúng lỗi cũ: chỉ còn phần đầu tài liệu.
            var conLai = budget - tong;
            if (conLai <= 0) break;
            if (noi.Length > conLai) noi = noi[..conLai];

            phan.Add(noi);
            tong += noi.Length;
        }

        return string.Join("\n\n", phan);
    }

    /// <summary>
    /// Câu mô tả cho người dùng biết bài được sinh từ BAO NHIÊU phần tài liệu.
    /// Rỗng khi lấy được trọn vẹn — không cần nói gì khi không có gì bị bỏ sót.
    /// </summary>
    public static string CoverageNote(int totalChunks, int sampledChars, int budget = DefaultBudget)
    {
        if (totalChunks <= 0) return string.Empty;
        if (sampledChars < budget) return string.Empty;   // chưa chạm trần ⇒ coi như lấy đủ
        return "Tài liệu dài nên nội dung được lấy mẫu rải đều khắp tài liệu, không chỉ phần đầu.";
    }
}
