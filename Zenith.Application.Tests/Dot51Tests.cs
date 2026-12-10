using System.Text.Json;
using Xunit;
using Zenith.Application.Features.Analysis;
using Zenith.Application.Features.Analysis.Queries;
using Zenith.Domain.Entities;
using Zenith.Domain.Enums;

namespace Zenith.Application.Tests;

/// <summary>
/// 🆕 (2026-12-10, đợt 51) Test cho các lỗi thấy trên ảnh trang Điểm yếu của web thật (10/12). Mỗi test dựng lại đúng
/// con số trên ảnh: "Truy van SQL" ≈100% cạnh "Truy vấn SQL" 0%; "Vội 2/2" thắng "Chưa nắm 4/5 câu dễ" rồi kết luận
/// "không phải vì chưa học"; thẻ việc ghi 25% khi hồ sơ ghi ~0%; mũi tên tiến bộ bịa từ ảnh chụp cũ còn tách đôi chủ đề.
/// </summary>
public class Dot51Tests
{
    private static readonly DateTime T0 = new(2026, 12, 1, 12, 0, 0, DateTimeKind.Utc);

    // ── ① Gom nhãn không dấu + hai kiểu đặt dấu ─────────────────────────────────────────────────────

    [Theory]
    [InlineData("Truy van SQL", "Truy vấn SQL")]
    [InlineData("Chi muc", "Chỉ mục")]
    [InlineData("Khoa ngoai", "Khoá ngoại")]
    [InlineData("Mo hinh quan he", "Mô hình quan hệ")]
    [InlineData("Giao tac", "Giao tác và ACID")]          // nhãn ngắn nằm trọn trong nhãn dài sau khi bỏ dấu
    [InlineData("Phu thuoc ham", "Phụ thuộc hàm")]
    public void NhanKhongDau_VaNhanCoDau_LaMotChuDe(string khongDau, string coDau)
    {
        Assert.True(TopicCanonicalizer.SameTopic(khongDau, coDau));
        Assert.True(TopicCanonicalizer.SameTopic(coDau, khongDau));
    }

    [Theory]
    [InlineData("Chuẩn hoá", "Chuẩn hóa")]
    [InlineData("Khoá ngoại", "Khóa ngoại")]
    [InlineData("Thuỷ văn", "Thủy văn")]
    public void HaiKieuDatDau_LaCungMotChu(string kieuMoi, string kieuCu)
    {
        Assert.Equal(TopicCanonicalizer.Key(kieuMoi), TopicCanonicalizer.Key(kieuCu));
        Assert.True(TopicCanonicalizer.SameTopic(kieuMoi, kieuCu));
    }

    [Theory]
    [InlineData("Khoa ngoai", "Khoá chính")]               // không dấu vẫn không được gộp hai khái niệm khác nhau
    [InlineData("Khoá học", "Khoa học")]                   // cả hai CÓ dấu ⇒ không bỏ dấu: hai chữ khác nhau thật
    [InlineData("Bảng", "Bằng")]
    [InlineData("Truy van con", "Truy vấn gộp")]
    public void KhongGopNham(string a, string b) => Assert.False(TopicCanonicalizer.SameTopic(a, b));

    [Fact]
    public void NhanHienThi_UuTienBanCoDau_DuBanKhongDauNhieuHon()
    {
        var map = TopicCanonicalizer.BuildMap(new[]
        {
            "Truy van SQL", "Truy van SQL", "Truy van SQL", "Truy van SQL", "Truy van SQL",
            "Truy vấn SQL", "Truy vấn SQL", "Mo hinh quan he",
        });
        Assert.Equal("Truy vấn SQL", TopicCanonicalizer.Canonical(map, "Truy van SQL"));
        Assert.Equal("Truy vấn SQL", TopicCanonicalizer.Canonical(map, "Truy vấn SQL"));
        Assert.Equal("Mo hinh quan he", TopicCanonicalizer.Canonical(map, "Mo hinh quan he")); // không có bản có dấu ⇒ giữ
    }

    [Fact]
    public void TraDiemAnhChupCu_ChiNhanKhiDungMotKhoaKhop()
    {
        var tachDoi = new Dictionary<string, double> { ["Truy van SQL"] = 100, ["Truy vấn SQL"] = 0 };
        Assert.False(TopicCanonicalizer.TryPreviousScore(tachDoi, "Truy vấn SQL", out _));

        var motKhoa = new Dictionary<string, double> { ["Truy van SQL"] = 40, ["Chỉ mục"] = 90 };
        Assert.True(TopicCanonicalizer.TryPreviousScore(motKhoa, "Truy vấn SQL", out var s));
        Assert.Equal(40, s);

        Assert.False(TopicCanonicalizer.TryPreviousScore(null, "Truy vấn SQL", out _));
        Assert.False(TopicCanonicalizer.TryPreviousScore(motKhoa, "Giao tác", out _));
    }

