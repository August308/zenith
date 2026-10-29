using Xunit;
using Zenith.Application.Features.Quizzes;
using Zenith.Domain.Entities;

namespace Zenith.Application.Tests;

/// <summary>
/// 🆕 (2026-09-04, đợt 6) Test cho ước lượng năng lực θ và chọn câu theo lượng thông tin.
///
/// ⚠️ MỌI CON SỐ KỲ VỌNG Ở ĐÂY ĐÃ ĐỐI CHIẾU BẰNG BẢN MÔ PHỎNG PYTHON (sim_ability2.py, sim_ability3.py) trước
/// khi viết — đúng quy trình đã bắt được lỗi thiết kế thật ở bốn đợt trước. Riêng lần này bản
/// mô phỏng đầu tiên (MLE + kẹp + co ngót đặt tay) cho kết quả VÔ LÝ: MỘT câu đúng duy nhất
/// đẩy θ lên +1.60, tức nhảy thẳng sang vùng "khó". Đó là lý do bản cuối dùng ước lượng MAP
/// với tiên nghiệm N(0,1) thay vì MLE — xem chú thích lớp AbilityEstimator.
/// </summary>
public class AbilityEstimatorTests
{
    private const double L = AbilityEstimator.UncalibratedHardLogit;   // 1.29

    private static AbilityEstimator.Response R(double b, bool dung)
        => new(b, dung);

    // ══ ① ƯỚC LƯỢNG NĂNG LỰC ══════════════════════════════════════════════════

    [Fact]
    public void ChuaTraLoiCauNao_TraVeMucTrungBinh()
    {
        // Kỳ vọng của tiên nghiệm N(0,1) là 0 — không giả định gì về người học.
        Assert.Equal(0.0, AbilityEstimator.Estimate(Array.Empty<AbilityEstimator.Response>()), 6);
        Assert.Equal(0.0, AbilityEstimator.Estimate(null!), 6);
    }

    [Theory]
    // (số câu, đúng hay sai, θ mong đợi) — lấy từ sim_ability2.py
    [InlineData(1, true,   0.4011)]
    [InlineData(2, true,   0.6748)]
    [InlineData(3, true,   0.8797)]
    [InlineData(5, true,   1.1775)]
    [InlineData(10, true,  1.6335)]
    [InlineData(20, true,  2.1280)]
    [InlineData(1, false, -0.4011)]
    [InlineData(2, false, -0.6748)]
    public void NangLuc_KhopVoiBanMoPhong(int soCau, bool dung, double mongDoi)
    {
        var lichSu = Enumerable.Repeat(R(0.0, dung), soCau).ToList();
        Assert.Equal(mongDoi, AbilityEstimator.Estimate(lichSu), 3);
    }

    [Fact]
    public void DungMotNuaSoCau_ChoNangLucBangDoKhoTrungBinh()
    {
        // Đúng 2/4 câu ở mức b = 0 ⇒ θ = 0. Đây là tính chất ĐỊNH NGHĨA của mô hình Rasch
        // (θ = b nghĩa là 50% cơ hội làm được), nên nếu test này hỏng thì công thức sai chứ
        // không phải kỳ vọng sai.
        var lichSu = new List<AbilityEstimator.Response>
            { R(0, true), R(0, false), R(0, true), R(0, false) };
        Assert.Equal(0.0, AbilityEstimator.Estimate(lichSu), 6);
    }

    [Fact]
    public void DungHETMoiCau_NangLucVanHUUHAN_VaTangTheoLogChuKhongBayLenTran()
    {
        // Đây chính là ca mà ước lượng MLE hỏng: nghiệm của nó là +∞. Kiểm hai điều:
        //   ① luôn hữu hạn và nằm trong biên,
        //   ② tăng CHẬM DẦN — 20 câu đúng không được cho θ gấp đôi 10 câu đúng.
        var muoi = AbilityEstimator.Estimate(Enumerable.Repeat(R(0, true), 10).ToList());
        var haiMuoi = AbilityEstimator.Estimate(Enumerable.Repeat(R(0, true), 20).ToList());
        var tram = AbilityEstimator.Estimate(Enumerable.Repeat(R(0, true), 100).ToList());

        Assert.True(double.IsFinite(tram));
        Assert.InRange(tram, -AbilityEstimator.MaxAbility, AbilityEstimator.MaxAbility);
        Assert.True(haiMuoi > muoi, "thêm câu đúng phải làm năng lực tăng");
        Assert.True(haiMuoi - muoi < muoi, "mức tăng phải chậm dần (dạng log), không tuyến tính");
    }

