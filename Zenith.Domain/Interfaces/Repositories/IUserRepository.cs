using Zenith.Domain.Entities;

namespace Zenith.Domain.Interfaces.Repositories;

public interface IUserRepository : IRepository<User>
{
    Task<User?> GetByEmailAsync(string email, CancellationToken ct = default);
    /// <summary>
    /// 🔧 (2026-11-25, đợt 45) Tham số là BẢN BĂM của token (Application.Common.TokenHash.Of), không phải token gốc:
    /// cột Users.RefreshToken / PasswordResetToken chỉ còn giữ bản băm. Truyền token gốc vào đây sẽ không khớp dòng nào.
    /// </summary>
    Task<User?> GetByRefreshTokenAsync(string refreshTokenHash, CancellationToken ct = default);
    /// <summary>Xem <see cref="GetByRefreshTokenAsync"/> — tham số là bản băm. Chỉ trả người có token còn hạn.</summary>
    Task<User?> GetByResetTokenAsync(string resetTokenHash, CancellationToken ct = default);
    Task<bool> EmailExistsAsync(string email, CancellationToken ct = default);

    /// <summary>
    /// 🆕 (2026-11-16, đợt 41) Mọi thứ khung trang (_Layout) cần, trong MỘT câu SQL: bản ghi người dùng (để kiểm khoá
    /// tài khoản và quyền Admin), số thẻ đến hạn (số trên thanh trên) và mã cảnh báo chưa đọc cũ nhất (popup).
    /// Trước đây là ba câu nối tiếp nhau ở MỌI trang — trên Render mỗi câu là một vòng mạng tới Somee.
    /// Trả null khi không có người dùng này. Bản ghi người dùng được EF theo dõi như GetByIdAsync, nên các handler
    /// gọi GetByIdAsync sau đó lấy ngay từ bộ nhớ của DbContext, không hỏi lại cơ sở dữ liệu.
    /// </summary>
    Task<UserPageFrame?> GetPageFrameAsync(Guid userId, CancellationToken ct = default);

    /// <summary>
    /// 🆕 (2026-11-23, đợt 43) Danh sách người dùng cho trang quản trị: LỌC + SẮP + PHÂN TRANG trên SQL, chỉ lấy đúng
    /// các cột trang hiển thị. Trước đây trang /admin/users kéo CẢ BẢNG Users (kèm PasswordHash, RefreshToken…) về
    /// bộ nhớ rồi mới lọc — mỗi lần mở trang tốn đúng bằng số người dùng của hệ thống.
    /// </summary>
    Task<UserSearchPage> SearchAsync(string? query, int skip, int take, CancellationToken ct = default);

    /// <summary>🆕 (2026-12-11, đợt 53) Số người đang dùng bộ tham số FSRS riêng (FsrsParametersJson khác null).</summary>
    Task<int> CountFsrsPersonalizedAsync(CancellationToken ct = default);
}

/// <summary>Một dòng ở trang quản trị người dùng — không có cột bí mật nào.</summary>
public sealed record UserListItem(Guid Id, string FullName, string Email, Enums.UserRole Role, bool IsActive, DateTime? LastLogin, int XpPoints);

public sealed record UserSearchPage(IReadOnlyList<UserListItem> Rows, int Total);

/// <summary>🆕 (2026-11-16, đợt 41) Kết quả của <see cref="IUserRepository.GetPageFrameAsync"/>.</summary>
public sealed record UserPageFrame(User User, int FlashcardsDue, Guid? PendingAlertId);
