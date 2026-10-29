namespace Zenith.Application.Common;

/// <summary>
/// 🆕 (2026-09-03) Quy đổi giờ UTC sang GIỜ VIỆT NAM một cách tường minh.
///
/// ━━ VÌ SAO PHẢI CÓ LỚP NÀY ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
/// Bản trước dựa vào <c>DateTime.Now</c> và một dòng
/// <c>Environment.SetEnvironmentVariable("TZ", "Asia/Ho_Chi_Minh")</c> ở đầu Program.cs.
/// Cách đó KHÔNG chạy: trên Linux, .NET đọc múi giờ hệ thống MỘT LẦN rồi cache lại trong
/// <c>TimeZoneInfo.Local</c>, và đặt biến môi trường TZ sau khi tiến trình đã khởi động thì
/// không có ai gọi <c>tzset()</c> để nạp lại. Container thường chạy UTC, nên trên thực tế
/// <c>DateTime.Now</c> ≡ giờ UTC, lệch 7 tiếng so với điều đoạn chú thích khẳng định.
///
/// Hậu quả cụ thể, và là loại lỗi không ai để ý vì nó vẫn "chạy": mốc nhân đôi XP buổi sáng
/// (giờ &lt; 12) áp dụng cho người nộp bài lúc 12h–19h giờ Việt Nam, còn người học thật sự
/// vào 5h–7h sáng thì KHÔNG được thưởng. Tiêu đề Thử thách hằng ngày cũng ghi sai ngày
/// trong khoảng 17h–24h.
///
/// ━━ VÌ SAO TRA THEO HAI TÊN ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
/// Windows và Linux dùng hai bộ định danh múi giờ khác nhau ("SE Asia Standard Time" vs
/// "Asia/Ho_Chi_Minh"). .NET 8 có cơ chế quy đổi qua lại nhưng nó phụ thuộc gói ICU có mặt
/// hay không — mà ảnh chạy ASP.NET tối giản thường bật chế độ invariant globalization và
/// không có ICU. Thử cả hai tên rồi mới lùi về mốc cứng +07:00 là cách duy nhất chắc chắn
/// chạy đúng trên cả máy phát triển (Windows) lẫn máy triển khai (Linux).
///
/// Việt Nam không áp dụng giờ mùa hè từ năm 1975, nên mốc cứng +07:00 là bản dự phòng ĐÚNG
/// chứ không phải xấp xỉ.
/// </summary>
public static class VietnamTime
{
    private static readonly TimeSpan FallbackOffset = TimeSpan.FromHours(7);

    private static readonly TimeZoneInfo? Zone = TimKiemMuiGio();

    private static TimeZoneInfo? TimKiemMuiGio()
    {
        foreach (var id in new[] { "Asia/Ho_Chi_Minh", "SE Asia Standard Time", "Asia/Saigon" })
        {
            try { return TimeZoneInfo.FindSystemTimeZoneById(id); }
            catch (TimeZoneNotFoundException) { }
            catch (InvalidTimeZoneException) { }
        }
        return null;   // không tra được ⇒ dùng mốc cứng, xem chú thích đầu lớp
    }

    /// <summary>Quy đổi một mốc UTC sang giờ Việt Nam.</summary>
    public static DateTime FromUtc(DateTime utc)
    {
        // Chuẩn hoá Kind trước: ConvertTimeFromUtc NÉM ArgumentException nếu Kind là Local.
        var mocUtc = utc.Kind == DateTimeKind.Utc
            ? utc
            : DateTime.SpecifyKind(utc, DateTimeKind.Utc);

        return Zone != null
            ? TimeZoneInfo.ConvertTimeFromUtc(mocUtc, Zone)
            : mocUtc + FallbackOffset;
    }

    /// <summary>
    /// Thời điểm hiện tại theo giờ Việt Nam. Chỉ dùng cho những quy tắc thực sự gắn với
    /// giờ địa phương (thưởng buổi sáng, tiêu đề theo ngày). Mọi thứ lưu xuống cơ sở dữ
    /// liệu vẫn phải là <c>DateTime.UtcNow</c>.
    /// </summary>
    public static DateTime Now => FromUtc(DateTime.UtcNow);

    /// <summary>
    /// 🆕 (2026-09-11, đợt 9) Chiều ngược của <see cref="FromUtc"/>: giờ Việt Nam người học nhập
    /// (ô datetime-local không mang múi giờ) → UTC để lưu. Cùng đường tra múi giờ và cùng mốc dự
    /// phòng +7 như FromUtc, để đổi đi rồi đổi lại luôn ra đúng con số ban đầu.
    /// </summary>
    public static DateTime ToUtc(DateTime vietnamLocal)
    {
        var moc = DateTime.SpecifyKind(vietnamLocal, DateTimeKind.Unspecified);
        return Zone != null
            ? TimeZoneInfo.ConvertTimeToUtc(moc, Zone)
            : DateTime.SpecifyKind(moc - FallbackOffset, DateTimeKind.Utc);
    }
}
