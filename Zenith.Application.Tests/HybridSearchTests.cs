using Xunit;
using Zenith.Application.Features.Chat;

namespace Zenith.Application.Tests;

/// <summary>
/// 🆕 (2026-09-01) Test cho tìm kiếm LAI của RAG: tách từ tiếng Việt, BM25, và trộn RRF.
///
/// Ba lớp này là lý do câu hỏi kiểu "RFC 793 nói gì?" từ nay tìm được đúng đoạn — điều mà
/// tìm kiếm bằng embedding một mình làm rất tệ, vì vector nén ngữ nghĩa nên "RFC 793" và
/// "RFC 791" gần như trùng nhau.
/// </summary>
public class VietnameseTextTests
{
    [Fact]
    public void TachTu_GiuNguyenDauTiengViet()
    {
        // Bỏ dấu sẽ làm "má" = "mà" = "ma" và gây khớp nhầm hàng loạt.
        var tokens = VietnameseText.Tokenize("Máy tính");
        Assert.Equal(new[] { "máy", "tính" }, tokens);
    }

    [Fact]
    public void TachTu_GiuNguyenMaDinhDanhKyThuat()
    {
        // Đây chính là loại từ khoá mà nhánh tìm theo từ khoá sinh ra để bắt.
        var tokens = VietnameseText.Tokenize("TCP_NODELAY và lỗi CS1503!");

        Assert.Contains("tcp_nodelay", tokens);
        Assert.Contains("cs1503", tokens);
    }

    [Fact]
    public void TachTu_BoDauCau()
    {
        var tokens = VietnameseText.Tokenize("TCP, UDP; IP.");
        Assert.Equal(new[] { "tcp", "udp", "ip" }, tokens);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("!!! ???")]
    public void TachTu_ChuoiRongHoacToanDauCau_TraDanhSachRong(string? input)
    {
        Assert.Empty(VietnameseText.Tokenize(input));
    }

    [Fact]
    public void TuKhoa_LoaiBoTuDung()
    {
        // "là", "của", "gì" xuất hiện ở gần như mọi đoạn nên không giúp phân biệt gì.
        var keywords = VietnameseText.ExtractKeywords("TCP là gì của giao thức");

        Assert.Contains("tcp", keywords);
        Assert.DoesNotContain("là", keywords);
        Assert.DoesNotContain("của", keywords);
        Assert.DoesNotContain("gì", keywords);
    }

    [Fact]
    public void TuKhoa_KhongLapLai()
    {
        var keywords = VietnameseText.ExtractKeywords("TCP TCP TCP giao thức TCP");
        // Dùng overload có sẵn bộ lọc (thay cho .Where rồi Assert.Single) — xUnit khuyến nghị
        // vì khi test đỏ, thông báo lỗi nêu rõ đã tìm thấy mấy phần tử khớp thay vì chỉ báo
        // "chuỗi không có đúng 1 phần tử". Cảnh báo xUnit2031.
        Assert.Single(keywords, k => k == "tcp");
    }

    [Fact]
    public void TuKhoa_GiuChuSoDonLe_NhungBoChuCaiDonLe()
    {
        // "5" trong "chương 5" là thông tin thật; "à" thì không.
        var keywords = VietnameseText.ExtractKeywords("chương 5 à");

        Assert.Contains("5", keywords);
        Assert.DoesNotContain("à", keywords);
    }

    [Fact]
    public void TuKhoa_ChanTranSoLuong()
    {
        var dai = string.Join(" ", Enumerable.Range(1, 50).Select(i => "thuatngu" + i));
        Assert.True(VietnameseText.ExtractKeywords(dai).Count <= 12);
    }

    [Fact]
    public void TuKhoa_ChuoiToanTuDung_TraDanhSachRong()
    {
        // Nếu người dùng chỉ gõ toàn từ dừng thì nhánh từ khoá phải im lặng rút lui, chứ không
        // được đi tìm với danh sách rỗng và trả về đoạn ngẫu nhiên.
        Assert.Empty(VietnameseText.ExtractKeywords("là của và các những"));
    }
}

public class Bm25RankerTests
{
    /// <summary>Kho mẫu: 4 đoạn, mô phỏng một tài liệu mạng máy tính.</summary>
    private static readonly List<Bm25Ranker.Passage> Kho = new()
    {
        Doan(0, "Giao thức TCP đảm bảo truyền dữ liệu tin cậy. TCP chia dữ liệu thành các gói tin."),
        Doan(1, "Giao thức UDP không đảm bảo tin cậy nhưng nhanh hơn TCP."),
        Doan(2, "RFC 793 định nghĩa giao thức TCP một cách chính thức."),
        Doan(3, "Mô hình OSI có bảy tầng. Tầng vật lý là tầng thấp nhất.")
    };

    private static Bm25Ranker.Passage Doan(int index, string noiDung)
        => new(Key: $"doc:{index}", Content: noiDung, DocumentId: Guid.Empty, ChunkIndex: index);

