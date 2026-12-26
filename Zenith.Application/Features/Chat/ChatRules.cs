using Zenith.Application.Features.Courses;
using Zenith.Domain.Interfaces;

namespace Zenith.Application.Features.Chat;

/// <summary>
/// 🆕 (2026-11-23, đợt 43) Luật dùng chung cho MỌI cửa vào chat (trang /chat, gửi tin, stream, đổi chế độ Socratic).
///
/// Trước đợt này mỗi cửa tự kiểm phần của mình và có chỗ quên: courseId được kiểm quyền ở ChatController nhưng
/// documentId thì không, nên tài khoản B mở /chat?documentId=&lt;tài liệu của A&gt; là có ngay một phiên gắn vào tài
/// liệu của A (tên tài liệu hiện ở thanh bên của B), còn một GUID không tồn tại làm vỡ khoá ngoại ⇒ trang 500.
/// Gom luật về một chỗ thì cửa mới thêm sau chỉ cần gọi đúng hàm, không phải nhớ lại từng điều kiện.
/// </summary>
public static class ChatRules
{
    /// <summary>
    /// Độ dài tối đa một câu hỏi. Câu hỏi thật hiếm khi quá vài trăm ký tự; 4.000 vẫn đủ dán một đoạn văn để
    /// hỏi. Không chặn thì dán nhầm cả chương sách (hàng chục nghìn ký tự) là trả tiền token cho cả chương —
    /// và vì lịch sử hội thoại được nạp lại làm ngữ cảnh, MỌI câu hỏi sau trong phiên cũng tốn theo.
    /// </summary>
    public const int MaxQuestionLength = 4000;

    public const string TaiLieuKhongHopLe = "Không tìm thấy tài liệu này, hoặc bạn không có quyền hỏi về nó.";

    /// <summary>
    /// 🆕 (2026-12-24, đợt 63) Dòng ghi vào cuối câu trả lời khi AI đứt giữa chừng — chữ nghiêng Markdown. Không có nó thì thông
    /// báo lỗi chỉ hiện vài giây, còn nửa câu trả lời nằm lại trong lịch sử như một câu hoàn chỉnh.
    /// </summary>
    public const string GhiChuBiNgat = "\n\n*Câu trả lời bị ngắt giữa chừng vì mất kết nối tới AI. Hãy hỏi lại câu này.*";

    /// <summary>Lỗi kiểm nội dung câu hỏi; null nếu hợp lệ.</summary>
    public static string? KiemCauHoi(string? noiDung)
    {
        if (string.IsNullOrWhiteSpace(noiDung)) return "Nội dung câu hỏi không được để trống";
        if (noiDung.Length > MaxQuestionLength) return $"Câu hỏi dài tối đa 4.000 ký tự — hãy rút gọn hoặc tách thành vài câu.";
        return null;
    }

    /// <summary>
    /// Người dùng có được mở phiên chat gắn với tài liệu này không. Không có tài liệu (null) = hỏi trên mọi tài
    /// liệu của mình ⇒ luôn được. Có tài liệu thì nó phải TỒN TẠI và người dùng phải ĐỌC được nó (của mình,
    /// hoặc thuộc khoá học đã ghi danh — cùng luật với trang đọc tài liệu).
    /// </summary>
    public static async Task<bool> CoTheHoiTaiLieuAsync(IUnitOfWork uow, Guid userId, Guid? documentId, CancellationToken ct = default)
    {
        if (documentId is not Guid ma) return true;
        var taiLieu = await uow.Documents.GetByIdAsync(ma, ct);
        return taiLieu != null && await CourseRules.CanReadDocumentAsync(uow, taiLieu, userId, ct);
    }

    /// <summary>
    /// 🆕 (đợt 53, rà soát) Phiên đã có tin nhắn nào chưa — cho quy tắc câu nối tiếp của ChatIntentGate. Lấy 1 dòng
    /// mới nhất là đủ; hàm chỉ được gọi khi tin đã khớp các điều kiện rẻ, nên tin bình thường không tốn truy vấn này.
    /// </summary>
    public static async Task<bool> PhienCoLichSuAsync(IUnitOfWork uow, Guid sessionId, CancellationToken ct = default)
        => (await uow.Chats.GetRecentMessagesAsync(sessionId, 1, ct)).Count > 0;
}
