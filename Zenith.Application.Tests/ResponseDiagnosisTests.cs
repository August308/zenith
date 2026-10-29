using Xunit;
using Zenith.Application.Features.Analysis;

namespace Zenith.Application.Tests;

/// <summary>
/// 🆕 (2026-09-18, đợt 15) Kiểm bộ chẩn đoán "sai vì sao".
///
/// Bốn tình huống dưới đây trong bản cũ trông y hệt nhau — cùng là một câu sai — nhưng cần
/// bốn cách khắc phục khác hẳn nhau.
/// </summary>
public class ResponseDiagnosisTests
{
    private static ResponseDiagnosis.Item Cau(bool dung, double? giay, double doKho = 0, bool daTraLoi = true)
        => new(dung, daTraLoi, giay, doKho);

    private static List<ResponseDiagnosis.Item> Nen(int soCau = 6, double giay = 30)
        => Enumerable.Range(0, soCau).Select(_ => Cau(true, giay)).ToList();

    [Fact]
    public void HetGio_CauBoTrong_LaChuaLamToi_ChuKhongPhaiKhongBiet()
    {
        var items = Nen(5, 20).Concat(new[] { Cau(false, null, daTraLoi: false),
                                              Cau(false, null, daTraLoi: false),
                                              Cau(false, null, daTraLoi: false) }).ToList();

        var kq = ResponseDiagnosis.Classify(items, ranOutOfTime: true);
        var tong = ResponseDiagnosis.Summarize(kq);

        Assert.Equal(3, tong.NotReached);
        Assert.Equal(0, tong.RealGaps);      // KHÔNG được tính là lỗ hổng kiến thức
    }

    [Fact]
    public void KhongHetGio_CauBoTrong_VanLaSai()
    {
        var items = Nen(5, 20).Concat(new[] { Cau(false, null, daTraLoi: false) }).ToList();
        var tong = ResponseDiagnosis.Summarize(ResponseDiagnosis.Classify(items, ranOutOfTime: false));
        Assert.Equal(0, tong.NotReached);
    }

    [Fact]
    public void SaiSauKhiBamRatNhanh_LaAU()
    {
        var items = Nen().Append(Cau(false, 1.0)).ToList();
        var kq = ResponseDiagnosis.Classify(items, false);
        Assert.Equal(ResponseDiagnosis.Kind.Careless, kq[^1]);
    }

    [Fact]
    public void SaiSauKhiVatLonLau_LaLOHONGKIENTHUC()
    {
        var items = Nen(6, 20).Append(Cau(false, 200)).ToList();
        var kq = ResponseDiagnosis.Classify(items, false);
        Assert.Equal(ResponseDiagnosis.Kind.KnowledgeGap, kq[^1]);
    }

    [Fact]
    public void DungRatNhanhTrenCauKHO_LaCoTheDoanTrung()
    {
        var items = Nen().Append(Cau(true, 1.0, doKho: 1.2)).ToList();
        var kq = ResponseDiagnosis.Classify(items, false);
        Assert.Equal(ResponseDiagnosis.Kind.LikelyGuessedRight, kq[^1]);
    }

    [Fact]
    public void DungRatNhanhTrenCauDE_LaBinhThuong()
    {
        // Người giỏi làm nhanh câu dễ là chuyện thường — không được gán nhãn nghi ngờ.
        var items = Nen().Append(Cau(true, 1.0, doKho: -1.2)).ToList();
        var kq = ResponseDiagnosis.Classify(items, false);
        Assert.Equal(ResponseDiagnosis.Kind.Correct, kq[^1]);
    }

    [Fact]
    public void KhongCoSoLieuThoiGian_ThiKhongKetLuanGiThem()
    {
        // Mọi lượt làm bài TRƯỚC đợt này đều rơi vào đây: phải im lặng, không được đoán.
        var items = Enumerable.Range(0, 3).Select(_ => Cau(false, null)).ToList();
        var kq = ResponseDiagnosis.Classify(items, false);
        Assert.All(kq, k => Assert.Equal(ResponseDiagnosis.Kind.Wrong, k));
    }

    [Fact]
    public void MoiCauTonThoiGianYHetNhau_ThiKhongKetLuanGi()
    {
        // Độ lệch chuẩn bằng 0 ⇒ z vô định. Phải coi như không có số liệu.
        var items = Enumerable.Range(0, 6).Select(_ => Cau(false, 10)).ToList();
        var kq = ResponseDiagnosis.Classify(items, false);
        Assert.All(kq, k => Assert.Equal(ResponseDiagnosis.Kind.Wrong, k));
    }

    [Fact]
    public void ChuaDuMauNhungNhanhVoLy_VanLaAU()
    {
        var items = new List<ResponseDiagnosis.Item> { Cau(true, 30), Cau(false, 0.5) };
        var kq = ResponseDiagnosis.Classify(items, false);
        Assert.Equal(ResponseDiagnosis.Kind.Careless, kq[^1]);
    }

    [Fact]
    public void DanhSachRong_KhongNem()
    {
        Assert.Empty(ResponseDiagnosis.Classify(null, false));
        Assert.Empty(ResponseDiagnosis.Classify(new List<ResponseDiagnosis.Item>(), true));
        Assert.Equal(0, ResponseDiagnosis.Summarize(null).Total);
    }

    [Fact]
    public void NhanXet_UuTienNoiVeHetGioTruoc()
    {
        var t = new ResponseDiagnosis.Tally(Correct: 5, LikelyGuessedRight: 0,
            KnowledgeGap: 3, Careless: 3, NotReached: 3, Wrong: 0);
        Assert.Contains("hết giờ", ResponseDiagnosis.Verdict(t));
    }

    [Fact]
    public void NhanXet_PhanBietAuVoiKhongBiet()
    {
        var au = new ResponseDiagnosis.Tally(5, 0, 0, 3, 0, 0);
        var hong = new ResponseDiagnosis.Tally(5, 0, 3, 0, 0, 0);
        Assert.Contains("ẩu", ResponseDiagnosis.Verdict(au));
        Assert.Contains("lỗ hổng", ResponseDiagnosis.Verdict(hong));
    }

    [Fact]
    public void NhanXet_ImLangKhiKhongCoGiDangNoi()
    {
        Assert.Equal("", ResponseDiagnosis.Verdict(new ResponseDiagnosis.Tally(10, 0, 0, 0, 0, 0)));
        Assert.Equal("", ResponseDiagnosis.Verdict(new ResponseDiagnosis.Tally(0, 0, 0, 0, 0, 0)));
    }
}
