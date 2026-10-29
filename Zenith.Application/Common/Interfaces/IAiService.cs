namespace Zenith.Application.Common.Interfaces;

/// <summary>
/// Interface cho AI service — abstraction layer trên Gemini API.
/// 🆕 Zenith: Gọi thẳng Gemini từ C# — không qua Python FastAPI như EduRAG.
/// Implementation: GeminiAiService trong Infrastructure layer.
/// Swap sang Ollama/OpenAI chỉ cần đổi implementation, không đổi interface.
/// </summary>
public interface IAiService
{
    /// <summary>
    /// Generate text từ prompt — dùng cho chat, summary, CV grading.
    /// Model: gemini-2.0-flash (1M tokens/day free tier).
    /// </summary>
    Task<string> GenerateTextAsync(string prompt, string? systemPrompt = null, CancellationToken ct = default);

    /// <summary>
    /// 🆕 (2026-08-27) Bản STREAMING của <see cref="GenerateTextAsync"/> — trả về từng mẩu văn
    /// bản ngay khi model sinh ra, thay vì đợi đủ cả câu trả lời. Dùng cho RAG Chat để chữ hiện
    /// dần (giảm mạnh cảm giác phải chờ, dù tổng thời gian không đổi).
    ///
    /// Hợp đồng: chỉ yield phần văn bản MỚI của mỗi mẩu (delta), KHÔNG yield lại toàn bộ nội
    /// dung đã gửi — phía nhận chỉ việc nối chuỗi lại. Kết thúc bình thường ⇒ enumeration kết
    /// thúc; lỗi mạng/API ⇒ ném exception cho người gọi xử lý (không nuốt lỗi im lặng).
    /// </summary>
    IAsyncEnumerable<string> GenerateTextStreamAsync(string prompt, string? systemPrompt = null, CancellationToken ct = default);

    /// <summary>
    /// 🆕 (2026-10-22, đợt 27) Sinh một ĐỐI TƯỢNG JSON DÀI (kịch bản "Tổng quan âm thanh" ~1 500 từ).
    ///
    /// Vì sao không dùng <see cref="GenerateTextAsync"/>: hàm đó chặn 2 048 token đầu ra — một kịch bản
    /// 24 lượt lời tiếng Việt chạm đúng ngưỡng đó và bị cắt cụt giữa chuỗi JSON. Hàm này bật chế độ
    /// json_object (mô hình không chèn lời dẫn hay khối ```) và cho tối đa <paramref name="maxTokens"/>.
    /// Trả NGUYÊN VĂN chữ mô hình viết — việc đọc JSON (kể cả vá bản bị cắt) là của bên gọi, vì chỉ bên
    /// gọi biết cấu trúc nào là dùng được. KHÔNG tự thử lại khi JSON hỏng: thử lại một yêu cầu 8 000 token
    /// là nhân ba chi phí cho một lỗi mà bên gọi thường vá được.
    /// </summary>
    Task<string> GenerateStructuredJsonAsync(string prompt, string? systemPrompt = null, int maxTokens = 8192, CancellationToken ct = default);

    /// <summary>
    /// Tạo embedding vector 1024 chiều — dùng cho RAG indexing và search.
    /// Model: Cohere Embed v4.0 (multilingual). 🔧 (08/2026) Đổi từ Google text-embedding-004:
    /// OpenRouter (provider text generation hiện tại) không có embedding API, và Cohere hỗ
    /// trợ tiếng Việt tốt, có free Trial key, không phụ thuộc hạ tầng Google.
    /// ⚠️ Cohere output_dimension chỉ nhận 256/512/1024/1536 — KHÔNG có 768, nên vector size
    /// toàn hệ thống (Qdrant collection "zenith_documents") là 1024, không phải 768.
    /// </summary>
    /// <param name="inputType">
    /// "search_document" khi index chunk tài liệu (mặc định), "search_query" khi embed câu hỏi
    /// người dùng lúc RAG chat — Cohere khuyến nghị dùng đúng loại để tối ưu chất lượng retrieval.
    /// </param>
    Task<float[]> GenerateEmbeddingAsync(string text, string inputType = "search_document", CancellationToken ct = default);

    /// <summary>
    /// 🆕 (2026-09-03) Nhúng NHIỀU đoạn trong một lời gọi — xem chú thích chi tiết ở bản
    /// cài đặt. Bắt buộc phải trả về vector theo ĐÚNG thứ tự text đưa vào, vì bên gọi ghép
    /// vector với đoạn theo chỉ số. Bên gọi tự chia lô (Cohere giới hạn 96 text mỗi lượt).
    /// </summary>
    Task<IReadOnlyList<float[]>> GenerateEmbeddingsAsync(
        IReadOnlyList<string> texts, string inputType = "search_document", CancellationToken ct = default);

    /// <summary>
    /// Tóm tắt tài liệu 150–200 từ sau khi index xong.
    /// Lưu vào Document.Summary.
    /// </summary>
    Task<string> SummarizeDocumentAsync(string content, CancellationToken ct = default);

