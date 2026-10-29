using Zenith.Domain.Common;

namespace Zenith.Domain.Entities;

/// <summary>
/// 🆕 (2026-10-07, đợt 23) Một câu hỏi trong BỘ ĐÁNH GIÁ RAG của một tài liệu.
///
/// Mỗi câu mang NHÃN là chỉ số đoạn chứa câu trả lời (<see cref="ExpectedChunkIndex"/>). Đánh
/// giá truy hồi = hỏi câu này rồi xem đoạn đó có nằm trong các đoạn hệ thống trả về không.
/// Xem RagEvalMetrics để biết các độ đo, EvalQuestionGenerator để biết câu hỏi sinh ra thế nào.
/// </summary>
public class EvalQuestion : BaseEntity
{
    public Guid DocumentId { get; set; }
    public Document? Document { get; set; }

    public string Question { get; set; } = string.Empty;

    /// <summary>Câu trả lời mẫu — để người chấm đối chiếu, bộ đo truy hồi không dùng tới.</summary>
    public string ExpectedAnswer { get; set; } = string.Empty;

    /// <summary>Chỉ số đoạn (DocumentChunk.ChunkIndex, đếm từ 0) chứa câu trả lời.</summary>
    public int ExpectedChunkIndex { get; set; }

    /// <summary>
    /// true = do mô hình sinh từ chính đoạn đó; false = Admin tự viết. Phải phân biệt được: câu
    /// tổng hợp thiên vị nhánh từ khoá (xem EvalQuestionGenerator), nên báo cáo cần nói rõ bộ
    /// câu hỏi gồm bao nhiêu câu loại nào.
    /// </summary>
    public bool IsSynthetic { get; set; }
}