    // ── Bộ dựng lượt làm bài (giống WeaknessEvidenceTests) ─────────────────────────────────────────────

    private static Quiz Bai(string topic, int n, string tieuDe)
    {
        var quiz = new Quiz { Title = tieuDe, IsActive = true };
        var opts = new[] { "A. một", "B. hai", "C. ba", "D. bốn" };
        for (var i = 0; i < n; i++)
            quiz.Questions.Add(new Question
            {
                QuizId = quiz.Id, Type = QuestionType.MultipleChoice, Topic = topic, OrderIndex = i,
                Content = $"{tieuDe} câu {i + 1} hỏi về một khái niệm cụ thể của bài",
                OptionsJson = JsonSerializer.Serialize(opts), CorrectAnswer = opts[0], DifficultyLevel = 2,
            });
        quiz.TotalQuestions = n;
        return quiz;
    }

    private static QuizAttempt Luot(Quiz quiz, DateTime at, int soDung)
    {
        var ans = quiz.Questions.OrderBy(q => q.OrderIndex)
            .Select((q, i) => (q.Id, Chon: i < soDung ? q.CorrectAnswer : "B. hai")).ToDictionary(x => x.Id, x => x.Chon);
        return new QuizAttempt
        {
            QuizId = quiz.Id, Quiz = quiz, CompletedAt = at, CorrectCount = soDung, TotalCount = quiz.Questions.Count,
            Score = 100 * soDung / quiz.Questions.Count, TimeTakenSeconds = 600, AnswersJson = JsonSerializer.Serialize(ans),
        };
    }

    [Fact]
    public void BaoCao_CauCuKhongDau_VaCauMoiCoDau_GopMotChuDe_TinhDuCaHai()
    {
        var cu = Bai("Truy van SQL", 6, "Bài cũ");      // trước đợt 47: nhãn không dấu, làm đúng cả 6
        var moi = Bai("Truy vấn SQL", 8, "Bài mới");    // sau đợt 47: nhãn có dấu, đúng 2/8
        var ds = new List<QuizAttempt> { Luot(moi, T0, 2), Luot(cu, T0.AddDays(-10), 6) };

        var r = GetWeaknessReportQueryHandler.BuildReport(ds, T0.AddHours(1));
        var t = Assert.Single(r.TopicStats);
        Assert.Equal("Truy vấn SQL", t.Topic);
        Assert.Equal(14, t.TotalQuestions);
        Assert.Equal(8, t.CorrectCount);
    }

    [Fact]
    public void KeHoach_AnhChupCuTachDoiChuDe_KhongVeMuiTenTienBoBia()
    {
        var cu = Bai("Truy van SQL", 6, "Bài cũ");
        var moi = Bai("Truy vấn SQL", 8, "Bài mới");
        var ds = new List<QuizAttempt> { Luot(moi, T0, 2), Luot(cu, T0.AddDays(-10), 6) };
        var anhCu = new Dictionary<string, double> { ["Truy van SQL"] = 100, ["Truy vấn SQL"] = 0 };

        var tinHieu = Assert.Single(GetStudyPlanQueryHandler.CollectSignals(ds, anhCu, new Dictionary<Guid, string>()));
        Assert.Null(tinHieu.PreviousAccuracyPercent);
    }

    // ── ② "Vội" chấm trên mọi câu sai + câu kết luận ─────────────────────────────────────────────────────

    private static WeaknessDiagnosis.Answer A(string topic, bool ok, double diff, double? sec, int i)
        => new(topic, Guid.NewGuid(), ok, ok ? "đúng" : "sai-" + i, "đúng", QuestionType.MultipleChoice, diff, sec,
               T0.AddMinutes(i), null, "Câu " + topic + " " + i);

    /// <summary>Đúng con số trên ảnh: 8 câu mới, đúng 2; sai 4/5 câu dễ (không ghi giờ); 2 câu sai khó trả lời trong 2 giây.</summary>
    private static List<WeaknessDiagnosis.Answer> GiongAnhWebThat()
    {
        var ds = new List<WeaknessDiagnosis.Answer>();
        var i = 0;
        for (var k = 0; k < 6; k++) ds.Add(A("Chỉ mục", true, 0.5, 7, i++));          // nhịp bình thường ≈ 7 giây
        for (var k = 0; k < 4; k++) ds.Add(A("Truy vấn SQL", false, -0.5, null, i++)); // sai câu dễ, lượt cũ không ghi giờ
        ds.Add(A("Truy vấn SQL", true, -0.5, null, i++));
        ds.Add(A("Truy vấn SQL", false, 1, 2, i++));                                    // sai câu khó, 2 giây
        ds.Add(A("Truy vấn SQL", false, 1, 2, i++));
        ds.Add(A("Truy vấn SQL", true, 1, 8, i++));
        return ds;
    }

