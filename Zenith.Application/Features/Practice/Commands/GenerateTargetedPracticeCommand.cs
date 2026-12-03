using System.Text.Json;
using Microsoft.Extensions.Logging;
using Zenith.Application.Common;
using Zenith.Application.Common.Interfaces;
using Zenith.Application.Features.Chat;
using Zenith.Application.Features.Quizzes;
using Zenith.Domain.Entities;
using Zenith.Domain.Interfaces;

namespace Zenith.Application.Features.Practice.Commands;

/// <summary>Sinh nội dung ôn tập nhắm đúng một chủ đề đang yếu.</summary>
public class GenerateTargetedPracticeCommand
{
    public Guid UserId { get; set; }

    /// <summary>Tên chủ đề, lấy nguyên văn từ kế hoạch ôn tập.</summary>
    public string Topic { get; set; } = string.Empty;

    /// <summary>Quiz ngắn hay bộ flashcard. Trang Phân tích quyết định dựa trên StudyActionKind.</summary>
    public bool AsFlashcards { get; set; }

    /// <summary>
    /// Tài liệu được đoán là nguồn của chủ đề. Null ⇒ tìm trên toàn bộ tài liệu của người dùng
    /// (chậm hơn một chút nhưng vẫn ra kết quả, không được phép từ chối phục vụ).
    /// </summary>
    public Guid? DocumentId { get; set; }

    /// <summary>
    /// 🆕 (2026-10-21, đợt 26) Số câu của quiz. Null ⇒ <see cref="TargetedPractice.QuestionCount"/> như
    /// cũ. Gia sư AI dùng bài KIỂM TRA NGẮN (5 câu) ngay sau một bài giảng — 8 câu là quá dài cho một
    /// bước kiểm tra giữa phiên. Kẹp trong [3, QuestionCount]: ít hơn 3 câu thì tỉ lệ đúng không nói
    /// lên được gì.
    /// </summary>
    public int? QuestionCount { get; set; }
}

/// <summary>Kết quả — đủ để controller biết điều hướng đi đâu.</summary>
public class TargetedPracticeResultDto
{
    public bool IsFlashcards { get; set; }
    public Guid? QuizId { get; set; }
    public int ItemCount { get; set; }
    public string Topic { get; set; } = string.Empty;

    /// <summary>Số đoạn tài liệu đã được chọn làm nguồn — hiện cho người học thấy để tin cậy.</summary>
    public int SourcePassages { get; set; }
}

/// <summary>
/// 🆕 (2026-09-02, đợt 3) MẮT XÍCH GIỮA của vòng lặp học tập.
///
/// Chuỗi đầy đủ sau đợt này:
///   ① WeaknessEngine đo  → "yếu chủ đề Giao thức TCP, 32%"
///   ② StudyPlanBuilder quyết định → "chưa có nền ⇒ đọc lại tài liệu / ôn thẻ"
///   ③ Handler NÀY sinh nội dung ĐÚNG chủ đề đó, mang ĐÚNG nhãn topic cũ
///   ④ Người học làm → WeaknessEngine đo lại CÙNG nhãn → biểu đồ xu hướng thấy đường đi lên
///
/// Bước ③ trước đây không tồn tại, nên bước ④ không bao giờ xảy ra: quiz mới sinh mang nhãn
/// chủ đề ngẫu nhiên, chủ đề yếu cũ đứng nguyên con số cũ mãi mãi.
///
/// ━━ CHỐNG SUY BIẾN (R-11) ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
/// Nhánh chọn đoạn bằng BM25 có thể không tìm được gì (chủ đề do mô hình đặt bằng từ không hề
/// xuất hiện trong tài liệu — ví dụ tài liệu viết "TCP/IP" còn chủ đề ghi "Giao thức mạng").
/// Khi đó KHÔNG báo lỗi mà lùi về dùng phần đầu tài liệu như cách sinh quiz cũ vẫn làm: kém
/// trúng đích hơn, nhưng người học vẫn có bài để ôn.
/// </summary>
public class GenerateTargetedPracticeCommandHandler
{
    private readonly IUnitOfWork _uow;
    private readonly IAiService _ai;
    private readonly ILogger<GenerateTargetedPracticeCommandHandler> _logger;

    public GenerateTargetedPracticeCommandHandler(
        IUnitOfWork uow, IAiService ai, ILogger<GenerateTargetedPracticeCommandHandler> logger)
    { _uow = uow; _ai = ai; _logger = logger; }

