using System.Net;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Zenith.Application.Common.DTOs.Auth;
using Zenith.Application.Common.Interfaces;
using Zenith.Application.Features.Auth.Commands;
using Zenith.Domain.Entities;
using Zenith.Domain.Enums;
using Zenith.Domain.Interfaces;
using Zenith.Web.Tests.HaTang;

namespace Zenith.Web.Tests.HoiQuy;

/// <summary>
/// 🆕 (2026-12-24, đợt 63) Ba lỗi đăng nhập trong báo cáo kiểm thử:
///  7. đăng xuất / đặt lại mật khẩu xong, mã đăng nhập (JWT) cũ vẫn dùng được tới 60 phút;
///  8. thời gian trả lời của trang đăng nhập làm lộ email nào có tài khoản;
///  13. đăng ký nhận email sai dạng và mật khẩu quá dễ đoán.
/// </summary>
[Collection(UngDungCollection.Ten)]
public class HoiQuyDot63DangNhapTests
{
    private readonly UngDungFixture _app;
    public HoiQuyDot63DangNhapTests(UngDungFixture app) => _app = app;

    private const string MatKhau = "hoc-that-tot-2026";

    private async Task<(Guid Id, string Email)> TaiKhoanAsync()
    {
        var email = "d63" + Guid.NewGuid().ToString("N")[..10] + "@test.local";
        var id = Guid.Empty;
        await _app.GhiCsdlAsync(db =>
        {
            using var scope = _app.Factory.Services.CreateScope();
            var u = new User { FullName = "Người thử phiên", Email = email, Role = UserRole.Student, IsActive = true, RowVersion = new byte[8],
                PasswordHash = scope.ServiceProvider.GetRequiredService<IPasswordHasher>().Hash(MatKhau) };
            db.Users.Add(u);
            id = u.Id;
            return Task.CompletedTask;
        });
        return (id, email);
    }

    private async Task<PhienDangNhap> DangNhapAsync((Guid Id, string Email) tk, string matKhau = MatKhau)
    {
        using var scope = _app.Factory.Services.CreateScope();
        var kq = await scope.ServiceProvider.GetRequiredService<LoginCommandHandler>()
            .HandleAsync(new LoginCommand { Dto = new LoginDto { Email = tk.Email, Password = matKhau } });
        Assert.True(kq.IsSuccess, kq.Message);
        return new PhienDangNhap(_app.Client, tk.Id, kq.Data!.AccessToken);
    }

    private static async Task<bool> VaoDuocAsync(PhienDangNhap p) => (await p.GetAsync("/dashboard")).StatusCode == HttpStatusCode.OK;

    private static async Task BiDayVeDangNhapAsync(PhienDangNhap p)
    {
        var res = await p.GetAsync("/dashboard");
        Assert.Equal(HttpStatusCode.Redirect, res.StatusCode);
        Assert.StartsWith("/auth/login", res.Headers.Location!.OriginalString, StringComparison.OrdinalIgnoreCase);
    }

    // ── Lỗi 7 ───────────────────────────────────────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task DangXuat_MaCuMatHieuLucNgay_KeCaSauKhiDangNhapLai()
    {
        var tk = await TaiKhoanAsync();
        var cu = await DangNhapAsync(tk);
        Assert.True(await VaoDuocAsync(cu));

        Assert.Equal(HttpStatusCode.Redirect, (await cu.PostFormAsync("/auth/logout")).StatusCode);
        await BiDayVeDangNhapAsync(cu);

        // Người dùng đăng nhập lại: phiên mới dùng được, mã cũ (có thể đã bị chép) vẫn chết.
        var moi = await DangNhapAsync(tk);
        Assert.True(await VaoDuocAsync(moi));
        await BiDayVeDangNhapAsync(cu);
    }

