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

public class SendMessageStreamCommand
{
    public Guid UserId { get; set; }
    public SendMessageDto Dto { get; set; } = null!;
}

/// <summary>
/// 🆕 (2026-08-27) Bản STREAMING của SendMessageCommand — câu trả lời hiện dần từng chữ thay vì
/// chờ 10–20 giây rồi đổ ra một cục.
///
/// ⚠️ VÌ SAO CHIA LÀM 3 BƯỚC (Prepare → StreamAnswer → Finalize) thay vì 1 hàm duy nhất:
/// C# KHÔNG cho phép đặt "yield return" bên trong khối try...catch. Nếu gộp tất cả vào một
/// iterator (async IAsyncEnumerable), sẽ không thể bắt lỗi của bước embedding/Qdrant/lưu DB —
/// lỗi sẽ văng ra giữa chừng khi response SSE đã bắt đầu gửi, và client nhận được một luồng
/// đứt đoạn không giải thích được. Tách ra thì:
///   • Prepare  — chạy trước, TRẢ VỀ Result (bắt lỗi bình thường được). Nếu hỏng, controller
///                vẫn chưa gửi byte nào nên trả lỗi sạch sẽ được.
///   • Stream   — iterator thuần, chỉ đọc từ AI và yield ra, không I/O phụ.
///   • Finalize — chạy sau khi stream xong, lưu tin nhắn AI + activity log.
/// Handler cũ (SendMessageCommandHandler) GIỮ NGUYÊN, làm phương án dự phòng khi trình duyệt
/// hoặc mạng không hỗ trợ streaming — xem sendMessageStreaming() trong zenith.js.
/// </summary>
public class SendMessageStreamCommandHandler
{
    private readonly IUnitOfWork _uow;
    private readonly IAiService _ai;
    private readonly RagRetrievalService _retrieval;
    // 🆕 (2026-09-03, đợt 5) Kiểm chứng câu trả lời có bám vào tài liệu không.
    private readonly GroundednessChecker _grounding;
    private readonly ILogger<SendMessageStreamCommandHandler> _logger;
    // 🆕 (2026-12-10, đợt 52) Cổng phân loại tin nhắn — tham số TUỲ CHỌN để các test dựng handler bằng tay vẫn chạy.
    private readonly ChatIntentGate? _intent;

    // 🔧 (2026-09-01) IVectorService không còn được tiêm thẳng vào đây nữa — toàn bộ đường
    // truy hồi (viết lại câu hỏi, tìm ngữ nghĩa, tìm từ khoá, trộn RRF, xếp hạng lại) nằm
    // trong RagRetrievalService và được DÙNG CHUNG với handler không streaming, để hai đường
    // không thể trả lời khác nhau cho cùng một câu hỏi.
    public SendMessageStreamCommandHandler(IUnitOfWork uow, IAiService ai, RagRetrievalService retrieval,
        GroundednessChecker grounding, ILogger<SendMessageStreamCommandHandler> logger, ChatIntentGate? intent = null)
    {
        _uow = uow; _ai = ai; _retrieval = retrieval; _grounding = grounding; _logger = logger; _intent = intent;
    }

