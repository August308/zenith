namespace Zenith.Application.Features.Admin;

/// <summary>
/// 🆕 (2026-09-11, đợt 10) Luật quản trị tài khoản. Hàm thuần — không đọc cơ sở dữ liệu, mọi
/// dữ kiện truyền vào — để test được đúng những ca nguy hiểm nhất.
///
/// Mối lo chính: hệ thống MẤT HẾT ADMIN. Nếu Admin cuối cùng tự hạ quyền hoặc tự khoá mình thì
/// không còn ai vào được trang quản trị; cách duy nhất cứu là sửa tay cơ sở dữ liệu. Vì vậy mọi
/// thao tác làm GIẢM số Admin đang hoạt động đều phải qua kiểm tra "còn ít nhất một".
/// </summary>
public static class AdminRules
{
    /// <summary>Trả null nếu được phép, ngược lại trả câu lỗi người dùng đọc được.</summary>
    public static string? CheckRoleChange(Guid actorId, Guid targetId, bool targetIsAdmin, bool makeAdmin, bool targetIsActive, int activeAdminCount)
    {
        if (targetIsAdmin == makeAdmin) return makeAdmin ? "Tài khoản này đã là Admin." : "Tài khoản này đã là Sinh viên.";
        if (!makeAdmin && actorId == targetId)
            return "Bạn không thể tự thu quyền Admin của chính mình — nhờ một Admin khác làm việc này.";
        if (!makeAdmin && targetIsActive && activeAdminCount <= 1)
            return "Đây là Admin cuối cùng đang hoạt động — hãy cấp quyền cho người khác trước.";
        if (makeAdmin && !targetIsActive)
            return "Tài khoản đang bị khoá — mở khoá trước rồi mới cấp quyền Admin.";
        return null;
    }

    public static string? CheckActiveChange(Guid actorId, Guid targetId, bool targetIsAdmin, bool makeActive, bool targetIsActive, int activeAdminCount)
    {
        if (targetIsActive == makeActive) return makeActive ? "Tài khoản đang hoạt động." : "Tài khoản đã bị khoá.";
        if (!makeActive && actorId == targetId) return "Bạn không thể tự khoá tài khoản của chính mình.";
        if (!makeActive && targetIsAdmin && activeAdminCount <= 1)
            return "Không thể khoá Admin cuối cùng đang hoạt động.";
        return null;
    }
}
