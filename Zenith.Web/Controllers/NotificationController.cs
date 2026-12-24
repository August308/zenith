using Microsoft.AspNetCore.Mvc;
using Zenith.Application.Common.Interfaces;
using Zenith.Application.Features.Notifications;
using Zenith.Application.Features.Reminders;
using Zenith.Application.Features.Quizzes;   // 🆕 (đợt 54.1) DailyChallengeRules
using Zenith.Application.Features.Quizzes.Commands;
using Zenith.Application.Common;   // VietnamTime
using Zenith.Domain.Interfaces;

namespace Zenith.Web.Controllers;

/// <summary>
/// 🆕 (2026-09-11, đợt 9) Nguồn dữ liệu cho chuông thông báo trên thanh điều hướng.
///
/// Controller chỉ GOM dữ liệu; mọi quyết định "báo gì, thứ tự nào, Id nào" nằm trong
/// <see cref="NotificationRules.Build"/> (hàm thuần, có test). Tách như vậy để luật thông báo
/// kiểm được mà không cần cơ sở dữ liệu — đúng quy ước của cả dự án.
///
/// Không tạo query handler riêng: đây là bốn lời gọi repository đơn giản, cùng lý do
/// ZenithControllerBase để lộ Uow cho FlashcardController.Review.
/// </summary>
public class NotificationController : ZenithControllerBase
{
    /// <summary>
    /// Chỉ xét quiz mới nhất. Mỗi quiz tốn một truy vấn đếm lượt làm, và chuông được gọi lại
    /// định kỳ — xét toàn bộ quiz của một người học lâu năm sẽ là hàng trăm truy vấn mỗi phút.
    /// Quiz cũ hơn cũng đã bị NotificationRules.UntriedQuizWindow loại nên không mất gì.
    /// </summary>
    private const int SoQuizXet = 10;

    private readonly Zenith.Application.Common.FeatureFlags _tinhNang;

    // 🔧 (2026-12-13, đợt 54) Nhận công tắc nhóm chức năng: tắt nhóm game ⇒ chuông không nhắc "Thử thách hôm nay".
    public NotificationController(ICurrentUserService currentUser, IUnitOfWork uow, Zenith.Application.Common.FeatureFlags tinhNang)
        : base(currentUser, uow)
    {
        _tinhNang = tinhNang;
    }

