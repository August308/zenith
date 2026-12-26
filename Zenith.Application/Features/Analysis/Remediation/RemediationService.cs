using System.Text.Json;
using Microsoft.Extensions.Logging;
using Zenith.Application.Common;
using Zenith.Application.Common.DTOs.Quiz;
using Zenith.Application.Common.Interfaces;
using Zenith.Application.Features.Analysis.Queries;
using Zenith.Application.Features.Exams;
using Zenith.Application.Features.Chat;
using Zenith.Application.Features.Practice;
using Zenith.Application.Features.Quizzes.Commands;
using Zenith.Application.Features.Tutor;
using Zenith.Application.Features.Tutor.Commands;
using Zenith.Domain.Entities;
using Zenith.Domain.Interfaces;

namespace Zenith.Application.Features.Analysis.Remediation;

/// <summary>
/// 🆕 (2026-10-26, đợt 29) VÒNG CHỮA ĐIỂM YẾU — phần có I/O (CSDL, AI). Mọi QUYẾT ĐỊNH gọi sang RemediationPolicy và
/// WeaknessDiagnosis (thuần, có test); lớp này chỉ nạp dữ liệu, gọi AI, ghi kết quả.
///
/// Các bước của một ca (xem RemediationPolicy để biết vì sao có từng bước):
///   Open        mở ca cho một chủ đề: chẩn đoán yếu tố chính + bằng chứng, sinh KHO CÂU MỚI (một quiz ẩn)
///   Teach       gia sư giảng theo yếu tố (dùng lại TutorTeachCommand — kèm các câu đã sai và phương án đã chọn)
///   Explain     người học tự giải thích; AI chấm theo Ý (bắt buộc với Chưa nắm / Hiểu nhầm)
///   StartCheck  chọn câu CHƯA GẶP trong kho (đổi dạng, nâng mức); giữ cố định cho tới khi nộp
///   SubmitCheck nộp như một lượt quiz THẬT (SubmitQuizCommand) rồi để Policy quyết định giai đoạn + hẹn kiểm trễ
/// Đăng ký DI ở Program.cs (Scoped).
/// </summary>
public class RemediationService
{
    private readonly IUnitOfWork _uow;
    private readonly IAiService _ai;
    private readonly TutorTeachCommandHandler _teach;
    private readonly SubmitQuizCommandHandler _submit;
    private readonly IPrerequisiteMapCache _prereq;
    private readonly ILogger<RemediationService> _logger;

    public RemediationService(IUnitOfWork uow, IAiService ai, TutorTeachCommandHandler teach, SubmitQuizCommandHandler submit,
        IPrerequisiteMapCache prereq, ILogger<RemediationService> logger)
    {
        _uow = uow; _ai = ai; _teach = teach; _submit = submit; _prereq = prereq; _logger = logger;
    }

    // ── DTO ─────────────────────────────────────────────────────────────────────────────────────

    public sealed record CheckItem(Guid Id, string Content, Zenith.Domain.Enums.QuestionType Type, int Level, IReadOnlyList<string> Options);

    public sealed record ReviewItem(string Content, string? Chosen, string CorrectAnswer, string? Explanation, bool Correct, int Level, Zenith.Domain.Enums.QuestionType Type);

    public sealed record CheckResult(RemediationPolicy.Outcome Outcome, IReadOnlyList<ReviewItem> Review, bool Rote);

    // ── Mở ca ───────────────────────────────────────────────────────────────────────────────────

    /// <summary>Mở (hoặc trả về) ca của chủ đề. Ca đang mở cùng chủ đề ⇒ dùng lại, không tạo trùng.</summary>
    public async Task<Result<Guid>> OpenAsync(Guid userId, string topic, Guid? documentId, CancellationToken ct)
    {
        var chuDe = TargetedPractice.NormalizeTopic(topic);
        if (chuDe.Length > 120) chuDe = chuDe[..120];
        if (TopicFilter.IsMeaningless(chuDe))
            return Result<Guid>.Failure("«" + chuDe + "» là nhãn chung của tài liệu, không phải một khái niệm để chữa.", 400);

        var caCu = (await _uow.WeaknessCases.FindAsync(c => c.UserId == userId, ct))
            .Where(c => TopicCanonicalizer.SameTopic(c.Topic, chuDe))
            .OrderByDescending(c => c.CreatedAt).ToList();
        if (caCu.FirstOrDefault(c => RemediationPolicy.IsOpen((RemediationPolicy.Stage)c.Stage)) is { } dangMo)
            return Result<Guid>.Success(dangMo.Id);

        var chanDoan = await DiagnoseTopicAsync(userId, chuDe, ct);
        var yeuTo = chanDoan?.Primary ?? WeaknessDiagnosis.Factor.ChuaNam;
        var bangChung = chanDoan?.Factors.Select(f => new EvidenceLine((int)f.Factor, f.Evidence)).ToList()
                        ?? new List<EvidenceLine> { new((int)yeuTo, "Bạn chọn chữa chủ đề này — chưa đủ dữ liệu quiz để chẩn đoán chi tiết") };

        var ca = new WeaknessCase
        {
            UserId = userId,
            Topic = chanDoan?.Topic ?? chuDe,
            DocumentId = documentId ?? chanDoan?.DocumentId,
            Factor = (int)yeuTo,
            Stage = (int)RemediationPolicy.Stage.PhatHien,
            EvidenceJson = JsonSerializer.Serialize(new CaseEvidence(bangChung, chanDoan?.Misconception, chanDoan?.WeakPrerequisites.ToList() ?? new())),
            RelapseCount = caCu.Count(c => c.Stage == (int)RemediationPolicy.Stage.DaVung) > 0 ? 1 : 0,
        };
        await _uow.WeaknessCases.AddAsync(ca, ct);
        await _uow.SaveChangesAsync(ct);
        await _uow.ActivityLogs.LogAsync(userId, "WeaknessCaseOpen:" + ca.Id, JsonSerializer.Serialize(new { topic = ca.Topic, factor = yeuTo.ToString() }), ct);
        await _uow.SaveChangesAsync(ct);

        // Sinh kho ngay (August chọn "sinh sẵn một kho"): lượt kiểm sau mở ra là có câu. AI lỗi thì ca vẫn mở — trang ca
        // có nút "Sinh lại kho câu".
        await EnsurePoolAsync(ca, ct);
        return Result<Guid>.Success(ca.Id);
    }

    public sealed record EvidenceLine(int Factor, string Text);
    public sealed record CaseEvidence(List<EvidenceLine> Lines, string? Misconception, List<string> WeakPrerequisites);

    public static CaseEvidence ReadEvidence(string? json)
    {
        try { return (string.IsNullOrWhiteSpace(json) ? null : JsonSerializer.Deserialize<CaseEvidence>(json)) ?? new(new(), null, new()); }
        catch (JsonException) { return new(new(), null, new()); }
    }

