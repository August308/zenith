using Zenith.Application.Common.Interfaces;
using Zenith.Application.Features.Exams;
using Zenith.Domain.Entities;
using Zenith.Domain.Interfaces;
using Zenith.Web.Models;

namespace Zenith.Web.Controllers;

/// <summary>
/// 🆕 (2026-10-08, đợt 24) Phần dùng chung của hai controller quản trị ngân hàng câu hỏi và đề thi:
/// khái niệm PHẠM VI ngân hàng và cách nạp kho.
///
/// Một ngân hàng thuộc về hoặc một KHOÁ HỌC (mọi Admin cùng soạn, CourseId khác rỗng) hoặc riêng
/// NGƯỜI SOẠN (CourseId rỗng, lọc theo OwnerId). Luật lọc đó phải giống hệt nhau ở mọi nơi đọc kho —
/// trang ngân hàng đếm "42 câu đã duyệt" mà trang tạo đề thấy 40 là lỗi không ai lần ra — nên nó nằm
/// ở MỘT hàm (<see cref="LoadBankAsync"/>).
/// </summary>
public abstract class ExamAdminControllerBase : AdminControllerBase
{
    protected const string MyBankLabel = "Ngân hàng riêng của tôi";

    protected ExamAdminControllerBase(ICurrentUserService currentUser, IUnitOfWork uow) : base(currentUser, uow) { }

    protected Guid Me => CurrentUser.UserId!.Value;   // AdminControllerBase đã chắc chắn có người dùng

    protected async Task<List<BankScopeOption>> ScopesAsync(CancellationToken ct)
    {
        var ds = new List<BankScopeOption> { new(null, MyBankLabel) };
        foreach (var c in (await Uow.Courses.GetAllAsync(ct)).OrderBy(c => c.Title))
            ds.Add(new BankScopeOption(c.Id, "Khoá: " + c.Title));
        return ds;
    }

    /// <summary>Nhãn của một phạm vi; null nếu khoá học không tồn tại (đường dẫn gõ tay).</summary>
    protected async Task<string?> ScopeLabelAsync(Guid? courseId, CancellationToken ct)
    {
        if (courseId is not Guid ma) return MyBankLabel;
        var khoa = await Uow.Courses.GetByIdAsync(ma, ct);
        return khoa == null ? null : "Khoá: " + khoa.Title;
    }

    protected async Task<List<BankQuestion>> LoadBankAsync(Guid? courseId, CancellationToken ct)
    {
        var toi = Me;
        var ds = courseId is Guid ma
            ? await Uow.BankQuestions.FindAsync(q => q.CourseId == ma, ct)
            : await Uow.BankQuestions.FindAsync(q => q.OwnerId == toi && q.CourseId == null, ct);
        return ds.ToList();
    }

    /// <summary>Người đang đăng nhập có được sửa câu hỏi / đề này không: đồ của khoá học thì mọi Admin; đồ riêng thì chỉ chủ.</summary>
    protected bool CanEdit(Guid ownerId, Guid? courseId) => courseId.HasValue || ownerId == Me;

    protected static List<ExamBlueprint.PoolItem> ApprovedPool(IEnumerable<BankQuestion> bank)
        => bank.Where(q => q.Status == BankQuestionStatus.Approved)
               .Select(q => new ExamBlueprint.PoolItem(q.Id, q.Topic, q.Level)).ToList();

    /// <summary>Các chủ đề trong kho, gộp theo khoá không dấu (xem BankRules.TopicKey) và lấy cách viết gặp đầu tiên.</summary>
    protected static List<string> TopicsOf(IEnumerable<BankQuestion> bank)
        => bank.GroupBy(q => BankRules.TopicKey(q.Topic))
               .Select(g => g.OrderBy(q => q.CreatedAt).First().Topic)
               .OrderBy(t => t, StringComparer.Create(new System.Globalization.CultureInfo("vi-VN"), true))
               .ToList();
}
