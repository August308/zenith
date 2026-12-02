namespace Zenith.Application.Features.Analysis;

/// <summary>
/// 🆕 (2026-09-02, đợt 3) Một luật duy nhất trả lời câu hỏi: câu hỏi này CÓ ĐƯỢC TÍNH vào
/// thống kê chủ đề không?
///
/// ━━ VÌ SAO PHẢI TÁCH RA MỘT CHỖ ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
/// Chế độ quiz thích ứng cố ý sinh KHO câu hỏi lớn hơn số câu phải làm (xem
/// AdaptiveQuizEngine.PoolSizeFor) — phải có câu dư thì mới có gì để chọn theo năng lực.
/// Hệ quả: mọi chỗ đọc <c>Quiz.Questions</c> rồi đối chiếu với <c>AnswersJson</c> đều phải
/// bỏ qua những câu CHƯA TỪNG được hỏi, nếu không thì chúng bị tính là sai và kéo tụt mọi
/// con số một cách bịa đặt.
///
/// Luật này đã phải sửa ở SubmitQuizCommand rồi lại ở GetQuizAttemptQuery — và vẫn còn sót
/// ở WeaknessEngine (BuildReport), nghĩa là biểu đồ radar đang báo người học yếu hơn thực tế
/// mỗi khi họ làm bài thích ứng. Cứ mỗi nơi lặp lại luật bằng tay là thêm một nơi có thể sót,
/// nên từ đây mọi nơi gọi chung hàm này.
///
/// ━━ VÌ SAO CHỈ ÁP DỤNG CHO BÀI THÍCH ỨNG ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
/// Ở bài THƯỜNG, người học được hỏi hết mọi câu; câu không có trong AnswersJson nghĩa là họ
/// đã BỎ TRỐNG — đó là một lựa chọn và tính sai là đúng. Ở bài THÍCH ỨNG, câu không có trong
/// AnswersJson nghĩa là hệ thống không đưa nó ra. Hai chuyện hoàn toàn khác nhau, nên không
/// thể dùng chung một cách xử lý "cứ thiếu là sai".
/// </summary>
public static class AttemptScoring
{
    /// <summary>
    /// <paramref name="isAdaptiveQuiz"/> — bài này có chạy chế độ thích ứng không.
    /// <paramref name="wasAnswered"/> — câu hỏi có mặt trong AnswersJson không.
    /// </summary>
    public static bool ShouldCount(bool isAdaptiveQuiz, bool wasAnswered)
        => wasAnswered || !isAdaptiveQuiz;

    /// <summary>
    /// 🆕 (2026-09-19, đợt 16) Câu này có được tính vào CHẨN ĐOÁN ĐIỂM YẾU không?
    ///
    /// ━━ KHÁC GÌ ShouldCount Ở TRÊN ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
    /// ShouldCount trả lời câu hỏi CHẤM ĐIỂM: bỏ trống ở bài thường thì mất điểm, đúng vậy.
    /// Hàm này trả lời câu hỏi khác — CHẨN ĐOÁN: bỏ trống vì HẾT GIỜ có nghĩa là "chưa kịp
    /// đọc tới", không phải "không biết". Gộp hai thứ đó vào một con số là nói sai về người học.
    ///
    /// ━━ LỖI ĐÃ SỬA ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
    /// Đợt 15 đã thêm cột QuizAttempt.RanOutOfTime và trang Kết quả đã nói đúng ("vấn đề nằm ở
    /// TỐC ĐỘ, không phải kiến thức"), nhưng BuildReport thì chưa đọc cột đó: sáu câu bỏ dở vì
    /// hết giờ vẫn bị đếm là sai cho đúng những chủ đề ấy. Người học thấy hai màn hình nói
    /// ngược nhau về cùng một bài — và màn hình sai lại là màn hình quyết định lịch ôn.
    ///
    /// Chỉ loại khi CẢ HAI: bài hết giờ VÀ câu không có trong bài nộp. Bài còn giờ mà bỏ trống
    /// thì vẫn tính — đó là bỏ qua có chủ ý, một tín hiệu thật về kiến thức.
    /// </summary>
    public static bool ShouldDiagnose(bool isAdaptiveQuiz, bool wasAnswered, bool ranOutOfTime)
        => ShouldCount(isAdaptiveQuiz, wasAnswered) && (wasAnswered || !ranOutOfTime);

