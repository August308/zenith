namespace Zenith.Application.Common.Interfaces;

/// <summary>
/// Interface cho document chunking service — chia text dài thành các đoạn nhỏ để embed/index.
/// 🆕 Zenith: dùng cho RAG indexing pipeline (DocumentProcessingJob).
/// Cấu hình chuẩn theo SRS: 500 tokens/chunk, overlap 50 tokens.
/// </summary>
public interface IChunkingService
{
    /// <summary>
    /// Chia <paramref name="text"/> thành danh sách chunk, mỗi chunk tối đa
    /// <paramref name="chunkSizeTokens"/> "token" (xấp xỉ bằng số từ — dự án không dùng
    /// tokenizer thật của model để tránh thêm dependency ngoài, chấp nhận sai số nhỏ),
    /// các chunk liên tiếp overlap nhau <paramref name="overlapTokens"/> token để không mất
    /// ngữ cảnh ở ranh giới câu.
    /// </summary>
    List<string> ChunkText(string text, int chunkSizeTokens = 500, int overlapTokens = 50);
}
