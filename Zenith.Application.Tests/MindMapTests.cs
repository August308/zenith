using System.Globalization;
using Xunit;
using Zenith.Application.Features.Documents;

namespace Zenith.Application.Tests;

/// <summary>
/// 🆕 (2026-10-21, đợt 26) Test sơ đồ tư duy: đọc JSON AI (kể cả đầu vào xấu), dựng từ mục lục, lưu/đọc
/// lại, và các BẤT BIẾN của bố cục — không nút nào đè nút nào, toạ độ SVG luôn dùng dấu chấm thập phân.
/// </summary>
public class MindMapTests
{
    private const string JsonTot = """
        {"goc":"Mạng máy tính","nhanh":[
          {"nhan":"Tầng giao vận","giai_thich":"Truyền dữ liệu giữa hai tiến trình.","con":[
              {"nhan":"TCP","giai_thich":"Có kết nối, tin cậy.","con":[{"nhan":"Bắt tay ba bước"}]},
              {"nhan":"UDP","giai_thich":"Không kết nối."}]},
          {"nhan":"Tầng mạng","giai_thich":"Định tuyến gói tin.","con":["IP","Định tuyến"]},
          {"nhan":"Tầng ứng dụng","giai_thich":"HTTP, DNS.","con":[{"nhan":"HTTP"},{"nhan":"DNS"}]},
          {"nhan":"Bảo mật","con":[]}
        ]}
        """;

    // ── Parse ─────────────────────────────────────────────────────────────────────────────────

    [Fact]
    public void Parse_JsonTot_DocDuBaTang()
    {
        var m = MindMap.Parse(JsonTot, "x");

        Assert.True(m.IsUsable);
        Assert.Equal("Mạng máy tính", m.Root);
        Assert.Equal(4, m.Branches.Count);
        Assert.Equal("TCP", m.Branches[0].Children[0].Label);
        Assert.Equal("Bắt tay ba bước", m.Branches[0].Children[0].Children[0].Label);
        Assert.Equal(MindMap.SourceAi, m.Source);
    }

    [Fact]
    public void Parse_ChapNhanYConDangChuoi()
    {
        // Mô hình đôi khi trả tầng lá dạng ["IP", "Định tuyến"] thay vì đối tượng.
        var m = MindMap.Parse(JsonTot, "x");
        Assert.Equal(new[] { "IP", "Định tuyến" }, m.Branches[1].Children.Select(c => c.Label));
    }

    [Fact]
    public void Parse_BocTrongKhoiMaVaLoiDan_VanDocDuoc()
    {
        var m = MindMap.Parse("Đây là sơ đồ:\n```json\n" + JsonTot + "\n```\nHy vọng hữu ích!", "x");
        Assert.True(m.IsUsable);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("không có json")]
    [InlineData("{ hỏng")]
    [InlineData("[1,2,3]")]
    public void Parse_DauVaoHong_KhongNem_VaKhongDungDuoc(string? raw)
    {
        var m = MindMap.Parse(raw, "Tên tài liệu");
        Assert.False(m.IsUsable);
        Assert.Equal("Tên tài liệu", m.Root);
    }

