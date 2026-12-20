using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Zenith.Application.Common;
using Zenith.Application.Common.Interfaces;
using Zenith.Application.Features.Tokens;
using Zenith.Domain.Entities;
using Zenith.Domain.Enums;
using Zenith.Infrastructure.Services.AI;
using Zenith.Web.Tests.HaTang;

namespace Zenith.Web.Tests.HoiQuy;

/// <summary>
/// 🆕 (2026-12-17, đợt 55) Ví token trên ứng dụng thật: cổng chặn lượt AI, trừ token qua AsyncLocal, nạp mô phỏng, IPN
/// VNPay (chữ ký, số tiền, cộng một lần), trang quản trị. Ứng dụng mặc định KHÔNG có khoá VNPay ⇒ thanh toán mô phỏng;
/// luồng VNPay thật nằm ở <see cref="HoiQuyDot55VnPayTests"/> (ứng dụng có khoá thử).
/// </summary>
internal static class Dot55
{
    public const string Secret = "TESTSECRET1234567890";

    /// <summary>Bộ trường VNPay trả về cho một đơn, ký bằng <paramref name="secret"/> (thuật toán đã đối chiếu Python ở Dot55TokenTests).</summary>
    public static List<KeyValuePair<string, string>> PhanHoiVnPay(string txnRef, long amountVnd, string ma = "00",
        string trangThai = "00", string secret = Secret)
    {
        var d = new List<KeyValuePair<string, string>>
        {
            new("vnp_Amount", (amountVnd * 100).ToString()), new("vnp_BankCode", "NCB"), new("vnp_CardType", "ATM"),
            new("vnp_OrderInfo", "Nap token Zenith don " + txnRef), new("vnp_PayDate", "20261217100512"),
            new("vnp_ResponseCode", ma), new("vnp_TmnCode", "ZENITH01"), new("vnp_TransactionNo", "14753360"),
            new("vnp_TransactionStatus", trangThai), new("vnp_TxnRef", txnRef)
        };
        d.Add(new("vnp_SecureHash", VnPay.HmacSha512Hex(secret, VnPay.BuildSignData(d))));
        return d;
    }

    public static string TruyVan(IEnumerable<KeyValuePair<string, string>> ds)
        => string.Join("&", ds.Select(kv => WebUtility.UrlEncode(kv.Key) + "=" + WebUtility.UrlEncode(kv.Value)));

    public static async Task<TokenWallet?> ViAsync(UngDungFixture app, Guid userId)
        => await app.DocCsdlAsync(db => db.TokenWallets.AsNoTracking().FirstOrDefaultAsync(w => w.Id == userId));

    public static async Task<T> VoiTokenServiceAsync<T>(UngDungFixture app, Func<TokenService, Task<T>> lam)
    {
        using var scope = app.Factory.Services.CreateScope();
        return await lam(scope.ServiceProvider.GetRequiredService<TokenService>());
    }

    public static async Task<JsonElement> JsonAsync(HttpResponseMessage res)
        => JsonDocument.Parse(await res.Content.ReadAsStringAsync()).RootElement.Clone();
}

[Collection(UngDungCollection.Ten)]
public class HoiQuyDot55Tests
{
    private readonly UngDungFixture _app;
    public HoiQuyDot55Tests(UngDungFixture app) => _app = app;

    // ── Trang và ô đếm ──────────────────────────────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task TrangToken_HienDongHo_GoiNap_VaGhiRoMoPhong()
    {
        var nguoi = await _app.NguoiMoiAsync();
        var (ma, maHoa) = await nguoi.GetTextAsync("/token");
        var than = WebUtility.HtmlDecode(maHoa);
        Assert.Equal(200, ma);
        Assert.Contains("Token của bạn", than);
        Assert.Contains("Phiên 4 giờ", than);
        Assert.Contains("100.000", than);                       // hạn mức phiên mặc định, định dạng Việt Nam
        Assert.Contains("Thanh toán mô phỏng", than);           // ứng dụng thử không có khoá VNPay
        foreach (var goi in TokenCatalog.DefaultPackages)
            Assert.Contains($"value=\"{goi.Code}\"", than);
    }

    [Fact]
    public async Task ThanhTren_CoODemToken_ChoSinhVien_KhongChoAdmin()
    {
        var (_, sv) = await (await _app.NguoiMoiAsync()).GetTextAsync("/dashboard");
        Assert.Contains("id=\"tk-pill\"", sv);
        Assert.Contains("href=\"/token\"", sv);                 // lối vào trong MENU toàn màn hình
        var (_, qt) = await _app.DangNhapAdmin().GetTextAsync("/dashboard");
        Assert.DoesNotContain("id=\"tk-pill\"", qt);
    }

