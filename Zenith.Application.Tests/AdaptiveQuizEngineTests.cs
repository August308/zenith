using Xunit;
using Zenith.Application.Features.Quizzes;
using Zenith.Domain.Entities;

namespace Zenith.Application.Tests;

/// <summary>
/// 🆕 (2026-09-01) Test cho QUIZ THÍCH ỨNG.
///
/// Luật điều chỉnh là bậc thang "đúng 2 câu thì lên, sai 1 câu thì xuống" — quy tắc có tính
/// chất đã chứng minh: hội tụ về mức khó mà người làm trả lời đúng ~70,7%. Các test dưới đây
/// khoá chặt đúng luật đó, để sau này không ai đổi thành "đúng 1 câu là lên" (hội tụ về 50%,
/// tức là bài quiz đoán mò một nửa) mà không nhận ra hệ quả.
/// </summary>
public class AdaptiveQuizEngineTests
{
    private static AdaptiveQuizEngine.AnswerRecord Dung(int mucKho = 2) => new(mucKho, true);
    private static AdaptiveQuizEngine.AnswerRecord Sai(int mucKho = 2)  => new(mucKho, false);

    // ── Luật bậc thang ───────────────────────────────────────────────────────

    [Fact]
    public void ChuaTraLoiCauNao_BatDauOMucTrungBinh()
    {
        // Không giả định gì về người học ở câu đầu tiên.
        Assert.Equal(AdaptiveQuizEngine.MediumLevel,
            AdaptiveQuizEngine.NextDifficulty(Array.Empty<AdaptiveQuizEngine.AnswerRecord>()));
    }

    [Fact]
    public void DungMotCau_CHUANANGMuc()
    {
        // Một câu đúng có thể là may. Phải hai câu liên tiếp mới coi là bằng chứng.
        Assert.Equal(AdaptiveQuizEngine.MediumLevel,
            AdaptiveQuizEngine.NextDifficulty(new[] { Dung() }));
    }

    [Fact]
    public void DungHaiCauLienTiep_ThiNangMotBac()
    {
        Assert.Equal(AdaptiveQuizEngine.HardLevel,
            AdaptiveQuizEngine.NextDifficulty(new[] { Dung(), Dung() }));
    }

    [Fact]
    public void SaiMotCau_ThiHaMotBacNGAY()
    {
        // Không đối xứng có chủ đích: hạ ngay khi sai, chỉ nâng khi đúng hai lần. Chính sự
        // bất đối xứng này tạo ra điểm hội tụ 70,7% thay vì 50%.
        Assert.Equal(AdaptiveQuizEngine.EasyLevel,
            AdaptiveQuizEngine.NextDifficulty(new[] { Sai() }));
    }

    [Fact]
    public void DungLienTiepMai_ThiChanOMucKhoNhat()
    {
        var toanDung = Enumerable.Repeat(Dung(), 20).ToList();
        Assert.Equal(AdaptiveQuizEngine.HardLevel, AdaptiveQuizEngine.NextDifficulty(toanDung));
    }

    [Fact]
    public void SaiLienTiepMai_ThiChanOMucDeNhat()
    {
        var toanSai = Enumerable.Repeat(Sai(), 20).ToList();
        Assert.Equal(AdaptiveQuizEngine.EasyLevel, AdaptiveQuizEngine.NextDifficulty(toanSai));
    }

    [Fact]
    public void SaiSauKhiDaLenMucKho_ThiTutXuongTrungBinh()
    {
        var lichSu = new[] { Dung(), Dung(), Sai(3) };   // lên Khó rồi sai một câu
        Assert.Equal(AdaptiveQuizEngine.MediumLevel, AdaptiveQuizEngine.NextDifficulty(lichSu));
    }

    [Fact]
    public void ChuoiDungBiXoaSauMoiLanNangBac()
    {
        // Đúng 2 câu → lên Khó, chuỗi về 0. Đúng thêm 1 câu nữa thì CHƯA được lên tiếp
        // (mà ở đây cũng đã kịch trần rồi, nên kiểm ở mức thấp hơn cho rõ ý).
        var sauKhiTut = new[] { Sai(), Dung(1), Dung(1) };  // Dễ → đúng 2 câu → Trung bình
        Assert.Equal(AdaptiveQuizEngine.MediumLevel, AdaptiveQuizEngine.NextDifficulty(sauKhiTut));

        var themMotCauDung = new[] { Sai(), Dung(1), Dung(1), Dung(2) };
        Assert.Equal(AdaptiveQuizEngine.MediumLevel, AdaptiveQuizEngine.NextDifficulty(themMotCauDung));
    }

