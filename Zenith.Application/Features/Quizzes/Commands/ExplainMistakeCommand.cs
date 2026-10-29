using System.Text.Json;
using Zenith.Application.Common;
using Zenith.Application.Common.Interfaces;
using Zenith.Domain.Interfaces;

namespace Zenith.Application.Features.Quizzes.Commands;

/// <summary>
/// 🆕 (2026-09-13, đợt 12) "Vì sao mình sai?" — AI giảng lại đúng một câu người học làm sai.
///
/// ━━ VÌ SAO SINH LÚC ĐƯỢC HỎI, KHÔNG SINH SẴN LÚC NỘP BÀI ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
/// Một bài 30 câu sai 12 câu là 12 lượt gọi mô hình, ngay trên đường nộp bài — người học phải
/// chờ, và phần lớn lời giảng đó không ai đọc. Sinh khi bấm thì chỉ tốn đúng những câu người
/// học thật sự muốn hiểu, và độ trễ nằm ở chỗ họ đã chủ động chờ.
///
/// ━━ VÌ SAO KHÔNG LƯU LẠI ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
/// Lưu thì phải thêm cột/bảng và một migration, đổi lại tiết kiệm lượt gọi cho một hành vi
/// hiếm lặp (ít ai mở lại lời giảng của bài cũ). Nếu sau này số liệu cho thấy người ta đọc
/// lại nhiều, thêm bộ nhớ đệm là việc nhỏ — còn cột đã thêm thì không rút lại được.
/// </summary>
public class ExplainMistakeCommand
{
    public Guid AttemptId { get; set; }
    public Guid QuestionId { get; set; }
    public Guid UserId { get; set; }
}

public class ExplainMistakeCommandHandler
{
    private readonly IUnitOfWork _uow;
    private readonly IAiService _ai;
    public ExplainMistakeCommandHandler(IUnitOfWork uow, IAiService ai) { _uow = uow; _ai = ai; }

