using Zenith.Application.Features.Courses;
using Microsoft.AspNetCore.Mvc;
using Zenith.Application.Common.Interfaces;
using Zenith.Domain.Entities;
using Zenith.Domain.Enums;
using Zenith.Domain.Interfaces;
using Zenith.Domain.Interfaces.Repositories;   // 🆕 (đợt 45) CourseCatalogCounts
using Zenith.Web.Models;

namespace Zenith.Web.Controllers;

/// <summary>
/// 🆕 (2026-09-12, đợt 10) Khoá học phía SINH VIÊN: danh mục, trang khoá, ghi danh / rời khoá.
/// Đọc tài liệu và làm quiz đi qua đúng trang Tài liệu / Quiz sẵn có — CourseRules trong các
/// handler đó quyết định có cho vào hay không, controller này chỉ dẫn đường.
/// </summary>
public class CourseController : ZenithControllerBase
{
    public CourseController(ICurrentUserService currentUser, IUnitOfWork uow) : base(currentUser, uow) { }

    public async Task<IActionResult> Index(CancellationToken ct)
    {
        if (CurrentUser.UserId is not Guid userId) return RedirectToAction("Login", "Auth");
        // Admin thấy cả khoá nháp (để xem trước giao diện sinh viên); sinh viên chỉ thấy khoá đã mở.
        var courses = (await Uow.Courses.GetAllAsync(ct)).Where(c => c.IsPublished || IsAdmin).OrderBy(c => c.Title).ToList();
        // 🔧 (2026-11-25, đợt 45) Đếm tài liệu và học viên bằng GROUP BY trong SQL (ICourseRepository.GetCatalogCountsAsync)
        // thay vì tải cả bảng Enrollments của MỌI người dùng và mọi tài liệu khoá học kèm các cột JSON lớn chỉ để đếm.
        // Ghi danh của chính người xem: hỏi đúng các dòng của người đó.
        var soLieu = await Uow.Courses.GetCatalogCountsAsync(ct);
        var quizzes = await Uow.Quizzes.FindAsync(q => q.CourseId != null && q.IsActive && q.IsPublished, ct);
        var cuaToi = (await Uow.Enrollments.FindAsync(e => e.UserId == userId, ct)).Select(e => e.CourseId).ToHashSet();

        // Bài khoá học người xem ĐÃ làm. 🔧 (đợt 45) Dùng bản tóm tắt theo quiz (một dòng mỗi quiz, không kéo
        // AnswersJson) thay cho toàn bộ lượt làm — trang chỉ cần biết "đã làm hay chưa".
        var tomTat = await Uow.Quizzes.GetAttemptSummariesAsync(userId, ct);
        var quizDaLam = quizzes.Select(q => q.Id).Where(tomTat.ContainsKey).ToHashSet();

        var rows = courses.Select(c =>
            {
                var so = soLieu.TryGetValue(c.Id, out var x) ? x : new CourseCatalogCounts(0, 0);
                return new CourseCardVm(c.Id, c.Title, c.Description, c.IsPublished,
                    so.Documents, quizzes.Count(q => q.CourseId == c.Id), 0,
                    so.Students, cuaToi.Contains(c.Id),
                    quizzes.Count(q => q.CourseId == c.Id && quizDaLam.Contains(q.Id)));
            })
            // Khoá đã ghi danh đứng đầu: vào trang này thường là để HỌC TIẾP, không phải để tìm khoá mới.
            .OrderByDescending(r => r.IsEnrolled).ThenBy(r => r.Title).ToList();
        return View(rows);
    }

