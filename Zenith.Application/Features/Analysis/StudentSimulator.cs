using System.Text.Json;
using Zenith.Application.Features.Quizzes.Commands;
using Zenith.Domain.Entities;
using Zenith.Domain.Enums;

namespace Zenith.Application.Features.Analysis;

/// <summary>
/// 🆕 (2026-11-30, đợt 46) HỌC SINH MÔ PHỎNG — sinh lượt làm bài GIẢ nhưng đi đúng đường dữ liệu thật (Quiz, Question,
/// AnswersJson, QuestionTimingsJson, bài "Làm lại câu sai" mang SourceQuestionId) để kiểm toàn bộ dây chuyền phân tích
/// điểm yếu trên một SỰ THẬT ĐÃ BIẾT. Hàm thuần, tất định theo hạt giống.
///
/// ━━ VÌ SAO ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
/// Dữ liệu thật không có đáp án đúng cho câu hỏi "em này THẬT SỰ nắm chủ đề bao nhiêu" — nên không thể đo một ước lượng
/// sai bao nhiêu chỉ từ dữ liệu thật. Mô phỏng thì biết: mỗi học sinh có mức nắm THẬT cho từng chủ đề, rồi làm bài theo
/// mô hình "biết thì đúng, không biết thì đoán". Năm kiểu học sinh, mỗi kiểu là một ca từng làm hệ thống kết luận sai:
///   Steady        học đều, mức nắm khác nhau theo chủ đề — ước lượng phải gần mức thật.
///   Guesser       bấm bừa nhanh hơn thời gian đọc đề — phải bị phát hiện đoán.
///   FastExpert    giỏi và làm NHANH (vẫn đủ thời gian đọc) — tuyệt đối KHÔNG được gắn nhãn đoán.
///   RetakeAbuser  yếu, nhưng làm lại câu sai ngay sau khi xem đáp án (đúng hết) — không được "hết yếu".
///   Forgetter     từng vững rồi nghỉ dài, quay lại sai nhiều — phải nhận ra quên.
/// Kết quả dùng ở test (WeaknessEvidenceTests) và ở trang quản trị Đánh giá mô hình (AdminModelEval).
/// </summary>
public static class StudentSimulator
{
    public enum Kind { Steady = 0, Guesser = 1, FastExpert = 2, RetakeAbuser = 3, Forgetter = 4 }

    public static readonly string[] Topics = { "Khoá chính", "Chuẩn hoá", "Giao dịch", "Chỉ mục" };

    /// <summary>Một học sinh mô phỏng: kiểu, mức nắm THẬT theo chủ đề (0–1, sau khi trừ may rủi), lượt làm bài mới nhất trước.</summary>
    public sealed record Student(Kind Kind, int Seed, IReadOnlyDictionary<string, double> TrueMastery, List<QuizAttempt> AttemptsDesc);

    public static Student Generate(Kind kind, int seed, DateTime nowUtc, int quizzes = 8, int questionsPerTopic = 3)
    {
        var rng = new Random(seed);
        var that = kind switch
        {
            Kind.FastExpert => Topics.ToDictionary(t => t, _ => 0.92),
            Kind.Guesser => Topics.ToDictionary(t => t, _ => 0.2),
            Kind.RetakeAbuser => Topics.Select((t, i) => (t, i)).ToDictionary(x => x.t, x => x.i == 0 ? 0.15 : 0.8),
            Kind.Forgetter => Topics.ToDictionary(t => t, _ => 0.9),
            _ => new Dictionary<string, double> { [Topics[0]] = 0.85, [Topics[1]] = 0.6, [Topics[2]] = 0.3, [Topics[3]] = 0.75 },
        };

        var luot = new List<QuizAttempt>();
        for (var k = 0; k < quizzes; k++)
        {
            // Bài cách nhau một ngày, bài cuối kết thúc gần "bây giờ". Kiểu Quên: nửa đầu cách đây ~30 ngày, nửa sau gần đây.
            var ngayTruoc = kind == Kind.Forgetter
                ? (k < quizzes / 2 ? 40 - k : quizzes - k)
                : quizzes - k;
            var luc = nowUtc.AddDays(-ngayTruoc).AddHours(-2);
            // Kiểu Quên: sau khoảng nghỉ dài, phần "biết" tụt mạnh (mức nắm hiệu dụng còn ~25%).
            double MucNam(string t) => kind == Kind.Forgetter && k >= quizzes / 2 ? 0.25 : that[t];

            var (quiz, answers, timings) = TaoBai(rng, $"Bài mô phỏng {k + 1}", null, Topics, questionsPerTopic, MucNam, kind);
            var a = TaoLuot(quiz, answers, timings, luc);
            luot.Add(a);

            // Kiểu làm lại: mở "Làm lại câu sai" ngay sau khi xem đáp án và chọn đúng hết (đáp án vừa nhìn thấy).
            if (kind == Kind.RetakeAbuser)
            {
                var sai = quiz.Questions.Where(q => answers[q.Id] != q.CorrectAnswer).ToList();
                if (sai.Count > 0)
                {
                    var lai = new Quiz { Title = CreateRetryQuizCommandHandler.TitlePrefix + quiz.Title, IsActive = true, RetryOfAttemptId = a.Id };
                    var dapAn = new Dictionary<Guid, string>();
                    var gio = new Dictionary<Guid, double>();
                    foreach (var (q, i) in sai.Select((q, i) => (q, i)))
                    {
                        var c = new Question
                        {
                            QuizId = lai.Id, Type = q.Type, Content = q.Content, OptionsJson = q.OptionsJson, CorrectAnswer = q.CorrectAnswer,
                            Topic = q.Topic, DifficultyLevel = q.DifficultyLevel, OrderIndex = i, SourceQuestionId = q.Id,
                        };
                        lai.Questions.Add(c);
                        dapAn[c.Id] = c.CorrectAnswer;
                        gio[c.Id] = 4000 + rng.Next(3000);
                    }
                    lai.TotalQuestions = lai.Questions.Count;
                    luot.Add(TaoLuot(lai, dapAn, gio, luc.AddMinutes(10)));
                }
            }
        }

        // Mức nắm THẬT trả về là mức HIỆN TẠI — với kiểu Quên là mức sau khoảng nghỉ, vì đó là điều phân tích phải nói ra.
        var hienTai = kind == Kind.Forgetter ? Topics.ToDictionary(t => t, _ => 0.25) : that;
        return new Student(kind, seed, hienTai, luot.OrderByDescending(a => a.CompletedAt).ToList());
    }

