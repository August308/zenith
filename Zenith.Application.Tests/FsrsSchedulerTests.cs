using Xunit;
using Zenith.Application.Features.Flashcards;
using Zenith.Domain.Enums;

namespace Zenith.Application.Tests;

/// <summary>
/// 🆕 (2026-09-01) Test cho FSRS v5 — thuật toán thay thế SM-2.
///
/// Vì sao test được: toàn bộ FsrsScheduler là hàm thuần, thời điểm ôn truyền từ ngoài vào
/// nên không có DateTime.Now ẩn nào làm kết quả đổi theo lúc chạy test.
///
/// Các test dưới đây KHÔNG chỉ kiểm tra "chạy không lỗi". Chúng kiểm tra những TÍNH CHẤT mà
/// nếu sai thì thuật toán không còn là FSRS nữa — cụ thể là 3 điều SM-2 không làm được:
///   ① R(t = S) = 0.9 đúng bằng định nghĩa của độ bền;
///   ② ôn TRỄ mà vẫn nhớ thì độ bền tăng MẠNH HƠN ôn đúng hạn (hiệu ứng khó khăn mong muốn);
///   ③ quên rồi thì độ bền KHÔNG bao giờ cao hơn trước khi quên.
/// </summary>
public class FsrsSchedulerTests
{
    private static readonly DateTime Now = new(2026, 9, 1, 12, 0, 0, DateTimeKind.Utc);

    /// <summary>Một thẻ đã vào chu kỳ ôn: độ bền 10 ngày, độ khó 5/10.</summary>
    private static FsrsScheduler.CardMemory DaOn(double stability = 10, double difficulty = 5)
        => new(stability, difficulty, FsrsState.Review, Repetitions: 3, Lapses: 0);

    private static readonly FsrsScheduler.CardMemory TheMoi =
        new(0, 0, FsrsState.New, 0, 0);

    // ── Nền tảng toán học ────────────────────────────────────────────────────

    // 🔧 (2026-10-22, đợt 27) FSRS-6: số mũ mặc định là −w[20] = −0,1542, nên FACTOR không còn là 19/81.
    // 19/81 vẫn đúng cho đường FSRS-5 — kiểm riêng để chắc FactorFor tổng quát đúng với mọi số mũ.
    [Fact]
    public void HeSoFactor_DungCongThucChoSoMuMacDinh()
    {
        // FACTOR = 0.9^(1/DECAY) − 1. Sai hằng số này thì MỌI khoảng cách đều sai.
        Assert.Equal(Math.Pow(0.9, 1.0 / -0.1542) - 1.0, FsrsScheduler.Factor, precision: 10);
        // 🔧 (2026-10-25, đợt 29) Đảo hai đối số: xUnit2000 — hằng số (Decay) là giá trị MONG ĐỢI, đặt trước.
        Assert.Equal(FsrsScheduler.Decay, -FsrsScheduler.DefaultParameters[20], precision: 12);
    }

    [Fact]
    public void HeSoFactor_VoiDuongFsrs5_VanBang19Tren81()
    {
        Assert.Equal(19.0 / 81.0, FsrsScheduler.FactorFor(FsrsScheduler.Fsrs5Decay), precision: 10);
    }

    [Fact]
    public void SauDungSoNgayBangDoBen_TiLeNhoConDungChinNam()
    {
        // Đây CHÍNH LÀ định nghĩa của Stability. Test này là chốt chặn cho cả mô hình.
        Assert.Equal(0.9, FsrsScheduler.Retrievability(10, 10), precision: 6);
        Assert.Equal(0.9, FsrsScheduler.Retrievability(3, 3), precision: 6);
        Assert.Equal(0.9, FsrsScheduler.Retrievability(100, 100), precision: 6);
    }

    [Fact]
    public void ChuaTroiQuaNgayNao_ConNhoHoanToan()
    {
        Assert.Equal(1.0, FsrsScheduler.Retrievability(0, 10));
    }

