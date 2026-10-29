using Zenith.Application.Common;
using Zenith.Domain.Interfaces;

namespace Zenith.Application.Features.Export.Queries;

/// <summary>
/// 🆕 (2026-09-03, đợt 5) Kết quả xuất tệp: nội dung, tên tệp gợi ý và kiểu MIME.
///
/// Trả về CHUỖI chứ không phải Stream hay byte[]: cả hai định dạng của đợt này đều là văn bản
/// thuần và kích thước nhỏ (vài chục KB cho bộ thẻ lớn nhất). Dùng chuỗi thì handler test được
/// bằng cách so sánh nội dung, và controller chỉ còn một dòng.
/// </summary>
public class ExportFileDto
{
    public string Content { get; set; } = string.Empty;
    public string FileName { get; set; } = string.Empty;

    /// <summary>
    /// Luôn kèm charset=utf-8. Thiếu nó thì Excel và một số công cụ mở tệp bằng bảng mã hệ
    /// thống, và toàn bộ tiếng Việt có dấu biến thành ký tự rác — lỗi kinh điển khi xuất dữ
    /// liệu tiếng Việt.
    /// </summary>
    public string ContentType { get; set; } = "text/plain; charset=utf-8";
}

/// <summary>🆕 (2026-09-03, đợt 5) Xuất bộ thẻ sang định dạng Anki nhập được.</summary>
public class ExportFlashcardsQuery
{
    public Guid UserId { get; set; }

    /// <summary>Giới hạn theo tài liệu, hoặc null để xuất toàn bộ thẻ của người dùng.</summary>
    public Guid? DocumentId { get; set; }
}

public class ExportFlashcardsQueryHandler
{
    private readonly IUnitOfWork _uow;
    public ExportFlashcardsQueryHandler(IUnitOfWork uow) { _uow = uow; }

    public async Task<Result<ExportFileDto>> HandleAsync(
        ExportFlashcardsQuery query, CancellationToken ct = default)
    {
        string? tenTaiLieu = null;
        if (query.DocumentId.HasValue)
        {
            var doc = await _uow.Documents.GetByIdAsync(query.DocumentId.Value, ct);

            // Kiểm quyền sở hữu: không có bước này thì đổi DocumentId trong URL là lọc được
            // thẻ theo tài liệu của người khác — rò rỉ ít nhất là tiêu đề tài liệu đó.
            if (doc == null || !await Zenith.Application.Features.Courses.CourseRules.CanReadDocumentAsync(_uow, doc, query.UserId, ct))
                return Result<ExportFileDto>.NotFound("Không tìm thấy tài liệu");

            tenTaiLieu = doc.Title;
        }

        // ⚠️ ct truyền theo TÊN. Chữ ký là GetByUserIdAsync(userId, documentId, ct) — gọi theo
        // vị trí kiểu (userId, ct) sẽ khiến CancellationToken rơi vào chỗ documentId. Ở đây
        // trình biên dịch bắt được vì kiểu khác nhau, nhưng dự án đã có tiền lệ đúng kiểu này
        // ở GenerateQuizJsonAsync nên giữ thói quen đặt tên cho mọi lời gọi có tham số tuỳ chọn.
        var cards = await _uow.Flashcards.GetByUserIdAsync(query.UserId, query.DocumentId, ct: ct);

        if (cards.Count == 0)
            return Result<ExportFileDto>.Failure("Chưa có thẻ nào để xuất");

        var xuat = cards
            .Select(c => new ExportFormatter.ExportCard(
                Front: c.Front,
                Back:  c.Back,
                // Thẻ tag của Anki KHÔNG được chứa khoảng trắng — Anki tách tag theo dấu cách,
                // nên "Mạng máy tính" sẽ thành ba tag rời rạc. Dùng một tag cố định là an toàn
                // và vẫn đủ để người dùng lọc ra bộ thẻ vừa nhập.
                Tag: "Zenith"))
            .ToList();

        return Result<ExportFileDto>.Success(new ExportFileDto
        {
            Content     = ExportFormatter.ToAnkiTsv(xuat),
            FileName    = ExportFormatter.SuggestAnkiFileName(tenTaiLieu, VietnamTime.Now),
            ContentType = "text/plain; charset=utf-8"
        }, $"Đã xuất {xuat.Count} thẻ");
    }
}