    /// <summary>Chẩn đoán MỘT chủ đề bằng đúng luật của trang Phân tích (có bản đồ tiên quyết nếu đã dựng).</summary>
    public async Task<WeaknessDiagnosis.TopicDiagnosis?> DiagnoseTopicAsync(Guid userId, string topic, CancellationToken ct)
    {
        var luot = await _uow.Quizzes.GetAllAttemptsByUserAsync(userId, ct);
        var traLoi = WeaknessData.FromAttempts(luot);
        var tienQuyet = TienQuyet(userId, luot);
        return WeaknessDiagnosis.Diagnose(traLoi, tienQuyet, DateTime.UtcNow)
            .FirstOrDefault(d => TopicCanonicalizer.SameTopic(d.Topic, topic));
    }

    /// <summary>Bản đồ tiên quyết đã dựng (trong bộ nhớ đệm) — KHÔNG gọi AI ở đây; chưa có thì bỏ yếu tố Hổng nền.</summary>
    public Func<string, IReadOnlyList<string>>? TienQuyet(Guid userId, IReadOnlyList<QuizAttempt> luot)
    {
        var baoCao = GetWeaknessReportQueryHandler.BuildReport(luot);
        var chuDe = baoCao.TopicStats.Select(t => PrerequisiteMap.CleanTopic(t.Topic)).Where(t => t.Length > 0).Distinct(StringComparer.Ordinal).ToList();
        if (chuDe.Count < 3) return null;
        var canh = _prereq.TryGet(userId, chuDe);
        if (canh is null || canh.Count == 0) return null;
        return t => canh.Where(e => string.Equals(e.To, t, StringComparison.OrdinalIgnoreCase)).Select(e => e.From).ToList();
    }

    // ── Kho câu ─────────────────────────────────────────────────────────────────────────────────

    /// <summary>Bảo đảm ca có kho câu; kho còn ít hơn <paramref name="minUnseen"/> câu chưa gặp thì sinh thêm vào chính quiz đó.</summary>
    /// <param name="canVanDung">
    /// 🆕 (2026-12-24, đợt 63) true cho lượt kiểm ĐẦU: kho phải còn ít nhất một câu mức Vận dụng chưa gặp. Lượt kiểm ưu tiên mức
    /// cao nên một lượt trượt thường dùng hết câu Vận dụng; bản cũ chỉ đếm số câu nên lượt sau không có câu nào để qua tiêu chí đó.
    /// Soạn thêm không được (AI lỗi, tài liệu chưa sẵn sàng) mà số câu vẫn đủ thì vẫn cho kiểm — đừng chặn người học vì AI.
    /// </param>
    public async Task<bool> EnsurePoolAsync(WeaknessCase ca, CancellationToken ct, int minUnseen = 0, bool canVanDung = false)
    {
        Quiz? kho = ca.PoolQuizId is Guid id ? await _uow.Quizzes.GetWithQuestionsAsync(id, ct) : null;
        var duCau = false;
        if (kho is not null)
        {
            if (minUnseen <= 0) return true;
            var daGap = await SeenAsync(ca.UserId, kho.Id, ct);
            var chuaGap = kho.Questions.Where(q => !daGap.Contains(q.Id)).ToList();
            duCau = chuaGap.Count >= minUnseen;
            if (duCau && (!canVanDung || chuaGap.Any(q => q.CognitiveLevel >= RemediationPolicy.VanDung))) return true;
        }

        var (doan, _) = await PassagesAsync(ca.UserId, ca.Topic, ca.DocumentId, ct);
        if (doan.Count == 0) return duCau;
        var bc = ReadEvidence(ca.EvidenceJson);
        string raw;
        try
        {
            raw = await _ai.GenerateStructuredJsonAsync(
                RemediationPrompts.BuildPoolPrompt(ca.Topic, TargetedPractice.BuildFocusContent(doan), RemediationPolicy.PoolTarget,
                    ca.Factor == (int)WeaknessDiagnosis.Factor.HieuNham ? bc.Misconception : null),
                RemediationPrompts.PoolSystem, 8192, ct);
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Vòng chữa: không sinh được kho câu cho «{Topic}»", ca.Topic);
            return duCau;
        }
        var cau = RemediationPrompts.ParsePool(raw, ca.Topic);
        if (cau.Count == 0) return duCau;

        if (kho is null)
        {
            kho = new Quiz
            {
                UserId = ca.UserId,
                DocumentId = ca.DocumentId,
                Title = "Kho chữa: " + ca.Topic,
                IsActive = false,      // không hiện trong danh sách Quiz — đây là kho của vòng chữa
                IsAdaptive = true,     // câu chưa hỏi không bị tính là sai (AttemptScoring.ShouldDiagnose)
                Questions = cau,
                TotalQuestions = cau.Count,
            };
            await _uow.Quizzes.AddAsync(kho, ct);
            ca.PoolQuizId = kho.Id;
            // 🔧 (2026-10-29, đợt 33) PHẢI đánh dấu ca là đã sửa. Ca đọc qua GetCaseAsync/FindAsync là bản AsNoTracking
            // (BaseRepository), nên gán PoolQuizId xong mà không Update thì SaveChanges chỉ lưu quiz kho, KHÔNG lưu liên
            // kết ca → kho. Hậu quả ở nút "Sinh lại kho câu" (action Pool): mỗi lần bấm sinh một kho mồ côi (tốn một lượt
            // AI), trang ca vẫn báo "chưa có kho" mãi. Lúc mở ca (OpenAsync) ca đang được theo dõi nên trước đây vẫn chạy
            // đúng — lỗi chỉ lộ khi lần sinh đầu thất bại. Update trên bản đang theo dõi cũng vô hại.
            await _uow.WeaknessCases.UpdateAsync(ca, ct);
        }
        else
        {
            // GetWithQuestionsAsync đọc AsNoTracking ⇒ thêm câu qua kho Questions, cập nhật tổng số trên bản THEO DÕI.
            var batDau = kho.Questions.Count;
            for (var i = 0; i < cau.Count; i++) { cau[i].OrderIndex = batDau + i; cau[i].QuizId = kho.Id; await _uow.Questions.AddAsync(cau[i], ct); }
            if (await _uow.Quizzes.GetByIdAsync(kho.Id, ct) is { } khoTheoDoi) khoTheoDoi.TotalQuestions = batDau + cau.Count;
        }
        await _uow.SaveChangesAsync(ct);
        return true;
    }

