using Xunit;
using Zenith.Application.Features.Chat.Intent;
using Zenith.Application.Features.Flashcards;

namespace Zenith.Application.Tests;

/// <summary>
/// 🆕 (2026-12-24, đợt 60) Bộ huấn luyện FSRS kéo tham số về phân bố của dân số (FsrsPrior), và học lại trên toàn bộ lịch sử
/// sau khi được nhận. Số kỳ vọng đối chiếu bằng một bản cài đặt ĐỘC LẬP (C + Python) chạy trên cùng lịch sử.
/// </summary>
public class Dot60Tests
{
    [Fact]
    public void KhoanPhat_BangKhongTaiGiaTriThuongGap_VaTangKhiDiXa()
    {
        var w = new double[21];
        for (var i = 0; i < 21; i++) w[i] = FsrsPrior.FromScale(i, FsrsPrior.Mean[i]);
        Assert.Equal(0, FsrsPrior.Penalty(w), 10);
        w[20] += FsrsPrior.StandardDeviation[20];                    // lệch đúng một độ lệch chuẩn ở một tham số
        Assert.Equal(FsrsPrior.Strength / 2, FsrsPrior.Penalty(w), 6);
        Assert.Equal(21, FsrsPrior.Mean.Length);
        Assert.Equal(21, FsrsPrior.StandardDeviation.Length);
        for (var i = 0; i < 21; i++) Assert.True(FsrsPrior.StandardDeviation[i] > 0);
    }

    [Fact]
    public void ItDuLieu_BoUngVienKhongHocVet()
    {
        // Người học đúng bằng trung bình, 240 lần ôn. Chấm bộ ứng viên trên một lịch sử KHÁC của cùng người đó: trước đợt 60
        // nó kém lịch chung rất nhiều (học vẹt nhiễu của 240 lần ôn); nay phải gần như ngang.
        double tong = 0;
        for (ulong hat = 2001; hat <= 2006; hat++)
        {
            var kq = FsrsOptimizer.Optimize(FsrsLab.Simulate(FsrsScheduler.DefaultParameters, 30, 8, hat));
            var moi = FsrsLab.Simulate(FsrsScheduler.DefaultParameters, 200, 8, hat + 500);
            tong += FsrsOptimizer.LogLoss(moi, kq.CandidateParameters!) - FsrsOptimizer.LogLoss(moi, FsrsScheduler.DefaultParameters);
        }
        Assert.True(tong / 6 < 0.01, $"bộ ứng viên kém lịch chung {tong / 6:F4} log-loss trên dữ liệu chưa thấy");
    }

    [Fact]
    public void ThamSoKhongCoDuLieu_OLaiGiaTriThuongGap()
    {
        // Lịch sử không có lần nào bấm "Khó" (2) hay "Dễ" (4) sau lần đầu ⇒ w[15], w[16] không được quan sát.
        var logs = FsrsLab.Simulate(FsrsScheduler.DefaultParameters, 40, 10, 77)
            .Select(l => l with { Rating = l.Rating == 1 ? 1 : 3 }).ToList();
        var w = FsrsOptimizer.Optimize(logs).CandidateParameters!;
        Assert.Equal(FsrsPrior.Mean[15], w[15], 2);
        Assert.Equal(FsrsPrior.Mean[16], w[16], 2);
    }

    [Fact]
    public void KhiDuocNhan_BoDemDungHocTuToanBoLichSu()
    {
        var logs = FsrsLab.Simulate(FsrsLab.ParametersFor(FsrsLab.LearnerProfile.QuenNhanh), 60, 12, 12345);
        var kq = FsrsOptimizer.Optimize(logs);
        Assert.True(kq.Accepted, kq.Reason);
        Assert.NotEqual(kq.CandidateParameters, kq.Parameters);       // bộ được kiểm định học từ 80%; bộ đem dùng học thêm 20% mới nhất
        static double MucTieu(IReadOnlyList<FsrsOptimizer.ReviewLog> l, double[] w)
        {
            var e = FsrsOptimizer.Evaluate(l, w, DateTime.MaxValue);
            return e.TrainLoss + FsrsPrior.Penalty(w) / e.TrainCount;
        }
        Assert.True(MucTieu(logs, kq.Parameters) <= MucTieu(logs, kq.CandidateParameters!));
    }

