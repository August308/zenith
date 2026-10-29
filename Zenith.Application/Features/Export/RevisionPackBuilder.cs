using System.Globalization;
using System.Text;

namespace Zenith.Application.Features.Export;

/// <summary>
/// 🆕 (2026-09-13, đợt 12) GÓI ÔN THI — gộp ba thứ rời rạc thành một tệp mang đi ôn được.
///
/// ━━ VÌ SAO CẦN ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
/// Trước kỳ thi, thứ người học cần là một tờ giấy: những chủ đề mình yếu, những câu mình từng
/// làm sai (kèm đáp án đúng), và những gì chính mình đã ghi chú khi đọc tài liệu. Hệ thống có
/// đủ cả ba, nhưng nằm ở ba màn hình khác nhau và không mang ra khỏi máy được. Đến lúc ôn thật
/// — trên giường, trên xe buýt, trong lớp trước giờ thi — họ quay về vở giấy, và toàn bộ dữ
/// liệu học tập ở đây thành vô dụng đúng lúc cần nhất.
///
/// ━━ VÌ SAO LÀ MARKDOWN ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
/// Mở được bằng Notepad, dán thẳng vào Word/Notion/OneNote còn giữ cấu trúc, và in ra được.
/// PDF đẹp hơn nhưng khoá cứng bố cục và cần thêm thư viện; ở đây mục tiêu là DÙNG ĐƯỢC NGAY.
/// </summary>
public static class RevisionPackBuilder
{
    /// <summary>Số câu sai tối đa đưa vào gói. Quá số này thì tệp thành một quyển sách không ai ôn hết.</summary>
    public const int MaxMistakes = 40;

    /// <summary>Số ghi chú tối đa — cùng lý do.</summary>
    public const int MaxNotes = 60;

    public sealed record WeakTopic(string Topic, double AccuracyPercent, int Wrong, int Total);
    public sealed record Mistake(string Question, string CorrectAnswer, string? SelectedAnswer, string? Explanation, string Topic, DateTime WhenVn);
    public sealed record Note(string DocumentTitle, int ChunkIndex, string? Content, string? Quote);