    public async Task<Result<TargetedPracticeResultDto>> HandleAsync(
        GenerateTargetedPracticeCommand command, CancellationToken ct = default)
    {
        var topic = TargetedPractice.NormalizeTopic(command.Topic);
        if (topic == "Chung" && string.IsNullOrWhiteSpace(command.Topic))
            return Result<TargetedPracticeResultDto>.ValidationError(new List<string> { "Thiếu tên chủ đề cần ôn." });

        // ── Kiểm quyền sở hữu tài liệu ────────────────────────────────────────────────────
        // Tham số DocumentId đi từ trình duyệt lên (nằm lộ thiên trong form của trang Phân
        // tích), nên phải kiểm chứ không được tin — cùng bài học với /chat/source ở đợt 2.
        Guid? documentId = command.DocumentId;
        if (documentId.HasValue)
        {
            var doc = await _uow.Documents.GetByIdAsync(documentId.Value, ct);
            if (doc == null || doc.UserId != command.UserId) documentId = null;
        }

        // ── ① Chọn đoạn tài liệu nói đúng về chủ đề ───────────────────────────────────────
        //
        // 🔧 (2026-09-04, đợt 6) Lọc trước bằng chỉ mục toàn văn, dùng CHÍNH bộ từ khoá mà
        // BM25 sẽ chấm ở dưới — hai bước phải nhìn cùng một tập từ.
        var tuKhoaChuDe = TargetedPractice.KeywordsFor(topic);

        var chunks = await _uow.Documents.GetChunksForKeywordSearchAsync(
            command.UserId, documentId, RagRetrievalService.MaxChunksForKeywordSearch,
            Zenith.Application.Features.Chat.FullTextQuery.Build(tuKhoaChuDe), ct);

        // ⚠️ PHẢI thử lại KHÔNG lọc khi rỗng. Ở đường chat, rỗng nghĩa là "không có gì liên
        // quan" và đó là câu trả lời đúng. Ở đây thì KHÁC: rỗng sẽ rơi vào thông báo bên dưới
        // — "Chưa có tài liệu nào đã xử lý xong" — một câu SAI SỰ THẬT khi người dùng có đầy
        // tài liệu, chỉ là không tài liệu nào nhắc tới đúng chủ đề đó. Thà lấy kho chung rồi
        // để BM25 chọn đoạn gần nhất còn hơn báo sai nguyên nhân.
        if (chunks.Count == 0)
            chunks = await _uow.Documents.GetChunksForKeywordSearchAsync(
                command.UserId, documentId, RagRetrievalService.MaxChunksForKeywordSearch, null, ct);

        if (chunks.Count == 0)
            return Result<TargetedPracticeResultDto>.Failure(
                "Chưa có tài liệu nào đã xử lý xong để tạo nội dung ôn tập. Hãy tải tài liệu lên trước nhé.");

        var corpus = chunks
            .Select(c => new Bm25Ranker.Passage(
                HybridSearch.BuildKey(c.DocumentId, c.ChunkIndex), c.Content, c.DocumentId, c.ChunkIndex))
            .ToList();

        var ranked = Bm25Ranker.Rank(corpus, tuKhoaChuDe, TargetedPractice.MaxPassages);

        List<string> passages;
        bool daNhamTrungDich;
        if (ranked.Count > 0)
        {
            passages = ranked.Select(r => r.Passage.Content).ToList();
            daNhamTrungDich = true;
        }
        else
        {
            // Suy biến an toàn — xem phần CHỐNG SUY BIẾN ở chú thích lớp.
            passages = chunks.OrderBy(c => c.ChunkIndex).Take(TargetedPractice.MaxPassages)
                             .Select(c => c.Content).ToList();
            daNhamTrungDich = false;
            _logger.LogWarning("Ôn nhắm chủ đề \"{Topic}\": BM25 không khớp đoạn nào, lùi về phần đầu tài liệu", topic);
        }

        var content = TargetedPractice.BuildFocusContent(passages);
        if (string.IsNullOrWhiteSpace(content))
            return Result<TargetedPracticeResultDto>.Failure("Không lấy được nội dung tài liệu để tạo bài ôn tập.");

        // Tài liệu để gắn cho quiz/flashcard: ưu tiên tài liệu của đoạn xếp hạng cao nhất, vì
        // đó mới thật sự là nguồn của chủ đề — có thể khác tài liệu được truyền vào khi người
        // dùng ôn trên toàn bộ kho.
        var docNguon = ranked.Count > 0 ? ranked[0].Passage.DocumentId : documentId;

        return command.AsFlashcards
            ? await TaoFlashcardAsync(command.UserId, topic, docNguon, content, passages.Count, daNhamTrungDich, ct)
            : await TaoQuizAsync(command.UserId, topic, docNguon, content, passages.Count, daNhamTrungDich,
                Math.Clamp(command.QuestionCount ?? TargetedPractice.QuestionCount, 3, TargetedPractice.QuestionCount), ct);
    }

