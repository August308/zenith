using Xunit;
using Zenith.Application.Common;
using Zenith.Application.Features.Flashcards;
using Zenith.Application.Features.Quizzes;
using Zenith.Domain.Enums;

namespace Zenith.Application.Tests;

/// <summary>
/// 🆕 (2026-09-03) Test KHOÁ LẠI các lỗi đã sửa trong đợt rà soát toàn dự án.
///
/// ━━ VÌ SAO GOM VÀO MỘT FILE RIÊNG ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
/// Mỗi test ở đây tương ứng với MỘT lỗi có thật đã tồn tại trong mã và đã được sửa. Gom lại
/// một chỗ để người đọc sau này thấy ngay đây là "lưới an toàn chống tái phát" chứ không phải
/// test đặc tả tính năng — và để khi một test ở đây đỏ thì biết ngay là một lỗi CŨ vừa quay
/// lại, chứ không phải một tính năng mới chưa xong.
///
/// Mỗi test ghi rõ TRIỆU CHỨNG mà người dùng nhìn thấy trước khi sửa, vì đó mới là thứ khó
/// nhớ lại sau vài tháng.
/// </summary>
public class RegressionFixesTests
{
    // ── ① AdaptiveQuizEngine.PoolSizeFor: Math.Clamp ném khi min > max ────────────────────
    //
    // Triệu chứng cũ: POST /quiz/generate với QuestionCount = 31 và Difficulty = "adaptive"
    // trả về 500 Internal Server Error. Giao diện chặn ở max=30 nên chỉ lộ ra khi có ai đó
    // gửi request tự dựng — nhưng đó chính là ràng buộc phía client, không phải phía máy chủ.

    [Theory]
    [InlineData(31)]
    [InlineData(100)]
    [InlineData(0)]
    [InlineData(-5)]
    [InlineData(int.MaxValue)]
    public void KichThuocKho_KhongBaoGioNem_DuDoDaiBaiVoLy(int doDaiBai)
    {
        var kho = AdaptiveQuizEngine.PoolSizeFor(doDaiBai);

        // Không ném là điều kiện chính; ngoài ra kết quả phải luôn nằm trong khoảng dùng được.
        Assert.InRange(kho, 1, 30);
    }

    [Theory]
    [InlineData(5, 8)]     // trần lên 7.5 → 8
    [InlineData(10, 15)]
    [InlineData(20, 30)]
    [InlineData(25, 30)]   // 37.5 bị chặn ở 30
    [InlineData(30, 30)]   // kho bằng đúng độ dài bài — đánh đổi đã ghi trong tài liệu
    public void KichThuocKho_GiuNguyenHanhViCuTrongKhoangHopLe(int doDaiBai, int khoMongDoi)
    {
        Assert.Equal(khoMongDoi, AdaptiveQuizEngine.PoolSizeFor(doDaiBai));
    }

    // ── ② FsrsScheduler: thẻ học lại KHÔNG được tốt nghiệp trong cùng ngày ────────────────
    //
    // Triệu chứng cũ: thẻ vừa quên (Relearning), bấm "Nhớ được" sau 5 phút là lập tức trở lại
    // Review và nhảy vào chu kỳ ôn dài — tự vô hiệu hoá cơ chế chống quên. Nhớ lại sau 5 phút
    // chỉ là trí nhớ ngắn hạn, chưa chứng minh được gì.

    private static readonly System.DateTime Bay_Gio = new(2026, 9, 3, 10, 0, 0, System.DateTimeKind.Utc);

    [Theory]
    [InlineData(FlashcardRating.Good)]
    [InlineData(FlashcardRating.Easy)]
    [InlineData(FlashcardRating.Hard)]
    public void TheHocLai_NhoLaiTrongCungNgay_ThiVANO_TrangThaiHocLai(FlashcardRating danhGia)
    {
        var dangHocLai = new FsrsScheduler.CardMemory(1.5, 7, FsrsState.Relearning, 0, 1);

        // Ôn lại sau 5 phút — chưa qua một ngày cách quãng nào.
        var ketQua = FsrsScheduler.Review(dangHocLai, danhGia, Bay_Gio.AddMinutes(-5), Bay_Gio);

        Assert.Equal(FsrsState.Relearning, ketQua.State);
    }

