using Xunit;
using Zenith.Application.Features.Documents;

namespace Zenith.Application.Tests;

/// <summary>
/// 🆕 (2026-10-25, đợt 29) GIỮ CẤU TRÚC từ lúc rút chữ tới lúc hiển thị: bảng, sơ đồ chữ, danh sách, đoạn văn.
/// Ca thật lấy từ tài liệu "test" August chụp ngày 25/10 (đặc tả EduRAG): bảng Thông tin/Chi tiết dính thành
/// "Thông tinChi tiếtSinh viên thực hiệnAugust", sơ đồ ba tầng vỡ nát, cả đoạn là một khối.
/// </summary>
public class ReaderStructureTests
{
    private static readonly string[] SoDo =
    {
        "┌──────────────────────────────┐",
        "│      PRESENTATION LAYER      │",
        "│  Browser (Tailwind + Chart)  │",
        "└──────────────┬───────────────┘",
        "               │ HTTP / WebSocket",
        "┌──────────────▼───────────────┐",
        "│      APPLICATION LAYER       │",
        "└──────────────────────────────┘",
    };

    // ── Nhận diện dòng ─────────────────────────────────────────────────────────────────────────────

    [Theory]
    [InlineData("┌──┐", true)]
    [InlineData("│ PRESENTATION LAYER │", true)]
    [InlineData("Upload → Chunk → Embed", false)]   // mũi tên trong văn xuôi KHÔNG phải sơ đồ
    [InlineData("Mô hình OSI gồm bảy tầng.", false)]
    public void DongSoDo(string dong, bool can) => Assert.Equal(can, SemanticChunker.IsDiagramLine(dong));

    [Theory]
    [InlineData("| Thông tin | Chi tiết |", true)]
    [InlineData("| a |", false)]                     // một ô thì không phải bảng
    [InlineData("a | b | c", false)]
    public void DongBang(string dong, bool can) => Assert.Equal(can, SemanticChunker.IsTableLine(dong));

    [Theory]
    [InlineData("- Một mục", true)]
    [InlineData("• Một mục", true)]
    [InlineData("1) Bước một", true)]
    [InlineData("1. Tổng quan hệ thống", true)]
    [InlineData("Đây là câu thường.", false)]
    public void DongDanhSach(string dong, bool can) => Assert.Equal(can, SemanticChunker.IsListItemLine(dong));

    // ── Rút chữ DOCX ───────────────────────────────────────────────────────────────────────────────

    [Fact]
    public void DocxBang_ThanhCacHangCoCot_KhongDinhChu()
    {
        var vanBan = TextCleanup.ComposeStructured(new[]
        {
            new TextCleanup.DocUnit("TÀI LIỆU ĐẶC TẢ HỆ THỐNG", false),
            new TextCleanup.DocUnit(string.Join("\n",
                TextCleanup.TableRow(new[] { "Thông tin", "Chi tiết" }),
                TextCleanup.TableRow(new[] { "Sinh viên thực hiện", "August" })), true),
        });
        Assert.Contains("| Thông tin | Chi tiết |\n| Sinh viên thực hiện | August |", vanBan);
        Assert.DoesNotContain("Thông tinChi tiết", vanBan);
    }

    [Fact]
    public void DocxSoDo_CacDongLienNhauGopMotKhoi_GiuKhoangTrang()
    {
        var donVi = SoDo.Select(d => new TextCleanup.DocUnit(TextCleanup.NormalizeDocLine(d), false)).ToList();
        var vanBan = TextCleanup.ComposeStructured(donVi);
        Assert.DoesNotContain("\n\n", vanBan);                               // MỘT khối
        Assert.Contains("│      PRESENTATION LAYER      │", vanBan);         // khoảng trắng còn nguyên
        Assert.Contains("               │ HTTP / WebSocket", vanBan);       // dòng nhãn giữa hai khung vẫn thuộc sơ đồ
    }

    [Fact]
    public void DocxTabVaNgatDong_KhongLamDinhChu()
    {
        Assert.Equal("1. Tổng quan hệ thống 3", TextCleanup.NormalizeDocLine("1. Tổng quan hệ thống\t3"));
        Assert.Equal("│\ta", TextCleanup.NormalizeDocLine("│\ta").Replace("    ", "\t"));   // dòng sơ đồ: tab → 4 dấu cách
    }

    [Fact]
    public void TableRow_DauGachDungTrongO_KhongVoCot()
        => Assert.Equal("| a/b | c |", TextCleanup.TableRow(new[] { "a|b", "c" }));

    // ── Chia đoạn (chunk) ──────────────────────────────────────────────────────────────────────────

    [Fact]
    public void Chunk_GiuRanhGioiDoan_BangVaSoDo()
    {
        var vanBan = string.Join("\n\n",
            "1.1 Giới thiệu",
            "EduRAG là nền tảng học tập. Nó kết hợp ba công nghệ.",
            "| Thành phần | Công nghệ |\n| Backend | ASP.NET Core 8 |",
            string.Join("\n", SoDo));
        var chunk = SemanticChunker.Chunk(vanBan, 500, 50).Single();

        Assert.StartsWith("[1.1 Giới thiệu]\n", chunk);
        Assert.Contains("ba công nghệ.\n\n| Thành phần | Công nghệ |\n| Backend | ASP.NET Core 8 |\n\n", chunk);
        Assert.Contains(string.Join("\n", SoDo.Skip(1).Take(3)), chunk);   // các dòng sơ đồ còn nguyên, không bị nối
    }