    [Fact]
    public void MaDinhDanhHiem_DayDungDoanLenDauBang()
    {
        // ĐÂY LÀ LÝ DO TỒN TẠI CỦA NHÁNH TỪ KHOÁ. Vector của "RFC 793" gần như trùng vector
        // của "RFC 791" nên tìm theo ngữ nghĩa dễ trả nhầm; BM25 khớp chuỗi chính xác.
        var keywords = VietnameseText.ExtractKeywords("RFC 793 nói gì?");
        var ketQua = Bm25Ranker.Rank(Kho, keywords);

        Assert.NotEmpty(ketQua);
        Assert.Equal(2, ketQua[0].Passage.ChunkIndex);
    }

    [Fact]
    public void TuHiem_CoTrongSoCaoHonTuPhoBien()
    {
        // "OSI" chỉ có ở 1/4 đoạn nên IDF cao; "giao thức" có ở 3/4 đoạn nên IDF thấp.
        var hiem   = Bm25Ranker.Rank(Kho, new List<string> { "osi" });
        var phoBien = Bm25Ranker.Rank(Kho, new List<string> { "thức" });

        Assert.True(hiem[0].Score > phoBien[0].Score,
            $"Từ hiếm phải ăn điểm cao hơn từ phổ biến ({hiem[0].Score:F3} vs {phoBien[0].Score:F3})");
    }

    [Fact]
    public void ChiTraVeDoanCoITNHATMotTuKhoa()
    {
        var ketQua = Bm25Ranker.Rank(Kho, new List<string> { "osi" });

        Assert.Single(ketQua);
        Assert.Equal(3, ketQua[0].Passage.ChunkIndex);
    }

    [Fact]
    public void KhongTuKhoaNaoKhop_TraDanhSachRong()
    {
        // Rỗng phải nghĩa là "không tìm thấy", không phải "trả bừa đoạn đầu tiên".
        Assert.Empty(Bm25Ranker.Rank(Kho, new List<string> { "blockchain", "kubernetes" }));
    }

    [Fact]
    public void KhoRong_KhongNemLoi()
    {
        Assert.Empty(Bm25Ranker.Rank(new List<Bm25Ranker.Passage>(), new List<string> { "tcp" }));
    }

    [Fact]
    public void KhongCoTuKhoa_KhongNemLoi()
    {
        Assert.Empty(Bm25Ranker.Rank(Kho, new List<string>()));
    }

    [Fact]
    public void SapXepGiamDanTheoDiem()
    {
        var ketQua = Bm25Ranker.Rank(Kho, VietnameseText.ExtractKeywords("TCP giao thức"));

        for (var i = 0; i < ketQua.Count - 1; i++)
            Assert.True(ketQua[i].Score >= ketQua[i + 1].Score, "Kết quả phải sắp giảm dần theo điểm");
    }

    [Fact]
    public void GioiHanSoLuongTraVe()
    {
        var ketQua = Bm25Ranker.Rank(Kho, new List<string> { "giao", "thức", "tin" }, topN: 2);
        // 🔧 (2026-09-04) Equal chứ không phải <=: assert cũ vẫn xanh khi hàm trả 0 kết quả,
        // tức là nó không phân biệt được "giới hạn đúng" với "hỏng hoàn toàn".
        Assert.Equal(2, ketQua.Count);
    }

    [Fact]
    public void KetQuaTaiLapDuoc_GoiHaiLanRaHaiKetQuaGiongHet()
    {
        // Hoà điểm được phá bằng ChunkIndex chứ không phải thứ tự ngẫu nhiên của Dictionary —
        // nếu không, cùng một câu hỏi có thể ra hai câu trả lời khác nhau và không ai gỡ nổi.
        var keywords = VietnameseText.ExtractKeywords("giao thức tin cậy");
        var lan1 = Bm25Ranker.Rank(Kho, keywords).Select(r => r.Passage.ChunkIndex).ToList();
        var lan2 = Bm25Ranker.Rank(Kho, keywords).Select(r => r.Passage.ChunkIndex).ToList();

        Assert.Equal(lan1, lan2);
    }

    [Fact]
    public void ChuanHoaTheoDoDai_DoanDaiKhongTuDongThang()
    {
        // Không chuẩn hoá theo độ dài (b = 0.75) thì đoạn dài luôn thắng chỉ vì chứa nhiều từ hơn.
        var kho = new List<Bm25Ranker.Passage>
        {
            Doan(0, "TCP là giao thức tin cậy."),
            Doan(1, "TCP là giao thức tin cậy. " + string.Join(" ", Enumerable.Repeat("nội dung không liên quan", 80)))
        };

        var ketQua = Bm25Ranker.Rank(kho, new List<string> { "tcp" });

        Assert.Equal(0, ketQua[0].Passage.ChunkIndex);
    }
}

public class HybridSearchFusionTests
{
    private static HybridSearch.FusedChunk Chunk(int index, double vectorScore = 0)
        => new(
            Key: "doc:" + index,
            Content: "nội dung " + index,
            DocumentId: Guid.Empty,
            ChunkIndex: index,
            FusedScore: 0,
            VectorRank: 0,
            KeywordRank: 0,
            VectorScore: vectorScore);