    [Fact]
    public async Task DatLaiMatKhau_MaCuMatHieuLucNgay_KeCaSauKhiDangNhapLai()
    {
        var tk = await TaiKhoanAsync();
        var cu = await DangNhapAsync(tk);
        Assert.True(await VaoDuocAsync(cu));

        const string matKhauMoi = "mat-khau-moi-9x7k";
        var moc = NhatKyDichVu.SoLan;
        using (var scope = _app.Factory.Services.CreateScope())
        {
            var quen = scope.ServiceProvider.GetRequiredService<ForgotPasswordCommandHandler>();
            await quen.HandleForgotAsync(new ForgotPasswordCommand { Email = tk.Email, BaseUrl = "https://zenith.test" });
            var thu = NhatKyDichVu.TuLan(moc).Last(x => x.PhuongThuc.EndsWith("SendPasswordResetEmailAsync") && x.ThamSo.Contains(tk.Email));
            var ma = Regex.Match(thu.ThamSo, "token=([0-9A-F]{64})").Groups[1].Value;
            Assert.True((await quen.HandleResetAsync(new ResetPasswordCommand { Token = ma, NewPassword = matKhauMoi })).IsSuccess);
        }
        await BiDayVeDangNhapAsync(cu);

        var moi = await DangNhapAsync(tk, matKhauMoi);
        Assert.True(await VaoDuocAsync(moi));
        await BiDayVeDangNhapAsync(cu);       // đúng tình huống đặt lại mật khẩu vì nghi bị lộ tài khoản
    }

