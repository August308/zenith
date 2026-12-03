using System.Text.Json;
using Microsoft.Extensions.Logging;
using Zenith.Application.Common;
using Zenith.Application.Common.DTOs.Quiz;
using Zenith.Application.Common.Interfaces;
using Zenith.Domain.Entities;
using Zenith.Domain.Interfaces;

namespace Zenith.Application.Features.Quizzes.Commands;

public class GenerateQuizCommand { public Guid UserId { get; set; } public GenerateQuizDto Dto { get; set; } = null!; }

public class GenerateQuizCommandHandler
{
    private readonly IUnitOfWork     _uow;
    private readonly IAiService      _ai;
    private readonly IStorageService _storage;
    private readonly IDocumentTextExtractor _extractor;
    private readonly ILogger<GenerateQuizCommandHandler> _logger;

    public GenerateQuizCommandHandler(IUnitOfWork uow, IAiService ai, IStorageService storage, IDocumentTextExtractor extractor, ILogger<GenerateQuizCommandHandler> logger)
    { _uow = uow; _ai = ai; _storage = storage; _extractor = extractor; _logger = logger; }

    public async Task<Result<QuizDto>> HandleAsync(GenerateQuizCommand command, CancellationToken ct = default)
    {
        var dto = command.Dto;
        var doc = await _uow.Documents.GetWithChunksAsync(dto.DocumentId, ct);
        if (doc == null || doc.UserId != command.UserId) return Result<QuizDto>.NotFound("Không tìm thấy tài liệu");

        // 🔧 (2026-08-25) Trước đây StreamReader đọc THẲNG byte nhị phân của file PDF/DOCX gốc
        // → ra text rác, Gemini gần như luôn nhận content vô nghĩa. Giờ ưu tiên dùng lại
        // DocumentChunk đã index sẵn (text sạch, đã qua PdfPig/OpenXml trong DocumentProcessingJob)
        // — không tốn thêm 1 lượt download+extract. Chỉ khi chưa có chunk nào (doc vừa upload,
        // job chưa chạy xong) mới tự extract lại như phương án dự phòng.
        string content;
        if (doc.Chunks.Any())
        {
            // 🔧 (2026-09-18) LẤY MẪU RẢI ĐỀU thay vì nối tất cả rồi để tầng AI cắt 6000 ký tự
            // đầu — xem DocumentSampler: cách cũ khiến bài sinh ra chỉ hỏi về hai trang đầu.
            content = Zenith.Application.Features.Documents.DocumentSampler.Sample(
                doc.Chunks.OrderBy(c => c.ChunkIndex).Select(c => c.Content).ToList());
        }
        else
        {
            try
            {
                using var stream = await _storage.DownloadAsync(doc.FilePath, ct);
                content = await _extractor.ExtractTextAsync(stream, doc.FileType, ct);
                if (content.Length < 50) content = doc.Summary ?? doc.Title;
            }
            catch { content = doc.Summary ?? doc.Title; }
        }

        // 🆕 (2026-09-01) Chế độ thích ứng cần KHO câu hỏi lớn hơn số câu phải làm — nếu kho
        // đúng bằng độ dài bài thì cuối cùng ai cũng làm hết mọi câu và "thích ứng" chỉ còn là
        // đổi thứ tự. Xem giải thích đầy đủ trong AdaptiveQuizEngine.
        var isAdaptive = string.Equals(dto.Difficulty, "adaptive", StringComparison.OrdinalIgnoreCase);

        // 🔧 (2026-10-07, đợt 23) KẸP số câu ở máy chủ — xem GenerationLimits. Từ đây trở xuống
        // chỉ dùng soCau, không đọc dto.QuestionCount nữa.
        var soCau = GenerationLimits.ClampQuizQuestions(dto.QuestionCount);
        var requestedCount = isAdaptive
            ? AdaptiveQuizEngine.PoolSizeFor(soCau)
            : soCau;

        // 🆕 (2026-08-29) NF-P-03 — SRS đặt mốc 15 giây cho 10 câu hỏi
        string quizJson;
        using (PerfTimer.Start(_logger, "NF-P-03 QuizGeneration", 15000))
        {
            // 🔧 (2026-09-02, đợt 3) Gọi bằng THAM SỐ CÓ TÊN cho ct. Chữ ký vừa thêm
            // focusTopic vào trước ct, nên lời gọi theo vị trí cũ sẽ lặng lẽ truyền
            // CancellationToken vào chỗ focusTopic — trình biên dịch bắt được, nhưng đặt tên
            // rõ ràng ở đây để lần thêm tham số sau không tái diễn.
            // 🔧 (2026-09-03) Bọc try/catch vì SendChatCompletionAsync KHÔNG còn trả "[]"
            // khi thất bại — nó ném, để bên gọi phân biệt được "AI trả 0 kết quả" với
            // "API chết". Không bọc thì ngoại lệ đi thẳng lên controller thành 500.
            try
            {
                quizJson = await _ai.GenerateQuizJsonAsync(content, requestedCount, dto.QuestionType, dto.Difficulty, ct: ct);
            }
            catch (Exception ex)
            {
                _logger?.LogWarning(ex, "GenerateQuizCommandHandler: lỗi dịch vụ ngoài/đọc dữ liệu");
                return Result<QuizDto>.Failure(ThongBaoAi.KhongGoiDuoc("tạo quiz"));
            }
        }

        var questions = new List<Question>();
        try
        {
            int idx = 0;
            // 🔧 (2026-09-03) `using`: JsonDocument mượn bộ đệm từ ArrayPool, không dispose thì
            // bộ đệm không bao giờ được trả lại — rác tích luỹ trên đường sinh quiz.
            using var parsed = JsonDocument.Parse(quizJson);
            foreach (var item in parsed.RootElement.EnumerateArray())
            {
                var phuongAn = item.GetProperty("options").EnumerateArray().Select(o => o.GetString() ?? "").ToList();
                var dapAn = item.GetProperty("correctAnswer").GetString() ?? "";
                // 🆕 (2026-11-30, đợt 46) Nhãn hiểu nhầm của từng phương án sai (nếu mô hình gửi) — xem DistractorNotes.
                // Thiếu/hỏng ⇒ null, câu vẫn dùng được như cũ; chẩn đoán lùi về so khớp văn bản phương án.
                // Đọc TRƯỚC khi xáo: mảng misconceptions của mô hình đi theo đúng thứ tự phương án nó gửi.
                var nhanHieuNham = Zenith.Application.Features.Analysis.DistractorNotes.FromAi(item, phuongAn, dapAn);
                // 🆕 (2026-12-02, đợt 47) Xáo vị trí phương án — mô hình đặt đáp án đúng ở A gần như mọi câu
                // (đo trên web thật: 10/10 câu). Chỉ trắc nghiệm 4 lựa chọn; Đúng/Sai giữ thứ tự quen thuộc. Xem OptionShuffler.
                if (AnswerMatcher.ParseType(dto.QuestionType) == Zenith.Domain.Enums.QuestionType.MultipleChoice)
                {
                    var xao = OptionShuffler.Shuffle(phuongAn, dapAn, Random.Shared);
                    phuongAn = xao.Options; dapAn = xao.CorrectAnswer;
                }
                questions.Add(new Question
                {
                    Content       = item.GetProperty("content").GetString() ?? "",
                    OptionsJson   = JsonSerializer.Serialize(phuongAn),
                    CorrectAnswer = dapAn,
                    DistractorNotesJson = nhanHieuNham,
                    Explanation   = item.TryGetProperty("explanation", out var exp) ? exp.GetString() : null,
                    // 🔧 (2026-10-21, đợt 25) Chủ đề do AI ghi đi qua ChuanHoaChuDe: cột Questions.Topic
                    // chỉ chứa 64 ký tự. Lời dặn "tối đa 3 từ" không phải lúc nào mô hình cũng nghe —
                    // một chủ đề dài là cả bài quiz lưu hỏng, công sinh câu hỏi đổ sông đổ bể.
                    Topic         = ChuanHoaChuDe(item.TryGetProperty("topic", out var top) ? top.GetString() : null),
                    OrderIndex    = idx++,

                    // 🆕 (2026-09-01) Mức khó của TỪNG câu. Mô hình được yêu cầu ghi trường này
                    // nhưng không phải lúc nào cũng tuân thủ — thiếu thì rơi về mức đã chọn cho
                    // cả bài (adaptive ⇒ trung bình), chứ không bỏ câu hỏi đi.
                    DifficultyLevel = item.TryGetProperty("difficulty", out var diff)
                        ? AdaptiveQuizEngine.ParseDifficulty(diff.GetString())
                        : AdaptiveQuizEngine.ParseDifficulty(isAdaptive ? "trung binh" : dto.Difficulty),
                    // 🔧 (2026-08-25) FIX: trước đây ép cứng MultipleChoice bất kể lựa chọn "Đúng/Sai"
                    // trên UI Quiz/Create — nút radio "Đúng / Sai" chỉ đổi giao diện chứ không có
                    // tác dụng gì thật.
                    // 🔧 (2026-09-02, đợt 4) Chuyển sang AnswerMatcher.ParseType để thêm dạng
                    // ĐIỀN KHUYẾT mà không phải nối thêm một tầng ternary nữa — và để việc thêm
                    // dạng câu hỏi sau này chỉ phải sửa đúng một chỗ.
                    Type          = AnswerMatcher.ParseType(dto.QuestionType)
                });
            }
        }
        catch (Exception ex)
        {
            // 🔧 (2026-10-04, đợt 22) Ghi ngoại lệ vào NHẬT KÝ, không dán nó lên màn hình.
            // Bản cũ trả "Loi parse: " + ex.Message — người học thấy một dòng tiếng Anh kiểu
            // "'<' is an invalid start of a value. LineNumber: 0…" không dấu, không biết phải làm
            // gì; còn người phát triển thì KHÔNG có gì trong log để lần. Sai cả hai phía.
            _logger.LogWarning(ex, "GenerateQuiz: không đọc được JSON câu hỏi do AI trả về");
            return Result<QuizDto>.Failure("AI trả về dữ liệu không đọc được. Bạn bấm tạo lại một lần nữa nhé.");
        }
        if (!questions.Any()) return Result<QuizDto>.Failure("AI không tạo được câu hỏi nào từ tài liệu này. Bạn thử lại hoặc chọn tài liệu khác.");

        // 🆕 (2026-09-01, đợt 2) KIỂM ĐỊNH trước khi lưu.
        //
        // Trước đây bất cứ thứ gì mô hình trả về đều được lưu thẳng. Lỗi hay gặp nhất — và đã
        // lọt vào DB thật — là ĐÁP ÁN ĐÚNG KHÔNG NẰM TRONG DANH SÁCH LỰA CHỌN: người học chọn
        // gì cũng sai, bị trừ điểm oan, và WeaknessEngine kết luận nhầm rằng họ yếu chủ đề đó.
        // Toàn bộ kiểm bằng luật thuần, không tốn thêm lời gọi AI nào. Xem QuestionQualityValidator.
        var soCauTruocLoc = questions.Count;
        var (hopLe, biLoai) = QuestionQualityValidator.Filter(questions);

        if (biLoai.Count > 0)
        {
            var chiTiet = string.Join(", ", biLoai.Select(kv => $"{QuestionQualityValidator.Describe(kv.Key)}: {kv.Value}"));
            _logger.LogWarning("Kiểm định câu hỏi: loại {Loai}/{Tong} câu — {ChiTiet}",
                soCauTruocLoc - hopLe.Count, soCauTruocLoc, chiTiet);
        }

        // Loại sạch thì báo lỗi rõ ràng thay vì tạo một bài quiz rỗng — người dùng thử lại
        // được, và lần sinh sau mô hình thường cho kết quả khác.
        if (hopLe.Count == 0)
            return Result<QuizDto>.Failure("AI sinh ra câu hỏi không hợp lệ (đáp án đúng không khớp lựa chọn). Bạn thử sinh lại giúp mình nhé.");

        questions = hopLe;

        var quiz = new Quiz
        {
            UserId = command.UserId,
            DocumentId = dto.DocumentId,
            // 🔧 (2026-10-21, đợt 25) Tên trống ⇒ dùng tên tài liệu; quá 256 ký tự ⇒ cắt (giới hạn cột
            // Quizzes.Title). Bản cũ lưu nguyên dto.Title: tên quá dài làm hỏng lượt lưu SAU KHI đã
            // tốn một lượt gọi AI; tên trống thì danh sách quiz có một dòng không chữ, không bấm vào được.
            Title = ChuanHoaTenQuiz(dto.Title, doc.Title),
            TotalQuestions = questions.Count,
            IsActive = true,
            Questions = questions,

            // 🆕 (2026-09-01) Bài thích ứng: kho là questions.Count, nhưng người học chỉ phải
            // làm soCau câu — kẹp lại phòng khi mô hình sinh thiếu so với yêu cầu.
            IsAdaptive = isAdaptive,
            AdaptiveLength = isAdaptive ? Math.Min(soCau, questions.Count) : 0
        };
        await _uow.Quizzes.AddAsync(quiz, ct);
        await _uow.SaveChangesAsync(ct);
        await _uow.ActivityLogs.LogAsync(command.UserId, "GenerateQuiz:" + quiz.Id, null, ct);
        await _uow.SaveChangesAsync(ct);

        var message = isAdaptive
            ? $"Đã tạo bài thích ứng: kho {questions.Count} câu, mỗi lượt làm {quiz.AdaptiveLength} câu"
            : "Đã tạo " + questions.Count + " câu hỏi";

        return Result<QuizDto>.Success(new QuizDto { Id = quiz.Id, Title = quiz.Title, TotalQuestions = quiz.TotalQuestions, CreatedAt = quiz.CreatedAt }, message);
    }

