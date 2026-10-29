using Zenith.Application.Common.Interfaces;
using Zenith.Application.Features.Documents;

namespace Zenith.Infrastructure.Services.Documents;

/// <summary>
/// Chunking service cho RAG indexing pipeline. Dùng bởi DocumentProcessingJob trước khi gọi
/// IAiService.GenerateEmbeddingAsync.
///
/// 🔧 (2026-09-01, đợt 2) NÂNG CẤP: thuật toán chuyển sang <see cref="SemanticChunker"/> ở
/// tầng Application.
///
/// Bản cũ đếm đủ 500 từ rồi cắt, bất kể chỗ cắt rơi vào đâu — một định nghĩa có thể bị chặt
/// đôi và khi đó KHÔNG đoạn nào còn chứa đủ câu trả lời. Bản mới cắt theo ranh giới tự nhiên
/// (hết đoạn → hết câu → chỉ cắt cứng khi một câu tự nó đã dài quá hạn mức), và gắn tiêu đề
/// gần nhất vào đầu mỗi chunk. Giải thích đầy đủ nằm trong SemanticChunker.
///
/// VÌ SAO LỚP NÀY CHỈ CÒN LÀ VỎ: thuật toán chunking là LUẬT NGHIỆP VỤ (nó quyết định thế nào
/// là một đơn vị kiến thức) chứ không phải hạ tầng. Nằm ở Infrastructure thì không viết được
/// unit test nếu không kéo theo cả tầng đó; chuyển sang Application thì test thẳng bằng xUnit —
/// cùng khuôn mẫu đã dùng cho FsrsScheduler, Bm25Ranker, AdaptiveQuizEngine.
/// Giữ NGUYÊN interface IChunkingService nên DocumentProcessingJob không phải sửa gì.
/// </summary>
public class ChunkingService : IChunkingService
{
    public List<string> ChunkText(string text, int chunkSizeTokens = 500, int overlapTokens = 50)
        => SemanticChunker.Chunk(text, chunkSizeTokens, overlapTokens);
}
