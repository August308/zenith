using System.Text.Json;
using Xunit;
using Zenith.Application.Common.DTOs.Analysis;
using Zenith.Application.Features.Analysis;
using Zenith.Application.Features.Analysis.Queries;
using Zenith.Application.Features.Quizzes.Commands;
using Zenith.Domain.Entities;
using Zenith.Domain.Enums;

namespace Zenith.Application.Tests;

/// <summary>
/// 🆕 (2026-11-30, đợt 46) Test cho bản hoàn thiện của phân tích điểm yếu: lớp bằng chứng (lần đầu / gặp lại / trong ngày),
/// một thước đo chung (mức "Chưa chắc"), đoán bừa ≠ thành thạo, trí nhớ FSRS theo chủ đề, yếu tố "Thuộc đáp án", hiểu nhầm
/// theo nhãn, dự báo điểm, việc nên làm ngay, đánh giá phát lại và học sinh mô phỏng. Mỗi lỗi đã sửa của đợt này có ít
/// nhất một test viết đúng theo kịch bản đã đo được bằng số.
/// </summary>
public class WeaknessEvidenceTests
{
    private static readonly DateTime Now = DateTime.UtcNow;

    // ── Bộ dựng ───────────────────────────────────────────────────────────────────────────────────

    private static Question Cau(Quiz quiz, string topic, int i, QuestionType type = QuestionType.MultipleChoice, string? content = null)
    {
        var opts = type == QuestionType.TrueFalse ? new[] { "Đúng", "Sai" } : new[] { "A. một", "B. hai", "C. ba", "D. bốn" };
        var q = new Question
        {
            QuizId = quiz.Id, Type = type, Topic = topic, OrderIndex = i,
            Content = content ?? $"{topic} câu {i + 1} hỏi về một khái niệm cụ thể của bài",
            OptionsJson = JsonSerializer.Serialize(opts), CorrectAnswer = opts[0], DifficultyLevel = 2,
        };
        quiz.Questions.Add(q);
        return q;
    }

    private static QuizAttempt Luot(Quiz quiz, DateTime at, Func<Question, string> chon, Func<Question, double>? giayMoiCau = null,
        Func<Question, int?>? doChac = null, int? timeTaken = null)
    {
        var ans = quiz.Questions.ToDictionary(q => q.Id, chon);
        var gio = giayMoiCau is null ? null : quiz.Questions.ToDictionary(q => q.Id, q => giayMoiCau(q) * 1000);
        var chac = doChac is null ? null : quiz.Questions.Where(q => doChac(q).HasValue).ToDictionary(q => q.Id, q => doChac(q)!.Value);
        var dung = quiz.Questions.Count(q => ans[q.Id] == q.CorrectAnswer);
        return new QuizAttempt
        {
            QuizId = quiz.Id, Quiz = quiz, CompletedAt = at, CorrectCount = dung, TotalCount = quiz.Questions.Count,
            Score = quiz.Questions.Count == 0 ? 0 : 100 * dung / quiz.Questions.Count,
            TimeTakenSeconds = timeTaken ?? 300, AnswersJson = JsonSerializer.Serialize(ans),
            QuestionTimingsJson = gio is null ? null : JsonSerializer.Serialize(gio),
            ConfidenceJson = chac is null ? null : JsonSerializer.Serialize(chac),
        };
    }

    private static Quiz Bai(string topic, int n, string title = "Quiz", QuestionType type = QuestionType.MultipleChoice)
    {
        var quiz = new Quiz { Title = title, IsActive = true };
        for (var i = 0; i < n; i++) Cau(quiz, topic, i, type);
        quiz.TotalQuestions = n;
        return quiz;
    }

    private static Quiz BanSaoLamLai(Quiz goc, QuizAttempt luotGoc, bool coSourceId = true)
    {
        var lai = new Quiz { Title = CreateRetryQuizCommandHandler.TitlePrefix + goc.Title, IsActive = true, RetryOfAttemptId = coSourceId ? luotGoc.Id : null };
        foreach (var (q, i) in goc.Questions.Select((q, i) => (q, i)))
            lai.Questions.Add(new Question
            {
                QuizId = lai.Id, Type = q.Type, Content = q.Content, OptionsJson = q.OptionsJson, CorrectAnswer = q.CorrectAnswer,
                Topic = q.Topic, DifficultyLevel = q.DifficultyLevel, OrderIndex = i, SourceQuestionId = coSourceId ? q.Id : null,
            });
        return lai;
    }

    private static string Dung(Question q) => q.CorrectAnswer;
    private static string Sai(Question q) => LearningEvidence.DocPhuongAn(q.OptionsJson).First(o => o != q.CorrectAnswer);
    private static List<QuizAttempt> Giam(params QuizAttempt[] a) => a.OrderByDescending(x => x.CompletedAt).ToList();

