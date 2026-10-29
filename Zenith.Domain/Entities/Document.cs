using Zenith.Domain.Common;
using Zenith.Domain.Enums;

namespace Zenith.Domain.Entities;

/// <summary>
/// Tài liệu PDF/DOCX do user upload.
/// ♻️ EduRAG: Giữ Document schema, DocumentChunk pattern.
/// 🆕 Zenith: FilePath = Cloudinary URL (EduRAG lưu local path).
///            Status enum gộp VectorIndexStatus thành 1 field.
///            Summary = AI generated sau khi index xong.
/// </summary>
public class Document : BaseEntity
{
    public Guid UserId { get; set; }
    public string Title { get; set; } = string.Empty;
    public string FilePath { get; set; } = string.Empty;              // Cloudinary secure URL 🆕
    public string FileType { get; set; } = string.Empty;             // "pdf" | "docx"
    public long FileSizeBytes { get; set; }
    public DocumentStatus Status { get; set; } = DocumentStatus.Uploading;  // 🆕 gộp VectorIndexStatus
    public string? Summary { get; set; }                              // AI generated 🆕
    public int TotalChunks { get; set; } = 0;
    public string? ErrorMessage { get; set; }                         // Lỗi khi processing

    /// <summary>
    /// 🆕 (2026-10-07, đợt 23) "Bản tóm lược để học": 5 ý chính + thuật ngữ + câu hỏi gợi ý,
    /// dạng JSON (xem StudyBrief). Sinh MỘT lần khi người học mở trang tóm tắt lần đầu rồi lưu
    /// lại — không sinh lúc xử lý tài liệu, vì phần lớn tài liệu không bao giờ được mở trang đó
    /// và mỗi lượt sinh là một lượt gọi mô hình tốn tiền. null = chưa sinh.
    /// </summary>
    public string? StudyBriefJson { get; set; }

    /// <summary>
    /// 🆕 (2026-10-21, đợt 26) Sơ đồ tư duy của tài liệu, dạng JSON (xem MindMap). Cùng chính sách với
    /// <see cref="StudyBriefJson"/>: sinh một lần khi người học mở trang sơ đồ rồi lưu lại; null = chưa sinh.
    /// Xử lý lại tài liệu KHÔNG xoá cột này — nội dung tài liệu không đổi thì sơ đồ vẫn đúng.
    /// </summary>
    public string? MindMapJson { get; set; }

    /// <summary>
    /// 🆕 (2026-10-22, đợt 27) "Tổng quan âm thanh" kiểu NotebookLM — kịch bản hai người dẫn trò chuyện
    /// về tài liệu, dạng JSON (xem Features/Documents/AudioOverview). Cùng chính sách với
    /// <see cref="MindMapJson"/>: sinh một lần khi người học bấm tạo, lưu lại; null = chưa sinh. Lưu KỊCH
    /// BẢN chứ không lưu tệp âm thanh — trình duyệt tự đọc bằng giọng tiếng Việt có sẵn (Web Speech),
    /// nên không tốn dung lượng lưu trữ, không tốn lượt gọi dịch vụ chuyển giọng nói nào.
    /// </summary>
    public string? AudioOverviewJson { get; set; }

    /// <summary>
    /// 🆕 (2026-10-25, đợt 29) Phiên bản ĐỊNH DẠNG chữ của các đoạn (DocumentChunk.Content). 0 = đọc theo cách cũ
    /// (bảng, sơ đồ, danh sách bị ép phẳng thành một khối); <see cref="CurrentTextFormat"/> = giữ cấu trúc. Trình đọc
    /// dùng nó để hiện dải "Xử lý lại để hiển thị đúng" — đoán bằng nội dung (đếm dòng trống, ký tự kẻ khung) thì
    /// đúng phần lớn nhưng sai đúng những tài liệu chỉ có văn xuôi một đoạn; một con số ghi lúc xử lý thì không sai.
    /// </summary>
    public int TextFormatVersion { get; set; }

    /// <summary>Định dạng mà DocumentProcessingJob hiện tại tạo ra. Tăng khi thay đổi cách rút/chia chữ làm đổi cách hiển thị.</summary>
    public const int CurrentTextFormat = 2;

    /// <summary>🆕 (2026-09-12, đợt 10) Tài liệu mẫu của khoá học nào. NULL = tài liệu cá nhân. Không khoá ngoại — xoá khoá thì controller tự gỡ cột này (tránh vòng CASCADE Courses→Documents→Quizzes).</summary>
    public Guid? CourseId { get; set; }

    // Navigation
    public User User { get; set; } = null!;
    public ICollection<DocumentChunk> Chunks { get; set; } = new List<DocumentChunk>();
    public ICollection<ChatSession> ChatSessions { get; set; } = new List<ChatSession>();
    public ICollection<Quiz> Quizzes { get; set; } = new List<Quiz>();
    public ICollection<Flashcard> Flashcards { get; set; } = new List<Flashcard>();
}
