using Zenith.Application.Common;
using Microsoft.EntityFrameworkCore;
using Zenith.Domain.Entities;
using Zenith.Domain.Interfaces.Repositories;
using Zenith.Infrastructure.Data;

namespace Zenith.Infrastructure.Repositories;

public class ActivityLogRepository : BaseRepository<UserActivityLog>, IActivityLogRepository
{
    // 🆕 (2026-11-16, đợt 41) Bộ nhớ đệm đọc của request — xem RequestReadCache.
    private readonly RequestReadCache? _cache;
    private static readonly Type[] PhuThuocNhatKy = { typeof(UserActivityLog) };

    public ActivityLogRepository(AppDbContext db, RequestReadCache? cache = null) : base(db) { _cache = cache; }
    public async Task<int> CountRecentAsync(Guid userId, int days, CancellationToken ct = default)
    {
        var since = DateTime.UtcNow.AddDays(-days);
        return await _set.CountAsync(x => x.UserId == userId && x.Timestamp >= since, ct);
    }
    /// <summary>
    /// 🔧 (2026-09-03) Gom nhóm DƯỚI SQL thay vì kéo cả bảng lên rồi gom trong bộ nhớ.
    ///
    /// Bản cũ gọi ToListAsync() trên TOÀN BỘ nhật ký của người dùng rồi mới GroupBy. Mỗi lượt
    /// chat, mỗi lần ôn một thẻ, mỗi lần nộp bài đều ghi một dòng vào bảng này, nên với người
    /// dùng chăm chỉ đó là hàng chục nghìn dòng bị kéo qua mạng và dựng thành hàng chục nghìn
    /// đối tượng — chỉ để tính ra MỘT con số từ 0 đến 23. Truy vấn này lại nằm trên đường
    /// dựng Bảng điều khiển, tức là trang đầu tiên người dùng thấy sau khi đăng nhập.
    ///
    /// EF Core 8 dịch được x.Timestamp.Hour thành DATEPART(hour, …), nên SQL Server trả về
    /// tối đa 24 dòng. Cố ý dùng dạng GroupBy + Select(hàm tổng hợp) — đây là hình dạng EF
    /// bảo đảm dịch được; xếp thứ tự làm ở phía C# trên đúng 24 dòng đó cho chắc chắn.
    ///
    /// ThenBy(Hour) là tie-break tất định: hai khung giờ bằng điểm thì luôn chọn khung sớm
    /// hơn, thay vì phụ thuộc thứ tự SQL Server trả về (không được đặc tả).
    /// </summary>
    public async Task<int?> GetBestStudyHourAsync(Guid userId, CancellationToken ct = default)
    {
        var khungGio = await _set.AsNoTracking()
            .Where(x => x.UserId == userId)
            .GroupBy(x => x.Timestamp.Hour)
            .Select(g => new { Gio = g.Key, SoLan = g.Count() })
            .ToListAsync(ct);

        if (khungGio.Count == 0) return null;

        // 🔧 (2026-12-02, đợt 47) Timestamp lưu theo UTC, nên giờ gom được ở trên là GIỜ UTC. Bản cũ trả thẳng con số đó:
        // học lúc 19:50 tối (giờ Việt Nam) thì trang Điểm yếu ghi "Giờ học hiệu quả nhất: 12h – 13h" — thấy ngay khi chạy thử
        // trên web thật. Gợi ý giờ đặt lịch học (PlanSuggester) dùng cùng con số nên cũng lệch 7 tiếng. Đổi sang giờ Việt Nam
        // ở đây, một chỗ cho mọi nơi dùng. Việt Nam không có giờ mùa hè nên đổi theo một mốc bất kỳ là đúng quanh năm.
        var gioUtc = khungGio
            .OrderByDescending(x => x.SoLan)
            .ThenBy(x => x.Gio)
            .First().Gio;
        return VietnamTime.FromUtc(new DateTime(2000, 1, 1, gioUtc, 0, 0, DateTimeKind.Utc)).Hour;
    }
    public async Task LogAsync(Guid userId, string action, string? metadataJson = null, CancellationToken ct = default)
        => await _set.AddAsync(new UserActivityLog { UserId = userId, Action = action, MetadataJson = metadataJson, Timestamp = DateTime.UtcNow }, ct);

    // 🆕 (2026-12-11, đợt 53) Đếm dưới SQL — trang Ôn thẻ gọi mỗi lần mở, không kéo các dòng về bộ nhớ.
    public async Task<int> CountByActionPrefixAsync(Guid userId, string actionPrefix, CancellationToken ct = default)
        => await _set.AsNoTracking().CountAsync(x => x.UserId == userId && x.Action.StartsWith(actionPrefix), ct);

    public async Task<int> GetMaxPerUserCountByActionPrefixAsync(string actionPrefix, CancellationToken ct = default)
        => await _set.AsNoTracking()
            .Where(x => x.Action.StartsWith(actionPrefix))
            .GroupBy(x => x.UserId)
            .Select(g => (int?)g.Count())
            .MaxAsync(ct) ?? 0;   // MaxAsync trên tập rỗng ném lỗi; (int?) cho nó trả null thay vì ném