/// <summary>🆕 (2026-09-03, đợt 5) Xuất một bài quiz thành đề Markdown để in hoặc chép sang Word.</summary>
public class ExportQuizQuery
{
    public Guid UserId { get; set; }
    public Guid QuizId { get; set; }
}

public class ExportQuizQueryHandler
{
    private readonly IUnitOfWork _uow;
    public ExportQuizQueryHandler(IUnitOfWork uow) { _uow = uow; }

    public async Task<Result<ExportFileDto>> HandleAsync(
        ExportQuizQuery query, CancellationToken ct = default)
    {
        var quiz = await _uow.Quizzes.GetWithQuestionsAsync(query.QuizId, ct);
        if (quiz == null || !await Zenith.Application.Features.Courses.CourseRules.CanReadQuizAsync(_uow, quiz, query.UserId, ct))
            return Result<ExportFileDto>.NotFound("Không tìm thấy bài quiz");

        // 🔧 (2026-09-03) ĐỀ THI THỬ chỉ được xuất SAU KHI đã làm ít nhất một lần.
        //
        // Tệp xuất ra có kèm đáp án và giải thích ở cuối (đúng thiết kế — đề in ra để tự ôn).
        // Nhưng với đề thi thử thì tải về trước khi làm là tự vô hiệu hoá toàn bộ mục đích của
        // nó: điểm số đo được từ một đề đã xem đáp án không nói lên điều gì.
        //
        // Tệ hơn, và đây mới là lý do bắt buộc phải chặn: lượt làm bài đó vẫn đi vào
        // ItemCalibrationJob. Một người xem đáp án trước rồi làm đúng hết sẽ kéo độ khó hiệu
        // chuẩn của những câu GỐC xuống — làm hỏng dữ liệu của chính mình ở mọi bài sau.
        //
        // Không chặn với quiz thường: quiz ôn tập vốn để học, xem đáp án lúc nào cũng được.
        if (quiz.IsMockExam)
        {
            var daLam = await _uow.Quizzes.GetAttemptsAsync(query.UserId, quiz.Id, ct);
            if (daLam.Count == 0)
                return Result<ExportFileDto>.Failure(
                    "Hãy làm xong đề thi thử này trước đã — tệp xuất ra có kèm đáp án, " +
                    "xem trước thì điểm thi thử không còn ý nghĩa.");
        }

        var cauHoi = quiz.Questions
            .OrderBy(q => q.OrderIndex)
            .Select(q => new ExportFormatter.ExportQuestion(
                Content:       q.Content,
                Options:       DocLuaChon(q.OptionsJson),
                CorrectAnswer: q.CorrectAnswer,
                Explanation:   q.Explanation,
                Topic:         q.Topic,
                Type:          q.Type))
            .ToList();

        var now = VietnamTime.Now;
        return Result<ExportFileDto>.Success(new ExportFileDto
        {
            Content     = ExportFormatter.ToQuizMarkdown(quiz.Title, cauHoi, now),
            FileName    = ExportFormatter.SuggestQuizFileName(quiz.Title, now),
            ContentType = "text/markdown; charset=utf-8"
        }, $"Đã xuất đề {cauHoi.Count} câu");
    }

    /// <summary>
    /// Đọc danh sách lựa chọn, KHÔNG BAO GIỜ ném.
    ///
    /// Câu điền khuyết có OptionsJson = "[]", và dữ liệu cũ có thể có JSON hỏng. Xuất tệp là
    /// tính năng phụ trợ — nó không được phép làm hỏng cả thao tác chỉ vì một câu có dữ liệu lạ.
    /// </summary>
    private static IReadOnlyList<string> DocLuaChon(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return Array.Empty<string>();
        try
        {
            return System.Text.Json.JsonSerializer.Deserialize<List<string>>(json)
                   ?? (IReadOnlyList<string>)Array.Empty<string>();
        }
        catch (System.Text.Json.JsonException) { return Array.Empty<string>(); }
    }
}