    /// <summary>
    /// BƯỚC 1 — xác thực session, embed câu hỏi, tìm chunk liên quan, dựng prompt.
    /// KHÔNG gọi model sinh văn bản và KHÔNG ghi tin nhắn nào vào DB ở bước này.
    /// </summary>
    public async Task<Result<ChatStreamPreparation>> PrepareAsync(SendMessageStreamCommand command, CancellationToken ct = default)
    {
        var dto = command.Dto;
        // 🔧 (2026-11-23, đợt 43) Kiểm cả ĐỘ DÀI (ChatRules.MaxQuestionLength), không chỉ rỗng.
        if (ChatRules.KiemCauHoi(dto.Content) is string loiCauHoi)
            return Result<ChatStreamPreparation>.Failure(loiCauHoi, 400);

        var session = await _uow.Chats.GetByIdAsync(dto.SessionId, ct);
        if (session == null || session.UserId != command.UserId)
        {
            // 🔧 (2026-11-23, đợt 43) Nhánh dự phòng tạo phiên mới theo dto.DocumentId — trường đến từ trình duyệt,
            // nên phải qua đúng cửa kiểm như trang /chat (ChatRules), không được tạo phiên trỏ vào tài liệu của người khác.
            if (!await ChatRules.CoTheHoiTaiLieuAsync(_uow, command.UserId, dto.DocumentId, ct))
                return Result<ChatStreamPreparation>.NotFound(ChatRules.TaiLieuKhongHopLe);
            session = await _uow.Chats.GetOrCreateSessionAsync(command.UserId, dto.DocumentId, ct);
        }

        // ⚠️ CỐ TÌNH KHÔNG lưu câu hỏi ở đây — xem giải thích dài trong
        // ChatStreamPreparation.UserMessageContent. Tóm tắt: lưu ngay ở bước này sẽ khiến câu
        // hỏi bị lưu 2 lần nếu streaming hỏng và client lùi về /chat/send.

        // 🆕 (2026-12-10, đợt 52) Phân loại TRƯỚC truy hồi: bị chặn thì không viết lại câu hỏi (LLM), không embedding,
        // không rerank, không sinh — trả câu mẫu qua DirectAnswer, client nhận trên cùng luồng SSE như mọi lần.
        // Kiểm sau bước xác thực phiên để tin bị chặn vẫn lưu đúng phiên của người dùng.
        // 🔧 (đợt 53, rà soát) Xét theo PHIÊN: "tiếp đi"/"sai rồi" sau một câu trả lời là câu nối tiếp, không phải xã
        // giao — xem quy tắc câu nối tiếp trong ChatIntentGate. Lịch sử chỉ được tra khi tin đã khớp các điều kiện rẻ.
        var maPhien = session.Id;
        var yDinh = _intent is null
            ? ChatIntentVerdict.Skipped(ChatIntentMode.Off)
            : await _intent.EvaluateInSessionAsync(dto.Content, c => ChatRules.PhienCoLichSuAsync(_uow, maPhien, c), ct);
        if (yDinh.Blocked)
            return Result<ChatStreamPreparation>.Success(new ChatStreamPreparation
            {
                SessionId = session.Id,
                UserMessageContent = dto.Content.Trim(),
                AskedAt = DateTime.UtcNow,
                DocumentId = RagRetrievalService.CacheScopeOf(session),
                DirectAnswer = _intent!.ReplyFor(yDinh, dto.Content),
                Intent = yDinh
            });

        // 🔧 (2026-09-01) Một lời gọi duy nhất thay cho 2 dòng embed + Qdrant top-5 trước đây.
        // Bên trong là cả đường truy hồi lai đã mô tả ở RagRetrievalService.
        var retrieval = await _retrieval.RetrieveAsync(command.UserId, session, dto.Content.Trim(), ct);

        var prep = new ChatStreamPreparation
        {
            SessionId = session.Id,
            UserMessageContent = dto.Content.Trim(),
            AskedAt = DateTime.UtcNow,
            QueryVector = retrieval.QueryVector,
            // 🔧 (đợt 23) Khoá PHẠM VI (tài liệu hoặc khoá học), không còn là DocumentId trần.
            DocumentId = RagRetrievalService.CacheScopeOf(session),
            Explain = retrieval.Explain,
            Intent = yDinh
        };

        if (retrieval.CachedAnswer is { } daDem)
        {
            // 🆕 (2026-09-01, đợt 2) Trúng bộ nhớ đệm ngữ nghĩa ⇒ KHÔNG gọi mô hình sinh văn bản.
            // Đi qua DirectAnswer nên client vẫn nhận trên cùng một luồng SSE như mọi lần khác,
            // không phải xử lý thêm kiểu phản hồi nào mới. Xem SemanticAnswerCache.
            prep.DirectAnswer = daDem.Answer;
            prep.SourceChunks = daDem.SourceChunks;
            prep.AnswerCameFromCache = true;
        }
        else if (retrieval.Chunks.Count == 0)
        {
            // Không đủ ngữ cảnh ⇒ KHÔNG gọi AI, trả câu dự phòng để model không bịa
            prep.DirectAnswer = RagPromptBuilder.BuildNoContextAnswer(
                RagPromptBuilder.ScopeKindOf(session.DocumentId, session.CourseId));
        }
        else
        {
            var context = RagPromptBuilder.BuildContext(retrieval.Chunks.Select(c => c.Content));
            var historyBlock = ConversationMemory.BuildHistoryBlock(retrieval.History);
            prep.Prompt = RagPromptBuilder.BuildPromptWithHistory(context, dto.Content, historyBlock);
            // 🆕 (2026-09-03, đợt 5) CHỌN SYSTEM PROMPT THEO CHẾ ĐỘ CỦA PHIÊN.
            //
            // Chế độ Socratic chốt ở mức PHIÊN chứ không phải từng tin nhắn — xem chú thích
            // trong ChatSession.IsSocratic. Ở đây chỉ còn việc đọc cờ đó ra và đổi lời dặn hệ
            // thống; toàn bộ đường truy hồi, trích dẫn và kiểm chứng bám nguồn giữ nguyên,
            // nên chế độ này không tạo ra một nhánh xử lý song song nào để phải bảo trì.
            prep.SystemPrompt = session.IsSocratic
                ? RagPromptBuilder.SocraticSystemPrompt
                : RagPromptBuilder.SystemPrompt;
            // 🔧 (2026-09-01, đợt 2) Kèm documentId để chip nguồn bấm xem được — xem ChatSourceRef.
            prep.SourceChunks = retrieval.Chunks
                .Select(c => ChatSourceRef.Format(c.DocumentId, c.ChunkIndex))
                .Distinct()
                .ToList();

            // 🆕 (2026-09-03, đợt 5) Giữ lại NGUYÊN VĂN các đoạn để bước Finalize kiểm chứng
            // được từng mệnh đề. KHÔNG Distinct ở đây: chỉ số trong danh sách này phải khớp
            // với chỉ số mà IRerankService trả về, nên loại trùng sẽ làm lệch ánh xạ.
            prep.RetrievedContents = retrieval.Chunks.Select(c => c.Content).ToList();
        }

        return Result<ChatStreamPreparation>.Success(prep);
    }