    /// <summary>
    /// Sinh câu hỏi quiz từ nội dung tài liệu — trả về JSON string.
    /// Prompt yêu cầu: topic ≤ 3 từ (critical cho WeaknessEngine GroupBy).
    /// </summary>
    /// <param name="difficulty">🆕 (2026-08-25) "easy" | "medium" | "hard" — chỉnh độ khó câu hỏi thật trong prompt.</param>
    /// <param name="focusTopic">
    /// 🆕 (2026-09-02, đợt 3) Khác null ⇒ BẮT BUỘC mọi câu hỏi phải xoay quanh đúng chủ đề này
    /// và ghi đúng chuỗi đó vào trường topic. Dùng cho vòng lặp "yếu chủ đề nào thì ôn chủ đề
    /// đó": nếu mô hình tự do đặt tên chủ đề khác, WeaknessEngine sẽ coi đây là chủ đề mới và
    /// KHÔNG BAO GIỜ đo lại được chủ đề cũ — vòng lặp đứt ngay ở mắt xích cuối.
    /// </param>
    Task<string> GenerateQuizJsonAsync(string content, int count, string questionType = "multiple_choice", string difficulty = "medium", string? focusTopic = null, CancellationToken ct = default);

    /// <summary>
    /// Sinh flashcard từ nội dung tài liệu — trả về JSON string.
    /// Format: [{"front": "thuật ngữ", "back": "định nghĩa"}, ...]
    /// </summary>
    /// <param name="focusTopic">
    /// 🆕 (2026-09-02, đợt 3) Khác null ⇒ chỉ lấy thuật ngữ thuộc đúng chủ đề này. Dùng khi
    /// kế hoạch ôn tập yêu cầu ôn một chủ đề cụ thể đang yếu.
    /// </param>
    Task<string> GenerateFlashcardsJsonAsync(string content, int count, string? focusTopic = null, CancellationToken ct = default);

    /// <summary>
    /// 🆕 (2026-09-02, đợt 4) MÔ TẢ MỘT HÌNH ẢNH thành chữ.
    ///
    /// Dùng cho việc đánh chỉ mục sơ đồ và bảng biểu trong tài liệu: PdfPig chỉ rút được chữ,
    /// nên với slide bài giảng thì phần lớn thông tin bị mất. Mô tả hình thành chữ rồi đánh
    /// chỉ mục phần chữ đó khiến RAG tìm được nội dung nằm trong hình.
    ///
    /// Không cần model mới: model text hiện tại (google/gemini-3.5-flash-lite qua OpenRouter)
    /// vốn đã đọc được ảnh — OpenRouter theo chuẩn OpenAI nên chỉ cần gửi nội dung tin nhắn
    /// dạng nhiều phần, một phần chữ và một phần ảnh.
    ///
    /// Ném lỗi khi gọi thất bại (người gọi là một job nền, tự bắt và bỏ qua hình đó).
    /// </summary>
    /// <param name="imageBytes">Nội dung tệp ảnh hoàn chỉnh (JPEG/PNG).</param>
    /// <param name="mimeType">"image/jpeg" hoặc "image/png".</param>
    Task<string> DescribeImageAsync(
        IReadOnlyList<byte> imageBytes, string mimeType, string prompt, CancellationToken ct = default);

    /// <summary>
    /// Chấm điểm CV theo rubric — Phase 2.
    /// Rubric: format 20%, content 35%, ATS 25%, language 20%.
    /// </summary>
    Task<string> GradeCvAsync(string cvText, CancellationToken ct = default);

    /// <summary>
    /// 🆕 (2026-09-29, đợt 20) Trích BỘ THẺ cho game Bắn Chữ từ nội dung tài liệu.
    /// Dạng trả về: <c>[{"prompt":"…","answer":"…","hint":"…"}]</c>
    ///
    /// ━━ VÌ SAO KHÔNG DÙNG LẠI GenerateFlashcardsJsonAsync ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
    /// Hai việc trông giống nhau (đều sinh cặp thuật ngữ – nghĩa) nhưng RÀNG BUỘC khác hẳn:
    /// flashcard cần mặt sau ĐẦY ĐỦ để người học đọc và hiểu, còn thẻ chơi game cần đáp án
    /// NGẮN (≤ 20 ký tự — xem WordShooterRules.MaxAnswerChars) để gõ kịp lúc vật thể đang rơi.
    ///
    /// Dùng lại hàm flashcard thì phần lớn thẻ sinh ra có mặt sau là một câu định nghĩa dài, bị
    /// bộ lọc loại sạch, và người dùng thấy "trích được 2 thẻ trên 40" — trông như AI kém,
    /// thật ra là đặt sai câu hỏi cho AI ngay từ đầu.
    ///
    /// Ném lỗi khi gọi thất bại, y như hai hàm sinh kia — người gọi bắt và báo lại cho người dùng.
    /// </summary>
    /// <param name="request">
    /// Yêu cầu người dùng gõ thêm (ví dụ "chỉ thuật ngữ mạng máy tính", "tiếng Anh – tiếng Việt").
    /// Null/rỗng ⇒ để mô hình tự chọn phần đáng học nhất trong tài liệu.
    /// </param>
    Task<string> GenerateWordPackJsonAsync(
        string content, int count, string? request = null, CancellationToken ct = default);
}