    // ── ① Lớp bằng chứng ──────────────────────────────────────────────────────────────────────────

    [Fact]
    public void NopLaiCaBaiNgaySauKhiXemDapAn_KhongLamChuDeHetYeu()
    {
        // Kịch bản đo được trước đợt 46: 4/10 (yếu) → nộp lại ngay 10/10 → 70% "hết yếu" chỉ sau một cú bấm.
        var quiz = Bai("Mạng", 10);
        var lan1 = Luot(quiz, Now.AddHours(-2), q => q.OrderIndex < 4 ? Dung(q) : Sai(q));
        var lan2 = Luot(quiz, Now.AddHours(-1), Dung);

        var bc = LearningEvidence.Build(new[] { lan1, lan2 });
        Assert.Equal(10, bc.Items.Count(i => i.IsFirstExposure));
        Assert.Equal(10, bc.Items.Count(i => i.IsSameDayRepeat));
        Assert.True(bc.AttemptsDesc[0].Kind.HasFlag(LearningEvidence.AttemptKind.NopLai));

        var mang = GetWeaknessReportQueryHandler.BuildReport(Giam(lan1, lan2), Now).TopicStats.Single();
        Assert.Equal(10, mang.TotalQuestions);
        Assert.Equal(4, mang.CorrectCount);
        Assert.Equal(10, mang.IgnoredRepeats);
        Assert.True(mang.NeedsWork, $"vẫn phải là điểm yếu, ước lượng {mang.AdjustedPercent}%");
    }

    [Fact]
    public void BanSaoLamLaiCauSai_QuyVeCauGoc_CaCoSourceIdLanBanCu()
    {
        var goc = Bai("Khoá ngoại", 5);
        var l1 = Luot(goc, Now.AddDays(-3), Sai);
        foreach (var coId in new[] { true, false })
        {
            var lai = BanSaoLamLai(goc, l1, coSourceId: coId);
            var l2 = Luot(lai, Now.AddDays(-3).AddMinutes(5), Dung);
            var bc = LearningEvidence.Build(new[] { l1, l2 });
            Assert.All(bc.Items.Where(i => i.QuizId == lai.Id), i =>
            {
                Assert.Equal(2, i.Exposure);
                Assert.True(i.IsSameDayRepeat);
                Assert.Equal(false, i.PreviousCorrect);
            });
            Assert.True(bc.AttemptsDesc[0].Kind.HasFlag(LearningEvidence.AttemptKind.LamLai));
            Assert.False(bc.AttemptsDesc[0].CountsForScoreChain);
        }
    }

    [Fact]
    public void BaiThuongTrungNoiDungTinhCo_KhongBiGhepNhamThanhLanGapLai()
    {
        // Hai quiz AI sinh có thể trùng câu chữ — chỉ ghép theo nội dung với bài SAO CHÉP (làm lại, thử thách, thi thử).
        var a = Bai("Mạng", 3); var b = Bai("Mạng", 3);
        var bc = LearningEvidence.Build(new[] { Luot(a, Now.AddDays(-2), Dung), Luot(b, Now.AddDays(-1), Sai) });
        Assert.All(bc.Items, i => Assert.True(i.IsFirstExposure));
    }

    [Fact]
    public void GapLaiSauMotNgay_LaBangChungTriNho_KhongVaoMucNam()
    {
        var goc = Bai("Chỉ mục", 4);
        var l1 = Luot(goc, Now.AddDays(-5), Sai);
        var l2 = Luot(BanSaoLamLai(goc, l1), Now.AddDays(-2), Dung);
        var t = GetWeaknessReportQueryHandler.BuildReport(Giam(l1, l2), Now).TopicStats.Single();
        Assert.Equal(4, t.TotalQuestions);
        Assert.Equal(0, t.CorrectCount);
        Assert.Equal(4, t.RepeatAnswers);
        Assert.Equal(4, t.RepeatCorrect);
        Assert.Equal(0, t.IgnoredRepeats);
    }

    [Fact]
    public void ChuoiDiem_BoQuaBaiLamLai_NenVanBatDuocTruotLienTiep()
    {
        // Ba bài dưới 50 điểm, xen giữa là ba bài "làm lại câu sai" 100 điểm. Bản cũ đọc 3 lượt gần nhất (gồm bài làm lại)
        // nên KHÔNG BAO GIỜ thấy chuỗi trượt của người hay bấm làm lại.
        var ds = new List<QuizAttempt>();
        for (var k = 0; k < 3; k++)
        {
            var q = Bai("Mạng", 10, "Bài " + k);
            var l = Luot(q, Now.AddDays(-3 + k), x => x.OrderIndex < 3 ? Dung(x) : Sai(x));
            ds.Add(l);
            ds.Add(Luot(BanSaoLamLai(q, l), l.CompletedAt.AddMinutes(5), Dung));
        }
        var r = GetWeaknessReportQueryHandler.BuildReport(ds.OrderByDescending(a => a.CompletedAt).ToList(), Now);
        Assert.Contains("FailStreak", r.PatternsDetected);
        Assert.Equal(3, r.Evidence.ChainAttempts);
    }