    // 🆕 (2026-12-10, đợt 52) Lọc + sắp + cắt dưới SQL; chỉ kéo hai cột cần dùng.
    public async Task<IReadOnlyList<(DateTime Timestamp, string MetadataJson)>> GetChatIntentLogsAsync(
        DateTime sinceUtc, int max, CancellationToken ct = default)
    {
        var ds = await _set.AsNoTracking()
            .Where(x => x.Action.StartsWith("RagChat:") && x.MetadataJson != null && x.Timestamp >= sinceUtc)
            .OrderByDescending(x => x.Timestamp)
            .Take(max)
            .Select(x => new { x.Timestamp, x.MetadataJson })
            .ToListAsync(ct);
        return ds.Select(x => (x.Timestamp, x.MetadataJson!)).ToList();
    }

    // 🆕 (2026-09-02, đợt 4) AsNoTracking vì job huấn luyện chỉ ĐỌC — không bắt EF theo dõi
    // hàng nghìn thực thể mà nó sẽ không bao giờ sửa.
    public async Task<IReadOnlyList<UserActivityLog>> GetReviewLogsAsync(
        Guid userId, string actionPrefix, CancellationToken ct = default)
        => await _set.AsNoTracking()
            .Where(x => x.UserId == userId && x.Action.StartsWith(actionPrefix))
            .OrderBy(x => x.Timestamp)
            .ToListAsync(ct);

    public async Task<IReadOnlyList<Guid>> GetUserIdsWithEnoughReviewsAsync(
        string actionPrefix, int minReviews, CancellationToken ct = default)
        => await _set.AsNoTracking()
            .Where(x => x.Action.StartsWith(actionPrefix))
            .GroupBy(x => x.UserId)
            .Where(g => g.Count() >= minReviews)
            .Select(g => g.Key)
            .ToListAsync(ct);

    /// <summary>
    /// 🆕 (2026-09-07, đợt 7) Gom số lượt hoạt động theo NGÀY GIỜ VIỆT NAM, ngay dưới SQL.
    ///
    /// ━━ VÌ SAO CỘNG THẲNG 7 GIỜ THAY VÌ GỌI VietnamTime ━━━━━━━━━━━━━━━━━━━━━━━━━━━━
    /// Biểu thức trong <c>GroupBy</c> phải DỊCH ĐƯỢC sang SQL. <c>VietnamTime.FromUtc</c> là
    /// một hàm C# thường; đưa nó vào đây thì EF không dịch được và sẽ lặng lẽ chuyển sang
    /// đánh giá phía client — tức kéo toàn bộ nhật ký lên bộ nhớ, đúng thứ hàm này sinh ra để
    /// tránh. (Từ EF Core 3 trở đi trường hợp này ném thay vì âm thầm, nhưng chỉ khi nó nằm ở
    /// vị trí EF nhận ra được; không đáng để thử.)
    ///
    /// Cộng 7 giờ là phép quy đổi ĐÚNG TUYỆT ĐỐI, không phải xấp xỉ: Việt Nam bỏ giờ mùa hè
    /// từ 1975 nên chênh lệch với UTC luôn là +07:00. Đây cũng chính là mốc dự phòng mà
    /// VietnamTime dùng khi không tra được múi giờ hệ thống, nên hai đường cho cùng kết quả.
    ///
    /// <c>.Date</c> dịch thành CONVERT(date, …) và <c>AddHours</c> thành DATEADD, nên toàn bộ
    /// phép gom chạy trên máy chủ và trả về tối đa 126 dòng.
    /// </summary>
    ///
    /// 🔧 (2026-11-16, đợt 41) Nhớ trong request (RequestReadCache): Bảng điều khiển và phần huy hiệu dùng chung lời gọi
    /// "toàn thời gian" này. Khoá gồm cả mốc thời gian lẫn danh sách tiền tố, nên hai lời gọi khác tham số không lẫn nhau.
    public Task<IReadOnlyList<(DateTime DateVn, int Count)>> GetDailyActivityAsync(
        Guid userId, DateTime sinceUtc,
        IReadOnlyList<string>? actionPrefixes = null, CancellationToken ct = default)
    {
        if (_cache is null) return DemTheoNgayAsync(userId, sinceUtc, actionPrefixes, ct);
        var khoa = "hoat-dong-theo-ngay:" + userId.ToString("N") + ":" + sinceUtc.Ticks + ":"
                   + (actionPrefixes is null ? "*" : string.Join("|", actionPrefixes));
        return _cache.GetOrLoadAsync(khoa, PhuThuocNhatKy, () => DemTheoNgayAsync(userId, sinceUtc, actionPrefixes, ct));
    }

