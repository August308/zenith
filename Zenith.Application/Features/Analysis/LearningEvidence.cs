using System.Runtime.CompilerServices;
using System.Text.Json;
using Zenith.Application.Features.Quizzes;
using Zenith.Application.Features.Quizzes.Commands;
using Zenith.Domain.Entities;
using Zenith.Domain.Enums;

namespace Zenith.Application.Features.Analysis;

/// <summary>
/// 🆕 (2026-11-30, đợt 46) LỚP BẰNG CHỨNG HỌC — MỘT nơi duy nhất biến lượt làm bài thành "lần gặp câu hỏi". Hàm thuần.
///
/// ━━ VÌ SAO CẦN MỘT LỚP RIÊNG ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
/// Trước đợt này, báo cáo điểm yếu, chẩn đoán 6 yếu tố và job hiệu chuẩn độ khó mỗi nơi tự đọc AnswersJson của MỌI
/// lượt rồi coi mỗi câu trả lời là một bằng chứng độc lập. Ba hệ quả, cả ba đã đo được bằng số:
///   • Nộp lại cả bài ngay sau khi xem đáp án: 4/10 (yếu) → thêm 10/10 → 70% "hết yếu" chỉ sau một cú bấm.
///   • "Làm lại câu sai" tạo BẢN SAO mang Id mới ⇒ lần làm lại được đếm như câu chưa từng gặp.
///   • Thử thách hằng ngày và đề thi thử cũng là bản sao câu người học đã gặp.
/// Chính AttemptScoring đã ghi "lượt đầu là lượt DUY NHẤT phản ánh hiểu biết thật", và RemediationPolicy trích lời
/// August "làm lại cùng câu đo TRÍ NHỚ ĐÁP ÁN" — nhưng phần ước lượng lại không áp dụng điều đó.
///
/// ━━ LUẬT ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
///   1. Mỗi câu quy về CÂU GỐC: SourceQuestionId nếu có; bản sao cũ (trước đợt này, không có cột đó) của bài làm lại /
///      thử thách / thi thử được ghép với câu người học đã gặp có CÙNG nội dung và đáp án; còn lại câu gốc là chính nó.
///      Chỉ ghép theo nội dung ở ba loại bài sao chép — bài thường do AI sinh mới có thể trùng câu chữ một cách tình cờ.
///   2. Đếm lần gặp theo câu gốc, theo thời gian: lần 1 là BẰNG CHỨNG HIỂU BIẾT (đi vào ước lượng mức nắm, IRT,
///      hiệu chuẩn độ khó); lần 2+ là bằng chứng TRÍ NHỚ (đi vào "thuộc đáp án", "lung lay", mô hình quên).
///   3. Lần gặp lại trong vòng một ngày (thường là ngay sau khi trang Kết quả vừa hiện đáp án) không là bằng chứng gì.
/// Câu "không được hỏi" trong bài thích ứng vẫn bị bỏ như cũ (AttemptScoring.ShouldDiagnose).
///
/// ━━ HIỆU NĂNG ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
/// <see cref="For"/> nhớ kết quả theo ĐÚNG đối tượng danh sách lượt làm bài. Kho lượt làm bài đã được RequestReadCache
/// nhớ theo request (cùng một danh sách cho mọi nơi trong request), nên trang Phân tích — vốn gọi báo cáo, hồ sơ,
/// kế hoạch học — chỉ đọc JSON và dựng bằng chứng MỘT lần. Khi request ghi dữ liệu, kho trả danh sách mới ⇒ tự tính lại.
/// </summary>
public static class LearningEvidence
{
    /// <summary>Loại lượt làm bài. Cờ bit vì một lượt có thể vừa là bài làm lại vừa là lần nộp lại.</summary>
    [Flags]
    public enum AttemptKind
    {
        Thuong = 0,
        LamLai = 1,     // bài "Làm lại câu sai" (bản sao các câu vừa sai)
        NopLai = 2,     // nộp lại một quiz đã từng nộp
        KhoChua = 4,    // lượt kiểm của vòng chữa điểm yếu (câu MỚI, nhưng là bài kiểm có chủ đích)
        ThiThu = 8,     // đề thi thử (bản sao câu trong kho)
        ThuThach = 16,  // thử thách hằng ngày (bản sao câu trong kho)
    }

    /// <summary>Tiêu đề kho câu của vòng chữa (RemediationService tạo, IsActive = false).</summary>
    public const string PoolTitlePrefix = "Kho chữa: ";

    /// <summary>Lần gặp lại cách lần trước dưới ngần này ngày ⇒ coi là "vừa xem đáp án xong", không là bằng chứng.</summary>
    public const double SameDayRepeatDays = 1.0;

