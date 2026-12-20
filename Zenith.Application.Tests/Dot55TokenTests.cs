using System.Net;
using Xunit;
using Zenith.Application.Common;
using Zenith.Application.Features.Tokens;

namespace Zenith.Application.Tests;

/// <summary>
/// 🆕 (2026-12-17, đợt 55) Ví token: luật phiên 4 giờ / tuần / token nạp (TokenBudget), danh mục gói và câu thông báo
/// (TokenCatalog), ký và kiểm chữ ký VNPay (VnPay). Các chữ ký mong đợi được tính ĐỘC LẬP bằng Python (hmac + hashlib,
/// mã hoá quote_plus giữ "-_.!*()" như WebUtility.UrlEncode) — test so với con số ngoài, không so mã với chính nó.
/// </summary>
public class Dot55TokenTests
{
    // Thứ Năm 17/12/2026 10:00 giờ Việt Nam.
    private static readonly DateTime Now = new(2026, 12, 17, 3, 0, 0, DateTimeKind.Utc);
    private static readonly TokenLimits L = new(100_000, 500_000, 4, 2_000);

    // ── Mốc tuần ────────────────────────────────────────────────────────────────────────────────────────────────────

    [Theory]
    [InlineData(2026, 12, 17, 3, 0)]     // thứ Năm 10:00 VN
    [InlineData(2026, 12, 13, 17, 0)]    // đúng 00:00 thứ Hai 14/12 VN
    [InlineData(2026, 12, 20, 16, 59)]   // 23:59 Chủ nhật 20/12 VN — vẫn tuần cũ
    public void WeekStartUtc_LaMuoiGioToiChuNhatUtc_CuaTuanHienTai(int y, int m, int d, int h, int mi)
        => Assert.Equal(new DateTime(2026, 12, 13, 17, 0, 0, DateTimeKind.Utc),
            TokenBudget.WeekStartUtc(new DateTime(y, m, d, h, mi, 0, DateTimeKind.Utc)));

    [Fact]
    public void WeekStartUtc_SangThuHaiVietNam_LaTuanMoi()
        => Assert.Equal(new DateTime(2026, 12, 20, 17, 0, 0, DateTimeKind.Utc),
            TokenBudget.WeekStartUtc(new DateTime(2026, 12, 20, 17, 0, 0, DateTimeKind.Utc)));

    // ── Đánh giá ví ─────────────────────────────────────────────────────────────────────────────────────────────────

    [Fact]
    public void ViRong_DuMienPhiCuaPhien_ChuaCoPhien()
    {
        var s = TokenBudget.Evaluate(default, L, Now);
        Assert.Equal(100_000, s.FreeAvailable);
        Assert.Equal(100_000, s.Available);
        Assert.True(s.CanStart);
        Assert.Null(s.WindowResetsAtUtc);              // phiên chỉ bắt đầu ở lượt AI đầu tiên
        Assert.Equal(new DateTime(2026, 12, 20, 17, 0, 0, DateTimeKind.Utc), s.WeekResetsAtUtc);
        Assert.Equal(TokenBlock.None, s.Block);
    }

    [Fact]
    public void LuotDauTien_MoPhienTaiThoiDiemDo()
    {
        var tru = TokenBudget.Charge(default, L, 3_000, Now);
        Assert.Equal(Now, tru.After.WindowStartedAtUtc);
        Assert.Equal(3_000, tru.After.WindowUsed);
        Assert.Equal(3_000, tru.After.WeekUsed);
        Assert.Equal(3_000, tru.FromFree);
        Assert.Equal(0, tru.FromPaid);

        var s = TokenBudget.Evaluate(tru.After, L, Now.AddMinutes(30));
        Assert.Equal(Now.AddHours(4), s.WindowResetsAtUtc);
        Assert.Equal(97_000, s.FreeAvailable);
    }