    [Fact]
    public async Task Status_NguoiMoi_DuHanMucPhien_AdminDuocMien()
    {
        var res = await (await _app.NguoiMoiAsync()).GetAsync("/token/status");
        var j = await Dot55.JsonAsync(res);
        Assert.False(j.GetProperty("exempt").GetBoolean());
        Assert.Equal(100_000, j.GetProperty("available").GetInt64());
        Assert.True(j.GetProperty("canStart").GetBoolean());
        Assert.Equal(JsonValueKind.Null, j.GetProperty("window").GetProperty("resets").ValueKind);

        var admin = await Dot55.JsonAsync(await _app.DangNhapAdmin().GetAsync("/token/status"));
        Assert.True(admin.GetProperty("exempt").GetBoolean());
    }

    // ── Cổng chặn lượt AI ───────────────────────────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task HetPhien_ChatBiChan429_KemCoToken_KhongGoiDichVuNgoaiNao()
    {
        var nguoi = await _app.NguoiMoiAsync();
        Assert.True(await Dot55.VoiTokenServiceAsync(_app, t => t.SetFreeUsageAsync(nguoi.UserId, exhaust: true, DateTime.UtcNow)));

        var soGoi = NhatKyDichVu.SoLan;
        var res = await nguoi.PostJsonAsync("/chat/send", new { sessionId = Guid.NewGuid(), content = "Định lý Pytago là gì?" });

        Assert.Equal(429, (int)res.StatusCode);
        Assert.Equal("blocked", res.Headers.GetValues("X-Zenith-Tokens").Single());
        var j = await Dot55.JsonAsync(res);
        Assert.True(j.GetProperty("tokens").GetBoolean());
        Assert.Equal("/token", j.GetProperty("topUpUrl").GetString());
        Assert.Contains("phiên 4 giờ", j.GetProperty("message").GetString());
        Assert.Equal(soGoi, NhatKyDichVu.SoLan);                 // không một lượt gọi AI / vector nào
    }

    [Fact]
    public async Task HetPhien_FormThuong_QuayLaiTrangTruoc_VaMoODemToken()
    {
        var nguoi = await _app.NguoiMoiAsync();
        await Dot55.VoiTokenServiceAsync(_app, t => t.SetFreeUsageAsync(nguoi.UserId, exhaust: true, DateTime.UtcNow));
        var soGoi = NhatKyDichVu.SoLan;
        var res = await nguoi.PostFormAsync("/document/upload", new[] { new KeyValuePair<string, string>("title", "Tài liệu") });
        // Form thường bị chặn ⇒ chuyển hướng kèm thông báo (không trả 429 trần cho một cú bấm nút). Không có Referer ⇒ về Tổng quan.
        Assert.Equal(HttpStatusCode.Redirect, res.StatusCode);
        Assert.Equal("/Dashboard", res.Headers.Location!.OriginalString, ignoreCase: true);
        Assert.Equal("blocked", res.Headers.GetValues("X-Zenith-Tokens").Single());
        Assert.Equal(soGoi, NhatKyDichVu.SoLan);
    }

    [Fact]
    public async Task HetMienPhi_NhungCoTokenNap_KhongBiCongToken_Chan()
    {
        var nguoi = await _app.NguoiMoiAsync();
        await Dot55.VoiTokenServiceAsync(_app, t => t.SetFreeUsageAsync(nguoi.UserId, exhaust: true, DateTime.UtcNow));
        var tang = await Dot55.VoiTokenServiceAsync(_app, t => t.GrantAsync(_app.Mau.Admin.Id, nguoi.UserId, 50_000, "thử", DateTime.UtcNow));
        Assert.True(tang.IsSuccess);

        var res = await nguoi.PostJsonAsync("/chat/send", new { sessionId = Guid.NewGuid(), content = "Định lý Pytago là gì?" });
        Assert.False(res.Headers.Contains("X-Zenith-Tokens"));
        Assert.NotEqual(429, (int)res.StatusCode);
    }

    // ── Trừ token qua người trả đặt bằng AsyncLocal ─────────────────────────────────────────────────────────────────

