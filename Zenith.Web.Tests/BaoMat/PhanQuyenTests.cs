using System.Net;
using Zenith.Web.Tests.HaTang;

namespace Zenith.Web.Tests.BaoMat;

/// <summary>
/// 🆕 (2026-11-23, đợt 43) Lưới an toàn phân quyền, chạy trên MỌI action thật.
///
/// [Authorize] đặt ở ZenithControllerBase nên controller nào lỡ không kế thừa lớp nền (hoặc action nào lỡ
/// gắn [AllowAnonymous]) sẽ mở cửa cho người chưa đăng nhập mà không ai thấy. Test chốt danh sách action vô
/// danh đã duyệt: thêm cửa vô danh mới thì test đỏ, buộc người sửa phải cân nhắc và cập nhật danh sách.
/// </summary>
[Collection(UngDungCollection.Ten)]
public class PhanQuyenTests
{
    // Mỗi action ở đây đã được đọc và xác nhận là công khai có chủ đích (trang chủ, đăng nhập/đăng ký,
    // quên mật khẩu, trang lỗi, manifest PWA…). Ghi theo "Controller.Action".
    private static readonly HashSet<string> DuocVoDanh = new()
    {
        "Auth.ForgotPassword", "Auth.Login", "Auth.Logout", "Auth.Register", "Auth.ResetPassword",
        "Home.Error", "Home.Index", "Home.Privacy", "Home.Status",
        // 🆕 (2026-12-17, đợt 55) VNPay: IPN do máy chủ VNPay gọi (không cookie); trang quay về là điều hướng khác trang nên
        // cookie SameSite=Strict không đi kèm. Cả hai chỉ tin chữ ký HMAC — xem TokenController.
        "Token.VnPayIpn", "Token.VnPayReturn",
    };

    private readonly UngDungFixture _app;
    public PhanQuyenTests(UngDungFixture app) => _app = app;

    private static bool BiChan(HttpResponseMessage res)
    {
        if (res.StatusCode == HttpStatusCode.Unauthorized) return true;
        if (res.StatusCode is HttpStatusCode.Redirect or HttpStatusCode.Found)
            return res.Headers.Location?.OriginalString.Contains("/auth/login", StringComparison.OrdinalIgnoreCase) == true;
        return false;
    }

    [Fact]
    public async Task Moi_action_ngoai_danh_sach_cong_khai_deu_chan_nguoi_chua_dang_nhap()
    {
        var voDanh = new List<string>();
        var chiTiet = new Dictionary<string, string>();
        var soIp = 0;
        foreach (var ep in DanhSachEndpoint.Lay(_app.Factory.Services))
        {
            var duong = DanhSachEndpoint.DuongDan(_app.Factory.Services, ep, _ => Guid.Empty);
            Assert.True(duong != null, $"Không dựng được URL cho {ep} — sửa DanhSachEndpoint.DuongDan");
            var req = new HttpRequestMessage(new HttpMethod(ep.PhuongThuc), duong);
            req.Headers.Accept.ParseAdd("text/html");
            req.Headers.Add("X-Test-Ip", $"10.0.{++soIp / 250}.{soIp % 250 + 1}");
            if (ep.PhuongThuc != "GET") req.Content = new FormUrlEncodedContent(Array.Empty<KeyValuePair<string, string>>());
            var res = await _app.Client.SendAsync(req);
            if (!BiChan(res)) { voDanh.Add(ep.Ten); chiTiet[ep.Ten] = $"{(int)res.StatusCode} {res.Headers.Location}"; }
        }

        var thua = voDanh.Except(DuocVoDanh).OrderBy(x => x).ToList();
        Assert.True(thua.Count == 0, "Action mở cho người chưa đăng nhập nhưng chưa được duyệt:\n  " + string.Join("\n  ", thua.Select(x => x + " → " + chiTiet[x])));
    }

    [Fact]
    public async Task Sinh_vien_khong_vao_duoc_bat_ky_action_quan_tri_nao()
    {
        var lot = new List<string>();
        foreach (var ep in DanhSachEndpoint.Lay(_app.Factory.Services).Where(x => x.Action.ControllerName.StartsWith("Admin")))
        {
            var sv = await _app.NguoiMoiAsync();
            var duong = DanhSachEndpoint.DuongDan(_app.Factory.Services, ep, _ => _app.Mau.TaiLieuA)!;
            var res = ep.PhuongThuc == "GET" ? await sv.GetAsync(duong) : await sv.PostFormAsync(duong);
            var ma = (int)res.StatusCode;
            var biTuChoi = ma == 403 || ma == 404
                || (ma == 302 && res.Headers.Location?.OriginalString.Contains("denied", StringComparison.OrdinalIgnoreCase) == true);
            if (!biTuChoi) lot.Add($"{ep} → {ma} {res.Headers.Location}");
        }
        Assert.True(lot.Count == 0, "Sinh viên vào được action quản trị:\n  " + string.Join("\n  ", lot));
    }
}
