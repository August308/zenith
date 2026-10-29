using System.Text.Json;
using Xunit;
using Zenith.Application.Features.Analysis;
using Zenith.Application.Features.Analysis.Queries;
using Zenith.Application.Features.Practice;
using Zenith.Domain.Entities;
using Zenith.Domain.Enums;

namespace Zenith.Application.Tests;

/// <summary>
/// 🆕 (2026-09-02, đợt 3) Test cho mắt xích khép vòng lặp "yếu chủ đề nào thì ôn chủ đề đó":
/// phần chuẩn hoá nhãn chủ đề, phần ghép nội dung lời nhắc, và luật đếm câu dùng chung giữa
/// WeaknessEngine với kế hoạch ôn tập.
/// </summary>
public class TargetedPracticeTests
{
    // ── Chuẩn hoá tên chủ đề ───────────────────────────────────────────────
    // Chuỗi này là KHOÁ NỐI của cả vòng lặp: lần đo sau gom câu hỏi theo đúng chuỗi topic.
    // Lệch một dấu cách là hệ thống tưởng đây là chủ đề mới toanh.

    [Theory]
    [InlineData("Giao thức TCP",     "Giao thức TCP")]
    [InlineData("  Giao thức TCP  ", "Giao thức TCP")]
    [InlineData("Giao thức  TCP",    "Giao thức TCP")]   // hai dấu cách giữa
    [InlineData("Giao\tthức\nTCP",   "Giao thức TCP")]   // tab và xuống dòng cũng là khoảng trắng
    public void NormalizeTopic_GopKhoangTrangThua(string vao, string mongDoi)
    {
        Assert.Equal(mongDoi, TargetedPractice.NormalizeTopic(vao));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void NormalizeTopic_RongThiVeChuDeChung(string? vao)
    {
        // "Chung" là đúng nhãn mà WeaknessEngine dùng cho câu hỏi không có topic — phải khớp,
        // nếu không sẽ sinh ra một chủ đề rác thứ hai cho cùng một thứ.
        Assert.Equal("Chung", TargetedPractice.NormalizeTopic(vao));
    }

    [Fact]
    public void QuizTitle_CoTienToCoDinhDeNhanRaBaiOnTap()
    {
        Assert.Equal("Ôn tập: Giao thức TCP", TargetedPractice.QuizTitle("  Giao thức   TCP "));
    }

    [Fact]
    public void KeywordsFor_TachDuocTuKhoaTuTenChuDe()
    {
        var keywords = TargetedPractice.KeywordsFor("Giao thức TCP");

        Assert.NotEmpty(keywords);
        Assert.Contains("tcp", keywords);   // VietnameseText hạ chữ thường khi tách từ
    }

    // ── Ghép nội dung cho lời nhắc ─────────────────────────────────────────

    [Fact]
    public void BuildFocusContent_GhepDuMoiDoanKhiConDuChoTrong()
    {
        var noiDung = TargetedPractice.BuildFocusContent(new[] { "đoạn một", "đoạn hai" });

        Assert.Contains("đoạn một", noiDung);
        Assert.Contains("đoạn hai", noiDung);
    }

    [Fact]
    public void BuildFocusContent_KhongCatNGANGMotDoanKhiDaCoNoiDung()
    {
        // Cắt giữa chừng để lại một mẩu câu cụt ở cuối lời nhắc, và mô hình rất hay bám vào
        // chính mẩu cụt đó để sinh ra câu hỏi vô nghĩa.
        var dai = new string('x', 50);
        var noiDung = TargetedPractice.BuildFocusContent(new[] { "vừa", dai }, maxChars: 20);

        Assert.Equal("vừa", noiDung);
        Assert.DoesNotContain("x", noiDung);
    }

    [Fact]
    public void BuildFocusContent_DoanDAUqualDaiThiBuocPhaiCat()
    {
        // Ngoại lệ duy nhất — trả chuỗi rỗng còn tệ hơn cắt.
        var noiDung = TargetedPractice.BuildFocusContent(new[] { new string('x', 100) }, maxChars: 20);

        Assert.Equal(20, noiDung.Length);
    }

    [Fact]
    public void BuildFocusContent_BoQuaDoanRong()
    {
        var noiDung = TargetedPractice.BuildFocusContent(new[] { "", "   ", "thật" });

        Assert.Equal("thật", noiDung);
    }

    [Fact]
    public void BuildFocusContent_KhongCoDoanNao_TraChuoiRong()
    {
        Assert.Equal(string.Empty, TargetedPractice.BuildFocusContent(Array.Empty<string>()));
    }

    [Fact]
    public void BuildFocusContent_KhongBaoGioVuotHanMuc()
    {
        var doan = Enumerable.Repeat(new string('a', 500), 40).ToList();

        var noiDung = TargetedPractice.BuildFocusContent(doan);

        Assert.True(noiDung.Length <= TargetedPractice.MaxContentChars,
            $"Vượt hạn mức: {noiDung.Length} > {TargetedPractice.MaxContentChars}");
    }

    [Fact]
    public void HanMucKyTu_PhaiBangDungNguongCatCuaLoiNhac()
    {
        // Nếu để cao hơn 6000 thì phần vượt bị GeminiAiService cắt lặng lẽ, và những đoạn xếp
        // hạng cuối coi như bị vứt bỏ mà không ai biết.
        Assert.Equal(6000, TargetedPractice.MaxContentChars);
    }

    // ── Luật đếm câu dùng chung ────────────────────────────────────────────

    [Theory]
    [InlineData(false, false, true)]   // bài thường, bỏ trống  ⇒ TÍNH (bỏ trống là một lựa chọn)
    [InlineData(false, true,  true)]   // bài thường, có trả lời ⇒ tính
    [InlineData(true,  true,  true)]   // bài thích ứng, đã hỏi  ⇒ tính
    [InlineData(true,  false, false)]  // bài thích ứng, CHƯA HỎI ⇒ KHÔNG tính
    public void AttemptScoring_ChiBoQuaCauChuaTungDuocHoiTrongBaiThichUng(
        bool thichUng, bool daTraLoi, bool mongDoi)
    {
        Assert.Equal(mongDoi, AttemptScoring.ShouldCount(thichUng, daTraLoi));
    }

    [Fact]
    public void BaiThichUng_CauTrongKhoDuTruKhongKeoTutDoChinhXac()
    {
        // ⭐ Đây là lỗi thật đã được sửa ở đợt này: kho 10 câu nhưng chỉ hỏi 4 câu và đúng cả
        // 4. Cách đếm cũ tính luôn 6 câu chưa từng hiện ra là SAI ⇒ báo 40% thay vì 100%.
        var attempt = TaoLuotThichUng(topic: "Mạng", soCauTrongKho: 10, soCauDuocHoi: 4, soCauDung: 4);

        var signals = GetStudyPlanQueryHandler.CollectSignals(
            new[] { attempt },
            new Dictionary<string, double>(),
            new Dictionary<Guid, string>());

        var mang = Assert.Single(signals);
        Assert.Equal(4, mang.TotalQuestions);
        Assert.Equal(100.0, mang.AccuracyPercent);
    }

    [Fact]
    public void WeaknessEngineVaKeHoachOnTap_DemGiongHetNhau()
    {
        // Tính ĐỒNG BỘ: nếu hai chỗ đếm khác nhau thì radar báo một con số, kế hoạch ôn tập
        // báo một con số khác cho cùng chủ đề, và không có cách nào biết bên nào đúng.
        var attempt = TaoLuotThichUng(topic: "Mạng", soCauTrongKho: 9, soCauDuocHoi: 5, soCauDung: 2);

        var report = GetWeaknessReportQueryHandler.BuildReport(new[] { attempt });
        var signals = GetStudyPlanQueryHandler.CollectSignals(
            new[] { attempt }, new Dictionary<string, double>(), new Dictionary<Guid, string>());

        Assert.Equal(report.TopicStats[0].AccuracyPercent, signals[0].AccuracyPercent);
        Assert.Equal(report.TopicStats[0].TotalQuestions, signals[0].TotalQuestions);
    }

    // ── Gom tín hiệu theo chủ đề ───────────────────────────────────────────

    [Fact]
    public void CollectSignals_GanTaiLieuDONGGOPNHIEUCAUNHATLamNguonOnTap()
    {
        // Một chủ đề có thể trải trên nhiều tài liệu (giáo trình + slide cùng môn), nên phải
        // chọn tài liệu đóng góp nhiều câu nhất chứ không lấy bừa cái gặp đầu tiên.
        var itDong  = Guid.NewGuid();
        var nhieuDong = Guid.NewGuid();

        var attempts = new[]
        {
            TaoLuotThuong("Mạng", soCau: 2, soDung: 1, documentId: itDong),
            TaoLuotThuong("Mạng", soCau: 6, soDung: 2, documentId: nhieuDong)
        };

        var signals = GetStudyPlanQueryHandler.CollectSignals(
            attempts,
            new Dictionary<string, double>(),
            new Dictionary<Guid, string> { [nhieuDong] = "Giáo trình mạng", [itDong] = "Slide tuần 1" });

        var mang = Assert.Single(signals);
        Assert.Equal(nhieuDong, mang.DocumentId);
        Assert.Equal("Giáo trình mạng", mang.DocumentTitle);
        Assert.Equal(8, mang.TotalQuestions);
    }

    [Fact]
    public void CollectSignals_LayMocSoSanhTuAnhChupTruoc()
    {
        var attempts = new[] { TaoLuotThuong("Mạng", soCau: 4, soDung: 1) };

        var signals = GetStudyPlanQueryHandler.CollectSignals(
            attempts,
            new Dictionary<string, double> { ["Mạng"] = 80.0 },
            new Dictionary<Guid, string>());

        Assert.Equal(80.0, signals[0].PreviousAccuracyPercent);
        Assert.Equal(25.0, signals[0].AccuracyPercent);
    }

    [Fact]
    public void CollectSignals_ChuDeChuaTungCoTrongAnhChup_ThiKhongCoMocSoSanh()
    {
        var signals = GetStudyPlanQueryHandler.CollectSignals(
            new[] { TaoLuotThuong("Mới toanh", soCau: 4, soDung: 1) },
            new Dictionary<string, double> { ["Chủ đề khác"] = 50.0 },
            new Dictionary<Guid, string>());

        Assert.Null(signals[0].PreviousAccuracyPercent);
    }

    [Fact]
    public void CollectSignals_AnswersJsonHong_KhongNemLoi()
    {
        var attempt = TaoLuotThuong("Mạng", soCau: 4, soDung: 2);
        attempt.AnswersJson = "{ không phải JSON";

        var signals = GetStudyPlanQueryHandler.CollectSignals(
            new[] { attempt }, new Dictionary<string, double>(), new Dictionary<Guid, string>());

        // Bài THƯỜNG ⇒ câu không đọc được đáp án vẫn được tính, và tính là sai.
        Assert.Equal(4, signals[0].TotalQuestions);
        Assert.Equal(0.0, signals[0].AccuracyPercent);
    }

    [Fact]
    public void CollectSignals_ThuTuChuDeTATDINHTheoTen()
    {
        var signals = GetStudyPlanQueryHandler.CollectSignals(
            new[] { TaoLuotThuong(new[] { ("Zeta", 4, 1), ("Alpha", 4, 1) }) },
            new Dictionary<string, double>(), new Dictionary<Guid, string>());

        Assert.Equal(new[] { "Alpha", "Zeta" }, signals.Select(s => s.Topic));
    }

    // ── Dữ liệu dựng sẵn ───────────────────────────────────────────────────

    private static QuizAttempt TaoLuotThuong(string topic, int soCau, int soDung, Guid? documentId = null)
        => TaoLuotThuong(new[] { (topic, soCau, soDung) }, documentId);

    private static QuizAttempt TaoLuotThuong(
        (string Topic, int SoCau, int SoDung)[] chuDe, Guid? documentId = null)
    {
        var quiz = new Quiz { Title = "Bài thường", DocumentId = documentId, IsAdaptive = false };
        var answers = new Dictionary<Guid, string>();

        foreach (var (topic, soCau, soDung) in chuDe)
            for (var i = 0; i < soCau; i++)
            {
                var q = TaoCau(quiz, topic, i);
                answers[q.Id] = i < soDung ? "A. dung" : "B. sai";
            }

        return TaoLuot(quiz, answers);
    }

    private static QuizAttempt TaoLuotThichUng(string topic, int soCauTrongKho, int soCauDuocHoi, int soCauDung)
    {
        var quiz = new Quiz
        {
            Title = "Bài thích ứng",
            IsAdaptive = true,
            AdaptiveLength = soCauDuocHoi
        };
        var answers = new Dictionary<Guid, string>();

        for (var i = 0; i < soCauTrongKho; i++)
        {
            var q = TaoCau(quiz, topic, i);
            // Chỉ soCauDuocHoi câu đầu thực sự được đưa ra hỏi; phần còn lại nằm trong kho dự
            // trữ và KHÔNG có mặt trong AnswersJson.
            if (i < soCauDuocHoi) answers[q.Id] = i < soCauDung ? "A. dung" : "B. sai";
        }

        return TaoLuot(quiz, answers);
    }

    private static Question TaoCau(Quiz quiz, string topic, int i)
    {
        var q = new Question
        {
            QuizId = quiz.Id,
            Type = QuestionType.MultipleChoice,
            Content = $"{topic} câu {i + 1}",
            OptionsJson = "[\"A. dung\",\"B. sai\"]",
            CorrectAnswer = "A. dung",
            Topic = topic,
            OrderIndex = quiz.Questions.Count
        };
        quiz.Questions.Add(q);
        quiz.TotalQuestions = quiz.Questions.Count;
        return q;
    }

    private static QuizAttempt TaoLuot(Quiz quiz, Dictionary<Guid, string> answers)
        => new()
        {
            QuizId = quiz.Id,
            Quiz = quiz,
            TotalCount = answers.Count,
            TimeTakenSeconds = 300,
            AnswersJson = JsonSerializer.Serialize(answers),
            CompletedAt = DateTime.UtcNow
        };
}