    // ── ② Sinh quiz ngắn mang đúng nhãn chủ đề ────────────────────────────────────────────
    private async Task<Result<TargetedPracticeResultDto>> TaoQuizAsync(
        Guid userId, string topic, Guid? documentId, string content, int soDoan, bool trungDich, int soCau, CancellationToken ct)
    {
        string quizJson;
        using (PerfTimer.Start(_logger, "NF-P-03 QuizGeneration (nhắm chủ đề)", 15000))
        {
            // 🔧 (2026-09-03) Bọc try/catch vì SendChatCompletionAsync KHÔNG còn trả "[]"
            // khi thất bại — nó ném, để bên gọi phân biệt được "AI trả 0 kết quả" với
            // "API chết". Không bọc thì ngoại lệ đi thẳng lên controller thành 500.
            try
            {
                quizJson = await _ai.GenerateQuizJsonAsync(
                    content, soCau, "multiple_choice", "medium", focusTopic: topic, ct: ct);
            }
            catch (Exception ex)
            {
                _logger?.LogWarning(ex, "GenerateTargetedPracticeCommandHandler: lỗi dịch vụ ngoài/đọc dữ liệu");
                return Result<TargetedPracticeResultDto>.Failure(ThongBaoAi.KhongGoiDuoc("tạo bài luyện"));
            }
        }

        var questions = new List<Question>();
        try
        {
            var idx = 0;
            // 🔧 (2026-09-03) `using` — xem chú thích cùng loại ở GenerateQuizCommand.
            using var parsed = JsonDocument.Parse(quizJson);
            foreach (var item in parsed.RootElement.EnumerateArray())
            {
                var phuongAn = item.GetProperty("options").EnumerateArray().Select(o => o.GetString() ?? "").ToList();
                var dapAn = item.GetProperty("correctAnswer").GetString() ?? "";
                // 🆕 (2026-11-30, đợt 46) Nhãn hiểu nhầm của phương án sai — xem GenerateQuizCommand. Đọc trước khi xáo.
                var nhanHieuNham = Zenith.Application.Features.Analysis.DistractorNotes.FromAi(item, phuongAn, dapAn);
                // 🆕 (2026-12-02, đợt 47) Xáo vị trí phương án — cùng lý do với GenerateQuizCommand (đáp án luôn ở A).
                var xao = Zenith.Application.Features.Quizzes.OptionShuffler.Shuffle(phuongAn, dapAn, Random.Shared);
                phuongAn = xao.Options; dapAn = xao.CorrectAnswer;
                questions.Add(new Question
                {
                    Content       = item.GetProperty("content").GetString() ?? "",
                    OptionsJson   = JsonSerializer.Serialize(phuongAn),
                    CorrectAnswer = dapAn,
                    DistractorNotesJson = nhanHieuNham,
                    Explanation   = item.TryGetProperty("explanation", out var exp) ? exp.GetString() : null,

                    // ⭐ ÉP NHÃN CHỦ ĐỀ — không đọc trường topic mà mô hình trả về.
                    // Lời nhắc đã yêu cầu ghi nguyên văn, nhưng mô hình ngôn ngữ không phải là
                    // thứ để đặt cược một tính năng vào. Chỉ cần một câu lệch nhãn là câu đó
                    // rơi khỏi phép đo của chủ đề đang ôn. Ép ở đây thì chắc chắn 100%, và đây
                    // cũng là điểm khác biệt căn bản so với đường sinh quiz thông thường.
                    Topic         = topic,

                    OrderIndex    = idx++,
                    DifficultyLevel = item.TryGetProperty("difficulty", out var diff)
                        ? AdaptiveQuizEngine.ParseDifficulty(diff.GetString())
                        : AdaptiveQuizEngine.MediumLevel,
                    Type          = Zenith.Domain.Enums.QuestionType.MultipleChoice
                });
            }
        }
        catch (Exception ex)
        {
            _logger?.LogWarning(ex, "GenerateTargetedPracticeCommandHandler: lỗi dịch vụ ngoài/đọc dữ liệu");
            return Result<TargetedPracticeResultDto>.Failure(ThongBaoAi.KhongDocDuoc("câu hỏi"));
        }

        // Cùng bộ kiểm định với đường sinh quiz thường — đặc biệt quan trọng ở đây, vì bài ôn
        // tập sinh ra do người học ĐANG YẾU chủ đề: một câu có đáp án đúng không nằm trong lựa
        // chọn sẽ khiến họ sai tiếp và tưởng mình còn kém hơn nữa.
        var (hopLe, biLoai) = QuestionQualityValidator.Filter(questions);
        if (biLoai.Count > 0)
            _logger.LogWarning("Ôn nhắm chủ đề \"{Topic}\": loại {Loai}/{Tong} câu không đạt kiểm định",
                topic, questions.Count - hopLe.Count, questions.Count);

        if (hopLe.Count == 0)
            return Result<TargetedPracticeResultDto>.Failure(
                "AI chưa sinh được câu hỏi hợp lệ cho chủ đề này. Bạn thử lại giúp mình nhé.");

        // Đánh lại số thứ tự sau khi lọc — nếu để nguyên thì OrderIndex bị khuyết (0,1,3,4) và
        // bài thường chạy tuần tự theo OrderIndex sẽ hiển thị số câu nhảy cóc.
        for (var i = 0; i < hopLe.Count; i++) hopLe[i].OrderIndex = i;

        var quiz = new Quiz
        {
            UserId = userId,
            DocumentId = documentId,
            Title = TargetedPractice.QuizTitle(topic),
            TotalQuestions = hopLe.Count,
            IsActive = true,
            Questions = hopLe
        };

        await _uow.Quizzes.AddAsync(quiz, ct);
        await _uow.SaveChangesAsync(ct);
        await _uow.ActivityLogs.LogAsync(userId, "TargetedQuiz:" + quiz.Id,
            JsonSerializer.Serialize(new { topic, soDoan, trungDich }), ct);
        await _uow.SaveChangesAsync(ct);

        return Result<TargetedPracticeResultDto>.Success(new TargetedPracticeResultDto
        {
            IsFlashcards = false, QuizId = quiz.Id, ItemCount = hopLe.Count,
            Topic = topic, SourcePassages = soDoan
        }, $"Đã tạo {hopLe.Count} câu hỏi về \"{topic}\"");
    }

