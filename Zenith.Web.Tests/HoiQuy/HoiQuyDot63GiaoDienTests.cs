using System.Net;
using System.Text.RegularExpressions;
using Zenith.Domain.Entities;
using Zenith.Domain.Enums;
using Zenith.Web.Tests.HaTang;

namespace Zenith.Web.Tests.HoiQuy;

/// <summary>🆕 (2026-12-24, đợt 63) Lỗi 14–17 (giao diện và trợ năng) trong báo cáo kiểm thử.</summary>
[Collection(UngDungCollection.Ten)]
public class HoiQuyDot63GiaoDienTests
{
    private readonly UngDungFixture _app;
    public HoiQuyDot63GiaoDienTests(UngDungFixture app) => _app = app;

    private static string ThuMucWeb()
    {
        var d = new DirectoryInfo(AppContext.BaseDirectory);
        while (d != null && !Directory.Exists(Path.Combine(d.FullName, "Zenith.Web", "Views"))) d = d.Parent;
        return Path.Combine(d?.FullName ?? throw new InvalidOperationException("Không tìm thấy Zenith.Web/Views"), "Zenith.Web");
    }

    /// <summary>Mọi view, đã bỏ chú thích Razor.</summary>
    private static IEnumerable<(string Tep, string Chu)> View()
        => Directory.EnumerateFiles(Path.Combine(ThuMucWeb(), "Views"), "*.cshtml", SearchOption.AllDirectories)
            .Select(f => (Path.GetRelativePath(ThuMucWeb(), f), Regex.Replace(File.ReadAllText(f), @"@\*.*?\*@", "", RegexOptions.Singleline)));

    // ── Lỗi 14 ──────────────────────────────────────────────────────────────────────────────────────────────────────

    /// <summary>
    /// .td-alert xếp ngang các phần tử con (icon | nội dung | nút). Chữ rời đứng cạnh thẻ b/a/code thì mỗi mẩu thành MỘT CỘT — khung vỡ ba cột
    /// ở trang Phân tích câu hỏi. Có chữ lẫn thẻ trong dòng thì phải bọc cả câu trong một span.
    /// </summary>
    [Fact]
    public void KhungThongBao_KhongDeChuRoiCanhTheTrongDong()
    {
        var sai = new List<string>();
        foreach (var (tep, chu) in View())
            foreach (Match m in Regex.Matches(chu, @"<div class=""td-alert[^""]*""[^>]*>(.*?)</div>", RegexOptions.Singleline))
            {
                var trong = Regex.Replace(m.Groups[1].Value, @"<(span|p|form|ul)\b.*?</\1>", "", RegexOptions.Singleline);
                if (!Regex.IsMatch(trong, @"<(b|a|code|strong|em|i)\b")) continue;
                var chuRoi = Regex.Replace(Regex.Replace(trong, @"@Icon\.Show\([^)]*\)", ""), @"<(b|a|code|strong|em|i)\b.*?</\1>", "", RegexOptions.Singleline).Trim();
                if (chuRoi.Length > 0) sai.Add($"{tep}: {m.Value[..Math.Min(140, m.Value.Length)]}");
            }
        Assert.True(sai.Count == 0, string.Join("\n", sai));
    }

    // ── Lỗi 15 ──────────────────────────────────────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task TimNhanh_TrangThaiTaiLieu_BangTiengViet()
    {
        var p = await _app.NguoiMoiAsync();
        await _app.GhiCsdlAsync(db =>
        {
            foreach (var st in new[] { DocumentStatus.Ready, DocumentStatus.Processing, DocumentStatus.Failed })
                db.Documents.Add(new Document { UserId = p.UserId, Title = "Mạng máy tính " + (int)st, FilePath = "x", FileType = "pdf", Status = st });
            return Task.CompletedTask;
        });
        var (_, than) = await p.GetTextAsync("/search/query?q=" + Uri.EscapeDataString("Mạng máy"));
        var chu = Regex.Unescape(than);
        foreach (var nhan in new[] { "Sẵn sàng", "Đang xử lý", "Lỗi" }) Assert.Contains(nhan, chu);
        foreach (var ma in Enum.GetNames<DocumentStatus>()) Assert.DoesNotContain($"\"{ma}\"", chu);
    }

