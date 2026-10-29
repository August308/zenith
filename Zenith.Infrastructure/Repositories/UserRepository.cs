using Microsoft.EntityFrameworkCore;
using Zenith.Domain.Entities;
using Zenith.Domain.Interfaces.Repositories;
using Zenith.Infrastructure.Data;

namespace Zenith.Infrastructure.Repositories;

public class UserRepository : BaseRepository<User>, IUserRepository
{
    public UserRepository(AppDbContext db) : base(db) { }
    // 🔧 (2026-09-03) Bỏ ToLower() ở CẢ HAI VẾ.
    // LOWER(Email) = @p là biểu thức KHÔNG SARGABLE: SQL Server không dùng được chỉ mục
    // trên cột Email nữa mà phải quét toàn bảng — trên đúng truy vấn chạy ở MỌI lần đăng
    // nhập và MỌI lần đăng ký. Mà việc hạ chữ này vốn thừa: collation mặc định của SQL
    // Server (…_CI_…) đã không phân biệt hoa thường sẵn.
    public async Task<User?> GetByEmailAsync(string email, CancellationToken ct = default)
        => await _set.FirstOrDefaultAsync(u => u.Email == email, ct);
    public async Task<User?> GetByRefreshTokenAsync(string refreshToken, CancellationToken ct = default)
        => await _set.FirstOrDefaultAsync(u => u.RefreshToken == refreshToken, ct);
    public async Task<User?> GetByResetTokenAsync(string token, CancellationToken ct = default)
        => await _set.FirstOrDefaultAsync(u => u.PasswordResetToken == token && u.PasswordResetTokenExpiry > DateTime.UtcNow, ct);
    public async Task<bool> EmailExistsAsync(string email, CancellationToken ct = default)
        => await _set.AnyAsync(u => u.Email == email, ct);   // xem chú thích GetByEmailAsync
}
