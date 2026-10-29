namespace Zenith.Domain.Enums;

/// <summary>
/// 🆕 (2026-09-11, đợt 10) Vai trò người dùng. CHỈ HAI vai trò — August chốt: đây là bản demo,
/// chưa phải hệ thống cho trường thật, nên không tách Giảng viên riêng. Admin làm được mọi thứ
/// Sinh viên làm được, cộng thêm quản trị khoá học, giám sát, cảnh báo và trả lời chat.
///
/// Lưu dạng int (0/1) chứ không phải chuỗi: so sánh nhanh, không lo sai chính tả "admin"/"Admin",
/// và thêm vai trò mới sau này chỉ là thêm một giá trị enum.
/// </summary>
public enum UserRole
{
    Student = 0,
    Admin = 1
}