    /// <summary>
    /// 🆕 (2026-12-22, đợt 56) Kho của ca có đủ <paramref name="can"/> câu người học CHƯA gặp không — cùng phép đếm với
    /// EnsurePoolAsync nhưng không bao giờ gọi AI. Dùng cho trang GET (xem tham số allowAi của StartCheckAsync).
    /// </summary>
    private async Task<bool> CoDuCauChuaGapAsync(WeaknessCase ca, int can, CancellationToken ct)
    {
        if (ca.PoolQuizId is not Guid maKho || await _uow.Quizzes.GetWithQuestionsAsync(maKho, ct) is not { } kho) return false;
        var daGap = await SeenAsync(ca.UserId, kho.Id, ct);
        return kho.Questions.Count(q => !daGap.Contains(q.Id)) >= can;
    }

    private async Task<HashSet<Guid>> SeenAsync(Guid userId, Guid quizId, CancellationToken ct)
    {
        var daGap = new HashSet<Guid>();
        foreach (var l in await _uow.Quizzes.GetAttemptsAsync(userId, quizId, ct))
        {
            try
            {
                var tl = string.IsNullOrWhiteSpace(l.AnswersJson) ? null : JsonSerializer.Deserialize<Dictionary<Guid, string>>(l.AnswersJson);
                if (tl is not null) daGap.UnionWith(tl.Keys);
            }
            catch (JsonException) { }
        }
        return daGap;
    }

    /// <summary>Các đoạn tài liệu khớp chủ đề nhất (BM25 trên đoạn của người học) — cùng cách TutorTeach/TargetedPractice.</summary>
    private async Task<(List<string> Passages, bool OnTarget)> PassagesAsync(Guid userId, string topic, Guid? documentId, CancellationToken ct)
    {
        if (documentId is Guid d)
        {
            var doc = await _uow.Documents.GetByIdAsync(d, ct);
            if (doc is null || doc.UserId != userId) documentId = null;   // mã từ trình duyệt ⇒ kiểm quyền sở hữu như TutorTeach
        }
        var tuKhoa = TargetedPractice.KeywordsFor(topic);
        var cacDoan = await _uow.Documents.GetChunksForKeywordSearchAsync(userId, documentId, RagRetrievalService.MaxChunksForKeywordSearch, FullTextQuery.Build(tuKhoa), ct);
        if (cacDoan.Count == 0)
            cacDoan = await _uow.Documents.GetChunksForKeywordSearchAsync(userId, documentId, RagRetrievalService.MaxChunksForKeywordSearch, null, ct);
        if (cacDoan.Count == 0) return (new List<string>(), false);
        var kho = cacDoan.Select(c => new Bm25Ranker.Passage(HybridSearch.BuildKey(c.DocumentId, c.ChunkIndex), c.Content, c.DocumentId, c.ChunkIndex)).ToList();
        var xep = Bm25Ranker.Rank(kho, tuKhoa, TutorPolicy.MaxPassages);
        return xep.Count > 0
            ? (xep.Select(r => r.Passage.Content).ToList(), true)
            : (kho.OrderBy(p => p.ChunkIndex).Take(TutorPolicy.MaxPassages).Select(p => p.Content).ToList(), false);
    }

    // ── Giảng ───────────────────────────────────────────────────────────────────────────────────

    public async Task<Result<string>> TeachAsync(WeaknessCase ca, CancellationToken ct)
    {
        var bc = ReadEvidence(ca.EvidenceJson);
        // Những câu đã sai của chủ đề (kèm phương án đã chọn) — để gia sư giảng ĐÚNG chỗ hiểu sai, không giảng chung chung.
        var luot = await _uow.Quizzes.GetAllAttemptsByUserAsync(ca.UserId, ct);
        var sai = WeaknessData.FromAttempts(luot)
            .Where(a => !a.Correct && TopicCanonicalizer.SameTopic(a.Topic, ca.Topic))
            .OrderByDescending(a => a.AtUtc)
            .Select(a => new TutorPolicy.Mistake(a.QuestionText, a.Chosen, a.CorrectAnswer, null))
            .Take(TutorPolicy.MaxMistakes).ToList();

        var lan = Math.Min(TutorPolicy.MaxTeachAttempts, ca.LessonAttempt + 1);
        var kq = await _teach.HandleAsync(new TutorTeachCommand { UserId = ca.UserId, Topic = ca.Topic, DocumentId = ca.DocumentId, Attempt = lan, Mistakes = sai }, ct);
        if (!kq.IsSuccess || kq.Data is null) return Result<string>.Failure(kq.Message);

        var loiDan = (WeaknessDiagnosis.Factor)ca.Factor switch
        {
            WeaknessDiagnosis.Factor.HieuNham when !string.IsNullOrWhiteSpace(bc.Misconception)
                => $"Bạn đang hiểu theo hướng «{bc.Misconception}». Đọc kỹ chỗ khác nhau dưới đây.\n\n",
            WeaknessDiagnosis.Factor.Voi => "Lần này bạn sai chủ yếu vì trả lời quá nhanh. Đọc chậm lại phần dưới, để ý từ khoá của từng ý.\n\n",
            WeaknessDiagnosis.Factor.Quen => "Bạn từng nắm chủ đề này — đây là bản ôn lại gọn để gợi trí nhớ.\n\n",
            WeaknessDiagnosis.Factor.ThuocDapAn => "Câu cũ bạn làm lại đều đúng, nhưng câu mới cùng chủ đề vẫn sai — tức là đang nhớ đáp án của từng câu. Đọc phần dưới để nắm VÌ SAO đáp án đúng, rồi kiểm bằng câu mới.\n\n",
            _ => "",
        };
        ca.LessonText = loiDan + kq.Data.Lesson;
        ca.LessonAttempt = lan;
        if (ca.Stage == (int)RemediationPolicy.Stage.PhatHien || ca.Stage == (int)RemediationPolicy.Stage.TaiPhat)
            ca.Stage = (int)RemediationPolicy.Stage.DangChua;
        await _uow.WeaknessCases.UpdateAsync(ca, ct);
        await _uow.SaveChangesAsync(ct);
        return Result<string>.Success(ca.LessonText);
    }

    // ── Tự giải thích ───────────────────────────────────────────────────────────────────────────

    public const int MinExplanationChars = 40;

