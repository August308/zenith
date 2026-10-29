using Zenith.Application.Features.Chat;   // 🆕 (2026-09-03, đợt 5) GroundednessAnalyzer
using Zenith.Domain.Enums;

namespace Zenith.Application.Common.DTOs.Chat;

public class ChatMessageDto
{
    public Guid Id { get; set; }
    public MessageRole Role { get; set; }
    public string Content { get; set; } = string.Empty;
    public List<string> SourceChunks { get; set; } = new();
    public int? TokensUsed { get; set; }
    public DateTime CreatedAt { get; set; }

    /// <summary>
    /// 🆕 (2026-09-03, đợt 5) Kết quả kiểm chứng bám nguồn, đã đọc sẵn từ JSON.
    ///
    /// NULL nghĩa là KHÔNG KIỂM ĐƯỢC (tin nhắn cũ trước đợt 5, trả lời trúng bộ nhớ đệm, hoặc
    /// dịch vụ xếp hạng lại đang hỏng) — khác hẳn với "đã kiểm và không tìm thấy nguồn nào".
    /// Giao diện phải phân biệt hai thứ này: hiện "0% bám nguồn" cho một câu trả lời chưa hề
    /// được kiểm là một lời buộc tội sai.
    /// </summary>
    public GroundednessAnalyzer.GroundednessReport? Groundedness { get; set; }
}