using Xunit;
using Zenith.Application.Features.Analysis.Remediation;
using Zenith.Application.Features.Quizzes.Commands;
using Zenith.Domain.Entities;

namespace Zenith.Application.Tests;

/// <summary>
/// 🆕 (2026-11-24, đợt 44) Khoá lại các lỗi logic tìm được khi soát lại phần sửa của đợt 43. Mỗi test ghi triệu
/// chứng người dùng gặp trước khi sửa (cùng tinh thần RegressionFixesTests).
/// </summary>
public class Dot44LogicFixesTests
{
    private static readonly DateTime Luc = new(2026, 11, 24, 3, 0, 0, DateTimeKind.Utc);

    private static QuizAttempt Luot(DateTime luc, string dapAn) => new() { CompletedAt = luc, AnswersJson = dapAn };

    // ── Nộp quiz trùng ──────────────────────────────────────────────────────────────────────────

    [Fact]
    public void Lan_nop_giong_het_trong_cua_so_la_ban_trung()
    {
        var ganNhat = Luot(Luc.AddSeconds(-3), "{\"a\":\"B\"}");
        Assert.Same(ganNhat, SubmitQuizCommandHandler.LuotTrung(new[] { ganNhat, Luot(Luc.AddDays(-1), "{}") }, "{\"a\":\"B\"}", Luc));
    }

    [Fact]
    public void Hai_lan_nop_song_song_luot_kia_mang_moc_muon_hon_van_la_ban_trung()
    {
        // Triệu chứng (đợt 43): bấm đúp trên mạng chậm — yêu cầu kia lưu xong SAU mốc nộp của yêu cầu này vài trăm
        // mili-giây ⇒ hiệu số âm. So có dấu vẫn "< 15 giây" nên ra đúng, nhưng phép kiểm phải là khoảng cách tuyệt đối
        // để không phụ thuộc chiều lệch.
        var cuaYeuCauKia = Luot(Luc.AddMilliseconds(400), "{\"a\":\"B\"}");
        Assert.Same(cuaYeuCauKia, SubmitQuizCommandHandler.LuotTrung(new[] { cuaYeuCauKia }, "{\"a\":\"B\"}", Luc));
    }

    [Fact]
    public void Khac_dap_an_hoac_qua_cua_so_thi_khong_phai_ban_trung()
    {
        var ganNhat = Luot(Luc.AddSeconds(-3), "{\"a\":\"B\"}");
        Assert.Null(SubmitQuizCommandHandler.LuotTrung(new[] { ganNhat }, "{\"a\":\"C\"}", Luc));
        Assert.Null(SubmitQuizCommandHandler.LuotTrung(new[] { ganNhat }, "{\"a\":\"B\"}",
            Luc.Add(SubmitQuizCommandHandler.CuaSoNopTrung)));
        Assert.Null(SubmitQuizCommandHandler.LuotTrung(Array.Empty<QuizAttempt>(), "{}", Luc));
    }

    // ── Gia sư: nộp trắng ───────────────────────────────────────────────────────────────────────

    [Fact]
    public void O_dien_khuyet_gui_rong_van_tinh_la_nop_trang()
    {
        // Triệu chứng (đợt 43): lượt kiểm có câu điền khuyết ⇒ trình duyệt luôn gửi "a[id]=" ⇒ đếm khoá thấy > 0 ⇒
        // nộp trắng vẫn bị chấm 0 điểm và ca bị đẩy lùi giai đoạn.
        var c1 = Guid.NewGuid(); var c2 = Guid.NewGuid();
        Assert.True(RemediationService.ChuaTraLoiGi(new Dictionary<Guid, string> { [c1] = "", [c2] = "   " }, new[] { c1, c2 }));
        Assert.True(RemediationService.ChuaTraLoiGi(null, new[] { c1 }));
    }

    [Fact]
    public void Mot_cau_co_tra_loi_la_du_de_cham()
    {
        var c1 = Guid.NewGuid(); var c2 = Guid.NewGuid();
        Assert.False(RemediationService.ChuaTraLoiGi(new Dictionary<Guid, string> { [c1] = "", [c2] = "B" }, new[] { c1, c2 }));
    }

    [Fact]
    public void Khoa_la_khong_thuoc_luot_khong_bien_nop_trang_thanh_co_tra_loi()
    {
        var c1 = Guid.NewGuid();
        Assert.True(RemediationService.ChuaTraLoiGi(new Dictionary<Guid, string> { [Guid.NewGuid()] = "B" }, new[] { c1 }));
    }
}