    private async Task<IReadOnlyList<(DateTime DateVn, int Count)>> DemTheoNgayAsync(
        Guid userId, DateTime sinceUtc, IReadOnlyList<string>? actionPrefixes, CancellationToken ct)
    {
        var q = _set.AsNoTracking()
            .Where(x => x.UserId == userId && x.Timestamp >= sinceUtc);

        // 🔧 (2026-09-07) Lọc theo tiền tố hành động NGAY DƯỚI SQL.
        //
        // Dựng mệnh đề OR bằng cách gộp dần các biểu thức thay vì dùng
        // `prefixes.Any(p => x.Action.StartsWith(p))` — dạng sau EF Core 8 KHÔNG dịch được
        // (nó phải duyệt một tập nằm trong bộ nhớ cho từng dòng), và khi đó hoặc ném hoặc
        // rơi về đánh giá phía client, tức kéo cả bảng lên — đúng thứ hàm này sinh ra để tránh.
        //
        // Số tiền tố là hằng số trong mã nguồn (9 mục), không phải dữ liệu người dùng, nên
        // mệnh đề OR luôn ngắn và kế hoạch truy vấn ổn định.
        if (actionPrefixes is { Count: > 0 })
        {
            var loc = PredicateStartsWith(actionPrefixes);
            q = q.Where(loc);
        }

        var rows = await q
            .GroupBy(x => x.Timestamp.AddHours(7).Date)
            .Select(g => new { Ngay = g.Key, SoLan = g.Count() })
            .ToListAsync(ct);

        // Sắp ở phía C# trên vài trăm dòng: thứ tự SQL Server trả về khi GROUP BY không được
        // đặc tả, và lớp StudyStreak phía trên tuy không phụ thuộc thứ tự nhưng test thì có.
        return rows
            .OrderBy(r => r.Ngay)
            .Select(r => (r.Ngay, r.SoLan))
            .ToList();
    }

    /// <summary>
    /// 🆕 (2026-09-07, đợt 7) Xem chú thích ở IActivityLogRepository: hàm này thay cho một
    /// lời gọi FindAsync kéo cả bảng về chỉ để lấy năm dòng.
    ///
    /// TOP + ORDER BY chạy dưới SQL nên chỉ đúng <paramref name="count"/> dòng đi qua mạng.
    /// Math.Max(1, …) chặn dưới: Take(0) hoặc Take(số âm) tạo ra truy vấn vô nghĩa.
    /// </summary>
    public async Task<IReadOnlyList<UserActivityLog>> GetRecentAsync(
        Guid userId, int count, IReadOnlyList<string>? actionPrefixes = null, CancellationToken ct = default)
    {
        var q = _set.AsNoTracking().Where(x => x.UserId == userId);
        // 🆕 (2026-11-11, đợt 40) Lọc tiền tố dưới SQL — cùng biểu thức OR các LIKE mà GetDailyActivityAsync dùng.
        if (actionPrefixes is { Count: > 0 }) q = q.Where(PredicateStartsWith(actionPrefixes));
        return await q
            .OrderByDescending(x => x.Timestamp)
            // 🔧 (2026-09-07) count <= 0 ⇒ TRẢ VỀ RỖNG, không phải một dòng.
            //
            // Math.Max(1, count) biến "xin 0 bản ghi" thành "cho 1 bản ghi". Người gọi dựng
            // một danh sách rỗng lại nhận đúng một phần tử — sai lệch nhỏ nhưng không ai
            // ngờ tới, và Take(số âm) thì ném thẳng ArgumentException nên vẫn phải chặn.
            .Take(count <= 0 ? 0 : count)
            .ToListAsync(ct);
    }

    /// <summary>
    /// Dựng biểu thức "Action bắt đầu bằng một trong các tiền tố" để EF dịch được thành
    /// một chuỗi OR các LIKE 'tien-to%'.
    /// </summary>
    private static System.Linq.Expressions.Expression<Func<UserActivityLog, bool>>
        PredicateStartsWith(IReadOnlyList<string> prefixes)
    {
        var tham = System.Linq.Expressions.Expression.Parameter(typeof(UserActivityLog), "x");
        var cot  = System.Linq.Expressions.Expression.Property(tham, nameof(UserActivityLog.Action));
        var ham  = typeof(string).GetMethod(nameof(string.StartsWith), new[] { typeof(string) })!;

        System.Linq.Expressions.Expression? than = null;
        foreach (var p in prefixes)
        {
            var goi = System.Linq.Expressions.Expression.Call(
                cot, ham, System.Linq.Expressions.Expression.Constant(p, typeof(string)));
            than = than == null ? goi : System.Linq.Expressions.Expression.OrElse(than, goi);
        }

        // Danh sách rỗng đã bị chặn ở nơi gọi; giữ lưới an toàn để hàm này tự đứng vững.
        than ??= System.Linq.Expressions.Expression.Constant(true);

        return System.Linq.Expressions.Expression.Lambda<Func<UserActivityLog, bool>>(than, tham);
    }
}
