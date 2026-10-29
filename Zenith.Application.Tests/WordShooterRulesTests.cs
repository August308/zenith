using Xunit;
using Zenith.Application.Features.WordShooter;

namespace Zenith.Application.Tests;

/// <summary>
/// 🆕 (2026-09-29, đợt 20) Luật game Bắn Chữ.
///
/// Trọng tâm KHÔNG phải "hàm có chạy không" mà là ba tính chất mà một người sửa thuật toán về
/// sau rất dễ phá: thẻ dài luôn đủ thời gian gõ, tăng khó không bao giờ biến thành bất khả thi,
/// và phép chuẩn hoá khoan dung đúng hai thứ không mang nghĩa (hoa/thường, khoảng trắng) mà
/// KHÔNG khoan dung với dấu tiếng Việt.
///
/// Mọi kỳ vọng ở đây đã được đối chiếu bằng tools/kiem-tra/shooter_sim.py (luật 2.4 bước 3).
/// </summary>
public class WordShooterRulesTests
{
    // ── Cấp độ ──────────────────────────────────────────────────────────────────────────

    [Theory]
    [InlineData(0, 1)]
    [InlineData(2, 1)]
    [InlineData(3, 2)]
    [InlineData(5, 2)]
    [InlineData(6, 3)]
    public void CapDoTangSauMoiBaTheDaPha(int daPha, int capMongDoi)
        => Assert.Equal(capMongDoi, WordShooterRules.LevelFor(daPha));

    /// <summary>
    /// 🔧 (2026-09-29, đợt 20) ĐƯỜNG TĂNG KHÓ PHẢI DÙNG ĐƯỢC TRONG MỘT VÁN.
    ///
    /// Đây là phép kiểm đã THIẾU, và vì thiếu nên một lỗi thiết kế sống sót: với
    /// DestroyedPerLevel = 6, một ván CardsPerRound = 20 thẻ chỉ đạt tới cấp 4 — cấp 5 đến 8 là
    /// CẤP CHẾT, không người chơi nào từng thấy. Toàn bộ đường tăng khó (số vật thể 2→5, thời gian
    /// rơi giảm 4,2 giây) được hiệu chỉnh cho một vùng mà game không bao giờ bước vào, và ca test
    /// MucKhoNhatVanGoKip ở trên thì kiểm đúng cái vùng chết đó.
    ///
    /// Hai điều kiện dưới đây khoá chuyện đó lại: ván phải dùng ít nhất 3/4 thang cấp, và phải
    /// CHẠM được trần số vật thể cùng lúc — vì đó là đòn tăng khó chính của game.
    /// </summary>
    [Fact]
    public void MotVanPhaiDungGanHetThangCapDo()
    {
        var capDatDuoc = WordShooterRules.LevelFor(WordShooterRules.CardsPerRound(60) - 1);

        Assert.True(capDatDuoc >= WordShooterRules.MaxLevel * 0.75,
            $"một ván chỉ đạt cấp {capDatDuoc}/{WordShooterRules.MaxLevel} — các cấp trên là cấp chết");
        Assert.Equal(WordShooterRules.MaxOnScreenCap, WordShooterRules.MaxOnScreen(capDatDuoc));
    }

    [Fact]
    public void CapDoKhongVuotTran()
        => Assert.Equal(WordShooterRules.MaxLevel, WordShooterRules.LevelFor(100_000));

    [Fact]
    public void SoAmKhongLamCapDoAm()
        => Assert.Equal(1, WordShooterRules.LevelFor(-5));

    // ── Số vật thể cùng lúc: ĐÒN TĂNG KHÓ CHÍNH ─────────────────────────────────────────

    [Theory]
    [InlineData(1, 2)]
    [InlineData(2, 2)]
    [InlineData(3, 3)]
    [InlineData(5, 4)]
    [InlineData(7, 5)]
    public void SoVatTheTangDanTheoCap(int cap, int soMongDoi)
        => Assert.Equal(soMongDoi, WordShooterRules.MaxOnScreen(cap));

    [Fact]
    public void SoVatTheKhongVuotTran()
        => Assert.Equal(WordShooterRules.MaxOnScreenCap, WordShooterRules.MaxOnScreen(99));

    // ── Thời gian rơi: PHÉP KIỂM QUAN TRỌNG NHẤT CỦA TỆP NÀY ────────────────────────────

