using Xunit;
using Zenith.Application.Features.Reports;
using static Zenith.Application.Features.Reports.WeeklyReport;

namespace Zenith.Application.Tests;

/// <summary>
/// 🆕 (2026-10-21, đợt 26) Test báo cáo tiến bộ tuần. Trọng tâm là những chỗ dễ sai âm thầm:
/// ranh giới tuần theo GIỜ VIỆT NAM, chỉ đếm hoạt động HỌC, so sánh đúng hai tuần, và các câu
/// "điểm sáng" / "việc nên làm" sinh đúng luật.
/// </summary>
public class WeeklyReportTests
{
    private static readonly DateTime ThuHai = new(2026, 10, 19);             // tuần được báo cáo
    private static readonly DateTime BayGio = new(2026, 10, 21, 10, 0, 0);   // thứ Tư, giờ Việt Nam

    /// <summary>Mốc UTC tương ứng một giờ Việt Nam (UTC+7, Việt Nam không có giờ mùa hè).</summary>
    private static DateTime Utc(DateTime vn) => DateTime.SpecifyKind(vn.AddHours(-7), DateTimeKind.Utc);

    private static Event Ev(DateTime vn, string action, string? meta = null) => new(Utc(vn), action, meta);

    private static Attempt Bai(DateTime vn, int diem, int dung = 8, int tong = 10, int giay = 300)
        => new(Utc(vn), Guid.NewGuid(), "Quiz", diem, dung, tong, giay);

    private static Input Vao(IEnumerable<Event>? ev = null, IEnumerable<Attempt>? bai = null,
        IReadOnlyDictionary<string, double>? truoc = null, IReadOnlyDictionary<string, double>? nay = null,
        int denHan = 0, int chuoi = 0, DateTime? bayGio = null, DateTime? thuHai = null)
        => new(thuHai ?? ThuHai, (ev ?? Array.Empty<Event>()).ToList(), (bai ?? Array.Empty<Attempt>()).ToList(),
               truoc, nay, denHan, chuoi, bayGio ?? BayGio);

    // ── Mốc tuần ──────────────────────────────────────────────────────────────────────────────

    [Theory]
    [InlineData(2026, 10, 21, 15)]   // thứ Tư
    [InlineData(2026, 10, 25, 23)]   // Chủ nhật 23 giờ — vẫn thuộc tuần bắt đầu 19/10
    [InlineData(2026, 10, 19, 0)]    // đúng 00:00 thứ Hai
    public void StartOfWeek_LuonLaThuHai(int y, int m, int d, int h)
        => Assert.Equal(ThuHai, StartOfWeek(new DateTime(y, m, d, h, 0, 0)));

    [Fact]
    public void WeekStartFor_KepSoTuanLui()
    {
        Assert.Equal(ThuHai, WeekStartFor(BayGio, -3));
        Assert.Equal(ThuHai.AddDays(-7 * MaxWeeksBack), WeekStartFor(BayGio, 99));
        Assert.Equal(ThuHai.AddDays(-14), WeekStartFor(BayGio, 2));
    }

    [Fact]
    public void RangeLabel_CungNamVaKhacNam()
    {
        Assert.Equal("19/10 – 25/10/2026", RangeLabel(ThuHai));
        Assert.Equal("28/12/2026 – 03/01/2027", RangeLabel(new DateTime(2026, 12, 28)));
    }

    // ── Đếm ngày học ──────────────────────────────────────────────────────────────────────────

    [Fact]
    public void HocLuc6GioSangThuHai_TinhChoThuHai_KhongPhaiChuNhatTuanTruoc()
    {
        // 06:00 thứ Hai giờ Việt Nam = 23:00 Chủ nhật UTC. Xếp ngày theo UTC là sai ngày, sai cả tuần.
        var r = Build(Vao(new[] { Ev(ThuHai.AddHours(6), "ReviewFlashcard:x") }));
        Assert.Equal(1, r.Days[0].Count);
        Assert.Equal(1.0, r.ActiveDays.Now);
        Assert.Equal(0.0, r.ActiveDays.Before);
    }

    [Fact]
    public void ChiDemHoatDongHoc()
    {
        var r = Build(Vao(new[]
        {
            Ev(ThuHai.AddHours(9), "Login"),
            Ev(ThuHai.AddDays(1).AddHours(9), "DailyChallenge:abc"),
            Ev(ThuHai.AddDays(2).AddHours(9), "UpdateProfile"),
        }));
        Assert.Equal(0.0, r.ActiveDays.Now);
        Assert.True(r.IsEmpty);
    }

