using Zenith.Domain.Entities;

namespace Zenith.Domain.Interfaces.Repositories;

public interface IActivityLogRepository : IRepository<UserActivityLog>
{
    Task<int> CountRecentAsync(Guid userId, int days, CancellationToken ct = default);
    Task<int?> GetBestStudyHourAsync(Guid userId, CancellationToken ct = default);
    Task LogAsync(Guid userId, string action, string? metadataJson = null, CancellationToken ct = default);

    /// <summary>
    /// 🆕 (2026-12-10, đợt 52) Dòng nhật ký "RagChat:*" CÓ kèm dự đoán của bộ phân loại tin nhắn (MetadataJson khác null),
    /// mới nhất trước, tối đa <paramref name="max"/> dòng — trang Quản trị → Bộ lọc tin nhắn. Không trả UserId: trang
    /// đó chỉ cần biết mô hình chặn đúng hay sai, không cần biết ai gõ.
    /// </summary>
    Task<IReadOnlyList<(DateTime Timestamp, string MetadataJson)>> GetChatIntentLogsAsync(DateTime sinceUtc, int max, CancellationToken ct = default);

    /// <summary>🆕 (2026-12-11, đợt 53) Số dòng nhật ký của MỘT người có Action bắt đầu bằng tiền tố (vd. số lần ôn thẻ).</summary>
    Task<int> CountByActionPrefixAsync(Guid userId, string actionPrefix, CancellationToken ct = default);

    /// <summary>
    /// 🆕 (2026-12-11, đợt 53) Số dòng lớn nhất mà MỘT người có với tiền tố này (0 nếu chưa ai có) — trang Quản trị → Cá nhân
    /// hoá FSRS dùng để nói thật "người ôn nhiều nhất mới có N lần", không trả về ai là người đó.
    /// </summary>
    Task<int> GetMaxPerUserCountByActionPrefixAsync(string actionPrefix, CancellationToken ct = default);

    /// <summary>
    /// 🆕 (2026-09-02, đợt 4) Lịch sử ôn flashcard của một người, sắp TĂNG dần theo thời gian
    /// — dữ liệu đầu vào để huấn luyện bộ tham số FSRS riêng cho họ.
    ///
    /// Lọc ngay ở tầng SQL theo tiền tố Action thay vì đọc hết rồi lọc trong bộ nhớ: một
    /// người dùng lâu năm có thể có hàng chục nghìn dòng nhật ký đủ loại, mà job này chỉ cần
    /// đúng những dòng ôn thẻ.
    /// </summary>
    Task<IReadOnlyList<UserActivityLog>> GetReviewLogsAsync(
        Guid userId, string actionPrefix, CancellationToken ct = default);

    /// <summary>
    /// 🆕 (2026-09-02, đợt 4) Danh sách người dùng có ít nhất <paramref name="minReviews"/>
    /// lần ôn thẻ — để job hằng tuần chỉ chạy cho những người thực sự đủ dữ liệu, thay vì
    /// quét toàn bộ bảng Users rồi bỏ đi phần lớn.
    /// </summary>
    Task<IReadOnlyList<Guid>> GetUserIdsWithEnoughReviewsAsync(
        string actionPrefix, int minReviews, CancellationToken ct = default);

    /// <summary>
    /// 🆕 (2026-09-07, đợt 7) Số lượt hoạt động theo TỪNG NGÀY GIỜ VIỆT NAM, cho bản đồ nhiệt.
    ///
    /// ━━ VÌ SAO GOM Ở TẦNG SQL ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
    /// 18 tuần của một người dùng chăm chỉ là hàng nghìn dòng nhật ký, mà thứ cần hiển thị
    /// chỉ là tối đa 126 con số. Kéo hết lên rồi gom trong bộ nhớ là đúng cái sai mà
    /// GetBestStudyHourAsync đã phải sửa ở đợt trước — và lần này còn nằm trên đường dựng
    /// Bảng điều khiển, trang đầu tiên người dùng thấy sau khi đăng nhập.
    ///
    /// <paramref name="sinceUtc"/> là mốc UTC; phép quy đổi sang ngày Việt Nam do bên hiện
    /// thực lo (xem chú thích ở ActivityLogRepository để biết vì sao nó không gọi được
    /// VietnamTime bên trong biểu thức LINQ).
    /// </summary>
    /// <param name="actionPrefixes">
    /// 🔧 (2026-09-07) Chỉ đếm những hành động có tiền tố nằm trong danh sách này. Danh sách
    /// rỗng hoặc null ⇒ đếm tất cả.
    ///
    /// PHẢI có, vì bảng này ghi cả "Login"/"Register"/"UpdateProfile": không lọc thì mở ứng
    /// dụng ra là đủ giữ chuỗi ngày học, và con số không còn đo thứ nó nói là đang đo.
    /// Danh sách do tầng Ứng dụng quyết định — xem StudyStreak.StudyActionPrefixes.
    /// </param>
    Task<IReadOnlyList<(DateTime DateVn, int Count)>> GetDailyActivityAsync(
        Guid userId, DateTime sinceUtc,
        IReadOnlyList<string>? actionPrefixes = null, CancellationToken ct = default);

    /// <summary>
    /// 🆕 (2026-09-07, đợt 7) <paramref name="count"/> hoạt động gần nhất.
    ///
    /// Có hàm này vì Bảng điều khiển đang gọi <c>FindAsync(l =&gt; l.UserId == userId)</c> —
    /// tức KÉO TOÀN BỘ nhật ký của người dùng lên bộ nhớ rồi <c>.Take(5)</c>. Với người dùng
    /// lâu năm đó là hàng chục nghìn dòng cho năm dòng hiển thị, ngay trên trang đầu tiên sau
    /// khi đăng nhập. Cùng loại sai lầm mà GetBestStudyHourAsync đã phải sửa ở đợt 5.
    /// </summary>
    /// <param name="actionPrefixes">
    /// 🆕 (2026-11-11, đợt 40) Chỉ lấy hoạt động có Action bắt đầu bằng một trong các tiền tố này (lọc dưới SQL, cùng
    /// cách GetDailyActivityAsync làm). null = mọi hoạt động như trước. Mục "Gần đây" ở Tổng quan truyền
    /// StudyStreak.StudyActionPrefixes: trước đó bốn trên năm dòng là "Đăng nhập" — mở ứng dụng, không phải học.
    /// </param>
    Task<IReadOnlyList<UserActivityLog>> GetRecentAsync(
        Guid userId, int count, IReadOnlyList<string>? actionPrefixes = null, CancellationToken ct = default);
}