    /// <summary>
    /// Ở cấp KHÓ NHẤT, với thẻ ĐÃ VỮNG (rơi nhanh nhất có thể), mọi độ dài đáp án vẫn phải cho
    /// người chơi gõ dưới 3 ký tự/giây.
    ///
    /// Vì sao 3: 5 ký tự/giây (300 ký tự/phút) là mức gõ KHÁ NHANH của sinh viên, nên đòi hỏi
    /// tối đa 3 là còn chỗ thở. Vượt mức này thì thẻ dài thành thẻ KHÔNG THỂ bắn dù người học
    /// biết đáp án — và triệu chứng nhìn thấy là "game bị lỗi", không phải "game khó".
    /// </summary>
    [Fact]
    public void MucKhoNhatVanGoKip()
    {
        for (var n = 1; n <= WordShooterRules.MaxAnswerChars; n++)
        {
            var giay = WordShooterRules.FallSeconds(WordShooterRules.MaxLevel, n, known: true);
            Assert.True(n / giay <= 3.0,
                $"đáp án {n} ký tự chỉ có {giay:F2} giây ⇒ đòi {n / giay:F2} ký tự/giây");
        }
    }

    [Fact]
    public void DapAnDaiHonLuonDuocNhieuThoiGianHon()
    {
        for (var n = 1; n < WordShooterRules.MaxAnswerChars; n++)
            Assert.True(WordShooterRules.FallSeconds(3, n + 1, false) >= WordShooterRules.FallSeconds(3, n, false));
    }

    [Fact]
    public void LenCapKhongBaoGioDeHonCapTruoc()
    {
        for (var cap = 1; cap < WordShooterRules.MaxLevel; cap++)
            Assert.True(WordShooterRules.FallSeconds(cap + 1, 8, false) <= WordShooterRules.FallSeconds(cap, 8, false));
    }

    [Fact]
    public void TheDaVungRoiNhanhHonHoacBangTheChuaChac()
        => Assert.True(WordShooterRules.FallSeconds(4, 10, known: true)
                       <= WordShooterRules.FallSeconds(4, 10, known: false));

    /// <summary>
    /// 🔧 (đợt 20) Sàn thời gian HIỆN LÀ MÃ CHẾT — ghim lại sự thật đó.
    ///
    /// Với bộ hằng số hiện tại, mức rơi thấp nhất (3,3 + 0,25n) luôn lớn hơn sàn (3,0 + 0,20n),
    /// nên MinFallSeconds không bao giờ được dùng. Nó là lá chắn phòng xa, không phải phép chặn
    /// đang hoạt động.
    ///
    /// Ca test này KHÔNG đòi sàn phải chết mãi — nó chỉ bắt người nâng MaxLevel hoặc đổi hệ số
    /// phải ĐỌC lại chú thích và xác nhận game vẫn chơi được. Một lá chắn chết mà tưởng đang gác
    /// thì tệ hơn không có lá chắn.
    /// </summary>
    [Fact]
    public void SanThoiGianHienLaLaChanPhongXa_ChuaChamToi()
    {
        for (var n = 1; n <= WordShooterRules.MaxAnswerChars; n++)
            Assert.True(
                WordShooterRules.FallSeconds(WordShooterRules.MaxLevel, n, known: true)
                    > WordShooterRules.MinFallSeconds(n),
                $"sàn đã bắt đầu có tác dụng ở đáp án {n} ký tự — đọc lại chú thích MinFallSeconds");
    }

    [Fact]
    public void ThoiGianRoiCoTran20Giay()
        => Assert.True(WordShooterRules.FallSeconds(1, WordShooterRules.MaxAnswerChars, false) <= 20.0);

    // ── Thuyền vàng ─────────────────────────────────────────────────────────────────────

    [Fact]
    public void LuotSinhDauTienKhongBaoGioLaThuyenVang()
        => Assert.False(WordShooterRules.IsGolden(0));

    [Theory]
    [InlineData(5, true)]
    [InlineData(10, true)]
    [InlineData(4, false)]
    [InlineData(6, false)]
    public void ThuyenVangDungNhipDaDinh(int chiSo, bool mongDoi)
        => Assert.Equal(mongDoi, WordShooterRules.IsGolden(chiSo));

    // ── Chấm điểm ───────────────────────────────────────────────────────────────────────

    [Fact]
    public void BanTrungKhongThuongTocDoKhongChuoi_DuocDiemNen()
        => Assert.Equal(WordShooterRules.BasePoints, WordShooterRules.PointsFor(false, 0, 0));