    [Fact]
    public void ChanDoan_HaiCauVoiTrenSauCauSai_KhongThangChuaNam()
    {
        var d = WeaknessDiagnosis.Diagnose(GiongAnhWebThat(), null, T0.AddHours(1)).Single(x => x.Topic == "Truy vấn SQL");
        Assert.True(d.IsWeak);
        Assert.Equal(WeaknessDiagnosis.Factor.ChuaNam, d.Primary);
        var voi = Assert.Single(d.Factors, f => f.Factor == WeaknessDiagnosis.Factor.Voi);
        Assert.True(voi.Score < WeaknessDiagnosis.PrimaryThreshold);
        Assert.Contains("2/2 câu sai có ghi giờ", voi.Evidence);
        Assert.Contains("4 câu sai khác không có số liệu thời gian", voi.Evidence);
    }

    [Fact]
    public void KetLuan_CoBangChungChuaNam_KhongNoiKhongPhaiViChuaHoc()
    {
        var chanDoan = WeaknessDiagnosis.Diagnose(GiongAnhWebThat(), null, T0.AddHours(1));
        var cau = WeaknessDiagnosis.Verdict(chanDoan);
        Assert.DoesNotContain("không phải vì chưa học", cau);
        Assert.Contains("chưa nắm phần nền", cau);
    }

    [Fact]
    public void KetLuan_VoiThatSu_KhongCoDauHieuChuaNam_VanNoiRo()
    {
        var ds = new List<WeaknessDiagnosis.Answer>();
        var i = 0;
        for (var k = 0; k < 8; k++) ds.Add(A("Chỉ mục", true, 0.5, 20, i++));
        ds.Add(A("Giao dịch", true, 0.5, 20, i++)); ds.Add(A("Giao dịch", true, 0.5, 20, i++));
        ds.Add(A("Giao dịch", false, 0.5, 2, i++)); ds.Add(A("Giao dịch", false, 0.5, 2, i++)); ds.Add(A("Giao dịch", false, 0.5, 3, i++));
        var chanDoan = WeaknessDiagnosis.Diagnose(ds, null, T0.AddHours(1));
        Assert.Equal(WeaknessDiagnosis.Factor.Voi, chanDoan.Single(x => x.Topic == "Giao dịch").Primary);
        Assert.Equal("Bạn yếu chủ yếu vì làm vội — không phải vì chưa học", WeaknessDiagnosis.Verdict(chanDoan));
    }

    // ── ③ Thẻ việc nói cùng con số với radar / hồ sơ ─────────────────────────────────────────────────────

    [Fact]
    public void KeHoach_HienUocLuong_KhongHienTiLeTho()
    {
        var plan = StudyPlanBuilder.Build(new[]
        {
            new StudyPlanBuilder.TopicSignal("Truy vấn SQL", AccuracyPercent: 25, TotalQuestions: 8, CorrectCount: 2,
                LastPracticedAt: T0, AdjustedPercent: 0),
        }, T0.AddHours(1));
        var item = Assert.Single(plan.Items);
        Assert.Equal(0, item.EstimatePercent);
        Assert.Equal(25, item.AccuracyPercent);              // số đếm tay vẫn còn cho dòng phụ
        Assert.Equal(6, item.WrongCount);
        Assert.Contains("khoảng 0%", item.Reason);
        Assert.DoesNotContain("25%", item.Reason);
    }

    // ── ④ Biểu đồ xu hướng gom khoá giữa các ảnh chụp ───────────────────────────────────────────────────

    private static WeaknessSnapshot Anh(int ngay, Dictionary<string, double> diem) => new()
    {
        SnapshotDate = T0.AddDays(ngay), ScaleVersion = WeaknessSnapshotScale.Current,
        TopicScoresJson = JsonSerializer.Serialize(diem), PatternsDetectedJson = "[]",
    };