    [Fact]
    public void Parse_KepSoNhanhVaSoYCon()
    {
        var nhanh = string.Join(",", Enumerable.Range(1, 12).Select(i =>
            $"{{\"nhan\":\"Nhánh {i}\",\"con\":[{string.Join(",", Enumerable.Range(1, 9).Select(j => $"\"Ý {i}.{j}\""))}]}}"));
        var m = MindMap.Parse($"{{\"goc\":\"G\",\"nhanh\":[{nhanh}]}}", "x");

        Assert.Equal(MindMap.MaxBranches, m.Branches.Count);
        Assert.All(m.Branches, b => Assert.True(b.Children.Count <= MindMap.MaxChildren));
    }

    [Fact]
    public void Parse_BoNhanRongVaNhanTrung()
    {
        var m = MindMap.Parse("""{"goc":"G","nhanh":[{"nhan":"A"},{"nhan":""},{"nhan":"a"},{"nhan":"B"},{"nhan":"C"}]}""", "x");
        Assert.Equal(new[] { "A", "B", "C" }, m.Branches.Select(b => b.Label));
    }

    [Fact]
    public void Parse_CatNhanQuaDai()
    {
        var dai = new string('x', 200);
        var m = MindMap.Parse($"{{\"goc\":\"G\",\"nhanh\":[{{\"nhan\":\"{dai}\",\"giai_thich\":\"{dai}\"}},{{\"nhan\":\"B\"}},{{\"nhan\":\"C\"}}]}}", "x");
        Assert.True(m.Branches[0].Label.Length <= MindMap.MaxLabelChars + 1);
        Assert.True(m.Branches[0].Note.Length <= MindMap.MaxNoteChars + 1);
    }

    [Fact]
    public void Parse_ThieuGoc_DungTenTaiLieu()
    {
        var m = MindMap.Parse("""{"nhanh":[{"nhan":"A"},{"nhan":"B"},{"nhan":"C"}]}""", "Giáo trình CTDL");
        Assert.Equal("Giáo trình CTDL", m.Root);
    }

    // ── Mục lục ───────────────────────────────────────────────────────────────────────────────

    [Fact]
    public void FromOutline_MucNongNhatLaNhanh_MucSauLaYCon()
    {
        var m = MindMap.FromOutline("Giáo trình", new[]
        {
            new MindMap.OutlineItem("1. Mở đầu", 1),
            new MindMap.OutlineItem("1.1 Khái niệm", 2),
            new MindMap.OutlineItem("1.2 Lịch sử", 2),
            new MindMap.OutlineItem("2. Cây nhị phân", 1),
            new MindMap.OutlineItem("2.1 Duyệt cây", 2),
            new MindMap.OutlineItem("3. Đồ thị", 1),
        });

        Assert.True(m.IsUsable);
        Assert.Equal(MindMap.SourceOutline, m.Source);
        Assert.Equal(3, m.Branches.Count);
        Assert.Equal(2, m.Branches[0].Children.Count);
        Assert.Equal("2.1 Duyệt cây", m.Branches[1].Children[0].Label);
    }

    [Fact]
    public void FromOutline_QuaItMuc_KhongDungDuoc()
        => Assert.False(MindMap.FromOutline("G", new[] { new MindMap.OutlineItem("1. A", 1) }).IsUsable);

    [Fact]
    public void FromOutline_Rong_KhongNem()
        => Assert.False(MindMap.FromOutline("G", Array.Empty<MindMap.OutlineItem>()).IsUsable);

    // ── Lưu / đọc ─────────────────────────────────────────────────────────────────────────────

    [Fact]
    public void Serialize_RoiDeserialize_GiuNguyenNoiDung()
    {
        var goc = MindMap.Parse(JsonTot, "x");
        var lai = MindMap.Deserialize(MindMap.Serialize(goc));

        Assert.NotNull(lai);
        Assert.Equal(goc.Root, lai!.Root);
        Assert.Equal(goc.NodeCount, lai.NodeCount);
        Assert.Equal(goc.Branches[0].Children[0].Children[0].Label, lai.Branches[0].Children[0].Children[0].Label);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("không phải json")]
    [InlineData("""{"root":"G","branches":[],"source":"ai"}""")]   // hợp lệ nhưng không dùng được
    public void Deserialize_HongHoacNgheo_TraNull(string? json) => Assert.Null(MindMap.Deserialize(json));

    // ── Bố cục ────────────────────────────────────────────────────────────────────────────────

    private static MindMap.Map SoDo(int soNhanh, int soCon) => new(
        "Cấu trúc dữ liệu và giải thuật",
        Enumerable.Range(0, soNhanh).Select(i => new MindMap.Node(
            $"Nhánh số {i} có nhãn khá dài để thử ngắt dòng", "ghi chú",
            Enumerable.Range(0, soCon).Select(j => new MindMap.Node($"Ý con {i}.{j} cũng có nhãn dài dài", "", Array.Empty<MindMap.Node>())).ToList()))
            .ToList(),
        MindMap.SourceAi);

    [Theory]
    [InlineData(3, 0)]
    [InlineData(4, 2)]
    [InlineData(5, 5)]
    [InlineData(7, 5)]
    [InlineData(7, 1)]
    public void Layout_DuNutDuNet(int soNhanh, int soCon)
    {
        var ve = MindMap.Layout(SoDo(soNhanh, soCon));
        Assert.Equal(1 + soNhanh + soNhanh * soCon, ve.Nodes.Count);
        Assert.Equal(soNhanh + soNhanh * soCon, ve.Edges.Count);
        Assert.Single(ve.Nodes, n => n.Depth == 0);
        // Mọi nét nối đều chỉ tới nút có thật.
        var ma = ve.Nodes.Select(n => n.Id).ToHashSet();
        Assert.All(ve.Edges, e => Assert.True(ma.Contains(e.FromId) && ma.Contains(e.ToId), e.FromId + "→" + e.ToId));
    }

    [Theory]
    [InlineData(3, 3)]
    [InlineData(6, 4)]
    [InlineData(7, 5)]
    public void Layout_HaiBenCanBang_VaNhanhLeNghiengVePhai(int soNhanh, int soCon)
    {
        var nhanh = MindMap.Layout(SoDo(soNhanh, soCon)).Nodes.Where(n => n.Depth == 1).ToList();
        var phai = nhanh.Count(n => n.Side > 0);
        var trai = nhanh.Count(n => n.Side < 0);
        Assert.Equal((soNhanh + 1) / 2, phai);
        Assert.Equal(soNhanh - phai, trai);
        Assert.All(nhanh, n => Assert.Equal(n.Side > 0, n.X > 0));
    }

    [Fact]
    public void Layout_ThuTuTheoChieuKimDongHo()
    {
        // Bên phải: nhánh 0 ở trên nhánh 1. Bên trái đọc từ dưới lên: nhánh cuối cùng nằm TRÊN CÙNG.
        var nhanh = MindMap.Layout(SoDo(6, 2)).Nodes.Where(n => n.Depth == 1).ToDictionary(n => n.Branch);
        Assert.True(nhanh[0].Y < nhanh[1].Y && nhanh[1].Y < nhanh[2].Y);
        Assert.True(nhanh[5].Y < nhanh[4].Y && nhanh[4].Y < nhanh[3].Y);
    }

    [Theory]
    [InlineData(4, 5)]
    [InlineData(7, 5)]
    [InlineData(7, 0)]
    public void Layout_KhongHaiNutNaoDeNhau(int soNhanh, int soCon)
    {
        var nut = MindMap.Layout(SoDo(soNhanh, soCon)).Nodes;
        var hop = nut.Select(HopBao).ToList();
        for (var i = 0; i < hop.Count; i++)
            for (var j = i + 1; j < hop.Count; j++)
                Assert.False(Cham(hop[i], hop[j]), $"{nut[i].Id} đè lên {nut[j].Id}");
    }

    [Fact]
    public void Layout_YConCuaMotNhanhXepCachDeuMotHang()
    {
        var con = MindMap.Layout(SoDo(4, 5)).Nodes.Where(n => n.Depth == 2 && n.Branch == 0).OrderBy(n => n.Y).ToList();
        for (var i = 1; i < con.Count; i++)
            Assert.Equal(MindMap.RowHeight, con[i].Y - con[i - 1].Y, 3);
    }

    [Fact]
    public void Layout_ViewBoxBaoTronMoiNut()
    {
        var ve = MindMap.Layout(SoDo(7, 5));
        var so = ve.ViewBox.Split(' ').Select(s => double.Parse(s, CultureInfo.InvariantCulture)).ToArray();
        var (minX, minY, rong, cao) = (so[0], so[1], so[2], so[3]);
        Assert.All(ve.Nodes.Select(HopBao), h =>
        {
            Assert.True(h.X0 >= minX && h.X1 <= minX + rong, "tràn ngang");
            Assert.True(h.Y0 >= minY && h.Y1 <= minY + cao, "tràn dọc");
        });
    }

    [Fact]
    public void Layout_ToaDoLuonDungDauChamThapPhan()
    {
        // Máy chủ chạy văn hoá vi-VN (dấu phẩy thập phân) vẫn phải ra SVG hợp lệ.
        var cu = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo("vi-VN");
            var ve = MindMap.Layout(SoDo(5, 3));
            Assert.DoesNotContain(',', ve.ViewBox);
            Assert.All(ve.Edges, e => Assert.DoesNotContain(',', e.Path));
            Assert.Equal("190.5", MindMap.Num(190.54));
        }
        finally { CultureInfo.CurrentCulture = cu; }
    }

    [Fact]
    public void Layout_TatDinh()
    {
        var a = MindMap.Layout(SoDo(5, 3));
        var b = MindMap.Layout(SoDo(5, 3));
        Assert.Equal(a.ViewBox, b.ViewBox);
        Assert.Equal(a.Edges.Select(e => e.Path), b.Edges.Select(e => e.Path));
    }

    [Fact]
    public void Layout_SoDoRong_KhongNem()
    {
        var ve = MindMap.Layout(new MindMap.Map("G", Array.Empty<MindMap.Node>(), MindMap.SourceAi));
        Assert.Single(ve.Nodes);
        Assert.Empty(ve.Edges);
    }

    // ── Ngắt dòng ─────────────────────────────────────────────────────────────────────────────

    [Fact]
    public void NgatDong_KhongVuotSoDongVaDoDai()
    {
        var dong = MindMap.NgatDong("Một nhãn rất dài gồm rất nhiều chữ để thử xem có bị cắt đúng hay không", 16, 2);
        Assert.Equal(2, dong.Count);
        Assert.All(dong, d => Assert.True(d.Length <= 16, d));
        Assert.EndsWith("…", dong[^1]);
    }

    [Fact]
    public void NgatDong_VuaKhit_KhongThemDauBaCham()
    {
        var dong = MindMap.NgatDong("Bắt tay ba bước", 16, 2);
        Assert.Equal(new[] { "Bắt tay ba bước" }, dong);
    }

    [Fact]
    public void NgatDong_TuDaiHonCaDong_CatCung()
    {
        var dong = MindMap.NgatDong("Siêuuuuuuuuuuuuuuuuuuuudài", 10, 2);
        Assert.All(dong, d => Assert.True(d.Length <= 10, d));
    }

    // ── tiện ích hình học cho test ────────────────────────────────────────────────────────────

    private readonly record struct Hop(double X0, double Y0, double X1, double Y1);

    /// <summary>Hộp bao của một nút đúng như view vẽ: khung chữ nhật (gốc, nhánh) hoặc chấm + dòng chữ (ý con).</summary>
    private static Hop HopBao(MindMap.PlacedNode n)
    {
        if (n.Depth < 2) return new Hop(n.X - n.Width / 2, n.Y - n.Height / 2, n.X + n.Width / 2, n.Y + n.Height / 2);
        const double nuaDong = 9;   // nửa chiều cao một dòng chữ 12.5px
        return n.Anchor == "end"
            ? new Hop(n.X - 12 - n.Width, n.Y - nuaDong, n.X + 5, n.Y + nuaDong)
            : new Hop(n.X - 5, n.Y - nuaDong, n.X + 12 + n.Width, n.Y + nuaDong);
    }

    private static bool Cham(Hop a, Hop b) => a.X0 < b.X1 && b.X0 < a.X1 && a.Y0 < b.Y1 && b.Y0 < a.Y1;
}