    [Fact]
    public void CangDeLau_CangQuenNhieu()
    {
        var r10 = FsrsScheduler.Retrievability(10, 10);
        var r30 = FsrsScheduler.Retrievability(30, 10);
        var r90 = FsrsScheduler.Retrievability(90, 10);

        Assert.True(r10 > r30 && r30 > r90, $"Đường quên phải giảm đơn điệu: {r10}, {r30}, {r90}");
        Assert.True(r90 > 0, "Power-law không bao giờ chạm 0 — người ta không quên sạch tuyệt đối");
    }

    [Fact]
    public void KhoangCachOMocChinMuoi_DungBangDoBen()
    {
        Assert.Equal(10, FsrsScheduler.IntervalForRetention(10));
        Assert.Equal(45, FsrsScheduler.IntervalForRetention(45));
    }

    [Fact]
    public void MuonNhoChacHon_ThiPhaiOnSomHon()
    {
        // Đây là "núm vặn" mà FSRS có còn SM-2 không có: đổi mục tiêu tỉ lệ nhớ thì lịch đổi theo.
        var mocCao  = FsrsScheduler.IntervalForRetention(30, 0.95);
        var mocChuan = FsrsScheduler.IntervalForRetention(30, 0.90);
        var mocThap = FsrsScheduler.IntervalForRetention(30, 0.80);

        Assert.True(mocCao < mocChuan, "Muốn nhớ 95% thì phải ôn sớm hơn mốc 90%");
        Assert.True(mocChuan < mocThap, "Chấp nhận nhớ 80% thì được ôn thưa hơn");
    }

    // ── Thẻ mới ──────────────────────────────────────────────────────────────

    [Theory]
    [InlineData(FlashcardRating.Again, 1)]
    [InlineData(FlashcardRating.Hard,  1)]
    [InlineData(FlashcardRating.Good,  2)]
    [InlineData(FlashcardRating.Easy,  8)]
    public void TheMoi_KhoangCachDauTienLayTuThamSo(FlashcardRating rating, int khoangCachMongDoi)
    {
        // 🔧 (đợt 27) Các con số suy trực tiếp từ w[0..3] của FSRS-6 (0,212 / 1,2931 / 2,3065 / 8,2956,
        // làm tròn, tối thiểu 1 ngày) và trùng với py-fsrs 6.3.2 chạy bằng bản mô phỏng độc lập
        // (tools/kiem-tra/fsrs6_sim.py) — không chép từ kết quả chạy thử. FSRS-5 cũ cho 1/1/3/16:
        // bộ FSRS-6 thận trọng hơn với thẻ mới, kéo thẻ bấm "Dễ" về sớm gấp đôi.
        var ketQua = FsrsScheduler.Review(TheMoi, rating, lastReviewUtc: null, nowUtc: Now);

        Assert.Equal(khoangCachMongDoi, ketQua.IntervalDays);
    }

    [Fact]
    public void TheMoi_BamDeThiVaoThangChuKyOnDai()
    {
        var ketQua = FsrsScheduler.Review(TheMoi, FlashcardRating.Easy, null, Now);
        Assert.Equal(FsrsState.Review, ketQua.State);
    }

    [Fact]
    public void TheMoi_BamDeThiDeHonBamKho()
    {
        var de  = FsrsScheduler.Review(TheMoi, FlashcardRating.Easy, null, Now);
        var kho = FsrsScheduler.Review(TheMoi, FlashcardRating.Hard, null, Now);

        Assert.True(de.Difficulty < kho.Difficulty,
            $"Bấm Dễ phải cho độ khó thấp hơn bấm Khó ({de.Difficulty} vs {kho.Difficulty})");
    }

    [Fact]
    public void TheMoi_KhongCoLichSuNenKhongDoDuocTiLeNho()
    {
        var ketQua = FsrsScheduler.Review(TheMoi, FlashcardRating.Good, null, Now);
        Assert.Equal(0, ketQua.RetrievabilityAtReview);
    }

    // ── Tính chất cốt lõi ①: ôn trễ mà vẫn nhớ thì được thưởng ───────────────

