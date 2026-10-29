using Xunit;
using Zenith.Application.Common.DTOs.Analysis;
using Zenith.Application.Features.Analysis;

namespace Zenith.Application.Tests;

/// <summary>
/// 🆕 (2026-09-02, đợt 3) Test cho StudyPlanBuilder — nơi chứa quyết định sư phạm của hệ
/// thống: yếu tới mức nào thì làm gì.
///
/// ⚠️ Mọi con số kỳ vọng dưới đây đã được ĐỐI CHIẾU bằng một bản mô phỏng thuật toán viết
/// bằng Python trước khi viết test (kỹ thuật đã bắt được lỗi thật ở SemanticChunker và
/// WeaknessTrend). Chính bản mô phỏng đó đã lộ ra một thứ tự vô lý — chủ đề 95% bỏ quên lâu
/// bị xếp trên chủ đề 80% đang hổng — dẫn tới việc hạ trần điểm "quên" cho chủ đề đã vững.
/// </summary>
public class StudyPlanBuilderTests
{
    private static readonly DateTime Now = new(2026, 9, 2, 12, 0, 0, DateTimeKind.Utc);

    private static StudyPlanBuilder.TopicSignal Sig(
        string topic, double accuracy, int total, int? daysAgo = 1, double? previous = null)
        => new(
            Topic: topic,
            AccuracyPercent: accuracy,
            TotalQuestions: total,
            CorrectCount: (int)Math.Round(accuracy * total / 100),
            LastPracticedAt: daysAgo.HasValue ? Now.AddDays(-daysAgo.Value) : null,
            PreviousAccuracyPercent: previous);

    // ── Thang bốn bậc hành động ────────────────────────────────────────────

    [Theory]
    [InlineData(0.0,   StudyActionKind.DocLaiTaiLieu)]
    [InlineData(39.9,  StudyActionKind.DocLaiTaiLieu)]
    [InlineData(40.0,  StudyActionKind.OnFlashcard)]
    [InlineData(69.9,  StudyActionKind.OnFlashcard)]
    [InlineData(70.0,  StudyActionKind.LamQuizNgan)]
    [InlineData(89.9,  StudyActionKind.LamQuizNgan)]
    [InlineData(90.0,  StudyActionKind.ChongQuen)]
    [InlineData(100.0, StudyActionKind.ChongQuen)]
    public void ChooseAction_DungNguongTungBac(double accuracy, StudyActionKind mongDoi)
    {
        Assert.Equal(mongDoi, StudyPlanBuilder.ChooseAction(accuracy, daysSinceLastPractice: 1));
    }

    [Fact]
    public void ChuaCoNen_ThiKHONGBaoGioBaoLamThemQuiz()
    {
        // Đây là quyết định sư phạm quan trọng nhất của lớp này: làm quiz là hành vi ĐO chứ
        // không phải hành vi HỌC. Bắt người đang đúng 25% làm thêm quiz chỉ khiến họ sai tiếp.
        var plan = StudyPlanBuilder.Build(new[] { Sig("Mạng", 25.0, 8) }, Now);

        Assert.Single(plan.Items);
        Assert.Equal(StudyActionKind.DocLaiTaiLieu, plan.Items[0].Action);
        Assert.NotEqual(StudyActionKind.LamQuizNgan, plan.Items[0].Action);
    }

    // ── Nguyên tắc ①: không kết luận từ dữ liệu mỏng ───────────────────────

    [Fact]
    public void DuoiNguongTinCay_ThiBoQuaVaDemLai()
    {
        // Sai sạch 2 câu vẫn KHÔNG bị kết luận là yếu — có thể chỉ là đọc lướt.
        var plan = StudyPlanBuilder.Build(
            new[] { Sig("Mỏng", 0.0, 2), Sig("Đủ", 30.0, 6) }, Now);

        Assert.Single(plan.Items);
        Assert.Equal("Đủ", plan.Items[0].Topic);
        Assert.Equal(1, plan.SkippedThinDataTopics);
    }

    [Fact]
    public void DungDungNguongTinCay_ThiDuocXet()
    {
        var plan = StudyPlanBuilder.Build(
            new[] { Sig("Vừa đủ", 0.0, StudyPlanBuilder.MinQuestionsForConfidence) }, Now);

        Assert.Single(plan.Items);
        Assert.Equal(0, plan.SkippedThinDataTopics);
    }

    // ── Chủ đề đã vững ─────────────────────────────────────────────────────

    [Fact]
    public void DaVungVaMoiOn_ThiKhongDuaVaoKeHoach()
    {
        var plan = StudyPlanBuilder.Build(
            new[] { Sig("X", 95.0, 10, daysAgo: 2), Sig("Y", 100.0, 5, daysAgo: 0) }, Now);

        Assert.Empty(plan.Items);
        Assert.True(plan.AllTopicsHealthy);
    }