    [Fact]
    public async Task GhiSoToken_TruVaoViNguoiTra_GhiNhatKyTheoChucNang()
    {
        var nguoi = await _app.NguoiMoiAsync();
        var ghi = _app.Factory.Services.GetRequiredService<IAiUsageRecorder>();

        using (AiBilling.Begin(nguoi.UserId, "Chat"))
            await ghi.RecordAsync(new AiUsage(1_200, 300));
        await ghi.RecordAsync(new AiUsage(9_999, 1));            // ngoài phạm vi: không có người trả ⇒ không đếm

        var vi = await Dot55.ViAsync(_app, nguoi.UserId);
        Assert.NotNull(vi);
        Assert.Equal(1_500, vi!.WindowUsed);
        Assert.Equal(1_500, vi.WeekUsed);
        Assert.Equal(1_500, vi.LifetimeUsed);
        var nhatKy = await _app.DocCsdlAsync(db => db.TokenUsageLogs.AsNoTracking().Where(l => l.UserId == nguoi.UserId).ToListAsync());
        var dong = Assert.Single(nhatKy);
        Assert.Equal("Chat", dong.Feature);
        Assert.Equal(1_200, dong.PromptTokens);
        Assert.Equal(300, dong.CompletionTokens);
        Assert.Equal(1_500, dong.FromFree);
        Assert.False(dong.Estimated);

        var (_, trang) = await nguoi.GetTextAsync("/token");
        Assert.Contains("Hỏi đáp tài liệu", WebUtility.HtmlDecode(trang));   // nhãn tiếng Việt, không in mã "Chat"
    }

    [Fact]
    public async Task GhiSoToken_NhieuLuotLienTiep_CongDungTong_TuMienPhiSangTokenNap()
    {
        var nguoi = await _app.NguoiMoiAsync();
        await Dot55.VoiTokenServiceAsync(_app, t => t.GrantAsync(_app.Mau.Admin.Id, nguoi.UserId, 10_000, null, DateTime.UtcNow));
        var ghi = _app.Factory.Services.GetRequiredService<IAiUsageRecorder>();
        using (AiBilling.Begin(nguoi.UserId, "Quiz"))
            for (var i = 0; i < 21; i++) await ghi.RecordAsync(new AiUsage(4_000, 1_000));   // 105.000 token

        var vi = await Dot55.ViAsync(_app, nguoi.UserId);
        Assert.Equal(100_000, vi!.WindowUsed);                    // miễn phí trước
        Assert.Equal(5_000, vi.PaidBalance);                      // 5.000 còn lại lấy từ token nạp
        Assert.Equal(105_000, vi.LifetimeUsed);
    }

    // ── Thanh toán mô phỏng ─────────────────────────────────────────────────────────────────────────────────────────

    private static Guid MaDonTuDuongDan(HttpResponseMessage res)
    {
        var duong = res.Headers.Location!.OriginalString;
        Assert.StartsWith("/token/simulate/", duong);
        return Guid.Parse(duong["/token/simulate/".Length..]);
    }

    [Fact]
    public async Task NapMoPhong_CongDungMotLan_DuBamHaiLan()
    {
        var nguoi = await _app.NguoiMoiAsync();
        var mua = await nguoi.PostFormAsync("/token/buy", new[] { new KeyValuePair<string, string>("package", "nho") });
        Assert.Equal(HttpStatusCode.Redirect, mua.StatusCode);
        var maDon = MaDonTuDuongDan(mua);

        var (ma, trang) = await nguoi.GetTextAsync($"/token/simulate/{maDon}");
        Assert.Equal(200, ma);
        Assert.Contains("MÔ PHỎNG", WebUtility.HtmlDecode(trang));

        var tra = new[] { new KeyValuePair<string, string>("choice", "pay") };
        Assert.Equal($"/token/order/{maDon}", (await nguoi.PostFormAsync($"/token/simulate/{maDon}", tra)).Headers.Location!.OriginalString);
        await nguoi.PostFormAsync($"/token/simulate/{maDon}", tra);       // bấm lại: đơn đã xử lý, không cộng nữa

        var vi = await Dot55.ViAsync(_app, nguoi.UserId);
        Assert.Equal(200_000, vi!.PaidBalance);
        Assert.Equal(200_000, vi.LifetimePurchased);
        var don = await _app.DocCsdlAsync(db => db.TokenTopUpOrders.AsNoTracking().SingleAsync(o => o.Id == maDon));
        Assert.Equal(TopUpStatus.Paid, don.Status);
        Assert.Equal(TokenService.ProviderSimulated, don.Provider);

        var (_, ketQua) = await nguoi.GetTextAsync($"/token/order/{maDon}");
        Assert.Contains("Nạp token thành công", WebUtility.HtmlDecode(ketQua));
    }