    [Fact]
    public void ChuoiDungBiXoaKhiTraLoiSai()
    {
        // Đúng 1 → sai → đúng 1: KHÔNG được lên, vì hai câu đúng không liên tiếp.
        var lichSu = new[] { Dung(), Sai(), Dung(1) };
        Assert.Equal(AdaptiveQuizEngine.EasyLevel, AdaptiveQuizEngine.NextDifficulty(lichSu));
    }

    [Fact]
    public void KHONGPhuThuocThuTuGoiHam_TinhLaiTuDauMoiLan()
    {
        // Hàm phải cho cùng kết quả dù gọi bao nhiêu lần, vì mỗi câu hỏi là một lần tải trang
        // riêng và máy chủ tính lại toàn bộ lịch sử mỗi lần (xem QuizController.Next).
        var lichSu = new[] { Dung(), Dung(), Sai(3), Dung(2), Dung(2) };

        var lan1 = AdaptiveQuizEngine.NextDifficulty(lichSu);
        var lan2 = AdaptiveQuizEngine.NextDifficulty(lichSu);
        var lan3 = AdaptiveQuizEngine.NextDifficulty(lichSu);

        Assert.Equal(lan1, lan2);
        Assert.Equal(lan2, lan3);
    }

    [Fact]
    public void MucKhoLuonNamTrongPhamViHopLe()
    {
        var ngauNhien = new Random(42);
        var lichSu = new List<AdaptiveQuizEngine.AnswerRecord>();

        for (var i = 0; i < 200; i++)
        {
            lichSu.Add(new AdaptiveQuizEngine.AnswerRecord(ngauNhien.Next(1, 4), ngauNhien.Next(2) == 0));
            Assert.InRange(AdaptiveQuizEngine.NextDifficulty(lichSu),
                AdaptiveQuizEngine.EasyLevel, AdaptiveQuizEngine.HardLevel);
        }
    }

    // ── Kho câu hỏi ──────────────────────────────────────────────────────────

    [Fact]
    public void KhoCauHoi_LuonLonHonSoCauPhaiLam()
    {
        // Nếu kho bằng đúng độ dài bài thì cuối cùng ai cũng làm hết mọi câu và "thích ứng"
        // chỉ còn là đổi thứ tự — mất sạch ý nghĩa.
        foreach (var doDai in new[] { 5, 10, 15 })
            Assert.True(AdaptiveQuizEngine.PoolSizeFor(doDai) > doDai,
                $"Bài {doDai} câu phải sinh kho lớn hơn {doDai}");
    }

    [Fact]
    public void KhoCauHoi_ChanTranBaMuoiCau_DeKhongThoiChiPhiGoiAi()
    {
        Assert.Equal(30, AdaptiveQuizEngine.PoolSizeFor(25));
        Assert.Equal(30, AdaptiveQuizEngine.PoolSizeFor(30));
    }

    [Fact]
    public void KhoCauHoi_DuMotNuaSoCau()
    {
        Assert.Equal(15, AdaptiveQuizEngine.PoolSizeFor(10));
        Assert.Equal(8,  AdaptiveQuizEngine.PoolSizeFor(5));
    }

    // ── Chọn câu tiếp theo ───────────────────────────────────────────────────

    private static Question Cau(int mucKho, int thuTu) => new()
    {
        Content         = $"Câu {thuTu} mức {mucKho}",
        OptionsJson     = "[\"A\",\"B\"]",
        CorrectAnswer   = "A",
        Topic           = "Mạng",
        OrderIndex      = thuTu,
        DifficultyLevel = mucKho
    };

    private static List<Question> KhoDayDu() => new()
    {
        Cau(1, 0), Cau(1, 1),
        Cau(2, 2), Cau(2, 3),
        Cau(3, 4), Cau(3, 5)
    };

    [Fact]
    public void ChonCau_LayDungMucKhoMongMuon()
    {
        var chon = AdaptiveQuizEngine.PickNext(KhoDayDu(), Array.Empty<Guid>(), AdaptiveQuizEngine.HardLevel);

        Assert.NotNull(chon);
        Assert.Equal(3, chon!.DifficultyLevel);
    }

    [Fact]
    public void ChonCau_KhongLayLaiCauDaTraLoi()
    {
        var kho = KhoDayDu();
        var daLam = kho.Where(q => q.DifficultyLevel == 2).Select(q => q.Id).ToList();

        var chon = AdaptiveQuizEngine.PickNext(kho, daLam, AdaptiveQuizEngine.MediumLevel);

        Assert.NotNull(chon);
        Assert.DoesNotContain(chon!.Id, daLam);
    }