    // ── ② Một thước đo ────────────────────────────────────────────────────────────────────────────

    [Fact]
    public void SauTrenMuoiCau_LaChuaChac_KhongConLaKha()
    {
        // 6/10 trắc nghiệm 4 phương án: ước lượng ~47% (dưới 70) nhưng cận trên ~78% (trên 70) — bản cũ gọi là "Khá" màu
        // xanh, y hệt 10/10.
        var t = GetWeaknessReportQueryHandler.BuildReport(Giam(Luot(Bai("Mạng", 10), Now, q => q.OrderIndex < 6 ? Dung(q) : Sai(q))), Now)
            .TopicStats.Single();
        Assert.Equal("Chưa chắc", t.Level);
        Assert.Equal("blue", t.LevelColor);
        Assert.True(t.NeedsWork);
        Assert.Equal("Tốt", MasteryEstimate.LevelOf(true, 95, 75, 100));
        Assert.Equal("Khá", MasteryEstimate.LevelOf(true, 80, 55, 95));
    }

    [Fact]
    public void ChanDoan_VaRadar_CungMotConSo()
    {
        var l = Luot(Bai("Chuẩn hoá", 8), Now.AddDays(-1), q => q.OrderIndex < 3 ? Dung(q) : Sai(q));
        var bao = GetWeaknessReportQueryHandler.BuildReport(Giam(l), Now).TopicStats.Single();
        var cd = WeaknessDiagnosis.Diagnose(Zenith.Application.Features.Analysis.Remediation.WeaknessData.FromAttempts(Giam(l)), null, Now).Single();
        Assert.Equal(bao.AdjustedPercent, cd.Percent);
        Assert.Equal(bao.NeedsWork, cd.IsWeak);
        Assert.Equal(bao.Level, cd.Level);
    }

    // ── ③ Đoán bừa ≠ thành thạo ───────────────────────────────────────────────────────────────────

    [Fact]
    public void KiemDinhNhiThuc_DungGiaTriTinhTay()
    {
        Assert.Equal(1.0, GuessAnalysis.BinomialUpperTail(10, 0, 0.25), 6);
        Assert.Equal(Math.Pow(0.25, 10), GuessAnalysis.BinomialUpperTail(10, 10, 0.25), 12);
        Assert.InRange(GuessAnalysis.BinomialUpperTail(10, 9, 0.25), 2.9e-5, 3.0e-5);
    }

    [Fact]
    public void NhanhMaDungNhieu_LaThanhThao_NhanhMaDungMucMayRui_LaDoan()
    {
        var gioi = GuessAnalysis.Analyze(Enumerable.Range(0, 10).Select(i => (i != 0, 0.25)));
        Assert.True(gioi.LooksFluent);
        Assert.False(gioi.LooksLikeGuessing);

        var doan = GuessAnalysis.Analyze(Enumerable.Range(0, 10).Select(i => (i < 3, 0.25)));
        Assert.True(doan.LooksLikeGuessing);
        Assert.False(doan.LooksFluent);

        // Ít câu thì không kết luận gì — gắn nhầm "đoán bừa" cho người giỏi đắt hơn bỏ sót một lần.
        Assert.False(GuessAnalysis.Analyze(Enumerable.Range(0, 4).Select(_ => (false, 0.25))).LooksLikeGuessing);
    }

    [Fact]
    public void HocSinhGioiLamNhanh_KhongBiGhiCoTheLaMay()
    {
        // Đúng 10/10; hai câu khó 3 s và 2,6 s, các câu khác ~10 s ⇒ z = −1,81 và −2,09. Bản cũ: "2 câu khó bạn trả lời đúng
        // rất nhanh — có thể là may". Thời gian đọc đề của câu là 2 s, nên cả hai câu đều ĐỦ thời gian đọc.
        var ds = new List<ResponseDiagnosis.Item>();
        for (var i = 0; i < 8; i++) ds.Add(new(true, true, 9 + i * 0.3, 0.0, ReadSeconds: 2));
        ds.Add(new(true, true, 3.0, 1.0, ReadSeconds: 2));
        ds.Add(new(true, true, 2.6, 1.0, ReadSeconds: 2));
        var t = ResponseDiagnosis.Summarize(ResponseDiagnosis.Classify(ds, false));
        Assert.Equal(0, t.LikelyGuessedRight);
        Assert.Equal(2, t.Fluent);
        Assert.Contains("thành thạo", ResponseDiagnosis.Verdict(t));
        Assert.DoesNotContain("may", ResponseDiagnosis.Verdict(t));
    }

