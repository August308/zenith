using Zenith.Domain.Entities;

namespace Zenith.Domain.Interfaces.Repositories;

/// <summary>
/// 🆕 (2026-09-29, đợt 20) Bộ thẻ game Bắn Chữ.
///
/// Chỉ hai phép đọc cần đến một interface riêng — cả hai đều vì phải NẠP KÈM thẻ con, mà
/// IRepository&lt;T&gt; chung không có cách nào diễn đạt Include.
/// </summary>
public interface IWordPackRepository : IRepository<WordPack>
{
    /// <summary>
    /// Bộ kèm toàn bộ thẻ. ⚠️ Thứ tự thẻ KHÔNG được bảo đảm — tầng gọi phải tự
    /// <c>OrderBy(i =&gt; i.OrderIndex)</c> nếu cần. Xem lý do trong phần cài đặt.
    ///
    /// ⚠️ KHÔNG kiểm chủ sở hữu bên trong — tầng gọi phải tự so UserId. Repository không biết
    /// "người đang đăng nhập" là ai, và nhét khái niệm đó vào đây thì mọi job chạy nền (không có
    /// người dùng nào) sẽ không gọi được.
    /// </summary>
    Task<WordPack?> GetWithItemsAsync(Guid id, CancellationToken ct = default);

    /// <summary>
    /// Các bộ còn hiện của một người, mới nhất trước, KÈM số thẻ mỗi bộ.
    ///
    /// Trả về bộ đã nạp Items thay vì đếm riêng: danh sách bộ của một người học chỉ vài chục
    /// dòng, còn một truy vấn COUNT riêng cho từng bộ là đúng bài toán N+1 mà trang danh sách
    /// thường mắc. Nếu về sau số bộ lớn tới mức nạp hết thẻ là tốn thì tách thành projection —
    /// nhưng đừng tách trước khi đo.
    /// </summary>
    Task<IReadOnlyList<WordPack>> GetByUserIdAsync(Guid userId, CancellationToken ct = default);
}
