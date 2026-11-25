using Zenith.Web.Tests.HaTang;

namespace Zenith.Web.Tests;

/// <summary>
/// 🆕 (2026-11-23, đợt 43) Mở MỌI trang GET bằng đúng chủ dữ liệu (sinh viên A, quản trị viên) trên bộ dữ liệu
/// demo: không trang nào được trả 5xx, và không trang nào được để lộ chữ lỗi kỹ thuật của dịch vụ ngoài.
///
/// Dịch vụ AI giả trong test LUÔN lỗi, nên test này cũng là buổi diễn tập "ngày OpenRouter sập": mọi trang
/// phải vẫn mở được và báo lỗi bằng câu tiếng Việt của Zenith, không phải thông điệp exception.
/// </summary>
[Collection(UngDungCollection.Ten)]
public class TrangTests
{
    private readonly UngDungFixture _app;
    public TrangTests(UngDungFixture app) => _app = app;

    private Guid IdTheoTen(string ten)
    {
        var t = ten.ToLowerInvariant();
        var m = _app.Mau;
        if (t.Contains("attempt")) return m.LuotLamA;
        if (t.Contains("quiz")) return m.QuizA;
        if (t.Contains("case")) return m.CaChuaA;
        foreach (var loai in new[] { "session", "flashcard", "note", "reminder", "pack", "run", "thread", "snapshot", "chunk", "question" })
            if (t.Contains(loai) && m.IdCuaA.TryGetValue(loai, out var ds) && ds.Count > 0) return ds[0];
        if (t == "id" || t.Contains("doc")) return m.TaiLieuA;
        return Guid.Empty;
    }

    [Fact]
    public async Task Moi_trang_GET_cua_sinh_vien_mo_duoc_va_khong_lo_loi_ky_thuat()
    {
        var a = _app.DangNhapA();
        var loi = new List<string>();
        foreach (var ep in DanhSachEndpoint.Lay(_app.Factory.Services)
                     .Where(x => x.PhuongThuc == "GET" && !x.Action.ControllerName.StartsWith("Admin") && x.Action.ControllerName != "Auth"
                                 // Home.Error / Home.Status là chính trang báo lỗi: CỐ Ý đặt mã 500/404 cho trình duyệt.
                                 && !(x.Action.ControllerName == "Home" && x.Action.ActionName is "Error" or "Status")))
        {
            var duong = DanhSachEndpoint.DuongDan(_app.Factory.Services, ep, IdTheoTen)!;
            var (ma, than) = await a.GetTextAsync(duong);
            if (ma >= 500) loi.Add($"{ep} [{duong}] → {ma}");
            if (than.Contains(DichVuGia<object>.ThongDiepLoi)) loi.Add($"{ep} [{duong}] → lộ thông điệp exception của dịch vụ ngoài");
        }
        Assert.True(loi.Count == 0, "Trang lỗi khi sinh viên mở:\n  " + string.Join("\n  ", loi));
    }

    [Fact]
    public async Task Moi_trang_GET_quan_tri_mo_duoc()
    {
        var qt = _app.DangNhapAdmin();
        var loi = new List<string>();
        foreach (var ep in DanhSachEndpoint.Lay(_app.Factory.Services).Where(x => x.PhuongThuc == "GET" && x.Action.ControllerName.StartsWith("Admin")))
        {
            var duong = DanhSachEndpoint.DuongDan(_app.Factory.Services, ep, IdTheoTen)!;
            var (ma, than) = await qt.GetTextAsync(duong);
            if (ma >= 500) loi.Add($"{ep} [{duong}] → {ma}");
            if (than.Contains(DichVuGia<object>.ThongDiepLoi)) loi.Add($"{ep} [{duong}] → lộ thông điệp exception của dịch vụ ngoài");
        }
        Assert.True(loi.Count == 0, "Trang quản trị lỗi:\n  " + string.Join("\n  ", loi));
    }
}
