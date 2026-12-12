using Xunit;
using Zenith.Application.Features.Flashcards;
using Zenith.Domain.Enums;

namespace Zenith.Application.Tests;

/// <summary>
/// 🆕 (2026-09-02, đợt 4) Test cho bộ huấn luyện tham số FSRS riêng từng người học.
///
/// ━━ CÁCH KIỂM MỘT BỘ TỐI ƯU ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
/// Không thể khẳng định "bộ tham số học được là ĐÚNG" — không có đáp án đúng để so. Cách
/// kiểm hợp lệ là dựng một NGƯỜI HỌC GIẢ có trí nhớ tuân theo một bộ tham số ĐÃ BIẾT, sinh
/// lịch sử ôn tập của người đó, rồi hỏi hai câu:
///   ① Người học có trí nhớ KHÁC trung bình ⇒ bộ tối ưu có tìm ra được bộ tốt hơn không?
///   ② Người học có trí nhớ ĐÚNG BẰNG trung bình ⇒ nó có đủ tỉnh táo để TỪ CHỐI không?
/// Câu ② quan trọng không kém câu ①: một bộ tối ưu luôn nói "tôi cải thiện được" là bộ tối
/// ưu đang học vẹt, và nó sẽ làm lịch ôn của người dùng tệ đi.
///
/// ⚠️ Mọi kỳ vọng ở đây đã được đối chiếu bằng bản mô phỏng Python trước khi viết. Chính bản
/// mô phỏng đó đã bắt được lỗi Math.Clamp ném ArgumentException khi lịch sử chỉ có 1 lần ôn.
/// </summary>
public class FsrsOptimizerTests
{
    // ── Bộ sinh số giả ngẫu nhiên TỰ VIẾT ──────────────────────────────────
    /// <summary>
    /// Không dùng System.Random: .NET 6 đã ĐỔI thuật toán bên trong nó, nên cùng một seed
    /// vẫn ra dãy số khác giữa các phiên bản — test sẽ đỏ khi nâng cấp .NET mà không ai
    /// hiểu vì sao. Một LCG viết tay thì cố định vĩnh viễn.
    /// </summary>
    private sealed class Lcg
    {
        private ulong _state;
        public Lcg(ulong seed) { _state = seed; }

        public double NextDouble()
        {
            _state = unchecked(_state * 6364136223846793005UL + 1442695040888963407UL);
            return (_state >> 11) / (double)(1UL << 53);
        }

        public int Pick(int[] choices) => choices[(int)(NextDouble() * choices.Length) % choices.Length];
    }

    /// <summary>
    /// Dựng lịch sử ôn tập của một người học giả có trí nhớ tuân theo <paramref name="trueParams"/>.
    /// Người này ôn quanh lịch hệ thống hẹn (lúc sớm lúc muộn, như người thật), và nhớ hay
    /// quên được rút thăm theo đúng xác suất mà mô hình trí nhớ của họ quy định.
    /// </summary>
    private static List<FsrsOptimizer.ReviewLog> SinhLichSu(
        double[] trueParams, int soThe, int soLan, ulong seed)
    {
        var rnd = new Lcg(seed);
        var goc = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        var logs = new List<FsrsOptimizer.ReviewLog>();

        for (var c = 0; c < soThe; c++)
        {
            var cardId = new Guid(c + 1, 0, 0, new byte[8]);
            var memory = new FsrsScheduler.CardMemory(0, 0, FsrsState.New, 0, 0);
            DateTime? last = null;
            var t = rnd.NextDouble() * 5.0;

            for (var r = 0; r < soLan; r++)
            {
                var now = goc.AddDays(t);
                int grade;
                if (last == null)
                {
                    grade = rnd.Pick(new[] { 3, 3, 3, 4, 2 });
                }
                else
                {
                    // 🔧 (đợt 27) Đường quên của CHÍNH người học giả (trueParams) — từ FSRS-6 mỗi bộ
                    // tham số có độ dốc riêng, dùng đường mặc định ở đây là sinh dữ liệu sai mô hình.
                    var p = FsrsScheduler.Retrievability((now - last.Value).TotalDays, memory.Stability, trueParams);
                    grade = rnd.NextDouble() < p ? rnd.Pick(new[] { 2, 3, 3, 4 }) : 1;
                }

                logs.Add(new FsrsOptimizer.ReviewLog(cardId, now, grade));

                var outcome = FsrsScheduler.Review(memory, (FlashcardRating)grade, last, now, trueParams);
                memory = new FsrsScheduler.CardMemory(
                    outcome.Stability, outcome.Difficulty, outcome.State, outcome.Repetitions, outcome.Lapses);
                last = now;
                t += Math.Max(1.0, outcome.IntervalDays * (0.75 + rnd.NextDouble() * 0.7));
            }
        }

        return logs.OrderBy(l => l.ReviewedAtUtc).ToList();
    }

