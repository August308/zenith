using Zenith.Domain.Entities;
using Zenith.Domain.Enums;
using Zenith.Domain.Interfaces;

namespace Zenith.Application.Features.Courses;

/// <summary>
/// 🆕 (2026-09-12, đợt 10) Luật KHOÁ HỌC: ai được đọc tài liệu / làm quiz không phải của mình,
/// và kiểm dữ liệu form. Hàm thuần — có test — vì đây là chỗ một chữ sai là lộ đồ của người khác.
///
/// ━━ VÌ SAO TÁCH HÀM THUẦN KHỎI CHỖ TRA CƠ SỞ DỮ LIỆU ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
/// Hơn chục handler (đọc tài liệu, mục lục, ghi chú, đoạn trích, sinh thẻ, làm quiz, nộp bài…)
/// trước đây mỗi nơi tự viết <c>doc.UserId != userId</c>. Nếu mỗi nơi tự viết thêm luật khoá học
/// thì chắc chắn sẽ có nơi quên điều kiện "quiz đã duyệt chưa". Gom về MỘT hàm, test hết các ô
/// của bảng quyết định, rồi mọi handler gọi cùng hàm đó.
/// </summary>
public static class CourseRules
{
    public const int MaxTitle = 150;
    public const int MaxDescription = 1000;

    /// <summary>
    /// Bảng quyết định quyền ĐỌC một món đồ (tài liệu hoặc quiz):
    ///   • chủ sở hữu ⇒ luôn được;
    ///   • không thuộc khoá nào ⇒ chỉ chủ (đồ cá nhân, kể cả Admin cũng không xem — Admin giám sát
    ///     qua điểm số, không đọc tài liệu riêng của sinh viên);
    ///   • thuộc khoá: Admin ⇒ được (để duyệt); sinh viên ⇒ phải đã ghi danh, khoá đã mở, và món đồ
    ///     đã phát hành (tài liệu gắn vào khoá coi như phát hành; quiz phải được Admin duyệt).
    /// </summary>
    public static bool CanRead(bool isOwner, bool inCourse, bool isAdmin, bool enrolled, bool coursePublished, bool itemPublished)
    {
        if (isOwner) return true;
        if (!inCourse) return false;
        if (isAdmin) return true;
        return enrolled && coursePublished && itemPublished;
    }

    /// <summary>
    /// 🆕 (2026-09-13, đợt 11) Tiến độ khoá học = số quiz ĐÃ LÀM / tổng số quiz đã phát hành.
    ///
    /// Vì sao đếm quiz chứ không đếm cả tài liệu: "đã đọc tài liệu" là thứ không đo được trung
    /// thực (mở trang 2 giây cũng tính là đọc), còn nộp bài quiz là bằng chứng có thật. Thà một
    /// thước đo hẹp mà đúng, còn hơn một con số 80% không ai tin.
    ///
    /// Khoá chưa có quiz nào trả về 0 chứ không phải 100: "hoàn thành 100%" cho một khoá rỗng
    /// là lời khen sai, và nó sẽ hiện đúng vào lúc Admin còn đang soạn dở.
    /// </summary>
    public static int ProgressPercent(int doneQuizzes, int totalQuizzes)
    {
        if (totalQuizzes <= 0) return 0;
        var pt = (int)Math.Round(100.0 * Math.Clamp(doneQuizzes, 0, totalQuizzes) / totalQuizzes);
        return Math.Clamp(pt, 0, 100);
    }

    public static List<string> Validate(string? title, string? description)
    {
        var loi = new List<string>();
        if (string.IsNullOrWhiteSpace(title)) loi.Add("Tên khoá học không được để trống.");
        else if (title.Trim().Length > MaxTitle) loi.Add($"Tên khoá học tối đa {MaxTitle} ký tự.");
        if (description != null && description.Length > MaxDescription) loi.Add($"Mô tả tối đa {MaxDescription} ký tự.");
        return loi;
    }

    // ── Phần tra cơ sở dữ liệu: chỉ gom dữ kiện rồi hỏi CanRead ────────────────────────────