    [Fact]
    public void OnTreMaVanNho_DoBenTangMANHHON_OnDungHan()
    {
        // Đây là điều SM-2 hoàn toàn không nắm được: SM-2 nhân Interval với EaseFactor bất kể
        // bạn ôn sớm hay muộn. FSRS thì hiểu rằng nhớ được sau 60 ngày là bằng chứng trí nhớ
        // bền hơn nhiều so với nhớ được sau 5 ngày.
        var som   = FsrsScheduler.Review(DaOn(), FlashcardRating.Good, Now.AddDays(-5),  Now);
        var dung  = FsrsScheduler.Review(DaOn(), FlashcardRating.Good, Now.AddDays(-10), Now);
        var muon  = FsrsScheduler.Review(DaOn(), FlashcardRating.Good, Now.AddDays(-60), Now);

        Assert.True(som.Stability < dung.Stability,
            $"Ôn sớm phải tăng ít hơn ôn đúng hạn ({som.Stability:F2} vs {dung.Stability:F2})");
        Assert.True(dung.Stability < muon.Stability,
            $"Ôn muộn mà vẫn nhớ phải tăng nhiều nhất ({dung.Stability:F2} vs {muon.Stability:F2})");
    }

    [Fact]
    public void TiLeNhoTaiThoiDiemOn_DuocGhiLaiDeSauNayHuanLuyenThamSo()
    {
        var ketQua = FsrsScheduler.Review(DaOn(), FlashcardRating.Good, Now.AddDays(-10), Now);

        // Ôn đúng hạn ⇒ tỉ lệ nhớ ngay lúc ôn đúng bằng mốc mục tiêu 0.9
        Assert.Equal(0.9, ketQua.RetrievabilityAtReview, precision: 3);
    }

    // ── Tính chất cốt lõi ②: quên thì không được tăng độ bền ─────────────────

    [Theory]
    [InlineData(1)]
    [InlineData(5)]
    [InlineData(20)]
    [InlineData(100)]
    public void Quen_DoBenKhongBaoGioCaoHonTruocKhiQuen(double doBenTruoc)
    {
        var ketQua = FsrsScheduler.Review(
            DaOn(doBenTruoc), FlashcardRating.Again, Now.AddDays(-doBenTruoc), Now);

        Assert.True(ketQua.Stability <= doBenTruoc,
            $"Quên rồi mà độ bền tăng từ {doBenTruoc} lên {ketQua.Stability:F2} là vô lý");
    }

    [Fact]
    public void Quen_ThiPhaiOnLaiNgayHomSau()
    {
        var ketQua = FsrsScheduler.Review(DaOn(100), FlashcardRating.Again, Now.AddDays(-100), Now);

        // Ràng buộc sư phạm: thẻ vừa quên mà hẹn 4 ngày sau là quá muộn, dù công thức ra bao nhiêu.
        Assert.Equal(1, ketQua.IntervalDays);
    }

    [Fact]
    public void Quen_ThiDemLanQuenVaXoaChuoiOnDung()
    {
        var truoc = DaOn() with { Lapses = 2, Repetitions = 7 };
        var ketQua = FsrsScheduler.Review(truoc, FlashcardRating.Again, Now.AddDays(-10), Now);

        Assert.Equal(3, ketQua.Lapses);
        Assert.Equal(0, ketQua.Repetitions);
        Assert.Equal(FsrsState.Relearning, ketQua.State);
    }

    [Fact]
    public void HocLaiThanhCongSauKhiQuen_ThiQuayVeChuKyOnBinhThuong()
    {
        var dangHocLai = new FsrsScheduler.CardMemory(1.5, 7, FsrsState.Relearning, 0, 1);
        var ketQua = FsrsScheduler.Review(dangHocLai, FlashcardRating.Good, Now.AddDays(-1), Now);

        Assert.Equal(FsrsState.Review, ketQua.State);
        Assert.Equal(1, ketQua.Repetitions);
    }

    // ── Tính chất cốt lõi ③: chữa bệnh "ease hell" của SM-2 ─────────────────