    /// <summary>Người học quên nhanh hơn hẳn trung bình cộng đồng.</summary>
    private static double[] ThamSoQuenNhanh()
    {
        var w = (double[])FsrsScheduler.DefaultParameters.Clone();
        w[0] = 0.2; w[1] = 0.6; w[2] = 1.4; w[3] = 6.0;   // độ bền ban đầu thấp
        w[8] = 0.9;                                        // độ bền tăng chậm
        w[9] = 0.35;
        return w;
    }

    // ── Lát cắt vàng ───────────────────────────────────────────────────────

    [Theory]
    [InlineData(3.0)]
    [InlineData(7.5)]
    [InlineData(0.25)]
    public void GoldenSection_TimDungCucTieuCuaHamDaBiet(double cucTieu)
    {
        var found = FsrsOptimizer.GoldenSectionMinimize(x => (x - cucTieu) * (x - cucTieu), 0.0, 10.0);

        Assert.InRange(found, cucTieu - 0.001, cucTieu + 0.001);
    }

    [Fact]
    public void GoldenSection_KhongDoiHoiHamKhaVi()
    {
        // |x − 7.5| không có đạo hàm tại cực tiểu — đây chính là lý do chọn lát cắt vàng thay
        // vì gradient descent: hàm mục tiêu thật có nhánh rẽ và phép kẹp, không trơn.
        var found = FsrsOptimizer.GoldenSectionMinimize(x => Math.Abs(x - 7.5), 0.0, 10.0);

        Assert.InRange(found, 7.499, 7.501);
    }

    // ── Log-loss ───────────────────────────────────────────────────────────

    [Fact]
    public void LogLoss_HuuHanTrenLichSuBinhThuong()
    {
        var logs = SinhLichSu(FsrsScheduler.DefaultParameters, soThe: 10, soLan: 6, seed: 42);

        var loss = FsrsOptimizer.LogLoss(logs, FsrsScheduler.DefaultParameters);

        Assert.True(double.IsFinite(loss), $"log-loss phải hữu hạn, nhận {loss}");
        Assert.InRange(loss, 0.0, 5.0);
    }

    [Fact]
    public void LogLoss_KhongChamDiemLanON_DAUTIEN()
    {
        // Thẻ mới chưa có gì để dự đoán — chấm điểm ở đó là tự chấm điểm hư không.
        var card = Guid.NewGuid();
        var t0 = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        var logs = new List<FsrsOptimizer.ReviewLog> { new(card, t0, 3) };

        var eval = FsrsOptimizer.Evaluate(logs, FsrsScheduler.DefaultParameters, DateTime.MaxValue);

        Assert.Equal(0, eval.TrainCount);
    }

