namespace Zenith.Application.Common;

/// <summary>
/// 🆕 (2026-10-07, đợt 23) LUẬT của hạn mức AI theo ngày cho mỗi người dùng — hàm thuần, thời
/// gian là tham số.
///
/// ━━ LỖ HỔNG NÓ VÁ ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
/// Chính sách "ai" của rate limiter (đợt 29/08) cho 20 lượt MỖI PHÚT mỗi người. Nó chặn được
/// bấm loạn, nhưng không chặn được dùng đều tay: 20 × 60 × 24 = 28 800 lượt gọi mô hình mỗi
/// ngày từ MỘT tài khoản, mỗi lượt tốn tiền thật của hệ thống. Một script gọi đều 19 lượt/phút
/// không bao giờ chạm trần phút mà đốt hết ngân sách trong một đêm.
///
/// Hạn mức ngày là lớp chặn thứ hai, đặt ở mức một người HỌC THẬT khó chạm tới
/// (<see cref="DefaultDailyLimit"/> lượt) nhưng chặn đứng kiểu dùng ở trên.
///
/// "Ngày" tính theo giờ VIỆT NAM: hạn mức làm mới lúc nửa đêm của người dùng, không phải lúc
/// 7 giờ sáng (nửa đêm UTC) — mốc mà không sinh viên nào đoán ra.
/// </summary>
public static class AiQuotaRules
{
    /// <summary>
    /// 200 lượt/ngày. Một buổi học nặng (hỏi 60 câu — mỗi câu 2 lượt vì có gợi ý câu hỏi tiếp —
    /// sinh 5 bộ quiz, 5 bộ thẻ, vài lần phân tích) vào khoảng 140 lượt; 200 để dư một quãng.
    /// </summary>
    public const int DefaultDailyLimit = 200;

    /// <summary>
    /// Đọc cấu hình "Ai:DailyQuotaPerUser". Thiếu / không phải số / số âm ⇒ mặc định (hỏng theo
    /// hướng CÓ chặn). Đúng số 0 ⇒ không giới hạn — phải ghi rõ 0 mới tắt được.
    /// </summary>
    public static int ResolveLimit(string? configured)
    {
        if (!int.TryParse(configured, out var n) || n < 0) return DefaultDailyLimit;
        return n;
    }

    /// <summary>Ngày (giờ Việt Nam) mà một thời điểm UTC rơi vào.</summary>
    public static DateOnly DayOf(DateTime utcNow) => DateOnly.FromDateTime(VietnamTime.FromUtc(utcNow));

    /// <summary>Còn được gọi không, biết đã dùng bao nhiêu lượt TRƯỚC lượt này. limit ≤ 0 = không giới hạn.</summary>
    public static bool IsAllowed(int usedBefore, int limit) => limit <= 0 || usedBefore < limit;

    public static int Remaining(int used, int limit) => limit <= 0 ? int.MaxValue : Math.Max(0, limit - used);

    public static string ExceededMessage(int limit)
        => $"Bạn đã dùng hết {limit} lượt AI của hôm nay. Hạn mức làm mới lúc 0 giờ (giờ Việt Nam) — " +
           "trong lúc chờ bạn vẫn đọc tài liệu, ôn thẻ và làm các bài đã có bình thường.";

    /// <summary>
    /// 🆕 (2026-10-29, đợt 33) Đọc "Ai:GlobalDailyQuota" — trần CHUNG cho cả hệ thống mỗi ngày. Khác hạn mức từng người:
    /// thiếu / hỏng / số âm ⇒ 0 = KHÔNG giới hạn (giữ nguyên hành vi cũ cho máy cá nhân); chỉ bật khi ghi một số dương.
    /// </summary>
    public static int ResolveGlobalLimit(string? configured)
        => int.TryParse(configured, out var n) && n > 0 ? n : 0;

    public static string GlobalExceededMessage()
        => "Hệ thống đã dùng hết hạn mức AI chung của hôm nay, sẽ mở lại lúc 0 giờ (giờ Việt Nam). " +
           "Trong lúc chờ bạn vẫn đọc tài liệu, ôn thẻ và làm các bài đã có bình thường.";
}

