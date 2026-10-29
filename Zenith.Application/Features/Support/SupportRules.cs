using Zenith.Application.Features.Notifications;

namespace Zenith.Application.Features.Support;

/// <summary>
/// 🆕 (2026-09-12, đợt 10) Luật HỘP THƯ HỖ TRỢ / GÓP Ý giữa sinh viên và nhóm Admin.
/// Hàm thuần — controller chỉ gọi và lưu.
/// </summary>
public static class SupportRules
{
    public const int MaxSubject = 150;
    public const int MaxBody = 2000;

    public enum Kind { Support = 0, Feedback = 1 }
    public enum Status { New = 0, InProgress = 1, Done = 2 }

    public static string KindLabel(int k) => k == (int)Kind.Feedback ? "Góp ý" : "Hỗ trợ";
    public static string KindIcon(int k) => k == (int)Kind.Feedback ? "💡" : "🛟";
    public static string StatusLabel(int s) => s switch { 1 => "Đang xử lý", 2 => "Đã xong", _ => "Mới" };
    public static bool IsValidKind(int k) => k is 0 or 1;
    public static bool IsValidStatus(int s) => s is 0 or 1 or 2;

    public static List<string> Validate(string? subject, string? body, bool isNewThread)
    {
        var loi = new List<string>();
        if (isNewThread)
        {
            if (string.IsNullOrWhiteSpace(subject)) loi.Add("Hãy ghi tiêu đề ngắn cho vấn đề.");
            else if (subject.Trim().Length > MaxSubject) loi.Add($"Tiêu đề tối đa {MaxSubject} ký tự.");
        }
        if (string.IsNullOrWhiteSpace(body)) loi.Add("Tin nhắn không được trống.");
        else if (body.Trim().Length > MaxBody) loi.Add($"Tin nhắn tối đa {MaxBody} ký tự.");
        return loi;
    }

    /// <summary>
    /// Trạng thái SAU một tin nhắn mới:
    ///   • Admin trả lời một thư "Mới" ⇒ "Đang xử lý" (sinh viên thấy ngay là đã có người nhận);
    ///   • sinh viên nhắn tiếp vào thư "Đã xong" ⇒ mở lại thành "Mới" — vấn đề chưa thật sự xong,
    ///     và nếu giữ "Đã xong" thì tin đó chìm trong bộ lọc, không Admin nào thấy;
    ///   • còn lại giữ nguyên (Admin tự chuyển "Đã xong" bằng tay — chỉ con người biết khi nào xong).
    /// </summary>
    public static Status NextStatusOnMessage(Status current, bool fromAdmin)
    {
        if (fromAdmin && current == Status.New) return Status.InProgress;
        if (!fromAdmin && current == Status.Done) return Status.New;
        return current;
    }

    public sealed record ThreadInfo(Guid Id, string Subject, int Kind, DateTime LastMessageAtUtc);

    /// <summary>
    /// Thư có tin CHƯA ĐỌC ⇒ mục chuông. Id gắn mốc thời gian tin cuối: tin mới trong cùng một thư
    /// phải làm chấm đỏ sáng lại, dù người dùng đã "đọc" mục chuông của tin trước.
    /// </summary>
    public static List<NotificationRules.Item> UnreadToNotifications(IReadOnlyList<ThreadInfo>? threads, bool forAdmin)
        => (threads ?? Array.Empty<ThreadInfo>()).Select(t => new NotificationRules.Item(
                $"support:{t.Id}:{t.LastMessageAtUtc.Ticks}", NotificationRules.Kind.SupportReply, forAdmin ? "📥" : "💬",
                forAdmin ? $"{KindLabel(t.Kind)} mới: {t.Subject}" : $"Admin đã trả lời: {t.Subject}",
                forAdmin ? "Sinh viên đang chờ phản hồi trong hộp thư." : "Bấm để xem và nhắn tiếp.",
                forAdmin ? $"/admin/support/{t.Id}" : $"/support/thread/{t.Id}",
                t.LastMessageAtUtc, 0)).ToList();
}