    [Fact]
    public async Task DangXuat_LoiGoiNen_Nhan401_VaKenhThoiGianThucBiTuChoi()
    {
        var tk = await TaiKhoanAsync();
        var p = await DangNhapAsync(tk);
        Task<HttpResponseMessage> NenAsync()
        {
            var req = new HttpRequestMessage(HttpMethod.Get, "/token/status");
            req.Headers.Add("X-Requested-With", "fetch");
            return p.GuiAsync(req);
        }
        Task<HttpResponseMessage> KenhAsync()
        {
            var req = new HttpRequestMessage(HttpMethod.Post, "/hubs/notification/negotiate?negotiateVersion=1");
            req.Headers.Add("X-Requested-With", "XMLHttpRequest");      // đúng như thư viện SignalR gửi
            req.Headers.Accept.ParseAdd("*/*");
            return p.GuiAsync(req);
        }

        Assert.Equal(HttpStatusCode.OK, (await NenAsync()).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await KenhAsync()).StatusCode);
        await p.PostFormAsync("/auth/logout");
        Assert.Equal(HttpStatusCode.Unauthorized, (await NenAsync()).StatusCode);     // 401 để JavaScript xử lý, không phải trang HTML
        Assert.Equal(HttpStatusCode.Unauthorized, (await KenhAsync()).StatusCode);
    }

    /// <summary>Đăng nhập ở máy thứ hai không đá máy thứ nhất ra giữa chừng, và đăng xuất ở một máy không đá máy kia.</summary>
    [Fact]
    public async Task HaiMay_DangXuatMotMay_KhongDongPhienMayKia()
    {
        var tk = await TaiKhoanAsync();
        var may1 = await DangNhapAsync(tk);
        var may2 = await DangNhapAsync(tk);
        Assert.True(await VaoDuocAsync(may1));
        Assert.True(await VaoDuocAsync(may2));

        await may1.PostFormAsync("/auth/logout");
        await BiDayVeDangNhapAsync(may1);
        Assert.True(await VaoDuocAsync(may2));
    }

    // ── Lỗi 8 ───────────────────────────────────────────────────────────────────────────────────────────────────────

    private sealed class DemKiemMatKhau : IPasswordHasher
    {
        private readonly IPasswordHasher _that;
        public DemKiemMatKhau(IPasswordHasher that) => _that = that;
        public List<string> DaSoVoi { get; } = new();
        public string Hash(string password) => _that.Hash(password);
        public bool Verify(string password, string hash) { DaSoVoi.Add(hash); return _that.Verify(password, hash); }
    }

    [Fact]
    public async Task DangNhap_EmailKhongTonTai_VanTonDungMotLuotBamNhuEmailCoThat()
    {
        var tk = await TaiKhoanAsync();
        using var scope = _app.Factory.Services.CreateScope();
        var sp = scope.ServiceProvider;
        var bam = new DemKiemMatKhau(sp.GetRequiredService<IPasswordHasher>());
        var xuLy = new LoginCommandHandler(sp.GetRequiredService<IUnitOfWork>(), sp.GetRequiredService<IJwtService>(), bam);
        async Task<string> ThuAsync(string email)
        {
            var kq = await xuLy.HandleAsync(new LoginCommand { Dto = new LoginDto { Email = email, Password = "sai-mat-khau" } });
            Assert.False(kq.IsSuccess);
            return kq.Message;
        }

        var loiCo = await ThuAsync(tk.Email);
        var loiKhong = await ThuAsync("khong-co-" + tk.Email);
        Assert.Equal(loiCo, loiKhong);
        Assert.Equal(2, bam.DaSoVoi.Count);
        // Cùng thuật toán và cùng độ chậm ($2a$12$…) — khác số vòng là khác thời gian, vẫn lộ.
        Assert.Equal(bam.DaSoVoi[0][..7], bam.DaSoVoi[1][..7]);
    }

    // ── Lỗi 13 ──────────────────────────────────────────────────────────────────────────────────────────────────────

    private async Task<(bool Duoc, string Loi)> DangKyAsync(string email, string matKhau, string ten = "Nguyễn Văn A")
    {
        using var scope = _app.Factory.Services.CreateScope();
        var kq = await scope.ServiceProvider.GetRequiredService<RegisterCommandHandler>().HandleAsync(new RegisterCommand
        {
            Dto = new RegisterDto { FullName = ten, Email = email, Password = matKhau, ConfirmPassword = matKhau }
        });
        return (kq.IsSuccess, string.Join(" ", kq.Errors) + kq.Message);
    }

    [Theory]
    [InlineData("a@b@c.vn")]
    [InlineData("a@b")]
    [InlineData("a b@c.vn")]
    [InlineData("a..b@c.vn")]
    [InlineData(".a@c.vn")]
    [InlineData("a@c..vn")]
    [InlineData("a@-c.vn")]
    [InlineData("a@c.v")]
    [InlineData("@c.vn")]
    [InlineData("a@c.vn>")]
    public async Task DangKy_EmailSaiDang_BiTuChoi(string email)
    {
        var (duoc, loi) = await DangKyAsync(email, MatKhau);
        Assert.False(duoc, $"«{email}» được nhận");
        Assert.Contains("Email không hợp lệ", loi);
    }

    [Theory]
    [InlineData("sv.2380600811+zenith@student.hutech.edu.vn")]
    [InlineData("Nguyen_Van-A@Gmail.COM")]
    [InlineData("o'brien@sub.domain-hop-le.io")]
    public async Task DangKy_EmailDungDang_VanNhan(string email)
    {
        var (duoc, loi) = await DangKyAsync(Guid.NewGuid().ToString("N")[..8] + email, MatKhau);
        Assert.True(duoc, loi);
    }

    [Theory]
    [InlineData("12345678")]
    [InlineData("password")]
    [InlineData("Password1")]
    [InlineData("11111111")]
    [InlineData("abcdefgh")]
    [InlineData("87654321")]
    [InlineData("matkhau123")]
    [InlineData("12341234")]
    public async Task DangKy_MatKhauDeDoan_BiTuChoi_CaKhiDatLai(string matKhau)
    {
        var (duoc, loi) = await DangKyAsync(Guid.NewGuid().ToString("N")[..10] + "@test.vn", matKhau);
        Assert.False(duoc, $"«{matKhau}» được nhận");
        Assert.Contains("dễ đoán", loi);

        using var scope = _app.Factory.Services.CreateScope();
        var kq = await scope.ServiceProvider.GetRequiredService<ForgotPasswordCommandHandler>()
            .HandleResetAsync(new ResetPasswordCommand { Token = "x", NewPassword = matKhau });
        Assert.Contains("dễ đoán", kq.Message);
    }

    [Fact]
    public async Task DangKy_MatKhauTrungEmail_BiTuChoi()
    {
        var ten = "nguyenvana" + Guid.NewGuid().ToString("N")[..6];
        Assert.Contains("dễ đoán", (await DangKyAsync(ten + "@test.vn", ten)).Loi);
        Assert.Contains("dễ đoán", (await DangKyAsync(ten + "@test.vn", (ten + "@test.vn").ToUpperInvariant())).Loi);
    }

    [Theory]
    [InlineData("hoc-that-tot-2026")]
    [InlineData("Zenith2026!")]
    [InlineData("cà phê sữa đá")]
    public async Task DangKy_MatKhauBinhThuong_VanNhan(string matKhau)
    {
        var (duoc, loi) = await DangKyAsync(Guid.NewGuid().ToString("N")[..10] + "@test.vn", matKhau);
        Assert.True(duoc, loi);
    }
}