    public async Task<Result<RemediationPrompts.Grade>> ExplainAsync(WeaknessCase ca, string? text, CancellationToken ct)
    {
        var bai = (text ?? "").Trim();
        if (bai.Length < MinExplanationChars)
            return Result<RemediationPrompts.Grade>.Failure($"Viết ít nhất {MinExplanationChars} ký tự — vài câu bằng lời của bạn.", 400);
        if (bai.Length > 4000) bai = bai[..4000];

        var (doan, _) = await PassagesAsync(ca.UserId, ca.Topic, ca.DocumentId, ct);
        var thamChieu = string.Join("\n\n", new[] { ca.LessonText ?? "" }.Concat(doan));
        string raw;
        try
        {
            raw = await _ai.GenerateStructuredJsonAsync(
                RemediationPrompts.BuildGradePrompt(ca.Topic, thamChieu, ReadEvidence(ca.EvidenceJson).Misconception, bai),
                RemediationPrompts.GradeSystem, 1024, ct);
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Vòng chữa: không chấm được bài tự giải thích");
            return Result<RemediationPrompts.Grade>.Failure("AI đang bận, chưa chấm được — bạn bấm gửi lại sau ít giây nhé.");
        }
        var diem = RemediationPrompts.ParseGrade(raw);
        if (diem is null) return Result<RemediationPrompts.Grade>.Failure("AI trả về kết quả không đọc được — bạn gửi lại giúp mình.");

        // Cột ExplanationFeedback giới hạn 2000 ký tự. Bộ mã hoá mặc định của System.Text.Json thoát MỌI chữ có dấu
        // thành \uXXXX (dài gấp 6) — một nhận xét tiếng Việt bình thường là tràn cột, SaveChanges ném lỗi cắt chuỗi.
        // Nên: giữ nguyên chữ Unicode + kẹp độ dài từng phần trước khi ghi.
        static string Cat(string x, int n) => x.Length <= n ? x : x[..(n - 1)] + "…";
        var gon = new RemediationPrompts.Grade(diem.Score,
            diem.Covered.Take(5).Select(x => Cat(x, 120)).ToList(), diem.Missing.Take(5).Select(x => Cat(x, 120)).ToList(), Cat(diem.Feedback, 400));
        var json = JsonSerializer.Serialize(gon, GiuChuViet);
        ca.ExplanationText = bai;
        ca.ExplanationScore = diem.Score;
        ca.ExplanationFeedback = json.Length <= 2000 ? json : JsonSerializer.Serialize(gon with { Covered = Array.Empty<string>(), Missing = Array.Empty<string>() }, GiuChuViet);
        await _uow.WeaknessCases.UpdateAsync(ca, ct);
        await _uow.SaveChangesAsync(ct);
        return Result<RemediationPrompts.Grade>.Success(gon);
    }

    private static readonly JsonSerializerOptions GiuChuViet = new()
    {
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.Create(System.Text.Unicode.UnicodeRanges.All),
    };

    public static RemediationPrompts.Grade? ReadGrade(string? json)
    {
        try { return string.IsNullOrWhiteSpace(json) ? null : JsonSerializer.Deserialize<RemediationPrompts.Grade>(json); }
        catch (JsonException) { return null; }
    }

    /// <summary>Lượt kiểm đầu có bị chặn vì chưa tự giải thích đạt không.</summary>
    public static bool ExplanationBlocks(WeaknessCase ca)
        => RemediationPolicy.NeedsExplanation((WeaknessDiagnosis.Factor)ca.Factor)
           && (ca.ExplanationScore ?? 0) < RemediationPolicy.ExplanationPassScore
           && ca.Stage != (int)RemediationPolicy.Stage.DatTam;

    // ── Kiểm ────────────────────────────────────────────────────────────────────────────────────

    /// <summary>
    /// 🆕 (2026-12-22, đợt 56) Mã lỗi riêng của StartCheckAsync khi KHÔNG được gọi AI mà kho đã hết câu chưa gặp — trang
    /// kiểm trễ dựa vào mã này để hiện nút "Soạn câu kiểm" (POST có cổng ví token) thay vì lặng lẽ bỏ chủ đề đi.
    /// </summary>
    public const int NeedsPoolStatus = 409;

    /// <summary>Mở (hoặc lấy lại) lượt kiểm của ca. Lượt ĐẦU khi ca đang chữa; lượt TRỄ khi ca đạt tạm và đã đến hạn.</summary>
    /// <param name="allowAi">
    /// 🆕 (2026-12-22, đợt 56) false khi gọi từ trang GET (trang Ca, trang Kiểm trễ). Lý do: cổng ví token và hạn mức "ai"
    /// chỉ gắn trên action có [EnableRateLimiting("ai")] — toàn POST. Trước đợt 56 mở trang GET /tutor/due có thể sinh kho
    /// câu bằng AI (kho cạn câu chưa gặp) mà KHÔNG qua cổng: người đã hết token vẫn tiêu thêm, và AI lỗi thì mỗi lần tải
    /// lại trang lại gọi tiếp, không bị hạn mức theo phút chặn. Nay trang GET chỉ dùng câu đã có; thiếu thì báo mã
    /// <see cref="NeedsPoolStatus"/> để trang mời người học bấm nút POST.
    /// </param>
    public async Task<Result<List<CheckItem>>> StartCheckAsync(WeaknessCase ca, CancellationToken ct, bool allowAi = true)
    {
        var giaiDoan = (RemediationPolicy.Stage)ca.Stage;
        var lanDau = giaiDoan != RemediationPolicy.Stage.DatTam;
        if (!lanDau && !RemediationPolicy.IsDue(giaiDoan, ca.NextCheckAt, DateTime.UtcNow))
            return Result<List<CheckItem>>.Failure("Chưa tới hạn kiểm lại chủ đề này.", 400);
        if (giaiDoan == RemediationPolicy.Stage.DaVung) return Result<List<CheckItem>>.Failure("Chủ đề này đã vững.", 400);
        if (lanDau && ExplanationBlocks(ca)) return Result<List<CheckItem>>.Failure("Tự giải thích lại trước đã — đó là bước bắt buộc với loại điểm yếu này.", 400);

        var can = lanDau ? RemediationPolicy.InitialCheckSize : RemediationPolicy.DelayedCheckSize;
        var dangCho = DocDangCho(ca.PendingCheckJson);

        // 🔧 (2026-12-22, đợt 56) Lượt kiểm đang mở mà câu của nó còn trong kho ⇒ trả lại đúng các câu đó NGAY, không cần
        // bảo đảm kho trước. Bản cũ luôn gọi EnsurePoolAsync trước — vô ích (câu đang chờ đã có sẵn) và có thể gọi AI.
        Quiz? kho = dangCho.Count > 0 && ca.PoolQuizId is Guid maKho ? await _uow.Quizzes.GetWithQuestionsAsync(maKho, ct) : null;
        var chon = kho is null ? new List<Guid>() : dangCho.Where(id => kho.Questions.Any(q => q.Id == id)).ToList();
        if (chon.Count == 0)
        {
            if (allowAi)
            {
                if (!await EnsurePoolAsync(ca, ct, can, canVanDung: lanDau))
                    return Result<List<CheckItem>>.Failure("Chưa sinh được câu hỏi mới cho chủ đề này (AI hoặc tài liệu chưa sẵn sàng). Thử lại sau ít phút.");
            }
            else if (!await CoDuCauChuaGapAsync(ca, can, ct))
                return Result<List<CheckItem>>.Failure(
                    "Câu kiểm của chủ đề này đã dùng hết — cần AI soạn thêm câu mới trước khi kiểm.", NeedsPoolStatus);
            kho = await _uow.Quizzes.GetWithQuestionsAsync(ca.PoolQuizId!.Value, ct);
            if (kho is null) return Result<List<CheckItem>>.Failure("Không mở được kho câu của ca này.");

            var daGap = await SeenAsync(ca.UserId, kho.Id, ct);
            chon = RemediationPolicy.PickCheck(kho.Questions.Select(q => new RemediationPolicy.PoolItem(q.Id, q.Type, q.CognitiveLevel, daGap.Contains(q.Id))).ToList(), lanDau)
                .Take(can).ToList();
            ca.PendingCheckJson = JsonSerializer.Serialize(chon);
            await _uow.WeaknessCases.UpdateAsync(ca, ct);
            await _uow.QuizStarts.AddAsync(new QuizStart { UserId = ca.UserId, QuizId = kho.Id, StartedAt = DateTime.UtcNow }, ct);
            await _uow.SaveChangesAsync(ct);
        }
        // kho khác null ở đây: nhánh câu đang chờ chỉ tới được khi đã đọc kho; nhánh chọn mới thì đọc kho hoặc đã return.
        var theoId = kho!.Questions.ToDictionary(q => q.Id);
        return Result<List<CheckItem>>.Success(chon.Where(theoId.ContainsKey).Select(id => theoId[id])
            .Select(q => new CheckItem(q.Id, q.Content, q.Type, q.CognitiveLevel, BankRules.ParseOptions(q.OptionsJson))).ToList());
    }

