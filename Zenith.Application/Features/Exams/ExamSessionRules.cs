using Zenith.Application.Features.Quizzes;

namespace Zenith.Application.Features.Exams;

/// <summary>
/// 🆕 (2026-10-08, đợt 24) LUẬT CỦA CA THI — trạng thái, hạn nộp của từng người, mã vào thi. Thuần:
/// đồng hồ luôn là tham số.
///
/// ━━ HAI ĐỒNG HỒ CỦA MỘT BÀI LÀM ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
/// Người thi bị ràng bởi HAI mốc và mốc nào tới trước thì thắng:
///   • thời lượng riêng: lúc bắt đầu + số phút làm bài;
///   • giờ đóng ca: cả phòng dừng cùng lúc, kể cả người vào trễ.
/// Vào trễ 20 phút ở một ca 45 phút đóng lúc 9:00 thì chỉ còn tới 9:00 — đúng như thi trên giấy.
/// Cả hai mốc đều do MÁY CHỦ tính; trình duyệt chỉ hiển thị số giây còn lại được gửi xuống.
/// </summary>
public static class ExamSessionRules
{
    public enum SessionState
    {
        /// <summary>Chưa tới giờ mở.</summary>
        Scheduled,
        /// <summary>Đang nhận người vào thi.</summary>
        Open,
        /// <summary>Đã qua giờ đóng.</summary>
        Closed,
        /// <summary>Giảng viên huỷ ca.</summary>
        Cancelled
    }

    public const int MaxTitleChars = 200;
    public const int CodeLength = 6;

    /// <summary>Ca thi dài nhất: 7 ngày (bài kiểm tra về nhà). Dài hơn thì gần như chắc là gõ nhầm ngày.</summary>
    public const int MaxWindowHours = 24 * 7;

    /// <summary>
    /// Dung sai khi nộp: cùng con số với thi thử (ExamClock.GraceSeconds) — bù độ trễ mạng của chính
    /// request nộp bài. Trễ hơn thế thì máy chủ chấm bản đã lưu tự động, không nhận bài gửi kèm.
    /// </summary>
    public const int GraceSeconds = ExamClock.GraceSeconds;

    /// <summary>Bảng ký tự của mã vào thi: bỏ 0/O, 1/I/L vì giám thị ĐỌC mã thành tiếng và sinh viên GÕ lại.</summary>
    public const string CodeAlphabet = "ABCDEFGHJKMNPQRSTUVWXYZ23456789";

    public static SessionState StateOf(DateTime opensAtUtc, DateTime closesAtUtc, bool isCancelled, DateTime nowUtc)
    {
        if (isCancelled) return SessionState.Cancelled;
        if (nowUtc < opensAtUtc) return SessionState.Scheduled;
        return nowUtc < closesAtUtc ? SessionState.Open : SessionState.Closed;
    }

    public static string StateLabel(SessionState state) => state switch
    {
        SessionState.Scheduled => "Chưa mở",
        SessionState.Open      => "Đang mở",
        SessionState.Closed    => "Đã đóng",
        _                      => "Đã huỷ"
    };

    public static List<string> Validate(string? title, DateTime opensAtUtc, DateTime closesAtUtc, int durationMinutes)
    {
        var loi = new List<string>();
        var ten = (title ?? string.Empty).Trim();
        if (ten.Length < 3) loi.Add("Tên ca thi cần ít nhất 3 ký tự.");
        if (ten.Length > MaxTitleChars) loi.Add($"Tên ca thi dài tối đa {MaxTitleChars} ký tự.");

        if (closesAtUtc <= opensAtUtc) loi.Add("Giờ đóng phải sau giờ mở.");
        else if ((closesAtUtc - opensAtUtc).TotalHours > MaxWindowHours) loi.Add($"Một ca thi kéo dài tối đa {MaxWindowHours / 24} ngày.");

        if (durationMinutes < ExamBlueprint.MinDurationMinutes || durationMinutes > ExamBlueprint.MaxDurationMinutes)
            loi.Add($"Thời gian làm bài phải từ {ExamBlueprint.MinDurationMinutes} đến {ExamBlueprint.MaxDurationMinutes} phút.");
        else if (closesAtUtc > opensAtUtc && (closesAtUtc - opensAtUtc).TotalMinutes < durationMinutes)
            loi.Add("Khoảng mở ca ngắn hơn thời gian làm bài — người vào đúng giờ mở cũng không đủ giờ làm.");

        return loi;
    }

    /// <summary>Hạn nộp của MỘT người: mốc nào tới trước giữa (bắt đầu + thời lượng) và giờ đóng ca.</summary>
    public static DateTime DeadlineOf(DateTime startedAtUtc, int durationMinutes, DateTime closesAtUtc)
    {
        var theoThoiLuong = startedAtUtc.AddMinutes(Math.Max(0, durationMinutes));
        return theoThoiLuong < closesAtUtc ? theoThoiLuong : closesAtUtc;
    }

    /// <summary>Số giây còn lại để hiện đồng hồ. Không bao giờ âm.</summary>
    public static int RemainingSeconds(DateTime deadlineUtc, DateTime nowUtc)
    {
        var giay = (deadlineUtc - nowUtc).TotalSeconds;
        if (giay <= 0) return 0;
        return giay >= int.MaxValue ? int.MaxValue : (int)Math.Ceiling(giay);
    }

