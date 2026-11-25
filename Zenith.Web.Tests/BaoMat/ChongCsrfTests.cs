using Zenith.Web.Tests.HaTang;

namespace Zenith.Web.Tests.BaoMat;

/// <summary>
/// 🆕 (2026-11-23, đợt 43) Mọi action POST phải từ chối request không kèm token chống CSRF.
///
/// Zenith đăng nhập bằng cookie (JWT nằm trong cookie zenith_access), nên trình duyệt TỰ gửi cookie kèm mọi
/// request — kể cả request do trang độc hại dựng. Token chống CSRF là thứ duy nhất phân biệt "người dùng bấm"
/// với "trang khác bấm hộ". Test gửi cả dạng form lẫn JSON vì hai loại đi hai đường kiểm khác nhau
/// (trường ẩn trong form và tiêu đề RequestVerificationToken).
/// </summary>
[Collection(UngDungCollection.Ten)]
public class ChongCsrfTests
{
    private readonly UngDungFixture _app;
    public ChongCsrfTests(UngDungFixture app) => _app = app;

    [Fact]
    public async Task Moi_action_POST_tu_choi_request_thieu_token_chong_CSRF()
    {
        var lot = new List<string>();
        var soAction = 0;
        foreach (var ep in DanhSachEndpoint.Lay(_app.Factory.Services).Where(x => x.PhuongThuc == "POST"))
        {
            soAction++;
            var duong = DanhSachEndpoint.DuongDan(_app.Factory.Services, ep, _ => _app.Mau.TaiLieuA)!;
            // Người mới cho mỗi request: hạn mức rate limit tính theo user, dùng chung một người thì sau 20
            // request sẽ nhận 429 và test tưởng nhầm là đã bị chặn.
            var nguoi = await _app.NguoiMoiAsync();
            var res = ep.NhanJson
                ? await nguoi.PostJsonAsync(duong, new { }, kemToken: false)
                : await nguoi.PostFormAsync(duong, kemToken: false);
            if ((int)res.StatusCode != 400) lot.Add($"{ep} → {(int)res.StatusCode}");
        }

        Assert.True(soAction > 50, $"Chỉ thấy {soAction} action POST — DanhSachEndpoint có đọc đúng bảng định tuyến không?");
        Assert.True(lot.Count == 0, "Action POST chấp nhận request không có token chống CSRF:\n  " + string.Join("\n  ", lot));
    }
}
