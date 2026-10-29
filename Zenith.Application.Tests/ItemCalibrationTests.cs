using Xunit;
using Zenith.Application.Features.Quizzes;

namespace Zenith.Application.Tests;

/// <summary>
/// 🆕 (2026-09-03, đợt 5) Test cho việc hiệu chuẩn độ khó câu hỏi theo mô hình Rasch.
///
/// ⚠️ MỌI KỲ VỌNG SỐ HỌC Ở ĐÂY ĐÃ ĐƯỢC ĐỐI CHIẾU BẰNG BẢN MÔ PHỎNG PYTHON trước khi viết —
/// đúng quy trình đã bắt được lỗi thật ở bốn đợt trước. Riêng lần này bản mô phỏng phát hiện
/// một lỗi thiết kế: thứ tự kẹp/co ngót ban đầu làm CO NGÓT HOÀN TOÀN VÔ HIỆU (8 lượt và 200
/// lượt cùng cho b = 4.0). Test ⑤ bên dưới khoá lại đúng hành vi đã sửa.
/// </summary>
public class ItemCalibrationTests
{
    // ── Trợ giúp dựng dữ liệu ────────────────────────────────────────────────

    /// <summary>
    /// Dựng một người học có năng lực xác định: làm <paramref name="soCauNen"/> câu "nền",
    /// đúng <paramref name="soDungNen"/> câu. Các câu nền chính là thứ cho phép mô hình ước
    /// lượng θ của người đó — không có chúng thì mọi người đều bị coi là năng lực trung bình.
    /// </summary>
    private static void ThemNguoiHoc(
        List<ItemCalibration.ItemResponse> ra, Guid userId, int soCauNen, int soDungNen)
    {
        for (var i = 0; i < soCauNen; i++)
            ra.Add(new ItemCalibration.ItemResponse(
                QuestionId: Guid.Parse($"00000000-0000-0000-0000-{i:D12}"),
                UserId: userId,
                IsCorrect: i < soDungNen));
    }

    private static Guid Q(int n) => Guid.Parse($"ffffffff-0000-0000-0000-{n:D12}");
    private static Guid U(int n) => Guid.Parse($"aaaaaaaa-0000-0000-0000-{n:D12}");

    // ── ① Hành vi cơ bản ─────────────────────────────────────────────────────

    [Fact]
    public void KhongCoDuLieu_TraVeRong()
    {
        Assert.Empty(ItemCalibration.Calibrate(Array.Empty<ItemCalibration.ItemResponse>()));
    }

    [Fact]
    public void DuoiNguongMauToiThieu_KhongHieuChuan()
    {
        // 7 lượt — dưới MinSampleSize = 8. Phải bỏ qua hoàn toàn để bên gọi giữ nhãn của AI,
        // thay vì ghi đè bằng một ước lượng dựng trên nhiễu.
        var r = new List<ItemCalibration.ItemResponse>();
        for (var i = 0; i < ItemCalibration.MinSampleSize - 1; i++)
            r.Add(new ItemCalibration.ItemResponse(Q(1), U(i), false));

        Assert.Empty(ItemCalibration.Calibrate(r));
    }

    [Fact]
    public void DungNguongMauToiThieu_ThiCoHieuChuan()
    {
        var r = new List<ItemCalibration.ItemResponse>();
        for (var i = 0; i < ItemCalibration.MinSampleSize; i++)
            r.Add(new ItemCalibration.ItemResponse(Q(1), U(i), false));

        var ketQua = ItemCalibration.Calibrate(r);
        Assert.Single(ketQua);
        Assert.Equal(ItemCalibration.MinSampleSize, ketQua[0].SampleSize);
    }

    [Fact]
    public void AiCungLamSai_ThiLaCauKHO()
    {
        var r = new List<ItemCalibration.ItemResponse>();
        for (var i = 0; i < 12; i++)
        {
            ThemNguoiHoc(r, U(i), soCauNen: 4, soDungNen: 2);   // năng lực trung bình (θ ≈ 0)
            r.Add(new ItemCalibration.ItemResponse(Q(1), U(i), false));
        }

        var cau = ItemCalibration.Calibrate(r).Single(x => x.QuestionId == Q(1));

        Assert.Equal(3, cau.Level);
        Assert.True(cau.Difficulty > 1.0, $"độ khó phải dương và lớn, thực tế {cau.Difficulty}");
        Assert.Equal(0, cau.AccuracyPercent);
    }

    [Fact]
    public void AiCungLamDung_ThiLaCauDE()
    {
        var r = new List<ItemCalibration.ItemResponse>();
        for (var i = 0; i < 12; i++)
        {
            ThemNguoiHoc(r, U(i), soCauNen: 4, soDungNen: 2);
            r.Add(new ItemCalibration.ItemResponse(Q(1), U(i), true));
        }

        var cau = ItemCalibration.Calibrate(r).Single(x => x.QuestionId == Q(1));

        Assert.Equal(1, cau.Level);
        Assert.True(cau.Difficulty < -1.0, $"độ khó phải âm và lớn, thực tế {cau.Difficulty}");
        Assert.Equal(100, cau.AccuracyPercent);
    }