    public async Task<Result<string>> HandleAsync(ExplainMistakeCommand command, CancellationToken ct = default)
    {
        var attempt = await _uow.Quizzes.GetAttemptByIdAsync(command.AttemptId, ct);
        // Cùng một thông báo cho "không có" và "không phải của bạn" — không xác nhận Id có thật.
        if (attempt == null || attempt.UserId != command.UserId)
            return Result<string>.NotFound("Không tìm thấy bài làm này");

        var cau = attempt.Quiz.Questions.FirstOrDefault(q => q.Id == command.QuestionId);
        if (cau == null) return Result<string>.NotFound("Câu hỏi không thuộc bài làm này");

        // JSON méo (bản ghi cũ, ghi dở khi mất kết nối) không được làm hỏng tính năng: coi như
        // người học bỏ trống — cùng cách xử lý ở GetQuizAttemptQuery.
        Dictionary<Guid, string> daChon;
        try
        {
            daChon = string.IsNullOrWhiteSpace(attempt.AnswersJson)
                ? new Dictionary<Guid, string>()
                : JsonSerializer.Deserialize<Dictionary<Guid, string>>(attempt.AnswersJson) ?? new Dictionary<Guid, string>();
        }
        catch (JsonException) { daChon = new Dictionary<Guid, string>(); }

        daChon.TryGetValue(cau.Id, out var chon);

        // Câu ĐÚNG thì không giảng: người học không hỏi, và một lời giảng "vì sao bạn sai" cho
        // câu họ làm đúng là thứ vừa vô nghĩa vừa làm mất niềm tin vào cả tính năng.
        if (AnswerMatcher.IsCorrect(cau.Type, chon, cau.CorrectAnswer))
            return Result<string>.Failure("Câu này bạn làm đúng rồi — không cần giảng lại.");

        List<string> luaChon;
        try { luaChon = JsonSerializer.Deserialize<List<string>>(cau.OptionsJson) ?? new(); }
        catch (JsonException) { luaChon = new(); }

        // Trích tài liệu gốc nếu quiz sinh ra từ một tài liệu: lời giảng bám vào đúng chữ trong
        // giáo trình thì người học đối chiếu được, thay vì nhận một bài giảng chung chung.
        // 🔧 Chỉ nạp một NHÚM đoạn, không nạp cả tài liệu: GetWithChunksAsync kéo mọi đoạn của
        // một PDF (có thể hàng nghìn) về bộ nhớ chỉ để tìm một đoạn có chứa tên chủ đề — trên
        // một endpoint người dùng bấm liên tục thì đó là cách chắc chắn làm chậm cả máy chủ.
        string? trichDan = null;
        if (attempt.Quiz.DocumentId is Guid docId && !string.IsNullOrWhiteSpace(cau.Topic))
        {
            // 🔧 (2026-09-15) TRUYỀN chủ đề xuống làm điều kiện lọc, đừng lọc lại trong bộ nhớ.
            // Bỏ trống tham số này thì kho chỉ trả về 40 đoạn ĐẦU tài liệu rồi mình lọc tay — với
            // một giáo trình 200 đoạn mà chủ đề nằm ở đoạn 120 thì trích dẫn LUÔN LUÔN rỗng, lời
            // giảng mất chỗ bám vào sách mà không có dấu hiệu nào báo là đã hỏng.
            // Tham số thứ tư là BIỂU THỨC TOÀN VĂN của SQL Server, không phải chữ thô — phải đi
            // qua FullTextQuery.Build như GenerateTargetedPracticeCommand đang làm.
            var bieuThuc = Zenith.Application.Features.Chat.FullTextQuery.Build(
                Zenith.Application.Features.Practice.TargetedPractice.KeywordsFor(cau.Topic));
            var doan = await _uow.Documents.GetChunksForKeywordSearchAsync(attempt.UserId, docId, 5, bieuThuc, ct);

            // Không có chỉ mục toàn văn (hoặc chủ đề không xuất hiện) ⇒ quay về cách cũ: lấy một
            // nhúm đoạn rồi lọc trong bộ nhớ. Thà trích dẫn hơi lệch còn hơn không có trích dẫn.
            // bieuThuc == null nghĩa là chủ đề không rút được từ khoá nào ⇒ lời gọi trên ĐÃ là
            // đường không lọc, chỉ khác là chỉ lấy 5 đoạn. Phải tính nó là "chưa có gì", nếu không
            // ta lặng lẽ chỉ soi 5 đoạn đầu tài liệu thay vì 40 như chủ ý.
            if (bieuThuc == null || doan.Count == 0)
                doan = await _uow.Documents.GetChunksForKeywordSearchAsync(attempt.UserId, docId, 40, null, ct);
            trichDan = doan.FirstOrDefault(c => c.Content.Contains(cau.Topic, StringComparison.OrdinalIgnoreCase))?.Content
                       ?? doan.FirstOrDefault()?.Content;
        }

        var prompt = MistakeCoach.BuildPrompt(cau.Type, cau.Content, luaChon, cau.CorrectAnswer, chon, cau.Topic, trichDan);

        // Chỉ bọc ĐÚNG lời gọi mô hình. Bọc cả khối ghi nhật ký thì một lỗi cơ sở dữ liệu thật
        // cũng bị nuốt và báo thành "trợ lý đang bận" — sai chỗ, và không ai đi tìm đúng nguyên nhân.
        // OperationCanceledException để lọt ra ngoài: người dùng đóng tab không phải là lỗi cần báo.
        string raw;
        try
        {
            raw = await _ai.GenerateTextAsync(prompt, MistakeCoach.SystemPrompt, ct);
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception)
        {
            return Result<string>.Failure("Trợ lý đang bận. Hãy thử lại sau ít phút.");
        }

        var loiGiang = MistakeCoach.Sanitize(raw);
        if (loiGiang == null) return Result<string>.Failure("Chưa giảng được câu này — bạn thử lại sau ít phút nhé.");

        await _uow.ActivityLogs.LogAsync(command.UserId, $"ExplainMistake:{cau.Id}", null, ct);
        await _uow.SaveChangesAsync(ct);
        return Result<string>.Success(loiGiang);
    }
}
