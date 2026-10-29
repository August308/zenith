using Zenith.Domain.Common;

namespace Zenith.Domain.Entities;

/// <summary>
/// 🆕 (2026-09-03, đợt 5) Ghi chú của người học gắn vào MỘT ĐOẠN cụ thể của tài liệu.
///
/// ━━ VÌ SAO NEO THEO ChunkIndex CHỨ KHÔNG THEO VỊ TRÍ KÝ TỰ TRONG FILE ━━━━━━━━━━━━━━━━━
/// Cách "đúng sách vở" là lưu offset ký tự trong văn bản gốc. Nhưng văn bản gốc của Zenith
/// KHÔNG ổn định: mỗi lần tài liệu được xử lý lại (đổi phiên bản PdfPig, bật/tắt mô tả hình,
/// đổi tham số chia đoạn) thì toàn bộ offset dịch đi, và mọi ghi chú sẽ trỏ vào chỗ vô nghĩa
/// mà không có cách nào phát hiện.
///
/// Neo theo (DocumentId, ChunkIndex) thì đơn vị neo TRÙNG với đơn vị mà trình đọc hiển thị và
/// RAG đánh chỉ mục — cùng một khái niệm "đoạn" ở cả ba nơi. Đổi lại, ghi chú chỉ định vị được
/// tới mức đoạn chứ không tới mức câu; đó là đánh đổi có ý thức, và <see cref="SelectedText"/>
/// bù lại phần lớn: nó lưu NGUYÊN VĂN phần được bôi đen nên trình đọc vẫn tô sáng lại đúng chỗ
/// bằng cách tìm chuỗi trong đoạn.
///
/// ━━ KHI ĐOẠN BIẾN MẤT ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
/// Tài liệu được đánh chỉ mục lại có thể cho ra ít đoạn hơn, khiến ChunkIndex cũ nằm ngoài
/// phạm vi. Ghi chú KHÔNG bị xoá trong trường hợp đó — nó vẫn còn nội dung và SelectedText,
/// vẫn hiện trong danh sách ghi chú, chỉ mất khả năng nhảy tới đoạn. Mất công sức ghi chép của
/// người học là cái giá đắt hơn nhiều so với một liên kết hỏng.
/// </summary>
public class DocumentNote : BaseEntity
{
    public Guid UserId { get; set; }
    public Guid DocumentId { get; set; }

    /// <summary>Số thứ tự đoạn trong tài liệu — cùng hệ quy chiếu với DocumentChunk.ChunkIndex.</summary>
    public int ChunkIndex { get; set; }

    /// <summary>
    /// Nguyên văn phần người học bôi đen. Dùng để tô sáng lại trong trình đọc và để ghi chú vẫn
    /// có ngữ cảnh khi đoạn gốc không còn. Cắt ở 1000 ký tự — bôi đen dài hơn thế thì phần thừa
    /// không giúp gì cho việc định vị nữa.
    /// </summary>
    public string SelectedText { get; set; } = string.Empty;

    /// <summary>Lời ghi chú do người học tự viết. Rỗng nghĩa là chỉ tô sáng, không kèm chữ.</summary>
    public string? Content { get; set; }

    /// <summary>
    /// Nhãn màu để phân loại nhanh: "vang" (cần nhớ), "xanh" (đã hiểu), "do" (chưa hiểu).
    /// Lưu bằng CHUỖI KHÔNG DẤU chứ không phải enum số: giá trị này đi thẳng vào tên lớp CSS
    /// (note-tag-vang), nên để dạng chuỗi thì thêm màu mới chỉ cần thêm một lớp CSS, không phải
    /// một migration.
    /// </summary>
    public string ColorTag { get; set; } = "vang";

    public User User { get; set; } = null!;
    public Document Document { get; set; } = null!;
}
