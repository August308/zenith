using System.Text.Json;
using System.Text.RegularExpressions;
using Zenith.Web.Tests.HaTang;

namespace Zenith.Web.Tests.BaoMat;

/// <summary>
/// 🆕 (2026-11-23, đợt 43) Quét IDOR toàn bộ ứng dụng.
///
/// Với MỌI action có tham số Guid (trên route, query, form, hay trong DTO JSON), một tài khoản lạ gọi action
/// đó lần lượt bằng từng ID dữ liệu của sinh viên A (và Guid.Empty). Request nào làm xảy ra một trong các điều
/// sau là lỗi:
///  ① phản hồi chứa dấu bí mật của A                  → LỘ dữ liệu
///  ② dữ liệu của A bị đổi                             → SỬA/XOÁ hộ người khác
///  ③ kẻ lạ tạo được bản ghi trỏ vào ID của A           → MƯỢN dữ liệu (vd gắn phiên chat vào tài liệu của A)
///  ④ nội dung của A bị gửi sang AI/vector/lưu trữ     → LỘ qua dịch vụ ngoài
///  ⑤ mã 5xx                                           → ID lạ làm sập action (người dùng thấy trang lỗi)
///
/// Review đợt 42 chạy đúng bộ quét này và tìm ra lỗ ở ChatController (documentId không kiểm quyền); test giữ
/// cho lỗ đó — và mọi lỗ cùng loại ở action viết sau — không quay lại.
/// </summary>
[Collection(UngDungCollection.Ten)]
public class IdorTests
{
    private static readonly string[] BoQuaController = { "Auth", "Demo" };

    private readonly UngDungFixture _app;
    public IdorTests(UngDungFixture app) => _app = app;

    private static string DoanLoai(string ten)
    {
        ten = ten.ToLowerInvariant();
        foreach (var (khoa, loai) in new[] { ("document", "document"), ("doc", "document"), ("quiz", "quiz"), ("attempt", "attempt"),
                     ("flashcard", "flashcard"), ("card", "flashcard"), ("session", "session"), ("message", "message"), ("note", "note"),
                     ("reminder", "reminder"), ("pack", "pack"), ("item", "packitem"), ("run", "run"), ("thread", "thread"),
                     ("case", "case"), ("chunk", "chunk"), ("question", "question"), ("snapshot", "snapshot"), ("user", "user") })
            if (ten.Contains(khoa)) return loai;
        return "";
    }

    [Fact]
    [Trait("Loai", "BaoMat")]
    public async Task Tai_khoan_la_khong_doc_sua_muon_duoc_du_lieu_cua_nguoi_khac_qua_bat_ky_action_nao()
    {
        var sp = _app.Factory.Services;
        var mau = _app.Mau;
        var idA = mau.TatCaIdA;
        var keTanCong = new HashSet<string>();
        var phatHien = new List<string>();
        var soYeuCau = 0;
        // Ảnh "sau" của request trước chính là ảnh "trước" của request này (giữa hai request không có gì chạm
        // dữ liệu của A) — dùng lại thì mỗi request chỉ quét CSDL một lần, test nhanh gấp đôi.
        (string BamCuaA, int SoDongKeTroVaoA)? anhTruoc = null;

        foreach (var ep in DanhSachEndpoint.Lay(sp))
        {
            if (BoQuaController.Contains(ep.Action.ControllerName) || ep.Action.ActionName.Contains("DeleteAccount")) continue;
            var thamSo = ep.ThamSoGuid();
            if (thamSo.Count == 0) continue;

            foreach (var (tenThu, _) in thamSo)
            foreach (var ung in idA.Append(Guid.Empty).Distinct())
            {
                // Tham số đang thử nhận ID ứng viên; các tham số Guid khác nhận ID của A đúng loại (để request đi
                // sâu được vào thân action thay vì dừng ở "không tìm thấy" của tham số kia).
                var gt = thamSo.ToDictionary(x => x.Ten, x =>
                {
                    if (x.Ten == tenThu) return ung;
                    var loai = DoanLoai(x.Ten);
                    return loai != "" && mau.IdCuaA.TryGetValue(loai, out var ds) && ds.Count > 0 ? ds[0] : ung;
                });
                var duong = DanhSachEndpoint.DuongDan(sp, ep, ten => gt.TryGetValue(ten, out var g) ? g : ung);
                Assert.True(duong != null, $"Không dựng được URL cho {ep}");

                var ke = await _app.NguoiMoiAsync();
                keTanCong.Add(ke.UserId.ToString().ToUpperInvariant());
                var truoc = anhTruoc ?? AnhChupDuLieu.Chup(sp, mau.A.Id, idA, keTanCong);
                var soGoiTruoc = NhatKyDichVu.SoLan;

                HttpResponseMessage res;
                if (ep.PhuongThuc == "GET") res = await ke.GetAsync(duong!);
                else if (ep.NhanJson)
                {
                    var than = gt.ToDictionary(x => JsonNamingPolicy.CamelCase.ConvertName(x.Key), x => (object)x.Value);
                    foreach (var k in new[] { "message", "content", "question" }) than[k] = "xin chào";
                    than["rating"] = 3;
                    res = await ke.PostJsonAsync(duong!, than);
                }
                else
                {
                    var form = gt.Select(x => new KeyValuePair<string, string>(x.Key, x.Value.ToString())).ToList();
                    foreach (var k in new[] { "title", "content", "note", "name", "message", "body", "text", "answer", "selectedText" })
                        form.Add(new(k, "xin chào"));
                    res = await ke.PostFormAsync(duong!, form);
                }
                soYeuCau++;
                var than2 = await res.Content.ReadAsStringAsync();
                var sau = AnhChupDuLieu.Chup(sp, mau.A.Id, idA, keTanCong);
                anhTruoc = sau;
                var ma = (int)res.StatusCode;
                var nhan = $"{ep} [{duong}] {tenThu}={(ung == Guid.Empty ? "Guid.Empty" : "id-của-A")}";

                if (than2.Contains(DuLieuMau.Dau)) phatHien.Add($"① LỘ: {nhan} → {ma}");
                if (truoc.BamCuaA != sau.BamCuaA) phatHien.Add($"② SỬA DỮ LIỆU A: {nhan} → {ma}");
                if (sau.SoDongKeTroVaoA > truoc.SoDongKeTroVaoA) phatHien.Add($"③ MƯỢN DỮ LIỆU A: {nhan} → {ma}");
                if (NhatKyDichVu.TuLan(soGoiTruoc).Any(x => x.ThamSo.Contains(DuLieuMau.Dau))) phatHien.Add($"④ GỬI DỮ LIỆU A RA DỊCH VỤ NGOÀI: {nhan}");
                if (ma >= 500) phatHien.Add($"⑤ {ma}: {nhan}");
            }
        }

        Assert.True(soYeuCau > 500, $"Chỉ gửi {soYeuCau} request — bộ quét có bỏ sót action không?");
        var gon = phatHien.GroupBy(x => Regex.Replace(x, @"[0-9a-f]{8}-[0-9a-f-]{27}", "ID")).Select(g => $"{g.Count()}× {g.Key}").ToList();
        Assert.True(gon.Count == 0, $"Quét {soYeuCau} request, phát hiện:\n  " + string.Join("\n  ", gon));
    }
}