    // ── ② TÍNH CHẤT CỐT LÕI: tách độ khó câu hỏi khỏi năng lực người làm ─────
    //
    // Đây là lý do TỒN TẠI của cả lớp này, và là điều mà "tỉ lệ trả lời đúng" không làm được.
    // Hai câu dưới đây có CÙNG tỉ lệ đúng 50%, nhưng một câu chỉ người GIỎI đụng tới còn câu
    // kia chỉ người YẾU đụng tới ⇒ độ khó thật của chúng phải khác hẳn nhau.

    [Fact]
    public void CungTiLeDung50_NhungNhomLamKhacNhau_ThiDoKhoKhacNhau()
    {
        var r = new List<ItemCalibration.ItemResponse>();

        // Nhóm GIỎI: đúng 9/10 câu nền. Họ chỉ làm đúng một nửa Q(1) ⇒ Q(1) phải là câu KHÓ.
        for (var i = 0; i < 10; i++)
        {
            ThemNguoiHoc(r, U(i), soCauNen: 10, soDungNen: 9);
            r.Add(new ItemCalibration.ItemResponse(Q(1), U(i), i % 2 == 0));
        }

        // Nhóm YẾU: đúng 1/10 câu nền. Họ vẫn làm đúng một nửa Q(2) ⇒ Q(2) phải là câu DỄ.
        for (var i = 100; i < 110; i++)
        {
            ThemNguoiHoc(r, U(i), soCauNen: 10, soDungNen: 1);
            r.Add(new ItemCalibration.ItemResponse(Q(2), U(i), i % 2 == 0));
        }

        var ketQua = ItemCalibration.Calibrate(r);
        var khoThat = ketQua.Single(x => x.QuestionId == Q(1));
        var deThat  = ketQua.Single(x => x.QuestionId == Q(2));

        // Tỉ lệ thô GIỐNG HỆT nhau — nếu chỉ dùng tỉ lệ thì hai câu này không phân biệt được.
        Assert.Equal(khoThat.AccuracyPercent, deThat.AccuracyPercent);

        // Nhưng độ khó Rasch tách được chúng ra.
        Assert.True(khoThat.Difficulty > deThat.Difficulty,
            $"câu người giỏi làm 50% ({khoThat.Difficulty}) phải khó hơn câu người yếu làm 50% ({deThat.Difficulty})");
        Assert.Equal(3, khoThat.Level);
        Assert.Equal(1, deThat.Level);
    }

    // ── ③ Co ngót theo cỡ mẫu ────────────────────────────────────────────────

    [Fact]
    public void MauCangLon_ThiCangTinUocLuong()
    {
        double DoKhoVoiCoMau(int n)
        {
            var r = new List<ItemCalibration.ItemResponse>();
            for (var i = 0; i < n; i++)
            {
                ThemNguoiHoc(r, U(i), soCauNen: 4, soDungNen: 2);
                r.Add(new ItemCalibration.ItemResponse(Q(1), U(i), false));
            }
            return ItemCalibration.Calibrate(r).Single(x => x.QuestionId == Q(1)).Difficulty;
        }

        var n8   = DoKhoVoiCoMau(8);
        var n50  = DoKhoVoiCoMau(50);
        var n200 = DoKhoVoiCoMau(200);

        // Cùng một dữ liệu cực đoan (sai 100%), mẫu lớn hơn phải cho ước lượng MẠNH hơn.
        // ⚠️ Đây chính là test mà bản nháp đầu tiên KHÔNG QUA: khi đó cả ba đều bằng 4.0 vì
        // phép kẹp xảy ra sau co ngót và nuốt mất tác dụng của co ngót.
        Assert.True(n8 < n50,  $"n=8 ({n8}) phải yếu hơn n=50 ({n50})");
        Assert.True(n50 < n200, $"n=50 ({n50}) phải yếu hơn n=200 ({n200})");

        // Và mẫu nhỏ phải bị kéo về giữa một cách đáng kể.
        Assert.True(n8 < ItemCalibration.MaxDifficulty * 0.75,
            $"mẫu 8 lượt không được cho ra ước lượng gần cực đại, thực tế {n8}");
    }

    // ── ④ Tất định ───────────────────────────────────────────────────────────

    [Fact]
    public void ChayHaiLanTrenCungDuLieu_RaKetQuaGiongHetNhau()
    {
        var r = new List<ItemCalibration.ItemResponse>();
        for (var i = 0; i < 15; i++)
        {
            ThemNguoiHoc(r, U(i), soCauNen: 6, soDungNen: i % 5);
            r.Add(new ItemCalibration.ItemResponse(Q(1), U(i), i % 3 == 0));
            r.Add(new ItemCalibration.ItemResponse(Q(2), U(i), i % 2 == 0));
        }

        var lan1 = ItemCalibration.Calibrate(r);
        var lan2 = ItemCalibration.Calibrate(r);

        Assert.Equal(lan1.Count, lan2.Count);
        for (var i = 0; i < lan1.Count; i++)
        {
            Assert.Equal(lan1[i].QuestionId, lan2[i].QuestionId);
            Assert.Equal(lan1[i].Difficulty, lan2[i].Difficulty, 10);
        }
    }

