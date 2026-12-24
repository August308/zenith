using System.Net;
using Microsoft.Extensions.DependencyInjection;
using Zenith.Application.Features.Dashboard;
using Zenith.Application.Features.Dashboard.Queries;
using Zenith.Application.Features.Quizzes;
using Zenith.Domain.Entities;
using Zenith.Domain.Enums;
using Zenith.Web.Tests.HaTang;

namespace Zenith.Web.Tests.HoiQuy;

/// <summary>
/// 🆕 (2026-12-13, đợt 54) Công tắc nhóm game/động lực (Features:Gamification) trên ứng dụng thật.
///
/// Hai ứng dụng: <see cref="HoiQuyDot54TatTests"/> chạy đúng cấu hình deploy (nhóm game TẮT) và kiểm rằng KHÔNG còn lối nào
/// vào nhóm đó — trang, hub SignalR, menu, bảng lệnh, ô XP, huy hiệu. <see cref="HoiQuyDot54BatTests"/> kiểm chiều ngược lại:
/// bật lên thì mọi thứ quay về như cũ, để công tắc không âm thầm làm hỏng phần đang ẩn.
/// </summary>
internal static class Dot54
{
    public static readonly string[] TrangGame = { "/duel", "/wordshooter", "/leaderboard" };
    public static readonly string[] HubGame = { "/hubs/duel", "/hubs/wordshooter" };
    private static int _soIp;

    /// <summary>Request vô danh, mỗi lần một IP riêng để không chạm hạn mức chung của người chưa đăng nhập.</summary>
    public static Task<HttpResponseMessage> VoDanhAsync(UngDungFixture app, HttpMethod phuongThuc, string url)
    {
        var req = new HttpRequestMessage(phuongThuc, url);
        var so = Interlocked.Increment(ref _soIp);
        req.Headers.Add("X-Test-Ip", $"10.54.{so / 250}.{so % 250 + 1}");
        return app.Client.SendAsync(req);
    }

    /// <summary>Một người mới có một quiz thường và một bài "🎯 Thử thách ngày" do job sinh ra hôm trước.</summary>
    public static async Task<PhienDangNhap> NguoiCoThuThachCuAsync(UngDungFixture app)
    {
        var nguoi = await app.NguoiMoiAsync();
        await app.GhiCsdlAsync(db =>
        {
            db.Quizzes.Add(new Quiz { UserId = nguoi.UserId, Title = "Quiz thật đợt 54", IsActive = true, TotalQuestions = 5 });
            db.Quizzes.Add(new Quiz { UserId = nguoi.UserId, Title = DailyChallengeRules.BuildTitle(new DateTime(2026, 12, 12)), IsActive = true, TotalQuestions = 5 });
            return Task.CompletedTask;
        });
        return nguoi;
    }
}

[Collection(UngDungTatGameCollection.Ten)]
public class HoiQuyDot54TatTests
{
    private readonly UngDungTatGameFixture _app;
    public HoiQuyDot54TatTests(UngDungTatGameFixture app) => _app = app;

    [Theory]
    [InlineData("/duel")]
    [InlineData("/wordshooter")]
    [InlineData("/leaderboard")]
    public async Task TrangGame_NguoiChuaDangNhap_Nhan404_KhongBiDayVeDangNhap(string url)
    {
        // Nếu cổng nằm SAU UseAuthorization, người lạ nhận 302 về /auth/login — tức là biết trang có tồn tại.
        var res = await Dot54.VoDanhAsync(_app, HttpMethod.Get, url);
        Assert.Equal(HttpStatusCode.NotFound, res.StatusCode);
    }

    [Theory]
    [InlineData("/duel")]
    [InlineData("/wordshooter")]
    [InlineData("/leaderboard")]
    public async Task TrangGame_DaDangNhap_Nhan404(string url)
    {
        var (ma, _) = await _app.DangNhapA().GetTextAsync(url);
        Assert.Equal(404, ma);
    }

    [Fact]
    public async Task GhiDiemBanChu_GoiThang_Nhan404()
    {
        // Lời gọi fetch của game (POST JSON, có token) cũng bị chặn ở cổng — trước cả kiểm CSRF và model binding.
        var res = await _app.DangNhapA().PostJsonAsync("/wordshooter/saverun", new { wordPackId = Guid.NewGuid(), score = 1 });
        Assert.Equal(HttpStatusCode.NotFound, res.StatusCode);
    }

    [Theory]
    [InlineData("/hubs/duel")]
    [InlineData("/hubs/wordshooter")]
    public async Task HubGame_KhongDuocMap(string hub)
    {
        // Không map ⇒ không có endpoint negotiate: vào phòng đấu bằng cách gọi thẳng hub cũng không được.
        var res = await Dot54.VoDanhAsync(_app, HttpMethod.Post, hub + "/negotiate?negotiateVersion=1");
        Assert.Equal(HttpStatusCode.NotFound, res.StatusCode);
    }