    [Fact]
    public void HetBonGio_PhienHoiDay_NhungTuanVanGiu()
    {
        var sau = TokenBudget.Charge(default, L, 60_000, Now).After;
        var s = TokenBudget.Evaluate(sau, L, Now.AddHours(4));      // đúng mốc hết phiên
        Assert.Equal(0, s.WindowUsed);
        Assert.Null(s.WindowResetsAtUtc);
        Assert.Equal(60_000, s.WeekUsed);
        Assert.Equal(100_000, s.FreeAvailable);

        // Lượt kế tiếp mở phiên MỚI tính từ lúc đó.
        var tiep = TokenBudget.Charge(sau, L, 1_000, Now.AddHours(5));
        Assert.Equal(Now.AddHours(5), tiep.After.WindowStartedAtUtc);
        Assert.Equal(1_000, tiep.After.WindowUsed);
        Assert.Equal(61_000, tiep.After.WeekUsed);
    }

    [Fact]
    public void HetPhien_ChanVaNoiDungGioHoi()
    {
        var sau = TokenBudget.Charge(default, L, 100_000, Now).After;
        var s = TokenBudget.Evaluate(sau, L, Now.AddHours(1));
        Assert.False(s.CanStart);
        Assert.Equal(TokenBlock.Window, s.Block);
        Assert.Equal(100, s.WindowPercentUsed);
        var cau = TokenCatalog.BlockedMessage(s, Now.AddHours(1));
        Assert.Contains("phiên 4 giờ", cau);
        Assert.Contains("14:00 hôm nay", cau);                       // 10:00 + 4 giờ, giờ Việt Nam
        Assert.Contains("/token", cau);
    }

    [Fact]
    public void TuanConDuoiNguongToiThieu_ChanVoiLyDoTuan_DuPhienConNhieu()
    {
        var dauTuan = TokenBudget.WeekStartUtc(Now);
        var vi = new WalletState(0, null, 0, dauTuan, 499_000);       // tuần còn 1.000 < MinToStart 2.000
        var s = TokenBudget.Evaluate(vi, L, Now);
        Assert.Equal(1_000, s.FreeAvailable);
        Assert.False(s.CanStart);
        Assert.Equal(TokenBlock.Week, s.Block);
        Assert.Contains("00:00 thứ Hai 21/12", TokenCatalog.BlockedMessage(s, Now));
    }

    [Fact]
    public void SangTuanMoi_BoDemTuanVe0()
    {
        var vi = new WalletState(0, null, 0, TokenBudget.WeekStartUtc(Now), 500_000);
        var tuanSau = Now.AddDays(7);
        Assert.True(TokenBudget.Evaluate(vi, L, tuanSau).CanStart);
        var tru = TokenBudget.Charge(vi, L, 1_000, tuanSau);
        Assert.Equal(TokenBudget.WeekStartUtc(tuanSau), tru.After.WeekStartUtc);
        Assert.Equal(1_000, tru.After.WeekUsed);
    }

    [Fact]
    public void TokenNap_ChiBiTruSauMienPhi()
    {
        var vi = new WalletState(10_000, Now, 99_000, TokenBudget.WeekStartUtc(Now), 99_000);   // phiên còn 1.000
        var tru = TokenBudget.Charge(vi, L, 3_000, Now.AddMinutes(5));
        Assert.Equal(1_000, tru.FromFree);
        Assert.Equal(2_000, tru.FromPaid);
        Assert.Equal(0, tru.Overshoot);
        Assert.Equal(8_000, tru.After.Paid);
        Assert.Equal(100_000, tru.After.WindowUsed);
    }

    [Fact]
    public void HetMienPhi_CoTokenNap_VanBatDauDuoc()
    {
        var vi = new WalletState(5_000, Now, 100_000, TokenBudget.WeekStartUtc(Now), 100_000);
        var s = TokenBudget.Evaluate(vi, L, Now.AddMinutes(1));
        Assert.Equal(0, s.FreeAvailable);
        Assert.Equal(5_000, s.Available);
        Assert.True(s.CanStart);
    }

