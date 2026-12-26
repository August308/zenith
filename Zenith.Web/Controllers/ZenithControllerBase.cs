using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Zenith.Application.Common.Interfaces;
using Zenith.Domain.Common;
using Zenith.Domain.Interfaces;
using Zenith.Web.Helpers;

namespace Zenith.Web.Controllers;

/// <summary>
/// 🆕 (2026-08-25) Base controller cho mọi trang cần đăng nhập — tự set
/// ViewBag.UserLevel / ViewBag.UserXp / ViewBag.FlashcardDue TRƯỚC mỗi action, đọc từ user
/// thật trong DB. 🔧 Trước đây từng controller (Document/Quiz/Flashcard/Chat/Analysis) tự hardcode
/// <c>ViewBag.UserLevel = 1; ViewBag.UserXp = 0;</c> — sidebar luôn hiện sai Level/XP cho mọi
/// user (chỉ DashboardController đọc đúng). Kế thừa class này rồi bỏ 2 dòng hardcode đó đi.
/// FlashcardDue dùng cho badge số thẻ cần ôn ở sidebar (_Layout.cshtml) — trước đây không
/// controller nào set nên badge luôn ẩn.
/// </summary>
[Authorize]
public abstract class ZenithControllerBase : Controller
{
    protected readonly ICurrentUserService CurrentUser;
    // protected (không private): 1 vài controller (FlashcardController.Review/Complete) cần
    // đọc trực tiếp CountDueAsync/GetByIdAsync cho logic phiên ôn tập — không đáng tạo riêng
    // 1 query handler cho mỗi lệnh gọi đơn giản này.
    protected readonly IUnitOfWork Uow;

    /// <summary>
    /// 🆕 (2026-09-11, đợt 10) Bản ghi người dùng hiện tại, nạp MỘT lần mỗi request trong
    /// OnActionExecutionAsync (vốn đã phải nạp để lấy Level/XP). AdminControllerBase dùng lại
    /// nó để kiểm quyền mà không tốn thêm truy vấn.
    /// </summary>
    protected Zenith.Domain.Entities.User? CurrentUserEntity { get; private set; }

    protected bool IsAdmin => CurrentUserEntity?.Role == Zenith.Domain.Enums.UserRole.Admin;

    protected ZenithControllerBase(ICurrentUserService currentUser, IUnitOfWork uow)
    {
        CurrentUser = currentUser;
        Uow = uow;
    }

