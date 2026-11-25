using Zenith.Application.Common;
using Zenith.Application.Features.Quizzes.Queries;
using Zenith.Domain.Entities;
using Zenith.Domain.Enums;
using Zenith.Domain.Interfaces;

namespace Zenith.Application.Features.Quizzes;

/// <summary>Bài quiz dạng ĐỌC cho trang làm bài — chỉ các trường trang cần.</summary>
public sealed record TakeQuizInfo(Guid Id, bool IsMockExam, int? TimeLimitSeconds);

/// <summary>
/// Câu hỏi dạng ĐỌC cho trang làm bài. KHÔNG có CorrectAnswer / Explanation: trang làm bài trước đây nhận nguyên
/// entity Question, tức là đáp án đúng nằm sẵn trong Model — một dòng @Json.Serialize(Model.Question) viết sau là
/// lộ đáp án cho người đang làm bài. Kiểu này khiến chuyện đó không thể xảy ra.
/// </summary>
public sealed record TakeQuestionInfo(Guid Id, QuestionType Type, string Topic, string OptionsJson, string Content);

/// <summary>
/// Mọi thứ trang Làm bài (Quiz/Take.cshtml) cần. Tên thuộc tính giữ như TakeQuizViewModel cũ để view không đổi.
/// </summary>
public sealed class TakeQuizPage
{
    public TakeQuizInfo Quiz { get; init; } = null!;
    public TakeQuestionInfo Question { get; init; } = null!;

    /// <summary>Số thứ tự câu đang làm, bắt đầu từ 0.</summary>
    public int QuestionIndex { get; init; }
    /// <summary>Tổng số câu người học phải làm trong lượt này.</summary>
    public int TotalQuestions { get; init; }
    public bool IsAdaptive { get; init; }
    /// <summary>Bài thích ứng: các câu đã trả lời, gửi lại máy chủ ở bước Next. Bài thường: "{}".</summary>
    public string AnswersJson { get; init; } = "{}";
    public int DifficultyLevel { get; init; } = 2;
    public bool IsLastQuestion { get; init; }
    /// <summary>Năng lực ước lượng hiện tại (thang logit) — chỉ hiện khi UsesIrt.</summary>
    public double Ability { get; init; }
    /// <summary>Năng lực có được ĐO THẬT bằng IRT không (kho đã hiệu chuẩn), hay chỉ là bậc thang dự phòng.</summary>
    public bool UsesIrt { get; init; }
    /// <summary>Thời gian đã trôi kể từ mốc bắt đầu ghi ở máy chủ (đợt 23) — trình duyệt dựng đồng hồ từ đây.</summary>
    public long ElapsedMs { get; set; }
    public bool FreshStart { get; set; }
}

/// <summary>
/// 🆕 (2026-11-23, đợt 43) Luồng làm bài quiz — trước đây nằm trong QuizController (Take, Next, GanDongHoAsync,
/// BuildTakeModel, ParseAnswers). Dời xuống đây để luật chọn câu, chấm trung gian của bài thích ứng và mốc giờ ở máy
/// chủ nằm cùng tầng với SubmitQuizCommand — nơi dùng chính các luật đó để chấm điểm cuối.
/// </summary>
public class TakeQuizService
{
    public const string ChuaCoCauHoi = "Bài quiz chưa có câu hỏi nào";

    private readonly IUnitOfWork _uow;
    private readonly GetQuizDetailQueryHandler _detail;

    public TakeQuizService(IUnitOfWork uow, GetQuizDetailQueryHandler detail) { _uow = uow; _detail = detail; }

