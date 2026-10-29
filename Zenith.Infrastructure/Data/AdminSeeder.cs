using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Zenith.Application.Common.Interfaces;
using Zenith.Domain.Entities;
using Zenith.Domain.Enums;

namespace Zenith.Infrastructure.Data;

/// <summary>
/// 🆕 (2026-09-11, đợt 10) Tạo tài khoản Admin đầu tiên lúc khởi động, từ mục "Admin" của cấu
/// hình (appsettings.Admin.json). Không có mục đó ⇒ không làm gì.
///
/// ━━ VÌ SAO CẤP ADMIN BẰNG CẤU HÌNH, KHÔNG PHẢI MỘT TRANG ĐĂNG KÝ ADMIN ━━━━━━━━━━━━━━━━━━━━
/// Mọi trang đăng ký công khai đều có thể bị ai đó gọi tới; chỉ cần một lỗi kiểm tra là người
/// lạ tự phong Admin. Cấu hình máy chủ thì chỉ người giữ máy sửa được. Sau khi có Admin đầu
/// tiên, các Admin khác được cấp ngay trong trang Quản lý người dùng.
///
/// ━━ HÀNH VI ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
/// • Email chưa có tài khoản ⇒ tạo mới với mật khẩu cấu hình (băm BCrypt như đăng ký thường).
/// • Email đã có tài khoản ⇒ CHỈ nâng lên Admin và mở khoá, KHÔNG đổi mật khẩu — người dùng đã
///   đăng ký trước đó giữ nguyên mật khẩu họ biết, và dữ liệu học cũ vẫn còn nguyên.
/// • Chạy mỗi lần khởi động nhưng không làm gì nếu tài khoản đã đúng trạng thái.
/// </summary>
public static class AdminSeeder
{
    public static async Task SeedAsync(AppDbContext db, IConfiguration config, IPasswordHasher hasher, ILogger logger, CancellationToken ct = default)
    {
        var email = config["Admin:Email"]?.Trim().ToLowerInvariant();
        var password = config["Admin:Password"];
        var fullName = config["Admin:FullName"] ?? "Quản trị viên";
        if (string.IsNullOrWhiteSpace(email)) return;

        var user = await db.Users.FirstOrDefaultAsync(u => u.Email.ToLower() == email, ct);
        if (user == null)
        {
            if (string.IsNullOrWhiteSpace(password))
            {
                logger.LogWarning("AdminSeeder: có Admin:Email nhưng thiếu Admin:Password — bỏ qua, không tạo tài khoản rỗng mật khẩu");
                return;
            }
            db.Users.Add(new User
            {
                FullName = fullName, Email = email, PasswordHash = hasher.Hash(password),
                Role = UserRole.Admin, IsActive = true
            });
            await db.SaveChangesAsync(ct);
            logger.LogInformation("AdminSeeder: đã tạo tài khoản Admin {Email}", email);
            return;
        }

        if (user.Role != UserRole.Admin || !user.IsActive)
        {
            user.Role = UserRole.Admin; user.IsActive = true;
            await db.SaveChangesAsync(ct);
            logger.LogInformation("AdminSeeder: đã nâng {Email} lên Admin (giữ nguyên mật khẩu cũ)", email);
        }
    }
}