    /// <summary>
    /// 🔧 (2026-09-11) MẪU SỐ khi tính điểm một lượt làm bài.
    ///
    /// ━━ LỖI ĐÃ SỬA ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
    /// Bài thích ứng chấm trên "những câu có trong Answers", và trước đây mẫu số cũng chính là
    /// số câu đó. Nhưng Answers do TRÌNH DUYỆT gửi lên: một bài 10 câu mà người dùng nộp đúng
    /// 1 câu (bấm Nộp sớm nhờ hết giờ, hoặc tự sửa form) thì được 1/1 = 100 điểm, nhận đủ 50 XP
    /// và leo bảng xếp hạng. <see cref="ShouldCount"/> vẫn đúng cho THỐNG KÊ CHỦ ĐỀ (câu chưa
    /// hỏi thì không nói gì về chủ đề đó), nhưng điểm số là chuyện khác: bài hứa làm N câu thì
    /// điểm phải chia cho N.
    ///
    /// ━━ VÌ SAO KHÔNG TỪ CHỐI LUÔN BÀI NỘP THIẾU ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
    /// Hết giờ là cách nộp thiếu HỢP LỆ. Từ chối thì người học mất trắng lượt làm; tính câu
    /// chưa kịp làm là sai thì khớp đúng cách bài thường vẫn xử lý câu bỏ trống.
    /// </summary>
    /// <param name="isAdaptiveQuiz">Bài có chạy chế độ thích ứng không.</param>
    /// <param name="gradedCount">Số câu thực sự được chấm.</param>
    /// <param name="adaptiveLength">Quiz.AdaptiveLength — số câu một lượt thích ứng phải làm.</param>
    /// <param name="poolSize">Số câu trong kho, vì AdaptiveLength không bao giờ được vượt kho.</param>
    public static int ScoreDenominator(bool isAdaptiveQuiz, int gradedCount, int adaptiveLength, int poolSize)
    {
        if (!isAdaptiveQuiz || adaptiveLength <= 0) return gradedCount;
        var soCauPhaiLam = Math.Min(adaptiveLength, poolSize);
        return Math.Max(gradedCount, soCauPhaiLam);
    }

    /// <summary>
    /// 🆕 (2026-11-25, đợt 45) Lượt này có được XP không: phải là lượt ĐẦU của bài, VÀ bài không phải bài "Làm lại câu
    /// sai" (Quiz.RetryOfAttemptId). Tách thành hàm riêng để luật nằm một chỗ và có test — hai lời gọi XpForAttempt trong
    /// SubmitQuizCommandHandler (lần lưu đầu và vòng thử lại khi va chạm phiên bản) phải dùng CÙNG một luật.
    /// </summary>
    public static bool EarnsXp(bool isFirstAttempt, bool isRetryQuiz) => isFirstAttempt && !isRetryQuiz;

    /// <summary>
    /// 🔧 (2026-09-11) XP cho một lượt nộp bài — CHỈ lượt đầu tiên của mỗi quiz mới có XP.
    ///
    /// ━━ LỖI ĐÃ SỬA ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
    /// Trước đây mỗi lần nộp đều cộng 10–50 XP. Làm một quiz 5 câu, xem kết quả (đáp án hiện
    /// ngay trên trang), rồi nộp lại cùng quiz đó với toàn đáp án đúng: +50 XP mỗi lần, không
    /// giới hạn. Tệ hơn, Thử thách hằng ngày nộp lại trước 12h trưa thì mỗi lần được NHÂN ĐÔI.
    /// Bảng xếp hạng vì thế đo số lần bấm nộp chứ không đo việc học.
    ///
    /// ━━ VÌ SAO CHỌN "LƯỢT ĐẦU" CHỨ KHÔNG "ĐIỂM CAO NHẤT" HAY "MỖI NGÀY MỘT LẦN" ━━━━━━━━━━━━━
    /// Cộng phần chênh điểm cao nhất vẫn cho phép học thuộc đáp án rồi nộp lại để lấy trọn XP.
    /// Mỗi ngày một lần thì vẫn cày được mỗi ngày trên cùng một đề đã biết đáp án. Lượt đầu là
    /// lượt DUY NHẤT phản ánh hiểu biết thật.
    /// Lượt làm lại vẫn được LƯU đủ (thống kê điểm yếu, FSRS, hiệu chuẩn độ khó vẫn dùng).
    ///
    /// 🔧 (2026-11-25, đợt 45) Câu cũ ở đây hướng người học sang "Làm lại câu sai" để lấy XP — và đó chính là lỗ hổng
    /// còn lại: bài làm lại gồm những câu vừa xem đáp án, mà mỗi cú bấm lại tạo một bài mới có "lượt đầu" mới. Nay bài
    /// làm lại KHÔNG có XP — xem <see cref="EarnsXp"/>.
    /// </summary>
    public static int XpForAttempt(int score, bool isFirstAttempt, bool doubleXp)
    {
        if (!isFirstAttempt) return 0;
        var coBan = score >= 80 ? 50 : score >= 60 ? 30 : 10;
        return doubleXp ? coBan * 2 : coBan;
    }
}