    [Fact]
    public void TheHocLai_NhoLaiSauMotNgay_ThiMoiTotNghiepVeReview()
    {
        var dangHocLai = new FsrsScheduler.CardMemory(1.5, 7, FsrsState.Relearning, 0, 1);
        var ketQua = FsrsScheduler.Review(dangHocLai, FlashcardRating.Good, Bay_Gio.AddDays(-1), Bay_Gio);

        Assert.Equal(FsrsState.Review, ketQua.State);
    }

    [Fact]
    public void TheDangOn_OnLaiTrongCungNgay_VanOReview_KhongBiKeoXuongHocLai()
    {
        // Ràng buộc ngược lại: bản sửa ở ① chỉ được chạm vào thẻ Relearning. Một thẻ Review
        // bình thường ôn lại trong ngày thì vẫn phải là Review.
        var dangOn = new FsrsScheduler.CardMemory(20, 5, FsrsState.Review, 4, 0);
        var ketQua = FsrsScheduler.Review(dangOn, FlashcardRating.Good, Bay_Gio.AddHours(-2), Bay_Gio);

        Assert.Equal(FsrsState.Review, ketQua.State);
    }

    [Theory]
    [InlineData(FlashcardRating.Good)]
    [InlineData(FlashcardRating.Easy)]
    public void TheDangHoc_NhoLaiTrongCungNgay_CungPhaiOLAI_KhongTotNghiep(FlashcardRating danhGia)
    {
        // 🔧 Lỗi đã sửa: bản trước chỉ bắt trạng thái Relearning, nên thẻ đang ở Learning ôn
        // lại sau 5 phút vẫn rơi thẳng xuống Review — đúng cái lỗ hổng mà bản viết lại tuyên
        // bố đã bịt, chỉ khác tên trạng thái.
        var dangHoc = new FsrsScheduler.CardMemory(0.4, 5, FsrsState.Learning, 1, 0);
        var ketQua = FsrsScheduler.Review(dangHoc, danhGia, Bay_Gio.AddMinutes(-5), Bay_Gio);

        Assert.Equal(FsrsState.Learning, ketQua.State);
    }

    // ── Lapses chỉ đếm khi thẻ RỜI trạng thái Review ─────────────────────────

    [Fact]
    public void TheMOI_BamQuenNhieuLan_KHONG_DemLaQuen()
    {
        // Lapse nghĩa là QUÊN MỘT THỨ ĐÃ TỪNG THUỘC. Thẻ chưa từng học thì không có gì để
        // quên. Bản trước đếm cả lần ôn đầu tiên lẫn mỗi lần bấm "Quên" liên tiếp, nên thẻ
        // mới bấm Quên ba lần trong năm phút nhận Lapses = 3.
        var moi = new FsrsScheduler.CardMemory(0, 0, FsrsState.New, 0, 0);
        var ketQua = FsrsScheduler.Review(moi, FlashcardRating.Again, null, Bay_Gio);

        Assert.Equal(0, ketQua.Lapses);
    }

    [Fact]
    public void TheDangHocLai_BamQuenTiep_KHONG_DemThemLanQuen()
    {
        var hocLai = new FsrsScheduler.CardMemory(1.0, 7, FsrsState.Relearning, 0, 1);
        var ketQua = FsrsScheduler.Review(hocLai, FlashcardRating.Again, Bay_Gio.AddMinutes(-5), Bay_Gio);

        Assert.Equal(1, ketQua.Lapses);   // vẫn là 1, không thành 2
    }

    [Fact]
    public void TheDANGON_MaQuen_THI_DemLanQuen()
    {
        // Ràng buộc ngược lại: bản sửa không được làm mất chức năng gốc của Lapses.
        var dangOn = new FsrsScheduler.CardMemory(20, 5, FsrsState.Review, 4, 2);
        var ketQua = FsrsScheduler.Review(dangOn, FlashcardRating.Again, Bay_Gio.AddDays(-10), Bay_Gio);

        Assert.Equal(3, ketQua.Lapses);
    }

    // ── IntervalForRetention: hai biên của tỉ lệ nhớ mong muốn ───────────────