    [Fact]
    public void DongGopRrf_GiamDanTheoHang()
    {
        Assert.Equal(1.0 / 61, HybridSearch.RrfContribution(1), precision: 10);
        Assert.Equal(1.0 / 62, HybridSearch.RrfContribution(2), precision: 10);
        Assert.True(HybridSearch.RrfContribution(1) > HybridSearch.RrfContribution(10));
    }

    [Fact]
    public void KhongXuatHienTrongNhanh_ThiKhongDongGopGiCa()
    {
        Assert.Equal(0, HybridSearch.RrfContribution(0));
    }

    [Fact]
    public void DoanDuocCaHaiNhanhTimThay_VuotLenTren()
    {
        // Đây là toàn bộ giá trị của việc trộn: đồng thuận giữa hai cách tìm khác hẳn nhau là
        // tín hiệu mạnh hơn nhiều so với đứng đầu ở một nhánh duy nhất.
        // Đoạn 5 đứng hạng 3 ở CẢ HAI nhánh: 2/(60+3) = 0.0317
        // Đoạn 1 đứng hạng 1 ở nhánh vector nhưng vắng ở nhánh kia: 1/61 = 0.0164
        var vector  = new[] { Chunk(1), Chunk(2), Chunk(5) };
        var keyword = new[] { Chunk(7), Chunk(8), Chunk(5) };

        var tron = HybridSearch.Fuse(vector, keyword);

        Assert.Equal(5, tron[0].ChunkIndex);
    }

    [Fact]
    public void GhiLaiHangCuaTungNhanh_DeChanDoanDuoc()
    {
        var vector  = new[] { Chunk(1), Chunk(5) };
        var keyword = new[] { Chunk(5) };

        var tron = HybridSearch.Fuse(vector, keyword);
        var doan5 = tron.First(c => c.ChunkIndex == 5);
        var doan1 = tron.First(c => c.ChunkIndex == 1);

        Assert.Equal(2, doan5.VectorRank);
        Assert.Equal(1, doan5.KeywordRank);
        Assert.Equal(1, doan1.VectorRank);
        Assert.Equal(0, doan1.KeywordRank);   // 0 = không xuất hiện ở nhánh từ khoá
    }

    [Fact]
    public void GiuLaiDiemCosineGoc_DeLocNguongKhiKhongCoRerank()
    {
        var vector = new[] { Chunk(1, vectorScore: 0.42) };
        var tron = HybridSearch.Fuse(vector, Array.Empty<HybridSearch.FusedChunk>());

        Assert.Equal(0.42, tron[0].VectorScore);
    }

    [Fact]
    public void KhongTraDoanTrungNhau()
    {
        var vector  = new[] { Chunk(1), Chunk(2) };
        var keyword = new[] { Chunk(1), Chunk(2) };

        var tron = HybridSearch.Fuse(vector, keyword);

        Assert.Equal(2, tron.Count);
        Assert.Equal(tron.Count, tron.Select(c => c.Key).Distinct().Count());
    }

    [Fact]
    public void MotNhanhRong_VanTraVeKetQuaCuaNhanhKia()
    {
        // Trường hợp thật: Cohere hết hạn mức ⇒ nhánh ngữ nghĩa rỗng. Chat vẫn phải trả lời được.
        var chiCoTuKhoa = HybridSearch.Fuse(
            Array.Empty<HybridSearch.FusedChunk>(), new[] { Chunk(3), Chunk(4) });

        Assert.Equal(2, chiCoTuKhoa.Count);
        Assert.Equal(3, chiCoTuKhoa[0].ChunkIndex);
    }

    [Fact]
    public void CaHaiNhanhRong_TraDanhSachRong()
    {
        Assert.Empty(HybridSearch.Fuse(
            Array.Empty<HybridSearch.FusedChunk>(), Array.Empty<HybridSearch.FusedChunk>()));
    }

    [Fact]
    public void GioiHanSoLuongTraVe()
    {
        var nhieu = Enumerable.Range(1, 30).Select(i => Chunk(i)).ToList();
        Assert.Equal(5, HybridSearch.Fuse(nhieu, Array.Empty<HybridSearch.FusedChunk>(), topN: 5).Count);
    }

    [Fact]
    public void KhoaGhep_GomDungDoanGiuaHaiNhanh()
    {
        var docId = Guid.NewGuid();
        Assert.Equal(HybridSearch.BuildKey(docId, 7), HybridSearch.BuildKey(docId, 7));
        Assert.NotEqual(HybridSearch.BuildKey(docId, 7), HybridSearch.BuildKey(docId, 8));
    }

    [Fact]
    public void KetQuaTaiLapDuoc()
    {
        var vector  = new[] { Chunk(9), Chunk(3) };
        var keyword = new[] { Chunk(3), Chunk(9) };

        var lan1 = HybridSearch.Fuse(vector, keyword).Select(c => c.ChunkIndex).ToList();
        var lan2 = HybridSearch.Fuse(vector, keyword).Select(c => c.ChunkIndex).ToList();

        Assert.Equal(lan1, lan2);
    }
}
