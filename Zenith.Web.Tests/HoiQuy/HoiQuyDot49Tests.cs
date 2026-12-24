using System.Net;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Zenith.Application.Common;
using Zenith.Domain.Entities;
using Zenith.Domain.Interfaces;
using Zenith.Infrastructure.Data;
using Zenith.Web.Tests.HaTang;

namespace Zenith.Web.Tests.HoiQuy;

/// <summary>
/// 🆕 (2026-12-07, đợt 49) Các lỗi tìm được ở lượt rà soát toàn bộ BE → FE sau đợt 48:
///  1. Bộ dữ liệu trình diễn đặt giờ học theo 19–22h UTC (= 2–5 giờ sáng Việt Nam) và lượt "hôm nay" có thể nằm ở
///     TƯƠNG LAI — trang Điểm yếu ghi "Giờ học hiệu quả nhất: 2h – 3h", báo cáo hiện lượt làm bài sau giờ hiện tại.
///  2. Hộp thư hỗ trợ còn in emoji 🛟/💡 làm biểu tượng (luật giao diện: chỉ SVG).
///  3. Trang chủ ghi "8 mẫu" trong khi bộ phân tích có 14 luật nhận dạng.
///  4. Chữ thừa còn sót sau đợt 47: lời chào "Xin chào! Tôi là AI…" ở /chat, nhãn/khẩu hiệu đầu trang ở các trang
///     học viên, quản trị và đăng nhập.
/// Mỗi test khoá đúng một lỗi để không ai vô tình đưa nó trở lại.
/// </summary>
[Collection(UngDungCollection.Ten)]
public class HoiQuyDot49Tests
{
    private readonly UngDungFixture _app;
    public HoiQuyDot49Tests(UngDungFixture app) => _app = app;

    /// <summary>
    /// Razor mã hoá chữ có dấu trong biểu thức (@Model.Greeting → "&#x1EA3;…"), còn chữ viết thẳng trong .cshtml thì không.
    /// Giải mã trước khi so để một câu bị cấm không "lọt" chỉ vì nó được in qua biểu thức.
    /// </summary>
    private static string Chu(string html) => WebUtility.HtmlDecode(html);

    // ── #1 Giờ của dữ liệu trình diễn ─────────────────────────────────────────────────────────────────────

    /// <summary>
    /// Hai mốc "bây giờ" cố ý chọn ở hai đầu ngày Việt Nam: 08:30 sáng (lượt hôm nay phải dồn vào trước 08:30, không
    /// được nhảy sang 20h tối chưa tới) và 23:10 đêm (lượt hôm nay đã qua 19–22h nên giữ đúng buổi tối).
    /// </summary>
    [Theory]
    [InlineData(2026, 12, 7, 1, 30)]   // 08:30 giờ Việt Nam
    [InlineData(2026, 12, 7, 16, 10)]  // 23:10 giờ Việt Nam
    public async Task DuLieuTrinhDien_KhongCoMocNaoOTuongLai_NgayCuRoiVaoBuoiToiGioVietNam(int y, int m, int d, int h, int phut)
    {
        var nguoi = await _app.NguoiMoiAsync();
        var bayGio = new DateTime(y, m, d, h, phut, 0, DateTimeKind.Utc);
        await _app.GhiCsdlAsync(db => DemoSeeder.SeedAsync(db, nguoi.UserId, bayGio));

        var (luot, quiz, nhatKy) = await _app.DocCsdlAsync(async db => (
            await db.QuizAttempts.Where(a => a.UserId == nguoi.UserId).Select(a => new { a.CompletedAt, a.CreatedAt }).ToListAsync(),
            await db.Quizzes.Where(q => q.UserId == nguoi.UserId).Select(q => q.CreatedAt).ToListAsync(),
            await db.UserActivityLogs.Where(l => l.UserId == nguoi.UserId).Select(l => l.Timestamp).ToListAsync()));

        Assert.NotEmpty(luot);
        Assert.NotEmpty(nhatKy);

        var homNayVn = VietnamTime.FromUtc(bayGio).Date;
        var moiMoc = luot.Select(a => a.CompletedAt).OfType<DateTime>()
            .Concat(luot.Select(a => a.CreatedAt)).Concat(quiz).Concat(nhatKy).ToList();

        // Không mốc nào sau "bây giờ" — trước đợt 49 lượt DayOffset 0 lúc 20h UTC nằm ở tương lai khi chạy buổi sáng.
        Assert.All(moiMoc, t => Assert.True(t <= bayGio, $"Mốc {t:O} nằm sau thời điểm gieo {bayGio:O}"));

        // Ngày đã qua: giờ Việt Nam phải là buổi tối (19–22h). Trước đợt 49 rơi vào 2–5 giờ sáng.
        foreach (var t in moiMoc)
        {
            var vn = VietnamTime.FromUtc(t);
            if (vn.Date < homNayVn)
                Assert.InRange(vn.Hour, 19, 22);
        }
    }

