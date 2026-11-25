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
    // 🔧 (2026-11-23, đợt 43) Phần thân đã dời xuống Application (ExamBankScope) để ExamAdminService dùng chung.
    // Lớp này chỉ còn chuyển tiếp cho AdminBankController, kèm "Me" của người đang đăng nhập.
    protected const string MyBankLabel = ExamBankScope.MyBankLabel;
    protected readonly ExamBankScope BankScope;

    protected ExamAdminControllerBase(ICurrentUserService currentUser, IUnitOfWork uow, ExamBankScope bankScope) : base(currentUser, uow)
    {
        BankScope = bankScope;
    }

    protected Guid Me => CurrentUser.UserId!.Value;   // AdminControllerBase đã chắc chắn có người dùng

    protected Task<List<BankScopeOption>> ScopesAsync(CancellationToken ct) => BankScope.ScopesAsync(ct);
    protected Task<string?> ScopeLabelAsync(Guid? courseId, CancellationToken ct) => BankScope.ScopeLabelAsync(courseId, ct);
    protected Task<List<BankQuestion>> LoadBankAsync(Guid? courseId, CancellationToken ct) => BankScope.LoadBankAsync(Me, courseId, ct);
    protected bool CanEdit(Guid ownerId, Guid? courseId) => ExamBankScope.CanEdit(Me, ownerId, courseId);
    protected static List<ExamBlueprint.PoolItem> ApprovedPool(IEnumerable<BankQuestion> bank) => ExamBankScope.ApprovedPool(bank);
    protected static List<string> TopicsOf(IEnumerable<BankQuestion> bank) => ExamBankScope.TopicsOf(bank);
}