    // ── ② Sinh flashcard nhắm chủ đề ──────────────────────────────────────────────────────
    private async Task<Result<TargetedPracticeResultDto>> TaoFlashcardAsync(
        Guid userId, string topic, Guid? documentId, string content, int soDoan, bool trungDich, CancellationToken ct)
    {
        // 🔧 (2026-09-03) Xem chú thích cùng loại ở TaoQuizAsync.
        string json;
        try
        {
            json = await _ai.GenerateFlashcardsJsonAsync(
                content, TargetedPractice.FlashcardCount, focusTopic: topic, ct: ct);
        }
        catch (Exception ex)
        {
            _logger?.LogWarning(ex, "GenerateTargetedPracticeCommandHandler: lỗi dịch vụ ngoài/đọc dữ liệu");
            return Result<TargetedPracticeResultDto>.Failure(ThongBaoAi.KhongGoiDuoc("tạo thẻ"));
        }

        var cards = new List<Flashcard>();
        try
        {
            // 🔧 (2026-09-03) `using` — xem chú thích cùng loại ở GenerateQuizCommand.
            using var parsedCards = JsonDocument.Parse(json);
            foreach (var item in parsedCards.RootElement.EnumerateArray())
            {
                var front = item.GetProperty("front").GetString() ?? "";
                var back  = item.GetProperty("back").GetString() ?? "";
                if (string.IsNullOrWhiteSpace(front) || string.IsNullOrWhiteSpace(back)) continue;

                cards.Add(new Flashcard
                {
                    UserId = userId,
                    DocumentId = documentId,
                    Front = front,
                    Back = back,

                    // Đến hạn NGAY: thẻ vừa tạo cho một chủ đề đang yếu thì phải ôn hôm nay,
                    // không có lý do gì hoãn. Các trường FSRS để mặc định 0/New — FsrsScheduler
                    // sẽ khởi tạo độ bền và độ khó ở lần đánh giá đầu tiên.
                    NextReviewAt = DateTime.UtcNow,
                    Interval = 1, EaseFactor = 2.5, Repetitions = 0
                });
            }
        }
        catch (Exception ex)
        {
            _logger?.LogWarning(ex, "GenerateTargetedPracticeCommandHandler: lỗi dịch vụ ngoài/đọc dữ liệu");
            return Result<TargetedPracticeResultDto>.Failure(ThongBaoAi.KhongDocDuoc("thẻ"));
        }

        if (cards.Count == 0)
            return Result<TargetedPracticeResultDto>.Failure(
                "AI chưa sinh được flashcard cho chủ đề này. Bạn thử lại giúp mình nhé.");

        foreach (var card in cards) await _uow.Flashcards.AddAsync(card, ct);
        await _uow.SaveChangesAsync(ct);
        await _uow.ActivityLogs.LogAsync(userId, "TargetedFlashcards:" + topic,
            JsonSerializer.Serialize(new { topic, soThe = cards.Count, soDoan, trungDich }), ct);
        await _uow.SaveChangesAsync(ct);

        return Result<TargetedPracticeResultDto>.Success(new TargetedPracticeResultDto
        {
            IsFlashcards = true, ItemCount = cards.Count, Topic = topic, SourcePassages = soDoan
        }, $"Đã tạo {cards.Count} flashcard về \"{topic}\" — tất cả đều đến hạn ôn ngay hôm nay");
    }
}