    [Fact]
    public void DaVungNhungLauKhongOn_ThiVaoDienChongQuen()
    {
        var plan = StudyPlanBuilder.Build(new[] { Sig("X", 95.0, 10, daysAgo: 30) }, Now);

        Assert.Single(plan.Items);
        Assert.Equal(StudyActionKind.ChongQuen, plan.Items[0].Action);
        Assert.False(plan.AllTopicsHealthy);
    }

    [Fact]
    public void MoiChuDeDeuMongThiKHONGPhaiLaKhoeManh()
    {
        // Phân biệt "đã xét và thấy ổn" với "chưa đủ dữ liệu để xét" — hai câu thông báo trên
        // giao diện hoàn toàn khác nhau, không được lẫn.
        var plan = StudyPlanBuilder.Build(new[] { Sig("A", 0.0, 1), Sig("B", 0.0, 2) }, Now);

        Assert.Empty(plan.Items);
        Assert.False(plan.AllTopicsHealthy);
        Assert.Equal(2, plan.SkippedThinDataTopics);
    }

    // ── Điểm ưu tiên ───────────────────────────────────────────────────────

    [Fact]
    public void ChuDeDangTut_UuTienCaoHonChuDeDungYenCungMuc()
    {
        var plan = StudyPlanBuilder.Build(new[]
        {
            Sig("Tụt",      60.0, 10, previous: 80.0),
            Sig("Đứng yên", 60.0, 10, previous: 60.0)
        }, Now);

        Assert.Equal("Tụt", plan.Items[0].Topic);
        Assert.Equal(60, plan.Items[0].Priority);   // 40 + min(20, 20)
        Assert.Equal(40, plan.Items[1].Priority);
    }

    [Theory]
    [InlineData(7,  50)]   // đúng ngưỡng ⇒ chưa cộng gì
    [InlineData(8,  52)]   // 50 + 1*1.5 = 51.5 → làm tròn 52
    [InlineData(20, 70)]   // 50 + 13*1.5 = 69.5 nhưng trần 20 ⇒ 70
    [InlineData(60, 70)]   // đã chạm trần, để lâu hơn nữa cũng không tăng thêm
    public void DiemQuen_CongTheoNgayNhungCoTran(int soNgay, int mongDoi)
    {
        Assert.Equal(mongDoi, StudyPlanBuilder.Priority(50.0, soNgay, null));
    }

    [Theory]
    [InlineData(10.0,  65)]   // 70 - 5
    [InlineData(40.0,  55)]   // 70 - min(15, 20) = 55
    [InlineData(100.0, 55)]   // đã chạm trần 15
    public void DangTienBo_ChiHaMotNuaMucTangVaCoTran(double delta, int mongDoi)
    {
        // Hạ hết mức tăng thì một chủ đề 30% dù đang tiến bộ vẫn bị đẩy văng khỏi kế hoạch —
        // trong khi 30% vẫn là 30%, vẫn cần ôn.
        Assert.Equal(mongDoi, StudyPlanBuilder.Priority(30.0, 1, delta));
    }

    [Fact]
    public void ChuDeDaVungBoQuenLau_KhongDuocChenLenTrenChuDeDangHong()
    {
        // ⭐ Ca này chính là lỗi mà bản mô phỏng Python bắt được: với trần quên đồng nhất 20,
        // chủ đề 95% bỏ quên 30 ngày (5+20=25) xếp TRÊN chủ đề 80% vừa ôn (20) — hệ thống bảo
        // người học đi ôn lại chỗ mạnh nhất trước chỗ đang hổng.
        var plan = StudyPlanBuilder.Build(new[]
        {
            Sig("Gần vững", 80.0, 10, daysAgo: 1),
            Sig("Vững cũ",  95.0, 10, daysAgo: 30)
        }, Now);

        Assert.Equal("Gần vững", plan.Items[0].Topic);
        Assert.Equal(20, plan.Items[0].Priority);
        Assert.Equal(15, plan.Items[1].Priority);   // 5 + min(10, 34.5)
    }

    [Fact]
    public void DiemUuTien_LuonNamTrong0Den100()
    {
        Assert.InRange(StudyPlanBuilder.Priority(0.0, 365, -100.0), 0, 100);
        Assert.InRange(StudyPlanBuilder.Priority(100.0, 0, 100.0), 0, 100);
    }

    // ── Sắp xếp và cắt danh sách ───────────────────────────────────────────

