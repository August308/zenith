using System.Security.Cryptography;
using System.Text;

namespace Zenith.Application.Common;

/// <summary>
/// 🆕 (2026-11-25, đợt 45) Băm token phiên (refresh token) và token đặt lại mật khẩu TRƯỚC khi lưu xuống CSDL.
///
/// ━━ VÌ SAO ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
/// Trước đợt 45 cột Users.RefreshToken và Users.PasswordResetToken giữ NGUYÊN VĂN token. Token đó chính là chìa khoá:
/// ai đọc được một bản sao lưu CSDL (tệp .bak trên Somee, ảnh chụp màn hình bảng Users khi gỡ lỗi…) là đổi được lấy
/// access token của bất kỳ ai trong 7 ngày, hoặc đặt lại mật khẩu của người vừa bấm "Quên mật khẩu". Mật khẩu thì đã
/// băm BCrypt từ đầu — hai cột này là chỗ còn sót.
///
/// ━━ VÌ SAO SHA-256 MÀ KHÔNG PHẢI BCRYPT ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
/// BCrypt chậm CỐ Ý để chống dò mật khẩu do NGƯỜI đặt (ít entropy). Token ở đây do máy sinh: refresh token 64 byte
/// ngẫu nhiên, token đặt lại 32 byte — không có từ điển nào để dò, nên một hàm băm nhanh là đủ và vẫn TRA ĐƯỢC bằng
/// một phép so bằng trong SQL (BCrypt có muối riêng từng dòng nên không tra theo giá trị được, phải quét cả bảng).
///
/// Cookie vẫn giữ token gốc; chỉ CSDL giữ bản băm. Hệ quả khi triển khai: mọi phiên đang mở (và mọi link đặt lại mật
/// khẩu chưa dùng) mất hiệu lực MỘT lần — người dùng đăng nhập lại.
/// </summary>
public static class TokenHash
{
    /// <summary>Bản băm SHA-256 (64 ký tự hex HOA) của token. Token rỗng ⇒ chuỗi rỗng, không bao giờ khớp dòng nào.</summary>
    public static string Of(string? token)
        => string.IsNullOrEmpty(token) ? string.Empty : Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));

    /// <summary>
    /// Token đặt lại mật khẩu mới: 32 byte từ bộ sinh số ngẫu nhiên mật mã, dạng hex (an toàn trong URL, không cần mã hoá).
    /// Thay cho Guid.NewGuid(): tài liệu .NET không cam kết Guid dùng nguồn ngẫu nhiên mật mã, còn token này là chìa khoá
    /// đổi mật khẩu.
    /// </summary>
    public static string NewResetToken() => Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
}
