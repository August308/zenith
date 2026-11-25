using Zenith.Application.Features.Admin.Queries;
using Microsoft.AspNetCore.Mvc;
using Zenith.Application.Common.Interfaces;
using Zenith.Application.Features.Admin;
using Zenith.Domain.Enums;
using Zenith.Domain.Interfaces;

namespace Zenith.Web.Controllers;

/// <summary>
/// 🆕 (2026-09-11, đợt 10) Trang quản trị: tổng quan (dashboard giám sát — giai đoạn 3) và
/// quản lý người dùng. Mọi luật "được phép hay không" nằm ở AdminRules (có test).
/// </summary>
[Route("admin")]
public class AdminController : AdminControllerBase
{
    // 🆕 (2026-09-20, đợt 17) Thêm INotificationService để đẩy cảnh báo realtime — xem SendAlert.
    private readonly Zenith.Application.Common.Interfaces.INotificationService _notify;
    private readonly GetAdminUsersQueryHandler _users;

    public AdminController(ICurrentUserService currentUser, IUnitOfWork uow,
        Zenith.Application.Common.Interfaces.INotificationService notify, GetAdminUsersQueryHandler users) : base(currentUser, uow)
    {
        _notify = notify;
        _users = users;
    }

    /// <summary>
    /// 🔧 (2026-11-23, đợt 43) ĐẾM trên SQL (COUNT) thay vì tải cả bảng Users về rồi đếm trong bộ nhớ. Con số này
    /// là đầu vào của AdminRules ("luôn còn ít nhất một Admin hoạt động") nên phải đếm lại NGAY lúc đổi quyền.
    /// </summary>
    private Task<int> DemAdminDangHoatDongAsync(CancellationToken ct)
        => Uow.Users.CountAsync(u => u.Role == UserRole.Admin && u.IsActive, ct);

    [HttpGet("users")]
    public async Task<IActionResult> Users(string? q = null, int page = 1, CancellationToken ct = default)
    {
        // 🔧 (2026-11-23, đợt 43) Lọc + phân trang ở cơ sở dữ liệu, view nhận DTO — xem GetAdminUsersQuery.
        var kq = await _users.HandleAsync(new GetAdminUsersQuery { Query = q, Page = page }, ct);
        ViewBag.MeId = CurrentUser.UserId;
        return View(kq.Data);
    }

