namespace Zenith.Application.Features.Quizzes;

/// <summary>
/// 🆕 (2026-10-07, đợt 23) ĐỒNG HỒ LÀM BÀI Ở MÁY CHỦ — luật thuần, thời gian là tham số.
///
/// Dữ liệu là bảng QuizStart (mốc "bắt đầu làm lúc nào", ghi khi mở trang làm bài). Lớp này trả
/// lời ba câu hỏi, mỗi câu ở một thời điểm:
///   ① lúc MỞ trang làm bài  — dùng tiếp mốc đang có hay bắt đầu lượt mới?  (<see cref="OnOpen"/>)
///   ② lúc VẼ đồng hồ        — đã trôi bao nhiêu giây?                       (<see cref="ElapsedSeconds"/>)
///   ③ lúc NỘP               — thời gian làm bài là bao nhiêu, có hết giờ không? (<see cref="Resolve"/>)
///
/// Trước đợt 23 cả ba câu trả lời đều nằm ở trình duyệt (sessionStorage + con số tự khai lúc nộp).
/// Xem entity QuizStart để biết hai lỗ hổng cụ thể mà điều đó tạo ra.
///
/// ━━ VẪN GIỮ ĐÚNG HÀNH VI NGƯỜI HỌC ĐÃ QUEN ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
/// Các ngưỡng dưới đây chép từ luật cũ phía trình duyệt (Take.cshtml, đợt 11/09): vào lại câu đầu
/// khi lượt cũ còn hạn thì làm tiếp, hết hạn thì bắt đầu mới; quiz không giới hạn giờ bỏ quá 3
/// tiếng coi như bỏ hẳn. Đổi nơi giữ đồng hồ, không đổi luật chơi.
/// </summary>
public static class ExamClock
{
    /// <summary>
    /// Khoảng dung sai cho việc NỘP sau khi hết giờ: trình duyệt tự nộp đúng giây cuối, cộng thời
    /// gian request đi tới máy chủ. Trong khoảng này bài vẫn là "nộp đúng lúc hết giờ"; vượt quá
    /// thì chắc chắn đồng hồ phía trình duyệt đã bị bỏ qua.
    /// </summary>
    public const int GraceSeconds = 20;

    /// <summary>Quiz không giới hạn giờ: mốc cũ hơn 3 tiếng coi như lượt đã bị bỏ.</summary>
    public const int UntimedStaleSeconds = 3 * 60 * 60;

    /// <summary>
    /// Trình duyệt báo "hết giờ" chỉ được tin khi đồng hồ máy chủ cũng đã gần hết — cho phép lệch
    /// 5 giây (đồng hồ trình duyệt tick mỗi giây và bắt đầu trễ hơn máy chủ một nhịp tải trang).
    /// </summary>
    public const int TimeoutToleranceSeconds = 5;

    public enum OpenAction
    {
        /// <summary>Dùng tiếp mốc đang có — đồng hồ chạy tiếp, đáp án đã lưu giữ nguyên.</summary>
        Resume,
        /// <summary>Tạo mốc mới — đồng hồ về đầu VÀ trình duyệt phải xoá đáp án của lượt cũ.</summary>
        StartFresh
    }

    private static bool CoGioiHan(int? timeLimitSeconds) => timeLimitSeconds is > 0;

    /// <summary>Số giây đã trôi từ mốc bắt đầu; không bao giờ âm (đồng hồ máy chủ bị chỉnh lùi).</summary>
    public static int ElapsedSeconds(DateTime startedAtUtc, DateTime nowUtc)
    {
        var giay = (nowUtc - startedAtUtc).TotalSeconds;
        if (giay <= 0) return 0;
        return giay >= int.MaxValue ? int.MaxValue : (int)giay;
    }

    /// <summary>Lượt mang mốc này còn "đang làm dở" không.</summary>
    public static bool CanResume(DateTime startedAtUtc, DateTime nowUtc, int? timeLimitSeconds)
    {
        var daTroi = ElapsedSeconds(startedAtUtc, nowUtc);
        return CoGioiHan(timeLimitSeconds)
            ? daTroi < timeLimitSeconds!.Value
            : daTroi < UntimedStaleSeconds;
    }

