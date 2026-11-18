using Zenith.Domain.Entities;

namespace Zenith.Domain.Interfaces.Repositories;

public interface IUserRepository : IRepository<User>
{
    Task<User?> GetByEmailAsync(string email, CancellationToken ct = default);
    Task<User?> GetByRefreshTokenAsync(string refreshToken, CancellationToken ct = default);
    Task<User?> GetByResetTokenAsync(string token, CancellationToken ct = default);
    Task<bool> EmailExistsAsync(string email, CancellationToken ct = default);

    /// <summary>
    /// 🆕 (2026-11-16, đợt 41) Mọi thứ khung trang (_Layout) cần, trong MỘT câu SQL: bản ghi người dùng (để kiểm khoá
    /// tài khoản và quyền Admin), số thẻ đến hạn (số trên thanh trên) và mã cảnh báo chưa đọc cũ nhất (popup).
    /// Trước đây là ba câu nối tiếp nhau ở MỌI trang — trên Render mỗi câu là một vòng mạng tới Somee.
    /// Trả null khi không có người dùng này. Bản ghi người dùng được EF theo dõi như GetByIdAsync, nên các handler
    /// gọi GetByIdAsync sau đó lấy ngay từ bộ nhớ của DbContext, không hỏi lại cơ sở dữ liệu.
    /// </summary>
    Task<UserPageFrame?> GetPageFrameAsync(Guid userId, CancellationToken ct = default);
}

/// <summary>🆕 (2026-11-16, đợt 41) Kết quả của <see cref="IUserRepository.GetPageFrameAsync"/>.</summary>
public sealed record UserPageFrame(User User, int FlashcardsDue, Guid? PendingAlertId);
