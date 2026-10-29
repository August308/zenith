using Microsoft.EntityFrameworkCore;
using Zenith.Domain.Entities;
using Zenith.Domain.Interfaces.Repositories;
using Zenith.Infrastructure.Data;

namespace Zenith.Infrastructure.Repositories;

/// <summary>🆕 (2026-09-29, đợt 20) Xem IWordPackRepository.</summary>
public class WordPackRepository : BaseRepository<WordPack>, IWordPackRepository
{
    public WordPackRepository(AppDbContext db) : base(db) { }

    /// <summary>
    /// CÓ theo dõi thay đổi (không AsNoTracking).
    ///
    /// 🔧 (lượt soi độc lập) Lý do TỪNG ghi ở đây là "đường ẩn bộ cần thực thể được theo dõi" —
    /// sai đường gọi: WordShooterController.Hide dùng GetByIdAsync, không dùng hàm này.
    ///
    /// Lý do thật thì nhẹ hơn: cả ba nơi gọi hàm này (dựng ván solo, mở phòng đấu, lưu ván) chỉ
    /// ĐỌC, nên AsNoTracking sẽ nhanh hơn một chút. Không thêm vào vì hàm nạp kèm thẻ con và bộ
    /// chỉ vài chục thẻ — khoản tiết kiệm không đo được, còn một đường ghi trong tương lai mà
    /// quên mất AsNoTracking thì sẽ hỏng kiểu im lặng (gọi UpdateAsync mà không có gì được ghi).
    /// </summary>
    /// <remarks>
    /// Include TRẦN, không dùng "filtered include" (<c>Include(p =&gt; p.Items.OrderBy(...))</c>):
    /// EF Core 8 có hỗ trợ dạng đó, nhưng KHÔNG nơi nào trong dự án dùng, và luật 2.4 bước 7 nói
    /// mọi API .NET dùng lần đầu phải đối chiếu với một chỗ dự án đã dùng trước. Sắp xếp là việc
    /// của tầng gọi — rẻ, vì một bộ chỉ vài chục thẻ.
    /// </remarks>
    public async Task<WordPack?> GetWithItemsAsync(Guid id, CancellationToken ct = default)
        => await _set
            .Include(p => p.Items)
            .FirstOrDefaultAsync(p => p.Id == id, ct);

    /// <summary>AsNoTracking: danh sách chỉ để hiển thị.</summary>
    public async Task<IReadOnlyList<WordPack>> GetByUserIdAsync(Guid userId, CancellationToken ct = default)
        => await _set.AsNoTracking()
            .Include(p => p.Items)
            .Where(p => p.UserId == userId && p.IsActive)
            .OrderByDescending(p => p.CreatedAt)
            .ToListAsync(ct);
}
