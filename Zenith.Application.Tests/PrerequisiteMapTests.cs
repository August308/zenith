using Xunit;
using Zenith.Application.Features.Analysis;

namespace Zenith.Application.Tests;

/// <summary>
/// 🆕 (2026-09-19, đợt 16) Kiểm bản đồ khái niệm tiên quyết.
///
/// Đồ thị ở đây do MỘT MÔ HÌNH NGÔN NGỮ sinh ra, nên test tập trung vào các dạng dữ liệu bẩn
/// mà nó chắc chắn sẽ trả về sớm hay muộn: vòng lặp, chủ đề bịa, cạnh tự trỏ, JSON bọc trong
/// khối mã, mảng rỗng. Một trong số đó lọt qua là treo tiến trình hoặc hiện lời khuyên bịa.
/// </summary>
public class PrerequisiteMapTests
{
    private static readonly List<string> ChuDe = new()
    {
        "Phụ thuộc hàm", "Chuẩn hoá 3NF", "Khoá chính", "Chỉ mục"
    };

    // ── Đọc JSON ────────────────────────────────────────────────────────────────────────

    [Fact]
    public void Parse_DocDuocMangJsonBinhThuong()
    {
        var edges = PrerequisiteMap.Parse("""[{"from":"Phụ thuộc hàm","to":"Chuẩn hoá 3NF"}]""", ChuDe);
        Assert.Single(edges);
        Assert.Equal("Phụ thuộc hàm", edges[0].From);
        Assert.Equal("Chuẩn hoá 3NF", edges[0].To);
    }

    [Fact]
    public void Parse_BocTrongKhoiMaVanDocDuoc()
    {
        // Mô hình rất hay bọc trong ```json dù đã dặn đừng.
        var raw = "```json\n[{\"from\":\"Khoá chính\",\"to\":\"Chỉ mục\"}]\n```";
        Assert.Single(PrerequisiteMap.Parse(raw, ChuDe));
    }

    [Fact]
    public void Parse_JsonHong_TraVeRong_KhongNemLoi()
    {
        Assert.Empty(PrerequisiteMap.Parse("[{\"from\": bể rồi", ChuDe));
        Assert.Empty(PrerequisiteMap.Parse("xin lỗi, tôi không chắc", ChuDe));
        Assert.Empty(PrerequisiteMap.Parse(null, ChuDe));
        Assert.Empty(PrerequisiteMap.Parse("", ChuDe));
    }

    [Fact]
    public void Parse_LoaiCanhTuTro()
        => Assert.Empty(PrerequisiteMap.Parse("""[{"from":"Khoá chính","to":"Khoá chính"}]""", ChuDe));

    [Fact]
    public void Parse_LoaiChuDeBiaRaNgoaiDanhSach()
    {
        // Mô hình bịa thêm khái niệm là chuyện thường; lời khuyên dựa trên nó sẽ vô nghĩa.
        var edges = PrerequisiteMap.Parse("""[{"from":"Đại số quan hệ","to":"Chuẩn hoá 3NF"}]""", ChuDe);
        Assert.Empty(edges);
    }

    [Fact]
    public void Parse_KhongCoDanhSachChuDe_ThiGiuNguyen()
    {
        var edges = PrerequisiteMap.Parse("""[{"from":"A","to":"B"}]""");
        Assert.Single(edges);
    }

    [Fact]
    public void Parse_LoaiCanhTrungNhau()
    {
        var edges = PrerequisiteMap.Parse(
            """[{"from":"Khoá chính","to":"Chỉ mục"},{"from":"khoá chính","to":"CHỈ MỤC"}]""", ChuDe);
        Assert.Single(edges);
    }

    [Fact]
    public void Parse_ChanTranSoCanh()
    {
        var nhieu = string.Join(",", Enumerable.Range(0, PrerequisiteMap.MaxEdges + 50)
            .Select(i => $"{{\"from\":\"A{i}\",\"to\":\"B{i}\"}}"));
        Assert.True(PrerequisiteMap.Parse("[" + nhieu + "]").Count <= PrerequisiteMap.MaxEdges);
    }

    // ── Truy ngược gốc rễ ───────────────────────────────────────────────────────────────

