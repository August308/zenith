namespace Zenith.Application.Features.Chat;

/// <summary>
/// 🆕 (2026-09-01, đợt 2) Phép toán trên vector embedding.
///
/// Tách riêng vì bộ nhớ đệm ngữ nghĩa (<see cref="SemanticAnswerCache"/>) cần tự so sánh hai
/// vector ngay trong tiến trình — không thể nhờ Qdrant, vì thứ cần so là CÂU HỎI với CÂU HỎI,
/// mà câu hỏi thì không có trong collection nào cả.
///
/// Hàm thuần ⇒ test được trực tiếp.
/// </summary>
public static class VectorMath
{
    /// <summary>
    /// Độ tương đồng cosine giữa hai vector: tích vô hướng chia cho tích hai độ dài.
    /// Kết quả nằm trong [-1, 1]; càng gần 1 nghĩa là hai vector chỉ về cùng một hướng, tức
    /// hai đoạn văn bản mang cùng ý nghĩa.
    ///
    /// Trả 0 khi hai vector khác chiều dài hoặc có vector rỗng/toàn 0 — coi như "không liên
    /// quan". Ném lỗi ở đây là sai hướng: dữ liệu vào đến từ một dịch vụ mạng ngoài, và bộ nhớ
    /// đệm hỏng thì chỉ nên mất phần tăng tốc, không được làm hỏng cả lượt chat.
    /// </summary>
    public static double CosineSimilarity(float[]? a, float[]? b)
    {
        if (a == null || b == null || a.Length == 0 || a.Length != b.Length) return 0;

        double dot = 0, normA = 0, normB = 0;
        for (var i = 0; i < a.Length; i++)
        {
            dot   += (double)a[i] * b[i];
            normA += (double)a[i] * a[i];
            normB += (double)b[i] * b[i];
        }

        if (normA <= 0 || normB <= 0) return 0;
        return dot / (Math.Sqrt(normA) * Math.Sqrt(normB));
    }
}