    /// <summary>
    /// BƯỚC 2 — iterator thuần: chỉ chuyển tiếp từng mẩu văn bản từ AI ra ngoài.
    /// Không có try/catch ở đây (C# cấm yield trong try/catch) — controller bọc vòng lặp
    /// duyệt IAsyncEnumerable này trong try/catch của chính nó.
    /// </summary>
    public IAsyncEnumerable<string> StreamAnswerAsync(ChatStreamPreparation prep, CancellationToken ct = default)
        => _ai.GenerateTextStreamAsync(prep.Prompt!, prep.SystemPrompt, ct);

    /// <summary>
    /// BƯỚC 3 — lưu câu trả lời hoàn chỉnh của AI + ghi activity log (WeaknessEngine dùng để
    /// tính pattern IsBursting / BestStudyHour).
    /// </summary>
    public async Task<Result<ChatMessageDto>> FinalizeAsync(Guid userId, ChatStreamPreparation prep, string fullAnswer, CancellationToken ct = default)
    {
        // Lưu CẢ HAI tin nhắn ở đây (xem giải thích trong ChatStreamPreparation): hoặc cả cặp
        // hỏi–đáp cùng vào DB, hoặc không có gì cả — không bao giờ để lại câu hỏi mồ côi.
        await _uow.Chats.AddMessageAsync(new ChatMessage
        {
            SessionId = prep.SessionId,
            Role = MessageRole.User,
            // 🆕 (đợt 52) Chèn lệnh bị chặn ⇒ lưu câu thay thế, không đưa lệnh vào lịch sử của lượt sau.
            Content = prep.Intent is { } yd ? ChatIntentGate.StoredUserContent(yd, prep.UserMessageContent) : prep.UserMessageContent,
            CreatedAt = prep.AskedAt   // giữ đúng mốc thời gian lúc người dùng bấm gửi
        }, ct);

        // 🆕 (2026-09-03, đợt 5) Kiểm chứng bám nguồn TRƯỚC khi dựng thực thể, để kết quả đi
        // cùng tin nhắn trong một lần lưu duy nhất — không có trạng thái trung gian nào mà
        // tin nhắn đã tồn tại nhưng chưa có kết quả kiểm chứng.
        //
        // CheckAsync không bao giờ ném (xem GroundednessChecker): trả null nghĩa là "không
        // kiểm được", và cột để null đúng bằng ý nghĩa đó. Câu trả lời vẫn được lưu và hiển
        // thị bình thường dù dịch vụ xếp hạng lại có sập.
        // 🔧 (2026-12-24, đợt 63) Câu trả lời bị ngắt giữa chừng thì KHÔNG kiểm: nhãn xanh "1/1 ý được tìm thấy trong tài liệu"
        // trên nửa câu khiến người học tin đó là câu hoàn chỉnh đã được xác nhận.
        var groundedness = prep.AnswerIncomplete ? null : await _grounding.CheckAsync(fullAnswer, prep.RetrievedContents, ct);

        var assistantMessage = new ChatMessage
        {
            SessionId = prep.SessionId,
            Role = MessageRole.Assistant,
            Content = fullAnswer,
            SourceChunksJson = JsonSerializer.Serialize(prep.SourceChunks),
            GroundednessJson = groundedness
        };
        await _uow.Chats.AddMessageAsync(assistantMessage, ct);
        await _uow.SaveChangesAsync(ct);

        // 🆕 (2026-09-01, đợt 2) Ghi vào bộ nhớ đệm ngữ nghĩa — nhưng KHÔNG ghi lại khi câu trả
        // lời vốn vừa được ĐỌC RA từ đệm, vì làm vậy chỉ đẩy một bản sao y hệt vào danh sách và
        // chiếm chỗ của những câu hỏi khác.
        // 🔧 (2026-10-21, đợt 25) Thêm điều kiện !AnswerIncomplete: câu trả lời bị đứt giữa chừng
        // vẫn lưu vào lịch sử ở trên, nhưng không được đệm — xem ChatStreamPreparation.AnswerIncomplete.
        // 🆕 (đợt 52) Và không đệm câu trả lời mẫu của cổng phân loại (không có vector câu hỏi, không thuộc tài liệu nào).
        if (!prep.AnswerCameFromCache && !prep.AnswerIncomplete && prep.Intent?.Blocked != true)
            _retrieval.RememberAnswer(userId, prep.DocumentId, prep.QueryVector,
                                      prep.UserMessageContent, fullAnswer, prep.SourceChunks);

        // 🆕 (đợt 52) Dự đoán của bộ phân loại đi vào MetadataJson của CHÍNH dòng nhật ký này — xem
        // ChatIntentVerdict.ToMetadataJson về lý do không ghi thêm dòng riêng.
        await _uow.ActivityLogs.LogAsync(userId, $"RagChat:{prep.SessionId}",
            prep.Intent?.ToMetadataJson(prep.UserMessageContent), ct);
        await _uow.SaveChangesAsync(ct);

        return Result<ChatMessageDto>.Success(new ChatMessageDto
        {
            Id = assistantMessage.Id,
            Role = assistantMessage.Role,
            Content = assistantMessage.Content,
            SourceChunks = prep.SourceChunks,
            Groundedness = GroundednessAnalyzer.Parse(groundedness),
            TokensUsed = assistantMessage.TokensUsed,
            CreatedAt = assistantMessage.CreatedAt
        });
    }