    [Fact]
    public void Chunk_DanhSach_MoiMucMotDong()
    {
        var chunk = SemanticChunker.Chunk("Gồm các bước:\n- Tải tệp lên\n- Chia đoạn\n- Nhúng vector", 500, 50).Single();
        Assert.Equal("Gồm các bước:\n- Tải tệp lên\n- Chia đoạn\n- Nhúng vector", chunk);
    }

    [Fact]
    public void Chunk_VanXuoiPdfNgatDongGiuaCau_VanNoiLai()
    {
        // PDF ngắt dòng theo bề rộng trang — các dòng đó phải nối bằng dấu cách như trước.
        var chunk = SemanticChunker.Chunk("Giao thức TCP là giao thức\nhướng kết nối.", 500, 50).Single();
        Assert.Equal("Giao thức TCP là giao thức hướng kết nối.", chunk);
    }

    [Fact]
    public void Chunk_BangDaiBiCat_ChepLaiHangTieuDe()
    {
        var hang = new[] { "| Cột A | Cột B |" }.Concat(Enumerable.Range(1, 30).Select(i => $"| dòng {i} có vài từ | giá trị {i} |")).ToList();
        var chunks = SemanticChunker.Chunk(string.Join("\n", hang), chunkSizeTokens: 60, overlapTokens: 10);
        Assert.True(chunks.Count > 1);
        Assert.All(chunks, c => Assert.StartsWith("| Cột A | Cột B |", c));
        // Không mất hàng nào.
        var gop = string.Join("\n", chunks);
        for (var i = 1; i <= 30; i++) Assert.Contains($"| dòng {i} có vài từ | giá trị {i} |", gop);
    }

    [Fact]
    public void Chunk_ChongLan_KhongMangSoDoSangChunkSau()
    {
        var vanBan = string.Join("\n", SoDo) + "\n\n" + string.Join(" ", Enumerable.Range(1, 40).Select(i => $"Câu số {i} nói về kiến trúc."));
        var chunks = SemanticChunker.Chunk(vanBan, chunkSizeTokens: 60, overlapTokens: 15);
        Assert.Equal(1, chunks.Count(c => c.Contains("PRESENTATION LAYER")));
    }

    // ── Hiển thị ───────────────────────────────────────────────────────────────────────────────────

    [Fact]
    public void Blocks_NhanDungLoai()
    {
        var noiDung = string.Join("\n\n",
            "Đoạn văn mở đầu.",
            "| Thông tin | Chi tiết | Ghi chú |\n| MSSV | 2380600811 | x |\n| Lớp | 23DTHJA1 |",
            string.Join("\n", SoDo),
            "Gồm các bước:\n- Tải tệp\n- Chia đoạn");
        var khoi = ReaderFormat.Blocks(noiDung);

        Assert.Equal(new[] { ReaderFormat.Kind.Paragraph, ReaderFormat.Kind.Table, ReaderFormat.Kind.Pre, ReaderFormat.Kind.Paragraph, ReaderFormat.Kind.List },
            khoi.Select(k => k.Kind).ToArray());
        var bang = khoi[1];
        Assert.Equal(new[] { "Thông tin", "Chi tiết", "Ghi chú" }, bang.Rows[0]);
        Assert.Equal(new[] { "Lớp", "23DTHJA1", "" }, bang.Rows[2]);                     // hàng thiếu ô được bù
        Assert.Equal(new[] { "Tải tệp", "Chia đoạn" }, khoi[4].Lines);       // bỏ dấu "-" đầu mục
    }

    [Fact]
    public void Blocks_TaiLieuCu_MotKhoiLien_VanHienDuoc()
    {
        var khoi = ReaderFormat.Blocks("TRƯỜNG ĐẠI HỌC CÔNG NGHỆ TP.HCMKHOA CÔNG NGHỆ THÔNG TIN rất dài không xuống dòng");
        Assert.Equal(ReaderFormat.Kind.Paragraph, khoi.Single().Kind);
    }

    [Fact]
    public void MucLuc_MoiTieuDeMotMuc_DungTrang()
    {
        var chunks = new List<(int, string)>
        {
            (0, "[1. Tổng quan]\nA."), (1, "[1. Tổng quan]\nB."), (2, "[1.1 Giới thiệu]\nC."),
            (3, "Không nhãn."), (4, "[2. Kiến trúc]\nD."), (5, "[2.1 Sơ đồ]\nE."),
        };
        var toc = ReaderFormat.BuildToc(chunks, chunksPerPage: 5);
        Assert.Equal(new[] { "1. Tổng quan", "1.1 Giới thiệu", "2. Kiến trúc", "2.1 Sơ đồ" }, toc.Select(t => t.Title).ToArray());
        Assert.Equal(new[] { 0, 2, 4, 5 }, toc.Select(t => t.ChunkIndex).ToArray());
        Assert.Equal(new[] { 0, 0, 0, 1 }, toc.Select(t => t.Page).ToArray());
        Assert.True(toc[1].Depth > toc[0].Depth);
    }
}