    [Fact]
    public void ChonCau_HetCauDungMuc_ThiLayMucGANNHAT()
    {
        // Kho do AI sinh nên không bảo đảm đủ câu ở cả ba mức. Đòi khớp tuyệt đối thì hết câu
        // là bài dừng giữa chừng — một lỗi người dùng sẽ gặp thật.
        var kho = new List<Question> { Cau(1, 0), Cau(1, 1) };   // chỉ có mức Dễ

        var chon = AdaptiveQuizEngine.PickNext(kho, Array.Empty<Guid>(), AdaptiveQuizEngine.HardLevel);

        Assert.NotNull(chon);
        Assert.Equal(1, chon!.DifficultyLevel);
    }

    [Fact]
    public void ChonCau_HetSachCau_ThiTraNull()
    {
        var kho = KhoDayDu();
        var tatCa = kho.Select(q => q.Id).ToList();

        Assert.Null(AdaptiveQuizEngine.PickNext(kho, tatCa, AdaptiveQuizEngine.MediumLevel));
    }

    [Fact]
    public void ChonCau_KhoRong_ThiTraNull()
    {
        Assert.Null(AdaptiveQuizEngine.PickNext(new List<Question>(), Array.Empty<Guid>(), 2));
    }

    [Fact]
    public void ChonCau_TaiLapDuoc_HoaNhauThiUuTienOrderIndexNhoHon()
    {
        var kho = KhoDayDu();

        var lan1 = AdaptiveQuizEngine.PickNext(kho, Array.Empty<Guid>(), 2);
        var lan2 = AdaptiveQuizEngine.PickNext(kho, Array.Empty<Guid>(), 2);

        Assert.Equal(lan1!.Id, lan2!.Id);
        Assert.Equal(2, lan1.OrderIndex);   // câu mức 2 có OrderIndex nhỏ nhất
    }

    [Fact]
    public void ChonCau_LamHetMotLuotKhongBaoGioTrungLap()
    {
        var kho = KhoDayDu();
        var daLam = new List<Guid>();

        for (var i = 0; i < kho.Count; i++)
        {
            var chon = AdaptiveQuizEngine.PickNext(kho, daLam, 2);
            Assert.NotNull(chon);
            Assert.DoesNotContain(chon!.Id, daLam);
            daLam.Add(chon.Id);
        }

        Assert.Equal(kho.Count, daLam.Distinct().Count());
    }

    // ── Đọc mức khó do AI trả về ─────────────────────────────────────────────

    [Theory]
    [InlineData("de", 1)]
    [InlineData("dễ", 1)]
    [InlineData("easy", 1)]
    [InlineData("1", 1)]
    [InlineData("trung binh", 2)]
    [InlineData("medium", 2)]
    [InlineData("kho", 3)]
    [InlineData("khó", 3)]
    [InlineData("hard", 3)]
    [InlineData("3", 3)]
    [InlineData("  KHÓ  ", 3)]
    public void DocMucKho_ChapNhanCaTiengVietLanTiengAnh(string dauVao, int mongDoi)
    {
        Assert.Equal(mongDoi, AdaptiveQuizEngine.ParseDifficulty(dauVao));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("cực kỳ khoai")]
    [InlineData("42")]
    public void DocMucKho_KhongNhanRa_ThiVeTrungBinh_ChuKhongNemLoi(string? dauVao)
    {
        // Một câu bị xếp sai mức chỉ làm bài kém tinh một chút; ném lỗi thì hỏng cả quiz.
        Assert.Equal(AdaptiveQuizEngine.MediumLevel, AdaptiveQuizEngine.ParseDifficulty(dauVao));
    }

    // ── Nhãn hiển thị ────────────────────────────────────────────────────────

    [Fact]
    public void NhanVaBieuTuong_CoDuChoBaMuc()
    {
        for (var muc = 1; muc <= 3; muc++)
        {
            Assert.False(string.IsNullOrWhiteSpace(AdaptiveQuizEngine.LevelLabel(muc)));
            Assert.False(string.IsNullOrWhiteSpace(AdaptiveQuizEngine.LevelIcon(muc)));
        }

        Assert.Equal("Dễ", AdaptiveQuizEngine.LevelLabel(1));
        Assert.Equal("Khó", AdaptiveQuizEngine.LevelLabel(3));
    }

    [Fact]
    public void NhanVaBieuTuong_MucNgoaiPhamVi_VanCoGiaTri()
    {
        // Dữ liệu cũ trong DB có thể mang giá trị lạ — không được để view nổ.
        Assert.False(string.IsNullOrWhiteSpace(AdaptiveQuizEngine.LevelLabel(0)));
        Assert.False(string.IsNullOrWhiteSpace(AdaptiveQuizEngine.LevelLabel(99)));
    }
}
