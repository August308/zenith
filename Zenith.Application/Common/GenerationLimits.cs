namespace Zenith.Application.Common;

/// <summary>
/// 🆕 (2026-10-07, đợt 23) Giới hạn số câu hỏi / số thẻ cho MỘT lượt sinh bằng AI — chặn ở MÁY CHỦ.
///
/// ━━ LỖ HỔNG NÓ VÁ ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
/// Trước đợt 23, khoảng 5–30 câu và 5–40 thẻ chỉ tồn tại dưới dạng thuộc tính min/max của thanh
/// trượt trong hai view. Đó là ràng buộc PHÍA TRÌNH DUYỆT: một request gửi tay với
/// QuestionCount = 5000 đi thẳng xuống prompt, mô hình cố sinh tới khi chạm trần token, và
/// người gửi tiêu tiền thật của hệ thống cho một lượt gọi vô nghĩa. Gửi 0 hoặc số âm thì nhận
/// một bài rỗng hoặc một lỗi 500 tuỳ mô hình phản ứng ra sao.
///
/// (Bộ thẻ Bắn Chữ và đề thi thử ĐÃ kẹp ở máy chủ từ khi viết — chỉ hai đường cũ nhất bị sót,
/// vì chúng được viết trước khi dự án có thói quen đó.)
///
/// Hai view nay đọc min/max từ CHÍNH các hằng dưới đây, nên thanh trượt và máy chủ không thể
/// lệch nhau.
/// </summary>
public static class GenerationLimits
{
    public const int MinQuizQuestions = 5;
    /// <summary>
    /// 30 = đúng trần mà AdaptiveQuizEngine.PoolSizeFor dùng cho kho câu hỏi thích ứng. Nâng số
    /// này thì phải nâng cả bên đó — có test giữ hai nơi khớp nhau.
    /// </summary>
    public const int MaxQuizQuestions = 30;
    public const int DefaultQuizQuestions = 10;

    public const int MinFlashcards = 5;
    public const int MaxFlashcards = 40;
    public const int DefaultFlashcards = 10;

    /// <summary>
    /// Kẹp số câu hỏi về khoảng hợp lệ. Số KHÔNG DƯƠNG (0, âm — thường là trường bị bỏ trống
    /// trong một request gửi tay) quy về mặc định chứ không về mức tối thiểu: người gửi không
    /// nói gì về số câu thì cho họ bài chuẩn, không phải bài ngắn nhất.
    /// </summary>
    public static int ClampQuizQuestions(int requested)
        => requested <= 0 ? DefaultQuizQuestions : Math.Clamp(requested, MinQuizQuestions, MaxQuizQuestions);

    /// <summary>Kẹp số flashcard — cùng quy ước với <see cref="ClampQuizQuestions"/>.</summary>
    public static int ClampFlashcards(int requested)
        => requested <= 0 ? DefaultFlashcards : Math.Clamp(requested, MinFlashcards, MaxFlashcards);
}
