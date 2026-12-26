using System.Text.Json;
using Microsoft.Extensions.Logging;
using Zenith.Application.Common;
using Zenith.Application.Common.DTOs.Chat;
using Zenith.Application.Common.Interfaces;
using Zenith.Application.Features.Chat.Intent;
using Zenith.Domain.Entities;
using Zenith.Domain.Enums;
using Zenith.Domain.Interfaces;

namespace Zenith.Application.Features.Chat.Commands;

public class SendMessageCommand
{
    public Guid UserId { get; set; }
    public SendMessageDto Dto { get; set; } = null!;
}

/// <summary>
/// RAG Pipeline ♻️ EduRAG RagController.Query — nâng cấp: không cần Python.
///
/// 🔧 (2026-09-01) NÂNG CẤP TRUY HỒI. Bước tìm kiếm (trước đây là 2 dòng: embed rồi gọi
/// Qdrant top-5) đã chuyển hết sang <see cref="RagRetrievalService"/>, nay gồm: viết lại câu
/// hỏi nối tiếp → tìm theo ngữ nghĩa → tìm theo từ khoá BM25 → trộn RRF → xếp hạng lại bằng
/// cross-encoder. Handler này chỉ còn lo phần nghiệp vụ của nó: lưu tin nhắn, dựng prompt,
/// gọi mô hình, ghi nhật ký hoạt động.
///
/// Các bước còn lại:
/// 1. Lưu ChatMessage (role=User)
/// 2. Truy hồi ngữ cảnh (RagRetrievalService)
/// 3. Không có đoạn nào đủ liên quan → câu dự phòng, KHÔNG gọi mô hình (tránh bịa đặt)
/// 4. Dựng prompt: system + lịch sử + ngữ cảnh + câu hỏi
/// 5. IAiService.GenerateTextAsync → câu trả lời (qua OpenRouter)
/// 6. Lưu ChatMessage (role=Assistant, sourceChunks = chỉ số đoạn đã dùng)
/// 7. Log UserActivityLog "RagChat:{sessionId}"
/// </summary>
public class SendMessageCommandHandler
{
    private readonly IUnitOfWork _uow;
    private readonly IAiService _ai;
    private readonly RagRetrievalService _retrieval;
    private readonly ILogger<SendMessageCommandHandler> _logger;
    // 🆕 (2026-12-10, đợt 52) Cổng phân loại tin nhắn — tuỳ chọn, giống handler streaming.
    private readonly ChatIntentGate? _intent;

    public SendMessageCommandHandler(
        IUnitOfWork uow,
        IAiService ai,
        RagRetrievalService retrieval,
        ILogger<SendMessageCommandHandler> logger,
        ChatIntentGate? intent = null)
    {
        _uow = uow; _ai = ai; _retrieval = retrieval; _logger = logger; _intent = intent;
    }