    [Fact]
    public void KetQuaLuonSapTheoQuestionId()
    {
        var r = new List<ItemCalibration.ItemResponse>();
        foreach (var q in new[] { 9, 3, 7, 1 })
            for (var i = 0; i < 10; i++)
            {
                ThemNguoiHoc(r, U(i), 4, 2);
                r.Add(new ItemCalibration.ItemResponse(Q(q), U(i), i % 2 == 0));
            }

        var ketQua = ItemCalibration.Calibrate(r);
        var ids = ketQua.Select(x => x.QuestionId).ToList();

        Assert.Equal(ids.OrderBy(x => x).ToList(), ids);
    }

    // ── ⑤ Hàm phụ trợ ────────────────────────────────────────────────────────

    [Theory]
    [InlineData(-3.0, 1)]
    [InlineData(-0.71, 1)]
    [InlineData(-0.7, 2)]    // đúng biên ⇒ thuộc mức giữa
    [InlineData(0.0, 2)]
    [InlineData(0.7, 2)]     // đúng biên ⇒ thuộc mức giữa
    [InlineData(0.71, 3)]
    [InlineData(3.0, 3)]
    public void QuyDoiThangLogitVeBaBac(double doKho, int bacMongDoi)
    {
        Assert.Equal(bacMongDoi, ItemCalibration.ToDifficultyLevel(doKho));
    }

    [Fact]
    public void XacSuat_NangLucBangDoKho_ThiDungMotNua()
    {
        // Đây là tính chất định nghĩa của thang Rasch: θ = b ⇔ 50% cơ hội làm đúng.
        Assert.Equal(0.5, ItemCalibration.Probability(1.5, 1.5), 10);
        Assert.Equal(0.5, ItemCalibration.Probability(-2.0, -2.0), 10);
    }

    [Fact]
    public void XacSuat_TangTheoNangLuc()
    {
        var yeu    = ItemCalibration.Probability(-2, 0);
        var trung  = ItemCalibration.Probability(0, 0);
        var gioi   = ItemCalibration.Probability(2, 0);

        Assert.True(yeu < trung && trung < gioi);
    }

    [Fact]
    public void Logit_KhongBaoGioTraVeVoCucHayNaN()
    {
        // Kẹp hai đầu là bắt buộc: p = 0 hoặc p = 1 cho ±∞, và NaN sau đó lan âm thầm vì mọi
        // so sánh với NaN đều false — sẽ không có ngoại lệ nào, chỉ có kết quả sai.
        foreach (var p in new[] { 0.0, 1.0, -5.0, 5.0, 0.5 })
        {
            var v = ItemCalibration.Logit(p);
            Assert.False(double.IsNaN(v), $"Logit({p}) ra NaN");
            Assert.False(double.IsInfinity(v), $"Logit({p}) ra vô cực");
        }
    }

    [Theory]
    [InlineData(5, "còn ít dữ liệu")]
    [InlineData(29, "còn ít dữ liệu")]
    [InlineData(30, "khá đáng tin")]
    [InlineData(99, "khá đáng tin")]
    [InlineData(100, "rất đáng tin")]
    public void NhanDoTinCay(int coMau, string nhanMongDoi)
    {
        Assert.Equal(nhanMongDoi, ItemCalibration.ConfidenceLabel(coMau));
    }

    // ── ⑥ Không bao giờ sinh ra giá trị vô nghĩa ─────────────────────────────

    [Fact]
    public void DoKhoLuonNamTrongKhoangChoPhepVaKhongBaoGioLaNaN()
    {
        var rnd = new Random(12345);
        var r = new List<ItemCalibration.ItemResponse>();

        // 40 câu × 25 người, kết quả ngẫu nhiên — ép qua đủ mọi hình dạng dữ liệu, kể cả câu
        // toàn đúng và câu toàn sai.
        for (var u = 0; u < 25; u++)
            for (var q = 0; q < 40; q++)
                r.Add(new ItemCalibration.ItemResponse(Q(q), U(u), rnd.Next(2) == 0));

        foreach (var x in ItemCalibration.Calibrate(r))
        {
            Assert.False(double.IsNaN(x.Difficulty), $"câu {x.QuestionId} ra NaN");
            Assert.InRange(x.Difficulty, -ItemCalibration.MaxDifficulty, ItemCalibration.MaxDifficulty);
            Assert.InRange(x.Level, 1, 3);
            Assert.InRange(x.AccuracyPercent, 0, 100);
        }
    }
}
