namespace Zenith.Application.Features.Reminders;

/// <summary>
/// 🆕 (2026-09-11, đợt 9) Luật của LỊCH HỌC: kiểm dữ liệu nhập, tính lần lặp kế tiếp, và quyết
/// định lịch nào phải hiện lên chuông thông báo.
///
/// Hàm thuần, thời gian truyền vào — cùng quy ước với FsrsScheduler, StudyStreak…
/// </summary>
public static class ReminderRules
{
    public const int MaxTitle = 120;
    public const int MaxNote = 500;

    /// <summary>Mỗi người tối đa ngần này lịch đang chờ. Nhiều hơn là lịch biến thành danh sách việc, chuông kêu liên tục mất tác dụng.</summary>
    public const int MaxActivePerUser = 30;

    /// <summary>Lịch sắp tới trong khoảng này mới hiện "sắp tới" trên chuông.</summary>
    public static readonly TimeSpan UpcomingWindow = TimeSpan.FromHours(3);

    /// <summary>
    /// Cho phép đặt giờ lùi về quá khứ tối đa ngần này. Không cho lùi xa hơn: đặt lịch "hôm
    /// qua" gần như luôn là chọn nhầm ngày, và nó sẽ réo ngay khi vừa lưu.
    /// Cho lùi 10 phút vì người học hay đặt "bây giờ" và gõ mất một hai phút.
    /// </summary>
    public static readonly TimeSpan PastTolerance = TimeSpan.FromMinutes(10);

    public enum Repeat { None = 0, Daily = 1, Weekly = 2 }

    public static readonly IReadOnlyList<string> Kinds = new[] { "document", "quiz", "flashcards", "custom" };

    /// <summary>Kiểm dữ liệu form. Trả danh sách lỗi (rỗng = hợp lệ), viết bằng câu người dùng hiểu.</summary>
    public static List<string> Validate(string? title, string? kind, DateTime dueAtUtc, int repeat, string? note, int activeCount, DateTime nowUtc)
    {
        var loi = new List<string>();
        if (string.IsNullOrWhiteSpace(title)) loi.Add("Hãy đặt tên cho buổi học, ví dụ \"Ôn Cơ sở dữ liệu\".");
        else if (title.Trim().Length > MaxTitle) loi.Add($"Tên buổi học tối đa {MaxTitle} ký tự.");
        if (kind is null || !Kinds.Contains(kind)) loi.Add("Loại bài học không hợp lệ.");
        if (!Enum.IsDefined(typeof(Repeat), repeat)) loi.Add("Kiểu lặp lại không hợp lệ.");
        if (dueAtUtc < nowUtc - PastTolerance) loi.Add("Giờ học đã qua — hãy chọn một thời điểm sắp tới.");
        if (note != null && note.Length > MaxNote) loi.Add($"Ghi chú tối đa {MaxNote} ký tự.");
        if (activeCount >= MaxActivePerUser) loi.Add($"Bạn đã có {MaxActivePerUser} lịch đang chờ — hãy hoàn thành hoặc xoá bớt trước.");
        return loi;
    }

    /// <summary>
    /// Lần học KẾ TIẾP của một lịch lặp, luôn nằm SAU <paramref name="nowUtc"/>.
    ///
    /// Cộng dồn từ mốc cũ chứ không lấy "bây giờ + 1 ngày": lịch 20:00 hằng ngày mà hôm nay
    /// học lúc 21:30 thì lần sau vẫn phải là 20:00 ngày mai, không trôi thành 21:30. Nếu người
    /// học bỏ nhiều ngày, nhảy thẳng tới lần gần nhất trong tương lai thay vì réo bù từng ngày đã lỡ.
    /// Lịch một lần trả null.
    /// </summary>
    public static DateTime? NextOccurrence(DateTime dueAtUtc, int repeat, DateTime nowUtc)
    {
        var buoc = (Repeat)repeat switch
        {
            Repeat.Daily => TimeSpan.FromDays(1),
            Repeat.Weekly => TimeSpan.FromDays(7),
            _ => (TimeSpan?)null
        };
        if (buoc is null) return null;
        var moc = dueAtUtc;
        if (moc > nowUtc) moc += buoc.Value;   // đánh dấu xong TRƯỚC giờ ⇒ vẫn dời sang lần sau
        else
        {
            var soBuoc = (long)Math.Floor((nowUtc - moc).Ticks / (double)buoc.Value.Ticks) + 1;
            moc += TimeSpan.FromTicks(buoc.Value.Ticks * soBuoc);
        }
        return moc;
    }

    public sealed record ReminderInfo(Guid Id, string Title, string Url, DateTime DueAtUtc, int Repeat);

    /// <summary>
    /// Lịch đã TỚI GIỜ ⇒ thông báo ưu tiên cao nhất ("⏰ Đến giờ học"). Lịch trong
    /// <see cref="UpcomingWindow"/> ⇒ thông báo "sắp tới", ưu tiên thấp.
    /// Id gắn cả mốc giờ: lịch lặp sang ngày mới ra Id mới ⇒ chấm đỏ quay lại đúng lúc.
    /// </summary>
    public static List<Notifications.NotificationRules.Item> ToNotifications(
        IReadOnlyList<ReminderInfo>? reminders, DateTime nowUtc, Func<DateTime, DateTime> toLocal)
    {
        var ra = new List<Notifications.NotificationRules.Item>();
        foreach (var r in reminders ?? Array.Empty<ReminderInfo>())
        {
            var moc = r.DueAtUtc.Ticks;
            var gio = toLocal(r.DueAtUtc).ToString("HH:mm", System.Globalization.CultureInfo.InvariantCulture);
            if (r.DueAtUtc <= nowUtc)
                ra.Add(new(
                    $"remind:{r.Id}:{moc}", Notifications.NotificationRules.Kind.Reminder, "⏰",
                    $"Đến giờ học: {r.Title}",
                    $"Lịch bạn đặt lúc {gio}. Bấm để vào học ngay.",
                    r.Url, r.DueAtUtc, -1));
            else if (r.DueAtUtc - nowUtc <= UpcomingWindow)
                ra.Add(new(
                    $"soon:{r.Id}:{moc}", Notifications.NotificationRules.Kind.ReminderSoon, "🗓",
                    $"Sắp tới: {r.Title}",
                    $"Lúc {gio} hôm nay.",
                    r.Url, r.DueAtUtc, 6));
        }
        return ra;
    }

    /// <summary>
    /// Chỉ nhận đường dẫn NỘI BỘ. Url đi thẳng vào thẻ &lt;a href&gt; trong chuông thông báo;
    /// để lọt "https://…" hay "javascript:…" từ form là mở cửa cho chuyển hướng lừa đảo.
    /// "//evil.com" cũng bị chặn — trình duyệt hiểu nó là địa chỉ ngoài.
    /// </summary>
    public static bool IsSafeLocalUrl(string? url)
        => !string.IsNullOrEmpty(url) && url.Length <= 300 && url[0] == '/' && (url.Length == 1 || (url[1] != '/' && url[1] != '\\'));
}
