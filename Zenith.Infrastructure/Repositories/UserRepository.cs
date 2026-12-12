using Zenith.Application.Common;
using Microsoft.EntityFrameworkCore;
using Zenith.Domain.Entities;
using Zenith.Domain.Interfaces.Repositories;
using Zenith.Infrastructure.Data;

namespace Zenith.Infrastructure.Repositories;

public class UserRepository : BaseRepository<User>, IUserRepository
{
    // 🆕 (2026-11-16, đợt 41) Bộ nhớ đệm đọc của request — GetPageFrameAsync đặt sẵn số thẻ đến hạn vào đây.
    private readonly RequestReadCache? _cache;
    private static readonly Type[] PhuThuocThe = { typeof(Flashcard) };

    public UserRepository(AppDbContext db, RequestReadCache? cache = null) : base(db) { _cache = cache; }
    // 🔧 (2026-09-03) Bỏ ToLower() ở CẢ HAI VẾ.
    // LOWER(Email) = @p là biểu thức KHÔNG SARGABLE: SQL Server không dùng được chỉ mục
    // trên cột Email nữa mà phải quét toàn bảng — trên đúng truy vấn chạy ở MỌI lần đăng
    // nhập và MỌI lần đăng ký. Mà việc hạ chữ này vốn thừa: collation mặc định của SQL
    // Server (…_CI_…) đã không phân biệt hoa thường sẵn.
    public async Task<User?> GetByEmailAsync(string email, CancellationToken ct = default)
        => await _set.FirstOrDefaultAsync(u => u.Email == email, ct);
    // 🔧 (2026-11-25, đợt 45) Hai cột token chỉ giữ BẢN BĂM (xem TokenHash) — tham số là bản băm. Bản băm rỗng (token
    // rỗng) thì trả null ngay: không bao giờ để "" khớp với một dòng nào đó lỡ có giá trị rỗng.
    public async Task<User?> GetByRefreshTokenAsync(string refreshTokenHash, CancellationToken ct = default)
        => string.IsNullOrEmpty(refreshTokenHash) ? null
           : await _set.FirstOrDefaultAsync(u => u.RefreshToken == refreshTokenHash, ct);
    public async Task<User?> GetByResetTokenAsync(string resetTokenHash, CancellationToken ct = default)
        => string.IsNullOrEmpty(resetTokenHash) ? null
           : await _set.FirstOrDefaultAsync(u => u.PasswordResetToken == resetTokenHash && u.PasswordResetTokenExpiry > DateTime.UtcNow, ct);
    public async Task<bool> EmailExistsAsync(string email, CancellationToken ct = default)
        => await _set.AnyAsync(u => u.Email == email, ct);   // xem chú thích GetByEmailAsync

    // 🆕 (2026-12-11, đợt 53) Trang Quản trị → Cá nhân hoá FSRS.
    public async Task<int> CountFsrsPersonalizedAsync(CancellationToken ct = default)
        => await _set.AsNoTracking().CountAsync(u => u.FsrsParametersJson != null, ct);

    /// <summary>
    /// 🆕 (2026-11-16, đợt 41) Xem IUserRepository.GetPageFrameAsync.
    ///
    /// Hai con số đi kèm là TRUY VẤN CON trong cùng câu SELECT (SQL Server chạy chúng ngay tại chỗ), nên chi phí vẫn
    /// là một vòng mạng. Điều kiện của từng truy vấn con giữ NGUYÊN như bản cũ để con số không đổi:
    ///   • thẻ đến hạn — đúng biểu thức của FlashcardRepository.CountDueAsync (NextReviewAt ≤ giờ UTC hiện tại);
    ///   • cảnh báo — chưa đọc, của chính người này, lấy cái tạo SỚM nhất (popup hiện lần lượt từng cái).
    /// Cảnh báo chỉ lấy MÃ: nạp cả bản ghi ở đây buộc EF dùng OUTER APPLY cho một thứ hầu hết request không có;
    /// khi có thật thì controller hỏi thêm đúng một câu.
    /// </summary>
    public async Task<UserPageFrame?> GetPageFrameAsync(Guid userId, CancellationToken ct = default)
    {
        var dong = await _set
            .Where(u => u.Id == userId)
            .Select(u => new
            {
                User = u,
                Due = _db.Flashcards.Count(f => f.UserId == userId && f.NextReviewAt <= DateTime.UtcNow),
                AlertId = _db.StudentAlerts
                    .Where(a => a.ToUserId == userId && a.ReadAtUtc == null)
                    .OrderBy(a => a.CreatedAt)
                    .Select(a => (Guid?)a.Id)
                    .FirstOrDefault()
            })
            .FirstOrDefaultAsync(ct);
        if (dong is null) return null;

        // Đặt sẵn đúng khoá mà FlashcardRepository.CountDueAsync đọc: Bảng điều khiển, Nhắc lịch, Ôn thẻ… hỏi lại con
        // số này trong cùng request sẽ lấy ngay, không thêm một vòng mạng.
        _cache?.Set(RequestReadCache.KhoaTheDenHan(userId), PhuThuocThe, dong.Due);
        return new UserPageFrame(dong.User, dong.Due, dong.AlertId);
    }

    public async Task<UserSearchPage> SearchAsync(string? query, int skip, int take, CancellationToken ct = default)
    {
        var tu = (query ?? string.Empty).Trim();
        var q = _set.AsNoTracking();
        // Contains ⇒ LIKE/CHARINDEX trên SQL Server: collation mặc định …_CI_… nên không phân biệt hoa thường, đúng
        // như bản lọc trong bộ nhớ trước đây (OrdinalIgnoreCase).
        if (tu.Length > 0) q = q.Where(u => u.FullName.Contains(tu) || u.Email.Contains(tu));
        var tong = await q.CountAsync(ct);
        var dong = await q.OrderByDescending(u => u.Role).ThenBy(u => u.FullName).ThenBy(u => u.Id)
            .Skip(skip).Take(take)
            .Select(u => new UserListItem(u.Id, u.FullName, u.Email, u.Role, u.IsActive, u.LastLogin, u.XpPoints))
            .ToListAsync(ct);
        return new UserSearchPage(dong, tong);
    }
}