    [Fact]
    public void BamKhoLienTucNhieuLan_DoKhoKHONGKetOMucToiDa()
    {
        // Ở SM-2, bấm Hard đủ nhiều là EaseFactor tụt sàn 1.3 và KHÔNG BAO GIỜ hồi lại được
        // ("ease hell"). FSRS có lực kéo về trung bình (w[7]) nên độ khó luôn còn đường quay lại.
        var the = DaOn();
        for (var i = 0; i < 20; i++)
            the = ToCardMemory(FsrsScheduler.Review(the, FlashcardRating.Hard, Now.AddDays(-10), Now));

        Assert.True(the.Difficulty <= 10.0, "Độ khó phải nằm trong thang 1–10");

        // Sau đó bấm Dễ vài lần thì độ khó PHẢI giảm lại được
        var truocKhiChua = the.Difficulty;
        for (var i = 0; i < 5; i++)
            the = ToCardMemory(FsrsScheduler.Review(the, FlashcardRating.Easy, Now.AddDays(-10), Now));

        Assert.True(the.Difficulty < truocKhiChua,
            $"Thẻ phải thoát được khỏi mức khó nhất ({truocKhiChua:F2} → {the.Difficulty:F2})");
    }

    [Fact]
    public void DoKhoLuonNamTrongThangMotDenMuoi()
    {
        var the = DaOn();
        var mucBam = new[] { FlashcardRating.Again, FlashcardRating.Hard, FlashcardRating.Good, FlashcardRating.Easy };

        for (var i = 0; i < 60; i++)
        {
            the = ToCardMemory(FsrsScheduler.Review(the, mucBam[i % 4], Now.AddDays(-3), Now));
            Assert.InRange(the.Difficulty, 1.0, 10.0);
            Assert.InRange(the.Stability, FsrsScheduler.MinStability, FsrsScheduler.MaximumInterval);
        }
    }

    // ── Ôn lại trong cùng ngày ───────────────────────────────────────────────

    [Fact]
    public void OnLaiTrongCungNgay_DungCongThucNganHan_KhongThoiPhongDoBen()
    {
        // Nếu dùng công thức dài hạn cho lần bấm lại sau 5 phút, tỉ lệ nhớ ≈ 1 nên công thức
        // tăng trưởng cho ra mức tăng vô lý. FSRS có w[17]/w[18]/w[19] riêng cho trường hợp này.
        var trongNgay = FsrsScheduler.Review(DaOn(), FlashcardRating.Good, Now.AddHours(-4), Now);
        var dungHan   = FsrsScheduler.Review(DaOn(), FlashcardRating.Good, Now.AddDays(-10), Now);

        Assert.True(trongNgay.Stability < dungHan.Stability,
            $"Bấm lại trong ngày không được tăng bền hơn ôn đúng hạn ({trongNgay.Stability:F2} vs {dungHan.Stability:F2})");
    }

    // ── Xem trước khoảng cách của 4 nút ──────────────────────────────────────

    [Fact]
    public void XemTruoc_TraDuBonGiaTri()
    {
        var xemTruoc = FsrsScheduler.PreviewIntervals(DaOn(), Now.AddDays(-10), Now);
        Assert.Equal(4, xemTruoc.Length);
    }

    [Fact]
    public void XemTruoc_KhongBaoGioGiamDanTheoMucDanhGia()
    {
        // "Dễ" không thể cho khoảng cách ngắn hơn "Nhớ được" — người dùng sẽ thấy ngay là sai
        // vì 4 con số này hiện thẳng trên 4 nút bấm.
        foreach (var the in new[] { TheMoi, DaOn(), DaOn(50, 2), DaOn(3, 9) })
        {
            var lastReview = the.State == FsrsState.New ? (DateTime?)null : Now.AddDays(-10);
            var xemTruoc = FsrsScheduler.PreviewIntervals(the, lastReview, Now);

            for (var i = 0; i < 3; i++)
                Assert.True(xemTruoc[i] <= xemTruoc[i + 1],
                    $"Khoảng cách phải không giảm theo mức đánh giá: [{string.Join(", ", xemTruoc)}]");
        }
    }

    [Fact]
    public void XemTruoc_KhongLamThayDoiTheGoc()
    {
        // Hàm thuần: gọi xem trước 4 lần không được để lại dấu vết nào lên trạng thái đầu vào.
        var goc = DaOn();
        FsrsScheduler.PreviewIntervals(goc, Now.AddDays(-10), Now);

        Assert.Equal(10, goc.Stability);
        Assert.Equal(5, goc.Difficulty);
        Assert.Equal(FsrsState.Review, goc.State);
    }

