using Xunit;
using Zenith.Application.Features.Documents;

namespace Zenith.Application.Tests;

/// <summary>
/// 🆕 (2026-10-22, đợt 27) Test cho "Tổng quan âm thanh" (Features/Documents/AudioOverview).
///
/// Trọng tâm là đầu vào XẤU từ mô hình — thứ chắc chắn sẽ gặp khi chạy thật: JSON bị cắt cụt vì hết hạn
/// mức token, tên người nói lạ, markdown và số nguồn chèn giữa câu (giọng đọc sẽ đọc "sao sao", "mở ngoặc
/// mười hai"), và số đoạn bịa. Mỗi ca phải ra một kịch bản đọc được hoặc "không dùng được" — không ném.
/// Kỳ vọng đã chạy đối chiếu bằng bản mô phỏng Python (tools/kiem-tra/audio_sim.py).
/// </summary>
public class AudioOverviewTests
{
    private static readonly AudioOverview.FormatInfo Sau = AudioOverview.FormatOf("sau");
    private static readonly HashSet<int> Nguon = new() { 0, 3, 7 };

    /// <summary>JSON kịch bản giả: <paramref name="soLuot"/> lượt xen kẽ Minh/Lan, lượt chẵn có nguồn 3.</summary>
    private static string KichBan(int soLuot, string tieuDe = "Mô hình OSI trong 5 phút")
    {
        var cac = Enumerable.Range(0, soLuot).Select(i =>
            i % 2 == 0
                ? $"{{\"ai\": \"Minh\", \"noi\": \"Câu hỏi số {i} về mô hình OSI?\", \"nguon\": 3}}"
                : $"{{\"ai\": \"Lan\", \"noi\": \"Câu trả lời số {i}, tầng vật lý truyền bit.\"}}");
        return "{\"tieu_de\": \"" + tieuDe + "\", \"loi\": [" + string.Join(", ", cac) + "]}";
    }

    // ── Kiểu tổng quan ───────────────────────────────────────────────────────────────────────

    [Theory]
    [InlineData("ngan", "Tóm nhanh")]
    [InlineData("phan-bien", "Phản biện")]
    [InlineData("sau", "Đào sâu")]
    [InlineData("khong-co", "Đào sâu")]
    [InlineData(null, "Đào sâu")]
    public void KieuTongQuan_MaLaThiVeMacDinh(string? ma, string nhan)
    {
        Assert.Equal(nhan, AudioOverview.FormatOf(ma).Label);
    }

    [Fact]
    public void TrongTam_LamSachMotDong_BoNgoacNhon()
    {
        Assert.Equal("TCP script", AudioOverview.NormalizeFocus("  TCP\n<script>  "));
        Assert.Null(AudioOverview.NormalizeFocus("   "));
        Assert.Null(AudioOverview.NormalizeFocus(null));
        Assert.Equal(AudioOverview.MaxFocusChars, AudioOverview.NormalizeFocus(new string('x', 200))!.Length);
    }

    // ── Lấy mẫu nội dung ─────────────────────────────────────────────────────────────────────

    [Fact]
    public void LayMau_RaiDeuTuDauDenCuoi_VuaNganSach()
    {
        var doan = Enumerable.Range(0, 100).Select(i => (i, new string('a', 1000))).ToList();

        var mau = AudioOverview.SampleChunks(doan, budget: 14000);

        Assert.Equal(14, mau.Count);
        Assert.Equal(0, mau[0].Index);
        Assert.True(mau[^1].Index >= 85, $"đoạn cuối được chọn là {mau[^1].Index} — chưa trải tới cuối tài liệu");
        Assert.True(mau.Zip(mau.Skip(1)).All(p => p.First.Index < p.Second.Index), "phải giữ thứ tự tài liệu");
    }

    [Fact]
    public void LayMau_DoanQuaDai_BiCatChuKhongAnHetNganSach()
    {
        var doan = new List<(int, string)> { (0, new string('b', 5000)), (1, "ngắn") };

        var mau = AudioOverview.SampleChunks(doan);

        Assert.All(mau, m => Assert.True(m.Text.Length <= AudioOverview.MaxCharsPerSampledChunk + 1));
        Assert.Empty(AudioOverview.SampleChunks(new List<(int, string)>()));
    }

