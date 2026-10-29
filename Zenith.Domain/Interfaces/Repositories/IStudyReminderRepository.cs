using Zenith.Domain.Entities;

namespace Zenith.Domain.Interfaces.Repositories;

/// <summary>🆕 (2026-09-11, đợt 9) Kho lịch học — xem <see cref="StudyReminder"/>.</summary>
public interface IStudyReminderRepository : IRepository<StudyReminder>
{
    /// <summary>Mọi lịch CHƯA XONG của một người, sớm nhất trước.</summary>
    Task<IReadOnlyList<StudyReminder>> GetActiveByUserAsync(Guid userId, CancellationToken ct = default);
}
