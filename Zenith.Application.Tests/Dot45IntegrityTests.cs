using Xunit;
using Zenith.Application.Common;
using Zenith.Application.Features.Analysis;
using Zenith.Application.Features.Quizzes;

namespace Zenith.Application.Tests;

/// <summary>
/// 🆕 (2026-11-25, đợt 45) Luật thuần của các bản vá toàn vẹn điểm số và token. Mỗi test ghi kịch bản lạm dụng cụ thể —
/// cùng tinh thần AttemptScoringXpTests: lỡ ai sửa luật mà mở lại lỗ hổng thì tên test nói luôn lỗ hổng nào.
/// Phần chạy qua cả ứng dụng (route, CSDL) nằm ở Zenith.Web.Tests/HoiQuy/HoiQuyDot45Tests.
/// </summary>
public class Dot45IntegrityTests
{
    private static readonly Guid C1 = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid C2 = Guid.Parse("22222222-2222-2222-2222-222222222222");
    private static readonly Guid C3 = Guid.Parse("33333333-3333-3333-3333-333333333333");

    // ── XP: bài "Làm lại câu sai" ────────────────────────────────────────────────────────────────

    [Theory]
    [InlineData(true, false, true)]    // lượt đầu của bài thường: có XP
    [InlineData(false, false, false)]  // làm lại bài thường: không (luật 2026-09-11)
    [InlineData(true, true, false)]    // lượt đầu của bài LÀM LẠI CÂU SAI: không — chỗ farm XP vô hạn trước đợt 45
    [InlineData(false, true, false)]
    public void Chi_luot_dau_cua_bai_thuong_moi_co_XP(bool luotDau, bool baiLamLai, bool coXp)
        => Assert.Equal(coXp, AttemptScoring.EarnsXp(luotDau, baiLamLai));

    [Fact]
    public void Bai_lam_lai_nop_dung_het_van_0_XP()
        => Assert.Equal(0, AttemptScoring.XpForAttempt(100, AttemptScoring.EarnsXp(true, true), false));

    // ── Bài thích ứng: câu đã chốt ───────────────────────────────────────────────────────────────

    [Fact]
    public void Chi_nhan_dap_an_cho_dung_cau_dang_phuc_vu()
    {
        var tt = new List<AdaptiveProgress.Answer>();
        Assert.False(AdaptiveProgress.TryAccept(tt, C1, C2, "A"));   // gửi đáp án cho câu chưa từng được hỏi
        Assert.False(AdaptiveProgress.TryAccept(tt, null, C1, "A"));  // không có câu nào đang phục vụ
        Assert.Empty(tt);
        Assert.True(AdaptiveProgress.TryAccept(tt, C1, C1, "A"));
        Assert.Single(tt);
    }

    [Fact]
    public void Cau_da_chot_khong_doi_duoc_dap_an()
    {
        // Kịch bản dò đáp án: trả lời câu 1 bằng A, rồi gửi lại câu 1 bằng B, C… để xem năng lực đổi theo.
        var tt = new List<AdaptiveProgress.Answer>();
        Assert.True(AdaptiveProgress.TryAccept(tt, C1, C1, "A"));
        Assert.False(AdaptiveProgress.TryAccept(tt, C1, C1, "B"));
        Assert.Equal("A", Assert.Single(tt).Value);
    }

    [Fact]
    public void Nop_bai_cham_theo_ban_may_chu_chi_lay_them_cau_dang_phuc_vu()
    {
        var tt = new List<AdaptiveProgress.Answer> { new(C1, "A") };
        var guiLen = new Dictionary<Guid, string> { [C1] = "B", [C2] = "C", [C3] = "D" };

        var cham = AdaptiveProgress.ForSubmit(tt, C2, guiLen);

        Assert.Equal("A", cham[C1]);           // đáp án "sửa lại" bị bỏ
        Assert.Equal("C", cham[C2]);           // câu cuối đang phục vụ: nộp thẳng, không qua "Câu tiếp"
        Assert.False(cham.ContainsKey(C3));    // câu chưa từng được hỏi: không chấm
    }

    [Fact]
    public void Tien_trinh_hong_hoac_trung_cau_duoc_doc_an_toan()
    {
        Assert.Empty(AdaptiveProgress.Read("không phải json"));
        Assert.Empty(AdaptiveProgress.Read(null));
        var trung = AdaptiveProgress.Write(new[] { new AdaptiveProgress.Answer(C1, "A"), new AdaptiveProgress.Answer(C1, "B") });
        Assert.Equal("A", Assert.Single(AdaptiveProgress.Read(trung)).Value);   // một câu tính hai lần là lệch năng lực
    }

    [Fact]
    public void Dap_an_qua_dai_bi_cat()
    {
        var tt = new List<AdaptiveProgress.Answer>();
        AdaptiveProgress.TryAccept(tt, C1, C1, new string('x', 10_000));
        Assert.Equal(AdaptiveProgress.MaxAnswerLength, tt[0].Value.Length);
    }

    // ── Token phiên / đặt lại mật khẩu ───────────────────────────────────────────────────────────

    [Fact]
    public void Ban_bam_token_on_dinh_va_khong_lo_token_goc()
    {
        const string token = "dGhpcy1pcy1hLXJlZnJlc2gtdG9rZW4=";
        var bam = TokenHash.Of(token);
        Assert.Equal(64, bam.Length);
        Assert.Equal(bam, TokenHash.Of(token));
        Assert.DoesNotContain(token, bam);
        Assert.NotEqual(bam, TokenHash.Of(token + "x"));
    }

    [Fact]
    public void Token_rong_khong_bao_gio_khop()
    {
        Assert.Equal(string.Empty, TokenHash.Of(null));
        Assert.Equal(string.Empty, TokenHash.Of(""));
    }

    [Fact]
    public void Token_dat_lai_mat_khau_du_dai_va_khong_lap()
    {
        var a = TokenHash.NewResetToken();
        Assert.Matches("^[0-9A-F]{64}$", a);
        Assert.NotEqual(a, TokenHash.NewResetToken());
    }
}