    [Fact]
    public void BaiLamLai_KhongKhenThanhThao_CungKhongNghiMay()
    {
        // Làm lại câu vừa xem đáp án: nhanh mà đúng là nhớ đáp án, không phải thành thạo (soát lỗi đợt 46).
        var ds = new List<ResponseDiagnosis.Item>();
        for (var i = 0; i < 8; i++) ds.Add(new(true, true, 9 + i * 0.3, 0.0, ReadSeconds: 2));
        ds.Add(new(true, true, 3.0, 1.0, ReadSeconds: 2));
        ds.Add(new(true, true, 2.6, 1.0, ReadSeconds: 2));
        var t = ResponseDiagnosis.Summarize(ResponseDiagnosis.Classify(ds, false));
        Assert.NotEqual(string.Empty, ResponseDiagnosis.Verdict(t));
        Assert.Equal(string.Empty, ResponseDiagnosis.Verdict(t, repeatedItems: true));

        // Nhận xét về lỗi thật (ẩu, hết giờ…) vẫn giữ ở bài làm lại.
        var au = ResponseDiagnosis.Summarize(new[] { ResponseDiagnosis.Kind.Careless, ResponseDiagnosis.Kind.Careless });
        Assert.Contains("ẩu", ResponseDiagnosis.Verdict(au, repeatedItems: true));
    }

    [Fact]
    public void LamLaiNhanhMaDung_KhongThanhMauNhanhMaChinhXac()
    {
        // Sai hết 10 câu (chậm), rồi "Làm lại câu sai" ngay: bấm 0,8 giây/câu và đúng hết. Bản đầu đợt 46 xét cả lần gặp
        // lại nên báo "Nhanh mà vẫn chính xác — đã thành thạo". Nay chỉ xét câu gặp lần đầu.
        var goc = Bai("Mạng", 10);
        var l1 = Luot(goc, Now.AddHours(-2), Sai, _ => 15);
        var l2 = Luot(BanSaoLamLai(goc, l1), Now.AddHours(-1), Dung, _ => 0.8);
        var r = GetWeaknessReportQueryHandler.BuildReport(Giam(l1, l2), Now);
        Assert.DoesNotContain("FastAndAccurate", r.PatternsDetected);

        // Đối chứng: câu MỚI trả lời nhanh mà đúng hết thì đúng là thành thạo.
        var moi = Luot(Bai("Bảo mật", 10), Now, Dung, _ => 0.8);
        Assert.Contains("FastAndAccurate", GetWeaknessReportQueryHandler.BuildReport(Giam(moi), Now).PatternsDetected);
    }

    [Fact]
    public void TuBaoDoChacChan_DoiKetLuanTungCau()
    {
        var kq = ResponseDiagnosis.Classify(new List<ResponseDiagnosis.Item>
        {
            new(true, true, 8, 0, ReadSeconds: 2, Confident: false),   // đúng mà phân vân ⇒ chưa tính là chắc
            new(false, true, 8, 0, ReadSeconds: 2, Confident: true),   // sai mà chắc ⇒ hiểu nhầm
            new(true, true, 1.0, 1.5, ReadSeconds: 2, Confident: true), // rất nhanh nhưng tự báo chắc ⇒ không nghi đoán
        }, false);
        Assert.Equal(ResponseDiagnosis.Kind.LikelyGuessedRight, kq[0]);
        Assert.Equal(ResponseDiagnosis.Kind.ConfidentlyWrong, kq[1]);
        Assert.NotEqual(ResponseDiagnosis.Kind.LikelyGuessedRight, kq[2]);
    }

    [Fact]
    public void CauNhanhHonThoiGianDoc_TinhNuaSucNang_KhongPhatDiem()
    {
        var quiz = Bai("Mạng", 10);
        var nhanh = Luot(quiz, Now, Dung, _ => 0.8);
        var cham = Luot(Bai("Mạng", 10), Now, Dung, _ => 12);
        var tNhanh = GetWeaknessReportQueryHandler.BuildReport(Giam(nhanh), Now).TopicStats.Single();
        var tCham = GetWeaknessReportQueryHandler.BuildReport(Giam(cham), Now).TopicStats.Single();
        Assert.Equal(10, tNhanh.RapidAnswers);
        Assert.Equal(tCham.AdjustedPercent, tNhanh.AdjustedPercent);   // không phạt: vẫn 100%
        Assert.True(tNhanh.EffectiveCount < tCham.EffectiveCount);    // chỉ là nói ít hơn
    }

    // ── ④ Trí nhớ FSRS ────────────────────────────────────────────────────────────────────────────