    /// <summary>
    /// ① Quyết định lúc mở trang làm bài.
    /// </summary>
    /// <param name="openStartUtc">Mốc chưa nộp gần nhất của (người, bài); null nếu không có.</param>
    /// <param name="isFirstQuestion">
    /// Đang mở CÂU ĐẦU. Chỉ ở câu đầu một lượt đã hết hạn mới được thay bằng lượt mới — đó là
    /// ranh giới tự nhiên của "làm lại từ đầu". Ở câu giữa bài mà đồng hồ đã hết thì phải GIỮ mốc
    /// cũ: trang sẽ hiện 0:00 và tự nộp, đúng nghĩa hết giờ. Cho bắt đầu mới ở đó thì chỉ cần mở
    /// thẳng URL câu 5 là có thêm một lượt đồng hồ.
    /// </param>
    public static OpenAction OnOpen(DateTime? openStartUtc, DateTime nowUtc, int? timeLimitSeconds, bool isFirstQuestion)
    {
        if (openStartUtc is not DateTime moc) return OpenAction.StartFresh;
        if (CanResume(moc, nowUtc, timeLimitSeconds)) return OpenAction.Resume;
        return isFirstQuestion ? OpenAction.StartFresh : OpenAction.Resume;
    }

    /// <param name="TimeTakenSeconds">Thời gian làm bài ghi vào QuizAttempt.</param>
    /// <param name="RanOutOfTime">Bài này hết giờ (tự nộp, hoặc nộp trễ quá dung sai).</param>
    /// <param name="FromServerClock">false ⇒ không có mốc ở máy chủ, đành dùng số trình duyệt khai (đã kẹp).</param>
    public readonly record struct Verdict(int TimeTakenSeconds, bool RanOutOfTime, bool FromServerClock);

    /// <summary>
    /// ③ Thời gian làm bài và cờ hết giờ của một lượt nộp.
    ///
    /// Có mốc máy chủ ⇒ con số trình duyệt gửi lên (<paramref name="clientSeconds"/>) bị BỎ QUA
    /// hoàn toàn. Thời gian ghi nhận không bao giờ vượt giới hạn của bài: nộp trễ 10 phút cho đề
    /// 30 phút được ghi là 30 phút + cờ hết giờ, không phải 40 phút — con số 40 không mô tả được
    /// gì về tốc độ làm bài mà chỉ làm lệch thống kê.
    ///
    /// KHÔNG từ chối bài nộp trễ và không trừ điểm: máy chủ không biết câu nào được trả lời sau
    /// khi hết giờ, và huỷ cả bài vì mạng chậm thì tệ hơn nhiều so với một cờ "hết giờ" kèm nhận
    /// xét tương ứng. Chống gian lận ở mức đồ án dừng ở chỗ: không còn cách nào làm cho hệ thống
    /// GHI NHẬN một thời gian tốt hơn thời gian thật.
    ///
    /// Không có mốc (trang mở từ trước khi triển khai đợt 23, hoặc mốc đã bị dọn) ⇒ lùi về số
    /// trình duyệt khai nhưng kẹp vào [0, giới hạn] để một con số bịa không đi quá xa.
    /// </summary>
    public static Verdict Resolve(
        DateTime? startedAtUtc, DateTime nowUtc, int? timeLimitSeconds, int clientSeconds, bool clientSaysTimeout)
    {
        var coGioiHan = CoGioiHan(timeLimitSeconds);
        var tran = coGioiHan ? timeLimitSeconds!.Value : UntimedStaleSeconds;

        if (startedAtUtc is not DateTime moc)
        {
            var khai = Math.Clamp(clientSeconds, 0, tran);
            var hetTheoKhai = coGioiHan && clientSaysTimeout && khai >= tran - TimeoutToleranceSeconds;
            return new Verdict(khai, hetTheoKhai, false);
        }

        var daTroi = ElapsedSeconds(moc, nowUtc);
        if (!coGioiHan)
            return new Verdict(Math.Min(daTroi, tran), false, true);

        var treQuaDungSai = daTroi > tran + GraceSeconds;
        var tuNopDungLuc = clientSaysTimeout && daTroi >= tran - TimeoutToleranceSeconds;
        return new Verdict(Math.Min(daTroi, tran), treQuaDungSai || tuNopDungLuc, true);
    }
}
