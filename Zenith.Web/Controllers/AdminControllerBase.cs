using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Zenith.Application.Common.Interfaces;
using Zenith.Domain.Interfaces;

namespace Zenith.Web.Controllers;

/// <summary>
/// 🆕 (2026-09-11, đợt 10) Lớp cơ sở cho MỌI controller quản trị. Kiểm quyền Admin ở MÁY CHỦ,
/// trước khi action chạy.
///
/// Không dùng [Authorize(Roles = "Admin")]: thuộc tính đó đọc claim trong JWT, mà JWT sống 60
/// phút — thu quyền một Admin xong, người đó vẫn vào được trang quản trị tới khi token hết hạn.
/// Ở đây vai trò đọc từ cơ sở dữ liệu mỗi request (ZenithControllerBase đã nạp sẵn người dùng),
/// nên thu quyền là có hiệu lực ngay.
///
/// Người không phải Admin nhận 404 chứ không phải 403: không xác nhận cho người dò rằng
/// đường dẫn quản trị có tồn tại (cùng lý do SubmitQuizCommand trả NotFound cho quiz người khác).
/// </summary>
public abstract class AdminControllerBase : ZenithControllerBase
{
    protected AdminControllerBase(ICurrentUserService currentUser, IUnitOfWork uow) : base(currentUser, uow) { }

    public override async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        // Chạy phần của lớp cha trước để nạp người dùng + xử lý tài khoản bị khoá. Lớp cha gọi
        // next() khi mọi thứ ổn — ta chèn bước kiểm quyền vào ĐÚNG chỗ đó bằng một delegate bọc.
        await base.OnActionExecutionAsync(context, async () =>
        {
            if (!IsAdmin)
            {
                context.Result = NotFound();
                return new ActionExecutedContext(context, new List<IFilterMetadata>(), context.Controller) { Result = context.Result };
            }
            return await next();
        });
    }
}