    private static List<PrerequisiteMap.Edge> DoThi() => new()
    {
        new("Phụ thuộc hàm", "Chuẩn hoá 3NF"),
        new("Khoá chính", "Phụ thuộc hàm"),
        new("Khoá chính", "Chỉ mục")
    };

    [Fact]
    public void TruyDuocToiGocReSauNhat()
    {
        // Yếu cả ba tầng ⇒ gốc rễ là tầng đáy.
        var r = PrerequisiteMap.FindRootCause(DoThi(), "Chuẩn hoá 3NF", _ => true);
        Assert.Equal("Khoá chính", r.Root);
        Assert.True(r.IsDeeper);
        Assert.Equal(new[] { "Khoá chính", "Phụ thuộc hàm", "Chuẩn hoá 3NF" }, r.Path);
    }

    [Fact]
    public void DungLaiOTangDauTienKhongYeu()
    {
        // Chỉ "Phụ thuộc hàm" yếu, "Khoá chính" đã vững ⇒ không truy xuống nữa.
        var yeu = new HashSet<string> { "Chuẩn hoá 3NF", "Phụ thuộc hàm" };
        var r = PrerequisiteMap.FindRootCause(DoThi(), "Chuẩn hoá 3NF", yeu.Contains);
        Assert.Equal("Phụ thuộc hàm", r.Root);
        Assert.Equal(2, r.Path.Count);
    }

    [Fact]
    public void KhongTienQuyetNaoYeu_ThiGocReLaChinhNo()
    {
        var r = PrerequisiteMap.FindRootCause(DoThi(), "Chuẩn hoá 3NF", _ => false);
        Assert.Equal("Chuẩn hoá 3NF", r.Root);
        Assert.False(r.IsDeeper);
        Assert.Single(r.Path);
    }

    [Fact]
    public void ChuDeKhongCoTrongDoThi_ThiTraVeChinhNo()
    {
        var r = PrerequisiteMap.FindRootCause(DoThi(), "Giao dịch", _ => true);
        Assert.Equal("Giao dịch", r.Root);
        Assert.False(r.IsDeeper);
    }

    [Fact]
    public void DoThiRong_HoacNull_KhongNo()
    {
        Assert.False(PrerequisiteMap.FindRootCause(null, "A", _ => true).IsDeeper);
        Assert.False(PrerequisiteMap.FindRootCause(new List<PrerequisiteMap.Edge>(), "A", _ => true).IsDeeper);
    }

    [Fact]
    public void DoThiCoVONG_KhongTreo()
    {
        // Đây là ca sống còn: mô hình hoàn toàn có thể nói A cần B và B cần A.
        // Không đánh dấu đã thăm thì vòng lặp này chạy mãi mãi và treo máy chủ.
        var vong = new List<PrerequisiteMap.Edge>
        {
            new("A", "B"), new("B", "A")
        };
        var r = PrerequisiteMap.FindRootCause(vong, "A", _ => true);
        Assert.Equal(new[] { "B", "A" }, r.Path);   // đi được đúng một bước rồi dừng
    }

    [Fact]
    public void VongBaDinh_CungKhongTreo()
    {
        var vong = new List<PrerequisiteMap.Edge>
        {
            new("A", "B"), new("B", "C"), new("C", "A")
        };
        var r = PrerequisiteMap.FindRootCause(vong, "A", _ => true);
        Assert.True(r.Path.Count <= PrerequisiteMap.MaxDepth + 1);
        Assert.Equal(r.Path.Distinct().Count(), r.Path.Count);   // không lặp lại đỉnh nào
    }

    [Fact]
    public void ChuoiDaiKhongVuotDoSauToiDa()
    {
        // Chuỗi thẳng 10 tầng, tất cả đều yếu.
        var dai = Enumerable.Range(0, 10).Select(i => new PrerequisiteMap.Edge($"T{i + 1}", $"T{i}")).ToList();
        var r = PrerequisiteMap.FindRootCause(dai, "T0", _ => true);
        Assert.Equal(PrerequisiteMap.MaxDepth + 1, r.Path.Count);
    }