    /// <summary>Bài gửi kèm request nộp có còn được nhận không (trong hạn + dung sai).</summary>
    public static bool AcceptsPayload(DateTime deadlineUtc, DateTime nowUtc) => nowUtc <= deadlineUtc.AddSeconds(GraceSeconds);

    /// <summary>
    /// Bài làm đã quá hạn mà chưa nộp (đóng trình duyệt, mất mạng, hết pin) ⇒ máy chủ phải tự chốt từ
    /// bản lưu tự động. Việc chốt diễn ra "lười": lần tới có ai mở bài đó hoặc mở bảng kết quả.
    /// </summary>
    public static bool NeedsFinalize(DateTime? submittedAtUtc, DateTime deadlineUtc, DateTime nowUtc)
        => submittedAtUtc == null && nowUtc > deadlineUtc.AddSeconds(GraceSeconds);

    /// <summary>Mã đề cho người vào thi thứ n (đếm từ 0): xoay vòng, để những người vào liền nhau — thường ngồi cạnh nhau — khác mã.</summary>
    public static int NextVersion(int submissionsSoFar, int versionCount)
        => Math.Max(0, submissionsSoFar) % ExamShuffler.ClampVersions(versionCount);

    public static string GenerateCode(SeededRandom rng)
    {
        var kyTu = new char[CodeLength];
        for (var i = 0; i < CodeLength; i++) kyTu[i] = CodeAlphabet[rng.NextInt(CodeAlphabet.Length)];
        return new string(kyTu);
    }

    /// <summary>Chuẩn hoá mã người dùng gõ: bỏ khoảng trắng và gạch nối, viết hoa. "abc-2de" và "ABC 2DE" là một.</summary>
    public static string NormalizeCode(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return string.Empty;
        var kyTu = raw.Where(c => char.IsLetterOrDigit(c)).Select(c => char.ToUpperInvariant(c)).ToArray();
        return kyTu.Length > 12 ? new string(kyTu, 0, 12) : new string(kyTu);
    }

    public static bool CodeMatches(string? typed, string? actual)
    {
        var a = NormalizeCode(typed);
        return a.Length > 0 && string.Equals(a, NormalizeCode(actual), StringComparison.Ordinal);
    }

    /// <summary>
    /// Người thi được xem điểm và đáp án chưa.
    ///
    /// 🔧 (2026-10-08, đợt 24 — soát lỗi) Bản đầu nhận (showImmediately, state) và có hai lỗ:
    ///   • ca "không cho xem ngay" mở đáp án đúng lúc ClosesAt, trong khi máy chủ còn NHẬN BÀI tới
    ///     ClosesAt + dung sai ⇒ 20 giây một người đã nộp đọc được đáp án cho người chưa nộp. Nay
    ///     phải qua hẳn khoảng dung sai;
    ///   • ca BỊ HUỶ mở luôn đáp án ⇒ giảng viên huỷ ca vì lộ đề thì chính thao tác huỷ lại phát đáp
    ///     án cho mọi người đã nộp. Nay ca huỷ KHÔNG BAO GIỜ hiện đáp án, kể cả ca "cho xem ngay".
    /// </summary>
    public static bool CanSeeResult(bool showImmediately, bool isCancelled, DateTime closesAtUtc, DateTime nowUtc)
    {
        if (isCancelled) return false;
        return showImmediately || nowUtc > closesAtUtc.AddSeconds(GraceSeconds);
    }

    /// <summary>
    /// 🆕 (2026-10-08, đợt 24 — soát lỗi) Hạn THỰC của một bài làm khi tính cả việc ca bị huỷ: ca huỷ
    /// thì hạn là "ngay bây giờ trở về trước" ⇒ không nhận thêm câu trả lời, bài đang làm bị chốt từ
    /// bản lưu tự động. Thiếu hàm này, người đã vào thi vẫn xem đề và lưu bài tới hết giờ của riêng họ
    /// dù ca đã bị huỷ.
    /// </summary>
    public static bool IsLocked(bool isCancelled, DateTime? submittedAtUtc, DateTime deadlineUtc, DateTime nowUtc)
        => submittedAtUtc != null || isCancelled || !AcceptsPayload(deadlineUtc, nowUtc);

    /// <summary>
    /// 🆕 (2026-10-08, đợt 24 — soát lỗi) Có được GIA HẠN ca không.
    ///   • Ca đã HUỶ: không bao giờ (huỷ là dứt khoát — muốn thi lại thì mở ca mới).
    ///   • Ca sắp mở / đang mở: luôn được.
    ///   • Ca đã ĐÓNG: chỉ khi việc mở lại không phát đáp án — tức là chưa ai nộp, hoặc ca vốn "cho xem
    ///     kết quả ngay" (khi đó đáp án đã lộ từ lúc người đầu tiên nộp, theo đúng lựa chọn của giảng
    ///     viên, đóng hay mở không đổi gì). Ca "chờ đóng mới cho xem" mà đã có người nộp thì họ đang
    ///     đọc đáp án; mở lại là cho người vào sau thi với đáp án trong tay.
    /// </summary>
    public static bool CanExtend(SessionState state, bool showImmediately, bool anySubmitted) => state switch
    {
        SessionState.Cancelled => false,
        SessionState.Closed => showImmediately || !anySubmitted,
        _ => true
    };
}