    [Fact]
    public void XuHuong_AnhCuTachDoi_KhongVeHaiDuong_KhongBiaTienBo()
    {
        var trend = GetWeaknessTrendQueryHandler.BuildTrend(new[]
        {
            Anh(-3, new() { ["Truy van SQL"] = 100, ["Truy vấn SQL"] = 0, ["Chỉ mục"] = 80 }),
            Anh(-2, new() { ["Truy vấn SQL"] = 30, ["Chỉ mục"] = 80 }),
            Anh(-1, new() { ["Truy vấn SQL"] = 35, ["Chỉ mục"] = 82 }),
        });
        Assert.DoesNotContain("Truy van SQL", trend.TrackedTopics);
        Assert.Contains("Truy vấn SQL", trend.TrackedTopics);
        Assert.False(trend.Points[0].TopicScores.ContainsKey("Truy vấn SQL"));   // ảnh còn hai mảnh ⇒ bỏ điểm đó
        Assert.Equal(80, trend.Points[0].TopicScores["Chỉ mục"]);
        Assert.True(trend.MostImprovedDelta <= 5);                                // không có cú "0 → 35" bịa
    }

    // ── ⑤ Kế hoạch ôn tập và ảnh chụp dùng CÙNG cổng "đủ chứng cứ" với radar ─────────────────────────────────

    [Fact]
    public void KeHoach_ChuDeChuaDuChungCu_KhongVaoKeHoach_DuDuBaCau()
    {
        var plan = StudyPlanBuilder.Build(new[]
        {
            new StudyPlanBuilder.TopicSignal("Chuan hoa", AccuracyPercent: 33, TotalQuestions: 3, CorrectCount: 1,
                LastPracticedAt: T0.AddDays(-11), AdjustedPercent: 11, IsConfident: false),
            new StudyPlanBuilder.TopicSignal("Truy vấn SQL", AccuracyPercent: 50, TotalQuestions: 14, CorrectCount: 7,
                LastPracticedAt: T0, AdjustedPercent: 31),
        }, T0.AddHours(1));
        var item = Assert.Single(plan.Items);
        Assert.Equal("Truy vấn SQL", item.Topic);
        Assert.Equal(1, plan.SkippedThinDataTopics);
    }

    [Fact]
    public void AnhChup_ChiLuuChuDeDuChungCu()
    {
        var nhieu = Bai("Truy vấn SQL", 10, "Bài nhiều câu");
        var it = Bai("Chỉ mục", 2, "Bài hai câu");
        var ds = new List<QuizAttempt> { Luot(nhieu, T0, 4), Luot(it, T0.AddMinutes(-30), 2) };
        var r = GetWeaknessReportQueryHandler.BuildReport(ds, T0.AddHours(1));
        Assert.Contains(r.TopicStats, t => t.Topic == "Chỉ mục" && !t.IsConfident);

        var diem = JsonSerializer.Deserialize<Dictionary<string, double>>(
            GetWeaknessReportQueryHandler.BuildSnapshot(Guid.NewGuid(), r).TopicScoresJson!)!;
        Assert.True(diem.ContainsKey("Truy vấn SQL"));
        Assert.False(diem.ContainsKey("Chỉ mục"));
    }

    // ── ⑥ "Việc nên làm ngay" không khuyên chữa lại chủ đề đang chờ kiểm lại ────────────────────────────────

    private static WeaknessDiagnosis.TopicDiagnosis Yeu(string chuDe, double pct) => new(chuDe, 10, 3, pct, true, true,
        WeaknessDiagnosis.Factor.HieuNham, Array.Empty<WeaknessDiagnosis.FactorScore>(), null, null, Array.Empty<string>());

    [Fact]
    public void ViecNgay_ChuDeDatTamChoKiemLai_KhongBiKhuyenChuaLai()
    {
        var cho = new NextBestAction.CaseRef(Guid.NewGuid(), "Truy vấn SQL", Due: false, Open: false, NextCheckAt: T0.AddDays(1));

        // Còn chủ đề yếu khác ⇒ chọn chủ đề đó.
        var c = NextBestAction.Choose(new Zenith.Application.Common.DTOs.Analysis.WeaknessReportDto(),
            new[] { Yeu("Truy vấn SQL", 20), Yeu("Khóa ngoại", 55) }, new[] { cho });
        Assert.Equal(NextBestAction.Kind.ChuaDiemYeu, c.Kind);
        Assert.Equal("Khóa ngoại", c.OpenCaseTopic);

        // Chỉ còn chủ đề đang chờ (kể cả nhãn không dấu của nó) ⇒ nói rõ là đang chờ kiểm lại.
        var c2 = NextBestAction.Choose(new Zenith.Application.Common.DTOs.Analysis.WeaknessReportDto(),
            new[] { Yeu("Truy van SQL", 20) }, new[] { cho });
        Assert.Equal(NextBestAction.Kind.HocTiep, c2.Kind);
        Assert.Contains("Chờ kiểm lại «Truy vấn SQL»", c2.Title);
        Assert.Null(c2.OpenCaseTopic);
    }
}