    // ── Quy đổi thẻ SM-2 cũ ──────────────────────────────────────────────────

    [Fact]
    public void QuyDoiSm2_HeSoDeChuan_ChoDoKhoGiuaThang()
    {
        var quyDoi = FsrsScheduler.FromLegacySm2(interval: 30, easeFactor: 2.5, repetitions: 5);

        Assert.Equal(30, quyDoi.Stability);            // Interval ≈ Stability ở mốc nhớ 90%
        Assert.Equal(5.0, quyDoi.Difficulty, precision: 6);
        Assert.Equal(FsrsState.Review, quyDoi.State);
    }

    [Fact]
    public void QuyDoiSm2_HeSoSan_ChoDoKhoToiDa()
    {
        // EF 1.3 là sàn của SM-2 — thẻ "khó nhất có thể" ⇒ D = 10.
        var quyDoi = FsrsScheduler.FromLegacySm2(interval: 30, easeFactor: 1.3, repetitions: 5);
        Assert.Equal(10.0, quyDoi.Difficulty, precision: 6);
    }

    [Fact]
    public void QuyDoiSm2_GiuNguyenTienDo_KHONGKeoTheVeMotNgay()
    {
        // Đây là lý do tồn tại của FromLegacySm2: một thẻ đang hẹn 60 ngày mà bị reset về thẻ
        // mới thì người học phải học lại từ đầu cả bộ thẻ chỉ vì hệ thống đổi thuật toán.
        var quyDoi = FsrsScheduler.FromLegacySm2(interval: 60, easeFactor: 2.5, repetitions: 8);
        var ketQua = FsrsScheduler.Review(quyDoi, FlashcardRating.Good, Now.AddDays(-60), Now);

        Assert.True(ketQua.IntervalDays > 30,
            $"Thẻ đang hẹn 60 ngày mà ôn đúng lại chỉ được hẹn {ketQua.IntervalDays} ngày là mất tiến độ");
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-5)]
    public void QuyDoiSm2_DuLieuHong_VanTraVeGiaTriHopLe(int intervalHong)
    {
        var quyDoi = FsrsScheduler.FromLegacySm2(intervalHong, easeFactor: 2.5, repetitions: 0);

        Assert.True(quyDoi.Stability >= FsrsScheduler.MinStability);
        Assert.InRange(quyDoi.Difficulty, 1.0, 10.0);
    }

    // ── Phòng thủ đầu vào ────────────────────────────────────────────────────

    [Fact]
    public void MucDanhGiaNgoaiPhamVi_ThiKepLaiChuKhongNemLoi()
    {
        // Dữ liệu vào từ trình duyệt (RateFlashcardDto.Rating) — không được phép làm sập.
        var qua = FsrsScheduler.Review(DaOn(), (FlashcardRating)99, Now.AddDays(-10), Now);
        var thieu = FsrsScheduler.Review(DaOn(), (FlashcardRating)0, Now.AddDays(-10), Now);

        Assert.True(qua.IntervalDays >= 1);
        Assert.True(thieu.IntervalDays >= 1);
    }

    [Fact]
    public void MocOnGanNhatOTuongLai_KhongNemLoiVaKhongRaSoAm()
    {
        // Lệch đồng hồ giữa máy chủ và DB có thể tạo ra tình huống này.
        var ketQua = FsrsScheduler.Review(DaOn(), FlashcardRating.Good, Now.AddDays(5), Now);

        Assert.True(ketQua.IntervalDays >= 1);
        Assert.True(ketQua.Stability > 0);
    }

    [Fact]
    public void KhoangCachKhongBaoGioVuotTranMotTramNam()
    {
        var beCuc = new FsrsScheduler.CardMemory(30000, 1, FsrsState.Review, 50, 0);
        var ketQua = FsrsScheduler.Review(beCuc, FlashcardRating.Easy, Now.AddDays(-30000), Now);

        Assert.InRange(ketQua.IntervalDays, 1, FsrsScheduler.MaximumInterval);
    }

    [Fact]
    public void BoThamSoSaiSoLuong_ThiDungBoMacDinh_ChuKhongNemLoi()
    {
        var thamSoSai = new[] { 1.0, 2.0, 3.0 };   // cần 21 (hoặc 19 — bộ FSRS-5 cũ) phần tử
        var voiThamSoSai = FsrsScheduler.Review(DaOn(), FlashcardRating.Good, Now.AddDays(-10), Now, thamSoSai);
        var macDinh      = FsrsScheduler.Review(DaOn(), FlashcardRating.Good, Now.AddDays(-10), Now);

        Assert.Equal(macDinh.IntervalDays, voiThamSoSai.IntervalDays);
    }

    [Fact]
    public void BoThamSoMacDinh_CoDungHaiMuoiMotGiaTri()
    {
        Assert.Equal(21, FsrsScheduler.DefaultParameters.Length);
        Assert.Equal(FsrsScheduler.ParameterCount, FsrsScheduler.DefaultParameters.Length);
    }

    // ── 🆕 (2026-10-22, đợt 27) FSRS-6 ───────────────────────────────────────────────────

    /// <summary>Bộ 19 tham số FSRS-5 gốc — chính là bộ mặc định cũ, dùng làm "tham số cá nhân đã lưu".</summary>
    private static readonly double[] BoFsrs5 =
    {
        0.40255, 1.18385, 3.173, 15.69105, 7.1949, 0.5345, 1.4604, 0.0046,
        1.54575, 0.1192, 1.01925, 1.9395, 0.11, 0.29605, 2.2698, 0.2315, 2.9898, 0.51655, 0.6621
    };

    [Fact]
    public void BoThamSoCu19So_DuocNangThanh21_BangCachNoiKhongVaNuaPhan()
    {
        var w = FsrsScheduler.NormalizeParameters(BoFsrs5);

        Assert.Equal(21, w.Length);
        Assert.Equal(BoFsrs5, w.Take(19).ToArray());
        Assert.Equal(0.0, w[19]);
        Assert.Equal(0.5, w[20]);
        Assert.Equal(19, BoFsrs5.Length);   // không sửa mảng truyền vào
    }

    [Fact]
    public void BoThamSoCu_GiuDungDuongQuenFsrs5()
    {
        // Bộ số cũ được huấn luyện cho đường (1 + 19/81·t/S)^−0,5. Nâng cấp mà đổi đường quên của
        // nó thì mọi "% còn nhớ" của người đã cá nhân hoá lệch ngay sau khi cập nhật phần mềm.
        var cu = FsrsScheduler.Retrievability(30, 10, BoFsrs5);
        var congThucCu = Math.Pow(1 + 19.0 / 81.0 * 30 / 10, -0.5);
        Assert.Equal(congThucCu, cu, precision: 12);
    }

    [Fact]
    public void BoThamSoCu_ChayGiongHetBan21SoTuongDuong()
    {
        var w21 = BoFsrs5.Concat(new[] { 0.0, 0.5 }).ToArray();
        foreach (var r in new[] { FlashcardRating.Again, FlashcardRating.Hard, FlashcardRating.Good, FlashcardRating.Easy })
        {
            var a = FsrsScheduler.Review(DaOn(), r, Now.AddDays(-12), Now, BoFsrs5);
            var b = FsrsScheduler.Review(DaOn(), r, Now.AddDays(-12), Now, w21);
            Assert.Equal(b.Stability, a.Stability, precision: 12);
            Assert.Equal(b.Difficulty, a.Difficulty, precision: 12);
            Assert.Equal(b.IntervalDays, a.IntervalDays);
        }
    }

    [Fact]
    public void DuongQuenFsrs6_ThoaiHonFsrs5_OKhoangCachDai()
    {
        // Hai đường cắt nhau đúng tại t = S (cùng R = 0,9 — định nghĩa của S). Sau đó đường FSRS-6
        // mặc định đi thoải hơn: dữ liệu thật cho thấy người ta quên chậm hơn −0,5 dự đoán.
        var moi = FsrsScheduler.Retrievability(90, 10);
        var cu  = FsrsScheduler.Retrievability(90, 10, BoFsrs5);
        Assert.True(moi > cu, $"Ở t = 9S, FSRS-6 phải dự đoán còn nhớ nhiều hơn ({moi:F3} vs {cu:F3})");
        Assert.Equal(0.9, FsrsScheduler.Retrievability(10, 10), precision: 9);
    }

    [Theory]
    [InlineData(FlashcardRating.Hard)]
    [InlineData(FlashcardRating.Good)]
    [InlineData(FlashcardRating.Easy)]
    public void OnLaiTrongNgayMaNhoDuoc_DoBenKhongBaoGioGiam(FlashcardRating rating)
    {
        // FSRS-5 cho phép điều vô lý: bấm "Khó" lúc ôn lại trong ngày làm độ bền 10 → 8,4 dù người
        // học vừa nhớ ra. FSRS-6 kẹp hệ số ngắn hạn ≥ 1 cho mọi lần nhớ được.
        var ketQua = FsrsScheduler.Review(DaOn(10), rating, Now.AddHours(-3), Now);
        Assert.True(ketQua.Stability >= 10, $"Nhớ được mà độ bền tụt về {ketQua.Stability:F3}");
    }

    [Fact]
    public void TheCangBen_OnThemTrongNgayCangItTacDung()
    {
        // S^(−w19): cùng một lần bấm "Dễ" trong ngày, thẻ 2 ngày được nhân hệ số lớn hơn thẻ 200 ngày.
        var yeu = FsrsScheduler.Review(DaOn(2), FlashcardRating.Easy, Now.AddHours(-1), Now);
        var ben = FsrsScheduler.Review(DaOn(200), FlashcardRating.Easy, Now.AddHours(-1), Now);
        Assert.True(yeu.Stability / 2 > ben.Stability / 200,
            $"Hệ số tăng của thẻ yếu ({yeu.Stability / 2:F3}) phải lớn hơn thẻ bền ({ben.Stability / 200:F3})");
    }

    [Theory]
    [InlineData(5)]
    [InlineData(30)]
    [InlineData(300)]
    public void Quen_DoBenMoiKhongVuotMucChanNganHan(double doBenTruoc)
    {
        var w = FsrsScheduler.DefaultParameters;
        var ketQua = FsrsScheduler.Review(DaOn(doBenTruoc), FlashcardRating.Again, Now.AddDays(-doBenTruoc), Now);
        var chan = doBenTruoc / Math.Exp(w[17] * w[18]);
        Assert.True(ketQua.Stability <= chan + 1e-9, $"Quên: {ketQua.Stability:F4} vượt mức chặn {chan:F4}");
    }

    [Fact]
    public void BoThamSoCoGiaTriKhongHuuHan_ThiDungBoMacDinh()
    {
        var hong = (double[])FsrsScheduler.DefaultParameters.Clone();
        hong[20] = double.NaN;
        Assert.Same(FsrsScheduler.DefaultParameters, FsrsScheduler.NormalizeParameters(hong));
        Assert.Same(FsrsScheduler.DefaultParameters, FsrsScheduler.NormalizeParameters(null));
    }

    [Fact]
    public void KhoangCachOMocChinMuoi_DungBangDoBen_VoiMoiDoDocDuongQuen()
    {
        // Thẻ có sẵn trong DB giữ nguyên lịch sau khi nâng cấp: ở mốc 90%, khoảng cách = S với mọi w[20].
        foreach (var w20 in new[] { 0.1, 0.1542, 0.3, 0.5, 0.8 })
        {
            var w = (double[])FsrsScheduler.DefaultParameters.Clone();
            w[20] = w20;
            Assert.Equal(37, FsrsScheduler.IntervalForRetention(37, 0.9, w));
        }
    }

    // ── Tiện ích ─────────────────────────────────────────────────────────────

    private static FsrsScheduler.CardMemory ToCardMemory(FsrsScheduler.ReviewOutcome outcome)
        => new(outcome.Stability, outcome.Difficulty, outcome.State, outcome.Repetitions, outcome.Lapses);
}
