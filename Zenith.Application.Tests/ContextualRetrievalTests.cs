using Xunit;
using Zenith.Application.Features.Chat;
using Zenith.Application.Features.Documents;

namespace Zenith.Application.Tests;

/// <summary>
/// 🆕 (2026-10-22, đợt 27) Test cho Contextual Retrieval (Features/Documents/ContextualRetrieval).
///
/// Phần gọi AI không test được ở đây; phần quyết định ĐÚNG/SAI thì có: lập lô, đọc kết quả xấu của mô
/// hình mà không gắn nhầm câu sang đoạn khác, làm sạch câu, và — quan trọng nhất — chứng minh bằng
/// BM25 thật rằng câu ngữ cảnh làm một đoạn "không nhắc tên" tìm được bằng đúng cái tên đó.
/// </summary>
public class ContextualRetrievalTests
{
    // ── Lập lô ───────────────────────────────────────────────────────────────────────────────

    [Fact]
    public void LapLo_ChiaLienTiepTheoKichThuocLo()
    {
        var lo = ContextualRetrieval.PlanBatches(20);

        Assert.Equal(3, lo.Count);
        Assert.Equal(Enumerable.Range(0, 8), lo[0]);
        Assert.Equal(Enumerable.Range(8, 8), lo[1]);
        Assert.Equal(Enumerable.Range(16, 4), lo[2]);
    }