    [Fact]
    public void TriNho_OnGianCachNhieuLan_BenHonMotLan()
    {
        var mot = TopicMemory.For(new[] { new TopicMemory.Review(Now.AddDays(-20), true, 0.25) }, Now);
        var nhieu = TopicMemory.For(new[]
        {
            new TopicMemory.Review(Now.AddDays(-60), true, 0.25), new TopicMemory.Review(Now.AddDays(-50), true, 0.25),
            new TopicMemory.Review(Now.AddDays(-35), true, 0.25), new TopicMemory.Review(Now.AddDays(-20), true, 0.25),
        }, Now);
        Assert.True(mot.HasData);
        Assert.True(nhieu.Stability > mot.Stability);
        Assert.True(nhieu.Retrievability > mot.Retrievability);
        Assert.True(mot.RetentionPercent < GetWeaknessReportQueryHandler.ForgetRetentionPercent);
        Assert.Null(TopicMemory.For(Array.Empty<TopicMemory.Review>(), Now).DaysUntilUnsafe);
    }

    [Fact]
    public void DaysUntil_GiaiNguocDungCongThuc()
    {
        var s = 10.0;
        var t = TopicMemory.DaysUntil(s, 0)!.Value;
        var r = Zenith.Application.Features.Flashcards.FsrsScheduler.Retrievability(t, s);
        Assert.InRange(r, TopicMemory.SafeRetention - 0.01, TopicMemory.SafeRetention + 0.01);
        Assert.Equal(0, TopicMemory.DaysUntil(s, 10_000));
    }

    // ── ⑤ Chẩn đoán 7 yếu tố ──────────────────────────────────────────────────────────────────────

    private static WeaknessDiagnosis.Answer A(string topic, bool ok, string? chosen = null, DateTime? at = null, Guid? qid = null,
        Guid? root = null, QuestionType type = QuestionType.MultipleChoice, string? tag = null, bool? chac = null)
        => new(topic, qid ?? Guid.NewGuid(), ok, chosen ?? (ok ? "đúng" : "sai-" + Guid.NewGuid().ToString("N")[..4]), "đúng",
               type, 0.5, null, at ?? Now, null, "Câu " + topic, type == QuestionType.TrueFalse ? 0.5 : 0.25, root, chac, tag);

    [Fact]
    public void HieuNham_KhongTinhPhuongAnChungChungCuaCauDungSai()
    {
        // Chọn "Sai" ở năm câu Đúng/Sai KHÁC NHAU không phải "một cách hiểu sai cụ thể: «Sai»".
        var ds = Enumerable.Range(0, 5).Select(_ => A("Giao thức", false, "Sai", type: QuestionType.TrueFalse))
            .Append(A("Giao thức", true, "Đúng", type: QuestionType.TrueFalse)).ToList();
        var d = WeaknessDiagnosis.Diagnose(ds, null, Now).Single();
        Assert.True(d.IsWeak);
        Assert.DoesNotContain(d.Factors, f => f.Factor == WeaknessDiagnosis.Factor.HieuNham);
    }

    [Fact]
    public void HieuNham_GomTheoNhan_KhacChuVanCungMotY()
    {
        var ds = new List<WeaknessDiagnosis.Answer>
        {
            A("TCP", false, "B. Gửi không cần bắt tay", tag: "Nhầm TCP với UDP"),
            A("TCP", false, "C. Không đảm bảo thứ tự", tag: "Nhầm TCP với UDP"),
            A("TCP", false, "D. Chỉ dùng cho video", tag: "Nhầm TCP với UDP"),
            A("TCP", true), A("TCP", false),
        };
        var d = WeaknessDiagnosis.Diagnose(ds, null, Now).Single();
        Assert.Equal(WeaknessDiagnosis.Factor.HieuNham, d.Primary);
        Assert.Equal("Nhầm TCP với UDP", d.Misconception);
    }

    [Fact]
    public void HieuNham_CungMotCauLamLai_KhongDemHaiLan()
    {
        var goc = Guid.NewGuid();
        var ds = new List<WeaknessDiagnosis.Answer>
        {
            A("DNS", false, "UDP", qid: goc, at: Now.AddDays(-3)),
            A("DNS", false, "UDP", qid: Guid.NewGuid(), root: goc, at: Now.AddDays(-1)),
            A("DNS", false), A("DNS", false), A("DNS", true),
        };
        var d = WeaknessDiagnosis.Diagnose(ds, null, Now).Single();
        Assert.DoesNotContain(d.Factors, f => f.Factor == WeaknessDiagnosis.Factor.HieuNham);
    }

