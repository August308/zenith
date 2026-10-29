using Xunit;
using Zenith.Application.Features.Documents;

namespace Zenith.Application.Tests;

/// <summary>
/// 🆕 (2026-09-01, đợt 2) Test cho CHUNKING THEO NGỮ NGHĨA.
///
/// Lỗi được sửa: bản cũ đếm đủ 500 từ rồi cắt bất kể chỗ cắt rơi vào đâu, nên một định nghĩa
/// có thể bị chặt đôi giữa hai đoạn và KHÔNG đoạn nào còn chứa đủ câu trả lời — nhưng cả hai
/// vẫn đạt điểm tương đồng khá cao nên vẫn được lấy lên. Hệ thống trả lời sai một cách rất tự
/// tin, không có thông báo lỗi nào.
///
/// Chunking đứng ĐẦU chuỗi RAG nên mọi bước sau (embed, tìm, xếp hạng, trả lời) đều kế thừa
/// chất lượng của nó — đó là lý do phần này được test kỹ hơn hẳn các phần khác.
/// </summary>
public class SemanticChunkerTests
{
    // ── Nhận diện tiêu đề ────────────────────────────────────────────────────

    [Theory]
    [InlineData("## Mô hình OSI")]
    [InlineData("2.1 Mô hình OSI")]
    [InlineData("3. Kết luận")]
    [InlineData("Chương 2 — Tầng mạng")]
    [InlineData("Bài 5: Định tuyến")]
    [InlineData("GIAO THỨC TCP")]
    public void NhanDienDungDongTieuDe(string dong)
    {
        Assert.True(SemanticChunker.IsHeadingLine(dong), $"\"{dong}\" phải được coi là tiêu đề");
    }

    [Theory]
    [InlineData("Giao thức TCP là giao thức hướng kết nối.")]
    [InlineData("Mô hình này gồm bảy tầng khác nhau, mỗi tầng có một nhiệm vụ riêng biệt và giao tiếp với tầng kề nó.")]
    [InlineData("chúng ta sẽ tìm hiểu:")]
    [InlineData("")]
    [InlineData("   ")]
    public void KhongNhamCauVanThanhTieuDe(string dong)
    {
        Assert.False(SemanticChunker.IsHeadingLine(dong), $"\"{dong}\" KHÔNG phải tiêu đề");
    }

    // ── Tách câu ─────────────────────────────────────────────────────────────

    [Fact]
    public void TachCau_TheoDauChamHoiCham()
    {
        var cau = SemanticChunker.SplitIntoSentences("Giao thức TCP tin cậy. UDP thì không. Vậy dùng cái nào?");
        Assert.Equal(3, cau.Count);
    }

    [Fact]
    public void TachCau_SoThapPhanKHONGBiCatDoi()
    {
        // Split('.') ngây thơ sẽ biến "3.14" thành hai câu — đây là lỗi kinh điển.
        var cau = SemanticChunker.SplitIntoSentences("Số pi xấp xỉ 3.14 và e xấp xỉ 2.718 trong toán học.");
        Assert.Single(cau);
    }

    [Fact]
    public void TachCau_VietTatKHONGBiCatDoi()
    {
        var cau = SemanticChunker.SplitIntoSentences("Trường ở TP. Hồ Chí Minh rất lớn.");
        Assert.Single(cau);
    }

    [Fact]
    public void TachCau_TenVietTatMotChuCai_KhongBiCatDoi()
    {
        var cau = SemanticChunker.SplitIntoSentences("Máy Turing do A. Turing đề xuất năm 1936.");
        Assert.Single(cau);
    }

    [Fact]
    public void TachCau_KetThucDanhSachThiVANTach()
    {
        // "v.v." đúng là viết tắt, nhưng nó là từ KẾT THÚC DANH SÁCH và thường đứng cuối câu.
        // Coi nó là viết tắt thì hai câu bị dính làm một — xem chú thích trong SemanticChunker.
        var cau = SemanticChunker.SplitIntoSentences("Gồm router, switch, v.v. Đó là thiết bị mạng.");
        Assert.Equal(2, cau.Count);
    }