    [Fact]
    public void ChonNhanhSauNhat_KhongPhaiNhanhDauTien()
    {
        // 🔧 Ca hồi quy (đợt 16): A có hai tiên quyết đang yếu — B là lá, C còn hai tầng nữa.
        // Bản đầu lấy cái đầu tiên trong danh sách (B) nên khuyên người học bắt đầu từ giữa
        // chừng, trái với chính lời hứa "tiên quyết SÂU NHẤT" của lớp.
        var g = new List<PrerequisiteMap.Edge>
        {
            new("B", "A"),
            new("C", "A"),
            new("D", "C"),
            new("E", "D")
        };
        var r = PrerequisiteMap.FindRootCause(g, "A", _ => true);
        Assert.Equal("E", r.Root);
        Assert.Equal(new[] { "E", "D", "C", "A" }, r.Path);
    }

    [Fact]
    public void NhanhSauHonNhungKHONGYeu_ThiKhongDuocChon()
    {
        // Chỉ nhánh ĐANG YẾU mới được tính độ sâu — nhánh dài nhưng đã vững thì không phải gốc rễ.
        var g = new List<PrerequisiteMap.Edge>
        {
            new("B", "A"),
            new("C", "A"),
            new("D", "C")
        };
        var yeu = new HashSet<string> { "A", "B" };   // C, D đã vững
        var r = PrerequisiteMap.FindRootCause(g, "A", yeu.Contains);
        Assert.Equal("B", r.Root);
    }

    // ── FindAll ─────────────────────────────────────────────────────────────────────────

    [Fact]
    public void FindAll_ChiGiuTruongHopGocReSauHon()
    {
        var yeu = new HashSet<string> { "Chuẩn hoá 3NF", "Phụ thuộc hàm", "Chỉ mục" };
        var ds = PrerequisiteMap.FindAll(DoThi(), yeu.ToList(), yeu.Contains);
        // "Chỉ mục" có tiên quyết "Khoá chính" nhưng khoá chính KHÔNG yếu ⇒ bị loại khỏi kết quả.
        Assert.All(ds, c => Assert.True(c.IsDeeper));
        Assert.DoesNotContain(ds, c => c.WeakTopic == "Chỉ mục");
    }

    [Fact]
    public void FindAll_TonTrongGioiHanSoLuong()
    {
        var yeu = new HashSet<string> { "Chuẩn hoá 3NF", "Phụ thuộc hàm" };
        Assert.True(PrerequisiteMap.FindAll(DoThi(), yeu.ToList(), yeu.Contains, max: 1).Count <= 1);
    }

    [Fact]
    public void FindAll_DanhSachNull_TraVeRong()
        => Assert.Empty(PrerequisiteMap.FindAll(DoThi(), null, _ => true));

    // ── Lời nhắc và mô tả ───────────────────────────────────────────────────────────────

    [Fact]
    public void BuildPrompt_ChuaDuChuDeVaYeuCauJson()
    {
        var p = PrerequisiteMap.BuildPrompt(ChuDe);
        Assert.Contains("Phụ thuộc hàm", p);
        Assert.Contains("JSON", p);
        Assert.Contains("vòng", p);
    }

    [Fact]
    public void BuildPrompt_CatBotKhiQuaNhieuChuDe()
    {
        var nhieu = Enumerable.Range(0, 100).Select(i => $"ChuDe{i}").ToList();
        var p = PrerequisiteMap.BuildPrompt(nhieu);
        Assert.DoesNotContain($"ChuDe{PrerequisiteMap.MaxTopicsInPrompt}", p);
    }

    [Fact]
    public void Describe_NoiRoThuTuNenHoc()
    {
        var r = PrerequisiteMap.FindRootCause(DoThi(), "Chuẩn hoá 3NF", _ => true);
        var s = PrerequisiteMap.Describe(r);
        Assert.Contains("Khoá chính", s);
        Assert.Contains("→", s);
    }

    [Fact]
    public void Describe_KhiKhongSauHon_ThiBaoOnThang()
    {
        var r = PrerequisiteMap.FindRootCause(DoThi(), "Chuẩn hoá 3NF", _ => false);
        Assert.Contains("ôn thẳng", PrerequisiteMap.Describe(r));
    }
}
