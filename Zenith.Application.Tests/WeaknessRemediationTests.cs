using Xunit;
using Zenith.Application.Features.Analysis;
using Zenith.Application.Features.Analysis.Remediation;
using Zenith.Domain.Enums;
using static Zenith.Application.Features.Analysis.RemediationPolicy;

namespace Zenith.Application.Tests;

/// <summary>
/// 🆕 (2026-10-26, đợt 29) Test cho hồ sơ điểm yếu + vòng chữa: lọc nhãn rỗng nghĩa, chẩn đoán 6 yếu tố, luật chuyển
/// giai đoạn (câu mới · đổi dạng · nâng mức · kiểm trễ 1-3-7) và bộ đọc JSON của AI. Đây là phần signature của đồ án
/// nên mỗi nhánh quyết định đều có test, kể cả nhánh "trượt" — nhánh dễ viết sai mà giao diện không lộ ra.
/// </summary>
public class WeaknessRemediationTests
{
    private static readonly DateTime T0 = new(2026, 10, 1, 8, 0, 0, DateTimeKind.Utc);

    // ── TopicFilter ───────────────────────────────────────────────────────────────────────────

    [Theory]
    [InlineData("Thông tin tài liệu")]
    [InlineData("MỤC LỤC")]
    [InlineData("Muc luc")]
    [InlineData("Mục lục chương 2")]
    [InlineData("Giới thiệu")]
    [InlineData("  ")]
    [InlineData(null)]
    public void TopicFilter_NhanRongNghia_BiLoai(string? t) => Assert.True(TopicFilter.IsMeaningless(t));

    [Theory]
    [InlineData("Tổng quan hệ thống")]   // nội dung thật của môn Phân tích thiết kế — KHÔNG được lọc nhầm
    [InlineData("Khoá ngoại")]
    [InlineData("Bắt tay ba bước TCP")]
    public void TopicFilter_KhaiNiemThat_GiuLai(string t) => Assert.False(TopicFilter.IsMeaningless(t));

    // ── WeaknessDiagnosis ─────────────────────────────────────────────────────────────────────

    private static WeaknessDiagnosis.Answer A(string topic, bool ok, string? chosen = null, double diff = 0.5, double? sec = null, DateTime? at = null, Guid? qid = null)
        => new(topic, qid ?? Guid.NewGuid(), ok, chosen ?? (ok ? "đúng" : "sai-" + Guid.NewGuid().ToString("N")[..4]), "đúng",
               QuestionType.MultipleChoice, diff, sec, at ?? T0, null, "Câu hỏi " + topic);

    [Fact]
    public void Diagnose_CungDapAnSaiLapLai_LaHieuNham_VaGhiLaiDapAnNham()
    {
        var ds = new List<WeaknessDiagnosis.Answer>
        {
            A("TCP", true), A("TCP", false, "UDP"), A("TCP", false, "UDP"), A("TCP", false, "UDP"), A("TCP", false, "IP"),
        };
        var d = Assert.Single(WeaknessDiagnosis.Diagnose(ds, null, T0));
        Assert.True(d.IsWeak);
        Assert.Equal(WeaknessDiagnosis.Factor.HieuNham, d.Primary);
        Assert.Equal("UDP", d.Misconception);
        Assert.Contains(d.Factors, f => f.Factor == WeaknessDiagnosis.Factor.HieuNham && f.Evidence.Contains("UDP"));
    }

    [Fact]
    public void Diagnose_DungTruocKhoangNghiRoiSai_LaQuen()
    {
        var ds = new List<WeaknessDiagnosis.Answer>
        {
            A("Khoá ngoại", true, at: T0), A("Khoá ngoại", true, at: T0.AddHours(1)), A("Khoá ngoại", true, at: T0.AddHours(2)),
            A("Khoá ngoại", false, "x", at: T0.AddDays(10)), A("Khoá ngoại", false, "y", at: T0.AddDays(10).AddHours(1)),
            A("Khoá ngoại", false, "z", at: T0.AddDays(10).AddHours(2)),
        };
        var d = Assert.Single(WeaknessDiagnosis.Diagnose(ds, null, T0.AddDays(11)));
        Assert.Equal(WeaknessDiagnosis.Factor.Quen, d.Primary);
    }