    /// <summary>Một lớp mô phỏng: <paramref name="each"/> học sinh mỗi kiểu, hạt giống liên tiếp.</summary>
    public static List<Student> Cohort(int each, DateTime nowUtc, int seed = 46)
    {
        var ds = new List<Student>();
        foreach (var k in Enum.GetValues<Kind>())
            for (var i = 0; i < each; i++)
                ds.Add(Generate(k, seed + 1000 * (int)k + i, nowUtc));
        return ds;
    }

    /// <summary>Kết quả kiểm một kiểu học sinh qua toàn bộ dây chuyền (BuildReport + chẩn đoán).</summary>
    /// <param name="Students">Số lần kiểm (với Steady: số CHỦ ĐỀ, vì kỳ vọng xét từng chủ đề).</param>
    /// <param name="Target">Tỉ lệ đạt tối thiểu — 1,0 cho kết luận phải luôn đúng; 0,9 cho độ phủ khoảng tin cậy 95%.</param>
    public sealed record ScenarioResult(Kind Kind, int Students, int Passed, string Expectation, double? MeanAbsError, double Target = 1.0)
    {
        public bool IsOk => Passed >= Math.Ceiling(Target * Students - 1e-9);
    }

    /// <summary>
    /// Chạy mỗi kiểu <paramref name="each"/> học sinh qua dây chuyền thật và đếm số em được kết luận ĐÚNG theo kỳ vọng của
    /// kiểu đó. Đây là bảng "mô hình có nói đúng sự thật đã biết không" ở trang quản trị.
    /// </summary>
    public static List<ScenarioResult> RunScenarios(int each, DateTime nowUtc, int seed = 46)
    {
        var kq = new List<ScenarioResult>();
        foreach (var k in Enum.GetValues<Kind>())
        {
            var dat = 0; var lan = 0; var sai = new List<double>();
            for (var i = 0; i < each; i++)
            {
                var hs = Generate(k, seed + 1000 * (int)k + i, nowUtc);
                var r = Queries.GetWeaknessReportQueryHandler.BuildReport(hs.AttemptsDesc, nowUtc);
                foreach (var t in r.TopicStats) sai.Add(Math.Abs(t.AdjustedPercent - hs.TrueMastery[t.Topic] * 100));
                if (k == Kind.Steady)
                {
                    // Học đều: kỳ vọng là mức thật nằm TRONG khoảng tin cậy 95% — xét từng chủ đề. Không đòi "lệch dưới N
                    // điểm": với 24 câu trắc nghiệm, độ lệch chuẩn của ước lượng đã ~14 điểm, đòi chặt hơn là đòi bịa.
                    foreach (var t in r.TopicStats)
                    {
                        lan++;
                        var that = hs.TrueMastery[t.Topic] * 100;
                        if (that >= t.LowerBound - 0.5 && that <= t.UpperBound + 0.5) dat++;
                    }
                    continue;
                }
                lan++;
                var ok = k switch
                {
                    Kind.Guesser => r.PatternsDetected.Contains("IsSuspectedGuessing"),
                    Kind.FastExpert => !r.PatternsDetected.Contains("IsSuspectedGuessing") && r.TopicStats.All(t => !t.NeedsWork),
                    Kind.RetakeAbuser => r.TopicStats.Single(t => t.Topic == Topics[0]).NeedsWork,
                    Kind.Forgetter => WeaknessDiagnosis.Diagnose(Remediation.WeaknessData.FromAttempts(hs.AttemptsDesc), null, nowUtc)
                                        .Any(d => d.Factors.Any(f => f.Factor == WeaknessDiagnosis.Factor.Quen)),
                    _ => true,
                };
                if (ok) dat++;
            }
            kq.Add(new ScenarioResult(k, lan, dat, k switch
            {
                Kind.Guesser => "Bị phát hiện đoán bừa",
                Kind.FastExpert => "KHÔNG bị gắn đoán bừa, không chủ đề nào bị gọi là yếu",
                Kind.RetakeAbuser => "Chủ đề yếu VẪN là yếu dù làm lại câu sai đúng hết",
                Kind.Forgetter => "Nhận ra yếu tố Quên",
                _ => "Mức thật nằm trong khoảng tin cậy 95% (≥ 90% số chủ đề)",
            }, sai.Count > 0 ? Math.Round(sai.Average(), 1) : null, k == Kind.Steady ? 0.9 : 1.0));
        }
        return kq;
    }