    [Fact]
    public async Task DuLieuTrinhDien_GioHocHieuQuaNhat_LaBuoiToi()
    {
        var nguoi = await _app.NguoiMoiAsync();
        await _app.GhiCsdlAsync(db => DemoSeeder.SeedAsync(db, nguoi.UserId, DateTime.UtcNow));

        using var scope = _app.Factory.Services.CreateScope();
        var uow = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();
        var gio = await uow.ActivityLogs.GetBestStudyHourAsync(nguoi.UserId);

        Assert.NotNull(gio);
        Assert.InRange(gio!.Value, 19, 22);
    }

    // ── #2 Không emoji làm biểu tượng ở hộp thư hỗ trợ ────────────────────────────────────────────────────

    [Fact]
    public async Task HopThuHoTro_KhongInEmoji_DungBieuTuongSvg()
    {
        var nguoi = await _app.NguoiMoiAsync();
        var maThu = await _app.DocCsdlAsync(async db =>
        {
            var t = new SupportThread { UserId = nguoi.UserId, Kind = 1, Subject = "Góp ý giao diện", AdminUnread = true };
            db.SupportThreads.Add(t);
            db.SupportMessages.Add(new SupportMessage { ThreadId = t.Id, SenderId = nguoi.UserId, Body = "Nút hơi nhỏ trên điện thoại." });
            await db.SaveChangesAsync();
            return t.Id;
        });

        foreach (var (phien, url) in new[]
                 {
                     (nguoi, "/support"),
                     (nguoi, "/support/thread/" + maThu),
                     (_app.DangNhapAdmin(), "/admin/support")
                 })
        {
            var (ma, html) = await phien.GetTextAsync(url);
            var than = Chu(html);
            Assert.Equal(200, ma);
            Assert.DoesNotContain("🛟", than);
            Assert.DoesNotContain("💡", than);
        }
    }

    // ── #3 Trang chủ nói đúng số nguyên nhân ─────────────────────────────────────────────────────────────

    [Fact]
    public async Task TrangChu_GhiDungSoNguyenNhanDiemYeu()
    {
        var res = await _app.Client.GetAsync("/");
        var than = Chu(await res.Content.ReadAsStringAsync());
        // 🔧 (2026-12-24, đợt 61) Trang chủ rút gọn không còn dòng "14 mẫu nhận dạng"; con số còn lại là số nguyên nhân điểm yếu —
        // gắn với enum để thêm hay bớt một yếu tố mà quên sửa trang chủ thì test đỏ.
        Assert.Equal(7, Enum.GetValues<Zenith.Application.Features.Analysis.WeaknessDiagnosis.Factor>().Length);
        Assert.Contains("Bảy nguyên nhân", than);
    }

    // ── #4 Chữ thừa ─────────────────────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task HoiTaiLieu_KhongConLoiChaoTuGioiThieu()
    {
        var nguoi = await _app.NguoiMoiAsync();
        var (ma, html) = await nguoi.GetTextAsync("/chat");
        var than = Chu(html);
        Assert.Equal(200, ma);
        Assert.DoesNotContain("Tôi là AI học tập", than);
        Assert.DoesNotContain("Mình sẽ tra", than);
        // Người chưa có tài liệu vẫn được chỉ đúng việc cần làm — bỏ chữ thừa không được bỏ luôn hướng dẫn.
        Assert.Contains("Tải tài liệu lên ở trang Tài liệu", than);
    }

