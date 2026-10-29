using Zenith.Application.Features.Documents;

namespace Zenith.Application.Features.Chat;

/// <summary>
/// 🆕 (2026-10-21, đợt 26) TÌM BẰNG CHỨNG: trong một đoạn tài liệu, câu nào là câu mà câu trả lời
/// của AI thực sự dựa vào?
///
/// ━━ VÌ SAO CẦN ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
/// Bấm số trích dẫn trước đây chỉ mở NGUYÊN đoạn (vài trăm chữ). Người học phải tự dò xem câu nào
/// trong đó khớp với câu trả lời — tức là phần việc kiểm chứng lại rơi về phía họ, đúng thứ hệ
/// thống RAG có trích nguồn hứa sẽ làm hộ. Lớp này chỉ ra đúng 1–3 câu để tô sáng.
///
/// ━━ CÁCH LÀM ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
///   1. Tách đoạn thành ĐOẠN VĂN đúng như trình đọc hiển thị (TextCleanup.SplitParagraphs), rồi
///      tách mỗi đoạn văn thành CÂU. Câu trả về là chuỗi con NGUYÊN VĂN của đoạn văn, nên trình
///      duyệt tìm thấy nó bằng một phép so khớp chuỗi đơn giản và bọc lại để tô sáng.
///   2. Chấm mỗi câu bằng tỉ lệ TỪ KHOÁ của câu có mặt trong câu trả lời (bỏ từ dừng, cùng bộ tách
///      từ với nhánh BM25 — VietnameseText). Chia cho số từ khoá CỦA CÂU chứ không phải của câu trả
///      lời: câu trả lời dài vài trăm chữ, chia cho nó thì câu nào cũng ra điểm gần 0.
///   3. Bỏ câu quá ngắn và câu chỉ trùng 1 từ (trùng một từ là ngẫu nhiên, không phải bằng chứng).
///      Giữ tối đa <see cref="MaxEvidence"/> câu điểm cao nhất, trả về theo thứ tự xuất hiện.
///
/// Thuần, không I/O, không gọi AI — chạy được trong test và không tốn lượt API nào.
/// </summary>
public static class EvidenceFinder
{
    /// <summary>Tối đa số câu được tô sáng trong một đoạn. Tô quá nhiều thì không còn là "chỉ ra".</summary>
    public const int MaxEvidence = 3;

    /// <summary>Tỉ lệ từ khoá của câu phải có trong câu trả lời để tính là bằng chứng.</summary>
    public const double MinScore = 0.35;

    /// <summary>Số từ khoá chung tối thiểu. Một từ trùng nhau có thể là trùng hợp.</summary>
    public const int MinSharedKeywords = 2;

    /// <summary>Câu ngắn hơn (ký tự) thì bỏ — thường là tiêu đề, số mục, chú thích hình.</summary>
    public const int MinSentenceLength = 20;

    /// <summary>Một câu được chọn làm bằng chứng: nằm ở đoạn văn thứ <paramref name="Paragraph"/>.</summary>
    public sealed record Evidence(int Paragraph, string Sentence, double Score);

    /// <summary>Kết quả: các đoạn văn (để hiển thị) và các câu bằng chứng trong đó.</summary>
    public sealed record Result(IReadOnlyList<string> Paragraphs, IReadOnlyList<Evidence> Evidence);

    /// <summary>Tìm bằng chứng cho <paramref name="answer"/> trong nội dung đoạn <paramref name="chunkContent"/>.</summary>
    public static Result Find(string? answer, string? chunkContent, int max = MaxEvidence)
    {
        var doanVan = TextCleanup.SplitParagraphs(chunkContent);
        if (doanVan.Count == 0 || string.IsNullOrWhiteSpace(answer) || max <= 0)
            return new Result(doanVan, Array.Empty<Evidence>());

        // Tập từ khoá của câu trả lời. Lấy rộng (400) vì câu trả lời dài; trần chỉ để chặn đầu vào bất thường.
        var tuCuaTraLoi = new HashSet<string>(VietnameseText.ExtractKeywords(answer, 400), StringComparer.Ordinal);
        if (tuCuaTraLoi.Count == 0) return new Result(doanVan, Array.Empty<Evidence>());

        var ungVien = new List<(Evidence E, int ViTri)>();
        var thuTu = 0;
        for (var p = 0; p < doanVan.Count; p++)
        {
            foreach (var cau in SplitSentences(doanVan[p]))
            {
                thuTu++;
                if (cau.Length < MinSentenceLength) continue;

                var tuCuaCau = VietnameseText.ExtractKeywords(cau, 60);
                if (tuCuaCau.Count == 0) continue;

                var chung = tuCuaCau.Count(t => tuCuaTraLoi.Contains(t));
                if (chung < MinSharedKeywords) continue;

                var diem = (double)chung / tuCuaCau.Count;
                if (diem < MinScore) continue;

                ungVien.Add((new Evidence(p, cau, Math.Round(diem, 3)), thuTu));
            }
        }

        var chon = ungVien
            .OrderByDescending(x => x.E.Score)
            .ThenBy(x => x.ViTri)                 // hoà điểm ⇒ câu xuất hiện trước thắng (ổn định giữa các lần gọi)
            .Take(max)
            .OrderBy(x => x.ViTri)                // trả về theo thứ tự đọc
            .Select(x => x.E)
            .ToList();

        return new Result(doanVan, chon);
    }

    /// <summary>
    /// Tách một đoạn văn thành câu. Mỗi câu là chuỗi con NGUYÊN VĂN (chỉ cắt khoảng trắng hai đầu),
    /// để phía trình duyệt tìm lại được bằng indexOf. Kết câu ở . ! ? ; nhưng KHÔNG cắt ở số thập
    /// phân ("3.14", "mục 2.1") — cùng quy tắc với GroundednessAnalyzer.
    /// </summary>
    public static List<string> SplitSentences(string? paragraph)
    {
        var ketQua = new List<string>();
        if (string.IsNullOrWhiteSpace(paragraph)) return ketQua;

        var batDau = 0;
        for (var i = 0; i < paragraph.Length; i++)
        {
            var ch = paragraph[i];
            if (ch is not ('.' or '!' or '?' or ';')) continue;

            // Số thập phân: chữ số ngay trước VÀ ngay sau dấu chấm ⇒ không phải kết câu.
            if (ch == '.' && i > 0 && i + 1 < paragraph.Length
                && char.IsDigit(paragraph[i - 1]) && char.IsDigit(paragraph[i + 1]))
                continue;

            // Gộp chuỗi dấu liên tiếp ("...", "?!") vào cùng một câu.
            while (i + 1 < paragraph.Length && paragraph[i + 1] is '.' or '!' or '?') i++;

            ThemCau(ketQua, paragraph[batDau..(i + 1)]);
            batDau = i + 1;
        }
        if (batDau < paragraph.Length) ThemCau(ketQua, paragraph[batDau..]);
        return ketQua;
    }

    private static void ThemCau(List<string> ds, string tho)
    {
        var cau = tho.Trim();
        if (cau.Length > 0) ds.Add(cau);
    }
}