    /// <summary>
    /// Mở trang làm bài ở câu <paramref name="q"/> (bài thường) hoặc câu đầu (bài thích ứng).
    /// Chỉ số câu được KẸP vào khoảng hợp lệ — người dùng sửa ?q= trên URL không làm vỡ trang (2026-08-25).
    /// </summary>
    public async Task<Result<TakeQuizPage>> OpenAsync(Guid userId, Guid quizId, int q, CancellationToken ct = default)
    {
        var chiTiet = await _detail.HandleAsync(new GetQuizDetailQuery { QuizId = quizId, UserId = userId }, ct);
        if (!chiTiet.IsSuccess || chiTiet.Data == null) return Result<TakeQuizPage>.Failure(chiTiet.Message, chiTiet.StatusCode);
        var quiz = chiTiet.Data;
        var cauHoi = quiz.Questions.OrderBy(x => x.OrderIndex).ToList();
        if (cauHoi.Count == 0) return Result<TakeQuizPage>.Failure(ChuaCoCauHoi, 400);

        TakeQuizPage trang;
        if (quiz.IsAdaptive)
        {
            // Bài THÍCH ỨNG mở đầu bằng câu do AdaptiveQuizEngine chọn (độ khó gần mức trung bình nhất), qua CÙNG
            // PickNextSmart với các câu sau (đợt 6) — hai đường mã cho cùng một quyết định sẽ lệch nhau ở lần sửa tới.
            // Từ câu thứ hai đi qua NextAsync vì máy chủ cần biết các câu trước đúng hay sai.
            var (dau, nangLuc, dungIrt) = AdaptiveQuizEngine.PickNextSmart(cauHoi, Array.Empty<Guid>(), Array.Empty<AbilityEstimator.Response>());
            if (dau == null) return Result<TakeQuizPage>.Failure(ChuaCoCauHoi, 400);
            trang = DungTrangThichUng(quiz, dau, 0, "{}", nangLuc, dungIrt);
            await GanDongHoAsync(trang, quiz, userId, laCauDau: true, ct);
            return Result<TakeQuizPage>.Success(trang);
        }

        var i = Math.Clamp(q, 0, cauHoi.Count - 1);
        trang = new TakeQuizPage
        {
            Quiz = ThongTin(quiz),
            Question = ThongTin(cauHoi[i]),
            QuestionIndex = i,
            TotalQuestions = cauHoi.Count,
            IsAdaptive = false,
            DifficultyLevel = cauHoi[i].DifficultyLevel,
            IsLastQuestion = i >= cauHoi.Count - 1
        };
        await GanDongHoAsync(trang, quiz, userId, laCauDau: i == 0, ct);
        return Result<TakeQuizPage>.Success(trang);
    }

    /// <summary>
    /// Câu tiếp theo của bài THÍCH ỨNG (2026-09-01). Phải do MÁY CHỦ chấm: câu kế tiếp phụ thuộc các câu trước đúng
    /// hay sai, mà đáp án đúng chỉ có ở máy chủ — gửi xuống trình duyệt là đưa luôn đáp án cho người làm. Trạng thái
    /// "đã trả lời gì" đi theo request, không lưu DB (người học đóng tab giữa chừng thì mất lượt, như bài thường).
    /// </summary>
    /// <returns>Data = null: đã đủ câu (hoặc hết câu để hỏi) ⇒ controller quay về trang Take để nộp.</returns>
    public async Task<Result<TakeQuizPage?>> NextAsync(Guid userId, Guid quizId, string? answersJson, CancellationToken ct = default)
    {
        var chiTiet = await _detail.HandleAsync(new GetQuizDetailQuery { QuizId = quizId, UserId = userId }, ct);
        if (!chiTiet.IsSuccess || chiTiet.Data == null) return Result<TakeQuizPage?>.Failure(chiTiet.Message, chiTiet.StatusCode);
        var quiz = chiTiet.Data;
        var cauHoi = quiz.Questions.OrderBy(x => x.OrderIndex).ToList();
        if (cauHoi.Count == 0) return Result<TakeQuizPage?>.Failure(ChuaCoCauHoi, 400);

        var dapAn = DocDapAn(answersJson);
        // Chấm lại TOÀN BỘ các câu đã trả lời, theo đúng thứ tự đã làm, để suy ra mức tiếp theo. Chấm lại từ đầu mỗi
        // lần (thay vì mang theo một "điểm năng lực" đang chạy) khiến kết quả không phụ thuộc lịch sử request — giả
        // mạo một bước giữa chừng không làm lệch được trạng thái tích luỹ. Lịch sử mang ĐỘ KHÓ THANG LOGIT (đợt 6)
        // để không vứt đi độ phân giải mà ItemCalibrationJob đo được.
        var lichSu = new List<AbilityEstimator.Response>();
        var daTraLoi = new List<Guid>();
        foreach (var (maCau, chon) in dapAn)
        {
            var cau = cauHoi.FirstOrDefault(x => x.Id == maCau);
            if (cau == null) continue;   // id lạ (bị sửa tay) — bỏ qua, không nhận
            daTraLoi.Add(maCau);
            lichSu.Add(new AbilityEstimator.Response(AbilityEstimator.DifficultyOf(cau), AnswerMatcher.IsCorrect(cau.Type, chon, cau.CorrectAnswer)));
        }

        var doDai = quiz.AdaptiveLength > 0 ? Math.Min(quiz.AdaptiveLength, cauHoi.Count) : cauHoi.Count;
        if (lichSu.Count >= doDai) return Result<TakeQuizPage?>.Success(null);

        var (ke, nangLuc, dungIrt) = AdaptiveQuizEngine.PickNextSmart(cauHoi, daTraLoi, lichSu);
        if (ke == null) return Result<TakeQuizPage?>.Success(null);

        // Chỉ gửi lại các câu ĐÃ CHẤM (id hợp lệ) — không phản chiếu nguyên văn chuỗi trình duyệt gửi lên.
        var dapAnSach = System.Text.Json.JsonSerializer.Serialize(daTraLoi.ToDictionary(id => id.ToString(), id => dapAn[id]));
        var trang = DungTrangThichUng(quiz, ke, lichSu.Count, dapAnSach, nangLuc, dungIrt);
        await GanDongHoAsync(trang, quiz, userId, laCauDau: false, ct);
        return Result<TakeQuizPage?>.Success(trang);
    }