    [Fact]
    public void SoSanhHaiTuan_VaBoQuaNgoaiKhoang()
    {
        var r = Build(Vao(
            new[]
            {
                Ev(ThuHai.AddHours(8), "RagChat:s"), Ev(ThuHai.AddHours(9), "RagChat:s"),
                Ev(ThuHai.AddDays(1).AddHours(8), "SubmitQuiz:q:80"),
                Ev(ThuHai.AddDays(-3).AddHours(8), "RagChat:s"),           // tuần trước
                Ev(ThuHai.AddDays(-20).AddHours(8), "RagChat:s"),          // ngoài khoảng — bỏ qua
                Ev(ThuHai.AddDays(9).AddHours(8), "RagChat:s"),            // tuần sau — bỏ qua
            },
            new[] { Bai(ThuHai.AddDays(1).AddHours(8), 80), Bai(ThuHai.AddDays(-2).AddHours(8), 60) }));

        Assert.Equal(2.0, r.ActiveDays.Now);
        Assert.Equal(1.0, r.ActiveDays.Before);
        Assert.Equal(2.0, r.Chats.Now);
        Assert.Equal(1.0, r.Chats.Before);
        Assert.Equal(1.0, r.Quizzes.Now);
        Assert.Equal(80.0, r.AvgScoreNow);
        Assert.Equal(60.0, r.AvgScoreBefore);
        Assert.Single(r.AttemptsThisWeek);
    }

    [Fact]
    public void TiLeGhiNho_DemMucHaiTroLenLaNhoDuoc()
    {
        var r = Build(Vao(new[]
        {
            Ev(ThuHai.AddHours(8), "ReviewFlashcard:a", "{\"rating\":1}"),
            Ev(ThuHai.AddHours(8), "ReviewFlashcard:b", "{\"rating\":2}"),
            Ev(ThuHai.AddHours(8), "ReviewFlashcard:c", "{\"rating\":3}"),
            Ev(ThuHai.AddHours(8), "ReviewFlashcard:d", "{\"rating\":4}"),
            Ev(ThuHai.AddHours(8), "ReviewFlashcard:e", null),          // không có mức ⇒ không vào mẫu số
        }));
        Assert.Equal(5.0, r.Reviews.Now);
        Assert.Equal(75.0, r.RetentionPercent);
    }

    [Theory]
    [InlineData(null, null)]
    [InlineData("", null)]
    [InlineData("{hỏng", null)]
    [InlineData("[]", null)]
    [InlineData("{\"rating\":\"3\"}", null)]
    [InlineData("{\"rating\":4,\"stability\":1.2}", 4)]
    public void ParseRating_KhoanDung(string? json, int? ky)
        => Assert.Equal(ky, ParseRating(json));

    [Fact]
    public void ThoiGian_CongQuizThatVaUocTinh_VaChanBaiDeQuenMo()
    {
        var ev = Enumerable.Range(0, 6).Select(_ => Ev(ThuHai.AddHours(8), "ReviewFlashcard:x"))
            .Concat(new[] { Ev(ThuHai.AddHours(9), "RagChat:s"), Ev(ThuHai.AddHours(9), "RagChat:s") });
        var r = Build(Vao(ev, new[] { Bai(ThuHai.AddHours(10), 70, giay: 630) }));
        // 630 + 6×10 + 2×45 = 780 giây = 13 phút
        Assert.Equal(13.0, r.Minutes.Now);

        var deQuen = Build(Vao(null, new[] { Bai(ThuHai.AddHours(10), 70, giay: 50_000) }));
        Assert.Equal(MaxSecondsPerAttempt / 60.0, deQuen.Minutes.Now);
    }

    // ── Chủ đề ────────────────────────────────────────────────────────────────────────────────

    private static readonly Dictionary<string, double> Truoc = new() { ["A"] = 40, ["B"] = 70, ["C"] = 50 };
    private static readonly Dictionary<string, double> Nay = new() { ["A"] = 55, ["B"] = 60, ["C"] = 51, ["D"] = 30 };

    [Fact]
    public void ChuDe_TienBoGiamVaDungYen()
    {
        var r = Build(Vao(truoc: Truoc, nay: Nay));
        Assert.True(r.HasTopicHistory);
        var tien = Assert.Single(r.Improved);
        Assert.Equal("A", tien.Topic);
        Assert.Equal(15.0, tien.Delta);
        var giam = Assert.Single(r.Declined);
        Assert.Equal("B", giam.Topic);
        // C đổi 1 điểm (< ngưỡng) ⇒ đứng yên; D không có mốc trước ⇒ không so được.
        Assert.DoesNotContain(r.Improved.Concat(r.Declined), t => t.Topic is "C" or "D");
    }