    [Fact]
    public void DoiXung_SaiHetVaDungHetCho_HaiGiaTriDoiDau()
    {
        var dung = AbilityEstimator.Estimate(Enumerable.Repeat(R(0, true), 7).ToList());
        var sai  = AbilityEstimator.Estimate(Enumerable.Repeat(R(0, false), 7).ToList());
        Assert.Equal(dung, -sai, 9);
    }

    [Fact]
    public void LamDungCauKHO_ChoNangLucCaoHonLamDungCauDE()
    {
        var oCauKho = AbilityEstimator.Estimate(new List<AbilityEstimator.Response> { R(L, true), R(L, true) });
        var oCauDe  = AbilityEstimator.Estimate(new List<AbilityEstimator.Response> { R(-L, true), R(-L, true) });

        // Cùng "đúng 2 câu", nhưng đúng ở câu KHÓ nói lên nhiều hơn hẳn. Bậc thang 1-3 cũ
        // KHÔNG phân biệt được điều này — đó là toàn bộ lý do đợt 6 tồn tại.
        Assert.True(oCauKho > oCauDe);
    }

    // ══ ② ĐỘ KHÓ CỦA CÂU HỎI ══════════════════════════════════════════════════

    [Theory]
    [InlineData(1, -1.29)]
    [InlineData(2,  0.00)]
    [InlineData(3,  1.29)]
    public void ChuaHieuChuan_DungGiaTriDaiDienCuaBac(int bac, double mongDoi)
        => Assert.Equal(mongDoi, AbilityEstimator.DifficultyOf(null, bac), 6);

    [Fact]
    public void DaHieuChuan_DUNG_DoKhoDoDuocChuKhongDungNhanAI()
    {
        // Câu bị AI gán "dễ" (bậc 1) nhưng dữ liệu thật cho thấy rất khó (b = 2.5).
        // Dữ liệu phải THẮNG — đây là điều khoản trung tâm của cả đợt nâng cấp.
        Assert.Equal(2.5, AbilityEstimator.DifficultyOf(2.5, aiLevel: 1), 6);
    }

