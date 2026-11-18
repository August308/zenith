using Zenith.Application.Common;
using Microsoft.EntityFrameworkCore;
using Zenith.Domain.Entities;
using Zenith.Domain.Interfaces.Repositories;
using Zenith.Infrastructure.Data;

namespace Zenith.Infrastructure.Repositories;

public class FlashcardRepository : BaseRepository<Flashcard>, IFlashcardRepository
{
    // 🆕 (2026-11-16, đợt 41) Bộ nhớ đệm đọc của request — xem RequestReadCache.
    private readonly RequestReadCache? _cache;
    private static readonly Type[] PhuThuocThe = { typeof(Flashcard) };

    public FlashcardRepository(AppDbContext db, RequestReadCache? cache = null) : base(db) { _cache = cache; }
    public async Task<IReadOnlyList<Flashcard>> GetDueForReviewAsync(Guid userId, CancellationToken ct = default)
        => await _set.Where(f => f.UserId == userId && f.NextReviewAt <= DateTime.UtcNow).OrderBy(f => f.NextReviewAt).ToListAsync(ct);
    // 🔧 (2026-11-16, đợt 41) Nhớ trong request: Bảng điều khiển và Hồ sơ đọc danh sách này hai lần mỗi trang.
    public Task<IReadOnlyList<Flashcard>> GetByUserIdAsync(Guid userId, Guid? documentId = null, CancellationToken ct = default)
    {
        async Task<IReadOnlyList<Flashcard>> Nap()
        {
            var q = _set.Where(f => f.UserId == userId);
            if (documentId.HasValue) q = q.Where(f => f.DocumentId == documentId);
            return await q.OrderByDescending(f => f.CreatedAt).ToListAsync(ct);
        }
        if (_cache is null) return Nap();
        return _cache.GetOrLoadAsync("the-cua:" + userId.ToString("N") + ":" + (documentId?.ToString("N") ?? "*"), PhuThuocThe, Nap);
    }
    /// <summary>
    /// 🆕 (2026-09-29, đợt 20) Xem IFlashcardRepository.GetMasteredTextAsync.
    ///
    /// AsNoTracking + chỉ chọn hai cột: không nơi nào sửa dữ liệu qua đường này, và đưa cả thực thể
    /// vào bộ theo dõi chỉ để đọc hai chuỗi là cái giá không đổi lại được gì.
    ///
    /// FsrsState.Review là số 2 trong enum; so bằng chính enum chứ không viết số, để đổi enum là
    /// trình biên dịch báo chứ không phải người dùng báo.
    /// </summary>
    /// <remarks>
    /// Chiếu sang KIỂU VÔ DANH rồi mới dựng tuple trong bộ nhớ, KHÔNG chiếu thẳng sang
    /// <c>ValueTuple</c> trong biểu thức LINQ: kiểu vô danh là dạng dự án đã dùng nhiều lần
    /// (ActivityLogRepository, DocumentNoteRepository), còn chiếu sang ValueTuple là API dùng lần đầu
    /// — luật 2.4 bước 7 nói mọi API .NET dùng lần đầu phải đối chiếu với một chỗ đã dùng trước.
    /// Phép dựng tuple ở C# không thêm một lượt đi cơ sở dữ liệu nào.
    /// </remarks>
    public async Task<IReadOnlyList<(string? Front, string? Back, double Stability)>> GetMasteredTextAsync(
        Guid userId, double minStabilityDays, CancellationToken ct = default)
    {
        var dong = await _set.AsNoTracking()
            .Where(f => f.UserId == userId
                        && f.State == Zenith.Domain.Enums.FsrsState.Review
                        && f.Stability >= minStabilityDays)
            .Select(f => new { f.Front, f.Back, f.Stability })
            .ToListAsync(ct);

        return dong.Select(d => ((string?)d.Front, (string?)d.Back, d.Stability)).ToList();
    }

    // 🔧 (2026-11-16, đợt 41) Nhớ trong request. Khung trang (ZenithControllerBase) đã đếm con số này CÙNG truy vấn
    // nạp người dùng và đặt sẵn vào bộ nhớ đệm (UserRepository.GetPageFrameAsync) — Bảng điều khiển, Nhắc lịch, Ôn
    // thẻ… gọi lại ở đây là lấy ngay, không thêm vòng mạng. Chấm một thẻ (SaveChanges trên Flashcard) xoá mục này,
    // nên số còn lại sau khi chấm luôn là số mới.
    public Task<int> CountDueAsync(Guid userId, CancellationToken ct = default)
    {
        Task<int> Dem() => _set.CountAsync(f => f.UserId == userId && f.NextReviewAt <= DateTime.UtcNow, ct);
        return _cache is null ? Dem() : _cache.GetOrLoadAsync(RequestReadCache.KhoaTheDenHan(userId), PhuThuocThe, Dem);
    }
}