    [Fact]
    public void LogLoss_KhongChamDiemLanONLAITRONGNGAY()
    {
        // Ôn lại sau vài giờ đi theo nhánh trí nhớ ngắn hạn, xác suất luôn xấp xỉ 1 — chấm
        // điểm ở đó chỉ làm con số đẹp lên một cách giả tạo.
        var card = Guid.NewGuid();
        var t0 = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        var logs = new List<FsrsOptimizer.ReviewLog>
        {
            new(card, t0, 3),
            new(card, t0.AddHours(2), 3),
            new(card, t0.AddHours(5), 3)
        };

        var eval = FsrsOptimizer.Evaluate(logs, FsrsScheduler.DefaultParameters, DateTime.MaxValue);

        Assert.Equal(0, eval.TrainCount);
    }

    [Fact]
    public void LogLoss_CoChamDiemKhiONLAISauItNhat1Ngay()
    {
        var card = Guid.NewGuid();
        var t0 = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        var logs = new List<FsrsOptimizer.ReviewLog>
        {
            new(card, t0, 3),
            new(card, t0.AddDays(3), 3),
            new(card, t0.AddDays(10), 1)
        };

        var eval = FsrsOptimizer.Evaluate(logs, FsrsScheduler.DefaultParameters, DateTime.MaxValue);

        Assert.Equal(2, eval.TrainCount);
        Assert.True(double.IsFinite(eval.TrainLoss));
    }

    [Fact]
    public void LogLoss_DuDoanTuTinNhungSAIThiBiPhatRatNang()
    {
        // Đây là toàn bộ lý do dùng log-loss thay cho "độ chính xác": nó phạt nặng những dự
        // đoán vừa tự tin vừa sai. Thẻ ôn đúng hạn (mô hình rất chắc là còn nhớ) mà người học
        // bấm "Quên" ⇒ mất điểm nhiều hơn hẳn so với ôn muộn rồi quên.
        var card = Guid.NewGuid();
        var t0 = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        var w = FsrsScheduler.DefaultParameters;

        var quenSom = FsrsOptimizer.LogLoss(new List<FsrsOptimizer.ReviewLog>
        {
            new(card, t0, 4), new(card, t0.AddDays(1), 1)
        }, w);

        var quenMuon = FsrsOptimizer.LogLoss(new List<FsrsOptimizer.ReviewLog>
        {
            new(card, t0, 4), new(card, t0.AddDays(120), 1)
        }, w);

        Assert.True(quenSom > quenMuon,
            $"quên sớm ({quenSom:F4}) phải bị phạt nặng hơn quên muộn ({quenMuon:F4})");
    }

    // ── Chia huấn luyện / kiểm chứng ───────────────────────────────────────

    [Fact]
    public void SplitPoint_MotLanON_KHONGDuocNemLoi()
    {
        // ⭐ Lỗi thật do mô phỏng Python bắt được: Math.Clamp(0, 1, 0) ném ArgumentException
        // vì min > max. Đọc mã bằng mắt không thấy — Math.Clamp trông hoàn toàn vô hại.
        var logs = new List<FsrsOptimizer.ReviewLog> { new(Guid.NewGuid(), DateTime.UtcNow, 3) };

        var split = FsrsOptimizer.SplitPoint(logs);          // không được ném
        var result = FsrsOptimizer.Optimize(logs);           // cũng không được ném

        Assert.Equal(DateTime.MaxValue, split);
        Assert.False(result.Accepted);
    }

    [Fact]
    public void SplitPoint_ChiaTheoTHOIGIANChuKhongNgauNhien()
    {
        // Chia ngẫu nhiên sẽ rò rỉ tương lai của một thẻ vào phần huấn luyện, và điểm kiểm
        // chứng thu được là điểm giả.
        var card = Guid.NewGuid();
        var t0 = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        var logs = Enumerable.Range(0, 10)
            .Select(i => new FsrsOptimizer.ReviewLog(card, t0.AddDays(i * 5), 3))
            .ToList();

        var split = FsrsOptimizer.SplitPoint(logs);

        Assert.Equal(t0.AddDays(8 * 5), split);              // đúng mốc 80%
        Assert.True(logs.Count(l => l.ReviewedAtUtc >= split) == 2);
    }