    [Fact]
    public void PhanVuot_KhongLamTokenNapAm_MaCongVaoPhienVaTuan()
    {
        var vi = new WalletState(1_000, Now, 99_500, TokenBudget.WeekStartUtc(Now), 99_500);   // còn 500 miễn phí + 1.000 nạp
        var tru = TokenBudget.Charge(vi, L, 8_000, Now.AddMinutes(1));
        Assert.Equal(500, tru.FromFree);
        Assert.Equal(1_000, tru.FromPaid);
        Assert.Equal(6_500, tru.Overshoot);
        Assert.Equal(0, tru.After.Paid);
        Assert.Equal(106_500, tru.After.WindowUsed);                   // vượt trần, "xoá nợ" khi phiên hồi
        Assert.Equal(106_500, tru.After.WeekUsed);
        Assert.False(TokenBudget.Evaluate(tru.After, L, Now.AddMinutes(2)).CanStart);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-5)]
    public void TruKhongHoacAm_KhongDoiGi(long tokens)
    {
        var vi = new WalletState(10, Now, 5, TokenBudget.WeekStartUtc(Now), 5);
        var tru = TokenBudget.Charge(vi, L, tokens, Now);
        Assert.Equal(vi, tru.After);
        Assert.Equal(0, tru.FromFree + tru.FromPaid + tru.Overshoot);
    }

    [Fact]
    public void Credit_CongTokenNap_BoQuaSoKhongDuong()
    {
        var vi = new WalletState(100, null, 0, null, 0);
        Assert.Equal(300, TokenBudget.Credit(vi, 200).Paid);
        Assert.Equal(100, TokenBudget.Credit(vi, 0).Paid);
        Assert.Equal(100, TokenBudget.Credit(vi, -50).Paid);
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(1, 1)]
    [InlineData(3, 1)]
    [InlineData(4, 2)]
    [InlineData(3_000, 1_000)]
    public void EstimateTokens_KhoangBaKyTuMotToken(long kyTu, int token)
        => Assert.Equal(token, TokenBudget.EstimateTokens(kyTu));

    [Fact]
    public void FromConfig_GiaTriHong_VeMacDinh_GioPhienBiKep()
    {
        var l = TokenLimits.FromConfig("abc", "-1", "0", null);
        Assert.Equal(TokenLimits.DefaultWindowTokens, l.WindowTokens);
        Assert.Equal(TokenLimits.DefaultWeekTokens, l.WeekTokens);
        Assert.Equal(1, l.WindowHours);
        Assert.Equal(TokenLimits.DefaultMinToStart, l.MinToStart);
        Assert.Equal(24, TokenLimits.FromConfig(null, null, "100", null).WindowHours);
        Assert.Equal(50_000, TokenLimits.FromConfig("50000", null, null, null).WindowTokens);
    }

    [Fact]
    public void HanMucBangKhong_ChiConTokenNap()
    {
        var l = new TokenLimits(0, 0, 4, 2_000);
        Assert.False(TokenBudget.Evaluate(default, l, Now).CanStart);
        Assert.True(TokenBudget.Evaluate(new WalletState(5_000, null, 0, null, 0), l, Now).CanStart);
        Assert.Equal(100, TokenBudget.Evaluate(default, l, Now).WindowPercentUsed);
    }

    // ── Danh mục, định dạng ─────────────────────────────────────────────────────────────────────────────────────────

    [Fact]
    public void ParsePackages_BoGoiHong_TrungMa_GiaNgoaiKhoang()
    {
        var ds = TokenCatalog.ParsePackages("a:Gói A:10000:200000; b:Gói B:1000:5; a:Trùng:20000:1; C:Hoa:20000:1; d:Gói D:20000:500000; sai");
        Assert.Equal(new[] { "a", "d" }, ds.Select(p => p.Code));
        Assert.Equal(200_000, ds[0].Tokens);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("x:y")]
    public void ParsePackages_KhongConGoiHopLe_DungMacDinh(string? cauHinh)
        => Assert.Same(TokenCatalog.DefaultPackages, TokenCatalog.ParsePackages(cauHinh));

    [Fact]
    public void GoiMacDinh_NamTrongKhoangVnPayNhan()
        => Assert.All(TokenCatalog.DefaultPackages, p =>
        {
            Assert.InRange(p.AmountVnd, TokenCatalog.MinAmountVnd, TokenCatalog.MaxAmountVnd);
            Assert.True(TokenCatalog.IsValidCode(p.Code));
        });

    [Theory]
    [InlineData(-3, "0")]
    [InlineData(980, "980")]
    [InlineData(9_550, "9,5k")]
    [InlineData(76_550, "76k")]
    [InlineData(1_550_000, "1,5M")]
    public void Compact_SoGonKieuVietNam(long n, string mongDoi) => Assert.Equal(mongDoi, TokenCatalog.Compact(n));

    [Fact]
    public void Number_Money_KieuVietNam()
    {
        Assert.Equal("76.550", TokenCatalog.Number(76_550));
        Assert.Equal("20.000đ", TokenCatalog.Money(20_000));
    }

    [Fact]
    public void FeatureLabel_MaLaHienKhac_KhongInMaKyThuat()
    {
        Assert.Equal("Hỏi đáp tài liệu", TokenCatalog.FeatureLabel("Chat"));
        Assert.Equal("Xử lý tài liệu tải lên", TokenCatalog.FeatureLabel(TokenCatalog.FeatureDocumentProcessing));
        Assert.Equal("Khác", TokenCatalog.FeatureLabel("ControllerMoi"));
        Assert.Equal("Khác", TokenCatalog.FeatureLabel(null));
    }

    [Fact]
    public void ResetLabel_HomNay_NgayMai_NgayKhac()
    {
        Assert.Equal("14:00 hôm nay", TokenCatalog.ResetLabel(Now.AddHours(4), Now));
        Assert.Equal("10:00 ngày mai", TokenCatalog.ResetLabel(Now.AddDays(1), Now));
        Assert.Equal("00:00 thứ Hai 21/12", TokenCatalog.ResetLabel(new DateTime(2026, 12, 20, 17, 0, 0, DateTimeKind.Utc), Now));
    }

    // ── VNPay ───────────────────────────────────────────────────────────────────────────────────────────────────────

    private static readonly VnPayConfig Cfg = new("ZENITH01", "TESTSECRET1234567890", VnPayConfig.SandboxUrl);

    [Fact]
    public void HmacSha512_KhopPython()
        => Assert.Equal(
            "6d5837fc30557354256cf3e67278c01615f21062d2260d9a2f91558876b55773d966b4b6dd658aef822aef13208f830c249d11651a5f898e69c0577a3cd7a2c6",
            VnPay.HmacSha512Hex("SECRET", "a=1&b=2"));

    [Fact]
    public void BuildPaymentUrl_ChuoiKyVaChuKyKhopPython()
    {
        var url = VnPay.BuildPaymentUrl(Cfg, new VnPayRequest("2612171000001234", 20_000,
            "Nạp 500.000 token Zenith – đơn 2612171000001234", "https://zenith-fnon.onrender.com/token/vnpay-return",
            "113.161.1.2", new DateTime(2026, 12, 17, 10, 0, 0)));

        Assert.StartsWith(VnPayConfig.SandboxUrl + "?vnp_Amount=2000000&vnp_Command=pay&vnp_CreateDate=20261217100000"
            + "&vnp_CurrCode=VND&vnp_ExpireDate=20261217101500&vnp_IpAddr=113.161.1.2&vnp_Locale=vn"
            + "&vnp_OrderInfo=Nap+500000+token+Zenith+don+2612171000001234&vnp_OrderType=other"
            + "&vnp_ReturnUrl=https%3A%2F%2Fzenith-fnon.onrender.com%2Ftoken%2Fvnpay-return&vnp_TmnCode=ZENITH01"
            + "&vnp_TxnRef=2612171000001234&vnp_Version=2.1.0&vnp_SecureHash=", url);
        Assert.EndsWith("87a43e4fe5daf029cb8bf561d200b9183257831e16f463a487fa6025adbc4bf1fef7439f5caac527ad867bb0299126f9311dbfa276b44425b254fc5a9393de4d", url);
    }

    [Fact]
    public void BuildPaymentUrl_ChuaCauHinh_Nem()
        => Assert.Throws<InvalidOperationException>(() => VnPay.BuildPaymentUrl(new VnPayConfig("", "", VnPayConfig.SandboxUrl),
            new VnPayRequest("1", 10_000, "x", "https://a.b/c", "1.2.3.4", new DateTime(2026, 12, 17))));

    /// <summary>Bộ trường VNPay trả về (như trang quay về / IPN), chữ ký tính bằng Python.</summary>
    private static List<KeyValuePair<string, string>> PhanHoi(string? doiTruong = null, string? giaTriMoi = null)
    {
        var d = new Dictionary<string, string>
        {
            ["vnp_Amount"] = "2000000", ["vnp_BankCode"] = "NCB", ["vnp_BankTranNo"] = "VNP14753360", ["vnp_CardType"] = "ATM",
            ["vnp_OrderInfo"] = "Nap 500000 token Zenith don 2612171000001234", ["vnp_PayDate"] = "20261217100512",
            ["vnp_ResponseCode"] = "00", ["vnp_TmnCode"] = "ZENITH01", ["vnp_TransactionNo"] = "14753360",
            ["vnp_TransactionStatus"] = "00", ["vnp_TxnRef"] = "2612171000001234",
            ["vnp_SecureHashType"] = "HmacSHA512",
            ["vnp_SecureHash"] = "91dbc2c08aabebb8e2d88bb67da5ccd377e66912026788f9462024e7259b19dd68ca9790cf4121e895353bf90746c440b626164a0f5c50b2cb75dd36b2a21a90"
        };
        if (doiTruong != null) d[doiTruong] = giaTriMoi!;
        return d.ToList();
    }

    [Fact]
    public void VerifySignature_PhanHoiThat_Dung_KhongPhanBietHoaThuong()
    {
        Assert.True(VnPay.VerifySignature(PhanHoi(), Cfg.HashSecret));
        var hoa = PhanHoi().Select(kv => kv.Key == "vnp_SecureHash" ? new KeyValuePair<string, string>(kv.Key, kv.Value.ToUpperInvariant()) : kv);
        Assert.True(VnPay.VerifySignature(hoa, Cfg.HashSecret));
    }

    [Theory]
    [InlineData("vnp_Amount", "200000000")]          // sửa số tiền
    [InlineData("vnp_ResponseCode", "24")]           // sửa kết quả
    [InlineData("vnp_TxnRef", "2612171000009999")]   // trỏ sang đơn khác
    [InlineData("vnp_SecureHash", "")]               // bỏ chữ ký
    public void VerifySignature_SuaMotTruong_Sai(string truong, string giaTri)
        => Assert.False(VnPay.VerifySignature(PhanHoi(truong, giaTri), Cfg.HashSecret));

    [Fact]
    public void VerifySignature_SaiKhoa_Sai()
        => Assert.False(VnPay.VerifySignature(PhanHoi(), "KHOA-KHAC"));

    [Fact]
    public void ChuKyCuaUrlTuTao_KiemLaiDuoc_SauKhiGiaiMaNhuAspNet()
    {
        var url = VnPay.BuildPaymentUrl(Cfg, new VnPayRequest("123", 10_000, "Nap token", "https://a.vn/r?x=1&y=2", "1.2.3.4",
            new DateTime(2026, 12, 17, 10, 0, 0)));
        var truyVan = new Uri(url).Query.TrimStart('?').Split('&')
            .Select(p => p.Split('=', 2))
            .Select(p => new KeyValuePair<string, string>(WebUtility.UrlDecode(p[0]), WebUtility.UrlDecode(p[1])));
        Assert.True(VnPay.VerifySignature(truyVan, Cfg.HashSecret));
    }

    [Fact]
    public void ReadResult_ChiaTram_ThanhCongKhiCaHaiMaLa00()
    {
        var r = VnPay.ReadResult(PhanHoi())!;
        Assert.Equal(20_000, r.AmountVnd);
        Assert.Equal("2612171000001234", r.TxnRef);
        Assert.True(r.Success);
        Assert.False(VnPay.ReadResult(PhanHoi("vnp_TransactionStatus", "02"))!.Success);
        Assert.False(VnPay.ReadResult(PhanHoi("vnp_ResponseCode", "24"))!.Success);
        Assert.Null(VnPay.ReadResult(PhanHoi("vnp_Amount", "2000050")));   // không chia hết cho 100
        Assert.Null(VnPay.ReadResult(PhanHoi("vnp_Amount", "-100")));
        Assert.Null(VnPay.ReadResult(PhanHoi("vnp_TxnRef", "")));
    }

    [Theory]
    [InlineData("Nạp 200.000 token Zenith – đơn #12", "Nap 200000 token Zenith don 12")]
    [InlineData("Đặng   Thị  Ánh", "Dang Thi Anh")]
    [InlineData("!!!", "Nap token Zenith")]
    public void AsciiOrderInfo_KhongDau_KhongKyTuDacBiet(string vao, string ra)
        => Assert.Equal(ra, VnPay.AsciiOrderInfo(vao));

    [Theory]
    [InlineData(null, "127.0.0.1")]
    [InlineData("::1", "127.0.0.1")]
    [InlineData("::ffff:10.0.0.5", "10.0.0.5")]
    [InlineData("113.161.1.2", "113.161.1.2")]
    public void NormalizeIp_DiaChiQuaNganThanhVongLap(string? vao, string ra)
        => Assert.Equal(ra, VnPay.NormalizeIp(vao));

    [Fact]
    public void PaymentOrigin_ChiNhanHttps()
    {
        Assert.Equal("https://sandbox.vnpaytest.vn", Cfg.PaymentOrigin);
        Assert.Null(new VnPayConfig("a", "b", "http://sandbox.vnpaytest.vn/x").PaymentOrigin);
        Assert.Null(new VnPayConfig("a", "b", "khong-phai-url").PaymentOrigin);
    }

    // ── Người trả token đi theo luồng async ────────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task AiBilling_ThayDuocTrongLoiGoiCon_KhoiPhucKhiDispose()
    {
        var a = Guid.NewGuid();
        Assert.Null(AiBilling.Current);
        using (AiBilling.Begin(a, "Chat"))
        {
            AiPayer? trongTaskCon = null;
            await Task.Run(async () => { await Task.Yield(); trongTaskCon = AiBilling.Current; });
            Assert.Equal(new AiPayer(a, "Chat"), trongTaskCon);
            using (AiBilling.Begin(Guid.Empty, "Quiz")) Assert.Equal("Quiz", AiBilling.Current!.Feature);
            Assert.Equal("Chat", AiBilling.Current!.Feature);     // lồng nhau: trả lại người trả ngoài
        }
        Assert.Null(AiBilling.Current);
    }

    /// <summary>
    /// Ghi lại cái bẫy mà ZenithControllerBase và DocumentProcessingJob tránh: AsyncLocal đặt BÊN TRONG một hàm async được
    /// await thì KHÔNG chảy ngược ra hàm gọi. Ai "dọn mã" bằng cách dời AiBilling.Begin vào một hàm phụ async sẽ làm mọi lượt
    /// AI thành miễn phí — test này đỏ trước khi chuyện đó kịp lên máy chủ.
    /// </summary>
    [Fact]
    public async Task AiBilling_DatTrongHamAsyncCon_KhongChayNguocRaNgoai()
    {
        static async Task DatTrongHamCon() { await Task.Yield(); AiBilling.Begin(Guid.NewGuid(), "Chat"); }
        await DatTrongHamCon();
        Assert.Null(AiBilling.Current);
    }

    [Fact]
    public void ResponseMessage_MaLa_CauChung()
    {
        Assert.Equal("Bạn đã huỷ giao dịch.", VnPay.ResponseMessage("24"));
        Assert.Equal("Giao dịch không thành công.", VnPay.ResponseMessage("XX"));
    }
}