    [Fact]
    public void LapLo_TaiLieuQuaDai_ChiLamToiTran()
    {
        var lo = ContextualRetrieval.PlanBatches(1000);

        Assert.Equal(ContextualRetrieval.MaxChunksToContextualize, lo.Sum(l => l.Count));
        Assert.Equal(ContextualRetrieval.MaxChunksToContextualize - 1, lo[^1][^1]);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-3)]
    public void LapLo_KhongCoDoan_ThiKhongCoLo(int soDoan)
    {
        Assert.Empty(ContextualRetrieval.PlanBatches(soDoan));
    }

    // ── Bản đồ tài liệu ──────────────────────────────────────────────────────────────────────

    [Fact]
    public void MucLuc_LayTuNhanTieuDe_BoTrung()
    {
        var doan = new[] { "[1. Mô hình OSI]\nnội dung", "[1. Mô hình OSI]\ntiếp", "[2. TCP/IP]\nkhác", "đoạn không nhãn" };

        Assert.Equal(new[] { "1. Mô hình OSI", "2. TCP/IP" }, ContextualRetrieval.ExtractOutline(doan));
    }

    [Theory]
    [InlineData("[2.1 OSI]\nNội dung", "2.1 OSI")]
    [InlineData("Nội dung không nhãn", null)]
    [InlineData("[]\nrỗng", null)]
    [InlineData("[không xuống dòng]", null)]
    public void NhanTieuDe_ChiNhanDungDang(string doan, string? mongDoi)
    {
        Assert.Equal(mongDoi, ContextualRetrieval.HeadingOf(doan));
    }

    [Fact]
    public void LoiNhac_MangSoThuTuThatCuaDoan_VaTenTaiLieu()
    {
        var loiNhac = ContextualRetrieval.BuildPrompt(
            "Mạng máy tính", "Bài này giới thiệu mô hình OSI.", new[] { "1. Mô hình OSI" },
            new[] { (12, "Nó gồm bảy tầng."), (13, "Tầng thấp nhất truyền bit.") });

        Assert.Contains("\"Mạng máy tính\"", loiNhac);
        Assert.Contains("<doan so=\"12\">", loiNhac);
        Assert.Contains("<doan so=\"13\">", loiNhac);
        Assert.Contains("- 1. Mô hình OSI", loiNhac);
    }

    // ── Đọc kết quả của mô hình ──────────────────────────────────────────────────────────────

    [Fact]
    public void DocKetQua_BocTrongKhoiCodeVaLoiDan_VanDocDuoc()
    {
        const string tra = "Đây là kết quả:\n```json\n[{\"so\": 8, \"ngu_canh\": \"Đoạn này thuộc phần mô hình OSI, nói về số tầng.\"}, "
                         + "{\"so\": \"9\", \"ngu_canh\": \"Đoạn này mô tả tầng vật lý của mô hình OSI.\"}]\n```";

        var kq = ContextualRetrieval.Parse(tra, new HashSet<int> { 8, 9 });

        Assert.Equal(2, kq.Count);
        Assert.Equal("Đoạn này thuộc phần mô hình OSI, nói về số tầng.", kq[8]);
        Assert.StartsWith("Đoạn này mô tả tầng vật lý", kq[9]);
    }

    [Fact]
    public void DocKetQua_SoDoanBia_HoacTrung_HoacThieuTruong_DeuBiBo()
    {
        // Mô hình bịa số 99 (không có trong lô), lặp số 8, và quên trường ngu_canh ở số 9. Gắn nhầm câu
        // sang đoạn khác còn tệ hơn không có câu: đoạn đó sẽ được tìm thấy cho câu hỏi về chủ đề khác.
        const string tra = "[{\"so\": 99, \"ngu_canh\": \"Câu cho một đoạn không tồn tại trong lô.\"},"
                         + "{\"so\": 8, \"ngu_canh\": \"Câu thứ nhất hợp lệ về mô hình OSI.\"},"
                         + "{\"so\": 8, \"ngu_canh\": \"Câu thứ hai bị bỏ qua vì trùng số.\"},"
                         + "{\"so\": 9}]";

        var kq = ContextualRetrieval.Parse(tra, new HashSet<int> { 8, 9 });

        Assert.Single(kq);
        Assert.Equal("Câu thứ nhất hợp lệ về mô hình OSI.", kq[8]);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("Xin lỗi, tôi không thể làm việc này.")]
    [InlineData("[{\"so\": 8, \"ngu_canh\": ")]
    public void DocKetQua_Rac_ThiRongChuKhongNem(string? tra)
    {
        Assert.Empty(ContextualRetrieval.Parse(tra, new HashSet<int> { 8 }));
    }

    // ── Làm sạch câu ─────────────────────────────────────────────────────────────────────────

    [Fact]
    public void LamSach_GopThanhMotDong_BoNhayBaoNgoai()
    {
        Assert.Equal("Đoạn này thuộc phần OSI.", ContextualRetrieval.Sanitize("  \"Đoạn này\n thuộc   phần OSI.\"  "));
    }

    [Theory]
    [InlineData("N/A")]
    [InlineData("   ")]
    [InlineData(null)]
    public void LamSach_QuaNgan_ThiCoiNhuKhongCo(string? cau)
    {
        Assert.Null(ContextualRetrieval.Sanitize(cau));
    }

    [Fact]
    public void LamSach_QuaDai_CatTheoRanhGioiTu()
    {
        var dai = string.Concat(Enumerable.Repeat("từ ", 140));   // 420 ký tự

        var sach = ContextualRetrieval.Sanitize(dai)!;

        Assert.True(sach.Length <= ContextualRetrieval.MaxContextChars + 1, $"dài {sach.Length}");
        Assert.EndsWith("từ…", sach);
    }

    // ── Ghép ─────────────────────────────────────────────────────────────────────────────────

    [Fact]
    public void Ghep_KhongCoCauAi_VanCoTenTaiLieu()
    {
        Assert.Equal("Trích từ «Mạng máy tính».", ContextualRetrieval.Compose("Mạng máy tính", null));
        Assert.Equal("Trích từ tài liệu. Đoạn này nói về mô hình OSI.",
            ContextualRetrieval.Compose("  ", "Đoạn này nói về mô hình OSI."));
    }

    [Fact]
    public void VanBanChiMuc_DoanCuChuaCoNguCanh_GiuNguyen()
    {
        Assert.Equal("abc", ContextualRetrieval.ForIndex(null, "abc"));
        Assert.Equal("abc", ContextualRetrieval.ForIndex("  ", "abc"));
        Assert.Equal("Ngữ cảnh.\nabc", ContextualRetrieval.ForIndex("Ngữ cảnh.", "abc"));
    }

    // ── Hiệu quả thật trên BM25 ──────────────────────────────────────────────────────────────

    [Fact]
    public void Bm25CoNguCanh_TimDuocDoanChiNhacBangDaiTu()
    {
        var docId = Guid.NewGuid();
        var doan = new[]
        {
            ("Nó gồm bảy tầng, tầng thấp nhất lo việc truyền bit qua dây dẫn.",
             ContextualRetrieval.Compose("Mạng máy tính", "Đoạn này thuộc phần mô hình OSI, nói về số tầng của mô hình.")),
            ("Giao thức TCP bảo đảm truyền tin cậy giữa hai máy.", ContextualRetrieval.Compose("Mạng máy tính", null)),
            ("Địa chỉ IPv4 gồm 32 bit chia thành bốn nhóm.", ContextualRetrieval.Compose("Mạng máy tính", null)),
        };

        List<Bm25Ranker.Passage> Kho(bool coNguCanh) => doan
            .Select((d, i) => new Bm25Ranker.Passage(
                "k" + i, coNguCanh ? ContextualRetrieval.ForIndex(d.Item2, d.Item1) : d.Item1, docId, i))
            .ToList();

        var tuKhoa = new[] { "osi" };

        Assert.Empty(Bm25Ranker.Rank(Kho(false), tuKhoa));          // đoạn trơ trọi: trượt hẳn
        var ketQuaCoNguCanh = Bm25Ranker.Rank(Kho(true), tuKhoa);
        Assert.Equal("k0", ketQuaCoNguCanh.First().Passage.Key);     // có ngữ cảnh: đứng đầu
    }
}