    public override async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        if (CurrentUser.UserId is Guid userId)
        {
            // 🔧 (2026-10-04, đợt 22) Lời gọi nền — zenithFetch luôn gửi tiêu đề X-Requested-With: fetch — nhận về JSON,
            // không dựng _Layout, nên không cần số thẻ đến hạn hay popup cảnh báo.
            var laGoiNen = Request.IsBackgroundFetch();

            // 🔧 (2026-11-16, đợt 41) Trang thường: người dùng + số thẻ đến hạn + mã cảnh báo chưa đọc trong MỘT câu SQL
            // (UserRepository.GetPageFrameAsync). Trước đây là ba câu nối tiếp ở MỌI trang; trên Render mỗi câu là một
            // vòng mạng tới Somee (~0,15–0,2 giây), nên mỗi trang mất hơn 0,3 giây chỉ để vẽ thanh trên.
            // Lời gọi nền vẫn chỉ nạp người dùng như cũ.
            Zenith.Domain.Entities.User? user;
            var soTheDenHan = 0;
            Guid? maCanhBao = null;
            if (laGoiNen)
                user = await Uow.Users.GetByIdAsync(userId);
            else
            {
                var khung = await Uow.Users.GetPageFrameAsync(userId);
                user = khung?.User;
                soTheDenHan = khung?.FlashcardsDue ?? 0;
                maCanhBao = khung?.PendingAlertId;
            }
            CurrentUserEntity = user;

            // 🆕 (2026-09-11, đợt 10) Tài khoản bị Admin KHOÁ khi đang đăng nhập: JWT trong cookie
            // vẫn còn hạn tới 60 phút, nên chỉ chặn ở LoginCommand là chưa đủ — người bị khoá vẫn
            // dùng tiếp cho tới khi token hết hạn. Kiểm ở đây (chạy trước MỌI action) thì khoá
            // có hiệu lực ngay ở lần bấm kế tiếp.
            if (user is { IsActive: false })
            {
                Zenith.Web.Helpers.AuthCookies.Clear(Response);
                TempData["Error"] = "Tài khoản của bạn đã bị khoá. Liên hệ quản trị viên nếu cần hỗ trợ.";
                context.Result = RedirectToAction("Login", "Auth");
                return;
            }
            // 🆕 (2026-12-24, đợt 63) Phiên đã đăng xuất, hoặc mật khẩu đã đổi sau khi mã này được phát ⇒ mã không còn giá trị dù
            // chữ ký vẫn đúng và chưa hết hạn. Dùng dòng Users vừa nạp ở trên nên không tốn thêm truy vấn — xem LoginSession.
            if (user != null && !HttpContext.PhienConHieuLuc(user))
            {
                if (laGoiNen) { context.Result = Unauthorized(); return; }      // JavaScript nhận 401 và tự đưa về trang đăng nhập
                Zenith.Web.Helpers.AuthCookies.Clear(Response);
                context.Result = RedirectToAction("Login", "Auth", new
                {
                    returnUrl = HttpMethods.IsGet(Request.Method) ? Request.Path + Request.QueryString.ToString() : null
                });
                return;
            }
            // 🆕 (2026-09-11, đợt 10) Cờ cho _Layout hiện mục "Quản trị". Đọc từ CƠ SỞ DỮ LIỆU mỗi
            // request chứ không từ claim trong JWT: thu quyền Admin có hiệu lực ngay, không phải
            // chờ token cũ (còn mang claim Admin) hết hạn.
            ViewBag.IsAdmin = user?.Role == Zenith.Domain.Enums.UserRole.Admin;
            // 🔧 (2026-08-25) FIX BUG: dùng LevelCalculator tính lại từ XpPoints thay vì đọc
            // thẳng user.Level (cột này có thể đang "kẹt" giá trị cũ từ trước khi Level được tính
            // lại đúng ở SubmitQuizCommand — xem LevelCalculator.cs).
            ViewBag.UserLevel = LevelCalculator.CalculateLevel(user?.XpPoints ?? 0);
            ViewBag.UserXp = user?.XpPoints ?? 0;

            // 🆕 (2026-10-07, đợt 23) HẠN MỨC AI THEO NGÀY — xem AiQuotaRules.
            //
            // Đặt Ở ĐÂY chứ không gắn thêm một thuộc tính lên từng action: action nào gọi mô hình
            // thì ĐÃ mang [EnableRateLimiting("ai")] (hạn mức theo phút). Đọc lại đúng dấu đó nghĩa
            // là hai lớp hạn mức luôn phủ cùng một tập action — thêm một action gọi AI mới mà gắn
            // chính sách "ai" là tự động được đếm, không thể quên lớp thứ hai.
            //
            // Admin không bị đếm: họ là người vận hành (sinh đề cho cả khoá, chạy bộ đánh giá),
            // và hạn mức này sinh ra để chặn lạm dụng từ tài khoản thường.
            // 🆕 (2026-12-17, đợt 55) NGƯỜI TRẢ TOKEN cho mọi lượt AI trong request này — xem AiBilling. Đặt ở đây (trước
            // mọi "await next()" bên dưới) chứ không trong một hàm phụ: AsyncLocal đặt trong hàm async được await thì
            // không chảy ngược ra ngoài. Admin không có người trả ⇒ không bị đếm, cùng luật với hạn mức AI theo ngày.
            // Mã chức năng = tên controller ("Chat", "Quiz"…) — nhãn tiếng Việt ở TokenCatalog.FeatureLabel.
            var laAdmin = user?.Role == Zenith.Domain.Enums.UserRole.Admin;
            using var _nguoiTraToken = user != null && !laAdmin
                ? Zenith.Application.Common.AiBilling.Begin(userId,
                    context.ActionDescriptor.RouteValues.TryGetValue("controller", out var tenController) ? tenController ?? "" : "")
                : null;

            // 🆕 (2026-12-17, đợt 55) CỔNG VÍ TOKEN — kiểm TRƯỚC hạn mức lượt theo ngày: bị chặn vì hết token thì không
            // được trừ thêm một lượt trong ngày cho một việc không hề chạy.
            if (user != null && !laAdmin && LaActionGoiAi(context)
                && HttpContext.RequestServices.GetService(typeof(Zenith.Application.Features.Tokens.TokenService))
                    is Zenith.Application.Features.Tokens.TokenService viToken)
            {
                var bayGio = DateTime.UtcNow;
                var anh = await viToken.GetSnapshotAsync(userId, bayGio, HttpContext.RequestAborted);
                if (!anh.CanStart)
                {
                    context.Result = TuChoiVuotHanMuc(Zenith.Application.Features.Tokens.TokenCatalog.BlockedMessage(anh, bayGio),
                        hetToken: true);
                    return;
                }
            }

            if (user != null && user.Role != Zenith.Domain.Enums.UserRole.Admin && LaActionGoiAi(context))
            {
                var hanMuc = HttpContext.RequestServices.GetService(typeof(Zenith.Application.Common.AiDailyQuota))
                    as Zenith.Application.Common.AiDailyQuota;
                var quyetDinh = hanMuc?.TryConsume(userId, DateTime.UtcNow);
                if (quyetDinh is { Allowed: false } tuChoi)
                {
                    // 🔧 (2026-10-29, đợt 33) Hai lời khác nhau: hết lượt CỦA BẠN, hay hệ thống hết trần chung hôm nay.
                    context.Result = TuChoiVuotHanMuc(tuChoi.GlobalCap
                        ? Zenith.Application.Common.AiQuotaRules.GlobalExceededMessage()
                        : Zenith.Application.Common.AiQuotaRules.ExceededMessage(tuChoi.Limit));
                    return;
                }
            }

            // Truy vấn người dùng phía trên thì GIỮ cho mọi request, kể cả lời gọi nền: nó là thứ làm cho việc khoá
            // tài khoản và thu quyền Admin có hiệu lực ngay.
            if (laGoiNen)
            {
                ViewBag.FlashcardDue = 0;
                await next();
                return;
            }

            ViewBag.FlashcardDue = soTheDenHan;

            // 🆕 (2026-09-12, đợt 10) Cảnh báo Admin CHƯA ĐỌC cũ nhất ⇒ _Layout bật popup ngay khi
            // trang mở. Làm ở máy chủ (không gọi API sau khi tải trang) để popup hiện cùng lúc với
            // trang chứ không nháy lên sau một nhịp, và vẫn hiện được khi JS của chuông lỗi.
            // Chỉ lấy MỘT cái: năm cảnh báo cùng bật một lúc là không ai đọc cái nào; đọc xong
            // cái này thì lần mở trang kế tiếp hiện cái tiếp theo.
            // 🔧 (2026-11-16, đợt 41) Mã cảnh báo đã có từ truy vấn khung trang; chỉ khi CÓ cảnh báo thật mới hỏi thêm
            // nội dung của nó — phần lớn các lần mở trang không có, nên không tốn thêm câu nào.
            ViewBag.PendingAlert = maCanhBao is Guid maCb
                ? await Uow.StudentAlerts.FirstOrDefaultAsync(a => a.Id == maCb)
                : null;

            // 🔧 (2026-12-24, đợt 63) Action PHẢI chạy trong khối này, không được để dành cho lệnh next() chung ở cuối hàm:
            // _nguoiTraToken khai báo bằng `using var` nên bị giải phóng ngay khi ra khỏi khối ⇒ mọi biểu mẫu thường (tạo quiz,
            // tạo thẻ, luyện chủ đề yếu, vòng chữa, tải tài liệu…) chạy khi KHÔNG còn người trả, và ví không bị trừ đồng nào.
            // Chỉ lời gọi nền (chat, gia sư) đúng, vì nhánh laGoiNen phía trên gọi next() ngay trong khối.
            await next();
            return;
        }
        else
        {
            ViewBag.UserLevel = 1;
            ViewBag.UserXp = 0;
            ViewBag.FlashcardDue = 0;
        }