    // Thời gian ĐỌC tối thiểu của một câu: dưới mức này thì người làm không thể đã đọc hết đề và các phương án.
    // 0,12 giây mỗi từ ≈ 500 từ/phút — mức lướt rất nhanh, cố ý rộng tay: mục đích là bắt "bấm bừa không đọc", tuyệt
    // đối không gắn nhãn oan người đọc nhanh (xem ResponseDiagnosis). Kẹp 1,5–6 giây (ngưỡng NT10 của Wise & Ma 2012
    // cho bài trắc nghiệm máy tính rơi vào khoảng này).
    public const double ReadSecondsPerWord = 0.12;
    public const double MinReadSeconds = 1.5;
    public const double MaxReadSeconds = 6.0;

    /// <summary>Một lần gặp một câu hỏi.</summary>
    public sealed record Item(
        Guid AttemptId, Guid QuizId, Guid QuestionId, Guid RootQuestionId,
        string Topic, QuestionType Type, string? Chosen, string CorrectAnswer, bool Correct, bool Answered,
        double Difficulty, double Chance, double? Seconds, double ReadSeconds,
        DateTime AtUtc, Guid? DocumentId, string QuestionText,
        int Exposure, double? DaysSincePrevious, bool? PreviousCorrect,
        AttemptKind Kind, bool? Confident, string? MisconceptionTag, bool AttemptRapid = false)
    {
        /// <summary>Lần ĐẦU gặp câu (gốc) này — bằng chứng duy nhất về hiểu biết.</summary>
        public bool IsFirstExposure => Exposure == 1;

        /// <summary>Gặp lại trong vòng một ngày — thường ngay sau khi xem đáp án: không là bằng chứng gì.</summary>
        public bool IsSameDayRepeat => Exposure > 1 && DaysSincePrevious is < SameDayRepeatDays;

        /// <summary>Gặp lại sau ≥ 1 ngày — bằng chứng về TRÍ NHỚ (mô hình quên, lung lay, thuộc đáp án).</summary>
        public bool IsDelayedRepeat => Exposure > 1 && !IsSameDayRepeat;

        /// <summary>
        /// Trả lời nhanh hơn thời gian tối thiểu để đọc đề. Lượt cũ không có số liệu từng câu thì xét theo CẢ LƯỢT
        /// (<paramref name="AttemptRapid"/>): thời gian trung bình mỗi câu dưới thời gian đọc trung bình mỗi câu.
        /// </summary>
        public bool IsRapid => Answered && (Seconds is > 0 ? Seconds.Value < ReadSeconds : AttemptRapid);

        /// <summary>
        /// Sức nặng bằng chứng (MasteryEstimate.Response.Evidence): câu trả lời nhanh hơn thời gian đọc đề, hoặc câu đúng mà
        /// người học tự báo "phân vân", tính 0,5. Không phạt — chỉ nói ít hơn (xem ResponseDiagnosis, lớp ⑤).
        /// </summary>
        public double EvidenceWeight => IsRapid || (Correct && Confident == false) ? 0.5 : 1.0;
    }

    /// <summary>Tóm tắt một lượt làm bài (dùng cho các luật theo chuỗi điểm).</summary>
    public sealed record AttemptInfo(Guid AttemptId, Guid QuizId, DateTime AtUtc, int Score, int TimeTakenSeconds,
        AttemptKind Kind, int ItemCount, double MeanReadSeconds)
    {
        /// <summary>
        /// Lượt ĐẦU của một bài thường (gồm cả thi thử, thử thách) — chuỗi điểm (trượt liên tiếp, xu hướng, chững) chỉ
        /// xét những lượt này. Điểm của bài làm lại / lần nộp lại phản ánh đáp án vừa xem, còn lượt kiểm của vòng chữa là
        /// bài kiểm nhỏ có chủ đích — chen chúng vào chuỗi thì che mất (hoặc bịa ra) một xu hướng.
        /// </summary>
        public bool CountsForScoreChain => (Kind & (AttemptKind.LamLai | AttemptKind.NopLai | AttemptKind.KhoChua)) == 0;
    }

    /// <summary>Toàn bộ bằng chứng của một người học.</summary>
    public sealed record Set(IReadOnlyList<Item> Items, IReadOnlyList<AttemptInfo> AttemptsDesc)
    {
        public static readonly Set Empty = new(Array.Empty<Item>(), Array.Empty<AttemptInfo>());
        public IEnumerable<Item> FirstExposures => Items.Where(i => i.IsFirstExposure);
    }

    private sealed record Memo(long Signature, Set Value);
    private static readonly ConditionalWeakTable<object, Memo> Nho = new();