    [HttpPost("users/{id:guid}/role")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> SetRole(Guid id, bool makeAdmin, CancellationToken ct)
    {
        var target = await Uow.Users.GetByIdAsync(id, ct);
        if (target == null) return NotFound();
        var soAdmin = await DemAdminDangHoatDongAsync(ct);

        var loi = AdminRules.CheckRoleChange(CurrentUser.UserId!.Value, id, target.Role == UserRole.Admin, makeAdmin, target.IsActive, soAdmin);
        if (loi != null) { TempData["Error"] = loi; return RedirectToAction(nameof(Users)); }

        target.Role = makeAdmin ? UserRole.Admin : UserRole.Student;
        await Uow.Users.UpdateAsync(target, ct);
        await Uow.ActivityLogs.LogAsync(CurrentUser.UserId!.Value, $"AdminSetRole:{id}:{target.Role}", null, ct);
        await Uow.SaveChangesAsync(ct);
        TempData["Success"] = makeAdmin ? $"Đã cấp quyền Admin cho {target.FullName}." : $"Đã thu quyền Admin của {target.FullName}.";
        return RedirectToAction(nameof(Users));
    }

    [HttpPost("users/{id:guid}/active")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> SetActive(Guid id, bool makeActive, CancellationToken ct)
    {
        var target = await Uow.Users.GetByIdAsync(id, ct);
        if (target == null) return NotFound();
        var soAdmin = await DemAdminDangHoatDongAsync(ct);

        var loi = AdminRules.CheckActiveChange(CurrentUser.UserId!.Value, id, target.Role == UserRole.Admin, makeActive, target.IsActive, soAdmin);
        if (loi != null) { TempData["Error"] = loi; return RedirectToAction(nameof(Users)); }

        target.IsActive = makeActive;
        // Khoá thì huỷ luôn refresh token: không huỷ thì trình duyệt cũ vẫn xin được access token
        // mới ở lượt tự làm mới 50 phút một lần (startTokenAutoRefresh trong zenith.js).
        if (!makeActive) { target.RefreshToken = null; target.RefreshTokenExpiry = null; }
        await Uow.Users.UpdateAsync(target, ct);
        await Uow.ActivityLogs.LogAsync(CurrentUser.UserId!.Value, $"AdminSetActive:{id}:{makeActive}", null, ct);
        await Uow.SaveChangesAsync(ct);
        TempData["Success"] = makeActive ? $"Đã mở khoá {target.FullName}." : $"Đã khoá {target.FullName}.";
        return RedirectToAction(nameof(Users));
    }

    // ── 🆕 (2026-09-12, đợt 10) BẢNG GIÁM SÁT ─────────────────────────────────────────────────

    /// <summary>
    /// Giám sát một khoá: điểm từng quiz, chủ đề yếu từng sinh viên, chuyên cần.
    ///
    /// ━━ VÌ SAO GOM DỮ LIỆU MỘT LẦN RỒI TÍNH TRONG BỘ NHỚ ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
    /// Cách "mỗi sinh viên một truy vấn" là N+1: lớp 60 người = 60 × (lượt làm + nhật ký) ≈ 120
    /// truy vấn cho một lần mở trang. Ở đây là bốn truy vấn cố định (quiz của khoá, ghi danh +
    /// người dùng, lượt làm trên các quiz đó, nhật ký 7 ngày) bất kể lớp đông cỡ nào; phần chia
    /// theo người làm trong bộ nhớ, và phân tích điểm yếu dùng lại đúng BuildReport của trang
    /// Điểm yếu — Admin và sinh viên nhìn cùng một con số.
    /// </summary>
    [HttpGet("")]
    public async Task<IActionResult> Index(Guid? course = null, CancellationToken ct = default)
    {
        var nowUtc = DateTime.UtcNow;
        var vm = new Zenith.Web.Models.AdminMonitorVm
        {
            Courses = (await Uow.Courses.GetAllAsync(ct)).OrderByDescending(c => c.IsPublished).ThenBy(c => c.Title)
                .Select(Zenith.Application.Features.Courses.CourseInfo.From).ToList()
        };
        vm.Selected = course is Guid cid ? vm.Courses.FirstOrDefault(c => c.Id == cid) : vm.Courses.FirstOrDefault();

        if (vm.Selected != null)
        {
            var khoa = vm.Selected.Id;
            var quizzes = (await Uow.Quizzes.FindAsync(q => q.CourseId == khoa && q.IsActive, ct)).OrderBy(q => q.CreatedAt).ToList();
            var quizIds = quizzes.Select(q => q.Id).ToList();
            var daPhatHanh = quizzes.Where(q => q.IsPublished).Select(q => q.Id).ToHashSet();
            var attempts = quizIds.Count == 0 ? new List<Zenith.Domain.Entities.QuizAttempt>()
                : (await Uow.Quizzes.GetAttemptsForQuizzesAsync(quizIds, ct)).ToList();

            var ghiDanh = (await Uow.Enrollments.FindAsync(e => e.CourseId == khoa, ct)).Select(e => e.UserId).Distinct().ToList();
            // Chỉ giữ lượt làm của người ĐANG ghi danh: lượt thử của chính Admin và của người đã
            // rời khoá vẫn nằm trong bảng, cộng vào thì "điểm trung bình lớp" không còn là của lớp.
            var dsGhiDanh = ghiDanh.ToHashSet();
            attempts = attempts.Where(a => dsGhiDanh.Contains(a.UserId)).ToList();
            var users = ghiDanh.Count == 0 ? new List<Zenith.Domain.Entities.User>()
                : (await Uow.Users.FindAsync(u => ghiDanh.Contains(u.Id), ct)).ToList();

            // Nhật ký 7 ngày của đúng các sinh viên này — đủ cho "lần hoạt động cuối" (bù bằng
            // LastLogin khi không có nhật ký) và số ngày học trong tuần.
            var tuan = nowUtc.AddDays(-7);
            var logs = ghiDanh.Count == 0 ? new List<Zenith.Domain.Entities.UserActivityLog>()
                : (await Uow.ActivityLogs.FindAsync(l => ghiDanh.Contains(l.UserId) && l.Timestamp >= tuan, ct)).ToList();
            var chuaDoc = ghiDanh.Count == 0 ? new List<Zenith.Domain.Entities.StudentAlert>()
                : (await Uow.StudentAlerts.FindAsync(a => ghiDanh.Contains(a.ToUserId) && a.ReadAtUtc == null, ct)).ToList();

            // 🔧 (2026-09-19) LẬP CHỈ MỤC MỘT LẦN thay vì quét lại cả danh sách trong mỗi vòng lặp.
            //
            // Trang này vốn chỉ chạy 4 truy vấn — phần đó đúng. Nhưng sau đó nó lọc "attempts"
            // một lần cho MỖI quiz và một lần cho MỖI sinh viên. Với một lớp 200 sinh viên và
            // 50.000 lượt làm bài thì đó là 200 × 50.000 = mười triệu lượt so sánh mỗi lần mở
            // trang, cho cả hai vòng. ToLookup dựng chỉ mục một lần rồi tra O(1).
            var theoQuiz = attempts.ToLookup(a => a.QuizId);
            var theoNguoi = attempts.ToLookup(a => a.UserId);
            var logTheoNguoi = logs.ToLookup(l => l.UserId);
            var chuaDocTheoNguoi = chuaDoc.ToLookup(a => a.ToUserId);

            vm.Quizzes = quizzes.Select(q =>
            {
                var cua = theoQuiz[q.Id].ToList();
                return new Zenith.Web.Models.AdminMonitorVm.QuizRow(q.Id, q.Title, q.IsPublished, cua.Count,
                    cua.Select(a => a.UserId).Distinct().Count(), MonitorRules.AverageBestScore(cua.Select(a => (a.UserId, a.Score))));
            }).ToList();

            foreach (var u in users)
            {
                var cuaU = theoNguoi[u.Id].OrderByDescending(a => a.CompletedAt).ToList();
                var logU = logTheoNguoi[u.Id].ToList();
                DateTime? cuoi = logU.Count > 0 ? logU.Max(l => l.Timestamp) : null;
                if (u.LastLogin is DateTime ll && (cuoi == null || ll > cuoi)) cuoi = ll;
                if (cuaU.Count > 0 && (cuoi == null || cuaU[0].CompletedAt > cuoi)) cuoi = cuaU[0].CompletedAt;

                var report = Zenith.Application.Features.Analysis.Queries.GetWeaknessReportQueryHandler.BuildReport(cuaU);
                // Điểm trung bình của MỘT sinh viên = trung bình điểm cao nhất ở từng quiz đã làm.
                var bestTheoQuiz = cuaU.GroupBy(a => a.QuizId).Select(g => g.Max(a => a.Score)).ToList();
                vm.Students.Add(new Zenith.Web.Models.AdminMonitorVm.StudentRow(
                    u.Id, u.FullName, u.Email, cuoi, MonitorRules.AttendanceOf(cuoi, nowUtc),
                    logU.Select(l => Zenith.Application.Common.VietnamTime.FromUtc(l.Timestamp).Date).Distinct().Count(),
                    cuaU.Where(a => daPhatHanh.Contains(a.QuizId)).Select(a => a.QuizId).Distinct().Count(), daPhatHanh.Count,
                    bestTheoQuiz.Count == 0 ? null : Math.Round(bestTheoQuiz.Average(), 1),
                    MonitorRules.WeakTopics(report), chuaDocTheoNguoi[u.Id].Count()));
            }
            // Người cần chú ý nhất lên đầu: vắng trước, rồi điểm thấp (chưa làm bài coi như thấp nhất).
            vm.Students = vm.Students.OrderByDescending(s => s.Attendance).ThenBy(s => s.AverageBest ?? -1).ThenBy(s => s.Name).ToList();
            vm.TotalStudents = vm.Students.Count;
            vm.ActiveStudents = vm.Students.Count(s => s.Attendance == MonitorRules.Attendance.Active);
            vm.AbsentStudents = vm.Students.Count(s => s.Attendance == MonitorRules.Attendance.Absent);
            vm.CourseAverage = MonitorRules.AverageBestScore(attempts.Where(a => daPhatHanh.Contains(a.QuizId)).Select(a => (a.UserId, a.Score)));
        }

        var thang = nowUtc.AddDays(-30);
        var ganDay = (await Uow.StudentAlerts.FindAsync(a => a.CreatedAt >= thang, ct)).OrderByDescending(a => a.CreatedAt).Take(15).ToList();
        var tenIds = ganDay.Select(a => a.ToUserId).Distinct().ToList();
        var ten = tenIds.Count == 0 ? new Dictionary<Guid, string>()
            : (await Uow.Users.FindAsync(u => tenIds.Contains(u.Id), ct)).ToDictionary(u => u.Id, u => u.FullName);
        vm.RecentAlerts = ganDay.Select(a => new Zenith.Web.Models.AdminMonitorVm.AlertRow(a.Id, ten.GetValueOrDefault(a.ToUserId, "(đã xoá)"), a.Title, a.CreatedAt, a.ReadAtUtc)).ToList();

        return View(vm);
    }

    /// <summary>
    /// 🆕 (2026-09-13, đợt 11) Xuất bảng điểm lớp ra CSV (mở được bằng Excel).
    ///
    /// Dùng lại ĐÚNG hàm dựng bảng của trang giám sát (Index) thay vì truy vấn lại theo cách
    /// riêng: hai đường tính điểm là hai luật, và rồi tệp tải về sẽ lệch với con số trên màn
    /// hình mà không ai biết bên nào đúng. Vì vậy hàm này gọi Index để lấy y nguyên ViewModel.
    /// </summary>
    [HttpGet("export")]
    public async Task<IActionResult> Export(Guid? course = null, CancellationToken ct = default)
    {
        var vm = (await Index(course, ct) as ViewResult)?.Model as Zenith.Web.Models.AdminMonitorVm;
        if (vm?.Selected == null) { TempData["Error"] = "Chưa có khoá học nào để xuất báo cáo."; return RedirectToAction(nameof(Index)); }

        var csv = CsvBuilder.Build(
            new[] { "Họ tên", "Email", "Chuyên cần", "Hoạt động gần nhất (giờ VN)", "Ngày học trong 7 ngày", "Quiz đã làm", "Tổng quiz", "Điểm trung bình", "Chủ đề yếu", "Cảnh báo chưa xem" },
            vm.Students.Select(s => new string?[]
            {
                s.Name,
                s.Email,
                MonitorRules.AttendanceLabel(s.Attendance),
                s.LastActiveUtc is DateTime t ? Zenith.Application.Common.VietnamTime.FromUtc(t).ToString("HH:mm dd/MM/yyyy", System.Globalization.CultureInfo.InvariantCulture) : "Chưa từng",
                s.ActiveDays7.ToString(),
                s.QuizzesDone.ToString(),
                s.QuizzesTotal.ToString(),
                s.AverageBest?.ToString("0.#", System.Globalization.CultureInfo.InvariantCulture) ?? "",
                // 🔧 (2026-09-28, đợt 18) AdjustedPercent, cùng con số với màn hình và với gói ôn
                // tập. Xuất CSV in tỉ lệ thô trong khi bảng trên web in tỉ lệ hiệu chỉnh là cách
                // chắc chắn để hai bản báo cáo của cùng một lớp không khớp nhau.
                string.Join("; ", s.WeakTopics.Select(w => string.Format(System.Globalization.CultureInfo.InvariantCulture, "{0} ({1:0}%)", w.Topic, w.AdjustedPercent))),
                s.UnreadAlerts.ToString()
            }));

        // Tên tệp có tên khoá + ngày để Admin tải nhiều lần không đè lên nhau trong thư mục Tải về.
        var tenTep = $"bao-cao-{BoDauVaKhoangTrang(vm.Selected.Title)}-{Zenith.Application.Common.VietnamTime.Now:yyyyMMdd}.csv";
        return File(CsvBuilder.ToFileBytes(csv), "text/csv", tenTep);
    }

    /// <summary>Tên tệp chỉ giữ chữ không dấu, số và gạch nối — dấu tiếng Việt và khoảng trắng trong tên tệp tải về hay bị trình duyệt/hệ điều hành mã hoá thành chuỗi khó đọc.</summary>
    private static string BoDauVaKhoangTrang(string s)
    {
        var khongDau = Zenith.Application.Features.Quizzes.AnswerMatcher.Normalize(s);
        var sb = new System.Text.StringBuilder();
        foreach (var c in khongDau)
            sb.Append(char.IsLetterOrDigit(c) ? c : '-');
        return sb.ToString().Trim('-');
    }

    /// <summary>Gửi CẢNH BÁO cho một sinh viên — hiện popup ở lần mở trang kế tiếp và nằm trong chuông.</summary>
    [HttpPost("alert")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> SendAlert(Guid toUserId, Guid? courseId, string? title, string? body, string? actionUrl, CancellationToken ct)
    {
        var target = await Uow.Users.GetByIdAsync(toUserId, ct);
        if (target == null) return NotFound();
        // Cảnh báo gắn khoá nào thì người nhận phải đang học khoá đó — nếu không, bảng "đã xem"
        // của khoá sẽ lẫn cảnh báo của người ngoài.
        if (courseId is Guid khoaId && !await Uow.Enrollments.AnyAsync(e => e.CourseId == khoaId && e.UserId == toUserId, ct)) return NotFound();
        var loi = MonitorRules.ValidateAlert(title, body, actionUrl);
        if (loi.Count > 0) { TempData["Error"] = string.Join(" ", loi); return RedirectToAction(nameof(Index), new { course = courseId }); }

        await Uow.StudentAlerts.AddAsync(new Zenith.Domain.Entities.StudentAlert
        {
            ToUserId = toUserId,
            FromUserId = CurrentUser.UserId!.Value,
            CourseId = courseId,
            Title = title!.Trim(),
            Body = body!.Trim(),
            ActionUrl = string.IsNullOrWhiteSpace(actionUrl) ? null : actionUrl.Trim()
        }, ct);
        await Uow.ActivityLogs.LogAsync(CurrentUser.UserId!.Value, $"AdminAlert:{toUserId}", null, ct);
        await Uow.SaveChangesAsync(ct);

        // 🆕 (2026-09-20, đợt 17) ĐẨY NGAY qua SignalR, không bắt người học chờ lượt hỏi định kỳ.
        //
        // Đây là một trong số ít thông báo thật sự là SỰ KIỆN: hầu hết thông báo khác (đến giờ
        // học, thẻ tới hạn, thử thách hôm nay) do NotificationRules tính từ thời gian mỗi lần
        // trình duyệt hỏi, nên hỏi định kỳ mới đúng bản chất của chúng. Cảnh báo của giảng viên
        // thì ngược lại: nó xảy ra tại một thời điểm cụ thể, và thường là chuyện gấp.
        //
        // CHỈ gửi tín hiệu "có thay đổi", KHÔNG gửi nội dung cảnh báo qua kênh này: nội dung đi
        // đường /notification/list vốn đã kiểm quyền đầy đủ. Gửi thẳng nội dung sẽ tạo ra một
        // đường thứ hai ra ngoài mà phải tự kiểm quyền lại — hai đường thì sớm muộn lệch nhau.
        //
        // SendAlert KHÔNG hỏng nếu SignalR chết: SignalRNotificationService tự nuốt lỗi và ghi
        // nhật ký, và người nhận vẫn thấy cảnh báo ở lượt hỏi định kỳ kế tiếp.
        await _notify.NotifyUserAsync(toUserId, "NotificationChanged", new { reason = "alert" }, ct);

        TempData["Success"] = $"Đã gửi cảnh báo cho {target.FullName}. Người học sẽ thấy ngay nếu đang mở Zenith.";
        return RedirectToAction(nameof(Index), new { course = courseId });
    }
}
