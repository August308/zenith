using System.Text.Json;
using Zenith.Web.Tests.HaTang;

namespace Zenith.Web.Tests.HoiQuy;

/// <summary>
/// 🆕 (2026-12-03, đợt 48) Bộ ứng dụng RIÊNG cho lượt quét POST của chủ dữ liệu. Lượt quét gọi cả các action xoá,
/// nên không được chạy chung CSDL với các test khác (UngDungCollection) — xoá tài liệu mẫu của A giữa chừng sẽ làm
/// test khác hỏng oan. DisableParallelization: hai ứng dụng trong bộ nhớ cùng chạm cấu hình tĩnh của Hangfire và
/// nhật ký dịch vụ giả, chạy tuần tự cho chắc.
/// </summary>
[CollectionDefinition(Ten, DisableParallelization = true)]
public sealed class QuetPostCollection : ICollectionFixture<UngDungFixture>
{
    public const string Ten = "Quét POST của chủ dữ liệu";
}

/// <summary>
/// 🆕 (2026-12-03, đợt 48) Gọi MỌI action POST bằng chính CHỦ dữ liệu (sinh viên A cho trang người học, quản trị viên
/// cho trang quản trị), với ID thật của A và vài trường chữ tối thiểu — trong khi AI/vector/rerank đều đang "sập"
/// (DichVuGia ném ở mọi lời gọi).
///
/// Vì sao cần: các test quét đã có chỉ đi đường GET (TrangTests) hoặc đi bằng tài khoản LẠ (IdorTests) — tài khoản lạ
/// dừng ở cửa "không tìm thấy" nên không bao giờ chạm tới chỗ gọi AI. Lỗi /chat/send trả 500 khi OpenRouter lỗi (đợt
/// 48) lọt qua chính khe đó. Test này đi đúng đường của người dùng thật nên mọi chỗ gọi AI không bọc sẽ lộ ra 5xx.
/// </summary>
[Collection(QuetPostCollection.Ten)]
public class QuetPostChuSoHuuTests
{
    private readonly UngDungFixture _app;
    public QuetPostChuSoHuuTests(UngDungFixture app) => _app = app;

    // Action đổi trạng thái không đảo ngược được: chạy CUỐI để các action khác còn dữ liệu của A mà đi sâu.
    private static readonly string[] PhaHuy = { "Delete", "Remove", "Revoke", "Clear", "Reset", "Leave", "Unenroll", "Logout", "Archive" };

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
    public async Task Moi_action_POST_cua_chu_du_lieu_khi_AI_sap_khong_tra_5xx_khong_lo_loi_ky_thuat()
    {
        var sp = _app.Factory.Services;
        var a = _app.DangNhapA();
        var qt = _app.DangNhapAdmin();
        var loi = new List<string>();
        var soYeuCau = 0;

        var dsPost = DanhSachEndpoint.Lay(sp)
            .Where(x => x.PhuongThuc == "POST"
                        && !(x.Action.ControllerName == "Home" && x.Action.ActionName is "Error" or "Status")
                        && !x.Action.ActionName.Contains("DeleteAccount"))
            .OrderBy(x => PhaHuy.Any(p => x.Action.ActionName.Contains(p)) ? 1 : 0)
            .ToList();

        foreach (var ep in dsPost)
        {
            var duong = DanhSachEndpoint.DuongDan(sp, ep, IdTheoTen);
            if (duong == null) continue;
            var nguoi = ep.Action.ControllerName.StartsWith("Admin") ? qt : a;
            var guid = ep.ThamSoGuid().ToDictionary(x => x.Ten, x => IdTheoTen(x.Ten));

            HttpResponseMessage res;
            if (ep.NhanJson)
            {
                var than = guid.ToDictionary(x => JsonNamingPolicy.CamelCase.ConvertName(x.Key), x => (object)x.Value);
                foreach (var k in new[] { "message", "content", "question", "text", "selectedText", "answer" }) than[k] = "Khoá ngoại là gì?";
                than["rating"] = 3;
                res = await nguoi.PostJsonAsync(duong, than);
            }
            else
            {
                var form = guid.Select(x => new KeyValuePair<string, string>(x.Key, x.Value.ToString())).ToList();
                foreach (var k in new[] { "title", "content", "note", "name", "message", "body", "text", "answer", "selectedText", "question", "topic" })
                    form.Add(new(k, "Khoá ngoại"));
                res = await nguoi.PostFormAsync(duong, form);
            }
            soYeuCau++;
            var ma = (int)res.StatusCode;
            var noiDung = await res.Content.ReadAsStringAsync();
            if (ma >= 500) loi.Add($"{ep} [{duong}] → {ma}");
            if (noiDung.Contains(DichVuGia<object>.ThongDiepLoi)) loi.Add($"{ep} [{duong}] → lộ thông điệp exception của dịch vụ ngoài");
        }

        Assert.True(soYeuCau > 50, $"Chỉ gọi được {soYeuCau} action POST — danh sách endpoint có vấn đề.");
        Assert.True(loi.Count == 0, "Action POST lỗi khi AI sập:\n  " + string.Join("\n  ", loi));
    }
}
