using Xunit;
using Zenith.Application.Features.Chat;
using Zenith.Application.Features.Documents;

namespace Zenith.Application.Tests;

/// <summary>
/// 🆕 (2026-10-21, đợt 26) Test EvidenceFinder — tô sáng đúng câu mà câu trả lời dựa vào.
/// Kiểm cả hai phía: câu đúng PHẢI được chọn, câu chỉ trùng vài từ chung chung KHÔNG được chọn.
/// </summary>
public class EvidenceFinderTests
{
    private const string Doan =
        "Giao thức TCP sử dụng cơ chế bắt tay ba bước để thiết lập kết nối. " +
        "UDP không đảm bảo thứ tự gói tin và không có kết nối. " +
        "Tầng giao vận nằm giữa tầng mạng và tầng ứng dụng.";

    [Fact]
    public void TachCau_GiuNguyenSoThapPhan()
    {
        var cau = EvidenceFinder.SplitSentences("Giá trị pi xấp xỉ 3.14 trong bài này. Câu thứ hai!");
        Assert.Equal(2, cau.Count);
        Assert.Contains("3.14", cau[0]);
    }

    [Fact]
    public void TachCau_DauBaChamLaMotDauKetCau()
    {
        var cau = EvidenceFinder.SplitSentences("Đang chờ... rồi tiếp tục làm việc.");
        Assert.Equal(2, cau.Count);
        Assert.Equal("Đang chờ...", cau[0]);
    }

    [Fact]
    public void TachCau_MoiCauLaChuoiConNguyenVan()
    {
        // Trình duyệt tìm câu bằng indexOf — câu trả về phải có mặt nguyên văn trong đoạn văn.
        foreach (var c in EvidenceFinder.SplitSentences(Doan))
            Assert.Contains(c, Doan);
    }

    [Fact]
    public void ChonDungCauBatTayBaBuoc()
    {
        var kq = EvidenceFinder.Find("TCP thiết lập kết nối bằng bắt tay ba bước.", Doan);

        var bangChung = Assert.Single(kq.Evidence);
        Assert.StartsWith("Giao thức TCP", bangChung.Sentence);
        Assert.Equal(0, bangChung.Paragraph);
    }

    [Fact]
    public void KhongChonCauChiTrungHaiTuChungChung()
    {
        // Câu UDP chỉ trùng "kết nối" với câu trả lời — trùng ít so với độ dài câu, không phải bằng chứng.
        var kq = EvidenceFinder.Find("TCP thiết lập kết nối bằng bắt tay ba bước.", Doan);
        Assert.DoesNotContain(kq.Evidence, e => e.Sentence.StartsWith("UDP"));
    }

    [Fact]
    public void CauTraLoiKhongLienQuan_KhongToSangGi()
        => Assert.Empty(EvidenceFinder.Find("Quang hợp diễn ra ở lục lạp của tế bào thực vật.", Doan).Evidence);

    [Fact]
    public void TraVeDoanVanGiongTrinhDoc()
    {
        // Phải tách đoạn văn y hệt trình đọc, nếu không chỉ số đoạn văn trả về sẽ lệch với thẻ <p> trên trang.
        const string nhieuDoan = "Đoạn một nói về TCP.\n\nĐoạn hai nói về UDP.";
        Assert.Equal(TextCleanup.SplitParagraphs(nhieuDoan), EvidenceFinder.Find("TCP", nhieuDoan).Paragraphs);
    }

    [Fact]
    public void KhongVuotQuaSoCauToiDa()
    {
        var dai = string.Join(" ", Enumerable.Range(1, 8).Select(i => $"Giao thức TCP bắt tay ba bước thiết lập kết nối lần {i}."));
        var kq = EvidenceFinder.Find("TCP bắt tay ba bước thiết lập kết nối.", dai);
        Assert.True(kq.Evidence.Count <= EvidenceFinder.MaxEvidence);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public void DauVaoRong_KhongNem(string? traLoi)
        => Assert.Empty(EvidenceFinder.Find(traLoi, Doan).Evidence);
}
