using Zenith.Application.Features.Quizzes;
using Zenith.Domain.Entities;
using Zenith.Domain.Enums;

namespace Zenith.Application.Features.Exams;

/// <summary>
/// 🆕 (2026-10-08, đợt 24) MÔ HÌNH IN của một mã đề — thứ tự câu, chữ cái phương án và bảng đáp án ĐÃ
/// TÍNH XONG, dạng dữ liệu thuần. Ba nơi dùng chung đúng mô hình này:
///   • trang xem / in trên trình duyệt (Views/AdminExam/Print.cshtml),
///   • tệp Word (ExamDocxWriter ở tầng Infrastructure),
///   • trang làm bài của sinh viên (Views/Exam/Take.cshtml).
/// Vì cùng một nguồn nên "câu 7 mã 103" trên giấy, trên Word và trên màn hình thi là MỘT câu với MỘT
/// thứ tự phương án — không có bản thứ hai nào tự tính lại rồi lệch.
/// </summary>
public static class ExamPrintModel
{
    /// <summary><see cref="OriginalIndex"/>: chỉ số trong đề gốc — thứ được LƯU khi người thi chọn ô này. Trang làm bài không in nó ra (nó gửi vị trí hiển thị; xem ExamGrading.FromDisplayed).</summary>
    public sealed record PrintOption(char Letter, string Text, int OriginalIndex);

    public sealed record PrintQuestion(int Number, Guid ItemId, QuestionType Type, string Content, List<PrintOption> Options, double Points, string AnswerLabel);

    public sealed record PrintPaper(
        string Title, string? Subject, string Code, int VersionNo, int DurationMinutes,
        List<PrintQuestion> Questions, double TotalPoints);

    /// <summary>Một dòng của bảng đáp án tổng hợp: mã đề + đáp án từng câu theo thứ tự in của mã đó.</summary>
    public sealed record KeyRow(string Code, List<string> Answers);

    public static PrintPaper Build(ExamPaper paper, IReadOnlyList<ExamPaperItem> orderedItems, ExamShuffler.PaperVersion version)
    {
        var theoMa = orderedItems.ToDictionary(i => i.Id);
        var cauHoi = new List<PrintQuestion>(version.Items.Count);
        var so = 0;

        foreach (var vi in version.Items)
        {
            if (!theoMa.TryGetValue(vi.ItemId, out var item)) continue;
            so++;

            var goc = item.Type == QuestionType.FillInBlank ? new List<string>() : BankRules.ParseOptions(item.OptionsJson);
            var viTriDung = BankRules.CorrectIndex(goc, item.CorrectAnswer);

            var phuongAn = new List<PrintOption>(vi.OptionOrder.Length);
            for (var k = 0; k < vi.OptionOrder.Length; k++)
            {
                var chiSoGoc = vi.OptionOrder[k];
                if (chiSoGoc < 0 || chiSoGoc >= goc.Count) continue;
                phuongAn.Add(new PrintOption(ExamShuffler.Letter(phuongAn.Count), goc[chiSoGoc], chiSoGoc));
            }

            // Nhãn đáp án in trong bảng đáp án: chữ cái (theo thứ tự ĐÃ TRỘN của mã này) với trắc
            // nghiệm và đúng/sai; nguyên văn với điền khuyết.
            string nhan;
            if (item.Type == QuestionType.FillInBlank)
                nhan = AnswerMatcher.DisplayAnswer(QuestionType.FillInBlank, item.CorrectAnswer);
            else
            {
                var o = phuongAn.FirstOrDefault(x => x.OriginalIndex == viTriDung);
                nhan = o == null ? "?" : o.Letter.ToString();
            }

            cauHoi.Add(new PrintQuestion(so, item.Id, item.Type, item.Content, phuongAn, ExamGrading.EffectivePoints(item.Points), nhan));
        }

        return new PrintPaper(paper.Title, paper.Subject, version.Code, version.No, paper.DurationMinutes, cauHoi, cauHoi.Sum(c => c.Points));
    }

    public static List<KeyRow> KeyTable(IEnumerable<PrintPaper> papers)
        => papers.Select(p => new KeyRow(p.Code, p.Questions.Select(q => q.AnswerLabel).ToList())).ToList();

    /// <summary>Điểm mỗi câu quy về thang 10, để in "(0,25 điểm)" cạnh câu hỏi.</summary>
    public static double PointsOnScale(double points, double totalPoints)
        => totalPoints <= 0 ? 0 : Math.Round(points / totalPoints * ExamGrading.Scale, 2, MidpointRounding.AwayFromZero);
}