    [Fact]
    public void Diagnose_SaiNhanhHonHanNhipThuong_LaVoi()
    {
        var ds = new List<WeaknessDiagnosis.Answer>();
        for (var i = 0; i < 8; i++) ds.Add(A("Chỉ mục", true, sec: 20));          // nhịp bình thường ≈ 20 giây
        ds.Add(A("Giao dịch", true, sec: 20)); ds.Add(A("Giao dịch", true, sec: 20));
        ds.Add(A("Giao dịch", false, "a", sec: 2)); ds.Add(A("Giao dịch", false, "b", sec: 2)); ds.Add(A("Giao dịch", false, "c", sec: 3));
        var d = WeaknessDiagnosis.Diagnose(ds, null, T0).Single(x => x.Topic == "Giao dịch");
        Assert.Equal(WeaknessDiagnosis.Factor.Voi, d.Primary);
    }

    [Fact]
    public void Diagnose_SaiCauDe_LaChuaNam()
    {
        var ds = new List<WeaknessDiagnosis.Answer>
        {
            A("Chuẩn hoá", false, "a", diff: -1), A("Chuẩn hoá", false, "b", diff: -1), A("Chuẩn hoá", false, "c", diff: -0.5), A("Chuẩn hoá", true, diff: 1),
        };
        var d = Assert.Single(WeaknessDiagnosis.Diagnose(ds, null, T0));
        Assert.Equal(WeaknessDiagnosis.Factor.ChuaNam, d.Primary);
    }

    [Fact]
    public void Diagnose_ChuDeNenYeu_LaHongNen()
    {
        var ds = new List<WeaknessDiagnosis.Answer>
        {
            A("Khoá chính", false, "a"), A("Khoá chính", false, "b"), A("Khoá chính", false, "c"), A("Khoá chính", true),
            A("Khoá ngoại", false, "d"), A("Khoá ngoại", false, "e"), A("Khoá ngoại", true), A("Khoá ngoại", true),
        };
        IReadOnlyList<string> Nen(string t) => t == "Khoá ngoại" ? new[] { "Khoá chính" } : Array.Empty<string>();
        var d = WeaknessDiagnosis.Diagnose(ds, Nen, T0).Single(x => x.Topic == "Khoá ngoại");
        Assert.Contains("Khoá chính", d.WeakPrerequisites);
        Assert.Contains(d.Factors, f => f.Factor == WeaknessDiagnosis.Factor.HongNen);
    }

    [Fact]
    public void Diagnose_BoNhanRongNghia_VaKhongKetLuanKhiItCau()
    {
        var ds = new List<WeaknessDiagnosis.Answer>
        {
            A("Thông tin tài liệu", false, "a"), A("Thông tin tài liệu", false, "b"), A("Thông tin tài liệu", false, "c"),
            A("UDP", false, "a"), A("UDP", false, "b"),
        };
        var d = Assert.Single(WeaknessDiagnosis.Diagnose(ds, null, T0));
        Assert.Equal("UDP", d.Topic);
        Assert.False(d.Enough);
        Assert.False(d.IsWeak);
        Assert.Null(d.Primary);
    }

    [Fact]
    public void Verdict_KhongCoDuLieu_NoiRo() =>
        Assert.Contains("Chưa đủ dữ liệu", WeaknessDiagnosis.Verdict(new List<WeaknessDiagnosis.TopicDiagnosis>()));

    // ── RemediationPolicy: chọn câu ───────────────────────────────────────────────────────────

    private static PoolItem P(int n, QuestionType t, int level, bool seen = false) => new(new Guid(n, 0, 0, new byte[8]), t, level, seen);