    /// <summary>
    /// Dựng nội dung tệp. Mọi phần đều CÓ THỂ RỖNG và khi đó phải nói rõ vì sao rỗng — một mục
    /// trống không lời giải thích khiến người học tưởng hệ thống mất dữ liệu của họ.
    /// </summary>
    public static string Build(
        string userName, DateTime nowVn,
        double overallAccuracy, string riskLabel,
        IReadOnlyList<WeakTopic>? weakTopics,
        IReadOnlyList<Mistake>? mistakes,
        IReadOnlyList<Note>? notes)
    {
        var sb = new StringBuilder();
        sb.AppendLine("# Gói ôn thi — Zenith");
        sb.AppendLine();
        sb.AppendLine($"- Người học: **{Sach(userName)}**");
        sb.AppendLine($"- Tạo lúc: {nowVn.ToString("HH:mm dd/MM/yyyy", CultureInfo.InvariantCulture)}");
        sb.AppendLine($"- Độ chính xác tổng thể: **{overallAccuracy.ToString("0", CultureInfo.InvariantCulture)}%** · Mức rủi ro: **{Sach(riskLabel)}**");
        sb.AppendLine();
        sb.AppendLine("> Tệp này gom ba thứ: chủ đề bạn còn yếu, những câu bạn từng làm sai, và ghi chú của chính bạn.");
        sb.AppendLine();

        // ── 1. Chủ đề cần ôn ──────────────────────────────────────────────────────────────
        sb.AppendLine("## 1. Chủ đề cần ôn trước");
        sb.AppendLine();
        var yeu = (weakTopics ?? Array.Empty<WeakTopic>()).OrderBy(t => t.AccuracyPercent).ToList();
        if (yeu.Count == 0)
        {
            sb.AppendLine("_Chưa có chủ đề nào dưới ngưỡng yếu — hãy làm thêm vài bài quiz để hệ thống đo được._");
        }
        else
        {
            sb.AppendLine("| Chủ đề | Độ chính xác | Sai/Tổng |");
            sb.AppendLine("| --- | ---: | ---: |");
            foreach (var t in yeu)
                sb.AppendLine($"| {Sach(t.Topic)} | {t.AccuracyPercent.ToString("0", CultureInfo.InvariantCulture)}% | {t.Wrong}/{t.Total} |");
        }
        sb.AppendLine();

        // ── 2. Câu từng làm sai ───────────────────────────────────────────────────────────
        var sai = (mistakes ?? Array.Empty<Mistake>()).OrderByDescending(m => m.WhenVn).Take(MaxMistakes).ToList();
        sb.AppendLine($"## 2. Câu bạn từng làm sai ({sai.Count})");
        sb.AppendLine();
        if (sai.Count == 0) sb.AppendLine("_Chưa có câu nào sai. Giữ nhịp nhé._");
        foreach (var (m, i) in sai.Select((m, i) => (m, i)))
        {
            sb.AppendLine($"**{i + 1}. {Sach(m.Question)}**");
            sb.AppendLine();
            sb.AppendLine($"- Chủ đề: {Sach(m.Topic)} · làm ngày {m.WhenVn.ToString("dd/MM", CultureInfo.InvariantCulture)}");
            sb.AppendLine($"- Bạn đã chọn: {(string.IsNullOrWhiteSpace(m.SelectedAnswer) ? "_(bỏ trống)_" : Sach(m.SelectedAnswer!))}");
            sb.AppendLine($"- ✅ Đáp án đúng: **{Sach(m.CorrectAnswer)}**");
            if (!string.IsNullOrWhiteSpace(m.Explanation)) sb.AppendLine($"- 💡 {Sach(m.Explanation!)}");
            sb.AppendLine();
        }

        // ── 3. Ghi chú của người học ──────────────────────────────────────────────────────
        var gc = (notes ?? Array.Empty<Note>()).Take(MaxNotes).ToList();
        sb.AppendLine($"## 3. Ghi chú của bạn ({gc.Count})");
        sb.AppendLine();
        if (gc.Count == 0) sb.AppendLine("_Bạn chưa ghi chú gì khi đọc tài liệu. Bôi đen một đoạn trong trang Đọc để thêm ghi chú._");
        foreach (var g in gc.GroupBy(x => x.DocumentTitle))
        {
            sb.AppendLine($"### {Sach(g.Key)}");
            sb.AppendLine();
            foreach (var n in g.OrderBy(x => x.ChunkIndex))
            {
                // Dòng trống sau trích dẫn là BẮT BUỘC: Markdown cho phép "nối dòng lười", nên
                // gạch đầu dòng đứng ngay sau "> ..." sẽ bị nuốt vào trong khối trích dẫn.
                if (!string.IsNullOrWhiteSpace(n.Quote)) { sb.AppendLine($"> {Sach(MotDong(n.Quote!))}"); sb.AppendLine(); }
                sb.AppendLine($"- (đoạn {n.ChunkIndex}) {(string.IsNullOrWhiteSpace(n.Content) ? "_chỉ tô sáng_" : Sach(MotDong(n.Content!)))}");
                sb.AppendLine();
            }
        }

        return sb.ToString();
    }

    public static string SuggestFileName(DateTime nowVn) => $"goi-on-thi-{nowVn.ToString("yyyyMMdd-HHmm", CultureInfo.InvariantCulture)}.md";

    /// <summary>
    /// Bỏ ký tự có thể phá bảng/định dạng Markdown. Chỉ cần xử lý dấu | (cắt cột bảng) và dấu
    /// xuống dòng — nội dung khác cứ để nguyên, người học cần đọc đúng chữ họ đã ghi.
    /// </summary>
    private static string Sach(string? s) => (s ?? string.Empty).Replace("|", "\\|").Replace("\r", " ").Replace("\n", " ").Trim();

    private static string MotDong(string s) => s.Replace("\r", " ").Replace("\n", " ").Trim();
}
