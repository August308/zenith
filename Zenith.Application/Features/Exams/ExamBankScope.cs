using Zenith.Domain.Entities;
using Zenith.Domain.Interfaces;

namespace Zenith.Application.Features.Exams;

/// <summary>Một "phạm vi" ngân hàng: ngân hàng riêng của người soạn (CourseId rỗng) hoặc ngân hàng của một khoá học.</summary>
public sealed record BankScopeOption(Guid? CourseId, string Label);

/// <summary>
/// 🆕 (2026-10-08, đợt 24) PHẠM VI ngân hàng câu hỏi và cách nạp kho — dùng chung cho ngân hàng câu hỏi và đề thi.
/// 🔧 (2026-11-23, đợt 43) Dời từ ExamAdminControllerBase (tầng Web) xuống đây để ExamAdminService dùng được.
///
/// Một ngân hàng thuộc về hoặc một KHOÁ HỌC (mọi Admin cùng soạn, CourseId khác rỗng) hoặc riêng NGƯỜI SOẠN
/// (CourseId rỗng, lọc theo OwnerId). Luật lọc đó phải giống hệt nhau ở mọi nơi đọc kho — trang ngân hàng đếm
/// "42 câu đã duyệt" mà trang tạo đề thấy 40 là lỗi không ai lần ra — nên nó nằm ở MỘT hàm (<see cref="LoadBankAsync"/>).
/// </summary>
public class ExamBankScope
{
    public const string MyBankLabel = "Ngân hàng riêng của tôi";

    private readonly IUnitOfWork _uow;
    public ExamBankScope(IUnitOfWork uow) { _uow = uow; }

    /// <summary>Mọi phạm vi: ngân hàng riêng + mỗi khoá học một mục (mọi Admin soạn chung ngân hàng khoá).</summary>
    public async Task<List<BankScopeOption>> ScopesAsync(CancellationToken ct)
    {
        var ds = new List<BankScopeOption> { new(null, MyBankLabel) };
        foreach (var c in (await _uow.Courses.GetAllAsync(ct)).OrderBy(c => c.Title))
            ds.Add(new BankScopeOption(c.Id, "Khoá: " + c.Title));
        return ds;
    }

    /// <summary>Nhãn của một phạm vi; null nếu khoá không tồn tại (controller trả 404).</summary>
    public async Task<string?> ScopeLabelAsync(Guid? courseId, CancellationToken ct)
    {
        if (courseId is not Guid ma) return MyBankLabel;
        var khoa = await _uow.Courses.GetByIdAsync(ma, ct);
        return khoa == null ? null : "Khoá: " + khoa.Title;
    }

    public async Task<List<BankQuestion>> LoadBankAsync(Guid me, Guid? courseId, CancellationToken ct)
    {
        var ds = courseId is Guid ma
            ? await _uow.BankQuestions.FindAsync(q => q.CourseId == ma, ct)
            : await _uow.BankQuestions.FindAsync(q => q.OwnerId == me && q.CourseId == null, ct);
        return ds.ToList();
    }

    /// <summary>Sửa được khi thuộc ngân hàng khoá (mọi Admin) hoặc là của chính mình.</summary>
    public static bool CanEdit(Guid me, Guid ownerId, Guid? courseId) => courseId.HasValue || ownerId == me;

    public static List<ExamBlueprint.PoolItem> ApprovedPool(IEnumerable<BankQuestion> bank)
        => bank.Where(q => q.Status == BankQuestionStatus.Approved)
               .Select(q => new ExamBlueprint.PoolItem(q.Id, q.Topic, q.Level)).ToList();

    /// <summary>Các chủ đề có trong kho (gộp cách viết khác nhau theo TopicKey), sắp theo bảng chữ cái tiếng Việt.</summary>
    public static List<string> TopicsOf(IEnumerable<BankQuestion> bank)
        => bank.GroupBy(q => BankRules.TopicKey(q.Topic))
               .Select(g => g.OrderBy(q => q.CreatedAt).First().Topic)
               .OrderBy(t => t, StringComparer.Create(new System.Globalization.CultureInfo("vi-VN"), true))
               .ToList();
}