    [Fact]
    public void PickCheck_LuotDau_ChiCauChuaGap_CoVanDung_ItNhatHaiDang()
    {
        var kho = new List<PoolItem>
        {
            P(1, QuestionType.MultipleChoice, 1), P(2, QuestionType.MultipleChoice, 2), P(3, QuestionType.TrueFalse, 1),
            P(4, QuestionType.FillInBlank, 3), P(5, QuestionType.MultipleChoice, 3), P(6, QuestionType.TrueFalse, 2),
            P(7, QuestionType.MultipleChoice, 3, seen: true), P(8, QuestionType.FillInBlank, 3, seen: true),
        };
        var chon = PickCheck(kho, initial: true);
        Assert.Equal(InitialCheckSize, chon.Count);
        Assert.Equal(chon.Count, chon.Distinct().Count());
        var cau = chon.Select(id => kho.Single(k => k.Id == id)).ToList();
        Assert.All(cau, c => Assert.False(c.Seen));
        Assert.Contains(cau, c => c.Level >= VanDung);
        Assert.True(cau.Select(c => c.Type).Distinct().Count() >= 2);
        Assert.Equal(chon, PickCheck(kho, initial: true));   // tất định
    }

    [Fact]
    public void PickCheck_KiemTre_BaCau_KhoCanThiTraItHon()
    {
        var kho = new List<PoolItem> { P(1, QuestionType.MultipleChoice, 2), P(2, QuestionType.TrueFalse, 1), P(3, QuestionType.MultipleChoice, 1, true) };
        Assert.Equal(2, PickCheck(kho, initial: false).Count);
        Assert.Empty(PickCheck(null, initial: false));
    }

    // ── RemediationPolicy: lượt kiểm đầu ──────────────────────────────────────────────────────

    private static ItemResult R(int n, QuestionType t, int level, bool ok) => new(new Guid(n, 0, 0, new byte[8]), t, level, ok);

    [Fact]
    public void LuotDau_Dat_KhiDuCau_DuDang_CoVanDung_HenKiemSau1Ngay()
    {
        var r = new[] { R(1, QuestionType.MultipleChoice, 1, true), R(2, QuestionType.TrueFalse, 2, true), R(3, QuestionType.FillInBlank, 3, true),
                        R(4, QuestionType.MultipleChoice, 2, true), R(5, QuestionType.MultipleChoice, 1, false) };
        var o = AfterInitialCheck(r, T0, poolHasLevel3: true, poolHasTwoTypes: true);
        Assert.True(o.Passed);
        Assert.Equal(Stage.DatTam, o.Stage);
        Assert.Equal(T0.AddDays(1), o.NextCheckAt);
        Assert.False(o.Reteach);
    }

    [Fact]
    public void LuotDau_Truot_KhiSaiCauVanDung_DuDung4Cau()
    {
        var r = new[] { R(1, QuestionType.MultipleChoice, 1, true), R(2, QuestionType.TrueFalse, 2, true), R(3, QuestionType.FillInBlank, 3, false),
                        R(4, QuestionType.MultipleChoice, 2, true), R(5, QuestionType.MultipleChoice, 1, true) };
        var o = AfterInitialCheck(r, T0, true, true);
        Assert.False(o.Passed);
        Assert.Equal(Stage.DangChua, o.Stage);
        Assert.True(o.Reteach);
        Assert.Contains("vận dụng", o.Message);
    }

    [Fact]
    public void LuotDau_Truot_KhiChiDungMotDang()
    {
        var r = new[] { R(1, QuestionType.MultipleChoice, 3, true), R(2, QuestionType.MultipleChoice, 2, true), R(3, QuestionType.MultipleChoice, 1, true),
                        R(4, QuestionType.MultipleChoice, 2, true), R(5, QuestionType.TrueFalse, 1, false) };
        Assert.False(AfterInitialCheck(r, T0, true, true).Passed);
        // Kho chỉ có một dạng thì không đòi hai dạng (tiêu chí không thể đạt thì không được đặt ra).
        Assert.True(AfterInitialCheck(r, T0, true, poolHasTwoTypes: false).Passed);
    }

