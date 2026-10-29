using Zenith.Application.Common.DTOs.Analysis;
using Zenith.Application.Features.Notifications;
using Zenith.Application.Features.Reminders;

namespace Zenith.Application.Features.Admin;

/// <summary>
/// 🆕 (2026-09-12, đợt 10) Luật cho bảng GIÁM SÁT của Admin và CẢNH BÁO gửi sinh viên.
/// Hàm thuần, thời gian truyền vào — cùng quy ước với mọi luật khác của dự án, để test được
/// ca biên "đúng 7 ngày" mà không phải chờ 7 ngày.
/// </summary>
public static class MonitorRules
{
    public const int MaxAlertTitle = 150;
    public const int MaxAlertBody = 1000;

    /// <summary>Cảnh báo cũ hơn mức này rời khỏi chuông (vẫn còn trong lịch sử của Admin).</summary>
    public static readonly TimeSpan AlertBellWindow = TimeSpan.FromDays(7);

    public enum Attendance { Active = 0, Slipping = 1, Absent = 2 }

    /// <summary>
    /// Chuyên cần theo lần hoạt động gần nhất: ≤ 2 ngày = đang học, ≤ 7 ngày = chững lại, còn lại
    /// (hoặc chưa từng hoạt động) = vắng.
    ///
    /// Vì sao không dùng chuỗi ngày liên tiếp (streak): streak rơi về 0 chỉ vì bỏ MỘT ngày, nên
    /// một sinh viên chăm nhưng nghỉ Chủ nhật sẽ bị báo đỏ mỗi thứ Hai — Admin nhận toàn báo động
    /// giả và thôi tin bảng giám sát. "Bao lâu rồi chưa quay lại" mới là câu Admin thật sự hỏi.
    /// </summary>
    public static Attendance AttendanceOf(DateTime? lastActiveUtc, DateTime nowUtc)
    {
        if (lastActiveUtc is not DateTime t) return Attendance.Absent;
        var tre = nowUtc - t;
        if (tre <= TimeSpan.FromDays(2)) return Attendance.Active;
        if (tre <= TimeSpan.FromDays(7)) return Attendance.Slipping;
        return Attendance.Absent;
    }

    public static string AttendanceLabel(Attendance a) => a switch
    {
        Attendance.Active => "Đang học",
        Attendance.Slipping => "Chững lại",
        _ => "Vắng"
    };

    /// <summary>
    /// Chủ đề YẾU của một sinh viên, yếu nhất trước.
    ///
    /// 🔧 (2026-09-28, đợt 18) Dùng CẬN TRÊN + IsConfident, đúng luật của dự án.
    ///
    /// Bản cũ lọc `TotalQuestions >= 2 && AccuracyPercent < 70` — tỉ lệ THÔ. Chú thích còn tự
    /// nhận đó là "ngưỡng Cần ôn của TopicStatDto", nhưng từ đợt 15 TopicStatDto.Level đã chuyển
    /// hẳn sang UpperBound/LowerBound. Hai nơi nói hai luật khác nhau về cùng một chủ đề.
    ///
    /// Triệu chứng nhìn thấy được: một sinh viên làm 2 câu Đúng/Sai và sai cả hai ⇒ tỉ lệ thô 0%.
    /// Trang Phân tích của em ấy hiện "Chưa rõ" (xám) vì chứng cứ quá mỏng, nhưng bảng giám sát
    /// của giảng viên lại xếp em ấy là YẾU NHẤT LỚP, và AdminController in con số 0% vào cảnh báo
    /// gửi đi. Cảnh báo oan cho một người mới trả lời hai câu.
    ///
    /// `IsConfident` là thứ chặn chuyện đó: chưa đủ chứng cứ thì KHÔNG kết luận gì, thay vì kết
    /// luận điều tệ nhất. Sắp xếp cũng đổi theo UpperBound để thứ tự khớp với trang Phân tích.
    /// </summary>
    public static List<TopicStatDto> WeakTopics(WeaknessReportDto report, int take = 3)
        => report.TopicStats
            .Where(t => t.IsConfident && t.UpperBound < 70)
            .OrderBy(t => t.UpperBound).ThenByDescending(t => t.TotalQuestions)
            .Take(take).ToList();

    /// <summary>
    /// Điểm trung bình của một quiz = trung bình ĐIỂM CAO NHẤT của từng người, không phải trung
    /// bình mọi lượt: một người làm lại 10 lần sẽ kéo lệch điểm cả lớp nếu tính mọi lượt.
    /// NULL khi chưa ai làm (khác với 0 điểm — hiển thị "—" chứ không phải "0").
    /// </summary>
    public static double? AverageBestScore(IEnumerable<(Guid UserId, int Score)> attempts)
    {
        var best = attempts.GroupBy(a => a.UserId).Select(g => g.Max(a => a.Score)).ToList();
        return best.Count == 0 ? null : Math.Round(best.Average(), 1);
    }

    public static List<string> ValidateAlert(string? title, string? body, string? actionUrl)
    {
        var loi = new List<string>();
        if (string.IsNullOrWhiteSpace(title)) loi.Add("Tiêu đề cảnh báo không được trống.");
        else if (title.Trim().Length > MaxAlertTitle) loi.Add($"Tiêu đề tối đa {MaxAlertTitle} ký tự.");
        if (string.IsNullOrWhiteSpace(body)) loi.Add("Hãy ghi rõ sinh viên cần làm lại gì.");
        else if (body.Trim().Length > MaxAlertBody) loi.Add($"Nội dung tối đa {MaxAlertBody} ký tự.");
        // Liên kết "làm lại" do Admin chọn nhưng vẫn phải là đường nội bộ: tài khoản Admin bị chiếm
        // không được biến popup cảnh báo thành chỗ dụ sinh viên sang trang lừa đảo.
        if (!string.IsNullOrWhiteSpace(actionUrl) && !ReminderRules.IsSafeLocalUrl(actionUrl))
            loi.Add("Liên kết phải là đường dẫn trong Zenith (bắt đầu bằng /).");
        return loi;
    }

    public sealed record AlertInfo(Guid Id, string Title, string Body, string? ActionUrl, DateTime CreatedAtUtc, bool IsRead);

    /// <summary>
    /// Cảnh báo ⇒ mục chuông. Chưa đọc: ưu tiên -2, đứng trên cả "đến giờ học" (-1) — Admin đã
    /// chủ động nhắc thì phải là thứ đầu tiên sinh viên thấy. Đã đọc: vẫn ở chuông tới hết
    /// <see cref="AlertBellWindow"/> để xem lại, nhưng tụt xuống cuối.
    /// </summary>
    public static List<NotificationRules.Item> AlertsToNotifications(IReadOnlyList<AlertInfo>? alerts, DateTime nowUtc)
    {
        var ra = new List<NotificationRules.Item>();
        foreach (var a in alerts ?? Array.Empty<AlertInfo>())
        {
            if (nowUtc - a.CreatedAtUtc > AlertBellWindow) continue;
            var body = a.Body.Length <= 120 ? a.Body : a.Body[..119].TrimEnd() + "…";
            ra.Add(new NotificationRules.Item($"alert:{a.Id}", NotificationRules.Kind.AdminAlert, "📣",
                "Admin nhắc: " + a.Title, body,
                ReminderRules.IsSafeLocalUrl(a.ActionUrl) ? a.ActionUrl! : "/course",
                a.CreatedAtUtc, a.IsRead ? 7 : -2));
        }
        return ra;
    }
}