    public static List<Guid> DocDangCho(string? json)
    {
        try { return string.IsNullOrWhiteSpace(json) ? new() : JsonSerializer.Deserialize<List<Guid>>(json) ?? new(); }
        catch (JsonException) { return new(); }
    }

    public const string ChuaTraLoiCauNao = "Bạn chưa chọn đáp án nào — chọn đáp án rồi bấm Nộp bài.";

    /// <summary>
    /// Lần nộp không trả lời được câu nào của lượt: không có khoá nào, hoặc mọi ô đều trống.
    /// 🔧 (2026-11-24, đợt 44) Bản đợt 43 chỉ đếm SỐ KHOÁ — mà ô điền khuyết (input type=text) LUÔN được gửi kể cả khi
    /// để trống ("a[id]="), nên lượt kiểm có một câu điền khuyết thì nộp trắng vẫn lọt qua và bị chấm 0 điểm.
    /// Chỉ tính câu THUỘC lượt đang mở: khoá lạ do sửa form không làm lần nộp trắng thành "có trả lời".
    /// </summary>
    public static bool ChuaTraLoiGi(IReadOnlyDictionary<Guid, string>? answers, IEnumerable<Guid> cauCuaLuot)
        => answers is null || !cauCuaLuot.Any(q => answers.TryGetValue(q, out var v) && !string.IsNullOrWhiteSpace(v));

    /// <summary>Nộp lượt kiểm: chấm như quiz thật, rồi Policy quyết định giai đoạn tiếp theo.</summary>
    public Task<Result<CheckResult>> SubmitCheckAsync(WeaknessCase ca, IReadOnlyDictionary<Guid, string>? answers, int seconds, CancellationToken ct)
        => ChamLuotKiemAsync(ca, answers, seconds, chanNopTrang: true, ct);