    [Fact]
    public async Task KhungTrang_KhongConLoiVaoGame_KhongConXp()
    {
        var (ma, than) = await _app.DangNhapA().GetTextAsync("/dashboard");
        Assert.Equal(200, ma);
        foreach (var url in Dot54.TrangGame) Assert.DoesNotContain($"href=\"{url}\"", than);
        Assert.Contains("data-game=\"0\"", than);           // zenith.js đọc cờ này để bỏ ba lệnh game khỏi bảng lệnh ⌘K
        Assert.DoesNotContain("class=\"td-xp\"", than);       // vòng tiến độ XP quanh nút tài khoản
        Assert.DoesNotContain("td-xpline", than);             // thanh cấp độ ở Tổng quan
        Assert.DoesNotContain(" XP", WebUtility.HtmlDecode(than));
        Assert.DoesNotContain("badge-title", than);           // khối Huy hiệu ở Tổng quan
    }

    [Fact]
    public async Task HoSo_KhongCoCapDoVaHuyHieu()
    {
        var (ma, than) = await _app.DangNhapA().GetTextAsync("/profile");
        Assert.Equal(200, ma);
        than = WebUtility.HtmlDecode(than);
        Assert.DoesNotContain("Cấp độ", than);
        Assert.DoesNotContain("Huy hiệu", than);
        // 🔧 (2026-12-24, đợt 61) Khối "Bạn đã làm được" lặp số của trang Tổng quan ⇒ ẩn cùng nhóm này; phần sửa hồ sơ phải còn.
        Assert.DoesNotContain("Bạn đã làm được", than);
        Assert.Contains("Lưu thay đổi", than);
    }

    [Fact]
    public async Task DanhSachQuiz_AnBaiThuThachCu_GiuQuizThat()
    {
        var nguoi = await Dot54.NguoiCoThuThachCuAsync(_app);
        var (ma, than) = await nguoi.GetTextAsync("/quiz");
        Assert.Equal(200, ma);
        than = WebUtility.HtmlDecode(than);
        Assert.Contains("Quiz thật đợt 54", than);
        Assert.DoesNotContain(DailyChallengeRules.TitlePrefix, than);
    }

    [Fact]
    public async Task QuanTriNguoiDung_KhongCoCotXp()
    {
        var (ma, than) = await _app.DangNhapAdmin().GetTextAsync("/admin/users");
        Assert.Equal(200, ma);
        Assert.DoesNotContain("Cấp · XP", WebUtility.HtmlDecode(than));
    }
}

[Collection(UngDungCollection.Ten)]
public class HoiQuyDot54BatTests
{
    private readonly UngDungFixture _app;
    public HoiQuyDot54BatTests(UngDungFixture app) => _app = app;

    [Theory]
    [InlineData("/duel")]
    [InlineData("/wordshooter")]
    [InlineData("/leaderboard")]
    public async Task TrangGame_KhiBat_VanMoDuoc(string url)
    {
        var (ma, _) = await _app.DangNhapA().GetTextAsync(url);
        Assert.Equal(200, ma);
    }

    [Fact]
    public async Task KhungTrang_KhiBat_CoLoiVaoGameVaXp()
    {
        var (_, than) = await _app.DangNhapA().GetTextAsync("/dashboard");
        foreach (var url in Dot54.TrangGame) Assert.Contains($"href=\"{url}\"", than);
        Assert.Contains("data-game=\"1\"", than);
        Assert.Contains("class=\"td-xp\"", than);
    }

    [Fact]
    public async Task DanhSachQuiz_KhiBat_VanCoBaiThuThach()
    {
        var nguoi = await Dot54.NguoiCoThuThachCuAsync(_app);
        var (_, than) = await nguoi.GetTextAsync("/quiz");
        than = WebUtility.HtmlDecode(than);
        Assert.Contains("Quiz thật đợt 54", than);
        Assert.Contains(DailyChallengeRules.TitlePrefix, than);
    }

    [Fact]
    public async Task HubGame_KhiBat_DuocMap()
    {
        // Có map nhưng chưa đăng nhập ⇒ 401 từ [Authorize] của hub — miễn không phải 404.
        var res = await Dot54.VoDanhAsync(_app, HttpMethod.Post, "/hubs/duel/negotiate?negotiateVersion=1");
        Assert.NotEqual(HttpStatusCode.NotFound, res.StatusCode);
    }

    [Fact]
    public async Task TongQuan_ThuThachNgay_TheoCoCuaTruyVan()
    {
        // Người có một tài liệu sẵn sàng, chưa làm bài nào hôm nay ⇒ bình thường có việc "Thử thách hôm nay".
        var nguoi = await _app.NguoiMoiAsync();
        await _app.GhiCsdlAsync(db =>
        {
            db.Documents.Add(new Document { UserId = nguoi.UserId, Title = "Tài liệu đợt 54", FilePath = "", FileType = "pdf", Status = DocumentStatus.Ready });
            return Task.CompletedTask;
        });

        using var scope = _app.Factory.Services.CreateScope();
        var handler = scope.ServiceProvider.GetRequiredService<GetDashboardQueryHandler>();

        var coThuThach = await handler.HandleAsync(new GetDashboardQuery { UserId = nguoi.UserId });
        Assert.True(coThuThach.IsSuccess);
        Assert.True(coThuThach.Data!.HasDailyChallenge);

        var khongThuThach = await handler.HandleAsync(new GetDashboardQuery { UserId = nguoi.UserId, IncludeGamification = false });
        Assert.True(khongThuThach.IsSuccess);
        Assert.False(khongThuThach.Data!.HasDailyChallenge);
        Assert.DoesNotContain(khongThuThach.Data.Today?.Steps ?? [], s => s.Kind == TodaySession.StepKind.DailyChallenge);
    }
}