    [Fact]
    public void TachCau_KhongCoDauChamNao_TraVeNguyenDoan()
    {
        var cau = SemanticChunker.SplitIntoSentences("Một dòng không có dấu chấm");
        Assert.Single(cau);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void TachCau_DauVaoRong_TraDanhSachRong(string? text)
    {
        Assert.Empty(SemanticChunker.SplitIntoSentences(text));
    }

    // ── Chunk: hành vi cốt lõi ───────────────────────────────────────────────

    private const string TaiLieuMau = """
2.1 Mô hình OSI

Mô hình OSI gồm bảy tầng. Tầng thấp nhất là tầng vật lý. Tầng cao nhất là tầng ứng dụng.

2.2 Giao thức TCP

Giao thức TCP là giao thức hướng kết nối, bảo đảm dữ liệu đến đúng thứ tự và không bị mất. TCP dùng cơ chế bắt tay ba bước.
""";

    [Fact]
    public void Chunk_GanTieuDeGanNhatVaoDauMoiChunk()
    {
        // Đây là điểm cải thiện lớn nhất: một đoạn viết "Nó gồm bảy tầng" tự nó vô nghĩa với
        // máy tìm kiếm, nhưng có nhãn "[2.1 Mô hình OSI]" ở đầu thì vector mang đúng chủ đề.
        var chunks = SemanticChunker.Chunk(TaiLieuMau, chunkSizeTokens: 30, overlapTokens: 8);

        Assert.NotEmpty(chunks);
        Assert.All(chunks, c => Assert.StartsWith("[", c));
    }

    [Fact]
    public void Chunk_NoiDungCuaMucNAOThiMangNHANCuaMucDo()
    {
        // Lỗi đã gặp ở bản nháp: đoạn nói về mô hình OSI bị dán nhãn "2.2 Giao thức TCP", vì
        // chunk chưa đủ dài nên không được chốt lại trước khi tiêu đề mới ghi đè.
        var chunks = SemanticChunker.Chunk(TaiLieuMau, chunkSizeTokens: 30, overlapTokens: 8);

        var chunkOsi = chunks.First(c => c.Contains("bảy tầng"));
        Assert.Contains("2.1 Mô hình OSI", chunkOsi);
        Assert.DoesNotContain("2.2 Giao thức TCP", chunkOsi);

        var chunkTcp = chunks.First(c => c.Contains("bắt tay ba bước"));
        Assert.Contains("2.2 Giao thức TCP", chunkTcp);
    }

    [Fact]
    public void Chunk_KHONGCatGiuaCau()
    {
        // Lý do tồn tại của cả thuật toán này.
        var chunks = SemanticChunker.Chunk(TaiLieuMau, chunkSizeTokens: 30, overlapTokens: 8);

        foreach (var chunk in chunks)
        {
            var body = chunk.Contains('\n') ? chunk[(chunk.IndexOf('\n') + 1)..] : chunk;
            var last = body.TrimEnd();
            Assert.True(last.EndsWith('.') || last.EndsWith('?') || last.EndsWith('!') || last.EndsWith('…'),
                $"Chunk phải kết thúc ở hết câu, đang kết thúc bằng: \"{last[^Math.Min(30, last.Length)..]}\"");
        }
    }

    [Fact]
    public void Chunk_KhongVuotHanMucTokenNhieu()
    {
        var chunks = SemanticChunker.Chunk(TaiLieuMau, chunkSizeTokens: 30, overlapTokens: 8);

        // Cho phép dôi ra phần nhãn tiêu đề (vài token) — nhưng không được phình gấp rưỡi.
        Assert.All(chunks, c => Assert.True(SemanticChunker.CountTokens(c) <= 30 + 12,
            $"Chunk {SemanticChunker.CountTokens(c)} token, vượt xa hạn mức 30"));
    }

    [Fact]
    public void Chunk_HanMucNho_NguongMauVunPhaiCoGianTheo()
    {
        // Bản nháp dùng hằng số 40 cho "chunk vụn". Với hạn mức 30 thì MỌI chunk đều bị coi là
        // vụn, việc gộp diễn ra liên tục, và chunk cuối phình vượt hạn mức. Nay ngưỡng luôn
        // được kẹp xuống 1/3 hạn mức.
        Assert.Equal(10, SemanticChunker.MinTokensFor(30));
        Assert.Equal(40, SemanticChunker.MinTokensFor(500));
        Assert.True(SemanticChunker.MinTokensFor(3) >= 1);
    }

    [Fact]
    public void Chunk_CauDaiHonCaHanMuc_VanCatDuocVaKhongTreo()
    {
        // Bảng biểu hoặc danh sách dính liền không có dấu chấm — trường hợp DUY NHẤT còn phải
        // cắt cứng theo từ.
        var cauRatDai = string.Join(" ", Enumerable.Repeat("từ", 300)) + ".";

        var chunks = SemanticChunker.Chunk(cauRatDai, chunkSizeTokens: 50, overlapTokens: 10);

        Assert.True(chunks.Count > 1);
        Assert.All(chunks, c => Assert.True(SemanticChunker.CountTokens(c) <= 50,
            $"Cắt cứng vẫn phải tôn trọng hạn mức, đang có chunk {SemanticChunker.CountTokens(c)} token"));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   \n  \t ")]
    public void Chunk_VanBanRong_TraDanhSachRong(string? text)
    {
        Assert.Empty(SemanticChunker.Chunk(text));
    }

    [Fact]
    public void Chunk_VanBanNgan_ChoDungMotChunk()
    {
        Assert.Single(SemanticChunker.Chunk("Một câu ngắn."));
    }

    [Fact]
    public void Chunk_KHONGLamMatNoiDung()
    {
        // Kiểm tra quan trọng nhất: chia nhỏ mà rơi mất một đoạn thì phần kiến thức đó biến
        // khỏi hệ thống vĩnh viễn, và không có dấu hiệu nào để phát hiện.
        var doan = Enumerable.Range(1, 40)
            .Select(i => $"Đây là đoạn văn số {i} nói về một chủ đề kỹ thuật cụ thể trong tài liệu.")
            .ToList();
        var vanBan = string.Join("\n\n", doan);

        var chunks = SemanticChunker.Chunk(vanBan, chunkSizeTokens: 60, overlapTokens: 12);
        var gopLai = string.Join(" ", chunks);

        foreach (var d in doan)
            Assert.Contains($"đoạn văn số {d.Split(' ')[5]}", gopLai);
    }

    [Fact]
    public void Chunk_TaiLieuLon_KetThucBinhThuongVaKhongLapVoHan()
    {
        // Vòng lặp có chồng lấn rất dễ mắc lỗi lặp vô hạn khi phần mang theo bằng đúng cả chunk.
        var ngauNhien = new Random(7);
        var tuVung = new[] { "mạng", "giao", "thức", "tầng", "dữ", "liệu", "gói", "tin", "định", "tuyến" };
        var cau = Enumerable.Range(0, 60)
            .Select(_ => string.Join(" ", Enumerable.Range(0, ngauNhien.Next(5, 40))
                .Select(_ => tuVung[ngauNhien.Next(tuVung.Length)])) + ".")
            .ToList();

        var chunks = SemanticChunker.Chunk(string.Join("\n\n", cau), chunkSizeTokens: 100, overlapTokens: 20);

        Assert.InRange(chunks.Count, 2, 200);
    }

    [Fact]
    public void Chunk_ChongLanLaCAUTRONVEN()
    {
        // Phần chồng lấn được đưa nguyên si vào prompt cho mô hình đọc, nên nó phải đọc được —
        // bắt đầu bằng nửa câu cụt lủn (như bản cũ cắt theo từ) là mất nghĩa.
        var vanBan = string.Join(" ", Enumerable.Range(1, 12)
            .Select(i => $"Câu số {i} nói về một khái niệm mạng máy tính."));

        var chunks = SemanticChunker.Chunk(vanBan, chunkSizeTokens: 25, overlapTokens: 10);

        Assert.True(chunks.Count >= 2, "Cần ít nhất 2 chunk mới kiểm được phần chồng lấn");
        foreach (var chunk in chunks.Skip(1))
        {
            var body = chunk.Contains('\n') ? chunk[(chunk.IndexOf('\n') + 1)..] : chunk;
            Assert.StartsWith("Câu số", body.TrimStart());
        }
    }

    // ── Tách khối ────────────────────────────────────────────────────────────

    [Fact]
    public void TachKhoi_TieuDeDinhLienNoiDungVanTachDuoc()
    {
        // Trình rút chữ từ PDF thường KHÔNG chèn dòng trống sau tiêu đề, nên tiêu đề và đoạn
        // đầu tiên dính vào cùng một khối. Phải tách được, nếu không thì nhãn chủ đề mất hết.
        var blocks = SemanticChunker.SplitIntoBlocks("2.1 Mô hình OSI\nMô hình này gồm bảy tầng.");

        Assert.Equal(2, blocks.Count);
        Assert.True(blocks[0].IsHeading);
        Assert.False(blocks[1].IsHeading);
    }

    [Fact]
    public void DemToken_XapXiBangSoTu()
    {
        Assert.Equal(3, SemanticChunker.CountTokens("một hai ba"));
        Assert.Equal(0, SemanticChunker.CountTokens("   "));
        Assert.Equal(0, SemanticChunker.CountTokens(null));
    }
}