        await next();
    }

    /// <summary>🆕 (2026-10-07, đợt 23) Action này có mang chính sách hạn mức "ai" không.</summary>
    private static bool LaActionGoiAi(ActionExecutingContext context)
        => context.ActionDescriptor.EndpointMetadata
            .OfType<Microsoft.AspNetCore.RateLimiting.EnableRateLimitingAttribute>()
            .Any(a => a.PolicyName == "ai");

    /// <summary>
    /// 🆕 (2026-10-07, đợt 23) Phản hồi khi hết hạn mức AI trong ngày — hai dạng, theo đúng thứ
    /// bên gọi đang chờ (cùng cách phân biệt với OnChallenge trong Program.cs):
    ///   • lời gọi nền (zenithFetch / chờ JSON): HTTP 429 kèm JSON có "message" để JavaScript hiện;
    ///   • form thường: quay lại trang trước với dải thông báo đỏ. Trả 429 trần cho một cú bấm
    ///     nút "Tạo quiz" là đưa người dùng tới một trang trắng không lối về.
    /// </summary>
    /// <param name="hetToken">
    /// 🆕 (2026-12-17, đợt 55) Bị chặn vì hết token (không phải vì hạn mức lượt). Vẫn trả 429 — mọi nơi gọi AJAX đã biết
    /// đọc "message" của mã này và hiện ra — kèm cờ "tokens" và tiêu đề X-Zenith-Tokens để ô đếm token trên thanh trên
    /// tự mở ra chỉ đường nạp thêm, ở bất kỳ màn hình nào bị chặn.
    /// </param>
    private IActionResult TuChoiVuotHanMuc(string thongBao, bool hetToken = false)
    {
        var laGoiNen = Request.PrefersNonHtml();
        if (hetToken) Response.Headers["X-Zenith-Tokens"] = "blocked";
        if (laGoiNen)
            return new JsonResult(new { success = false, quota = true, tokens = hetToken, topUpUrl = hetToken ? "/token" : null, message = thongBao })
            {
                StatusCode = StatusCodes.Status429TooManyRequests
            };

        TempData["Error"] = thongBao;
        if (hetToken) TempData["TokenBlocked"] = "1";

        // Referer do trình duyệt gửi nên phải kiểm là đường dẫn NỘI BỘ trước khi chuyển hướng —
        // nếu không đây là một open redirect. Chỉ lấy phần đường dẫn + truy vấn, bỏ tên miền.
        if (Uri.TryCreate(Request.Headers.Referer.ToString(), UriKind.Absolute, out var truoc)
            && string.Equals(truoc.Host, Request.Host.Host, StringComparison.OrdinalIgnoreCase)
            && Url.IsLocalUrl(truoc.PathAndQuery))
            return LocalRedirect(truoc.PathAndQuery);

        return RedirectToAction("Index", "Dashboard");
    }
}
