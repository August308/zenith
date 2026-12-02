using Zenith.Domain.Common;
using Zenith.Domain.Enums;

namespace Zenith.Domain.Entities;

/// <summary>
/// Câu hỏi trong Quiz — do Gemini generate.
/// 🆕 Zenith hoàn toàn.
/// CRITICAL: Topic field là key của WeaknessEngine — Gemini phải sinh topic ≤ 3 từ.
/// GroupBy(Topic) → % đúng → N-axis radar chart.
/// ♻️ EduRAG: Giữ nguyên OptionsJson pattern từ Answer model.
/// </summary>
public class Question : BaseEntity
{
    public Guid QuizId { get; set; }
    public QuestionType Type { get; set; } = QuestionType.MultipleChoice;
    public string Content { get; set; } = string.Empty;              // Nội dung câu hỏi
    public string OptionsJson { get; set; } = "[]";                  // JSON: ["A. ...", "B. ...", "C. ...", "D. ..."]
    public string CorrectAnswer { get; set; } = string.Empty;        // Text đầy đủ của đáp án đúng
    public string? Explanation { get; set; }                         // Giải thích tại sao đúng (Gemini)
    public string Topic { get; set; } = "General";                   // 🔑 KEY WeaknessEngine — ≤ 3 từ, Gemini sinh
    public int OrderIndex { get; set; }

    /// <summary>
    /// 🆕 (2026-09-01) Mức khó của RIÊNG câu hỏi này: 1 = Dễ, 2 = Trung bình, 3 = Khó.
    ///
    /// Trước đây độ khó chỉ tồn tại ở cấp CẢ BÀI (một tham số truyền vào prompt lúc sinh quiz)
    /// nên hệ thống không hề biết câu nào khó hơn câu nào. Có cột này thì quiz thích ứng mới
    /// chọn được câu tiếp theo theo năng lực đang thể hiện — xem AdaptiveQuizEngine.
    /// Mặc định 2 để mọi câu hỏi sinh ra trước lần nâng cấp này vẫn hợp lệ.
    /// </summary>
    /// <summary>
    /// Mức khó 1-3 do AI gán lúc sinh câu hỏi. Đây là con số AdaptiveQuizEngine dùng để nâng
    /// hạ bậc, và sau đợt 5 nó được ItemCalibrationJob GHI ĐÈ bằng độ khó học từ dữ liệu thật
    /// khi câu hỏi đã đủ lượt trả lời — xem ba trường bên dưới.
    /// </summary>
    public int DifficultyLevel { get; set; } = 2;

    /// <summary>
    /// 🆕 (2026-10-26, đợt 29) Mức nhận thức: 0 = chưa gắn (câu cũ), 1 = Nhớ, 2 = Hiểu, 3 = Vận dụng. Chỉ câu trong
    /// KHO CHỮA điểm yếu được gắn — vòng chữa đòi qua ít nhất một câu mức Vận dụng mới công nhận "đạt" (xem
    /// RemediationPolicy), vì nhớ đúng một định nghĩa chưa chứng minh được là đã hiểu.
    /// </summary>
    public int CognitiveLevel { get; set; }

    /// <summary>
    /// 🆕 (2026-09-03, đợt 5) Độ khó ước lượng theo mô hình Rasch, thang logit.
    ///
    /// ━━ VÌ SAO CẦN ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
    /// DifficultyLevel do AI TỰ NHẬN ĐỊNH lúc sinh câu, chưa bao giờ được kiểm chứng bằng
    /// thực tế. Nhưng AdaptiveQuizEngine lại tin tuyệt đối vào nó: sai một câu "khó" thì hạ
    /// bậc, đúng hai câu "dễ" thì nâng bậc. Nếu AI gán sai — mà nó gán sai thường xuyên, vì
    /// nó không biết gì về người học — thì toàn bộ cơ chế thích ứng chạy trên nền sai và
    /// KHÔNG có gì báo cho ai biết.
    ///
    /// Trường này là độ khó suy ra từ tỉ lệ trả lời đúng THẬT của mọi người đã làm câu đó.
    /// NULL = chưa đủ dữ liệu để kết luận, khi đó DifficultyLevel giữ nguyên giá trị AI gán.
    ///
    /// Thang logit chứ không phải 1-3: đây là thang tự nhiên của mô hình Rasch, giữ được độ
    /// phân giải để lần hiệu chuẩn sau còn so sánh được. Việc quy về 1-3 chỉ xảy ra ở bước
    /// cuối, khi ghi vào DifficultyLevel — xem ItemCalibration.ToDifficultyLevel.
    /// </summary>
    public double? CalibratedDifficulty { get; set; }

    /// <summary>
    /// Số lượt trả lời đã dùng cho lần hiệu chuẩn gần nhất. Lưu lại để biết con số đáng tin
    /// tới đâu — 5 lượt và 500 lượt cho ra cùng một ước lượng nhưng độ chắc chắn khác hẳn —
    /// và để giao diện nói thật với người dùng thay vì trưng ra một con số trần trụi.
    /// </summary>
    public int CalibrationSampleSize { get; set; }

    /// <summary>Thời điểm hiệu chuẩn gần nhất. NULL = chưa từng hiệu chuẩn.</summary>
    public DateTime? CalibratedAt { get; set; }

    /// <summary>
    /// 🆕 (2026-11-30, đợt 46) Câu GỐC của một bản sao. NULL = chính nó là câu gốc.
    ///
    /// Ba chỗ sao chép câu hỏi sang một quiz mới: "Làm lại câu sai", Thử thách hằng ngày, Đề thi thử. Bản sao mang Id
    /// mới (Question gắn cứng vào một QuizId), nên trước đợt này phân tích điểm yếu coi bản sao là một câu HOÀN TOÀN MỚI:
    /// người học sai 6 câu, xem đáp án trên trang Kết quả, bấm "Làm lại câu sai" rồi đúng cả 6 ⇒ chủ đề "khỏi" yếu
    /// trong hai phút mà không học thêm chữ nào. Cột này nối bản sao về câu gốc để LearningEvidence đếm được đó là
    /// lần gặp thứ mấy của CÙNG một câu — chỉ lần gặp ĐẦU mới là bằng chứng về hiểu biết.
    ///
    /// Luôn trỏ thẳng về gốc cuối cùng (sao của bản sao vẫn trỏ về gốc), không xích nhiều tầng. Không khai báo khoá
    /// ngoại: câu gốc có thể bị xoá cùng quiz của nó (cascade) trong khi bản sao vẫn phải đứng được.
    /// </summary>
    public Guid? SourceQuestionId { get; set; }

    /// <summary>
    /// 🆕 (2026-11-30, đợt 46) Mỗi phương án SAI đại diện cho hiểu nhầm nào — JSON {"văn bản phương án": "nhãn hiểu nhầm"}.
    ///
    /// AI ghi lúc sinh câu (cách làm của đề chẩn đoán kiểu Eedi: mỗi phương án nhiễu được viết để lộ ra một cách hiểu sai
    /// cụ thể). Nhờ nhãn này, "Hiểu nhầm" được chẩn đoán bằng CÙNG MỘT hiểu nhầm lặp lại trên nhiều câu khác nhau — thay
    /// cho việc so văn bản phương án, vốn ra kết luận vô nghĩa với câu Đúng/Sai ("bạn đang hiểu theo hướng «Sai»").
    /// NULL với câu cũ và câu điền khuyết; nơi đọc phải coi như không có nhãn.
    /// </summary>
    public string? DistractorNotesJson { get; set; }

    // Navigation
    public Quiz Quiz { get; set; } = null!;
}
