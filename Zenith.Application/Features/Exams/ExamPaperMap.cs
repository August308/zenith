using Zenith.Domain.Entities;
using Zenith.Domain.Enums;

namespace Zenith.Application.Features.Exams;

/// <summary>
/// 🆕 (2026-10-08, đợt 24) Cầu nối giữa THỰC THỂ của đề thi và các lớp luật thuần (trộn, chấm, phân tích,
/// in). Mỗi lớp luật nhận đúng phần dữ liệu nó cần dưới dạng record nhỏ; các phép đổi nằm cả ở đây để
/// "một câu trong đề được hiểu thế nào" chỉ có MỘT định nghĩa — ba controller không tự đổi ba kiểu.
/// </summary>
public static class ExamPaperMap
{
    /// <summary>Câu của đề theo đúng thứ tự đề gốc.</summary>
    public static List<ExamPaperItem> Ordered(IEnumerable<ExamPaperItem> items)
        => items.OrderBy(i => i.OrderIndex).ThenBy(i => i.CreatedAt).ThenBy(i => i.Id).ToList();

    /// <summary>Bản chụp một câu ngân hàng vào đề.</summary>
    public static ExamPaperItem Snapshot(BankQuestion q, Guid paperId, int orderIndex, double points) => new()
    {
        ExamPaperId = paperId,
        OrderIndex = orderIndex,
        BankQuestionId = q.Id,
        Topic = q.Topic,
        Level = q.Level,
        Type = q.Type,
        Content = q.Content,
        OptionsJson = q.OptionsJson,
        CorrectAnswer = q.CorrectAnswer,
        Explanation = q.Explanation,
        FixedOptionOrder = q.FixedOptionOrder,
        Points = points
    };

    /// <summary>
    /// Câu nào được đảo phương án: chỉ câu TRẮC NGHIỆM không bị khoá thứ tự. Đúng/Sai và điền khuyết
    /// không bao giờ — xem luật ① của ExamShuffler.
    /// </summary>
    public static List<ExamShuffler.ItemShape> Shapes(IEnumerable<ExamPaperItem> orderedItems)
        => orderedItems.Select(i =>
        {
            var soPhuongAn = i.Type == QuestionType.FillInBlank ? 0 : BankRules.ParseOptions(i.OptionsJson).Count;
            return new ExamShuffler.ItemShape(i.Id, soPhuongAn, i.Type == QuestionType.MultipleChoice && !i.FixedOptionOrder && soPhuongAn > 1);
        }).ToList();

    public static List<ExamGrading.KeyItem> GradingKey(IEnumerable<ExamPaperItem> orderedItems)
        => orderedItems.Select(i => new ExamGrading.KeyItem(i.Id, i.Type, BankRules.ParseOptions(i.OptionsJson), i.CorrectAnswer, i.Points)).ToList();

    public static List<ItemAnalysis.ItemKey> AnalysisKey(IEnumerable<ExamPaperItem> orderedItems)
        => orderedItems.Select(i =>
        {
            var phuongAn = i.Type == QuestionType.FillInBlank ? new List<string>() : BankRules.ParseOptions(i.OptionsJson);
            return new ItemAnalysis.ItemKey(i.Id, phuongAn, BankRules.CorrectIndex(phuongAn, i.CorrectAnswer));
        }).ToList();

    /// <summary>Đổi một bài làm đã chấm thành "phiếu" cho ItemAnalysis.</summary>
    public static ItemAnalysis.Sheet ToSheet(ExamGrading.Graded graded)
        => new(graded.Score, graded.Items.ToDictionary(x => x.Id, x => new ItemAnalysis.Answer(x.ChosenIndex, x.Answered, x.Correct)));

    public static List<ExamShuffler.PaperVersion> Versions(ExamPaper paper, IEnumerable<ExamPaperItem> orderedItems)
        => ExamShuffler.BuildAll(Shapes(orderedItems), paper.Seed, paper.VersionCount, paper.ShuffleQuestions, paper.ShuffleOptions);

    /// <summary>Mã câu → thứ tự phương án của một mã đề; dùng để đổi "vị trí hiển thị" về chỉ số gốc (ExamGrading.FromDisplayed).</summary>
    public static Dictionary<Guid, int[]> OptionOrders(ExamShuffler.PaperVersion version)
        => version.Items.GroupBy(x => x.ItemId).ToDictionary(g => g.Key, g => g.First().OptionOrder);

    public static ExamShuffler.PaperVersion VersionOf(ExamPaper paper, IEnumerable<ExamPaperItem> orderedItems, int versionNo)
        => ExamShuffler.Build(Shapes(orderedItems), paper.Seed, versionNo, paper.ShuffleQuestions, paper.ShuffleOptions);
}