    [Fact]
    public void ThuyenVangNhanDoiDiem()
        => Assert.Equal(WordShooterRules.BasePoints * WordShooterRules.GoldenMultiplier,
                        WordShooterRules.PointsFor(true, 0, 0));

    [Fact]
    public void ThuongTocDoToiDaKhiConNguyenThoiGian()
        => Assert.Equal(WordShooterRules.BasePoints + WordShooterRules.MaxTimeBonus,
                        WordShooterRules.PointsFor(false, 1.0, 0));

    [Fact]
    public void ChuoiCoTranDem()
    {
        var tran = WordShooterRules.PointsFor(false, 0, WordShooterRules.MaxStreakCounted);
        Assert.Equal(tran, WordShooterRules.PointsFor(false, 0, WordShooterRules.MaxStreakCounted + 50));
    }

    [Fact]
    public void TyLeNgoaiKhoangBiKep()
    {
        Assert.Equal(WordShooterRules.PointsFor(false, 0, 0), WordShooterRules.PointsFor(false, -5, 0));
        Assert.Equal(WordShooterRules.PointsFor(false, 1, 0), WordShooterRules.PointsFor(false, 99, 0));
    }

    /// <summary>
    /// 🔧 (2026-09-29, đợt 20 — lượt soi độc lập) LÀM TRÒN phải khớp bản JS.
    ///
    /// Math.Round của .NET mặc định làm tròn VỀ SỐ CHẴN (22,5 → 22) còn Math.round của JavaScript
    /// làm tròn NỬA LÊN (22,5 → 23). Ván solo chấm điểm bằng bản sao JS của PointsFor, nên để mặc
    /// định là hai bên lệch 1 điểm ở đúng các mốc x,5 — và mô phỏng Python (round() cũng làm tròn về
    /// số chẵn) sẽ báo lệch mà không ai biết bên nào mới sai.
    ///
    /// 0,45 × 50 = 22,5 — đúng mốc gây lệch.
    /// </summary>
    [Fact]
    public void LamTronThuongTocDo_NUALEN_DeKhopBanJavaScript()
        => Assert.Equal(WordShooterRules.BasePoints + 23, WordShooterRules.PointsFor(false, 0.45, 0));

    [Fact]
    public void ChuoiAmKhongTruDiem()
        => Assert.Equal(WordShooterRules.BasePoints, WordShooterRules.PointsFor(false, 0, -3));

    // ── Chuẩn hoá và so đáp án ──────────────────────────────────────────────────────────

    [Theory]
    [InlineData("cat", "cat")]
    [InlineData("CAT", "cat")]
    [InlineData("  cat  ", "cat")]
    [InlineData("n  log   n", "n log n")]
    [InlineData("N Log N", "n log n")]
    public void ChuanHoaGomTrangVaHaChuThuong(string vao, string ra)
        => Assert.Equal(ra, WordShooterRules.Normalize(vao));

    [Fact]
    public void ChuanHoaChuoiRongVaNull()
    {
        Assert.Equal(string.Empty, WordShooterRules.Normalize(null));
        Assert.Equal(string.Empty, WordShooterRules.Normalize("   "));
    }

    [Fact]
    public void KhoanDungVoiHoaThuongVaKhoangTrang()
    {
        Assert.True(WordShooterRules.Matches("N  LOG  N", "n log n"));
        Assert.True(WordShooterRules.Matches("  Photosynthesis ", "photosynthesis"));
    }

    /// <summary>
    /// ⚠️ CỐ Ý KHÔNG bỏ dấu tiếng Việt. Bỏ dấu thì "hoc" khớp "học" và người học gõ sai dấu vẫn
    /// được tính đúng — với tài liệu tiếng Việt, điều đó xoá sạch mục đích của game.
    /// </summary>
    [Fact]
    public void KHONGKhoanDungVoiDauTiengViet()
    {
        Assert.False(WordShooterRules.Matches("hoc", "học"));
        Assert.False(WordShooterRules.Matches("thang", "tháng"));
        Assert.True(WordShooterRules.Matches("HỌC", "học"));   // nhưng hoa/thường thì vẫn khớp
    }

    [Fact]
    public void DapAnRongThiKhongTheDung()
    {
        Assert.False(WordShooterRules.Matches("gì cũng được", null));
        Assert.False(WordShooterRules.Matches("", ""));
    }

    [Fact]
    public void GoThieuHoacThuaKhongKhop()
    {
        Assert.False(WordShooterRules.Matches("photosynthesi", "photosynthesis"));
        Assert.False(WordShooterRules.Matches("photosynthesiss", "photosynthesis"));
    }

