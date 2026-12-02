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
    // 🔧 (2026-11-25, đợt 45) Bỏ AnswersJson: các câu đã trả lời của bài thích ứng nay nằm ở máy chủ (QuizStart) chứ
    // không đi vòng qua trình duyệt nữa — xem AdaptiveProgress. Trang không còn gì để gửi lại ngoài đáp án câu hiện tại.
    public int DifficultyLevel { get; init; } = 2;
    public bool IsLastQuestion { get; init; }
    /// <summary>Năng lực ước lượng hiện tại (thang logit) — chỉ hiện khi UsesIrt.</summary>
    public double Ability { get; init; }
    /// <summary>Năng lực có được ĐO THẬT bằng IRT không (kho đã hiệu chuẩn), hay chỉ là bậc thang dự phòng.</summary>
    public bool UsesIrt { get; init; }
    /// <summary>Thời gian đã trôi kể từ mốc bắt đầu ghi ở máy chủ (đợt 23) — trình duyệt dựng đồng hồ từ đây.</summary>
    public long ElapsedMs { get; set; }
    public bool FreshStart { get; set; }

    /// <summary>
    /// 🆕 (2026-11-25, đợt 45) Dòng báo ngắn cho người học, ví dụ khi đáp án gửi lên bị bỏ qua vì câu đó đã chốt (bấm
    /// Lùi rồi chọn lại). Không nói gì về đúng/sai — chỉ nói rằng đáp án mới không được nhận.
    /// </summary>
    public string? Notice { get; init; }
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
            // 🔧 (2026-11-25, đợt 45) Bài THÍCH ỨNG đọc tiến trình từ mốc bắt đầu ở máy chủ. Mở lại trang khi lượt còn hạn
            // thì làm TIẾP đúng câu đang chờ (bản cũ quay về câu đầu và mất mọi câu đã làm, vì tiến trình nằm ở ô ẩn của
            // trang cũ). Lượt mới thì chọn câu đầu qua CÙNG PickNextSmart với các câu sau (đợt 6).
            var (moc, daTroi, laMoi) = await MoMocAsync(quiz, userId, laCauDau: true, theoDoi: true, ct);
            var tienTrinh = AdaptiveProgress.Read(moc.AdaptiveAnswersJson);
            var trangTT = await DungTrangTienTrinhAsync(quiz, cauHoi, moc, tienTrinh, thongBao: null, ct);
            if (trangTT == null) return Result<TakeQuizPage>.Failure(ChuaCoCauHoi, 400);
            trangTT.ElapsedMs = daTroi;
            trangTT.FreshStart = laMoi;
            return Result<TakeQuizPage>.Success(trangTT);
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
        var (_, troi, moi) = await MoMocAsync(quiz, userId, laCauDau: i == 0, theoDoi: false, ct);
        trang.ElapsedMs = troi;
        trang.FreshStart = moi;
        return Result<TakeQuizPage>.Success(trang);
    }

    /// <summary>
    /// Câu tiếp theo của bài THÍCH ỨNG (2026-09-01). Phải do MÁY CHỦ chấm: câu kế tiếp phụ thuộc các câu trước đúng
    /// hay sai, mà đáp án đúng chỉ có ở máy chủ — gửi xuống trình duyệt là đưa luôn đáp án cho người làm.
    ///
    /// 🔧 (2026-11-25, đợt 45) Nhận đáp án của ĐÚNG MỘT câu — câu máy chủ đang phục vụ — và chốt nó vào QuizStart. Bản
    /// cũ nhận lại toàn bộ danh sách đáp án từ trình duyệt ở mỗi bước, nên người làm bài sửa được câu cũ rồi nhìn năng
    /// lực ước lượng đổi theo để dò đáp án đúng. Luật nhận/bỏ nằm ở AdaptiveProgress (hàm thuần, có test).
    /// </summary>
    /// <returns>Data = null: không có lượt nào đang mở (hết hạn / đã nộp) ⇒ controller quay về trang Take.</returns>
    public async Task<Result<TakeQuizPage?>> NextAsync(
        Guid userId, Guid quizId, Guid questionId, string? answer, CancellationToken ct = default)
    {
        var chiTiet = await _detail.HandleAsync(new GetQuizDetailQuery { QuizId = quizId, UserId = userId }, ct);
        if (!chiTiet.IsSuccess || chiTiet.Data == null) return Result<TakeQuizPage?>.Failure(chiTiet.Message, chiTiet.StatusCode);
        var quiz = chiTiet.Data;
        if (!quiz.IsAdaptive) return Result<TakeQuizPage?>.Success(null);   // bài thường không đi qua bước này
        var cauHoi = quiz.Questions.OrderBy(x => x.OrderIndex).ToList();
        if (cauHoi.Count == 0) return Result<TakeQuizPage?>.Failure(ChuaCoCauHoi, 400);

        var moc = await MocDangMoAsync(userId, quizId, ct);
        if (moc == null) return Result<TakeQuizPage?>.Success(null);

        var tienTrinh = AdaptiveProgress.Read(moc.AdaptiveAnswersJson);
        string? thongBao = null;
        if (AdaptiveProgress.TryAccept(tienTrinh, moc.ServedQuestionId, questionId, answer))
        {
            moc.AdaptiveAnswersJson = AdaptiveProgress.Write(tienTrinh);
            // Chọn câu kế tiếp và ghi luôn làm "câu đang phục vụ" trong CÙNG lượt lưu với đáp án vừa chốt.
            var ke = ChonCau(quiz, cauHoi, tienTrinh);
            moc.ServedQuestionId = ke.Cau?.Id;

            // ServedQuestionId là concurrency token: request "Câu tiếp" khác cho cùng câu này vừa lưu trước thì lần lưu
            // này hỏng ⇒ KHÔNG trả trang dựng từ đáp án của request này (đó chính là cách dò hai đáp án song song), mà
            // đọc lại và trả câu đang phục vụ theo bản đã thắng.
            if (!await _uow.TrySaveChangesAsync(ct))
            {
                _uow.ClearTracking();
                moc = await MocDangMoAsync(userId, quizId, ct);
                if (moc == null) return Result<TakeQuizPage?>.Success(null);
                tienTrinh = AdaptiveProgress.Read(moc.AdaptiveAnswersJson);
                thongBao = DapAnKhongDuocNhan;
            }
        }
        else
        {
            thongBao = DapAnKhongDuocNhan;
        }

        var trang = await DungTrangTienTrinhAsync(quiz, cauHoi, moc, tienTrinh, thongBao, ct);
        if (trang == null) return Result<TakeQuizPage?>.Success(null);
        trang.ElapsedMs = (long)Math.Max(0, (DateTime.UtcNow - moc.StartedAt).TotalMilliseconds);
        trang.FreshStart = false;
        return Result<TakeQuizPage?>.Success(trang);
    }

    /// <summary>Không nói đúng hay sai — chỉ nói đáp án mới không được nhận, để không biến thành một kênh dò đáp án khác.</summary>
    public const string DapAnKhongDuocNhan =
        "Câu trước đã được ghi nhận rồi — bài thích ứng không cho đổi đáp án đã chốt. Bạn đang ở câu kế tiếp.";

    /// <summary>
    /// Dựng trang cho câu đang phục vụ theo tiến trình đã chốt. Chưa có câu đang phục vụ (lượt mới, hoặc mốc tạo trước
    /// đợt 45) ⇒ chọn và GHI câu đó ngay, để lần "Câu tiếp" sau có cái mà đối chiếu. Đã làm đủ số câu mà vẫn tới đây
    /// (chỉ xảy ra khi gửi tay) ⇒ hiện lại câu chốt cuối ở dạng câu cuối: nộp lúc đó chỉ chấm các câu đã chốt.
    /// </summary>
    private async Task<TakeQuizPage?> DungTrangTienTrinhAsync(
        Quiz quiz, List<Question> cauHoi, QuizStart moc, List<AdaptiveProgress.Answer> tienTrinh, string? thongBao, CancellationToken ct)
    {
        var lichSu = LichSu(cauHoi, tienTrinh);
        var doDai = DoDai(quiz, cauHoi);

        Question? dangPhucVu = moc.ServedQuestionId is Guid maCau ? cauHoi.FirstOrDefault(x => x.Id == maCau) : null;
        var (keDeXuat, nangLuc, dungIrt) = AdaptiveQuizEngine.PickNextSmart(
            cauHoi, tienTrinh.Select(a => a.QuestionId).ToList(), lichSu);

        if (dangPhucVu == null && tienTrinh.Count < doDai && keDeXuat != null)
        {
            dangPhucVu = keDeXuat;
            moc.ServedQuestionId = keDeXuat.Id;
            // Mốc vừa tạo ở MoMocAsync đã được lưu; đây là lần lưu thứ hai chỉ để ghi câu đang phục vụ. Hỏng vì va chạm
            // (một tab khác vừa ghi câu đang phục vụ) thì đọc lại câu bản kia đã ghi.
            if (!await _uow.TrySaveChangesAsync(ct))
            {
                _uow.ClearTracking();
                var docLai = await _uow.QuizStarts.GetByIdAsync(moc.Id, ct);
                dangPhucVu = docLai?.ServedQuestionId is Guid id2 ? cauHoi.FirstOrDefault(x => x.Id == id2) : null;
                if (dangPhucVu == null) return null;
            }
        }

        if (dangPhucVu == null)
        {
            // Hết câu để hỏi hoặc đã đủ câu: hiện câu chốt cuối ở dạng câu cuối (nút Nộp).
            var cuoi = tienTrinh.Count > 0 ? cauHoi.FirstOrDefault(x => x.Id == tienTrinh[^1].QuestionId) : null;
            if (cuoi == null) return null;
            return DungTrangThichUng(quiz, cuoi, Math.Max(0, tienTrinh.Count - 1), doDai, nangLuc, dungIrt, thongBao, laCauCuoi: true);
        }

        return DungTrangThichUng(quiz, dangPhucVu, tienTrinh.Count, doDai, nangLuc, dungIrt, thongBao,
            laCauCuoi: tienTrinh.Count >= doDai - 1);
    }

    /// <summary>Chọn câu kế tiếp theo tiến trình; Cau = null khi đã đủ câu hoặc hết câu để hỏi.</summary>
    private static (Question? Cau, double NangLuc, bool DungIrt) ChonCau(Quiz quiz, List<Question> cauHoi, List<AdaptiveProgress.Answer> tienTrinh)
    {
        var lichSu = LichSu(cauHoi, tienTrinh);
        if (tienTrinh.Count >= DoDai(quiz, cauHoi)) return (null, 0, false);
        var (ke, nangLuc, dungIrt) = AdaptiveQuizEngine.PickNextSmart(cauHoi, tienTrinh.Select(a => a.QuestionId).ToList(), lichSu);
        return (ke, nangLuc, dungIrt);
    }

    /// <summary>
    /// Chấm lại các câu đã chốt THEO THỨ TỰ đã làm để ước lượng năng lực. Lịch sử mang ĐỘ KHÓ THANG LOGIT (đợt 6) để
    /// không vứt đi độ phân giải mà ItemCalibrationJob đo được. Mã câu lạ (câu đã bị xoá khỏi bài) thì bỏ qua.
    /// </summary>
    private static List<AbilityEstimator.Response> LichSu(List<Question> cauHoi, List<AdaptiveProgress.Answer> tienTrinh)
    {
        var lichSu = new List<AbilityEstimator.Response>();
        foreach (var a in tienTrinh)
        {
            var cau = cauHoi.FirstOrDefault(x => x.Id == a.QuestionId);
            if (cau == null) continue;
            lichSu.Add(new AbilityEstimator.Response(AbilityEstimator.DifficultyOf(cau), AnswerMatcher.IsCorrect(cau.Type, a.Value, cau.CorrectAnswer)));
        }
        return lichSu;
    }

    private static int DoDai(Quiz quiz, List<Question> cauHoi)
        => quiz.AdaptiveLength > 0 ? Math.Min(quiz.AdaptiveLength, cauHoi.Count) : cauHoi.Count;

    /// <summary>Mốc đang mở (mới nhất) của người này trên bài này, ở dạng ĐƯỢC THEO DÕI để ghi tiến trình được.</summary>
    private async Task<QuizStart?> MocDangMoAsync(Guid userId, Guid quizId, CancellationToken ct)
    {
        var moiNhat = (await _uow.QuizStarts.FindAsync(s => s.UserId == userId && s.QuizId == quizId && s.ConsumedAt == null, ct))
            .OrderByDescending(s => s.StartedAt).FirstOrDefault();
        return moiNhat == null ? null : await _uow.QuizStarts.GetByIdAsync(moiNhat.Id, ct);
    }

    private static TakeQuizInfo ThongTin(Quiz q) => new(q.Id, q.IsMockExam, q.TimeLimitSeconds);
    private static TakeQuestionInfo ThongTin(Question c) => new(c.Id, c.Type, c.Topic, c.OptionsJson, c.Content);

    private static TakeQuizPage DungTrangThichUng(Quiz quiz, Question cau, int daLam, int doDai, double nangLuc, bool dungIrt,
        string? thongBao, bool laCauCuoi)
        => new()
        {
            Quiz = ThongTin(quiz),
            Question = ThongTin(cau),
            QuestionIndex = daLam,
            TotalQuestions = doDai,
            IsAdaptive = true,
            // Nhãn độ khó HIỂN THỊ suy từ độ khó đo được khi có, để không mâu thuẫn với con số năng lực bên cạnh.
            DifficultyLevel = ItemCalibration.ToDifficultyLevel(AbilityEstimator.DifficultyOf(cau)),
            IsLastQuestion = laCauCuoi,
            Ability = nangLuc,
            UsesIrt = dungIrt,
            Notice = thongBao
        };

    /// <summary>
    /// MỐC BẮT ĐẦU ở máy chủ (đợt 23): mở hoặc dùng tiếp, rồi gắn thời gian đã trôi để trình duyệt dựng đồng hồ.
    /// Quyết định "dùng tiếp hay bắt đầu mới" nằm ở ExamClock.OnOpen (hàm thuần, có test); ở đây chỉ đọc/ghi bảng.
    /// GHI DB trong một lượt GET là có chủ ý: mốc chỉ có nghĩa khi được ghi đúng lúc đề hiện ra; mở lại trang trong lúc
    /// lượt còn hạn thì dùng tiếp mốc cũ chứ không tạo dòng mới.
    /// </summary>
    private async Task<(QuizStart Moc, long ElapsedMs, bool FreshStart)> MoMocAsync(Quiz quiz, Guid userId, bool laCauDau, bool theoDoi, CancellationToken ct)
    {
        var bayGio = DateTime.UtcNow;
        var dangMo = (await _uow.QuizStarts.FindAsync(s => s.UserId == userId && s.QuizId == quiz.Id && s.ConsumedAt == null, ct))
            .OrderByDescending(s => s.StartedAt).ToList();
        var moiNhat = dangMo.FirstOrDefault();

        if (ExamClock.OnOpen(moiNhat?.StartedAt, bayGio, quiz.TimeLimitSeconds, laCauDau) == ExamClock.OpenAction.Resume && moiNhat != null)
        {
            // 🔧 (2026-11-25, đợt 45) Bài thích ứng cần mốc ở dạng ĐƯỢC THEO DÕI (ghi tiến trình lên chính dòng này); bài
            // thường chỉ đọc giờ bắt đầu nên không tốn thêm một câu SQL.
            var dangLam = theoDoi ? await _uow.QuizStarts.GetByIdAsync(moiNhat.Id, ct) ?? moiNhat : moiNhat;
            return (dangLam, (long)Math.Max(0, (bayGio - moiNhat.StartedAt).TotalMilliseconds), false);
        }

        // Bắt đầu lượt mới: đóng mọi mốc cũ còn mở (lượt bỏ dở đã hết hạn) — không đóng thì lần nộp sau có thể nhặt
        // nhầm một mốc cũ. FindAsync trả thực thể KHÔNG theo dõi ⇒ nạp lại bằng khoá để EF ghi được thay đổi.
        async Task<QuizStart> DongCuMoMoiAsync()
        {
            foreach (var cu in dangMo)
            {
                var mocCu = await _uow.QuizStarts.GetByIdAsync(cu.Id, ct);
                if (mocCu != null) mocCu.ConsumedAt = bayGio;
            }
            var mocMoi = new QuizStart { UserId = userId, QuizId = quiz.Id, StartedAt = bayGio };
            await _uow.QuizStarts.AddAsync(mocMoi, ct);
            return mocMoi;
        }
        var moi = await DongCuMoMoiAsync();
        // 🔧 (2026-11-25, đợt 45) ServedQuestionId nay là concurrency token: một request "Câu tiếp" của lượt cũ vừa ghi
        // xong đúng lúc này thì lần lưu hỏng. Đọc lại và làm lại MỘT lần — đóng mốc cũ vẫn đúng nghĩa, chỉ khác giá trị
        // câu đang phục vụ (của một lượt sắp bị đóng).
        if (!await _uow.TrySaveChangesAsync(ct))
        {
            _uow.ClearTracking();
            moi = await DongCuMoMoiAsync();
            await _uow.SaveChangesAsync(ct);
        }
        return (moi, 0, true);
    }
}