    public static Task<bool> CanReadDocumentAsync(IUnitOfWork uow, Document doc, Guid userId, CancellationToken ct = default)
        => CanReadAsync(uow, doc.UserId, doc.CourseId, itemPublished: true, userId, ct);

    public static Task<bool> CanReadQuizAsync(IUnitOfWork uow, Quiz quiz, Guid userId, CancellationToken ct = default)
        => CanReadAsync(uow, quiz.UserId, quiz.CourseId, quiz.IsPublished, userId, ct);

    /// <summary>
    /// 🔧 (2026-09-12, đợt 10) Quyền NỘP BÀI / làm lại câu sai — giống CanReadQuizAsync nhưng KHÔNG
    /// đòi quiz còn đang phát hành.
    ///
    /// ━━ VÌ SAO PHẢI KHÁC ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
    /// Người học đang làm dở câu 8/10 thì Admin bấm "Thu hồi" để sửa một câu sai chính tả. Nếu
    /// đường nộp bài cũng đòi IsPublished, bài đang làm biến mất với thông báo "Quiz không tồn
    /// tại" — mất công người học vì một thao tác của người khác, và không ai hiểu vì sao.
    /// Cờ phát hành để quyết định AI ĐƯỢC BẮT ĐẦU, không phải ai được nộp thứ mình đã bắt đầu.
    /// Quyền vẫn chặt: phải là chủ bài, hoặc Admin, hoặc sinh viên ĐANG ghi danh khoá đó.
    /// </summary>
    public static Task<bool> CanSubmitQuizAsync(IUnitOfWork uow, Quiz quiz, Guid userId, CancellationToken ct = default)
        => CanReadAsync(uow, quiz.UserId, quiz.CourseId, itemPublished: true, userId, ct);

    private static async Task<bool> CanReadAsync(IUnitOfWork uow, Guid ownerId, Guid? courseId, bool itemPublished, Guid userId, CancellationToken ct)
    {
        // Đường nhanh: đồ của chính mình hoặc đồ cá nhân của người khác — không cần tra thêm gì.
        // Đa số request rơi vào đây nên đa số request không tốn thêm truy vấn nào so với trước.
        if (ownerId == userId) return true;
        if (courseId is not Guid cid) return false;

        var course = await uow.Courses.GetByIdAsync(cid, ct);
        if (course == null) return false;   // khoá đã xoá mà cột CourseId chưa gỡ ⇒ coi như đồ cá nhân
        var user = await uow.Users.GetByIdAsync(userId, ct);
        var laAdmin = user is { IsActive: true, Role: UserRole.Admin };
        var daGhiDanh = !laAdmin && await uow.Enrollments.AnyAsync(e => e.CourseId == cid && e.UserId == userId, ct);
        return CanRead(false, true, laAdmin, daGhiDanh, course.IsPublished, itemPublished);
    }

    /// <summary>
    /// 🆕 (2026-10-07, đợt 23) Người này có được MỞ PHIÊN HỎI ĐÁP trên cả khoá học không.
    /// Cùng luật với đọc một tài liệu của khoá (Admin, hoặc đã ghi danh vào khoá đã phát hành) —
    /// đi qua chính <see cref="CanRead"/> để hai nơi không thể lệch nhau.
    /// </summary>
    public static async Task<bool> CanOpenCourseAsync(IUnitOfWork uow, Guid courseId, Guid userId, CancellationToken ct = default)
    {
        var course = await uow.Courses.GetByIdAsync(courseId, ct);
        if (course == null) return false;
        var user = await uow.Users.GetByIdAsync(userId, ct);
        var laAdmin = user is { IsActive: true, Role: UserRole.Admin };
        var daGhiDanh = !laAdmin && await uow.Enrollments.AnyAsync(e => e.CourseId == courseId && e.UserId == userId, ct);
        return CanRead(isOwner: false, inCourse: true, laAdmin, daGhiDanh, course.IsPublished, itemPublished: true);
    }
}