    [Fact]
    public void ChuDe_YeuNhatSapTangDan()
        => Assert.Equal(new[] { "D", "C", "A" }, Build(Vao(nay: Nay)).Weakest.Select(w => w.Topic));

    [Fact]
    public void ChuDe_ThieuMotMoc_KhongCoLichSu()
    {
        var r = Build(Vao(truoc: null, nay: Nay));
        Assert.False(r.HasTopicHistory);
        Assert.Empty(r.Improved);
        Assert.NotEmpty(r.Weakest);
    }

    // ── Câu chữ ───────────────────────────────────────────────────────────────────────────────

    [Fact]
    public void DiemSang_HocDeu()
    {
        var ev = Enumerable.Range(0, 5).Select(i => Ev(ThuHai.AddDays(i).AddHours(8), "RagChat:s"))
            .Concat(new[] { Ev(ThuHai.AddDays(-7).AddHours(8), "RagChat:s"), Ev(ThuHai.AddDays(-6).AddHours(8), "RagChat:s") });
        // Đứng ở Chủ nhật để cả 5 ngày đều đã qua.
        var r = Build(Vao(ev, bayGio: ThuHai.AddDays(6).AddHours(20)));
        Assert.Contains("Học đều 5/7 ngày, nhiều hơn tuần trước 3 ngày.", r.Highlights);
    }

    [Fact]
    public void DiemSang_DiemQuizTang()
    {
        var r = Build(Vao(null, new[] { Bai(ThuHai.AddHours(8), 85), Bai(ThuHai.AddDays(-3), 70) }));
        Assert.Contains(r.Highlights, h => h.StartsWith("Điểm quiz trung bình tăng 15 điểm"));
    }

    [Fact]
    public void ViecNenLam_UuTienChuDeYeuRoiChuDeTutRoiThe()
    {
        var r = Build(Vao(truoc: Truoc, nay: Nay, denHan: 20));
        Assert.Equal(new[] { StepKind.Topic, StepKind.Topic, StepKind.Topic, StepKind.Flashcards }, r.NextSteps.Select(s => s.Kind));
        Assert.Equal(new[] { "D", "C", "B" }, r.NextSteps.Take(3).Select(s => s.Topic));
        Assert.Contains("khoảng 3 thẻ mỗi ngày", r.NextSteps[3].Text);
        Assert.True(r.NextSteps.Count <= MaxNextSteps);
    }

    [Fact]
    public void TuanTrong_GoiYDatLichVaLamQuiz()
    {
        var r = Build(Vao());
        Assert.True(r.IsEmpty);
        Assert.Contains(r.NextSteps, s => s.Kind == StepKind.Schedule);
        Assert.Contains(r.NextSteps, s => s.Kind == StepKind.Quiz);
    }

    // ── Tuần hiện tại / tuần đã qua ───────────────────────────────────────────────────────────

    [Fact]
    public void TuanHienTai_DanhDauNgayChuaToi()
    {
        var r = Build(Vao());
        Assert.True(r.IsCurrentWeek);
        Assert.False(r.Days[2].IsFuture);   // thứ Tư = hôm nay
        Assert.True(r.Days[3].IsFuture);
        Assert.Equal(new[] { "T2", "T3", "T4", "T5", "T6", "T7", "CN" }, r.Days.Select(d => d.Label));
    }

    [Fact]
    public void TuanDaQua_BoTheDenHanVaChuoiNgay()
    {
        var r = Build(Vao(denHan: 50, chuoi: 9, thuHai: ThuHai.AddDays(-7)));
        Assert.False(r.IsCurrentWeek);
        Assert.Equal(0, r.DueNext7Days);
        Assert.Equal(0, r.CurrentStreak);
        Assert.DoesNotContain(r.Days, d => d.IsFuture);
        Assert.DoesNotContain(r.NextSteps, s => s.Kind == StepKind.Flashcards);
    }

    [Fact]
    public void DauVaoNull_KhongNem()
    {
        var r = Build(new Input(ThuHai, null!, null!, null, null, 0, 0, BayGio));
        Assert.True(r.IsEmpty);
        Assert.Equal(7, r.Days.Count);
    }
}
