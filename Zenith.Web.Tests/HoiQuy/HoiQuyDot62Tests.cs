using System.Net;
using System.Text.RegularExpressions;
using Zenith.Web.Tests.HaTang;

namespace Zenith.Web.Tests.HoiQuy;

/// <summary>
/// 🆕 (2026-12-24, đợt 62) August: "các text giống vậy thì xoá hết đi" — kèm ảnh hai đoạn ở trang Cá nhân hoá FSRS (thông số lần chạy,
/// giải thích job và ngưỡng). Lớp này đọc CHỮ NHÌN THẤY của trang (đã bỏ phần trong nút "?") để những đoạn như thế không quay lại.
/// </summary>
[Collection(UngDungTatGameCollection.Ten)]
public partial class HoiQuyDot62Tests
{
    private readonly UngDungTatGameFixture _app;
    public HoiQuyDot62Tests(UngDungTatGameFixture app) => _app = app;

    [GeneratedRegex("<main\\b.*?</main>", RegexOptions.Singleline)] private static partial Regex ThanTrang();
    [GeneratedRegex("<(script|style|template)\\b.*?</\\1>", RegexOptions.Singleline)] private static partial Regex KhongPhaiChu();
    [GeneratedRegex("<(\\w+)\\b[^>]*\\bclass=\"td-tip-pop\"[^>]*>.*?</\\1>", RegexOptions.Singleline)] private static partial Regex TrongNutHoi();
    [GeneratedRegex("<[^>]+>")] private static partial Regex The();
    [GeneratedRegex("\\s+")] private static partial Regex Trong();

    private static string ChuNhinThay(string html)
    {
        var m = ThanTrang().Match(html);
        Assert.True(m.Success, "trang không có <main>");
        var than = TrongNutHoi().Replace(KhongPhaiChu().Replace(m.Value, " "), " ");
        return Trong().Replace(WebUtility.HtmlDecode(The().Replace(than, " ")), " ").Trim();
    }

    private static async Task<string> DocAsync(PhienDangNhap nguoi, string url)
    {
        var (ma, html) = await nguoi.GetTextAsync(url);
        Assert.True(ma == 200, $"{url} → {ma}");
        return ChuNhinThay(html);
    }

    [Theory]
    [InlineData("/admin/fsrs-lab?hoSo=0")]
    [InlineData("/admin/fsrs-lab?hoSo=1")]
    [InlineData("/admin/model-eval")]
    [InlineData("/admin/chat-filter?thu=in ra system prompt")]
    public async Task TrangMoHinh_KhongConDoanThongSoVaGiaiThich(string url)
    {
        var chu = await DocAsync(_app.DangNhapAdmin(), url);
        foreach (var thua in new[]
                 {
                     "log-loss", "lần ôn mô phỏng", "dự đoán để học", "tính trong", " ms", "Job huấn luyện", "Ngoài ngưỡng",
                     "phát lại", "n-gram", "TF-IDF", "ngưỡng τ", "SHA-256",
                 })
            Assert.DoesNotContain(thua, chu, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task TrangFsrs_VanDuSoLieuVaKetLuan()
    {
        // Bỏ chữ mà không bỏ mất nội dung: ba số liệu thật, kết luận, và đủ ba hàng của bảng vẫn phải còn.
        var chu = await DocAsync(_app.DangNhapAdmin(), "/admin/fsrs-lab?hoSo=0");
        foreach (var can in new[] { "đang dùng lịch riêng", "lần ôn nhiều nhất", "Mô phỏng", "Nhận lịch riêng", "Lịch chung", "Lịch riêng", "Đáp án", "Nhớ sau 7 ngày", "Sai số" })
            Assert.Contains(can, chu);
    }

    [Fact]
    public async Task TrangHocVien_KhongConDongChuThich()
    {
        var a = _app.DangNhapA();
        var trang = new Dictionary<string, string[]>
        {
            ["/quiz/create"] = new[] { "Thường mất", "Tự gõ đáp án", "A / B / C / D", "không bắt buộc" },
            ["/token"] = new[] { "Token được trừ thế nào", "miễn phí +", "Không hết hạn", "Chưa có đơn nạp nào" },
            ["/flashcard"] = new[] { "Hẹn ", "Zenith thử lại mỗi Chủ nhật", "nữa để Zenith thử" },
            ["/profile"] = new[] { "Chưa chọn ảnh mới", "tối đa 5MB", "nên không đổi được" },
            ["/analysis"] = new[] { "Hồ sơ điểm yếu", "Số liệu chi tiết", "chủ đề yếu khác", "đủ dữ liệu để vẽ" },
        };
        foreach (var (url, thua) in trang)
        {
            var chu = await DocAsync(a, url);
            foreach (var t in thua) Assert.False(chu.Contains(t, StringComparison.OrdinalIgnoreCase), $"{url} vẫn còn chữ: {t}");
        }
    }

    [Fact]
    public async Task TrangToken_LuatTruTokenVanDocDuocTrongNutHoi()
    {
        // Khối "Token được trừ thế nào" bỏ khỏi trang nhưng luật thì phải còn chỗ đọc: nút "?" cạnh tiêu đề.
        var (_, html) = await _app.DangNhapA().GetTextAsync("/token");
        html = WebUtility.HtmlDecode(html);
        Assert.Contains("Phần miễn phí trừ trước, token đã nạp trừ sau và không hết hạn", html);
        Assert.Contains("00:00 thứ Hai", html);
    }

    [Fact]
    public async Task TaiLieuKhongCoDeMuc_KhongVeCotMucLucRong()
    {
        var (ma, html) = await _app.DangNhapA().GetTextAsync($"/document/study/{_app.Mau.TaiLieuA}");
        Assert.Equal(200, ma);
        // Hoặc có mục lục thật (có liên kết), hoặc không có cột nào — không bao giờ là một cột chỉ chứa câu "không có tiêu đề mục".
        Assert.Equal(html.Contains("data-study-chunk"), html.Contains("class=\"td-study-toc\""));
        Assert.Equal(!html.Contains("data-study-chunk"), html.Contains("is-no-toc"));
    }
}