    [Fact]
    public async Task TongQuan_NguoiMoi_KhongNhacViecTaiLenNhieuLan()
    {
        var nguoi = await _app.NguoiMoiAsync();
        var (ma, html) = await nguoi.GetTextAsync("/dashboard");
        var than = Chu(html);
        Assert.Equal(200, ma);
        // Dòng dẫn dưới lời chào nhắc lại đúng thẻ "Bước 1/3" ⇒ bỏ; thẻ bước và mô tả của nó vẫn còn đúng một lần.
        Assert.DoesNotContain("Tải tài liệu đầu tiên lên để bắt đầu", than);
        Assert.Contains("Bước 1/3 để bắt đầu", than);
        Assert.Single(Regex.Matches(than, "PDF, DOCX hoặc PPTX"));
        // Bước đang chờ vẫn nói vì sao chưa làm được.
        Assert.Contains("Mở được sau khi có tài liệu", than);
    }

    /// <summary>Nhãn trên tiêu đề kiểu khẩu hiệu/nhắc lại tên khu vực — đợt 47 đã bỏ ở trang chính, đợt 49 bỏ nốt.</summary>
    private static readonly string[] ChuThua =
    {
        "Học mà chơi", "Bắt đầu hành trình học tập thông minh", "Đăng nhập để tiếp tục học tập",
        "gia sư riêng của bạn", "Đếm ngược tới ngày thi", "Chuẩn bị cho buổi trình bày",
        "class=\"td-eyebrow\">Quản trị", "class=\"td-eyebrow\">Kiểm tra<", "class=\"td-eyebrow\">Hỗ trợ",
        "class=\"td-eyebrow\">Phân tích<", "Tôi là AI học tập"
    };

    [Theory]
    [InlineData("hoc", "/tutor/due")]
    [InlineData("hoc", "/reminder/exam")]
    [InlineData("hoc", "/exam")]
    [InlineData("hoc", "/duel")]
    [InlineData("hoc", "/wordshooter")]
    [InlineData("hoc", "/support")]
    [InlineData("hoc", "/analysis")]
    [InlineData("admin", "/admin")]
    [InlineData("admin", "/admin/users")]
    [InlineData("admin", "/admin/course")]
    [InlineData("admin", "/admin/support")]
    [InlineData("admin", "/admin/eval")]
    [InlineData("admin", "/admin/model-eval")]
    [InlineData("admin", "/admin/bank")]
    [InlineData("admin", "/admin/exams")]
    [InlineData("admin", "/demo")]
    [InlineData("khach", "/auth/login")]
    [InlineData("khach", "/auth/register")]
    public async Task Trang_KhongConChuThua_VaTieuDeVanCoNutGiaiThichKhiCan(string vaiTro, string url)
    {
        int ma; string than;
        if (vaiTro == "khach")
        {
            var res = await _app.Client.GetAsync(url);
            (ma, than) = ((int)res.StatusCode, await res.Content.ReadAsStringAsync());
        }
        else
        {
            var phien = vaiTro == "admin" ? _app.DangNhapAdmin() : _app.DangNhapA();
            (ma, than) = await phien.GetTextAsync(url);
        }

        than = Chu(than);
        Assert.Equal(200, ma);
        foreach (var cum in ChuThua)
            Assert.DoesNotContain(cum, than);

        // Phần giải thích không bị mất theo: trang học viên/quản trị đặt nó vào nút "?" nằm TRONG thẻ h1.
        if (vaiTro != "khach")
            Assert.Matches(new Regex("<h1 class=\"td-h1\">[^<]*(<[^h/][^>]*>[^<]*)*<button type=\"button\" class=\"td-tip\"", RegexOptions.Singleline), than);
    }
}
