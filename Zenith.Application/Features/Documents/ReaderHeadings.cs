using System.Text.RegularExpressions;

namespace Zenith.Application.Features.Documents;

/// <summary>
/// 🆕 (2026-12-02, đợt 47) PHÂN CẤP TIÊU ĐỀ KHI ĐỌC TÀI LIỆU — một luật cho cả hai màn đọc (Đọc + ghi chú dựng ở máy chủ,
/// Đọc + hỏi dựng bằng study.js qua /document/chunks).
///
/// August chụp màn Đọc + hỏi trên web thật: tên tài liệu nằm lẫn như một đoạn văn thường, tiêu đề chương "[1. Mô hình
/// quan hệ và khoá]" giữ nguyên ngoặc vuông, không có gì đậm để tách tiêu đề khỏi nội dung. Lớp này quyết định:
///   • Cấp 1 — TÊN TÀI LIỆU: nhãn của đoạn 0 khi nhãn đó không phải một mục đánh số / "Chương…" (nếu là "1. …" thì tài
///     liệu không có dòng tên riêng); hoặc, khi đoạn 0 không có nhãn, dòng ĐẦU của đoạn 0 nếu nó ngắn, một dòng, không
///     kết thúc như một câu và còn nội dung phía sau. Hiện to nhất, đậm, căn giữa.
///   • Cấp 2 — chương / mục lớn: "1. …", "Chương 2…", nhãn thường.
///   • Cấp 3 — mục con: "2.1 …", "3.2.1 …".
///   • Câu dẫn "Thuật ngữ: giải thích…" ở đầu đoạn văn ⇒ in đậm phần thuật ngữ — kiểu viết rất hay gặp trong tài liệu ôn
///     tập ("Dạng chuẩn 1 (1NF): …", "Nguyên tố (Atomicity): …"); văn bản rút ra mất định dạng đậm gốc nên dựng lại ở đây.
/// Hàm thuần, không I/O.
/// </summary>
public static class ReaderHeadings
{
    public const int MaxTitleChars = 120;
    public const int MaxLeadInWords = 8;

    private static readonly Regex MucDanhSo = new(@"^(\d+(?:\.\d+)*)\.?\s+\S", RegexOptions.Compiled);
    private static readonly Regex TuKhoaMuc = new(
        @"^(chương|phần|bài|mục|chuyên đề|chapter|section|part|lesson|unit)\s+[\dIVXLCivxlc]+",
        RegexOptions.Compiled | RegexOptions.IgnoreCase);
    // Phần dẫn trước dấu hai chấm: không chứa dấu chấm/hai chấm, không phải giờ "10:30", theo sau là nội dung thật.
    private static readonly Regex CauDan = new(@"^([^\n:.!?]{2,70}?):\s+(\S[\s\S]*)$", RegexOptions.Compiled);

    /// <summary>Cấp của một nhãn tiêu đề (chuỗi trong "[...]" do SemanticChunker gắn) ở đoạn <paramref name="chunkIndex"/>.</summary>
    public static int LevelOf(string heading, int chunkIndex)
    {
        var t = (heading ?? "").Trim();
        var so = MucDanhSo.Match(t);
        if (so.Success) return so.Groups[1].Value.Contains('.') ? 3 : 2;
        if (TuKhoaMuc.IsMatch(t)) return 2;
        return chunkIndex == 0 ? 1 : 2;
    }

    /// <summary>
    /// Dòng đầu của đoạn 0 có phải TÊN TÀI LIỆU không (khi đoạn 0 không mang nhãn). <paramref name="paragraphs"/> là các
    /// đoạn văn của đoạn đó theo TextCleanup.SplitParagraphs.
    /// </summary>
    public static bool FirstParagraphIsTitle(IReadOnlyList<string>? paragraphs, int chunkIndex)
    {
        if (chunkIndex != 0 || paragraphs is null || paragraphs.Count < 2) return false;
        var p = paragraphs[0].Trim();
        if (p.Length == 0 || p.Length > MaxTitleChars || p.Contains('\n') || p.StartsWith('[') || p.StartsWith('|')) return false;
        if (p.EndsWith('.') || p.EndsWith(',') || p.EndsWith(';') || p.EndsWith(':')) return false;
        return !MucDanhSo.IsMatch(p);   // "1. Giới thiệu" là mục, không phải tên tài liệu
    }

    /// <summary>Tách câu dẫn "Thuật ngữ: …" để in đậm phần trước dấu hai chấm; không khớp ⇒ null.</summary>
    public static (string LeadIn, string Body)? LeadIn(string? paragraph)
    {
        if (string.IsNullOrWhiteSpace(paragraph)) return null;
        var m = CauDan.Match(paragraph.Trim());
        if (!m.Success) return null;
        var dan = m.Groups[1].Value.Trim();
        if (dan.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length > MaxLeadInWords) return null;
        if (dan.StartsWith('|') || dan.All(c => char.IsDigit(c) || char.IsWhiteSpace(c))) return null;
        return (dan + ":", " " + m.Groups[2].Value);
    }
}