    [Fact]
    public void MuonNho0PhanTram_ThiKhoangCachPhaiDAINHAT_KhongPhaiNganNhat()
    {
        // Math.Pow(0, -2) = +∞ ⇒ (int)Math.Round(∞) trong C# cho int.MinValue ⇒ Clamp trả 1.
        // Ngữ nghĩa bị ĐẢO NGƯỢC hoàn toàn mà không ngoại lệ nào được ném ra.
        Assert.Equal(FsrsScheduler.MaximumInterval, FsrsScheduler.IntervalForRetention(10, 0));
        Assert.Equal(FsrsScheduler.MaximumInterval, FsrsScheduler.IntervalForRetention(10, -1));
    }

    [Fact]
    public void MuonNho100PhanTram_ThiPhaiOnNGAY()
    {
        Assert.Equal(1, FsrsScheduler.IntervalForRetention(10, 1.0));
        Assert.Equal(1, FsrsScheduler.IntervalForRetention(10, 2.0));
    }

    [Fact]
    public void KhoangCachLuonNamTrongKhoangHopLe_VoiMoiDauVao()
    {
        foreach (var s in new[] { 0.0, 0.01, 1.0, 100.0, 1e9 })
            foreach (var r in new[] { 0.0, 0.5, 0.9, 0.99, 1.0 })
            {
                var kq = FsrsScheduler.IntervalForRetention(s, r);
                Assert.InRange(kq, 1, FsrsScheduler.MaximumInterval);
            }
    }

    [Fact]
    public void KhoangCach_GIAM_DAN_KhiMocNhoTangLen()
    {
        // 🔧 (2026-09-04) Test này thay thế phần kiểm YẾU của test ngay trên.
        //
        // Assert.InRange(kq, 1, MaximumInterval) LUÔN ĐÚNG vì hàm kết thúc bằng Math.Clamp —
        // nó không kiểm được gì cả, và đã CHE MỘT LỖI THẬT: với stability = 1e9 và mốc 0.5,
        // days ≈ 1.28e10 vượt int.MaxValue ⇒ phép ép (int) không kiểm tra cho ra int.MinValue
        // ⇒ Clamp trả về 1. Trong khi cùng stability đó với mốc 0.9 trả 36500. Tức là muốn nhớ
        // ÍT hơn lại phải ôn SỚM hơn — ngữ nghĩa đảo ngược.
        //
        // Tính ĐƠN ĐIỆU mới là thứ đáng khoá: mốc nhớ mong muốn càng cao thì càng phải ôn sớm,
        // nên khoảng cách phải không tăng. Đây là tính chất, không phải con số cụ thể, nên nó
        // vẫn đúng nếu sau này ai đó chỉnh công thức.
        foreach (var s in new[] { 0.01, 1.0, 10.0, 100.0, 1e6, 1e9, 1e12 })
        {
            var mocThap = FsrsScheduler.IntervalForRetention(s, 0.5);
            var mocVua  = FsrsScheduler.IntervalForRetention(s, 0.9);
            var mocCao  = FsrsScheduler.IntervalForRetention(s, 0.99);

            Assert.True(mocThap >= mocVua,
                $"stability={s}: mốc 0.5 cho {mocThap} ngày, mốc 0.9 cho {mocVua} — phải không tăng");
            Assert.True(mocVua >= mocCao,
                $"stability={s}: mốc 0.9 cho {mocVua} ngày, mốc 0.99 cho {mocCao} — phải không tăng");
        }
    }

    [Fact]
    public void DoBenCucLon_ChoKhoangCachDAINHAT_KhongBiTranSoVeMot()
    {
        // Ca cụ thể mà test yếu bỏ lọt.
        Assert.Equal(FsrsScheduler.MaximumInterval, FsrsScheduler.IntervalForRetention(1e9, 0.5));
        Assert.Equal(FsrsScheduler.MaximumInterval, FsrsScheduler.IntervalForRetention(1e12, 0.5));
    }

