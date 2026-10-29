using Zenith.Domain.Entities;

namespace Zenith.Domain.Interfaces.Repositories;

public interface IFlashcardRepository : IRepository<Flashcard>
{
    Task<IReadOnlyList<Flashcard>> GetDueForReviewAsync(Guid userId, CancellationToken ct = default);
    Task<IReadOnlyList<Flashcard>> GetByUserIdAsync(Guid userId, Guid? documentId = null, CancellationToken ct = default);
    Task<int> CountDueAsync(Guid userId, CancellationToken ct = default);

    /// <summary>
    /// 🆕 (2026-09-29, đợt 20) Hai MẶT CHỮ của những thẻ người học đã nắm chắc.
    ///
    /// ━━ VÌ SAO KHÔNG DÙNG GetByUserIdAsync ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
    /// Game Bắn Chữ cần biết thẻ nào đã vững để cho nó rơi nhanh hơn, và nó chỉ cần Front/Back —
    /// không cần thực thể. GetByUserIdAsync nạp TOÀN BỘ flashcard của người học, CÓ theo dõi thay
    /// đổi, mỗi lần bấm Chơi, chỉ để dựng một tập chuỗi rồi bỏ đi. Bộ flashcard tăng vô hạn theo
    /// thời gian — và chính game này còn bơm thêm vào mỗi ván.
    ///
    /// Phép lọc đặt ở SQL chứ không ở C#: với người học lâu năm, phần "đã vững" chỉ là một phần
    /// nhỏ của bộ thẻ, nên lọc ở cơ sở dữ liệu là bỏ đi phần lớn dữ liệu trước khi nó đi qua dây.
    /// </summary>
    /// <param name="minStabilityDays">
    /// Ngưỡng độ bền. Truyền vào thay vì ghi cứng, vì đó là luật của tầng Ứng dụng
    /// (WordShooterKnowledge.MinStabilityDays) — repository không được là nơi thứ hai giữ con số đó.
    /// </param>
    /// <remarks>
    /// Trả về CẢ <c>Stability</c> thật, dù phép lọc đã dùng nó.
    ///
    /// 🔧 Bản đầu chỉ trả hai mặt chữ, và nơi gọi phải TỰ BỊA lại một giá trị Stability để dựng
    /// <c>CardState</c> — nó truyền đúng bằng ngưỡng. Đó là một ghép nối ngầm rất dễ vỡ: nếu
    /// <c>BuildKnownSet</c> đổi phép so từ <c>&gt;=</c> sang <c>&gt;</c> thì MỌI thẻ bị loại, tính
    /// năng "thẻ đã vững rơi nhanh hơn" chết hoàn toàn mà không lỗi nào nổ ra. Trả số thật thì lớp
    /// luật vẫn là nơi duy nhất quyết định, và không ai phải bịa dữ liệu.
    /// </remarks>
    Task<IReadOnlyList<(string? Front, string? Back, double Stability)>> GetMasteredTextAsync(
        Guid userId, double minStabilityDays, CancellationToken ct = default);
}