    // ── Huấn luyện ─────────────────────────────────────────────────────────

    [Fact]
    public void NguoiHocQuenNhanhHonTrungBinh_ThiHocDuocBoThamSoTotHon()
    {
        // 🔧 (2026-12-11, đợt 53) 30 thẻ × 8 lần → 60 × 12. Đợt 53 thêm cổng kiểm định thống kê (SignificanceZ): với 240
        // lần ôn, mức cải thiện 0,015 log-loss trên 48 dự đoán kiểm chứng KHÔNG đủ chắc chắn nên nay bị từ chối — đúng ý
        // đồ (cùng cỡ dữ liệu đó, người học TRUNG BÌNH bị nhận nhầm 8/20 lần trước khi có cổng). Test này giữ nguyên câu
        // hỏi "người quên nhanh thì học được", chỉ cho đủ dữ liệu để câu trả lời có ý nghĩa thống kê.
        var logs = SinhLichSu(ThamSoQuenNhanh(), soThe: 60, soLan: 12, seed: 12345);

        var result = FsrsOptimizer.Optimize(logs);

        Assert.True(result.Accepted, $"Đáng lẽ phải học được: {result.Reason}");
        Assert.True(result.TrainedValidationLoss < result.BaselineValidationLoss,
            $"log-loss kiểm chứng phải giảm: {result.BaselineValidationLoss:F4} → {result.TrainedValidationLoss:F4}");
        Assert.True(result.ImprovementPercent > 0);
        Assert.Equal(21, result.Parameters.Length);
    }

    [Fact]
    public void NguoiHocDungBangTrungBinh_ThiTUCHOIChuKhongCoChangHocVet()
    {
        // ⭐ Ca quan trọng nhất của cả file. Một bộ tối ưu luôn nói "tôi cải thiện được" là
        // một bộ tối ưu đang học vẹt, và nó sẽ làm lịch ôn của người dùng TỆ ĐI.
        var logs = SinhLichSu(FsrsScheduler.DefaultParameters, soThe: 30, soLan: 8, seed: 999);

        var result = FsrsOptimizer.Optimize(logs);

        Assert.False(result.Accepted, $"Đáng lẽ phải từ chối, nhưng: {result.Reason}");
        Assert.Equal(FsrsScheduler.DefaultParameters, result.Parameters);
    }

    [Fact]
    public void ThamSoHocDuoc_LuonNamTrongKhoangChoPhep()
    {
        // Thả tự do thì bộ tối ưu sẽ vui vẻ đẩy tham số ra vô cực để ép log-loss xuống, và
        // kết quả là mô hình khớp hoàn hảo quá khứ nhưng hẹn lịch ôn 40 000 ngày.
        var logs = SinhLichSu(ThamSoQuenNhanh(), soThe: 30, soLan: 8, seed: 12345);

        // 🔧 (đợt 53) Kiểm bộ ỨNG VIÊN bộ tối ưu tìm ra: từ đợt 53 ca này bị từ chối (không đủ chắc chắn) nên Parameters
        // là bộ mặc định — kiểm nó thì test luôn xanh mà chẳng kiểm được gì về khoảng chặn.
        var r = FsrsOptimizer.Optimize(logs);
        var w = r.CandidateParameters ?? r.Parameters;
        Assert.NotNull(r.CandidateParameters);

        Assert.All(w, x => Assert.True(double.IsFinite(x), "tham số phải hữu hạn"));
        Assert.InRange(w[4], 1.0, 10.0);      // độ khó ban đầu
        Assert.InRange(w[7], 0.0, 0.75);      // lực kéo về trung bình
        Assert.InRange(w[16], 1.0, 6.0);      // thưởng khi bấm "Dễ"
    }

