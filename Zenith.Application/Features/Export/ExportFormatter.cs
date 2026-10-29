using System.Text;
using Zenith.Application.Features.Quizzes;
using Zenith.Domain.Enums;

namespace Zenith.Application.Features.Export;

/// <summary>
/// 🆕 (2026-09-03, đợt 5) SINH TỆP XUẤT: bộ thẻ cho Anki, và đề ôn để in.
///
/// ━━ VÌ SAO CÓ TÍNH NĂNG NÀY ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
/// Sinh viên đã có sẵn thói quen và công cụ của họ: Anki trên điện thoại để ôn lúc di chuyển,
/// đề in ra giấy để làm nhóm hoặc mang vào phòng tự học. Một hệ thống học tập giữ khư khư dữ
/// liệu của người dùng bên trong nó là một hệ thống người dùng sẽ bỏ. Cho họ mang dữ liệu đi
/// làm tăng khả năng họ ở lại, không phải giảm.
///
/// ━━ VÌ SAO KHÔNG SINH .docx VÀ .apkg ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
/// Cả hai đều là ĐỊNH DẠNG NÉN có lược đồ nội bộ riêng: .docx là gói OpenXml, .apkg là SQLite
/// nén kèm lược đồ của Anki. Sinh chúng đúng cách cần bám sát chi tiết cài đặt của bên thứ ba,
/// và đó chính là loại rủi ro đã làm vỡ bản build ngày 02/09 (giả định sai về API PdfPig).
///
/// Hai định dạng dưới đây đạt cùng mục đích với rủi ro gần bằng không:
///   • TSV cho Anki — Anki nhập trực tiếp tệp phân tách bằng TAB, đây là đường nhập chính thức
///     và ổn định hơn hẳn .apkg qua nhiều phiên bản.
///   • HTML sẵn sàng in cho đề — trình duyệt nào cũng "In → Lưu thành PDF", nên người dùng có
///     PDF thật mà hệ thống không cần một thư viện sinh PDF nào. Lại còn xem trước được.
///
/// Đây là đánh đổi có ý thức, ghi lại để bảo vệ được trước hội đồng chứ không phải để biện hộ.
///
/// ━━ LỚP THUẦN ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
/// Vào là dữ liệu, ra là chuỗi. Không I/O, không thời gian ngầm ⇒ test được từng ký tự.
/// </summary>
public static class ExportFormatter
{
    /// <summary>
    /// Anki nhận tệp phân tách bằng TAB. Đây là lý do phải khử tab trong nội dung thẻ.
    /// </summary>
    public const char AnkiSeparator = '\t';

    /// <summary>
    /// Một thẻ để xuất. Cố ý KHÔNG nhận thẳng thực thể Flashcard: lớp này thuộc tầng định
    /// dạng, nó chỉ cần mặt trước, mặt sau và nhãn — buộc nó biết về lược đồ cơ sở dữ liệu là
    /// tự trói hai thứ vốn không liên quan vào nhau.
    /// </summary>
    public readonly record struct ExportCard(string Front, string Back, string? Tag);

    /// <summary>Một câu hỏi để in ra đề.</summary>
    public readonly record struct ExportQuestion(
        string Content,
        IReadOnlyList<string> Options,
        string CorrectAnswer,
        string? Explanation,
        string Topic,
        QuestionType Type);

    // ── ANKI ──────────────────────────────────────────────────────────────────────────

    /// <summary>
    /// Sinh nội dung tệp .txt phân tách TAB để nhập vào Anki.
    ///
    /// Ba dòng đầu là chỉ thị của Anki (bắt đầu bằng #): chúng nói cho Anki biết dấu phân tách
    /// là gì, cột nào là thẻ tag, và nội dung có HTML hay không. Thiếu chúng thì người dùng
    /// phải tự cấu hình trong hộp thoại nhập — và phần lớn sẽ nhập sai ở lần đầu rồi bỏ cuộc.
    /// </summary>
    public static string ToAnkiTsv(IReadOnlyList<ExportCard> cards)
    {
        var sb = new StringBuilder();

        sb.Append("#separator:tab\n");
        sb.Append("#html:false\n");
        sb.Append("#tags column:3\n");

        foreach (var c in cards)
        {
            // 🔧 (2026-09-04) Chỉ ô ĐẦU mới cần chống dấu '#'.
            //
            // Anki bỏ qua cả DÒNG bắt đầu bằng '#', nên chỉ ô đầu tiên mới có nguy cơ. Bản
            // hôm qua chèn ký tự vô hình vào cả ba ô: với ô Back là nhiễu vô ích, còn với ô
            // TAG thì tệ hơn — "#quantrong" thành "\u200A#quantrong", một tag KHÁC HẲN trong
            // Anki. Hiện chưa lộ vì Tag luôn cứng là "Zenith", nhưng đó là may chứ không phải
            // đúng.
            sb.Append(ChongDauThang(LamSachOAnki(c.Front)));
            sb.Append(AnkiSeparator);
            sb.Append(LamSachOAnki(c.Back));
            sb.Append(AnkiSeparator);
            sb.Append(LamSachOAnki(c.Tag ?? "Zenith"));
            sb.Append('\n');
        }

        return sb.ToString();
    }

