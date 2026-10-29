using Microsoft.EntityFrameworkCore;
using Zenith.Domain.Entities;
using Zenith.Domain.Interfaces.Repositories;
using Zenith.Infrastructure.Data;

namespace Zenith.Infrastructure.Repositories;

public class WeaknessSnapshotRepository : BaseRepository<WeaknessSnapshot>, IWeaknessSnapshotRepository
{
    public WeaknessSnapshotRepository(AppDbContext db) : base(db) { }

    public async Task<WeaknessSnapshot?> GetLatestAsync(Guid userId, CancellationToken ct = default)
        => await _set.Where(s => s.UserId == userId).OrderByDescending(s => s.SnapshotDate).FirstOrDefaultAsync(ct);

    // 🆕 (2026-09-28, đợt 18) AsNoTracking: chỉ đọc để so sánh, không sửa. Xem lý do đầy đủ ở
    // IWeaknessSnapshotRepository — tóm tắt: ảnh chụp "mới nhất" có thể là ảnh vừa được ghi
    // trong CÙNG lần tải trang, nên so với nó thì hiệu số luôn bằng 0.
    public async Task<WeaknessSnapshot?> GetLatestBeforeAsync(Guid userId, DateTime truocUtc, CancellationToken ct = default)
        => await _set.AsNoTracking()
            .Where(s => s.UserId == userId && s.SnapshotDate < truocUtc)
            .OrderByDescending(s => s.SnapshotDate)
            .FirstOrDefaultAsync(ct);

    /// <summary>
    /// 🆕 (2026-09-01) Lịch sử snapshot để vẽ biểu đồ xu hướng.
    /// AsNoTracking vì chỉ đọc để hiển thị, không sửa gì.
    /// </summary>
    public async Task<IReadOnlyList<WeaknessSnapshot>> GetHistoryAsync(Guid userId, int days, CancellationToken ct = default)
    {
        var since = DateTime.UtcNow.AddDays(-Math.Max(1, days));
        return await _set.AsNoTracking()
            .Where(s => s.UserId == userId && s.SnapshotDate >= since)
            .OrderBy(s => s.SnapshotDate)
            .ToListAsync(ct);
    }
}