    [Fact]
    public void HoaDiemUuTien_ThiPhaHoaTATDINHTheoTenChuDe()
    {
        // Bẫy #18 (WeaknessTrend) đã sụp một lần vì luật phá hoà không tất định: cùng dữ liệu
        // mà hai lần tải trang ra hai thứ tự khác nhau, trông như hệ thống đang đổi ý.
        var xuoi  = StudyPlanBuilder.Build(new[] { Sig("Zeta", 50.0, 4), Sig("Alpha", 50.0, 4) }, Now);
        var nguoc = StudyPlanBuilder.Build(new[] { Sig("Alpha", 50.0, 4), Sig("Zeta", 50.0, 4) }, Now);

        Assert.Equal("Alpha", xuoi.Items[0].Topic);
        Assert.Equal(xuoi.Items.Select(i => i.Topic), nguoc.Items.Select(i => i.Topic));
    }

    [Fact]
    public void NhieuViecQua_ThiCatConToiDa4()
    {
        var signals = Enumerable.Range(1, 6).Select(i => Sig($"T{i}", 10.0 * i, 5)).ToList();

        var plan = StudyPlanBuilder.Build(signals, Now);

        Assert.Equal(StudyPlanBuilder.MaxItems, plan.Items.Count);
        Assert.Equal(new[] { "T1", "T2", "T3", "T4" }, plan.Items.Select(i => i.Topic));
    }

    [Fact]
    public void SapXepGiamDanTheoDiemUuTien()
    {
        var plan = StudyPlanBuilder.Build(new[]
        {
            Sig("Cao",  80.0, 10),
            Sig("Thấp", 20.0, 10),
            Sig("Giữa", 50.0, 10)
        }, Now);

        Assert.Equal(new[] { "Thấp", "Giữa", "Cao" }, plan.Items.Select(i => i.Topic));
        Assert.True(plan.Items[0].Priority > plan.Items[1].Priority);
        Assert.True(plan.Items[1].Priority > plan.Items[2].Priority);
    }

    // ── Nội dung hiển thị ──────────────────────────────────────────────────

    [Fact]
    public void KhongCoChuDeNao_TraVeKeHoachRong_KhongNemLoi()
    {
        var plan = StudyPlanBuilder.Build(Array.Empty<StudyPlanBuilder.TopicSignal>(), Now);

        Assert.Empty(plan.Items);
        Assert.False(plan.AllTopicsHealthy);
        Assert.Equal(0, plan.SkippedThinDataTopics);
    }

    [Fact]
    public void MoiViec_DeuCoLyDoNoiBangSoLieuThatCuaNguoiHoc()
    {
        var plan = StudyPlanBuilder.Build(new[] { Sig("Giao thức TCP", 32.0, 25, daysAgo: 12) }, Now);

        var item = plan.Items[0];
        Assert.Contains("Giao thức TCP", item.Reason);
        Assert.Contains("32", item.Reason);
        Assert.Contains("12 ngày", item.Reason);      // nhắc luôn chuyện lâu chưa ôn
        Assert.Equal(17, item.WrongCount);            // 25 - round(32% * 25) = 25 - 8
        Assert.Equal(12, item.DaysSinceLastPractice);
    }

    [Fact]
    public void KhongBietLanCuoiOnKhiNao_ThiKhongDoanBua()
    {
        var plan = StudyPlanBuilder.Build(new[] { Sig("X", 50.0, 10, daysAgo: null) }, Now);

        Assert.Equal(-1, plan.Items[0].DaysSinceLastPractice);
        Assert.DoesNotContain("ngày bạn chưa đụng", plan.Items[0].Reason);
    }

    [Fact]
    public void ChuaCoMocSoSanh_ThiDeltaLaNull_KhongPhaiSo0()
    {
        // 0 nghĩa là "đo rồi, không đổi"; null nghĩa là "chưa có gì để so". Giao diện hiển thị
        // hai trường hợp này khác nhau nên không được gộp.
        var plan = StudyPlanBuilder.Build(new[] { Sig("X", 50.0, 10) }, Now);

        Assert.Null(plan.Items[0].DeltaVsPrevious);
    }

    [Fact]
    public void NhanHanhDong_KhongBoTrongVoiBatKyBacNao()
    {
        foreach (StudyActionKind action in Enum.GetValues(typeof(StudyActionKind)))
            Assert.False(string.IsNullOrWhiteSpace(StudyPlanBuilder.ActionLabel(action)));
    }

    [Fact]
    public void ThoiGianTruyenTuNgoaiVao_KetQuaTaiLapDuoc()
    {
        // Quy ước chung của mọi hàm thuần trong dự án: không gọi DateTime.UtcNow bên trong.
        var signals = new[] { Sig("X", 50.0, 10, daysAgo: 20) };

        var lan1 = StudyPlanBuilder.Build(signals, Now);
        var lan2 = StudyPlanBuilder.Build(signals, Now);

        Assert.Equal(lan1.Items[0].Priority, lan2.Items[0].Priority);
        Assert.Equal(lan1.Items[0].Reason, lan2.Items[0].Reason);
    }
}