    [Fact]
    public async Task NapMoPhong_Huy_KhongCongToken()
    {
        var nguoi = await _app.NguoiMoiAsync();
        var maDon = MaDonTuDuongDan(await nguoi.PostFormAsync("/token/buy", new[] { new KeyValuePair<string, string>("package", "vua") }));
        await nguoi.PostFormAsync($"/token/simulate/{maDon}", new[] { new KeyValuePair<string, string>("choice", "cancel") });
        Assert.Null(await Dot55.ViAsync(_app, nguoi.UserId));
        var don = await _app.DocCsdlAsync(db => db.TokenTopUpOrders.AsNoTracking().SingleAsync(o => o.Id == maDon));
        Assert.Equal(TopUpStatus.Cancelled, don.Status);
    }

    [Fact]
    public async Task DonCuaNguoiKhac_404_KhongHoanTatHoDuoc()
    {
        var chu = await _app.NguoiMoiAsync();
        var maDon = MaDonTuDuongDan(await chu.PostFormAsync("/token/buy", new[] { new KeyValuePair<string, string>("package", "lon") }));
        var ke = await _app.NguoiMoiAsync();

        Assert.Equal(HttpStatusCode.NotFound, (await ke.GetAsync($"/token/simulate/{maDon}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await ke.GetAsync($"/token/order/{maDon}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound,
            (await ke.PostFormAsync($"/token/simulate/{maDon}", new[] { new KeyValuePair<string, string>("choice", "pay") })).StatusCode);
        Assert.Null(await Dot55.ViAsync(_app, chu.UserId));
        Assert.Null(await Dot55.ViAsync(_app, ke.UserId));
    }

    [Fact]
    public async Task GoiKhongTonTai_BaoLoi_KhongTaoDon()
    {
        var nguoi = await _app.NguoiMoiAsync();
        var res = await nguoi.PostFormAsync("/token/buy", new[] { new KeyValuePair<string, string>("package", "khong-co") });
        Assert.Equal("/token", res.Headers.Location!.OriginalString);
        Assert.Equal(0, await _app.DocCsdlAsync(db => db.TokenTopUpOrders.CountAsync(o => o.UserId == nguoi.UserId)));
    }

    [Fact]
    public async Task QuaNhieuDonDangCho_BiChanTaoThem()
    {
        var nguoi = await _app.NguoiMoiAsync();
        var bayGio = DateTime.UtcNow;
        for (var i = 0; i < TokenService.MaxPendingOrders; i++)
            Assert.True((await Dot55.VoiTokenServiceAsync(_app, t => t.CreateOrderAsync(nguoi.UserId, "nho", TokenService.ProviderSimulated, bayGio))).IsSuccess);
        var thua = await Dot55.VoiTokenServiceAsync(_app, t => t.CreateOrderAsync(nguoi.UserId, "nho", TokenService.ProviderSimulated, bayGio));
        Assert.False(thua.IsSuccess);
        Assert.Equal(429, thua.StatusCode);
    }

    // ── Xác nhận VNPay ở tầng dịch vụ (cùng mã IPN và trang quay về dùng) ───────────────────────────────────────────

    [Fact]
    public async Task XacNhanVnPay_ThanhCong_CongMotLan_LanSauTra02()
    {
        var nguoi = await _app.NguoiMoiAsync();
        var don = (await Dot55.VoiTokenServiceAsync(_app, t => t.CreateOrderAsync(nguoi.UserId, "vua", TokenService.ProviderVnPay, DateTime.UtcNow))).Data!;
        var phanHoi = Dot55.PhanHoiVnPay(don.TxnRef, don.AmountVnd);

        var lan1 = await Dot55.VoiTokenServiceAsync(_app, t => t.ConfirmVnPayAsync(phanHoi, Dot55.Secret, DateTime.UtcNow));
        var lan2 = await Dot55.VoiTokenServiceAsync(_app, t => t.ConfirmVnPayAsync(phanHoi, Dot55.Secret, DateTime.UtcNow));
        Assert.Equal(VnPayIpnCode.Confirmed, lan1.RspCode);
        Assert.True(lan1.CreditedNow);
        Assert.Equal(VnPayIpnCode.AlreadyConfirmed, lan2.RspCode);
        Assert.False(lan2.CreditedNow);

        var vi = await Dot55.ViAsync(_app, nguoi.UserId);
        Assert.Equal(500_000, vi!.PaidBalance);
        var luu = await _app.DocCsdlAsync(db => db.TokenTopUpOrders.AsNoTracking().SingleAsync(o => o.Id == don.Id));
        Assert.Equal(TopUpStatus.Paid, luu.Status);
        Assert.Equal("14753360", luu.ProviderTransactionNo);
        Assert.Equal("NCB", luu.BankCode);
    }

    [Fact]
    public async Task XacNhanVnPay_SaiChuKy_SaiSoTien_KhongCoDon_KhongCongGi()
    {
        var nguoi = await _app.NguoiMoiAsync();
        var don = (await Dot55.VoiTokenServiceAsync(_app, t => t.CreateOrderAsync(nguoi.UserId, "nho", TokenService.ProviderVnPay, DateTime.UtcNow))).Data!;

        var saiKhoa = Dot55.PhanHoiVnPay(don.TxnRef, don.AmountVnd, secret: "KHOA-CUA-KE-GIA-MAO");
        var saiTien = Dot55.PhanHoiVnPay(don.TxnRef, 1_000_000);                // chữ ký đúng nhưng số tiền khác đơn
        var khongCo = Dot55.PhanHoiVnPay("9999999999999999", don.AmountVnd);

        Assert.Equal(VnPayIpnCode.InvalidSignature, (await Dot55.VoiTokenServiceAsync(_app, t => t.ConfirmVnPayAsync(saiKhoa, Dot55.Secret, DateTime.UtcNow))).RspCode);
        Assert.Equal(VnPayIpnCode.InvalidAmount, (await Dot55.VoiTokenServiceAsync(_app, t => t.ConfirmVnPayAsync(saiTien, Dot55.Secret, DateTime.UtcNow))).RspCode);
        Assert.Equal(VnPayIpnCode.OrderNotFound, (await Dot55.VoiTokenServiceAsync(_app, t => t.ConfirmVnPayAsync(khongCo, Dot55.Secret, DateTime.UtcNow))).RspCode);
        Assert.Null(await Dot55.ViAsync(_app, nguoi.UserId));
        Assert.Equal(TopUpStatus.Pending, (await _app.DocCsdlAsync(db => db.TokenTopUpOrders.AsNoTracking().SingleAsync(o => o.Id == don.Id))).Status);
    }

    [Fact]
    public async Task XacNhanVnPay_NguoiDungHuy_DonHuy_TraConfirm_KhongCong()
    {
        var nguoi = await _app.NguoiMoiAsync();
        var don = (await Dot55.VoiTokenServiceAsync(_app, t => t.CreateOrderAsync(nguoi.UserId, "nho", TokenService.ProviderVnPay, DateTime.UtcNow))).Data!;
        var kq = await Dot55.VoiTokenServiceAsync(_app, t => t.ConfirmVnPayAsync(Dot55.PhanHoiVnPay(don.TxnRef, don.AmountVnd, "24", "02"), Dot55.Secret, DateTime.UtcNow));
        Assert.Equal(VnPayIpnCode.Confirmed, kq.RspCode);          // VNPay chờ 00 sau khi Zenith đã ghi trạng thái, kể cả thất bại
        Assert.False(kq.CreditedNow);
        Assert.Equal(TopUpStatus.Cancelled, (await _app.DocCsdlAsync(db => db.TokenTopUpOrders.AsNoTracking().SingleAsync(o => o.Id == don.Id))).Status);
        Assert.Null(await Dot55.ViAsync(_app, nguoi.UserId));
    }

    [Fact]
    public async Task XacNhanVnPay_KhongNhanDonMoPhong()
    {
        var nguoi = await _app.NguoiMoiAsync();
        var don = (await Dot55.VoiTokenServiceAsync(_app, t => t.CreateOrderAsync(nguoi.UserId, "nho", TokenService.ProviderSimulated, DateTime.UtcNow))).Data!;
        var kq = await Dot55.VoiTokenServiceAsync(_app, t => t.ConfirmVnPayAsync(Dot55.PhanHoiVnPay(don.TxnRef, don.AmountVnd), Dot55.Secret, DateTime.UtcNow));
        Assert.Equal(VnPayIpnCode.OrderNotFound, kq.RspCode);
    }

    [Fact]
    public async Task IpnVaTrangQuayVe_ChuaCauHinhVnPay_KhongDangNhap_KhongLoi()
    {
        var ipn = await Dot54.VoDanhAsync(_app, HttpMethod.Get, "/token/vnpay-ipn?" + Dot55.TruyVan(Dot55.PhanHoiVnPay("1", 10_000)));
        Assert.Equal(HttpStatusCode.OK, ipn.StatusCode);
        Assert.Equal("99", (await Dot55.JsonAsync(ipn)).GetProperty("RspCode").GetString());

        var veTrang = await Dot54.VoDanhAsync(_app, HttpMethod.Get, "/token/vnpay-return?vnp_TxnRef=1");
        Assert.Equal(HttpStatusCode.OK, veTrang.StatusCode);
        Assert.Contains("Không xác nhận được giao dịch", WebUtility.HtmlDecode(await veTrang.Content.ReadAsStringAsync()));
    }

    // ── Quản trị ────────────────────────────────────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task Admin_TangTokenTheoEmail_CoDauVetDon_TrangHienSoLieu()
    {
        var nguoi = await _app.NguoiMoiAsync();
        var email = await _app.DocCsdlAsync(db => db.Users.Where(u => u.Id == nguoi.UserId).Select(u => u.Email).SingleAsync());
        var admin = _app.DangNhapAdmin();
        var res = await admin.PostFormAsync("/admin/tokens/grant", new[]
        {
            new KeyValuePair<string, string>("email", email), new("tokens", "123000"), new("note", "Thưởng thi tốt")
        });
        Assert.Equal("/admin/tokens", res.Headers.Location!.OriginalString);
        Assert.Equal(123_000, (await Dot55.ViAsync(_app, nguoi.UserId))!.PaidBalance);
        var don = await _app.DocCsdlAsync(db => db.TokenTopUpOrders.AsNoTracking().SingleAsync(o => o.UserId == nguoi.UserId));
        Assert.Equal(TokenService.ProviderAdmin, don.Provider);
        Assert.Equal(_app.Mau.Admin.Id, don.CreatedByAdminId);
        Assert.Equal("Thưởng thi tốt", don.Note);

        var (ma, trang) = await admin.GetTextAsync("/admin/tokens");
        Assert.Equal(200, ma);
        Assert.Contains(email, trang);
        Assert.Contains("/token/vnpay-ipn", trang);
    }

    [Fact]
    public async Task Admin_TangSoTokenNgoaiKhoang_BiTuChoi()
    {
        var nguoi = await _app.NguoiMoiAsync();
        var kq = await Dot55.VoiTokenServiceAsync(_app, t => t.GrantAsync(_app.Mau.Admin.Id, nguoi.UserId, 0, null, DateTime.UtcNow));
        Assert.False(kq.IsSuccess);
        Assert.Null(await Dot55.ViAsync(_app, nguoi.UserId));
    }

    [Fact]
    public async Task Admin_DatLaiMienPhi_KhongDungTokenNap()
    {
        var nguoi = await _app.NguoiMoiAsync();
        await Dot55.VoiTokenServiceAsync(_app, t => t.GrantAsync(_app.Mau.Admin.Id, nguoi.UserId, 7_000, null, DateTime.UtcNow));
        await Dot55.VoiTokenServiceAsync(_app, t => t.SetFreeUsageAsync(nguoi.UserId, exhaust: true, DateTime.UtcNow));
        await Dot55.VoiTokenServiceAsync(_app, t => t.SetFreeUsageAsync(nguoi.UserId, exhaust: false, DateTime.UtcNow));
        var vi = await Dot55.ViAsync(_app, nguoi.UserId);
        Assert.Equal(0, vi!.WindowUsed);
        Assert.Equal(7_000, vi.PaidBalance);
    }
}

/// <summary>🆕 (2026-12-17, đợt 55) Luồng VNPay qua HTTP trên ứng dụng có khoá thử.</summary>
[Collection(UngDungVnPayCollection.Ten)]
public class HoiQuyDot55VnPayTests
{
    private readonly UngDungVnPayFixture _app;
    public HoiQuyDot55VnPayTests(UngDungVnPayFixture app) => _app = app;

    private async Task<(PhienDangNhap Nguoi, string TxnRef, long Tien, Uri Url)> MuaAsync(string goi)
    {
        var nguoi = await _app.NguoiMoiAsync();
        var res = await nguoi.PostFormAsync("/token/buy", new[] { new KeyValuePair<string, string>("package", goi) });
        Assert.Equal(HttpStatusCode.Redirect, res.StatusCode);
        var url = res.Headers.Location!;
        var q = url.Query.TrimStart('?').Split('&').Select(p => p.Split('=', 2))
            .ToDictionary(p => WebUtility.UrlDecode(p[0]), p => WebUtility.UrlDecode(p[1]));
        return (nguoi, q["vnp_TxnRef"], long.Parse(q["vnp_Amount"]) / 100, url);
    }

    [Fact]
    public async Task Nap_ChuyenSangVnPay_UrlDaKyDung()
    {
        var (_, txn, tien, url) = await MuaAsync("vua");
        Assert.Equal("https://sandbox.vnpaytest.vn/paymentv2/vpcpay.html", url.GetLeftPart(UriPartial.Path));
        Assert.Equal(20_000, tien);
        Assert.Equal(16, txn.Length);
        var truong = url.Query.TrimStart('?').Split('&').Select(p => p.Split('=', 2))
            .Select(p => new KeyValuePair<string, string>(WebUtility.UrlDecode(p[0]), WebUtility.UrlDecode(p[1])));
        Assert.True(VnPay.VerifySignature(truong, UngDungVnPayFixture.Cfg.HashSecret));
    }

    [Fact]
    public async Task Ipn_CongToken_LanHaiTra02_TrangQuayVeVoDanhHienThanhCong()
    {
        var (nguoi, txn, tien, _) = await MuaAsync("nho");
        var truyVan = Dot55.TruyVan(Dot55.PhanHoiVnPay(txn, tien));

        var lan1 = await Dot54.VoDanhAsync(_app, HttpMethod.Get, "/token/vnpay-ipn?" + truyVan);
        Assert.Equal("00", (await Dot55.JsonAsync(lan1)).GetProperty("RspCode").GetString());
        var lan2 = await Dot54.VoDanhAsync(_app, HttpMethod.Get, "/token/vnpay-ipn?" + truyVan);
        Assert.Equal("02", (await Dot55.JsonAsync(lan2)).GetProperty("RspCode").GetString());
        Assert.Equal(200_000, (await Dot55.ViAsync(_app, nguoi.UserId))!.PaidBalance);

        // Quay về từ VNPay: không cookie (SameSite=Strict) — trang vẫn mở, vẫn đúng, và không cộng lần nữa.
        var ve = await Dot54.VoDanhAsync(_app, HttpMethod.Get, "/token/vnpay-return?" + truyVan);
        Assert.Equal(HttpStatusCode.OK, ve.StatusCode);
        Assert.Contains("Nạp token thành công", WebUtility.HtmlDecode(await ve.Content.ReadAsStringAsync()));
        Assert.Equal(200_000, (await Dot55.ViAsync(_app, nguoi.UserId))!.PaidBalance);
    }

    [Fact]
    public async Task TrangQuayVe_CongThayIpn_KhiIpnChuaToi()
    {
        var (nguoi, txn, tien, _) = await MuaAsync("lon");
        var ve = await Dot54.VoDanhAsync(_app, HttpMethod.Get, "/token/vnpay-return?" + Dot55.TruyVan(Dot55.PhanHoiVnPay(txn, tien)));
        Assert.Contains("Token đã được cộng", WebUtility.HtmlDecode(await ve.Content.ReadAsStringAsync()));
        Assert.Equal(1_500_000, (await Dot55.ViAsync(_app, nguoi.UserId))!.PaidBalance);
    }

    [Fact]
    public async Task Ipn_ChuKyGia_Tra97()
    {
        var (nguoi, txn, tien, _) = await MuaAsync("nho");
        var res = await Dot54.VoDanhAsync(_app, HttpMethod.Get, "/token/vnpay-ipn?" + Dot55.TruyVan(Dot55.PhanHoiVnPay(txn, tien, secret: "gia-mao")));
        Assert.Equal("97", (await Dot55.JsonAsync(res)).GetProperty("RspCode").GetString());
        Assert.Null(await Dot55.ViAsync(_app, nguoi.UserId));
    }

    [Fact]
    public async Task Csp_ChoFormGuiToiDungGocVnPay()
    {
        var res = await (await _app.NguoiMoiAsync()).GetAsync("/token");
        var csp = res.Headers.GetValues("Content-Security-Policy").Single();
        Assert.Contains("form-action 'self' https://sandbox.vnpaytest.vn;", csp);
    }
}

/// <summary>
/// 🆕 (2026-12-17, đợt 55) GeminiAiService báo số token thật (khối "usage" của OpenRouter) — cả phản hồi thường lẫn khung SSE
/// cuối của luồng — và ƯỚC LƯỢNG khi không có. Dùng HttpMessageHandler giả: không gọi mạng.
/// </summary>
public class HoiQuyDot55AiUsageTests
{
    private sealed class GhiLai : IAiUsageRecorder
    {
        public List<AiUsage> Ds { get; } = new();
        public Task RecordAsync(AiUsage usage, CancellationToken ct = default) { lock (Ds) Ds.Add(usage); return Task.CompletedTask; }
    }

    private sealed class TraLoiGia : HttpMessageHandler
    {
        private readonly Queue<(string Than, string Loai)> _ds;
        public TraLoiGia(params (string Than, string Loai)[] ds) => _ds = new(ds);
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            var (than, loai) = _ds.Count > 1 ? _ds.Dequeue() : _ds.Peek();
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(than, Encoding.UTF8, loai) });
        }
    }

    private sealed class NhaMayGia : IHttpClientFactory
    {
        private readonly HttpMessageHandler _h;
        public NhaMayGia(HttpMessageHandler h) => _h = h;
        public HttpClient CreateClient(string name) => new(_h, disposeHandler: false) { BaseAddress = new Uri("https://openrouter.ai/api/v1/") };
    }

    private static (GeminiAiService Ai, GhiLai Ghi) Dung(params (string, string)[] phanHoi)
    {
        var cfg = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["Gemini:ApiKey"] = "sk-test" }).Build();
        var ghi = new GhiLai();
        return (new GeminiAiService(cfg, NullLogger<GeminiAiService>.Instance, new NhaMayGia(new TraLoiGia(phanHoi)), ghi), ghi);
    }

    [Fact]
    public async Task PhanHoiThuong_BaoDungUsage()
    {
        var (ai, ghi) = Dung(("{\"choices\":[{\"message\":{\"content\":\"Xin chào\"}}],\"usage\":{\"prompt_tokens\":120,\"completion_tokens\":30,\"total_tokens\":150}}", "application/json"));
        Assert.Equal("Xin chào", await ai.GenerateTextAsync("câu hỏi"));
        var u = Assert.Single(ghi.Ds);
        Assert.Equal(new AiUsage(120, 30), u);
    }

    [Fact]
    public async Task PhanHoiThieuUsage_UocLuong_DanhDau()
    {
        var (ai, ghi) = Dung(("{\"choices\":[{\"message\":{\"content\":\"Xin chào\"}}]}", "application/json"));
        await ai.GenerateTextAsync(new string('a', 300), "hệ thống");
        var u = Assert.Single(ghi.Ds);
        Assert.True(u.Estimated);
        Assert.True(u.PromptTokens >= 100);                       // 300 + 8 ký tự prompt ⇒ ~103 token
    }

    [Fact]
    public async Task Luong_DocUsageOKhungCuoi()
    {
        var sse = "data: {\"choices\":[{\"delta\":{\"content\":\"Xin\"}}]}\n\n"
                + "data: {\"choices\":[{\"delta\":{\"content\":\" chào\"}}]}\n\n"
                + ": OPENROUTER PROCESSING\n\n"
                + "data: {\"choices\":[{\"delta\":{}}],\"usage\":{\"prompt_tokens\":50,\"completion_tokens\":5,\"total_tokens\":55}}\n\n"
                + "data: [DONE]\n\n";
        var (ai, ghi) = Dung((sse, "text/event-stream"));
        var chu = new StringBuilder();
        await foreach (var d in ai.GenerateTextStreamAsync("câu hỏi")) chu.Append(d);
        Assert.Equal("Xin chào", chu.ToString());
        Assert.Equal(new AiUsage(50, 5), Assert.Single(ghi.Ds));
    }

    [Fact]
    public async Task Luong_BenDocDungGiuaChung_VanGhiUocLuong()
    {
        var sse = "data: {\"choices\":[{\"delta\":{\"content\":\"Một đoạn trả lời dài\"}}]}\n\n"
                + "data: {\"choices\":[{\"delta\":{\"content\":\" và còn nữa\"}}]}\n\n";
        var (ai, ghi) = Dung((sse, "text/event-stream"));
        await foreach (var _ in ai.GenerateTextStreamAsync("câu hỏi")) break;   // người dùng đóng tab sau mẩu đầu
        var u = Assert.Single(ghi.Ds);
        Assert.True(u.Estimated);
        Assert.True(u.CompletionTokens > 0);
    }

    [Fact]
    public async Task CheDoJson_LanThuHongVanBiTinh_MoiLanThuMotDong()
    {
        var (ai, ghi) = Dung(
            ("{\"choices\":[{\"message\":{\"content\":\"khong phai json\"}}],\"usage\":{\"prompt_tokens\":10,\"completion_tokens\":2}}", "application/json"),
            ("{\"choices\":[{\"message\":{\"content\":\"{\\\"flashcards\\\":[]}\"}}],\"usage\":{\"prompt_tokens\":11,\"completion_tokens\":3}}", "application/json"));
        await ai.GenerateFlashcardsJsonAsync("nội dung", 3);
        Assert.Equal(new[] { new AiUsage(10, 2), new AiUsage(11, 3) }, ghi.Ds);
    }
}