    /// <summary>
    /// Bằng chứng của danh sách lượt làm bài này — tính một lần cho mỗi đối tượng danh sách (xem đầu lớp). Kèm chữ ký nội
    /// dung (Id, thời điểm, độ dài JSON của từng lượt) để một danh sách bị sửa tại chỗ (thêm lượt vào cùng List) không trả
    /// về kết quả cũ.
    /// </summary>
    public static Set For(IReadOnlyList<QuizAttempt>? attempts)
    {
        if (attempts is null || attempts.Count == 0) return Set.Empty;
        var ky = SignatureOf(attempts);
        if (Nho.TryGetValue(attempts, out var m) && m.Signature == ky) return m.Value;
        var v = Build(attempts);
        Nho.AddOrUpdate(attempts, new Memo(ky, v));
        return v;
    }

    /// <summary>Chữ ký rẻ của nội dung danh sách lượt làm bài (O(n), không đọc JSON).</summary>
    public static long SignatureOf(IReadOnlyList<QuizAttempt> attempts)
    {
        unchecked
        {
            long h = attempts.Count;
            foreach (var a in attempts)
            {
                h = h * 31 + a.Id.GetHashCode();
                h = h * 31 + a.CompletedAt.Ticks;
                h = h * 31 + (a.AnswersJson?.Length ?? 0) + 7L * (a.ConfidenceJson?.Length ?? 0);
                h = h * 31 + (a.Quiz?.Questions?.Count ?? 0);
            }
            return h;
        }
    }

    /// <summary>Dựng bằng chứng (không nhớ). Lượt làm bài có thể theo thứ tự bất kỳ.</summary>
    public static Set Build(IReadOnlyList<QuizAttempt>? attempts)
    {
        if (attempts is null || attempts.Count == 0) return Set.Empty;
        var tang = attempts.Where(a => a.Quiz is not null).OrderBy(a => a.CompletedAt).ThenBy(a => a.Id).ToList();
        var bangChuDe = TopicCanonicalizer.BuildMap(tang.SelectMany(a => a.Quiz.Questions).Select(q => q.Topic));

        var items = new List<Item>();
        var infos = new List<AttemptInfo>();
        var daGapQuiz = new HashSet<Guid>();
        var gocTheoNoiDung = new Dictionary<string, Guid>(StringComparer.Ordinal);
        var lanGap = new Dictionary<Guid, (int Count, DateTime At, bool Correct)>();

        foreach (var luot in tang)
        {
            var quiz = luot.Quiz;
            var loai = KindOf(quiz, daGapQuiz.Contains(luot.QuizId));
            daGapQuiz.Add(luot.QuizId);
            var laBanSao = (loai & (AttemptKind.LamLai | AttemptKind.ThuThach | AttemptKind.ThiThu)) != 0;

            var traLoi = Doc<Dictionary<Guid, string>>(luot.AnswersJson) ?? new();
            var thoiGian = Doc<Dictionary<Guid, double>>(luot.QuestionTimingsJson) ?? new();
            var chacChan = Doc<Dictionary<Guid, int>>(luot.ConfidenceJson) ?? new();
            var soCau = 0; var tongDoc = 0.0;
            var batDau = items.Count;

            foreach (var q in quiz.Questions.OrderBy(q => q.OrderIndex).ThenBy(q => q.Id))
            {
                var daTraLoi = traLoi.TryGetValue(q.Id, out var chon);
                if (!AttemptScoring.ShouldDiagnose(quiz.IsAdaptive, daTraLoi, luot.RanOutOfTime)) continue;

                var khoaNoiDung = KhoaNoiDung(q);
                var goc = q.SourceQuestionId
                          ?? (laBanSao && gocTheoNoiDung.TryGetValue(khoaNoiDung, out var g) ? g : q.Id);
                gocTheoNoiDung.TryAdd(khoaNoiDung, goc);

                var dung = AnswerMatcher.IsCorrect(q.Type, chon, q.CorrectAnswer);
                int lan; double? cach = null; bool? dungTruoc = null;
                if (lanGap.TryGetValue(goc, out var truoc))
                {
                    lan = truoc.Count + 1;
                    cach = Math.Max(0, (luot.CompletedAt - truoc.At).TotalDays);
                    dungTruoc = truoc.Correct;
                }
                else lan = 1;
                lanGap[goc] = (lan, luot.CompletedAt, dung);

                var phuongAn = DocPhuongAn(q.OptionsJson);
                var doc = ReadSecondsOf(q.Content, phuongAn);
                double? giay = thoiGian.TryGetValue(q.Id, out var ms) && ms > 0 ? ms / 1000.0 : null;
                bool? chac = chacChan.TryGetValue(q.Id, out var c) ? c == 1 : null;
                var nhan = !dung && daTraLoi ? DistractorNotes.TagFor(q.DistractorNotesJson, chon) : null;

                items.Add(new Item(luot.Id, luot.QuizId, q.Id, goc,
                    TopicCanonicalizer.Canonical(bangChuDe, q.Topic), q.Type, chon, q.CorrectAnswer, dung, daTraLoi,
                    AbilityEstimator.DifficultyOf(q), ChanceOf(q.Type, phuongAn.Count), giay, doc,
                    luot.CompletedAt, quiz.DocumentId, q.Content,
                    lan, cach, dungTruoc, loai, chac, nhan));
                soCau++; tongDoc += doc;
            }

            var docTb = soCau > 0 ? tongDoc / soCau : MinReadSeconds;
            // Lượt không có số liệu thời gian từng câu (lượt cũ, hoặc trình duyệt không gửi): xét theo cả lượt.
            if (thoiGian.Count == 0 && soCau > 0 && luot.TimeTakenSeconds > 0 && (double)luot.TimeTakenSeconds / soCau < docTb)
                for (var i = batDau; i < items.Count; i++) items[i] = items[i] with { AttemptRapid = true };

            infos.Add(new AttemptInfo(luot.Id, luot.QuizId, luot.CompletedAt, luot.Score, luot.TimeTakenSeconds, loai,
                soCau, docTb));
        }

        infos.Reverse();   // mới nhất trước — khớp thứ tự của IQuizRepository.GetAllAttemptsByUserAsync
        return new Set(items, infos);
    }