    /// <summary>Giới hạn cột Questions.Topic (QuestionConfiguration: HasMaxLength(64)).</summary>
    public const int MaxTopicLength = 64;

    /// <summary>Giới hạn cột Quizzes.Title (QuizConfiguration: HasMaxLength(256)).</summary>
    public const int MaxTitleLength = 256;

    /// <summary>
    /// 🆕 (2026-10-21, đợt 25) Chuẩn hoá chủ đề AI ghi cho một câu hỏi: bỏ khoảng trắng thừa,
    /// rỗng thì về "General" (giữ đúng giá trị mặc định cũ để báo cáo điểm yếu không đổi cách gom),
    /// dài quá thì cắt cho vừa cột.
    /// </summary>
    public static string ChuanHoaChuDe(string? chuDe)
    {
        var s = string.Join(' ', (chuDe ?? string.Empty).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        if (s.Length == 0) return "General";
        return s.Length <= MaxTopicLength ? s : s[..MaxTopicLength].TrimEnd();
    }

    /// <summary>
    /// 🆕 (2026-10-21, đợt 25) Chuẩn hoá tên bài quiz: tên người dùng gõ, trống thì lấy tên tài
    /// liệu, vẫn trống thì "Quiz"; cuối cùng cắt cho vừa cột.
    /// </summary>
    public static string ChuanHoaTenQuiz(string? tenNhap, string? tenTaiLieu)
    {
        var ten = (tenNhap ?? string.Empty).Trim();
        if (ten.Length == 0) ten = (tenTaiLieu ?? string.Empty).Trim();
        if (ten.Length == 0) ten = "Quiz";
        return ten.Length <= MaxTitleLength ? ten : ten[..MaxTitleLength].TrimEnd();
    }
}