    [Fact]
    public void LungLay_ChiTinhDungRoiSai_KhongTinhSaiRoiDung()
    {
        Guid q1 = Guid.NewGuid(), q2 = Guid.NewGuid();
        // Sai rồi ĐÚNG khi gặp lại là học được — bản cũ gọi đó là "lúc đúng lúc sai".
        var hoc = new List<WeaknessDiagnosis.Answer>
        {
            A("Khoá", false, qid: q1, at: Now.AddDays(-4)), A("Khoá", false, qid: q2, at: Now.AddDays(-4)),
            A("Khoá", false, at: Now.AddDays(-4)), A("Khoá", false, at: Now.AddDays(-4)),
            A("Khoá", true, qid: Guid.NewGuid(), root: q1, at: Now.AddDays(-2)), A("Khoá", true, qid: Guid.NewGuid(), root: q2, at: Now.AddDays(-2)),
        };
        Assert.DoesNotContain(WeaknessDiagnosis.Diagnose(hoc, null, Now).Single().Factors, f => f.Factor == WeaknessDiagnosis.Factor.LungLay);

        var doi = new List<WeaknessDiagnosis.Answer>
        {
            A("Khoá", true, qid: q1, at: Now.AddDays(-4)), A("Khoá", true, qid: q2, at: Now.AddDays(-4)),
            A("Khoá", false, at: Now.AddDays(-4)), A("Khoá", false, at: Now.AddDays(-4)), A("Khoá", false, at: Now.AddDays(-4)),
            A("Khoá", false, qid: Guid.NewGuid(), root: q1, at: Now.AddDays(-2)), A("Khoá", false, qid: Guid.NewGuid(), root: q2, at: Now.AddDays(-2)),
        };
        Assert.Contains(WeaknessDiagnosis.Diagnose(doi, null, Now).Single().Factors, f => f.Factor == WeaknessDiagnosis.Factor.LungLay);
    }

    [Fact]
    public void ThuocDapAn_CauCuDungCauMoiSai()
    {
        var ds = new List<WeaknessDiagnosis.Answer>();
        var goc = Enumerable.Range(0, 4).Select(_ => Guid.NewGuid()).ToList();
        foreach (var g in goc) ds.Add(A("Giao dịch", false, qid: g, at: Now.AddDays(-6)));
        foreach (var g in goc) ds.Add(A("Giao dịch", true, qid: Guid.NewGuid(), root: g, at: Now.AddDays(-3)));   // gặp lại: đúng hết
        for (var i = 0; i < 4; i++) ds.Add(A("Giao dịch", false, at: Now.AddDays(-1)));                          // câu mới: sai hết
        var d = WeaknessDiagnosis.Diagnose(ds, null, Now).Single();
        Assert.True(d.IsWeak);
        Assert.Contains(d.Factors, f => f.Factor == WeaknessDiagnosis.Factor.ThuocDapAn);
        Assert.Equal(4, d.Repeats);
        Assert.Equal("Thuộc đáp án", WeaknessDiagnosis.Label(WeaknessDiagnosis.Factor.ThuocDapAn));
        Assert.Equal("f-thuocdapan", WeaknessDiagnosis.Css(WeaknessDiagnosis.Factor.ThuocDapAn));
    }

    [Fact]
    public void Quen_CanItNhatBaCauMoiPhia()
    {
        var hai = new List<WeaknessDiagnosis.Answer>
        {
            A("Mạng", true, at: Now.AddDays(-20)), A("Mạng", true, at: Now.AddDays(-20)),
            A("Mạng", false, at: Now.AddDays(-2)), A("Mạng", false, at: Now.AddDays(-2)),
        };
        Assert.DoesNotContain(WeaknessDiagnosis.Diagnose(hai, null, Now).Single().Factors, f => f.Factor == WeaknessDiagnosis.Factor.Quen);
    }

    // ── ⑥ Dự báo · việc nên làm ───────────────────────────────────────────────────────────────────

    [Fact]
    public void DuBao_ChuDeChuaDuDuLieu_MoRongKhoang_VaChiRaChuDeTacDongNhat()
    {
        var f = ExamForecast.For(new List<TopicStatDto>
        {
            new() { Topic = "A", TotalQuestions = 30, IsConfident = true, AdjustedPercent = 90, LowerBound = 80, UpperBound = 96, MeanChance = 0.25 },
            new() { Topic = "B", TotalQuestions = 20, IsConfident = true, AdjustedPercent = 30, LowerBound = 15, UpperBound = 48, MeanChance = 0.25 },
            new() { Topic = "C", TotalQuestions = 2, IsConfident = false, AdjustedPercent = 0, LowerBound = 0, UpperBound = 100, MeanChance = 0.25 },
        })!;
        Assert.InRange(f.Expected, f.Low, f.High);
        Assert.Equal("B", f.BestTopic);
        Assert.True(f.CoveragePercent > 90 && f.CoveragePercent < 100);
        Assert.Null(ExamForecast.For(new List<TopicStatDto>()));
    }