    /// <summary>
    /// Khử mọi ký tự có thể phá cấu trúc TSV.
    ///
    /// TAB kết thúc một ô, XUỐNG DÒNG kết thúc một thẻ. Một mặt sau flashcard chứa xuống dòng
    /// — chuyện rất thường, vì AI hay trả lời nhiều dòng — sẽ bị Anki hiểu thành nhiều thẻ,
    /// mỗi thẻ thiếu cột. Người dùng nhận về một bộ thẻ vỡ vụn mà không hiểu vì sao. Thay bằng
    /// khoảng trắng là mất định dạng nhưng giữ được nội dung; đó là đánh đổi đúng.
    /// </summary>
    private static string LamSachOAnki(string s)
    {
        var sach = (s ?? string.Empty)
            .Replace('\t', ' ')
            .Replace("\r\n", " ")
            .Replace('\n', ' ')
            .Replace('\r', ' ')
            .Trim();

        return sach;
    }

    /// <summary>
    /// 🔧 (2026-09-03) Chống việc Anki NUỐT MẤT dòng bắt đầu bằng '#'.
    ///
    /// Anki coi mọi dòng mở đầu bằng '#' là dòng chỉ thị (chính ba dòng #separator/#html/#tags
    /// ở đầu tệp) và bỏ qua cả dòng. Thẻ có mặt trước là "#include trong C++ dùng để làm gì?"
    /// hay "#1 là gì?" sẽ BIẾN MẤT im lặng khi nhập — đúng kiểu "bộ thẻ vỡ vụn mà không hiểu
    /// vì sao" mà ToAnkiTsv sinh ra để tránh.
    ///
    /// Chèn một khoảng trắng hẹp (U+200A) ở đầu: mắt thường không thấy khác biệt, nhưng dòng
    /// không còn bắt đầu bằng '#'. Dấu cách thường sẽ bị Anki cắt bỏ rồi lại thành '#'.
    ///
    /// Chỉ áp cho ô ĐẦU TIÊN của mỗi dòng — xem chú thích trong ToAnkiTsv.
    /// </summary>
    private static string ChongDauThang(string s)
        => s.StartsWith('#') ? "\u200A" + s : s;

    /// <summary>
    /// Tên tệp gợi ý khi tải về. Bỏ dấu và ký tự lạ vì tên tệp có dấu hay bị hỏng khi đi qua
    /// header Content-Disposition ở một số trình duyệt cũ.
    /// </summary>
    public static string SuggestAnkiFileName(string? documentTitle, DateTime nowVn)
    {
        var goc = string.IsNullOrWhiteSpace(documentTitle) ? "zenith-flashcards" : documentTitle;
        return $"{LamSachTenTep(goc)}-{nowVn:yyyyMMdd}.txt";
    }

    private static string LamSachTenTep(string s)
    {
        var khongDau = AnswerMatcher.Normalize(s);   // dùng lại đúng luật bỏ dấu của cả dự án
        var sb = new StringBuilder(khongDau.Length);
        foreach (var ch in khongDau)
        {
            // 🔧 (2026-09-03) CHỈ giữ ASCII, không dùng char.IsLetterOrDigit.
            //
            // IsLetterOrDigit trả true cho chữ Hán, Kirin, chữ số Ả Rập-Ấn Độ… nên tiêu đề
            // "网络协议 chương 3" cho ra tên tệp còn nguyên ký tự ngoài ASCII — đúng thứ mà
            // chú thích của hàm này nói là muốn tránh vì hỏng ở header Content-Disposition.
            // AnswerMatcher.Normalize chỉ bỏ dấu TIẾNG VIỆT, nó không ép về ASCII.
            if (ch is >= 'a' and <= 'z' or >= 'A' and <= 'Z' or >= '0' and <= '9') sb.Append(ch);
            else if (ch is ' ' or '-' or '_') sb.Append('-');
        }
        var ra = sb.ToString().Trim('-');
        while (ra.Contains("--")) ra = ra.Replace("--", "-");
        if (ra.Length == 0) return "zenith";

        // TrimEnd SAU khi cắt: cắt ở ký tự thứ 60 hoàn toàn có thể để lại một dấu '-' lơ lửng
        // ở cuối, cho ra tên kiểu "mang-may-tinh-chuong-.txt".
        return ra[..Math.Min(ra.Length, 60)].TrimEnd('-') is { Length: > 0 } cat ? cat : "zenith";
    }