    [Fact]
    public void LoiNhac_CoSoDoan_KieuVaTrongTam()
    {
        var mau = new List<(int, string)> { (7, "Nội dung đoạn bảy.") };

        var coTrongTam = AudioOverview.BuildPrompt("Mạng máy tính", AudioOverview.FormatOf("phan-bien"), "giao thức TCP", mau);
        var khongTrongTam = AudioOverview.BuildPrompt("Mạng máy tính", Sau, null, mau);

        Assert.Contains("<doan so=\"7\">", coTrongTam);
        Assert.Contains("Phản biện", coTrongTam);
        Assert.Contains("\"giao thức TCP\"", coTrongTam);
        Assert.DoesNotContain("muốn tập trung", khongTrongTam);
    }

    // ── Đọc kịch bản ─────────────────────────────────────────────────────────────────────────

    [Fact]
    public void DocKichBan_HopLe_DungNguoiNoiVaNguon()
    {
        var kb = AudioOverview.Parse(KichBan(8), Sau, null, Nguon, "Mạng máy tính");

        Assert.True(kb.IsUsable);
        Assert.Equal("Mô hình OSI trong 5 phút", kb.Title);
        Assert.Equal(8, kb.Lines.Count);
        Assert.Equal(AudioOverview.HostA, kb.Lines[0].Speaker);
        Assert.Equal(AudioOverview.HostB, kb.Lines[1].Speaker);
        Assert.Equal(3, kb.Lines[0].Source);
        Assert.Null(kb.Lines[1].Source);
    }

    [Fact]
    public void DocKichBan_SoDoanBia_ThiBoNguonGiuCau()
    {
        var kb = AudioOverview.Parse(KichBan(8), Sau, null, new HashSet<int> { 0 }, "X");

        Assert.Equal(8, kb.Lines.Count);
        Assert.All(kb.Lines, l => Assert.Null(l.Source));
    }

    [Fact]
    public void DocKichBan_BiCatCut_GiuCacLuotTronVen()
    {
        // Hết hạn mức token giữa lượt thứ 8: lượt đó mất, 7 lượt trước phải còn nguyên.
        var day = KichBan(8);
        var cat = day[..day.LastIndexOf("Câu trả lời số 7", StringComparison.Ordinal)];

        var kb = AudioOverview.Parse(cat, Sau, null, Nguon, "Mạng máy tính");

        Assert.Equal(7, kb.Lines.Count);
        Assert.True(kb.IsUsable);
        Assert.Equal("Mô hình OSI trong 5 phút", kb.Title);
    }

    [Fact]
    public void DocKichBan_BocLoiDanVaKhoiCode_VanDocDuoc()
    {
        var kb = AudioOverview.Parse("Đây là kịch bản:\n```json\n" + KichBan(6) + "\n```\nChúc bạn học tốt!", Sau, null, Nguon, "X");

        Assert.Equal(6, kb.Lines.Count);
    }

    [Fact]
    public void DocKichBan_ChiMotNguoiNoi_KhongDungDuoc()
    {
        var mot = "{\"tieu_de\": \"Độc thoại\", \"loi\": ["
                  + string.Join(", ", Enumerable.Range(0, 8).Select(i => $"{{\"ai\": \"Lan\", \"noi\": \"Câu {i} của Lan.\"}}"))
                  + "]}";

        Assert.False(AudioOverview.Parse(mot, Sau, null, Nguon, "X").IsUsable);
    }

    [Fact]
    public void DocKichBan_NguoiNoiLa_ThiNoiXenKe()
    {
        var la = "{\"loi\": [{\"ai\": \"Người dẫn\", \"noi\": \"Xin chào các bạn.\"}, {\"noi\": \"Chào Minh.\"}, {\"ai\": \"?\", \"noi\": \"Hôm nay ta học gì?\"}]}";

        var kb = AudioOverview.Parse(la, Sau, null, Nguon, "Tên tài liệu");

        Assert.Equal(new[] { "A", "B", "A" }, kb.Lines.Select(l => l.Speaker));
        Assert.Equal("Tên tài liệu", kb.Title);   // thiếu tieu_de ⇒ lấy tên tài liệu
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("Xin lỗi, tôi không làm được.")]
    [InlineData("{\"tieu_de\": \"cụt")]
    public void DocKichBan_Rac_ThiRongChuKhongNem(string? raw)
    {
        var kb = AudioOverview.Parse(raw, Sau, null, Nguon, "X");

        Assert.Empty(kb.Lines);
        Assert.False(kb.IsUsable);
    }