    // ── Thẻ chơi được ───────────────────────────────────────────────────────────────────

    [Fact]
    public void TheBinhThuongChoiDuoc()
        => Assert.True(WordShooterRules.IsPlayable("quang hợp", "photosynthesis"));

    [Fact]
    public void DapAnDungTranKyTuVanChoiDuoc()
        => Assert.True(WordShooterRules.IsPlayable("gợi nhắc đủ dài",
                        new string('a', WordShooterRules.MaxAnswerChars)));

    [Fact]
    public void DapAnVuotTranMotKyTuBiLoai()
        => Assert.False(WordShooterRules.IsPlayable("gợi nhắc đủ dài",
                        new string('a', WordShooterRules.MaxAnswerChars + 1)));

    [Fact]
    public void GoiNhacQuaNganBiLoai()
        => Assert.False(WordShooterRules.IsPlayable("a", "cat"));

    /// <summary>
    /// 🔧 (2026-09-29, đợt 20 — lượt soi thứ tư) Trần độ dài gợi nhắc phải KHỚP CỘT nvarchar(500).
    ///
    /// Trước khi có trần này, gợi nhắc lấy nguyên văn từ AI và không ai chặn — AI trả về một prompt
    /// dạng đoạn văn là `SaveChangesAsync` ném "String or binary data would be truncated", cả lượt
    /// sinh vỡ SAU KHI đã tốn một lần gọi AI có tiền.
    /// </summary>
    [Fact]
    public void GoiNhacDungTranVanChoiDuoc()
        => Assert.True(WordShooterRules.IsPlayable(
            new string('g', WordShooterRules.MaxPromptChars), "abc"));

    [Fact]
    public void GoiNhacVuotTranMotKyTuBiLoai()
        => Assert.False(WordShooterRules.IsPlayable(
            new string('g', WordShooterRules.MaxPromptChars + 1), "abc"));

    /// <summary>
    /// Ghim lại quan hệ giữa LUẬT và CỘT. Cột rộng hơn luật một quãng là cố ý (xem
    /// WordPackItemConfiguration): siết luật thì tự do, nới luật thì mới cần migration.
    /// Đảo lại — luật rộng hơn cột — là đường vỡ ở SQL.
    /// </summary>
    [Fact]
    public void LuatDoDaiKhongBaoGioRongHonCot()
    {
        Assert.Equal(500, WordShooterRules.MaxPromptChars);   // nvarchar(500)
        Assert.Equal(200, WordShooterRules.MaxHintChars);     // nvarchar(200)
        Assert.True(WordShooterRules.MaxAnswerChars < 50);    // nvarchar(50)
    }

    [Fact]
    public void GoiNhacTrungDapAnBiLoai()
    {
        Assert.False(WordShooterRules.IsPlayable("photosynthesis", "photosynthesis"));
        // Trùng sau khi chuẩn hoá cũng bị loại — nếu không thì AI viết hoa khác đi là lọt.
        Assert.False(WordShooterRules.IsPlayable("Photosynthesis", "photosynthesis"));
    }

    [Fact]
    public void NullKhongLamNoHam()
        => Assert.False(WordShooterRules.IsPlayable(null, null));

    /// <summary>
    /// Ba ca THẬT từ tài liệu học thuật — đây là lý do luật 20 ký tự tồn tại, và lý do nó phải
    /// loại chứ không được nới.
    /// </summary>
    [Fact]
    public void CaThatTuTaiLieuHocThuat()
    {
        Assert.True(WordShooterRules.IsPlayable("độ phức tạp trung bình của quicksort", "n log n"));
        Assert.True(WordShooterRules.IsPlayable("Hiệp định Genève được ký năm nào", "1954"));
        Assert.False(WordShooterRules.IsPlayable("điều kiện để cây AVL cân bằng",
            "hiệu chiều cao hai cây con không vượt quá 1"));
    }

    // ── Số thẻ một ván ──────────────────────────────────────────────────────────────────

    [Fact]
    public void SoTheMotVanCoTran20()
        => Assert.Equal(20, WordShooterRules.CardsPerRound(60));

    [Fact]
    public void BoNhoHonTranThiDungCaBo()
        => Assert.Equal(7, WordShooterRules.CardsPerRound(7));

    [Fact]
    public void BoRongKhongLamHamNem()
        => Assert.Equal(0, WordShooterRules.CardsPerRound(-3));
}
