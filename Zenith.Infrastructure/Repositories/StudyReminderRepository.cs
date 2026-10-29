using Microsoft.EntityFrameworkCore;
using Zenith.Domain.Entities;
using Zenith.Domain.Interfaces.Repositories;
using Zenith.Infrastructure.Data;

namespace Zenith.Infrastructure.Repositories;

/// <summary>🆕 (2026-09-11, đợt 9) Xem <see cref="IStudyReminderRepository"/>.</summary>
public class StudyReminderRepository : BaseRepository<StudyReminder>, IStudyReminderRepository
{
    public StudyReminderRepository(AppDbContext db) : base(db) { }

    // AsNoTracking: danh sách này được chuông thông báo hỏi lại mỗi 2 phút, chỉ để ĐỌC.
    // Theo dõi thay đổi cho nó là tốn bộ nhớ vô ích; lệnh sửa/xoá lấy lại bản ghi bằng GetByIdAsync.
    // Chỉ mục (UserId, DueAtUtc) trong cấu hình phục vụ đúng truy vấn này.
    public async Task<IReadOnlyList<StudyReminder>> GetActiveByUserAsync(Guid userId, CancellationToken ct = default)
        => await _set.AsNoTracking()
            .Where(r => r.UserId == userId && r.DoneAtUtc == null)
            .OrderBy(r => r.DueAtUtc)
            .ToListAsync(ct);
}
