using Microsoft.Extensions.Logging;
using Zenith.Application.Common;
using Zenith.Application.Common.Interfaces;
using Zenith.Domain.Enums;
using Zenith.Domain.Interfaces;

namespace Zenith.Application.Features.Chat.Queries;

public class GetFollowUpQuestionsQuery
{
    public Guid UserId { get; set; }
    public Guid SessionId { get; set; }
}

/// <summary>
/// 🆕 (2026-09-02, đợt 4) Sinh 3 câu hỏi tiếp theo cho cuộc trao đổi vừa xong.
///
/// Xem <see cref="FollowUpSuggestions"/> để biết vì sao tính năng này tồn tại và vì sao nó là
/// một lời gọi riêng thay vì gắn đuôi vào câu trả lời chính.
///
/// ━━ KHÔNG BAO GIỜ LÀ LỖI ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
/// Đây là tính năng PHỤ TRỢ. Mọi trục trặc — chưa có tin nhắn nào, mô hình hết hạn mức, trả
/// về rác không bóc được — đều dẫn tới cùng một kết quả: danh sách rỗng, giao diện không hiện
/// gì. Ném lỗi ở đây sẽ hiện một thông báo đỏ ngay sau một câu trả lời hoàn toàn thành công,
/// khiến người dùng tưởng câu trả lời có vấn đề. Đúng tinh thần chống suy biến R-11.
/// </summary>
public class GetFollowUpQuestionsQueryHandler
{
    private readonly IUnitOfWork _uow;
    private readonly IAiService _ai;
    private readonly ILogger<GetFollowUpQuestionsQueryHandler> _logger;

    public GetFollowUpQuestionsQueryHandler(
        IUnitOfWork uow, IAiService ai, ILogger<GetFollowUpQuestionsQueryHandler> logger)
    { _uow = uow; _ai = ai; _logger = logger; }

    public async Task<Result<List<string>>> HandleAsync(
        GetFollowUpQuestionsQuery query, CancellationToken ct = default)
    {
        var rong = new List<string>();

        // Kiểm quyền sở hữu phiên — sessionId đi từ trình duyệt lên nên không được tin.
        var session = await _uow.Chats.GetByIdAsync(query.SessionId, ct);
        if (session == null || session.UserId != query.UserId)
            return Result<List<string>>.Success(rong);

        // Chỉ cần đúng cặp hỏi–đáp gần nhất. Lấy 4 tin để chắc chắn tóm được cặp cuối kể cả
        // khi có tin nhắn hệ thống xen vào.
        var recent = await _uow.Chats.GetRecentMessagesAsync(query.SessionId, 4, ct);
        if (recent.Count < 2) return Result<List<string>>.Success(rong);

        var answer = recent.LastOrDefault(m => m.Role == MessageRole.Assistant);
        var question = recent.LastOrDefault(m => m.Role == MessageRole.User);
        if (answer == null || question == null) return Result<List<string>>.Success(rong);

        // Câu trả lời dự phòng ("tài liệu không đề cập...") thì không có gì để đào sâu — gợi ý
        // lúc này chỉ dẫn người học đi sâu hơn vào chỗ hệ thống vốn đã không trả lời được.
        if (string.IsNullOrWhiteSpace(answer.SourceChunksJson) || answer.SourceChunksJson == "[]")
            return Result<List<string>>.Success(rong);

        try
        {
            var raw = await _ai.GenerateTextAsync(
                FollowUpSuggestions.BuildPrompt(question.Content, answer.Content), null, ct);

            var suggestions = FollowUpSuggestions.Parse(raw);

            // Không bóc được câu nào không phải là lỗi cần báo động, nhưng đáng ghi lại: nếu
            // chuyện này xảy ra liên tục thì lời nhắc cần sửa, chứ không phải mô hình hỏng.
            if (suggestions.Count == 0)
                _logger.LogInformation("Gợi ý câu hỏi: không bóc được câu nào từ phản hồi của mô hình");

            return Result<List<string>>.Success(suggestions);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Gợi ý câu hỏi: gọi mô hình thất bại — bỏ qua, không ảnh hưởng câu trả lời");
            return Result<List<string>>.Success(rong);
        }
    }
}