    public async Task<IActionResult> Detail(Guid id, CancellationToken ct)
    {
        if (CurrentUser.UserId is not Guid userId) return RedirectToAction("Login", "Auth");
        var c = await Uow.Courses.GetByIdAsync(id, ct);
        if (c == null || (!c.IsPublished && !IsAdmin)) return NotFound();

        var daGhiDanh = await Uow.Enrollments.AnyAsync(e => e.CourseId == id && e.UserId == userId, ct);
        var docs = (await Uow.Documents.FindAsync(d => d.CourseId == id && d.Status == DocumentStatus.Ready, ct)).OrderBy(d => d.Title).ToList();
        var quizzes = (await Uow.Quizzes.FindAsync(q => q.CourseId == id && q.IsActive && q.IsPublished, ct)).OrderBy(q => q.CreatedAt).ToList();

        // Điểm cao nhất + số lượt của CHÍNH người xem trên từng quiz — chỉ tải lượt làm của một
        // người trên đúng các quiz này, không kéo cả bảng QuizAttempts.
        var quizIds = quizzes.Select(q => q.Id).ToList();
        var luot = quizIds.Count == 0 ? new List<QuizAttempt>()
            : (await Uow.Quizzes.GetAttemptsByUserForQuizzesAsync(userId, quizIds, ct)).ToList();

        // 🆕 (2026-09-13, đợt 12) ĐỀ THI CUỐI KHOÁ tách khỏi danh sách quiz thường: nó là bài
        // tính điểm tổng kết, có bảng xếp hạng riêng, không nên nằm lẫn giữa các bài ôn tập.
        // MỚI NHẤT, không phải cái đầu tiên: Admin dựng lại đề thì bản cũ vẫn nằm trong danh sách
        // (đã thu hồi hoặc gỡ), và hiện bản cũ nghĩa là đề mới không bao giờ tới tay sinh viên.
        var deCuoiKhoa = quizzes.Where(q => q.IsMockExam).OrderByDescending(q => q.CreatedAt).FirstOrDefault();
        var quizThuong = quizzes.Where(q => !q.IsMockExam).ToList();

        var bangXep = new List<Zenith.Application.Features.Courses.CourseExamRules.Row>();
        int? thuHang = null;
        if (deCuoiKhoa != null)
        {
            var moiLuot = await Uow.Quizzes.GetAttemptsForQuizzesAsync(new[] { deCuoiKhoa.Id }, ct);
            var ids = moiLuot.Select(a => a.UserId).Distinct().ToList();
            var ten = ids.Count == 0
                ? new Dictionary<Guid, string>()
                : (await Uow.Users.FindAsync(u => ids.Contains(u.Id), ct)).ToDictionary(u => u.Id, u => u.FullName);
            bangXep = Zenith.Application.Features.Courses.CourseExamRules.Leaderboard(moiLuot, ten, userId);
            thuHang = Zenith.Application.Features.Courses.CourseExamRules.RankOf(moiLuot, userId);
        }

        return View(new CourseDetailVm
        {
            FinalExam = deCuoiKhoa == null ? null : CourseQuizInfo.From(deCuoiKhoa),
            Leaderboard = bangXep,
            MyRank = thuHang,
            Course = CourseInfo.From(c),
            IsEnrolled = daGhiDanh,
            IsAdmin = IsAdmin,
            Documents = docs.Select(CourseDocumentInfo.From).ToList(),
            Quizzes = quizThuong.Select(q =>
            {
                var cua = luot.Where(a => a.QuizId == q.Id).ToList();
                return (CourseQuizInfo.From(q), cua.Count == 0 ? (int?)null : cua.Max(a => a.Score), cua.Count);
            }).ToList(),
            StudentCount = await Uow.Enrollments.CountAsync(e => e.CourseId == id, ct)
        });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Enroll(Guid id, CancellationToken ct)
    {
        if (CurrentUser.UserId is not Guid userId) return RedirectToAction("Login", "Auth");
        var c = await Uow.Courses.GetByIdAsync(id, ct);
        if (c == null || !c.IsPublished) return NotFound();
        if (!await Uow.Enrollments.AnyAsync(e => e.CourseId == id && e.UserId == userId, ct))
        {
            await Uow.Enrollments.AddAsync(new Enrollment { CourseId = id, UserId = userId }, ct);
            await Uow.ActivityLogs.LogAsync(userId, $"CourseEnroll:{id}", null, ct);
            try { await Uow.SaveChangesAsync(ct); }
            // Hai request ghi danh chạy song song (bấm đúp) cùng qua bước AnyAsync; chỉ mục duy nhất
            // chặn bản thứ hai ⇒ coi như đã ghi danh, không phải trang lỗi 500.
            catch (Microsoft.EntityFrameworkCore.DbUpdateException)
            {
                // Cả lô bị huỷ nên dòng nhật ký cũng mất theo. Dọn theo dõi rồi HỎI LẠI cơ sở dữ
                // liệu: nếu bản ghi danh đã có thật (do request song song vừa lưu) thì đúng là lỗi
                // trùng — ghi lại nhật ký và đi tiếp. Nếu KHÔNG có, đây là lỗi khác (mất kết nối,
                // ràng buộc khác) và phải để nó nổ ra, không được báo "Đã ghi danh" giả.
                Uow.ClearTracking();
                if (!await Uow.Enrollments.AnyAsync(e => e.CourseId == id && e.UserId == userId, ct)) throw;
                await Uow.ActivityLogs.LogAsync(userId, $"CourseEnroll:{id}", null, ct);
                await Uow.SaveChangesAsync(ct);
            }
        }
        TempData["Success"] = $"Đã ghi danh \"{c.Title}\". Chúc bạn học tốt!";
        return RedirectToAction(nameof(Detail), new { id });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Leave(Guid id, CancellationToken ct)
    {
        if (CurrentUser.UserId is not Guid userId) return RedirectToAction("Login", "Auth");
        var e = await Uow.Enrollments.FirstOrDefaultAsync(x => x.CourseId == id && x.UserId == userId, ct);
        if (e != null)
        {
            await Uow.Enrollments.DeleteAsync(e, ct);
            await Uow.SaveChangesAsync(ct);
        }
        // Rời khoá KHÔNG xoá lượt làm bài: điểm vẫn là lịch sử học thật của người đó, và nếu ghi danh
        // lại thì tiếp tục được. Chỉ quyền đọc tài liệu / làm quiz mới bị thu lại.
        TempData["Success"] = "Đã rời khoá học. Điểm các bài đã làm vẫn được giữ.";
        return RedirectToAction(nameof(Index));
    }
}