    [Theory]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(double.NegativeInfinity)]
    public void DoKhoHong_LUI_VeNhanAIChuKhongLanTruyenNaN(double hong)
    {
        // Một lần ghi hỏng từ job nền sẽ làm MỌI phép tính bên dưới thành NaN và việc chọn
        // câu trở nên ngẫu nhiên hoàn toàn — im lặng, không ngoại lệ nào được ném.
        Assert.Equal(0.0, AbilityEstimator.DifficultyOf(hong, aiLevel: 2), 6);
    }

    [Fact]
    public void DoKhoNgoaiBien_BiKepLai()
    {
        Assert.Equal(ItemCalibration.MaxDifficulty, AbilityEstimator.DifficultyOf(99.0, 2), 6);
        Assert.Equal(-ItemCalibration.MaxDifficulty, AbilityEstimator.DifficultyOf(-99.0, 2), 6);
    }

    [Fact]
    public void CoiLaDaHieuChuan_ChiKhiDU_SoLuotTraLoi()
    {
        var chuaDu = new Question { CalibratedDifficulty = 1.0, CalibrationSampleSize = ItemCalibration.MinSampleSize - 1 };
        var du     = new Question { CalibratedDifficulty = 1.0, CalibrationSampleSize = ItemCalibration.MinSampleSize };
        var khong  = new Question { CalibratedDifficulty = null, CalibrationSampleSize = 100 };

        Assert.False(AbilityEstimator.IsCalibrated(chuaDu));
        Assert.True(AbilityEstimator.IsCalibrated(du));
        Assert.False(AbilityEstimator.IsCalibrated(khong));
    }

    // ══ ③ LƯỢNG THÔNG TIN ═════════════════════════════════════════════════════

    [Fact]
    public void ThongTin_CucDaiKhiDoKhoBangNangLuc()
    {
        // Tính chất nền tảng của cả thiết kế: câu 50/50 mang lại nhiều thông tin nhất.
        var tai0 = AbilityEstimator.Information(0.5, 0.5);
        Assert.Equal(0.25, tai0, 9);

        foreach (var b in new[] { -2.0, -1.0, -0.1, 0.1, 1.0, 2.0 })
            Assert.True(AbilityEstimator.Information(0.5, 0.5 + b) < tai0,
                $"độ khó lệch {b} phải mang ít thông tin hơn");
    }

    [Fact]
    public void ThongTin_DoiXungQuanhDiemCucDai()
    {
        Assert.Equal(AbilityEstimator.Information(0.0, 1.2),
                     AbilityEstimator.Information(0.0, -1.2), 12);
    }

    // ══ ④ CHỌN CÂU TIẾP THEO ══════════════════════════════════════════════════

    private static Question Cau(int orderIndex, double? b, int aiLevel = 2, int mau = 50)
        => new()
        {
            OrderIndex = orderIndex,
            DifficultyLevel = aiLevel,
            CalibratedDifficulty = b,
            CalibrationSampleSize = b.HasValue ? mau : 0
        };

    [Fact]
    public void ChonCau_LayCauCoDoKhoGANNANGLUCNHAT()
    {
        var kho = new List<Question> { Cau(0, -2.0), Cau(1, 0.9), Cau(2, 3.0) };
        var chon = AdaptiveQuizEngine.PickNextByInformation(kho, Array.Empty<Guid>(), ability: 1.0);
        Assert.Equal(1, chon!.OrderIndex);
    }

    [Fact]
    public void ChonCau_BoQuaCauDaTraLoi()
    {
        var gan = Cau(0, 1.0);
        var xa  = Cau(1, 1.1);
        var chon = AdaptiveQuizEngine.PickNextByInformation(
            new List<Question> { gan, xa }, new[] { gan.Id }, ability: 1.0);
        Assert.Equal(xa.Id, chon!.Id);
    }

    [Fact]
    public void ChonCau_HOA_ThiTheoOrderIndex_KetQuaTATDINH()
    {
        // Hai câu cách năng lực đúng bằng nhau về hai phía ⇒ cùng lượng thông tin.
        // Không có luật phá hoà tất định thì cùng một dữ liệu cho hai kết quả khác nhau ở hai
        // lần tải trang — bẫy #18, đã sụp một lần ở WeaknessTrend.
        // Dùng HAI CÂU CÙNG ĐỘ KHÓ chứ không phải hai câu cách đều hai phía: cách sau chỉ
        // hoà nhau tới sai số dấu phẩy động, và khi đó bit cuối cùng quyết định chứ không
        // phải luật phá hoà — test sẽ kiểm nhầm thứ.
        var kho = new List<Question> { Cau(5, 1.0), Cau(2, 1.0) };
        for (var i = 0; i < 5; i++)
        {
            var chon = AdaptiveQuizEngine.PickNextByInformation(kho, Array.Empty<Guid>(), ability: 1.0);
            Assert.Equal(2, chon!.OrderIndex);
        }
    }

    [Fact]
    public void ChonCau_KhoRong_TraNull()
        => Assert.Null(AdaptiveQuizEngine.PickNextByInformation(
            new List<Question>(), Array.Empty<Guid>(), 0.0));

    // ══ ⑤ CÔNG TẮC IRT / BẬC THANG ════════════════════════════════════════════

    [Fact]
    public void KhoChuaHieuChuan_LUI_VeBacThangCu()
    {
        var kho = new List<Question> { Cau(0, null, aiLevel: 1), Cau(1, null, aiLevel: 2), Cau(2, null, aiLevel: 3) };

        var (cau, _, dungIrt) = AdaptiveQuizEngine.PickNextSmart(
            kho, Array.Empty<Guid>(), Array.Empty<AbilityEstimator.Response>());

        Assert.False(dungIrt);
        Assert.NotNull(cau);
        // Bậc thang bắt đầu ở mức trung bình ⇒ chọn câu bậc 2.
        Assert.Equal(AdaptiveQuizEngine.MediumLevel, cau!.DifficultyLevel);
    }

    [Fact]
    public void ChiCanMOTCauDaHieuChuan_LaDUNG_DuongIRT()
    {
        // Đòi hiệu chuẩn TOÀN BỘ kho thì với quiz vừa sinh sẽ không bao giờ đạt, và tính năng
        // chết yểu. Khoá lại quyết định thiết kế đó.
        var kho = new List<Question> { Cau(0, null, aiLevel: 2), Cau(1, 0.5) };

        var (_, _, dungIrt) = AdaptiveQuizEngine.PickNextSmart(
            kho, Array.Empty<Guid>(), Array.Empty<AbilityEstimator.Response>());

        Assert.True(dungIrt);
    }

    [Fact]
    public void DuongIRT_TraVeNangLucDaUocLuong()
    {
        var kho = new List<Question> { Cau(0, -1.0), Cau(1, 0.0), Cau(2, 1.0) };
        var lichSu = new List<AbilityEstimator.Response> { R(0, true), R(0, true) };

        var (cau, nangLuc, dungIrt) = AdaptiveQuizEngine.PickNextSmart(kho, Array.Empty<Guid>(), lichSu);

        Assert.True(dungIrt);
        Assert.Equal(0.6748, nangLuc, 3);
        // θ = 0.67 ⇒ câu b = 1.0 gần nhất.
        Assert.Equal(2, cau!.OrderIndex);
    }

    [Fact]
    public void DuongBacThang_KhongTraVeNangLucBiaRa()
    {
        // Nhánh bậc thang KHÔNG tính năng lực; giá trị trả về chỉ là đại diện của bậc đang
        // nhắm tới, và cờ UsedIrt = false là thứ nói cho giao diện biết đừng trưng nó ra.
        var kho = new List<Question> { Cau(0, null, aiLevel: 2) };
        var (_, nangLuc, dungIrt) = AdaptiveQuizEngine.PickNextSmart(
            kho, Array.Empty<Guid>(), Array.Empty<AbilityEstimator.Response>());

        Assert.False(dungIrt);
        Assert.Equal(0.0, nangLuc, 6);   // đại diện của bậc trung bình
    }

    [Theory]
    // (số câu ở mức vừa, đúng/sai, bậc IRT, bậc của bậc-thang-cũ)
    // Bảng này KHOÁ LẠI khác biệt hành vi giữa hai cách, để nó không bị nhầm là lỗi hồi quy.
    // Mọi ô đã đối chiếu bằng sim_ability3.py.
    [InlineData(1, true,  AdaptiveQuizEngine.MediumLevel, AdaptiveQuizEngine.MediumLevel)]
    [InlineData(2, true,  AdaptiveQuizEngine.MediumLevel, AdaptiveQuizEngine.HardLevel)]   // ← lệch
    [InlineData(3, true,  AdaptiveQuizEngine.HardLevel,   AdaptiveQuizEngine.HardLevel)]
    [InlineData(1, false, AdaptiveQuizEngine.MediumLevel, AdaptiveQuizEngine.EasyLevel)]   // ← lệch
    [InlineData(2, false, AdaptiveQuizEngine.MediumLevel, AdaptiveQuizEngine.EasyLevel)]   // ← lệch
    [InlineData(3, false, AdaptiveQuizEngine.EasyLevel,   AdaptiveQuizEngine.EasyLevel)]
    public void IRT_DOI_THEM_BANGCHUNG_SoVoiBacThangCu(
        int soCau, bool dung, int bacIrt, int bacThangCu)
    {
        // ⚠️ Ở MỌI ca lệch, bản IRT cần THÊM MỘT CÂU bằng chứng nữa mới đổi bậc. Đó là tác
        // dụng của tiên nghiệm N(0,1), không phải sai sót: một câu sai có thể chỉ là bấm nhầm,
        // và phản ứng tức thì với một mẩu bằng chứng là thứ tiên nghiệm sinh ra để chống lại.
        //
        // ⚠️ Bản viết ĐẦU của test này khẳng định "2 câu đúng ⇒ khó" ở CẢ HAI đường và đã SAI:
        // θ = 0.6748 nằm DƯỚI ranh giới HardBoundary = 0.7. Sai vì tôi quy θ về bậc bằng giá
        // trị đại diện gần nhất (±1.29) thay vì bằng ranh giới thật (±0.7). Mô phỏng Python
        // bắt được trước khi mã chạy lần nào.
        var lichSu = Enumerable.Repeat(R(0, dung), soCau).ToList();
        Assert.Equal(bacIrt, ItemCalibration.ToDifficultyLevel(AbilityEstimator.Estimate(lichSu)));

        var bacThang = AdaptiveQuizEngine.NextDifficulty(
            Enumerable.Repeat(new AdaptiveQuizEngine.AnswerRecord(2, dung), soCau).ToList());
        Assert.Equal(bacThangCu, bacThang);
    }

    [Fact]
    public void NangLuc_DON_DIEU_THEO_SO_CAU_DUNG()
    {
        // ⚠️ Bản đầu của test này chỉ khẳng định bậc ĐÃ LÀM TRÒN nằm đúng phía so với mức
        // trung bình. Nó gần như tautology: một hàm Estimate luôn trả về 0.0 cũng qua được,
        // vì bậc của 0.0 là "vừa" và "vừa" thoả cả >= lẫn <=. Khoá vào θ THÔ thì không cách
        // nào qua được bằng một hàm hằng.
        double truoc = AbilityEstimator.Estimate(Array.Empty<AbilityEstimator.Response>());
        for (var n = 1; n <= 12; n++)
        {
            var nay = AbilityEstimator.Estimate(Enumerable.Repeat(R(0, true), n).ToList());
            Assert.True(nay > truoc,
                $"θ sau {n} câu đúng ({nay:F4}) phải LỚN HƠN sau {n - 1} câu ({truoc:F4})");
            truoc = nay;
        }

        truoc = 0.0;
        for (var n = 1; n <= 12; n++)
        {
            var nay = AbilityEstimator.Estimate(Enumerable.Repeat(R(0, false), n).ToList());
            Assert.True(nay < truoc,
                $"θ sau {n} câu sai ({nay:F4}) phải NHỎ HƠN sau {n - 1} câu ({truoc:F4})");
            truoc = nay;
        }
    }

    [Fact]
    public void MotCauDUNG_LuonKeoNangLucLenSoVoiCungLichSuMaSAI()
    {
        // Bất biến định tính không phụ thuộc con số cụ thể: với CÙNG một lịch sử phía trước,
        // thêm một câu đúng phải cho θ cao hơn thêm một câu sai. Đây là thứ phải đúng kể cả
        // khi ai đó chỉnh lại tiên nghiệm hay ngưỡng hội tụ.
        foreach (var b in new[] { -L, 0.0, L })
        {
            var goc = new List<AbilityEstimator.Response> { R(0, true), R(L, false) };

            var themDung = new List<AbilityEstimator.Response>(goc) { R(b, true) };
            var themSai  = new List<AbilityEstimator.Response>(goc) { R(b, false) };

            Assert.True(AbilityEstimator.Estimate(themDung) > AbilityEstimator.Estimate(themSai),
                $"ở câu độ khó {b}, trả lời đúng phải cho năng lực cao hơn trả lời sai");
        }
    }
}