    [Fact]
    public void HuanLuyen_TATDINH_ChayHaiLanRaCungKetQua()
    {
        var logs = SinhLichSu(ThamSoQuenNhanh(), soThe: 30, soLan: 8, seed: 12345);

        var lan1 = FsrsOptimizer.Optimize(logs);
        var lan2 = FsrsOptimizer.Optimize(logs);

        Assert.Equal(lan1.Parameters, lan2.Parameters);
        Assert.Equal(lan1.TrainedValidationLoss, lan2.TrainedValidationLoss, 10);
    }

    // ── Chống chạy khi chưa đủ dữ liệu ─────────────────────────────────────

    [Fact]
    public void ChuaCoLanONNao_TraVeBoMacDinh_KhongNemLoi()
    {
        var result = FsrsOptimizer.Optimize(Array.Empty<FsrsOptimizer.ReviewLog>());

        Assert.False(result.Accepted);
        Assert.Equal(FsrsScheduler.DefaultParameters, result.Parameters);
        Assert.False(string.IsNullOrWhiteSpace(result.Reason));
    }

    [Fact]
    public void ChuaDuSoLanON_ThiKHONGHuanLuyen()
    {
        var logs = SinhLichSu(ThamSoQuenNhanh(), soThe: 4, soLan: 5, seed: 5);

        var result = FsrsOptimizer.Optimize(logs);

        Assert.False(result.Accepted);
        Assert.Equal(FsrsScheduler.DefaultParameters, result.Parameters);
        Assert.Contains("tối thiểu", result.Reason);
    }

    [Fact]
    public void LyDoTuChoi_LuonVietBangTiengVietChoNguoiDocHieu()
    {
        var result = FsrsOptimizer.Optimize(Array.Empty<FsrsOptimizer.ReviewLog>());

        Assert.False(string.IsNullOrWhiteSpace(result.Reason));
        Assert.DoesNotContain("Exception", result.Reason);
    }

    [Fact]
    public void SoThamSo_KhopVoiBoMacDinhCuaFsrsScheduler()
    {
        // Lệch số này thì Review() lặng lẽ rơi về bộ mặc định (nó chỉ nhận mảng đúng 19 phần
        // tử) — tính năng "coi như chạy" mà thực chất không bao giờ dùng tham số đã học.
        Assert.Equal(FsrsScheduler.DefaultParameters.Length, FsrsOptimizer.ParameterCount);
        Assert.Equal(21, FsrsOptimizer.ParameterCount);   // 🔧 (đợt 27) FSRS-6
    }

    // ── 🆕 (2026-10-22, đợt 27) FSRS-6 ───────────────────────────────────────────────────

    [Fact]
    public void BoThamSoMoiHocDuoc_NamTrongBangChanFsrs6()
    {
        var logs = SinhLichSu(ThamSoQuenNhanh(), soThe: 30, soLan: 8, seed: 12345);
        var r = FsrsOptimizer.Optimize(logs);
        var w = r.CandidateParameters ?? r.Parameters;   // 🔧 (đợt 53) xem ThamSoHocDuoc_LuonNamTrongKhoangChoPhep

        Assert.InRange(w[19], 0.0, 0.8);
        Assert.InRange(w[20], 0.1, 0.8);
    }

    [Fact]
    public void DiemXuatPhat19So_DuocNangCapChuKhongBiBoQua()
    {
        // Bộ 19 số FSRS-5 đã lưu từ trước đi vào Optimize như điểm xuất phát: phải chạy được và trả
        // về 21 số — trước đợt 27 điều kiện { Length: 19 } sẽ âm thầm vứt bộ này.
        var cu = FsrsScheduler.DefaultParameters.Take(19).ToArray();
        var logs = SinhLichSu(ThamSoQuenNhanh(), soThe: 30, soLan: 8, seed: 12345);
        var result = FsrsOptimizer.Optimize(logs, cu);

        Assert.Equal(21, result.Parameters.Length);
        Assert.Equal(19, cu.Length);   // không sửa mảng của người gọi
    }
}