    /// <param name="chanNopTrang">
    /// true (trang Ca chữa): nộp trắng cả lượt thì nhắc lại, không chấm. false (trang kiểm trễ trộn nhiều chủ đề): đã
    /// chặn nộp trắng CẢ TRANG ở SubmitDueAsync; một chủ đề bị bỏ trống giữa một trang có trả lời thì chấm như cũ
    /// ("bỏ trống = sai") — cùng luật với câu bỏ trống trong một lượt.
    /// </param>
    private async Task<Result<CheckResult>> ChamLuotKiemAsync(WeaknessCase ca, IReadOnlyDictionary<Guid, string>? answers, int seconds,
        bool chanNopTrang, CancellationToken ct)
    {
        var dangCho = DocDangCho(ca.PendingCheckJson);
        if (dangCho.Count == 0 || ca.PoolQuizId is null) return Result<CheckResult>.Failure("Không có lượt kiểm nào đang mở — mở lại trang ca.", 400);
        // 🔧 (2026-11-23, đợt 43) Nộp mà chưa chọn đáp án nào gần như luôn là bấm nhầm: chấm thì cả lượt thành 0 điểm
        // và ca bị đẩy lùi giai đoạn vì một cú bấm. Trả về lời nhắc, giữ nguyên lượt đang mở.
        // (Bỏ trống MỘT VÀI câu vẫn được chấm như cũ — "bỏ trống = sai", xem bên dưới.)
        if (chanNopTrang && ChuaTraLoiGi(answers, dangCho))
            return Result<CheckResult>.Failure(ChuaTraLoiCauNao, 400);
        answers ??= new Dictionary<Guid, string>();
        var kho = await _uow.Quizzes.GetWithQuestionsAsync(ca.PoolQuizId.Value, ct);
        if (kho is null) return Result<CheckResult>.Failure("Không mở được kho câu.");

        // Mọi câu của lượt đều được chấm: bỏ trống = sai (khác quiz thích ứng — ở đây câu ĐÃ được hỏi).
        var tl = dangCho.ToDictionary(id => id, id => answers is not null && answers.TryGetValue(id, out var v) ? (v ?? "") : "");
        var lanDau = ca.Stage != (int)RemediationPolicy.Stage.DatTam;

        // 🔧 (2026-12-10, đợt 51) GHI TIẾN TRÌNH CỦA LƯỢT KIỂM VÀO MỐC BẮT ĐẦU trước khi chấm.
        // Kho chữa là quiz IsAdaptive (câu chưa hỏi không bị tính sai). Từ đợt 45, SubmitQuiz chấm bài thích ứng theo tiến
        // trình MÁY CHỦ lưu ở QuizStart và BỎ đáp án trình duyệt gửi lên (chống sửa đáp án cũ). Lượt kiểm của vòng chữa
        // không đi qua bộ máy thích ứng nên tiến trình đó luôn rỗng ⇒ đáp án bị thay bằng danh sách rỗng ⇒ 0 câu được chấm
        // ⇒ mọi lượt kiểm đều "Chưa đạt — chưa đúng được ở 2 dạng câu, chưa làm đúng câu vận dụng", kể cả khi đúng hết.
        // Bấm thử trên trình duyệt (10/12) mới lộ ra: từ 25/11 không ca nào lên được "Đạt tạm" — đúng con số "Khắc phục bền
        // (0 ca)" trên ảnh web thật. Sửa ở đây chứ không nới luật của SubmitQuiz: máy chủ BIẾT CHÍNH XÁC câu nào đã hỏi
        // (PendingCheckJson), nên ghi đúng những câu đó, theo đúng thứ tự đã hỏi; mọi khoá khác trình duyệt gửi vẫn bị bỏ.
        await GhiTienTrinhKiemAsync(ca.UserId, kho.Id, dangCho, tl, seconds, ct);

        var nop = await _submit.HandleAsync(new SubmitQuizCommand
        {
            UserId = ca.UserId,
            Dto = new SubmitQuizDto { QuizId = kho.Id, TimeTakenSeconds = Math.Max(1, seconds), Answers = tl }
        }, ct);
        if (!nop.IsSuccess || nop.Data is null) return Result<CheckResult>.Failure(nop.Message);

        var theoId = kho.Questions.ToDictionary(q => q.Id);
        var ketQua = nop.Data.Questions.Where(q => theoId.ContainsKey(q.QuestionId))
            .Select(q => new RemediationPolicy.ItemResult(q.QuestionId, theoId[q.QuestionId].Type, theoId[q.QuestionId].CognitiveLevel, q.IsCorrect)).ToList();
        var bay = DateTime.UtcNow;
        // 🔧 (2026-12-24, đợt 63) Tiêu chí "có câu Vận dụng" và "đúng ở 2 dạng" xét theo CÂU CỦA LƯỢT NÀY, không theo cả kho.
        // Bản cũ hỏi cả kho — gồm những câu Vận dụng đã dùng hết ở lượt trước — nên lượt sau đúng 5/5 vẫn "Chưa đạt: chưa làm
        // đúng câu vận dụng" dù không hề được hỏi câu nào như vậy, và không cách nào qua được.
        var kq = lanDau
            ? RemediationPolicy.AfterInitialCheck(ketQua, bay, ketQua.Any(q => q.Level >= RemediationPolicy.VanDung), ketQua.Select(q => q.Type).Distinct().Count() >= 2)
            : RemediationPolicy.AfterDelayedCheck(ca.CheckRound, ketQua, bay);

        // "Thuộc đáp án": đúng nhiều ở câu CŨ nhưng sai nhiều ở câu MỚI của vòng chữa.
        // 🔧 (2026-11-30, đợt 46) "Câu cũ" là những lần GẶP LẠI câu đã từng làm (LearningEvidence: Exposure > 1, kể cả
        // bản sao của "Làm lại câu sai") — không phải mọi câu của quiz thường. Bản cũ so cả những lần gặp ĐẦU, mà chủ đề
        // đã yếu thì lần đầu vốn sai nhiều ⇒ "đúng ≥ 80% câu cũ" gần như không bao giờ xảy ra và cờ này không bao giờ bật,
        // đúng ở ca nó sinh ra để bắt: làm lại câu sai thì đúng hết, gặp câu mới thì lại sai.
        var luot = await _uow.Quizzes.GetAllAttemptsByUserAsync(ca.UserId, ct);
        var cu = LearningEvidence.For(luot).Items
            .Where(i => i.QuizId != kho.Id && i.Exposure > 1 && TopicCanonicalizer.SameTopic(i.Topic, ca.Topic)).ToList();
        var rote = RemediationPolicy.IsRote(cu.Count(a => a.Correct), cu.Count, ketQua.Count(r => r.Correct), ketQua.Count);

        if (!kq.Passed && !lanDau) ca.RelapseCount++;
        ca.Stage = (int)kq.Stage;
        ca.CheckRound = kq.CheckRound;
        ca.NextCheckAt = kq.NextCheckAt;
        ca.LastCheckAt = bay;
        ca.PendingCheckJson = null;
        ca.RoteFlag = ca.RoteFlag || rote;
        if (kq.Stage == RemediationPolicy.Stage.DaVung) ca.MasteredAt = bay;
        if (kq.Reteach) { ca.LessonText = null; ca.ExplanationScore = null; }   // giảng lại cách khác + tự giải thích lại
        await _uow.WeaknessCases.UpdateAsync(ca, ct);
        await _uow.SaveChangesAsync(ct);
        await _uow.ActivityLogs.LogAsync(ca.UserId, "WeaknessCaseCheck:" + ca.Id,
            JsonSerializer.Serialize(new { stage = kq.Stage.ToString(), correct = ketQua.Count(r => r.Correct), total = ketQua.Count, delayed = !lanDau }), ct);
        await _uow.SaveChangesAsync(ct);

        var xem = nop.Data.Questions.Where(q => theoId.ContainsKey(q.QuestionId))
            .Select(q => new ReviewItem(q.Content, q.SelectedAnswer, q.CorrectAnswer, q.Explanation, q.IsCorrect, theoId[q.QuestionId].CognitiveLevel, q.Type)).ToList();
        return Result<CheckResult>.Success(new CheckResult(kq, xem, rote));
    }

    /// <summary>
    /// 🆕 (đợt 51) Đặt đáp án của lượt kiểm (đúng các câu đang chờ, theo thứ tự đã hỏi) làm tiến trình của mốc bắt đầu đang mở
    /// của kho — xem chú thích ở ChamLuotKiemAsync. Không còn mốc mở (lượt kiểm mở từ trước khi có mốc, hoặc mốc đã bị dùng)
    /// thì tạo mốc mới lùi đúng số giây đã làm, để phép tính thời gian của SubmitQuiz vẫn có điểm tựa.
    /// </summary>
    private async Task GhiTienTrinhKiemAsync(Guid userId, Guid quizId, IReadOnlyList<Guid> dangCho,
        IReadOnlyDictionary<Guid, string> traLoi, int seconds, CancellationToken ct)
    {
        var tienTrinh = Zenith.Application.Features.Quizzes.AdaptiveProgress.Write(
            dangCho.Select(id => new Zenith.Application.Features.Quizzes.AdaptiveProgress.Answer(id, traLoi.TryGetValue(id, out var v) ? v : "")));
        var mo = (await _uow.QuizStarts.FindAsync(s => s.UserId == userId && s.QuizId == quizId && s.ConsumedAt == null, ct))
            .OrderByDescending(s => s.StartedAt).FirstOrDefault();
        // FindAsync đọc AsNoTracking ⇒ lấy bản THEO DÕI để cập nhật (cùng cách SubmitQuizCommand đóng mốc).
        if (mo is not null && await _uow.QuizStarts.GetByIdAsync(mo.Id, ct) is { } theoDoi)
        {
            theoDoi.AdaptiveAnswersJson = tienTrinh;
            theoDoi.ServedQuestionId = null;
        }
        else
        {
            await _uow.QuizStarts.AddAsync(new QuizStart
            {
                UserId = userId, QuizId = quizId, StartedAt = DateTime.UtcNow.AddSeconds(-Math.Max(1, seconds)),
                AdaptiveAnswersJson = tienTrinh,
            }, ct);
        }
        await _uow.SaveChangesAsync(ct);
    }