/// <summary>
/// 🆕 (2026-10-07, đợt 23) Bộ đếm lượt AI theo ngày, giữ trong bộ nhớ. Đăng ký SINGLETON.
///
/// ━━ VÌ SAO TRONG BỘ NHỚ, KHÔNG GHI CƠ SỞ DỮ LIỆU ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
/// Ghi một cột đếm trên bảng Users cho MỖI lượt gọi AI nghĩa là thêm một lệnh UPDATE vào đường
/// đi của chat streaming, và hai request song song của cùng một người (câu trả lời + gợi ý câu
/// hỏi tiếp) tranh nhau đúng một dòng. Đổi lại chỉ được mỗi việc bộ đếm sống qua lần khởi động
/// lại — trong khi rate limiter theo phút và kho phòng thi đấu của dự án vốn cũng nằm trong RAM.
///
/// Giới hạn phải biết: khởi động lại ứng dụng thì mọi bộ đếm về 0; chạy nhiều tiến trình thì
/// mỗi tiến trình đếm riêng. Với triển khai một máy của đồ án thì chấp nhận được, và được ghi
/// trong tài liệu bàn giao.
/// </summary>
public sealed class AiDailyQuota
{
    private readonly object _khoa = new();
    private readonly Dictionary<Guid, (DateOnly Ngay, int DaDung)> _dem = new();
    private DateOnly _ngayDonCuoi;
    private (DateOnly Ngay, int DaDung) _tong;   // 🆕 (đợt 33) bộ đếm chung cả hệ thống

    public int Limit { get; }

    /// <summary>
    /// 🆕 (2026-10-29, đợt 33) TRẦN CHUNG mỗi ngày (≤ 0 = không giới hạn).
    ///
    /// Vì sao thêm khi đưa lên mạng: hạn mức từng người chặn MỘT tài khoản dùng quá tay, nhưng không chặn được NHIỀU tài
    /// khoản — đăng ký mở thì 10 tài khoản lạ × 200 lượt là 2.000 lượt gọi mô hình một ngày trên khoá tiền nạp trước.
    /// Trần chung đặt ở mức một lớp học dùng thật khó chạm, và là thứ bảo đảm tiền trong khoá còn tới buổi bảo vệ.
    /// </summary>
    public int GlobalLimit { get; }

    public AiDailyQuota(int limit, int globalLimit = 0) { Limit = limit; GlobalLimit = globalLimit; }

    /// <param name="Allowed">false ⇒ đã hết hạn mức, lượt này KHÔNG được tính và không được chạy.</param>
    /// <param name="GlobalCap">🆕 (đợt 33) true ⇒ bị chặn vì trần CHUNG của hệ thống chứ không phải hạn mức của người này.</param>
    public readonly record struct Decision(bool Allowed, int Used, int Limit, bool GlobalCap = false);

    /// <summary>Xin một lượt. Được thì đếm luôn; hết thì không đếm (bị từ chối không tốn lượt).</summary>
    public Decision TryConsume(Guid userId, DateTime utcNow)
    {
        var homNay = AiQuotaRules.DayOf(utcNow);
        lock (_khoa)
        {
            DonNgayCu(homNay);

            var daDung = _dem.TryGetValue(userId, out var o) && o.Ngay == homNay ? o.DaDung : 0;
            if (!AiQuotaRules.IsAllowed(daDung, Limit))
                return new Decision(false, daDung, Limit);

            // Trần chung xét SAU hạn mức riêng và trong CÙNG khoá: bị trần chung chặn thì lượt của người này cũng không
            // bị tính (họ không có lỗi gì), và hai yêu cầu song song không thể cùng lọt qua lượt cuối cùng của hệ thống.
            var tongHomNay = _tong.Ngay == homNay ? _tong.DaDung : 0;
            if (!AiQuotaRules.IsAllowed(tongHomNay, GlobalLimit))
                return new Decision(false, daDung, Limit, GlobalCap: true);

            _dem[userId] = (homNay, daDung + 1);
            _tong = (homNay, tongHomNay + 1);
            return new Decision(true, daDung + 1, Limit);
        }
    }

    /// <summary>Số lượt đã dùng hôm nay — cho trang Hồ sơ.</summary>
    public int UsedToday(Guid userId, DateTime utcNow)
    {
        var homNay = AiQuotaRules.DayOf(utcNow);
        lock (_khoa)
            return _dem.TryGetValue(userId, out var o) && o.Ngay == homNay ? o.DaDung : 0;
    }

    /// <summary>
    /// Sang ngày mới thì bỏ hết dòng của ngày cũ — nếu không, từ điển lớn dần theo số người từng
    /// dùng AI kể từ lúc khởi động. Chạy tối đa một lần mỗi ngày.
    /// </summary>
    private void DonNgayCu(DateOnly homNay)
    {
        if (_ngayDonCuoi == homNay) return;
        _ngayDonCuoi = homNay;
        foreach (var id in _dem.Where(kv => kv.Value.Ngay != homNay).Select(kv => kv.Key).ToList())
            _dem.Remove(id);
    }
}