    // ── Lỗi 16 ──────────────────────────────────────────────────────────────────────────────────────────────────────

    /// <summary>Tên của ô đếm phải LẤY TỪ con số đang hiện: aria-label cố định che mất số, và khác chữ nhìn thấy thì điều khiển bằng giọng nói không bấm được.</summary>
    [Fact]
    public async Task ODemToken_TenDocDuoc_GomConSoDangHien()
    {
        var (_, html) = await (await _app.NguoiMoiAsync()).GetTextAsync("/dashboard");
        var nut = Regex.Match(html, @"<button[^>]*id=""tk-pill""[^>]*>.*?</button>", RegexOptions.Singleline).Value;
        Assert.NotEmpty(nut);
        Assert.DoesNotContain("aria-label", nut[..nut.IndexOf('>')]);
        Assert.Matches(@"<span class=""u-sr-only"">[^<]+</span>\s*<span class=""tk-pill-num""", WebUtility.HtmlDecode(nut));
        var js = File.ReadAllText(Path.Combine(ThuMucWeb(), "wwwroot", "js", "zenith.js"));
        Assert.DoesNotContain("pill.setAttribute('aria-label'", js);
    }

    /// <summary>Khung cuộn chỉ chứa chữ thì không có gì để Tab tới ⇒ phải tự nhận tiêu điểm, có vai trò và tên.</summary>
    [Fact]
    public void KhungCuon_DungDuocBangBanPhim()
    {
        var sai = new List<string>();
        foreach (var (tep, chu) in View())
            foreach (Match m in Regex.Matches(chu, @"<(div|section|pre)\b[^>]*class=""[^""]*\b(td-table-wrap|wp-heat-wrap|heatmap-wrap|reader-table-wrap|reader-pre|rc-lesson|td-support-log|chat-messages)\b[^>]*>"))
                if (!m.Value.Contains("tabindex=\"0\"")) sai.Add($"{tep}: {m.Value}");
        var js = File.ReadAllText(Path.Combine(ThuMucWeb(), "wwwroot", "js", "zenith.js"));
        if (!js.Contains("<div class=\"md-table-wrap\" tabindex=\"0\" role=\"region\" aria-label=")) sai.Add("zenith.js: md-table-wrap");
        if (!js.Contains("<pre tabindex=\"0\">")) sai.Add("zenith.js: md-pre");
        Assert.True(sai.Count == 0, string.Join("\n", sai));
    }

    // ── Lỗi 17 ──────────────────────────────────────────────────────────────────────────────────────────────────────

    /// <summary>Ô nhập và danh sách không mang lớp nào là hiện theo kiểu mặc định của trình duyệt (nền trắng giữa giao diện tối).</summary>
    [Fact]
    public void ONhap_DanhSach_LuonMangKieuDangHeThong()
    {
        var sai = new List<string>();
        foreach (var (tep, chu) in View())
            foreach (Match m in Regex.Matches(chu, @"<(select|textarea|input)\b(?:[^>""]|""[^""]*"")*>"))
            {
                var loai = Regex.Match(m.Value, @"type=""([^""]+)""").Groups[1].Value;
                if (m.Groups[1].Value == "input" && loai is "hidden" or "checkbox" or "radio" or "file" or "range" or "submit") continue;
                // Hai ô có kiểu dáng đặt theo khung chứa nó (.rc-explain textarea, #td-input) — không cần lớp riêng.
                if (m.Value.Contains("id=\"rc-text\"") || m.Value.Contains("id=\"td-input\"")) continue;
                if (!Regex.IsMatch(m.Value, @"class=""[^""]+""")) sai.Add($"{tep}: {m.Value[..Math.Min(140, m.Value.Length)]}");
            }
        Assert.True(sai.Count == 0, string.Join("\n", sai));
    }
}