    private static TakeQuizInfo ThongTin(Quiz q) => new(q.Id, q.IsMockExam, q.TimeLimitSeconds);
    private static TakeQuestionInfo ThongTin(Question c) => new(c.Id, c.Type, c.Topic, c.OptionsJson, c.Content);

    private static TakeQuizPage DungTrangThichUng(Quiz quiz, Question cau, int daLam, string dapAnJson, double nangLuc, bool dungIrt)
    {
        var doDai = quiz.AdaptiveLength > 0 ? Math.Min(quiz.AdaptiveLength, quiz.Questions.Count) : quiz.Questions.Count;
        return new TakeQuizPage
        {
            Quiz = ThongTin(quiz),
            Question = ThongTin(cau),
            QuestionIndex = daLam,
            TotalQuestions = doDai,
            IsAdaptive = true,
            AnswersJson = dapAnJson,
            // Nhãn độ khó HIỂN THỊ suy từ độ khó đo được khi có, để không mâu thuẫn với con số năng lực bên cạnh.
            DifficultyLevel = ItemCalibration.ToDifficultyLevel(AbilityEstimator.DifficultyOf(cau)),
            IsLastQuestion = daLam >= doDai - 1,
            Ability = nangLuc,
            UsesIrt = dungIrt
        };
    }

    /// <summary>
    /// Đọc đáp án trình duyệt gửi ({"questionId": "lựa chọn"}). JSON hỏng hay khoá không phải Guid thì BỎ QUA chứ
    /// không ném — đây là dữ liệu trình duyệt tự do sửa, sửa bậy chỉ làm hỏng lượt làm của chính người đó.
    /// </summary>
    public static Dictionary<Guid, string> DocDapAn(string? json)
    {
        var dapAn = new Dictionary<Guid, string>();
        if (string.IsNullOrWhiteSpace(json)) return dapAn;
        try
        {
            var tho = System.Text.Json.JsonSerializer.Deserialize<Dictionary<string, string>>(json);
            if (tho == null) return dapAn;
            foreach (var (khoa, giaTri) in tho)
                if (Guid.TryParse(khoa, out var id)) dapAn[id] = giaTri ?? string.Empty;
        }
        catch (System.Text.Json.JsonException) { }
        return dapAn;
    }

    /// <summary>
    /// MỐC BẮT ĐẦU ở máy chủ (đợt 23): mở hoặc dùng tiếp, rồi gắn thời gian đã trôi để trình duyệt dựng đồng hồ.
    /// Quyết định "dùng tiếp hay bắt đầu mới" nằm ở ExamClock.OnOpen (hàm thuần, có test); ở đây chỉ đọc/ghi bảng.
    /// GHI DB trong một lượt GET là có chủ ý: mốc chỉ có nghĩa khi được ghi đúng lúc đề hiện ra; mở lại trang trong lúc
    /// lượt còn hạn thì dùng tiếp mốc cũ chứ không tạo dòng mới.
    /// </summary>
    private async Task GanDongHoAsync(TakeQuizPage trang, Quiz quiz, Guid userId, bool laCauDau, CancellationToken ct)
    {
        var bayGio = DateTime.UtcNow;
        var dangMo = (await _uow.QuizStarts.FindAsync(s => s.UserId == userId && s.QuizId == quiz.Id && s.ConsumedAt == null, ct))
            .OrderByDescending(s => s.StartedAt).ToList();
        var moiNhat = dangMo.FirstOrDefault();

        if (ExamClock.OnOpen(moiNhat?.StartedAt, bayGio, quiz.TimeLimitSeconds, laCauDau) == ExamClock.OpenAction.Resume && moiNhat != null)
        {
            trang.ElapsedMs = (long)Math.Max(0, (bayGio - moiNhat.StartedAt).TotalMilliseconds);
            trang.FreshStart = false;
            return;
        }

        // Bắt đầu lượt mới: đóng mọi mốc cũ còn mở (lượt bỏ dở đã hết hạn) — không đóng thì lần nộp sau có thể nhặt
        // nhầm một mốc cũ. FindAsync trả thực thể KHÔNG theo dõi ⇒ nạp lại bằng khoá để EF ghi được thay đổi.
        foreach (var cu in dangMo)
        {
            var theoDoi = await _uow.QuizStarts.GetByIdAsync(cu.Id, ct);
            if (theoDoi != null) theoDoi.ConsumedAt = bayGio;
        }
        await _uow.QuizStarts.AddAsync(new QuizStart { UserId = userId, QuizId = quiz.Id, StartedAt = bayGio }, ct);
        await _uow.SaveChangesAsync(ct);
        trang.ElapsedMs = 0;
        trang.FreshStart = true;
    }
}