    public async Task<WeaknessCase?> GetCaseAsync(Guid userId, Guid id, CancellationToken ct)
        => await _uow.WeaknessCases.FirstOrDefaultAsync(c => c.Id == id && c.UserId == userId, ct);
    // ── Hồ sơ điểm yếu (trang Phân tích + trang chủ Gia sư) ────────────────────────────────────

    /// <summary>
    /// 🆕 (2026-11-23, đợt 43) Ca chữa dạng ĐỌC cho view. View trước đây nhận thẳng entity WeaknessCase — kéo theo cả
    /// EvidenceJson, PendingCheckJson (câu đang hỏi + đáp án đúng nằm trong kho)… Bản này chỉ giữ đúng các trường
    /// trang Ca chữa, trang Phân tích và trang Gia sư hiển thị; tên giữ nguyên như entity để view không phải đổi.
    /// </summary>
    public sealed record CaseInfo(Guid Id, string Topic, bool RoteFlag, string? LessonText, int LessonAttempt,
        string? ExplanationText, DateTime? NextCheckAt, DateTime? MasteredAt, int CheckRound, int RelapseCount)
    {
        public static CaseInfo From(WeaknessCase c) => new(c.Id, c.Topic, c.RoteFlag, c.LessonText, c.LessonAttempt,
            c.ExplanationText, c.NextCheckAt, c.MasteredAt, c.CheckRound, c.RelapseCount);
    }

    public sealed record CaseView(CaseInfo Case, RemediationPolicy.Stage Stage, WeaknessDiagnosis.Factor Factor, bool Due);

    public sealed record Profile(
        IReadOnlyList<WeaknessDiagnosis.TopicDiagnosis> Diagnoses,
        string Verdict,
        IReadOnlyList<CaseView> OpenCases,
        IReadOnlyList<CaseView> DueCases,
        IReadOnlyList<CaseView> Mastered,
        int WeakCount, int AnsweredCount, double? DurableRate, int RelapsedNow);

    /// <summary>
    /// Dựng hồ sơ. Có MỘT tác dụng phụ cố ý: ca "Đã vững" mà quiz thường SAU ngày vững lại sai chủ đề đó
    /// (RemediationPolicy.ShouldRelapse) thì chuyển sang "Tái phát" ngay tại đây — để không trang nào còn nói
    /// "đã vững" về một điểm yếu đã quay lại.
    /// </summary>
    public async Task<Profile> GetProfileAsync(Guid userId, CancellationToken ct)
    {
        var luot = await _uow.Quizzes.GetAllAttemptsByUserAsync(userId, ct);
        var traLoi = WeaknessData.FromAttempts(luot);
        var bay = DateTime.UtcNow;
        var chanDoan = WeaknessDiagnosis.Diagnose(traLoi, TienQuyet(userId, luot), bay);
        var ca = (await _uow.WeaknessCases.FindAsync(c => c.UserId == userId, ct)).OrderByDescending(c => c.UpdatedAt).ToList();

        // Câu của kho chữa không tính vào phát hiện tái phát — kho đó chính là bài kiểm của vòng chữa.
        var khoChua = ca.Where(c => c.PoolQuizId.HasValue).Select(c => c.PoolQuizId!.Value).ToHashSet();
        var taiPhat = 0;
        foreach (var c in ca.Where(c => c.Stage == (int)RemediationPolicy.Stage.DaVung && c.MasteredAt.HasValue))
        {
            var sau = WeaknessData.FromAttempts(luot, q => !khoChua.Contains(q.Id))
                .Where(a => a.AtUtc > c.MasteredAt!.Value && TopicCanonicalizer.SameTopic(a.Topic, c.Topic))
                .OrderBy(a => a.AtUtc).Select(a => a.Correct).ToList();
            if (!RemediationPolicy.ShouldRelapse(sau)) continue;
            c.Stage = (int)RemediationPolicy.Stage.TaiPhat;
            c.RelapseCount++;
            c.CheckRound = 0; c.NextCheckAt = null; c.PendingCheckJson = null; c.LessonText = null; c.ExplanationScore = null;
            await _uow.WeaknessCases.UpdateAsync(c, ct);
            taiPhat++;
        }
        if (taiPhat > 0) await _uow.SaveChangesAsync(ct);

        CaseView V(WeaknessCase c) => new(CaseInfo.From(c), (RemediationPolicy.Stage)c.Stage, (WeaknessDiagnosis.Factor)c.Factor,
            RemediationPolicy.IsDue((RemediationPolicy.Stage)c.Stage, c.NextCheckAt, bay));
        var mo = ca.Where(c => RemediationPolicy.IsOpen((RemediationPolicy.Stage)c.Stage)).Select(V).ToList();
        var vung = ca.Where(c => c.Stage == (int)RemediationPolicy.Stage.DaVung).Select(V).ToList();
        // Mẫu số của "khắc phục bền": ca đã vững + ca từng trượt kiểm trễ / tái phát (RelapseCount > 0, chưa vững lại).
        var truot = ca.Count(c => c.Stage != (int)RemediationPolicy.Stage.DaVung && c.RelapseCount > 0);
        return new Profile(chanDoan, WeaknessDiagnosis.Verdict(chanDoan), mo, mo.Where(v => v.Due).ToList(), vung,
            chanDoan.Count(d => d.IsWeak), traLoi.Count, RemediationPolicy.DurableRate(vung.Count, truot), taiPhat);
    }

    // ── Dữ liệu trang (🆕 đợt 43: trước nằm trong RemediationController) ─────────────────────────────

    /// <summary>Mọi thứ trang Ca chữa cần, đã tính sẵn. Controller chỉ còn ghép thêm phần hiện-một-lần từ bộ nhớ đệm.</summary>
    public sealed record CasePage(CaseInfo Case, RemediationPolicy.Stage Stage, WeaknessDiagnosis.Factor Factor,
        CaseEvidence Evidence, RemediationPrompts.Grade? Grade, bool NeedsExplanation, bool ExplanationBlocks,
        bool Due, bool HasPool, List<CheckItem>? Check);

    public async Task<CasePage?> GetCasePageAsync(Guid userId, Guid caseId, CancellationToken ct)
    {
        var ca = await GetCaseAsync(userId, caseId, ct);
        if (ca is null) return null;
        var giaiDoan = (RemediationPolicy.Stage)ca.Stage;
        var yeuTo = (WeaknessDiagnosis.Factor)ca.Factor;
        // Lượt kiểm đang mở (chưa nộp) ⇒ hiện lại đúng các câu đó, không chọn câu mới.
        List<CheckItem>? dangMo = null;
        if (DocDangCho(ca.PendingCheckJson).Count > 0)
        {
            var mo = await StartCheckAsync(ca, ct, allowAi: false);   // 🔧 đợt 56: trang GET không gọi AI
            if (mo.IsSuccess) dangMo = mo.Data;
        }
        return new CasePage(CaseInfo.From(ca), giaiDoan, yeuTo, ReadEvidence(ca.EvidenceJson), ReadGrade(ca.ExplanationFeedback),
            RemediationPolicy.NeedsExplanation(yeuTo), ExplanationBlocks(ca),
            RemediationPolicy.IsDue(giaiDoan, ca.NextCheckAt, DateTime.UtcNow), ca.PoolQuizId.HasValue, dangMo);
    }

