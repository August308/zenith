using Xunit;
using Zenith.Application.Features.Tutor;
using static Zenith.Application.Features.Tutor.TutorPolicy;

namespace Zenith.Application.Tests;

/// <summary>
/// 🆕 (2026-10-21, đợt 26) Test luật của gia sư AI. Đây là phần "agentic" của tính năng — bước tiếp
/// theo do kết quả quyết định — nên từng nhánh quyết định đều phải có test, cùng các giá trị biên.
/// </summary>
public class TutorPolicyTests
{
    // ── Chẩn đoán ─────────────────────────────────────────────────────────────────────────────

    [Fact]
    public void Diagnose_YeuNhatTruoc_BoChuDeVungVaItDuLieu()
    {
        var ds = Diagnose(new[]
        {
            new TopicStat("TCP", 42, 12),
            new TopicStat("UDP", 65, 8),
            new TopicStat("DNS", 85, 10),     // đã vững
            new TopicStat("HTTP", 20, 2),     // quá ít câu
            new TopicStat("IP", 55, 6),
        });
        Assert.Equal(new[] { "TCP", "IP", "UDP" }, ds.Select(c => c.Topic));
    }

    [Fact]
    public void Diagnose_BangDiem_ChuDeNhieuCauHonTruoc()
        => Assert.Equal(new[] { "B", "A" }, Diagnose(new[] { new TopicStat("A", 50, 4), new TopicStat("B", 50, 9) }).Select(c => c.Topic));

    [Theory]
    [InlineData("General")]
    [InlineData("chung")]
    [InlineData("  ")]
    public void Diagnose_BoNhanChungChung(string nhan)
        => Assert.Empty(Diagnose(new[] { new TopicStat(nhan, 10, 20) }));

    [Fact]
    public void Diagnose_GopChuDeTrungTenKhacHoaThuong()
        => Assert.Single(Diagnose(new[] { new TopicStat("TCP", 40, 10), new TopicStat("tcp", 45, 3) }));

    [Fact]
    public void Diagnose_LyDoTheoMucDo()
    {
        var ds = Diagnose(new[] { new TopicStat("A", 30, 5), new TopicStat("B", 60, 5), new TopicStat("C", 75, 5) });
        Assert.Contains("chỗ hổng lớn nhất", ds[0].Reason);
        Assert.Contains("lưng chừng", ds[1].Reason);
        Assert.Contains("sắp vững", ds[2].Reason);
    }

    [Fact]
    public void Diagnose_Null_KhongNem() => Assert.Empty(Diagnose(null));

    // ── Cách giảng ────────────────────────────────────────────────────────────────────────────

    [Theory]
    [InlineData(-5, Style.Standard)]
    [InlineData(1, Style.Standard)]
    [InlineData(2, Style.Analogy)]
    [InlineData(3, Style.StepByStep)]
    [InlineData(99, Style.StepByStep)]
    public void StyleFor_MoiLanMotCachKhac(int lan, Style ky) => Assert.Equal(ky, StyleFor(lan));

    // ── Quyết định ────────────────────────────────────────────────────────────────────────────

    [Theory]
    [InlineData(5, 5, TutorDecision.Advance)]
    [InlineData(4, 5, TutorDecision.Advance)]     // 80% đúng biên
    [InlineData(3, 5, TutorDecision.Reinforce)]   // 60% đúng biên
    [InlineData(2, 5, TutorDecision.Reteach)]
    [InlineData(0, 5, TutorDecision.Reteach)]
    public void Decide_LanDau_TheoTiLeDung(int dung, int tong, TutorDecision ky)
        => Assert.Equal(ky, Decide(dung, tong, 1).Decision);

    [Fact]
    public void Decide_DungHet_KhongTaoThe_ConSaiThiTao()
    {
        Assert.False(Decide(5, 5, 1).MakeFlashcards);
        Assert.True(Decide(4, 5, 1).MakeFlashcards);
        Assert.True(Decide(3, 5, 1).MakeFlashcards);
    }

    [Fact]
    public void Decide_GiangLai_TangLanVaDoiCach()
    {
        var v = Decide(1, 5, 1);
        Assert.Equal(TutorDecision.Reteach, v.Decision);
        Assert.Equal(2, v.NextAttempt);
        Assert.Equal(Style.Analogy, v.NextStyle);
        Assert.False(v.MakeFlashcards);

        var v2 = Decide(1, 5, 2);
        Assert.Equal(3, v2.NextAttempt);
        Assert.Equal(Style.StepByStep, v2.NextStyle);
    }

    [Fact]
    public void Decide_HetSoLanGiang_ChuyenHuong_VaTaoThe()
    {
        var v = Decide(1, 5, MaxTeachAttempts);
        Assert.Equal(TutorDecision.Escalate, v.Decision);
        Assert.True(v.MakeFlashcards);
    }

    [Fact]
    public void Decide_SoLanGiangTuTrinhDuyet_BiKepLai()
    {
        // Gửi lên 999 lần giảng thì vẫn là "đã giảng tối đa", không phải lỗi; gửi 0 / âm coi như lần đầu.
        Assert.Equal(TutorDecision.Escalate, Decide(0, 5, 999).Decision);
        Assert.Equal(TutorDecision.Reteach, Decide(0, 5, -3).Decision);
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(9, 5)]     // số đúng lớn hơn tổng (dữ liệu bẩn) ⇒ kẹp lại, không tính thành > 100%
    [InlineData(-2, 5)]
    public void Decide_DauVaoBatThuong_KhongNem(int dung, int tong)
    {
        var v = Decide(dung, tong, 1);
        Assert.False(string.IsNullOrWhiteSpace(v.Message));
        if (tong == 0) Assert.Equal(TutorDecision.Reteach, v.Decision);
    }

    // ── Lời nhắc ──────────────────────────────────────────────────────────────────────────────

    [Fact]
    public void BuildLessonPrompt_DanhSoDoanVaNhacCauSai()
    {
        var p = BuildLessonPrompt("TCP", new[] { "Đoạn một.", "Đoạn hai." }, Style.Analogy,
            new[] { new Mistake("TCP có kết nối không?", "Không", "Có", null) });

        Assert.Contains("[1] Đoạn một.", p);
        Assert.Contains("[2] Đoạn hai.", p);
        Assert.Contains("phép so sánh đời thường", p);
        Assert.Contains("TCP có kết nối không?", p);
        Assert.Contains("Đáp án đúng: Có", p);
    }

    [Fact]
    public void BuildLessonPrompt_GioiHanSoDoanVaDoDai()
    {
        var dai = new string('x', 5000);
        var p = BuildLessonPrompt("TCP", Enumerable.Repeat(dai, 10).ToList(), Style.Standard, null);
        Assert.DoesNotContain("[5]", p);
        Assert.True(p.Length < MaxLessonContextChars + 3000, "lời nhắc phình quá giới hạn ngữ cảnh");
    }

    [Fact]
    public void BuildLessonPrompt_LanDauKhongCoKhoiCauSai()
        => Assert.DoesNotContain("làm sai các câu", BuildLessonPrompt("TCP", new[] { "Đoạn." }, Style.Standard, Array.Empty<Mistake>()));
}
