using Xunit;
using Zenith.Application.Features.Flashcards;
using Zenith.Application.Features.Flashcards.Queries;

namespace Zenith.Application.Tests;

/// <summary>
/// 🆕 (2026-12-11, đợt 53) Cá nhân hoá FSRS:
///  ① Cổng kiểm định thống kê của FsrsOptimizer — người học TRUNG BÌNH không được nhận nhầm bộ "riêng"; người quên nhanh có
///     đủ dữ liệu thì được nhận, và lịch học được gần đáp án hơn lịch chung.
///  ② Phòng thử nghiệm FsrsLab — tất định, nhớ lại kết quả, chặn đầu vào.
///  ③ Trạng thái "Nhịp quên của bạn".
/// Hạt giống 1001–1003 nằm trong bộ 20 hạt giống "mới" dùng để kiểm chứng cổng (không dùng lúc thiết kế cổng).
/// </summary>
public class Dot53Tests
{
    // ── ① Cổng kiểm định ────────────────────────────────────────────────────────────────────────

    [Theory]
    [InlineData(30, 8, 1001UL)]
    [InlineData(30, 8, 1002UL)]
    [InlineData(30, 8, 1003UL)]
    [InlineData(60, 12, 1001UL)]
    public void NguoiHocTrungBinh_KhongBaoGioDuocNhanBoRieng(int soThe, int soLan, ulong hat)
    {
        // Trước đợt 53, với 30 × 8 bộ huấn luyện NHẬN NHẦM 8/20 người học trung bình (hạt giống 1001–1020).
        var logs = FsrsLab.Simulate(FsrsScheduler.DefaultParameters, soThe, soLan, hat);
        var kq = FsrsOptimizer.Optimize(logs);
        Assert.False(kq.Accepted, kq.Reason);
        Assert.Equal(FsrsScheduler.DefaultParameters, kq.Parameters);
    }

    [Fact]
    public void NguoiQuenNhanh_DuDuLieu_DuocNhan_VaLichGanDapAnHonLichChung()
    {
        var lab = FsrsLab.Run(FsrsLab.LearnerProfile.QuenNhanh, 60, 12, seedIndex: 0);
        Assert.True(lab.Result.Accepted, lab.Result.Reason);
        Assert.True(lab.Result.BaselineValidationLoss - lab.Result.TrainedValidationLoss
                    > FsrsOptimizer.SignificanceZ * lab.Result.GainStandardError);

        // Khoảng ôn sau lần 2 (lệch theo tỉ lệ log): bộ học được phải gần đáp án hơn bộ chung.
        static double Lech(int a, int b) => Math.Abs(Math.Log((double)a / b));
        Assert.True(Lech(lab.CandidateSchedule![1], lab.TrueSchedule[1]) < Lech(lab.CommunitySchedule[1], lab.TrueSchedule[1]),
            $"học được {lab.CandidateSchedule[1]} ngày, chung {lab.CommunitySchedule[1]}, đáp án {lab.TrueSchedule[1]}");
        Assert.True(Math.Abs(lab.CandidateRecall!.Value - lab.TrueRecall) < Math.Abs(lab.CommunityRecall - lab.TrueRecall));
    }

    [Fact]
    public void TuChoi_VanTraBoUngVienVaSaiSo_DeMinhBach()
    {
        var lab = FsrsLab.Run(FsrsLab.LearnerProfile.TrungBinh, 60, 12, seedIndex: 1);
        Assert.False(lab.Result.Accepted);
        Assert.NotNull(lab.Result.CandidateParameters);
        Assert.NotNull(lab.CandidateSchedule);
        Assert.True(double.IsFinite(lab.Result.GainStandardError) && lab.Result.GainStandardError > 0);
        Assert.Equal(FsrsScheduler.DefaultParameters, lab.Result.Parameters);   // bộ DÙNG vẫn là bộ chung
    }

    [Fact]
    public void ThieuDuLieu_KhongCoUngVien()
    {
        var kq = FsrsOptimizer.Optimize(FsrsLab.Simulate(FsrsScheduler.DefaultParameters, 10, 4, 7));
        Assert.False(kq.Accepted);
        Assert.Null(kq.CandidateParameters);
        Assert.Contains("cần tối thiểu", kq.Reason);
    }

