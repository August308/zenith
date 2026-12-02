using System.Net;
using Microsoft.AspNetCore.Http;
using Zenith.Web.Middleware;

namespace Zenith.Web.Tests.BaoMat;

/// <summary>
/// 🆕 (2026-11-25, đợt 45) IP thật của người dùng chỉ được đọc từ tiêu đề Cloudflare LUÔN ghi đè (CF-Connecting-IP).
///
/// Trước đợt 45 middleware đọc True-Client-IP TRƯỚC. Tiêu đề đó chỉ bị Cloudflare ghi đè khi vùng bật tính năng tương ứng;
/// không bật thì giá trị người gửi tự đặt đi thẳng vào ứng dụng ⇒ đổi "IP" ở mỗi lần thử mật khẩu là hạn mức đăng nhập
/// (theo IP) không bao giờ chạm. Hàm thuần nên không cần dựng ứng dụng.
/// </summary>
public class ProxyIpTests
{
    private static IHeaderDictionary TieuDe(params (string Ten, string GiaTri)[] ds)
    {
        var h = new HeaderDictionary();
        foreach (var (ten, giaTri) in ds) h[ten] = giaTri;
        return h;
    }

    [Fact]
    public void Lay_IP_tu_CF_Connecting_IP_bo_qua_True_Client_IP_tu_dat()
    {
        var ip = RenderProxyHeadersMiddleware.DiaChiThat(TieuDe(("True-Client-IP", "9.9.9.9"), ("CF-Connecting-IP", "203.0.113.7")));
        Assert.Equal(IPAddress.Parse("203.0.113.7"), ip);
    }

    [Fact]
    public void Chi_co_True_Client_IP_thi_khong_tin()
    {
        // Đúng kịch bản tấn công: request tự đặt True-Client-IP, không có CF-Connecting-IP hợp lệ.
        Assert.Null(RenderProxyHeadersMiddleware.DiaChiThat(TieuDe(("True-Client-IP", "9.9.9.9"))));
    }

    [Theory]
    [InlineData("")]
    [InlineData("khong-phai-ip")]
    [InlineData("999.1.1.1")]
    public void CF_Connecting_IP_khong_hop_le_thi_bo_qua(string giaTri)
        => Assert.Null(RenderProxyHeadersMiddleware.DiaChiThat(TieuDe(("CF-Connecting-IP", giaTri))));

    [Fact]
    public void Chap_nhan_IPv6()
        => Assert.Equal(IPAddress.Parse("2001:db8::1"), RenderProxyHeadersMiddleware.DiaChiThat(TieuDe(("CF-Connecting-IP", " 2001:db8::1 "))));
}