    [Fact]
    public void LuotDau_RongKhongBaoGioDat() => Assert.False(AfterInitialCheck(Array.Empty<ItemResult>(), T0, false, false).Passed);

    // ── RemediationPolicy: kiểm trễ 1 · 3 · 7 ────────────────────────────────────────────────

    private static ItemResult[] Tre(int dung) => Enumerable.Range(1, 3).Select(i => R(i, QuestionType.MultipleChoice, 2, i <= dung)).ToArray();

    [Fact]
    public void KiemTre_QuaLan1_HenSau3Ngay_QuaLan3_DaVung()
    {
        var l1 = AfterDelayedCheck(0, Tre(2), T0);
        Assert.Equal(Stage.DatTam, l1.Stage);
        Assert.Equal(1, l1.CheckRound);
        Assert.Equal(T0.AddDays(3), l1.NextCheckAt);

        var l2 = AfterDelayedCheck(1, Tre(3), T0);
        Assert.Equal(T0.AddDays(7), l2.NextCheckAt);

        var l3 = AfterDelayedCheck(2, Tre(2), T0);
        Assert.Equal(Stage.DaVung, l3.Stage);
        Assert.Null(l3.NextCheckAt);
    }

    [Fact]
    public void KiemTre_Truot_QuayVeDangChua_VongKiemBatDauLai()
    {
        var o = AfterDelayedCheck(2, Tre(1), T0);
        Assert.False(o.Passed);
        Assert.Equal(Stage.DangChua, o.Stage);
        Assert.Equal(0, o.CheckRound);
        Assert.True(o.Reteach);
    }

    [Fact]
    public void IsDue_ChiKhiDatTamVaToiGio()
    {
        Assert.True(IsDue(Stage.DatTam, T0, T0));
        Assert.False(IsDue(Stage.DatTam, T0.AddMinutes(1), T0));
        Assert.False(IsDue(Stage.DangChua, T0, T0));
        Assert.False(IsDue(Stage.DatTam, null, T0));
    }

    // ── RemediationPolicy: thuộc đáp án, tái phát, tỉ lệ bền ─────────────────────────────────

    [Theory]
    [InlineData(8, 10, 1, 5, true)]
    [InlineData(8, 10, 3, 5, false)]    // câu mới cũng đúng nhiều ⇒ hiểu thật
    [InlineData(2, 2, 0, 3, false)]     // quá ít câu cũ ⇒ chưa kết luận
    [InlineData(5, 10, 0, 5, false)]    // câu cũ cũng sai ⇒ chưa nắm, không phải thuộc đáp án
    public void IsRote(int oc, int ot, int nc, int nt, bool mongDoi) => Assert.Equal(mongDoi, RemediationPolicy.IsRote(oc, ot, nc, nt));

    [Fact]
    public void ShouldRelapse_HaiTrongBaLanGanNhatSai()
    {
        Assert.True(ShouldRelapse(new[] { true, true, false, true, false }));
        Assert.False(ShouldRelapse(new[] { false, false, true, true, true }));
        Assert.False(ShouldRelapse(new[] { false, false }));
        Assert.False(ShouldRelapse(null));
    }

    [Fact]
    public void DurableRate_VaNeedsExplanation()
    {
        Assert.Null(DurableRate(0, 0));
        Assert.Equal((double?)75, DurableRate(3, 1));
        Assert.True(NeedsExplanation(WeaknessDiagnosis.Factor.ChuaNam));
        Assert.True(NeedsExplanation(WeaknessDiagnosis.Factor.HieuNham));
        Assert.False(NeedsExplanation(WeaknessDiagnosis.Factor.Voi));
        Assert.Equal(1, Step(Stage.TaiPhat));
        Assert.False(IsOpen(Stage.DaVung));
    }