    [HttpGet]
    public async Task<IActionResult> List(CancellationToken ct)
    {
        if (CurrentUser.UserId is not Guid userId) return Unauthorized();

        var due = await Uow.Flashcards.CountDueAsync(userId, ct);

        var challengeId = _tinhNang.Gamification
            ? await GenerateDailyChallengeCommandHandler.FindActiveChallengeQuizIdAsync(Uow, userId, ct)
            : null;
        var challengeDone = false;
        if (challengeId is Guid cid)
            challengeDone = (await Uow.Quizzes.GetAttemptsAsync(userId, cid, ct)).Count > 0;

        var docs = (await Uow.Documents.GetByUserIdAsync(userId, ct))
            .Select(d => new NotificationRules.DocInfo(d.Id, d.Title, (int)d.Status, d.ErrorMessage, d.UpdatedAt))
            .ToList();

        // 🔧 (2026-09-19) MỘT truy vấn cho cả nhóm quiz, thay vì một truy vấn MỖI quiz.
        //
        // Vòng lặp cũ gọi GetAttemptsAsync mười lần — đúng dạng N+1. Nó nằm trên đường chuông
        // thông báo mà zenith.js gọi lại theo chu kỳ, nên với một lớp đang học cùng lúc thì
        // riêng việc vẽ một con số trên chuông đã sinh ra hàng nghìn truy vấn mỗi phút.
        // GetAttemptsByUserForQuizzesAsync đã có sẵn từ đợt 10, chỉ là chỗ này chưa dùng.
        // 🔧 (2026-12-13, đợt 54.1) Bỏ bài "Thử thách ngày" TRƯỚC khi cắt 10. NotificationRules đằng nào cũng không nhắc
        // chúng; cắt trước thì job sinh một bài mỗi sáng, mười ngày sau mười chỗ toàn là thử thách và quiz thật người học
        // vừa tạo không bao giờ được nhắc.
        var quizCuaToi = (await Uow.Quizzes.GetByUserIdAsync(userId, ct))
            .Where(q => !DailyChallengeRules.IsChallengeTitle(q.Title))
            .Take(SoQuizXet).ToList();
        var idQuiz = quizCuaToi.Select(q => q.Id).ToList();
        var daLamSet = idQuiz.Count == 0
            ? new HashSet<Guid>()
            : (await Uow.Quizzes.GetAttemptsByUserForQuizzesAsync(userId, idQuiz, ct))
                .Select(a => a.QuizId).ToHashSet();
        var quizzes = quizCuaToi
            .Select(q => new NotificationRules.QuizInfo(q.Id, q.Title, q.CreatedAt, daLamSet.Contains(q.Id)))
            .ToList();

        // 🆕 Lịch học người dùng tự đặt: tới giờ ⇒ "⏰ Đến giờ học", sắp tới ⇒ "🗓 Sắp tới".
        var nowUtc = DateTime.UtcNow;
        // 🔧 (2026-12-24, đợt 61) Lịch học là mục phụ: khi ẩn thì chuông không nhắc, vì bấm vào sẽ gặp trang 404.
        var lich = !_tinhNang.Extras
            ? new List<ReminderRules.ReminderInfo>()
            : (await Uow.StudyReminders.GetActiveByUserAsync(userId, ct))
                .Select(r => new ReminderRules.ReminderInfo(r.Id, r.Title, r.Url, r.DueAtUtc, r.Repeat))
                .ToList();
        var thongBaoLich = ReminderRules.ToNotifications(lich, nowUtc, VietnamTime.FromUtc);

        // 🆕 (2026-09-12, đợt 10) Cảnh báo của Admin trong 7 ngày gần nhất (chưa đọc đứng đầu).
        var tuNgay = nowUtc - Zenith.Application.Features.Admin.MonitorRules.AlertBellWindow;
        var canhBao = (await Uow.StudentAlerts.FindAsync(x => x.ToUserId == userId && x.CreatedAt >= tuNgay, ct))
            .Select(x => new Zenith.Application.Features.Admin.MonitorRules.AlertInfo(x.Id, x.Title, x.Body, x.ActionUrl, x.CreatedAt, x.ReadAtUtc != null))
            .ToList();
        // 🆕 (2026-09-12, đợt 10) Hộp thư: sinh viên thấy thư có trả lời mới của mình; Admin thấy
        // thư sinh viên đang chờ (hộp chung của cả nhóm Admin). Cắt 5 để hộp thư đông không đẩy
        // mọi thông báo khác ra khỏi chuông.
        var thuChuaDoc = IsAdmin
            ? await Uow.SupportThreads.FindAsync(t => t.AdminUnread, ct)
            : await Uow.SupportThreads.FindAsync(t => t.UserId == userId && t.UserUnread, ct);
        var thongBaoThu = Zenith.Application.Features.Support.SupportRules.UnreadToNotifications(
            thuChuaDoc.OrderByDescending(t => t.LastMessageAtUtc).Take(5)
                .Select(t => new Zenith.Application.Features.Support.SupportRules.ThreadInfo(t.Id, t.Subject, t.Kind, t.LastMessageAtUtc)).ToList(),
            IsAdmin);
        var ngoai = thongBaoLich.Concat(Zenith.Application.Features.Admin.MonitorRules.AlertsToNotifications(canhBao, nowUtc)).Concat(thongBaoThu).ToList();

        var items = NotificationRules.Build(due, challengeId, challengeDone, docs, quizzes, nowUtc, VietnamTime.Now, ngoai);

        // Tên thuộc tính viết thường để khớp quy ước JSON mặc định của ASP.NET Core và cách
        // thien-dinh.js đọc (item.id, item.title…). Kind trả dạng chữ để JS không phải nhớ số.
        return Json(items.Select(i => new
        {
            id = i.Id,
            kind = i.Kind.ToString(),
            icon = i.Icon,
            title = i.Title,
            body = i.Body,
            url = i.Url,
            at = i.AtUtc
        }));
    }
}