    public async Task<Result<ChatMessageDto>> HandleAsync(SendMessageCommand command, CancellationToken ct = default)
    {
        var dto = command.Dto;
        // 🔧 (2026-11-23, đợt 43) Kiểm cả ĐỘ DÀI (ChatRules.MaxQuestionLength), không chỉ rỗng.
        if (ChatRules.KiemCauHoi(dto.Content) is string loiCauHoi)
            return Result<ChatMessageDto>.Failure(loiCauHoi, 400);

        // Resolve session thật — ưu tiên session FE gửi lên (do GetOrCreateChatSessionQuery tạo
        // sẵn khi render trang), fallback GetOrCreate nếu id không hợp lệ/không thuộc user.
        var session = await _uow.Chats.GetByIdAsync(dto.SessionId, ct);
        if (session == null || session.UserId != command.UserId)
        {
            // 🔧 (2026-11-23, đợt 43) Nhánh dự phòng tạo phiên mới theo dto.DocumentId — trường đến từ trình duyệt,
            // nên phải qua đúng cửa kiểm như trang /chat (ChatRules), không được tạo phiên trỏ vào tài liệu của người khác.
            if (!await ChatRules.CoTheHoiTaiLieuAsync(_uow, command.UserId, dto.DocumentId, ct))
                return Result<ChatMessageDto>.NotFound(ChatRules.TaiLieuKhongHopLe);
            session = await _uow.Chats.GetOrCreateSessionAsync(command.UserId, dto.DocumentId, ct);
        }

        // 🆕 (2026-12-10, đợt 52) Phân loại TRƯỚC truy hồi — đường dự phòng phải chặn giống hệt đường streaming,
        // không thì kẻ spam chỉ cần gọi thẳng /chat/send là vòng qua được cổng.
        // 🔧 (đợt 53, rà soát) Xét theo PHIÊN: "tiếp đi"/"sai rồi" sau một câu trả lời là câu nối tiếp, không phải xã
        // giao — xem quy tắc câu nối tiếp trong ChatIntentGate. Lịch sử chỉ được tra khi tin đã khớp các điều kiện rẻ.
        var maPhien = session.Id;
        var yDinh = _intent is null
            ? ChatIntentVerdict.Skipped(ChatIntentMode.Off)
            : await _intent.EvaluateInSessionAsync(dto.Content, c => ChatRules.PhienCoLichSuAsync(_uow, maPhien, c), ct);

        // ⚠️ Truy hồi TRƯỚC khi lưu câu hỏi của người dùng. Nếu lưu trước, câu hỏi vừa gõ sẽ
        // nằm trong lịch sử mà chính nó dùng để tự giải nghĩa — mô hình viết lại sẽ thấy câu
        // hỏi hai lần và dễ trả về nguyên văn thay vì giải nghĩa đại từ.
        // Tin bị chặn thì không truy hồi gì cả (null) — nhánh đầu tiên bên dưới trả câu mẫu.
        var retrieval = yDinh.Blocked
            ? null
            : await _retrieval.RetrieveAsync(command.UserId, session, dto.Content.Trim(), ct);

        // 1. Dựng tin nhắn của user NGAY lúc nhận câu hỏi (CreatedAt = thời điểm hỏi).
        // 🔧 (2026-12-03, đợt 48) Nhưng chỉ GHI vào phiên SAU khi đã có câu trả lời (bước 5b).
        // Bản cũ ghi ở đây, nên khi mô hình sinh văn bản hỏng thì lịch sử còn lại một câu hỏi
        // không có lời đáp — lần hỏi sau ConversationMemory đọc nó như một lượt hội thoại dở.
        // Đường streaming (SendMessageStreamCommand) vốn đã "hỏng thì không lưu gì"; giờ hai
        // đường giống nhau.
        var userMessage = new ChatMessage
        {
            SessionId = session.Id,
            Role = MessageRole.User,
            // 🆕 (đợt 52) Chèn lệnh bị chặn ⇒ lưu câu thay thế (xem ChatIntentGate.StoredUserContent).
            Content = ChatIntentGate.StoredUserContent(yDinh, dto.Content.Trim())
        };

        string answer;
        List<string> sourceChunks;

        if (retrieval == null)
        {
            // 🆕 (đợt 52) Cổng phân loại đã chặn ⇒ câu trả lời mẫu, không gọi dịch vụ nào, không đệm.
            answer = _intent!.ReplyFor(yDinh, dto.Content);
            sourceChunks = new List<string>();
        }
        else if (retrieval.CachedAnswer is { } daDem)
        {
            // 🆕 (2026-09-01, đợt 2) Câu hỏi này (hoặc một cách diễn đạt gần như y hệt) đã được
            // trả lời trong 30 phút qua ⇒ trả lại luôn, KHÔNG gọi mô hình sinh văn bản.
            // Tiết kiệm hạn mức API và phản hồi tức thì. Xem SemanticAnswerCache.
            answer = daDem.Answer;
            sourceChunks = daDem.SourceChunks;
        }
        else if (retrieval.Chunks.Count == 0)
        {
            answer = RagPromptBuilder.BuildNoContextAnswer(
                RagPromptBuilder.ScopeKindOf(session.DocumentId, session.CourseId));
            sourceChunks = new List<string>();
        }
        else
        {
            var context = RagPromptBuilder.BuildContext(retrieval.Chunks.Select(c => c.Content));
            var historyBlock = ConversationMemory.BuildHistoryBlock(retrieval.History);
            var prompt = RagPromptBuilder.BuildPromptWithHistory(context, dto.Content, historyBlock);

            // 🆕 (2026-08-29) NF-P-02 — SRS đặt mốc 8 giây cho một lượt trả lời của AI
            using (PerfTimer.Start(_logger, "NF-P-02 AiChat", 8000))
            {
                // 🔧 (2026-10-21, đợt 25) Chọn lời dặn hệ thống THEO CHẾ ĐỘ của phiên, giống hệt
                // đường streaming (SendMessageStreamCommand.PrepareAsync). Đây là đường dự phòng:
                // trình duyệt chỉ rơi xuống đây khi /chat/stream hỏng. Bản cũ luôn dùng SystemPrompt
                // thường, nên đúng lúc mạng chập chờn thì phiên "Học kiểu Socratic" bỗng trả lời
                // thẳng đáp án — người học không hiểu vì sao chế độ gợi mở tự tắt.
                var loiDanHeThong = session.IsSocratic
                    ? RagPromptBuilder.SocraticSystemPrompt
                    : RagPromptBuilder.SystemPrompt;
                // 🔧 (2026-12-03, đợt 48) Bọc try/catch. IAiService NÉM khi OpenRouter lỗi (hết lượt,
                // quá tải, đứt mạng) để bên gọi phân biệt được "AI trả rỗng" với "API chết" — mọi
                // handler gọi AI khác đều đã bắt, riêng chỗ này sót. Hệ quả cũ: ngoại lệ lên tới
                // middleware thành HTTP 500, trình duyệt rơi vào khối catch và báo "Không thể kết
                // nối" — sai lý do, người học tưởng mạng hỏng. Giờ trả thông báo chung ThongBaoAi
                // như tạo quiz. Huỷ do người dùng đóng trang (ct đã huỷ) thì vẫn để ngoại lệ đi lên.
                try
                {
                    answer = await _ai.GenerateTextAsync(prompt, loiDanHeThong, ct);
                }
                catch (Exception ex) when (ex is not OperationCanceledException || !ct.IsCancellationRequested)
                {
                    _logger.LogWarning(ex, "SendMessage: mô hình sinh văn bản lỗi — trả thông báo thay vì 500");
                    return Result<ChatMessageDto>.Failure(ThongBaoAi.KhongGoiDuoc("trả lời"), 503);
                }
                // 🔧 (2026-12-24, đợt 63) AI trả về rỗng: báo lỗi, không lưu và không đệm — trước đây thành bong bóng trống kèm nguồn.
                if (string.IsNullOrWhiteSpace(answer))
                {
                    _logger.LogWarning("SendMessage: AI trả về rỗng");
                    return Result<ChatMessageDto>.Failure(ThongBaoAi.KhongGoiDuoc("trả lời"), 503);
                }
            }

            // 🔧 (2026-09-01, đợt 2) Lưu KÈM documentId theo dạng "{documentId}:{chunkIndex}"
            // thay vì chỉ số thứ tự trần. Có documentId thì máy chủ mới tra ngược ra nội dung
            // đoạn được, và chip "Đoạn #3" dưới bong bóng chat mới bấm xem được — xem
            // ChatSourceRef. Tin nhắn cũ dạng "3" vẫn đọc được bình thường.
            sourceChunks = retrieval.Chunks
                .Select(c => ChatSourceRef.Format(c.DocumentId, c.ChunkIndex))
                .Distinct()
                .ToList();

            // Ghi vào bộ nhớ đệm ngữ nghĩa để lần hỏi lại không phải chạy lại cả chuỗi RAG.
            _retrieval.RememberAnswer(command.UserId, RagRetrievalService.CacheScopeOf(session), retrieval.QueryVector,
                                      dto.Content.Trim(), answer, sourceChunks);
        }

        // 5b. Đã có câu trả lời ⇒ giờ mới ghi câu hỏi vào phiên (xem chú thích ở bước 1).
        await _uow.Chats.AddMessageAsync(userMessage, ct);

        // 6. Lưu tin nhắn trả lời của AI
        var assistantMessage = new ChatMessage
        {
            SessionId = session.Id,
            Role = MessageRole.Assistant,
            Content = answer,
            SourceChunksJson = JsonSerializer.Serialize(sourceChunks)
        };
        await _uow.Chats.AddMessageAsync(assistantMessage, ct);

        await _uow.SaveChangesAsync(ct);

        // 7. Log hoạt động — WeaknessEngine/BestHourDetection dùng để tính pattern IsBursting, BestHour
        // 🆕 (đợt 52) Kèm dự đoán của bộ phân loại vào MetadataJson của chính dòng này (null khi không chạy cổng).
        await _uow.ActivityLogs.LogAsync(command.UserId, $"RagChat:{session.Id}", yDinh.ToMetadataJson(dto.Content.Trim()), ct);
        await _uow.SaveChangesAsync(ct);

        return Result<ChatMessageDto>.Success(new ChatMessageDto
        {
            Id = assistantMessage.Id,
            Role = assistantMessage.Role,
            Content = assistantMessage.Content,
            SourceChunks = sourceChunks,
            TokensUsed = assistantMessage.TokensUsed,
            CreatedAt = assistantMessage.CreatedAt
        });
    }
}