    /// <summary>
    /// 🆕 (2026-11-23, đợt 43) TOÀN BỘ một lượt chat streaming dưới dạng dãy sự kiện — trước đây ghép trong
    /// ChatController.Stream. Controller chỉ còn tuần tự hoá từng sự kiện thành một khung SSE; mọi quyết định
    /// (lỗi nào báo ra sao, khi nào lưu, khi nào đo thời gian, hỏng giữa chừng thì giữ phần nào) nằm ở đây.
    ///
    /// Các loại sự kiện (trường "type"): sources → delta… → done, hoặc error ở bất kỳ đâu.
    /// Client (sendMessageStreaming trong zenith.js) tự lùi về /chat/send nếu hỏng TRƯỚC khi chữ đầu tiên hiện ra.
    ///
    /// Vì sao không bọc "yield return" trong try/catch: C# không cho yield bên trong khối try có catch. Nên mỗi
    /// bước có thể ném lỗi chạy trong try riêng, ghi kết quả ra biến, rồi mới yield ở ngoài.
    /// </summary>
    public async IAsyncEnumerable<object> StreamEventsAsync(SendMessageStreamCommand command,
        [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken ct = default)
    {
        // ĐO đường streaming — đường gần như mọi lượt chat thật đi qua (đợt 23). Hai con số khác nghĩa nhau:
        //   • "tới chữ đầu tiên" — khoảng người dùng nhìn màn hình trống (mốc 4 giây);
        //   • "trọn câu trả lời" — đúng định nghĩa NF-P-02 (mốc 8 giây).
        var dongHo = System.Diagnostics.Stopwatch.StartNew();
        var daGhiChuDau = false;

        // ── BƯỚC 1: chuẩn bị (embed, tìm đoạn, dựng prompt). Chưa gửi chữ nào nên lỗi ở đây vẫn báo sạch được.
        ChatStreamPreparation? prep = null;
        string? loiChuanBi = null;
        try
        {
            var r = await PrepareAsync(command, ct);
            if (!r.IsSuccess || r.Data == null) loiChuanBi = r.Message;
            else prep = r.Data;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogError(ex, "Chat stream: lỗi ở bước chuẩn bị");
            loiChuanBi = "Không chuẩn bị được ngữ cảnh trả lời";
        }
        if (prep == null)
        {
            yield return new { type = "error", message = loiChuanBi };
            yield break;
        }

        // Gửi nguồn TRƯỚC khi đẩy chữ — client hiện chip "Đoạn #n" ngay, không đợi hết câu trả lời.
        yield return new { type = "sources", chunks = prep.SourceChunks };

        // ── BƯỚC 2: đẩy nội dung.
        var answer = new System.Text.StringBuilder();
        if (!prep.RequiresAi)
        {
            // Không đủ ngữ cảnh ⇒ câu dự phòng, gửi một lần (cố tình KHÔNG gọi AI để mô hình không bịa ngoài tài liệu).
            answer.Append(prep.DirectAnswer);
            yield return new { type = "delta", text = prep.DirectAnswer };
        }
        else
        {
            var hong = false;
            await using (var dong = StreamAnswerAsync(prep, ct).GetAsyncEnumerator(ct))
            {
                while (true)
                {
                    string manh;
                    try
                    {
                        if (!await dong.MoveNextAsync()) break;
                        manh = dong.Current;
                    }
                    catch (OperationCanceledException)
                    {
                        // Người dùng đóng tab / rời trang — không phải lỗi, và cũng không còn ai để gửi.
                        yield break;
                    }
                    catch (Exception ex)
                    {
                        _logger.LogError(ex, "Chat stream: lỗi khi đang nhận dữ liệu từ AI");
                        hong = true;
                        break;
                    }
                    // 🔧 (đợt 63) Mẩu đầu toàn khoảng trắng thì bỏ: gửi đi là trình duyệt vẽ ra một bong bóng trống.
                    if (answer.Length == 0 && string.IsNullOrWhiteSpace(manh)) continue;
                    if (!daGhiChuDau)
                    {
                        daGhiChuDau = true;
                        PerfStats.Record("NF-P-02a ChatStream — tới chữ đầu tiên", (int)dongHo.ElapsedMilliseconds, 4000);
                    }
                    answer.Append(manh);
                    yield return new { type = "delta", text = manh };
                }
            }

            // 🔧 (2026-12-24, đợt 63) Mô hình chạy xong mà không viết chữ nào cũng là hỏng: bản cũ lưu một câu trả lời rỗng, đưa
            // vào bộ nhớ đệm và hiện bong bóng trống kèm nguồn. Báo lỗi trước chữ đầu tiên ⇒ client tự thử lại qua /chat/send.
            if (!hong && answer.Length == 0)
            {
                _logger.LogWarning("Chat stream: AI trả về rỗng");
                yield return new { type = "error", message = ThongBaoAi.KhongGoiDuoc("trả lời") };
                yield break;
            }
            if (hong)
            {
                // Ghi thẳng vào câu trả lời (cả bản đang hiện lẫn bản được lưu) để mở lại trang vẫn biết đây là câu cụt.
                if (answer.Length > 0)
                {
                    answer.Append(ChatRules.GhiChuBiNgat);
                    yield return new { type = "delta", text = ChatRules.GhiChuBiNgat };
                }
                yield return new { type = "error", message = "Mất kết nối tới AI khi đang trả lời" };
                // Hỏng mà chưa có chữ nào ⇒ không lưu gì, để client lùi về đường không streaming.
                if (answer.Length == 0) yield break;
            }
            // Hỏng khi ĐÃ có một phần chữ ⇒ vẫn lưu phần đó (đợt 25), nhưng đánh dấu dở dang để FinalizeAsync không
            // đưa nó vào bộ nhớ đệm ngữ nghĩa.
            prep.AnswerIncomplete = hong;
            // Chỉ ghi lượt CÓ gọi mô hình và chạy trọn: câu từ bộ nhớ đệm / câu dự phòng xong trong vài mili-giây,
            // trộn vào sẽ kéo trung vị xuống một con số không ai trải nghiệm.
            if (!hong) PerfStats.Record("NF-P-02 ChatStream — trọn câu trả lời", (int)dongHo.ElapsedMilliseconds, 8000);
        }

        // ── BƯỚC 3: lưu tin nhắn AI + activity log.
        // LƯU bằng CancellationToken.None (2026-09-03): mô hình đã sinh xong — tiền đã tiêu; người dùng đóng tab đúng
        // lúc này không được làm mất cặp hỏi–đáp. Huỷ request được dừng việc SINH nội dung, không được dừng việc GHI.
        object xong;
        try
        {
            var luu = await FinalizeAsync(command.UserId, prep, answer.ToString(), CancellationToken.None);
            xong = new
            {
                type = "done",
                id = luu.Data?.Id,
                createdAt = luu.Data?.CreatedAt,
                sourceChunks = prep.SourceChunks,
                saved = true,
                // Kết quả kiểm chứng bám nguồn gửi KÈM — thiếu nó thì bảng kết quả chỉ hiện sau khi tải lại trang.
                groundedness = luu.Data?.Groundedness is { } bn
                    ? new
                    {
                        percent = bn.GroundedPercent,
                        summary = bn.Summary,
                        claims = bn.Claims.Select(c => new
                        {
                            text = c.Text,
                            label = GroundednessAnalyzer.SupportLabel(c.Support),
                            css = GroundednessAnalyzer.SupportCssClass(c.Support)
                        })
                    }
                    : null,
                // Bảng "VÌ SAO AI TRẢ LỜI VẬY" (đợt 14): số liệu đã tính trong lượt truy hồi, gửi kèm cho khỏi vứt đi.
                explain = prep.Explain
            };
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Chat stream: lỗi khi lưu câu trả lời");
            // Chữ đã hiện đủ trên màn hình — chỉ cần báo để client biết lịch sử có thể chưa lưu.
            xong = new { type = "done", saved = false };
        }
        yield return xong;
    }
}