    public sealed record DueGroup(CaseInfo Case, List<CheckItem> Items);
    public sealed record DueItem(CaseInfo Case, CheckItem Item);
    /// <param name="NeedPool">🆕 (2026-12-22, đợt 56) Ca đến hạn nhưng kho hết câu chưa gặp — trang mời bấm "Soạn câu kiểm".</param>
    public sealed record DuePage(List<DueGroup> Groups, List<DueItem> Interleaved, List<CaseInfo> NeedPool);

    /// <summary>Trang kiểm trễ: mở lượt kiểm của mọi ca đến hạn rồi XEN KẼ câu giữa các chủ đề.</summary>
    public async Task<DuePage> GetDuePageAsync(Guid userId, CancellationToken ct)
    {
        var nhom = new List<DueGroup>();
        var canSinh = new List<CaseInfo>();
        foreach (var ca in await DueCasesAsync(userId, ct))
        {
            // 🔧 (2026-12-22, đợt 56) allowAi: false — trang GET không qua cổng ví token, nên KHÔNG được sinh kho ở đây.
            // Trước: kho cạn ⇒ gọi AI ngay khi mở trang; AI lỗi ⇒ chủ đề biến mất khỏi trang, và nếu mọi chủ đề đều
            // vậy thì trang báo "Hôm nay không có chủ đề nào đến hạn" — sai sự thật.
            var kq = await StartCheckAsync(ca, ct, allowAi: false);
            if (kq.IsSuccess && kq.Data is { Count: > 0 } cau) nhom.Add(new DueGroup(CaseInfo.From(ca), cau));
            else if (kq.StatusCode == NeedsPoolStatus) canSinh.Add(CaseInfo.From(ca));
        }
        // XEN KẼ: câu 1 của chủ đề A, câu 1 của B, câu 2 của A… — buộc người học nhận ra "câu này thuộc chủ đề nào"
        // trước khi trả lời (luyện xen kẽ), thay vì làm liền một mạch một chủ đề.
        var xen = new List<DueItem>();
        var dai = nhom.Count == 0 ? 0 : nhom.Max(g => g.Items.Count);
        for (var i = 0; i < dai; i++)
            foreach (var g in nhom)
                if (i < g.Items.Count) xen.Add(new DueItem(g.Case, g.Items[i]));
        return new DuePage(nhom, xen, canSinh);
    }

    /// <summary>
    /// 🆕 (2026-12-22, đợt 56) Nút "Soạn câu kiểm" của trang kiểm trễ: sinh thêm câu cho mọi ca đến hạn mà kho đã cạn.
    /// Gọi từ action POST có [EnableRateLimiting("ai")] ⇒ qua cổng ví token và hạn mức như mọi lượt AI khác.
    /// Ca nào kho còn đủ thì EnsurePoolAsync trả true ngay, không tốn lượt AI.
    /// </summary>
    public async Task<(int Ok, int Failed)> PrepareDueAsync(Guid userId, CancellationToken ct)
    {
        int ok = 0, hong = 0;
        foreach (var ca in await DueCasesAsync(userId, ct))
        {
            if (await CoDuCauChuaGapAsync(ca, RemediationPolicy.DelayedCheckSize, ct)) continue;
            if (await EnsurePoolAsync(ca, ct, RemediationPolicy.DelayedCheckSize)) ok++; else hong++;
        }
        return (ok, hong);
    }

    public sealed record DueResult(Guid CaseId, string Topic, bool Passed, string Title, string Message, int Correct, int Total);

    /// <summary>Nộp lượt kiểm trễ trộn nhiều chủ đề: tách câu trả lời theo từng ca rồi chấm từng ca.</summary>
    public async Task<Result<List<DueResult>>> SubmitDueAsync(Guid userId, IReadOnlyDictionary<Guid, string>? answers, int seconds, CancellationToken ct)
    {
        var ketQua = new List<DueResult>();
        var cacCa = await DueCasesAsync(userId, ct);
        // Cùng lý do với SubmitCheckAsync: nộp trắng cả trang là bấm nhầm, chấm thì MỌI chủ đề cùng trượt kiểm trễ.
        // (🔧 đợt 44: xét theo GIÁ TRỊ của các câu đang chờ, không theo số khoá — xem ChuaTraLoiGi.)
        var moiCauDangCho = cacCa.SelectMany(c => DocDangCho(c.PendingCheckJson)).ToList();
        if (moiCauDangCho.Count > 0 && ChuaTraLoiGi(answers, moiCauDangCho))
            return Result<List<DueResult>>.Failure(ChuaTraLoiCauNao, 400);
        // Tính TRƯỚC vòng lặp: nộp xong một ca thì PendingCheckJson của ca đó bị xoá.
        // Thời gian chia theo số câu của từng chủ đề — chỉ để ghi nhận, không ảnh hưởng chấm.
        var tong = Math.Max(1, cacCa.Sum(c => DocDangCho(c.PendingCheckJson).Count));
        foreach (var ca in cacCa)
        {
            var cau = DocDangCho(ca.PendingCheckJson);
            if (cau.Count == 0) continue;
            var phan = cau.ToDictionary(q => q, q => answers != null && answers.TryGetValue(q, out var v) ? v : "");
            var kq = await ChamLuotKiemAsync(ca, phan, Math.Max(1, seconds * cau.Count / tong), chanNopTrang: false, ct);
            if (kq.IsSuccess && kq.Data is { } d)
                ketQua.Add(new DueResult(ca.Id, ca.Topic, d.Outcome.Passed, d.Outcome.Title, d.Outcome.Message,
                    d.Review.Count(r => r.Correct), d.Review.Count));
        }
        return ketQua.Count == 0
            ? Result<List<DueResult>>.Failure("Không có lượt kiểm nào đang chờ.", 400)
            : Result<List<DueResult>>.Success(ketQua);
    }

    /// <summary>Các câu kiểm trễ ĐẾN HẠN của mọi ca, XEN KẼ giữa các chủ đề (luyện xen kẽ — Rohrer & Taylor 2007).</summary>
    public async Task<List<WeaknessCase>> DueCasesAsync(Guid userId, CancellationToken ct)
    {
        var bay = DateTime.UtcNow;
        var datTam = (int)RemediationPolicy.Stage.DatTam;
        return (await _uow.WeaknessCases.FindAsync(c => c.UserId == userId && c.Stage == datTam && c.NextCheckAt != null && c.NextCheckAt <= bay, ct))
            .OrderBy(c => c.NextCheckAt).ToList();
    }
}