    [Theory]
    [InlineData("A", "A")]
    [InlineData("minh", "A")]
    [InlineData("Minh (người dẫn)", "A")]
    [InlineData("LAN", "B")]
    [InlineData("b", "B")]
    [InlineData("Hùng", null)]
    public void NguoiNoi_NhanCaMaLanTen(string vao, string? ra)
    {
        Assert.Equal(ra, AudioOverview.NormalizeSpeaker(vao));
    }

    // ── Làm sạch lời để đọc thành tiếng ──────────────────────────────────────────────────────

    [Theory]
    [InlineData("**TCP** dùng bắt tay ba bước [3].", "TCP dùng bắt tay ba bước.")]
    [InlineData("Theo tài liệu (nguồn 4), tầng mạng định tuyến gói tin.", "Theo tài liệu, tầng mạng định tuyến gói tin.")]
    [InlineData("Có hai bước (1) và (2) cần nhớ.", "Có hai bước (1) và (2) cần nhớ.")]
    [InlineData("Dòng một\nDòng `hai`", "Dòng một Dòng hai")]
    public void LamSach_BoMarkdownVaSoNguon_GiuDanhSo(string vao, string ra)
    {
        Assert.Equal(ra, AudioOverview.SanitizeLine(vao));
    }

    [Fact]
    public void LamSach_QuaDai_CatOCuoiCau()
    {
        var dai = string.Concat(Enumerable.Repeat("Tầng vật lý truyền bit qua dây dẫn. ", 20));   // ~720 ký tự

        var sach = AudioOverview.SanitizeLine(dai)!;

        Assert.True(sach.Length <= AudioOverview.MaxLineChars, $"dài {sach.Length}");
        Assert.EndsWith(".", sach);
    }

    // ── Thời lượng, lưu, xuất ────────────────────────────────────────────────────────────────

    [Fact]
    public void ThoiLuong_LamTronLen_ToiThieuMotPhut()
    {
        var hai = new AudioOverview.Script("t", "sau", null, new[]
        {
            new AudioOverview.Line("A", string.Join(' ', Enumerable.Repeat("từ", 160)), null),
            new AudioOverview.Line("B", string.Join(' ', Enumerable.Repeat("từ", 150)), null)
        });
        var mot = new AudioOverview.Script("t", "sau", null, new[] { new AudioOverview.Line("A", "Chào", null) });

        Assert.Equal(310, hai.WordCount);
        Assert.Equal(2, hai.EstimatedMinutes);
        Assert.Equal(1, mot.EstimatedMinutes);
    }

    [Fact]
    public void LuuRoiDocLai_GiuNguyenKichBan()
    {
        var kb = AudioOverview.Parse(KichBan(8), Sau, "OSI", Nguon, "X");

        var doc = AudioOverview.Deserialize(AudioOverview.Serialize(kb));

        Assert.NotNull(doc);
        Assert.Equal(kb.Title, doc!.Title);
        Assert.Equal("OSI", doc.Focus);
        Assert.Equal(kb.Lines, doc.Lines);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("không phải json")]
    [InlineData("{\"title\": \"x\", \"format\": \"sau\", \"lines\": [{\"speaker\": \"A\", \"text\": \"Một câu\"}]}")]
    public void DocBanLuu_HongHoacQuaNgheo_ThiNull(string? json)
    {
        Assert.Null(AudioOverview.Deserialize(json));
    }

    [Fact]
    public void BanChu_CoTenNguoiNoiVaSoDoan()
    {
        var kb = AudioOverview.Parse(KichBan(6), Sau, null, Nguon, "X");

        var chu = AudioOverview.ToTranscript(kb, "Mạng máy tính");

        Assert.Contains("Minh: Câu hỏi số 0 về mô hình OSI? [đoạn 3]", chu);
        Assert.Contains("Lan: Câu trả lời số 1", chu);
        Assert.Contains("Tài liệu: Mạng máy tính", chu);
    }
}