    // ── ③ FsrsOptimizer KHÔNG được trả tham chiếu tới mảng tham số mặc định ───────────────
    //
    // Triệu chứng cũ (chưa từng xảy ra nhưng chỉ chờ dịp): DefaultParameters là
    // `public static readonly double[]`. `readonly` khoá BIẾN chứ không khoá NỘI DUNG mảng.
    // Ai đó ghi vào result.Parameters[0] là đổi luôn tham số mặc định của TOÀN HỆ THỐNG, cho
    // mọi người dùng, cho tới khi khởi động lại tiến trình.

    [Fact]
    public void BoToiUu_TraVeBanSaoChuKhongPhaiThamChieuThamSoMacDinh()
    {
        // Không đủ dữ liệu ⇒ chắc chắn đi vào nhánh Reject, nhánh trả về bộ nền.
        var ketQua = FsrsOptimizer.Optimize(System.Array.Empty<FsrsOptimizer.ReviewLog>());

        Assert.False(ketQua.Accepted);
        Assert.NotSame(FsrsScheduler.DefaultParameters, ketQua.Parameters);

        // Ghi bậy vào kết quả KHÔNG được làm bẩn bộ mặc định.
        var gocW0 = FsrsScheduler.DefaultParameters[0];
        ketQua.Parameters[0] = -999;
        Assert.Equal(gocW0, FsrsScheduler.DefaultParameters[0]);
    }

    // ── ④ VietnamTime: thay cho DateTime.Now vốn là giờ UTC trên Linux ───────────────────
    //
    // Triệu chứng cũ: mốc nhân đôi XP "trước 12 giờ trưa" lệch đúng 7 tiếng, nên người nộp
    // bài lúc 12h–19h giờ Việt Nam được thưởng còn người học lúc 5h–7h sáng thì không.

    [Fact]
    public void GioVietNam_LuonSom_Hon_UTC_Dung_7_Tieng()
    {
        var utc = new System.DateTime(2026, 9, 3, 3, 0, 0, System.DateTimeKind.Utc);
        var vn  = VietnamTime.FromUtc(utc);

        // Việt Nam không áp dụng giờ mùa hè từ 1975 ⇒ chênh lệch là hằng số +07:00.
        Assert.Equal(10, vn.Hour);
        Assert.Equal(3, vn.Day);
    }

    [Fact]
    public void GioVietNam_QuaNuaDem_ThiSangNgayHomSau()
    {
        // 18:30 UTC ngày 2 = 01:30 sáng ngày 3 giờ Việt Nam. Đây đúng là khoảng mà bản cũ
        // hiển thị sai NGÀY trong tiêu đề Thử thách hằng ngày.
        var utc = new System.DateTime(2026, 9, 2, 18, 30, 0, System.DateTimeKind.Utc);
        var vn  = VietnamTime.FromUtc(utc);

        Assert.Equal(3, vn.Day);
        Assert.Equal(1, vn.Hour);
    }

    [Fact]
    public void GioVietNam_ChapNhanCaDateTime_KhongGanKind()
    {
        // TimeZoneInfo.ConvertTimeFromUtc NÉM ArgumentException nếu Kind là Local. Dữ liệu đọc
        // từ EF Core thường có Kind = Unspecified, nên hàm phải tự chuẩn hoá.
        var khongGanKind = new System.DateTime(2026, 9, 3, 3, 0, 0);   // Kind = Unspecified
        var vn = VietnamTime.FromUtc(khongGanKind);

        Assert.Equal(10, vn.Hour);
    }

    // ── ⑤ Nhân đôi XP: kiểm lại chính luật nghiệp vụ với giờ đã quy đổi đúng ──────────────

    [Fact]
    public void NhanDoiXp_DungMocGioVietNam()
    {
        var sang = new System.DateTime(2026, 9, 3, 7, 0, 0);   // 7h sáng giờ VN
        var chieu = new System.DateTime(2026, 9, 3, 15, 0, 0); // 3h chiều giờ VN

        Assert.True(DailyChallengeRules.QualifiesForDoubleXp(true, sang));
        Assert.False(DailyChallengeRules.QualifiesForDoubleXp(true, chieu));

        // Không phải thử thách thì không bao giờ được nhân đôi, bất kể giờ nào.
        Assert.False(DailyChallengeRules.QualifiesForDoubleXp(false, sang));
    }
}
