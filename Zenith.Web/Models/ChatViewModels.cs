using Zenith.Application.Common.DTOs.Chat;

namespace Zenith.Web.Models;

/// <summary>
/// 🆕 (2026-10-07, đợt 23) Khung hội thoại dùng CHUNG cho trang Hỏi tài liệu và màn chia đôi
/// "đọc + hỏi" (Views/Shared/_ChatPanel.cshtml). Tách partial để hai màn hình không thể hiện hai
/// kiểu bong bóng khác nhau — zenith.js chỉ có MỘT bộ mã chat và nó giả định đúng một cấu trúc DOM.
/// </summary>
public class ChatPanelViewModel
{
    public List<ChatMessageDto> Messages { get; set; } = new();

    /// <summary>
    /// Tên các tài liệu có thể xuất hiện làm nguồn. Chỉ dùng khi <see cref="ShowDocumentNames"/>:
    /// lúc đó chip nguồn ghi kèm tên tài liệu, vì "Đoạn #12" không nói được là đoạn 12 của tài
    /// liệu nào khi phạm vi hỏi gồm nhiều tài liệu.
    /// </summary>
    public Dictionary<Guid, string> DocTitles { get; set; } = new();

    /// <summary>true khi phạm vi hỏi gồm NHIỀU tài liệu (mọi tài liệu của tôi / cả khoá học).</summary>
    public bool ShowDocumentNames { get; set; }

    /// <summary>Lời chào khi phiên chưa có tin nhắn nào.</summary>
    // 🔧 (2026-12-07, đợt 49) Đợt 47 rút gọn lời chào ở màn Đọc + hỏi nhưng sót câu mặc định này — trang Hỏi tài liệu (/chat) vẫn
    // chào "Xin chào! Tôi là AI học tập của bạn…". Dùng đúng câu của màn Đọc + hỏi: nói cách dùng, không tự giới thiệu.
    public string Greeting { get; set; } = "Hỏi về nội dung tài liệu. Bấm số nguồn trong câu trả lời để xem đoạn gốc.";

    public string InputPlaceholder { get; set; } = "Hỏi AI về tài liệu của bạn...";

    /// <summary>Nhãn chip nguồn — MỘT chỗ dựng, dùng cho cả Razor; zenith.js có bản đối xứng (nhanNguon).</summary>
    public string SourceLabel(Zenith.Application.Features.Chat.ChatSourceRef nguon)
    {
        if (!ShowDocumentNames || nguon.DocumentId is not Guid ma || !DocTitles.TryGetValue(ma, out var ten))
            return nguon.Display;
        return RutGon(ten) + " · #" + nguon.ChunkIndex;
    }

    /// <summary>Tên tài liệu rút gọn cho vừa một chip. 24 ký tự: đủ nhận ra, không đẩy chip xuống dòng.</summary>
    public const int MaxTitleInChip = 24;

    public static string RutGon(string ten)
    {
        var sach = (ten ?? string.Empty).Trim();
        return sach.Length <= MaxTitleInChip ? sach : sach[..(MaxTitleInChip - 1)].TrimEnd() + "…";
    }
}

/// <summary>🆕 (2026-10-07, đợt 23) Trang Hỏi tài liệu (Views/Chat/Index.cshtml) — thay cho tuple cũ.</summary>
public class ChatPageViewModel
{
    public List<ChatSessionDto> Sessions { get; set; } = new();
    public Guid SessionId { get; set; }
    public Guid? DocumentId { get; set; }
    public Guid? CourseId { get; set; }
    public bool IsSocratic { get; set; }

    public ChatPanelViewModel Panel { get; set; } = new();

    /// <summary>
    /// Các lựa chọn trong ô "Phạm vi". Value: "all" · "doc:{id}" · "course:{id}" — zenith.js (chatDoiPhamVi) đổi thành
    /// URL. 🔧 (đợt 43) Kiểu dời xuống Application (GetChatPageQuery dựng danh sách này).
    /// </summary>
    public List<Zenith.Application.Features.Chat.Queries.ChatScopeOption> Scopes { get; set; } = new();
    public string CurrentScope { get; set; } = "all";

    /// <summary>Dòng mô tả dưới tiêu đề: đang hỏi trên cái gì.</summary>
    public string ScopeDescription { get; set; } = string.Empty;
}