    [Fact]
    public void ViecNenLamNgay_KiemLaiDenHanLuonDungDau()
    {
        var yeu = new WeaknessDiagnosis.TopicDiagnosis("Mạng", 10, 2, 10, true, true, WeaknessDiagnosis.Factor.ChuaNam,
            Array.Empty<WeaknessDiagnosis.FactorScore>(), null, null, Array.Empty<string>());
        var id = Guid.NewGuid();
        var c = NextBestAction.Choose(new WeaknessReportDto(), new[] { yeu }, new[] { new NextBestAction.CaseRef(id, "Khoá", true, false) });
        Assert.Equal(NextBestAction.Kind.KiemLai, c.Kind);
        Assert.Equal($"/tutor/case/{id}", c.Href);

        var c2 = NextBestAction.Choose(new WeaknessReportDto(), new[] { yeu }, null);
        Assert.Equal(NextBestAction.Kind.ChuaDiemYeu, c2.Kind);
        Assert.Equal("Mạng", c2.OpenCaseTopic);

        var c3 = NextBestAction.Choose(new WeaknessReportDto(), Array.Empty<WeaknessDiagnosis.TopicDiagnosis>(), null);
        Assert.Equal(NextBestAction.Kind.HocTiep, c3.Kind);
    }

    // ── ⑦ Nhớ báo cáo · làm sạch dữ liệu tự khai ──────────────────────────────────────────────────

    [Fact]
    public void BaoCaoNhoTheoDanhSach_TraBanSao_VaTinhLaiKhiDanhSachDoi()
    {
        var ds = Giam(Luot(Bai("Mạng", 10), Now.AddDays(-1), Sai));
        var r1 = GetWeaknessReportQueryHandler.BuildReport(ds);
        r1.Suggestions.Clear();
        var r2 = GetWeaknessReportQueryHandler.BuildReport(ds);
        Assert.NotEmpty(r2.Suggestions);

        ds.Insert(0, Luot(Bai("Bảo mật", 10), Now, Dung));
        Assert.Equal(2, GetWeaknessReportQueryHandler.BuildReport(ds).TopicStats.Count);
    }

    [Fact]
    public void LamSachDoChac_ChiGiuCauCuaBaiVaDaTraLoi()
    {
        var quiz = Bai("Mạng", 3);
        var q = quiz.Questions.ToList();
        var tl = new Dictionary<Guid, string> { [q[0].Id] = Dung(q[0]), [q[1].Id] = "" };
        var tho = JsonSerializer.Serialize(new Dictionary<Guid, int> { [q[0].Id] = 1, [q[1].Id] = 0, [q[2].Id] = 1, [Guid.NewGuid()] = 1 });
        var sach = JsonSerializer.Deserialize<Dictionary<Guid, int>>(SubmitQuizCommandHandler.LamSachDoChac(tho, quiz, tl)!)!;
        Assert.Single(sach);
        Assert.Equal(1, sach[q[0].Id]);
        Assert.Null(SubmitQuizCommandHandler.LamSachDoChac("{không phải json", quiz, tl));
        Assert.Null(SubmitQuizCommandHandler.LamSachDoChac(JsonSerializer.Serialize(new Dictionary<Guid, int> { [q[0].Id] = 7 }), quiz, tl));
    }

    [Fact]
    public void NhanHieuNham_DocTuAi_BoDapAnDungVaNhanQuaNgan()
    {
        using var doc = JsonDocument.Parse("{\"misconceptions\":[null,\"Nhầm TCP với UDP\",\"ab\",\"Cho rằng IP đảm bảo thứ tự\"]}");
        var opts = new List<string> { "A. TCP", "B. UDP", "C. IP", "D. ICMP" };
        var json = DistractorNotes.FromAi(doc.RootElement, opts, "A. TCP");
        Assert.NotNull(json);
        Assert.Equal("Nhầm TCP với UDP", DistractorNotes.TagFor(json, "B. UDP"));
        Assert.Null(DistractorNotes.TagFor(json, "A. TCP"));
        Assert.True(DistractorNotes.IsGeneric("C. Cả A và B"));
        Assert.False(DistractorNotes.IsGeneric("B. UDP"));
    }

    // ── ⑧ Học sinh mô phỏng · đánh giá phát lại ───────────────────────────────────────────────────

    [Fact]
    public void MoPhong_NguoiDoanBiPhatHien_NguoiGioiNhanhThiKhong()
    {
        for (var s = 0; s < 5; s++)
        {
            var doan = GetWeaknessReportQueryHandler.BuildReport(StudentSimulator.Generate(StudentSimulator.Kind.Guesser, 100 + s, Now).AttemptsDesc, Now);
            Assert.Contains("IsSuspectedGuessing", doan.PatternsDetected);

            var gioi = GetWeaknessReportQueryHandler.BuildReport(StudentSimulator.Generate(StudentSimulator.Kind.FastExpert, 200 + s, Now).AttemptsDesc, Now);
            Assert.DoesNotContain("IsSuspectedGuessing", gioi.PatternsDetected);
            Assert.All(gioi.TopicStats, t => Assert.Equal(0, t.RapidAnswers));
        }
    }