    // ── RemediationPrompts ────────────────────────────────────────────────────────────────────

    [Fact]
    public void ParsePool_ChuanHoaDapAn_BoCauHong_KepMuc()
    {
        var json = "Đây là kết quả:\n```json\n{\"questions\":[" +
            "{\"type\":\"mc\",\"level\":5,\"content\":\"Giao thức nào bảo đảm truyền tin cậy?\",\"options\":[\"A. TCP\",\"B. UDP\",\"C. ICMP\",\"D. ARP\"],\"correctAnswer\":\"TCP\",\"explanation\":\"TCP có xác nhận.\"}," +
            "{\"type\":\"tf\",\"level\":1,\"content\":\"UDP có bắt tay ba bước.\",\"options\":[],\"correctAnswer\":\"false\"}," +
            "{\"type\":\"fill\",\"level\":2,\"content\":\"Ở bước cuối của bắt tay ba bước, máy khách gửi gói ___.\",\"options\":[\"x\"],\"correctAnswer\":\"ACK\"}," +
            "{\"type\":\"mc\",\"level\":2,\"content\":\"Câu hỏng\",\"options\":[\"A. a\",\"B. b\",\"C. c\"],\"correctAnswer\":\"Z\"}" +
            "]}\n```";
        var ds = RemediationPrompts.ParsePool(json, "TCP");
        Assert.Equal(3, ds.Count);
        Assert.Equal("A. TCP", ds[0].CorrectAnswer);
        Assert.Equal(3, ds[0].CognitiveLevel);
        Assert.Equal(QuestionType.TrueFalse, ds[1].Type);
        Assert.Equal("Sai", ds[1].CorrectAnswer);
        Assert.Equal(QuestionType.FillInBlank, ds[2].Type);
        Assert.Equal("[]", ds[2].OptionsJson);
        Assert.Equal(new[] { 0, 1, 2 }, ds.Select(q => q.OrderIndex));
        Assert.All(ds, q => Assert.Equal("TCP", q.Topic));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("{\"questions\":[{\"type\":\"mc\",\"content\":\"Cụt")]
    [InlineData("không phải json")]
    public void ParsePool_JsonHong_TraRong_KhongNem(string? json) => Assert.Empty(RemediationPrompts.ParsePool(json, "TCP"));

    [Fact]
    public void ParseGrade_DocDiem_KepBien_VaTuChoiKhiThieuDiem()
    {
        var g = RemediationPrompts.ParseGrade("{\"score\":150,\"covered\":[\"ý 1\"],\"missing\":[\"ý 2\",\"\"],\"feedback\":\"Thêm ví dụ.\"}");
        Assert.NotNull(g);
        Assert.Equal(100, g!.Score);
        Assert.Single(g.Covered);
        Assert.Single(g.Missing);
        Assert.Null(RemediationPrompts.ParseGrade("{\"covered\":[]}"));
        Assert.Null(RemediationPrompts.ParseGrade("rác"));
    }

    [Fact]
    public void BuildPoolPrompt_CoHieuNham_DanAiRaCauBayDungChoDo()
    {
        var p = RemediationPrompts.BuildPoolPrompt("TCP", "Đoạn tài liệu.", PoolTarget, "UDP cũng bắt tay");
        Assert.Contains("UDP cũng bắt tay", p);
        Assert.Contains("___", p);
        Assert.Contains(PoolTarget.ToString(), p);
        Assert.DoesNotContain("HIỂU NHẦM", RemediationPrompts.BuildPoolPrompt("TCP", "Đoạn.", 14, null));
    }

    [Fact]
    public void ReadEvidence_JsonHong_TraMacDinh()
    {
        Assert.Empty(RemediationService.ReadEvidence("{hỏng").Lines);
        Assert.Empty(RemediationService.ReadEvidence(null).WeakPrerequisites);
        Assert.Empty(RemediationService.DocDangCho("[không phải guid]"));
    }
}