    // ── Phụ trợ ───────────────────────────────────────────────────────────────────────────────────

    private static (Quiz Quiz, Dictionary<Guid, string> Answers, Dictionary<Guid, double> TimingsMs) TaoBai(
        Random rng, string title, Guid? retryOf, IReadOnlyList<string> topics, int perTopic, Func<string, double> mucNam, Kind kind)
    {
        var quiz = new Quiz { Title = title, IsActive = true, RetryOfAttemptId = retryOf };
        var answers = new Dictionary<Guid, string>();
        var timings = new Dictionary<Guid, double>();
        var idx = 0;
        foreach (var t in topics)
        {
            for (var i = 0; i < perTopic; i++)
            {
                var phuongAn = new[] { "A. phương án một", "B. phương án hai", "C. phương án ba", "D. phương án bốn" };
                var dung = phuongAn[rng.Next(4)];
                var q = new Question
                {
                    QuizId = quiz.Id, Type = QuestionType.MultipleChoice, Topic = t, OrderIndex = idx++,
                    // ~15 từ đề + 4 phương án × 3 từ ⇒ thời gian đọc tối thiểu ≈ 3,2 giây (LearningEvidence.ReadSecondsOf).
                    Content = $"{t} — {title}, câu {i + 1}: khái niệm nào được mô tả đúng?",
                    OptionsJson = JsonSerializer.Serialize(phuongAn), CorrectAnswer = dung, DifficultyLevel = 2,
                };
                quiz.Questions.Add(q);

                var biet = rng.NextDouble() < mucNam(t);
                string chon;
                // Người đoán không đọc đề nên không dùng được cả phần đã biết: chọn ngẫu nhiên hoàn toàn (đúng 25%).
                if (kind == Kind.Guesser) chon = phuongAn[rng.Next(4)];
                else chon = biet ? dung : phuongAn[rng.Next(4)];
                answers[q.Id] = chon;

                // Thời gian (giây): người đoán 0,6–1,4 s (dưới thời gian đọc); người giỏi nhanh 4–6,5 s (vẫn đủ đọc, nhưng
                // nhanh gấp đôi–ba nhịp thường — đúng ca từng bị gắn "có thể là may");
                // còn lại log-chuẩn quanh 12 s (biết) / 20 s (không biết).
                var giay = kind switch
                {
                    Kind.Guesser => 0.6 + rng.NextDouble() * 0.8,
                    Kind.FastExpert => 4.0 + rng.NextDouble() * 2.5,
                    _ => Math.Exp(Math.Log(biet ? 12 : 20) + 0.35 * ChuanTac(rng)),
                };
                timings[q.Id] = Math.Round(giay * 1000);
            }
        }
        quiz.TotalQuestions = quiz.Questions.Count;
        return (quiz, answers, timings);
    }

    private static QuizAttempt TaoLuot(Quiz quiz, Dictionary<Guid, string> answers, Dictionary<Guid, double> timingsMs, DateTime at)
    {
        var dung = quiz.Questions.Count(q => answers.TryGetValue(q.Id, out var a) && a == q.CorrectAnswer);
        return new QuizAttempt
        {
            QuizId = quiz.Id, Quiz = quiz, CorrectCount = dung, TotalCount = quiz.Questions.Count,
            Score = quiz.Questions.Count == 0 ? 0 : (int)Math.Round(100.0 * dung / quiz.Questions.Count),
            TimeTakenSeconds = (int)Math.Round(timingsMs.Values.Sum() / 1000),
            AnswersJson = JsonSerializer.Serialize(answers), QuestionTimingsJson = JsonSerializer.Serialize(timingsMs),
            CompletedAt = at,
        };
    }

    // Phân phối chuẩn tắc (Box–Muller).
    private static double ChuanTac(Random rng)
    {
        var u1 = 1.0 - rng.NextDouble();
        var u2 = rng.NextDouble();
        return Math.Sqrt(-2.0 * Math.Log(u1)) * Math.Cos(2 * Math.PI * u2);
    }
}