    [Fact]
    public void LossTheoThe_CongLaiDungBangEvaluate()
    {
        // Sai số chuẩn tính trên tổng theo thẻ — tổng đó phải khớp từng lần ôn với Evaluate, không thì cổng kiểm định
        // đang chấm một tập dự đoán khác với tập log-loss báo ra.
        var logs = FsrsLab.Simulate(FsrsLab.ParametersFor(FsrsLab.LearnerProfile.QuenNhanh), 30, 8, 1001);
        var moc = FsrsOptimizer.SplitPoint(logs);
        var ev = FsrsOptimizer.Evaluate(logs, FsrsScheduler.DefaultParameters, moc);
        var theoThe = FsrsOptimizer.ValidationLossByCard(logs, FsrsScheduler.DefaultParameters, moc);
        Assert.Equal(ev.ValidationCount, theoThe.Values.Sum(x => x.Count));
        Assert.Equal(ev.ValidationLoss, theoThe.Values.Sum(x => x.Sum) / ev.ValidationCount, 10);
    }

    // ── ② Phòng thử nghiệm ─────────────────────────────────────────────────────────────────────

    [Fact]
    public void PhongThuNghiem_TatDinh_NhoLaiKetQua_ChanDauVao()
    {
        var a = FsrsLab.Run(FsrsLab.LearnerProfile.TrungBinh, 30, 8, 0);
        var b = FsrsLab.Run(FsrsLab.LearnerProfile.TrungBinh, 30, 8, 0);
        Assert.Same(a, b);   // lần hai lấy lại, không tính lại

        var c = FsrsLab.Run(FsrsLab.LearnerProfile.TrungBinh, cards: 10_000, reviewsPerCard: -5, seedIndex: 99);
        Assert.Equal(FsrsLab.MaxCards, c.Cards);
        Assert.Equal(FsrsLab.MinReviewsPerCard, c.ReviewsPerCard);
        Assert.Equal(FsrsLab.Seeds[^1], c.Seed);
        Assert.Equal(c.Cards * c.ReviewsPerCard, c.Reviews);
    }

    [Fact]
    public void LichOnBoChung_DungSoDaBiet()
    {
        // Mốc để đọc bảng trên trang: bộ chung hẹn 2 → 11 → 46 → 163 → 498 ngày; sau 7 ngày còn nhớ ~81%.
        Assert.Equal(new[] { 2, 11, 46, 163, 498 }, FsrsLab.Schedule(FsrsScheduler.DefaultParameters));
        Assert.InRange(FsrsLab.RecallAfterFirstGood(FsrsScheduler.DefaultParameters), 0.80, 0.82);
    }

    [Fact]
    public void HoSoNguoiHoc_QuenNhanhHenSomHon_NhoLauHenMuonHon()
    {
        var chung = FsrsLab.Schedule(FsrsScheduler.DefaultParameters);
        Assert.True(FsrsLab.Schedule(FsrsLab.ParametersFor(FsrsLab.LearnerProfile.QuenNhanh))[1] < chung[1]);
        Assert.True(FsrsLab.Schedule(FsrsLab.ParametersFor(FsrsLab.LearnerProfile.NhoLau))[1] > chung[1]);
        Assert.Equal(FsrsScheduler.DefaultParameters, FsrsLab.ParametersFor(FsrsLab.LearnerProfile.TrungBinh));
        Assert.NotSame(FsrsScheduler.DefaultParameters, FsrsLab.ParametersFor(FsrsLab.LearnerProfile.TrungBinh));   // bản sao
    }

    // ── ③ Trạng thái "Nhịp quên của bạn" ────────────────────────────────────────────────────────

    [Theory]
    [InlineData(0, 0, 150)]
    [InlineData(75, 50, 75)]
    [InlineData(149, 99, 1)]
    [InlineData(400, 100, 0)]
    public void TrangThai_TienDoVaSoConThieu(int soLanOn, int phanTram, int conThieu)
    {
        var tt = new FsrsStatusDto(false, null, soLanOn, GetFsrsStatusQueryHandler.Threshold);
        Assert.Equal(phanTram, tt.ProgressPercent);
        Assert.Equal(conThieu, tt.Remaining);
    }
}