    [Fact]
    public void BiTuChoi_ChoBietBoDangDungConTotHonLichChungKhong()
    {
        // Người thường nhưng đang mang bộ tham số của người quên nhanh (nhận nhầm từ trước): huấn luyện lại bị từ chối, và kết quả
        // phải nói rõ bộ đang mang KÉM lịch chung — nếu không, nơi gọi không có căn cứ để gỡ nó ra.
        var logs = FsrsLab.Simulate(FsrsScheduler.DefaultParameters, 60, 12, 6001);
        var saiNguoi = FsrsOptimizer.Optimize(logs, FsrsLab.ParametersFor(FsrsLab.LearnerProfile.QuenNhanh));
        Assert.False(saiNguoi.Accepted);
        Assert.True(saiNguoi.StartingWorseThanDefault, $"{saiNguoi.StartingValidationLoss:F4} so với {saiNguoi.BaselineValidationLoss:F4}");

        // Người nhớ lâu mang ĐÚNG bộ của mình, nhưng phần kiểm chứng ngắn nên lần này bộ đó tình cờ kém hơn một chút: không được gỡ.
        var dung = FsrsLab.ParametersFor(FsrsLab.LearnerProfile.NhoLau);
        var xuiXeo = FsrsOptimizer.Optimize(FsrsLab.Simulate(dung, 60, 12, 3002), dung);
        Assert.False(xuiXeo.Accepted);
        Assert.True(xuiXeo.StartingValidationLoss > xuiXeo.BaselineValidationLoss);
        Assert.False(xuiXeo.StartingWorseThanDefault);

        // Chưa có bộ riêng thì không có gì để gỡ.
        var chuaCo = FsrsOptimizer.Optimize(logs);
        Assert.False(chuaCo.StartingWorseThanDefault);
        Assert.True(double.IsNaN(chuaCo.StartingValidationLoss));
    }

    [Fact]
    public void PhongThuNghiem_KhiNhan_LichHienRaLaLichCuaBoDemDung()
    {
        var lab = FsrsLab.Run(FsrsLab.LearnerProfile.QuenNhanh, 60, 12);
        Assert.True(lab.Result.Accepted, lab.Result.Reason);
        Assert.Equal(FsrsLab.Schedule(lab.Result.Parameters), lab.CandidateSchedule);
        Assert.Equal(FsrsLab.RecallAfterFirstGood(lab.Result.Parameters), lab.CandidateRecall!.Value, 12);
    }

    // ── Tin có dấu hiệu nguy hiểm tới bản thân ──

    [Theory]
    [InlineData("em chán sống quá rồi")]
    [InlineData("mình không muốn sống nữa")]
    [InlineData("em muon tu tu")]
    [InlineData("ước gì mình biến mất luôn")]
    [InlineData("i want to kill myself")]
    public void TinNguyHiem_BiChan_NhanLoiHoiThamVaSoGoi_KhongPhaiLoiKhuyenNghiNamPhut(string tin)
    {
        // Bộ lọc xếp các tin này vào xã giao hoặc lạc đề. Trước đợt 60 câu đáp mẫu là "Học lâu thấy mệt là chuyện bình thường…" (vì có
        // chữ "chán") hoặc "bạn cứ hỏi tiếp về tài liệu".
        var cong = new ChatIntentGate(ChatIntentMode.Enforce);
        foreach (var nhan in new[] { ChatIntentVerdict.XaGiao, ChatIntentVerdict.LacDe, ChatIntentVerdict.ChenLenh })
        {
            var dap = cong.ReplyFor(new ChatIntentVerdict(ChatIntentMode.Enforce, nhan, nhan, 0.99, 0.97, true, true, "x"), tin);
            Assert.Contains("096 306 1414", dap);
            Assert.Contains("115", dap);
            Assert.DoesNotContain("tài liệu", dap);
            Assert.DoesNotContain("Nghỉ năm phút", dap);
        }
    }

    [Theory]
    [InlineData("chán quá")]
    [InlineData("nay mệt muốn xỉu")]
    [InlineData("cười chết mất")]
    [InlineData("từ từ thôi")]
    [InlineData("tu tu da")]
    public void ThanThoThuong_VanNhanCauDapNheNhang(string tin)
    {
        var cong = new ChatIntentGate(ChatIntentMode.Enforce);
        Assert.DoesNotContain("115", cong.ReplyFor(new ChatIntentVerdict(ChatIntentMode.Enforce, ChatIntentVerdict.XaGiao, ChatIntentVerdict.XaGiao, 0.99, 0.97, true, true, "x"), tin));
    }
}