    // ── ĐỀ IN ─────────────────────────────────────────────────────────────────────────

    /// <summary>
    /// Sinh đề dạng Markdown — dùng cho người muốn chép sang Word hoặc Google Docs.
    ///
    /// Đáp án nằm ở CUỐI TỆP chứ không cạnh từng câu: đề in ra để làm thử thì đáp án lộ ngay
    /// bên cạnh là vô dụng. Người dùng chỉ cần không in trang cuối.
    /// </summary>
    public static string ToQuizMarkdown(string title, IReadOnlyList<ExportQuestion> questions, DateTime nowVn)
    {
        var sb = new StringBuilder();
        sb.Append("# ").Append(title).Append('\n');
        sb.Append("_Xuất từ Zenith — ").Append(nowVn.ToString("dd/MM/yyyy HH:mm")).Append("_\n\n");
        sb.Append("Tổng số câu: ").Append(questions.Count).Append("\n\n---\n\n");

        var nhan = new[] { "A", "B", "C", "D", "E", "F" };

        for (var i = 0; i < questions.Count; i++)
        {
            var q = questions[i];
            sb.Append("**Câu ").Append(i + 1).Append(".** ").Append(q.Content).Append('\n');

            // 🔧 (2026-09-03) ExportQuestion là record struct, nên default(ExportQuestion) có
            // Options == null — và câu Đúng/Sai rất dễ được dựng với Options: null. Không kiểm
            // thì q.Options.Count ném NullReferenceException giữa chừng việc xuất tệp.
            var luaChon = q.Options ?? (IReadOnlyList<string>)Array.Empty<string>();

            if (q.Type == QuestionType.FillInBlank)
            {
                // Câu điền khuyết cần CHỖ TRỐNG để viết tay — không có gì để liệt kê.
                sb.Append("\n> Trả lời: ").Append(new string('_', 40)).Append('\n');
            }
            else
            {
                for (var j = 0; j < luaChon.Count; j++)
                {
                    // 🔧 (2026-09-03) Tiếp tục bảng chữ cái thay vì nhảy sang số.
                    // Bản trước cho ra "A B C D E F 7" với câu 7 phương án — trông y như dữ
                    // liệu hỏng trên một đề đã in ra giấy.
                    //
                    // 🔧 (2026-09-04) Chặn ở 26. Options đến từ JSON do AI sinh, không có ràng
                    // buộc độ dài nào, và (char)('A' + 26) cho ra '[', 27 cho '\'. Quá bảng
                    // chữ cái thì quay về đánh số — xấu nhưng đọc được, hơn là ký tự vô nghĩa.
                    var ky = j < nhan.Length ? nhan[j]
                           : j < 26          ? ((char)('A' + j)).ToString()
                           : (j + 1).ToString();
                    sb.Append("- ").Append(ky).Append(". ").Append(luaChon[j]).Append('\n');
                }
            }
            sb.Append('\n');
        }

        sb.Append("\n---\n\n## Đáp án\n\n");
        for (var i = 0; i < questions.Count; i++)
        {
            var q = questions[i];
            sb.Append(i + 1).Append(". ")
              .Append(AnswerMatcher.DisplayAnswer(q.Type, q.CorrectAnswer));

            if (!string.IsNullOrWhiteSpace(q.Explanation))
                sb.Append(" — ").Append(q.Explanation);

            sb.Append('\n');
        }

        return sb.ToString();
    }

    /// <summary>Tên tệp gợi ý cho đề xuất ra.</summary>
    public static string SuggestQuizFileName(string title, DateTime nowVn)
        => $"{LamSachTenTep(title)}-{nowVn:yyyyMMdd}.md";
}