    [Fact]
    public void MoPhong_LamLaiCauSaiLienTuc_ChuDeYeuVanLaYeu()
    {
        for (var s = 0; s < 5; s++)
        {
            var hs = StudentSimulator.Generate(StudentSimulator.Kind.RetakeAbuser, 300 + s, Now);
            var yeu = GetWeaknessReportQueryHandler.BuildReport(hs.AttemptsDesc, Now).TopicStats.Single(t => t.Topic == StudentSimulator.Topics[0]);
            Assert.True(yeu.NeedsWork, $"hạt {300 + s}: {yeu.AdjustedPercent}% (thật {hs.TrueMastery[StudentSimulator.Topics[0]] * 100}%)");
        }
    }

    [Fact]
    public void MoPhong_HocDeu_UocLuongGanMucThat()
    {
        var sai = new List<double>();
        for (var s = 0; s < 8; s++)
        {
            var hs = StudentSimulator.Generate(StudentSimulator.Kind.Steady, 400 + s, Now, quizzes: 10, questionsPerTopic: 4);
            foreach (var t in GetWeaknessReportQueryHandler.BuildReport(hs.AttemptsDesc, Now).TopicStats)
                sai.Add(Math.Abs(t.AdjustedPercent - hs.TrueMastery[t.Topic] * 100));
        }
        Assert.True(sai.Average() < 15, $"sai số tuyệt đối trung bình {sai.Average():0.0} điểm");
    }

    [Fact]
    public void MoPhong_NguoiQuen_DuocNhanRa()
    {
        var thay = 0;
        for (var s = 0; s < 6; s++)
        {
            var hs = StudentSimulator.Generate(StudentSimulator.Kind.Forgetter, 500 + s, Now);
            var cd = WeaknessDiagnosis.Diagnose(Zenith.Application.Features.Analysis.Remediation.WeaknessData.FromAttempts(hs.AttemptsDesc), null, Now);
            if (cd.Any(d => d.Factors.Any(f => f.Factor == WeaknessDiagnosis.Factor.Quen))) thay++;
        }
        Assert.True(thay >= 5, $"chỉ nhận ra {thay}/6");
    }

    [Fact]
    public void MoPhong_BangKichBanCuaTrangQuanTri_DatHet()
    {
        // Đúng cấu hình trang /admin/model-eval hiện (12 em mỗi kiểu, hạt 46) — bảng đó phải toàn "Đạt".
        var kq = StudentSimulator.RunScenarios(12, Now);
        Assert.Equal(5, kq.Count);
        Assert.All(kq, k => Assert.True(k.IsOk, $"{k.Kind}: {k.Passed}/{k.Students} — {k.Expectation}"));
    }

    [Fact]
    public void DoDo_GiaTriTinhTay()
    {
        var hoanHao = new List<ModelEvaluation.Prediction> { new(0.9, true), new(0.8, true), new(0.2, false), new(0.1, false) };
        Assert.Equal(1.0, ModelEvaluation.Auc(hoanHao), 6);
        Assert.Equal(0.5, ModelEvaluation.Auc(new List<ModelEvaluation.Prediction> { new(0.5, true), new(0.5, false) }), 6);
        // Dữ liệu lớn (> 46.340 câu đúng): duong * (duong + 1) từng nhân bằng int nên TRÀN SỐ, AUC ra 1,5 trên dữ liệu
        // ASSISTments thật (71.000 câu đúng). AUC không bao giờ được vượt 1.
        var lon = Enumerable.Range(0, 50_000).SelectMany(_ => new ModelEvaluation.Prediction[] { new(0.9, true), new(0.1, false) }).ToList();
        Assert.Equal(1.0, ModelEvaluation.Auc(lon), 6);
        Assert.Equal(0.025, ModelEvaluation.Brier(hoanHao), 6);
        var (ece, bins) = ModelEvaluation.Calibration(new List<ModelEvaluation.Prediction> { new(0.75, true), new(0.75, false) });
        Assert.Equal(0.25, ece, 6);
        Assert.Single(bins);
    }

    [Fact]
    public void PhatLai_MoHinhMoiHieuChuanTotHonMoHinhCu_TrenLopCoNguoiLamLai()
    {
        var lop = StudentSimulator.Cohort(each: 6, Now).Select(s => (IReadOnlyList<QuizAttempt>)s.AttemptsDesc).ToList();
        var bc = ModelEvaluation.Evaluate(lop);
        Assert.True(bc.Predictions > 500);
        var cu = bc.Of(ModelEvaluation.Model.Cu)!;
        var moi = bc.Of(ModelEvaluation.Model.Moi)!;
        Assert.True(moi.Brier <= cu.Brier, $"Brier mới {moi.Brier} > cũ {cu.Brier}");
        Assert.True(moi.Ece <= cu.Ece + 0.01, $"ECE mới {moi.Ece} vs cũ {cu.Ece}");
        Assert.InRange(moi.Auc, 0.5, 1.0);
    }
}