    /// <summary>Loại của một lượt, xét từ quiz và việc người học đã nộp quiz này trước đó hay chưa.</summary>
    public static AttemptKind KindOf(Quiz quiz, bool submittedBefore)
    {
        var k = AttemptKind.Thuong;
        var ten = quiz.Title ?? string.Empty;
        if (quiz.RetryOfAttemptId.HasValue || ten.StartsWith(CreateRetryQuizCommandHandler.TitlePrefix, StringComparison.Ordinal))
            k |= AttemptKind.LamLai;
        if (!quiz.IsActive && ten.StartsWith(PoolTitlePrefix, StringComparison.Ordinal)) k |= AttemptKind.KhoChua;
        if (quiz.IsMockExam) k |= AttemptKind.ThiThu;
        if (ten.StartsWith(DailyChallengeRules.TitlePrefix, StringComparison.Ordinal)) k |= AttemptKind.ThuThach;
        if (submittedBefore) k |= AttemptKind.NopLai;
        return k;
    }

    /// <summary>
    /// Thời gian đọc tối thiểu (giây) của một câu: số từ của đề và các phương án × <see cref="ReadSecondsPerWord"/>,
    /// kẹp trong [<see cref="MinReadSeconds"/>, <see cref="MaxReadSeconds"/>].
    /// </summary>
    public static double ReadSecondsOf(string? content, IReadOnlyList<string>? options)
    {
        var tu = DemTu(content) + (options?.Sum(o => DemTu(DistractorNotes.StripLetter(o))) ?? 0);
        return Math.Clamp(tu * ReadSecondsPerWord, MinReadSeconds, MaxReadSeconds);
    }

    /// <summary>Xác suất ĐOÁN TRÚNG: điền khuyết 0, Đúng/Sai 0,5, trắc nghiệm 1/k (không đọc được phương án ⇒ giả định 4).</summary>
    public static double ChanceOf(QuestionType type, int optionCount) => type switch
    {
        QuestionType.FillInBlank => 0,
        QuestionType.TrueFalse => 0.5,
        _ => MasteryEstimate.ChanceFromOptionCount(optionCount >= 2 ? optionCount : 4),
    };

    public static List<string> DocPhuongAn(string? optionsJson)
    {
        if (string.IsNullOrWhiteSpace(optionsJson)) return new List<string>();
        try { return JsonSerializer.Deserialize<List<string>>(optionsJson) ?? new List<string>(); }
        catch (JsonException) { return new List<string>(); }
    }

    private static string KhoaNoiDung(Question q)
        => AnswerMatcher.Normalize(q.Content) + "\u0001" + DistractorNotes.Key(q.CorrectAnswer);

    private static int DemTu(string? s) => string.IsNullOrWhiteSpace(s) ? 0 : s.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Length;

    private static T? Doc<T>(string? json) where T : class
    {
        if (string.IsNullOrWhiteSpace(json)) return null;
        try { return JsonSerializer.Deserialize<T>(json); }
        catch (JsonException) { return null; }
        catch (NotSupportedException) { return null; }
    }
}
