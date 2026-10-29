using Xunit;
using Zenith.Application.Features.Export;

namespace Zenith.Application.Tests;

/// <summary>🆕 (2026-09-13, đợt 12) Gói ôn thi — kiểm cấu trúc tệp và các ca rỗng.</summary>
public class RevisionPackBuilderTests
{
    private static readonly DateTime Now = new(2026, 9, 13, 21, 30, 0);
    private static string Dung(
        IReadOnlyList<RevisionPackBuilder.WeakTopic>? y = null,
        IReadOnlyList<RevisionPackBuilder.Mistake>? s = null,
        IReadOnlyList<RevisionPackBuilder.Note>? g = null)
        => RevisionPackBuilder.Build("August", Now, 62.5, "Trung bình", y, s, g);

    private static RevisionPackBuilder.Mistake M(string cau, int ngay = 13)
        => new(cau, "A. Đúng", "B. Sai", "Vì A mới là khoá chính", "CSDL", new DateTime(2026, 9, ngay));

    [Fact]
    public void CoDuBaMuc_KeCaKhiRong()
    {
        var vb = Dung();
        Assert.Contains("## 1. Chủ đề cần ôn trước", vb);
        Assert.Contains("## 2. Câu bạn từng làm sai (0)", vb);
        Assert.Contains("## 3. Ghi chú của bạn (0)", vb);
        // Mục rỗng phải NÓI RÕ vì sao rỗng, không để trống trơn
        Assert.Contains("Chưa có câu nào sai", vb);
        Assert.Contains("chưa ghi chú gì", vb);
    }

    [Fact]
    public void CoTenNguoiHocVaSoLieuTongQuat()
    {
        var vb = Dung();
        Assert.Contains("August", vb);
        // 62.5 định dạng "0" làm tròn RA XA số 0 (khác Math.Round kiểu ngân hàng) ⇒ 63
        Assert.Contains("63%", vb);
        Assert.Contains("Trung bình", vb);
        Assert.Contains("21:30 13/09/2026", vb);
    }

    [Fact]
    public void ChuDeYeu_YeuNhatDungTruoc_VaLaBangMarkdown()
    {
        var vb = Dung(y: new[]
        {
            new RevisionPackBuilder.WeakTopic("Kiến trúc", 60, 2, 5),
            new RevisionPackBuilder.WeakTopic("Chỉ mục", 20, 4, 5),
        });
        Assert.Contains("| Chủ đề | Độ chính xác | Sai/Tổng |", vb);
        Assert.True(vb.IndexOf("Chỉ mục") < vb.IndexOf("Kiến trúc"));
    }

    [Fact]
    public void CauSai_MoiNhatTruoc_VaCoDapAnDung()
    {
        var vb = Dung(s: new[] { M("Câu cũ", 1), M("Câu mới", 12) });
        Assert.True(vb.IndexOf("Câu mới") < vb.IndexOf("Câu cũ"));
        Assert.Contains("✅ Đáp án đúng: **A. Đúng**", vb);
        Assert.Contains("Bạn đã chọn: B. Sai", vb);
    }

    [Fact]
    public void CauSai_BoTrong_HienRoLaBoTrong()
    {
        var vb = Dung(s: new[] { new RevisionPackBuilder.Mistake("C", "A", "  ", null, "T", Now) });
        Assert.Contains("_(bỏ trống)_", vb);
    }

    [Fact]
    public void CatSoCauSaiOTran()
    {
        var nhieu = Enumerable.Range(0, RevisionPackBuilder.MaxMistakes + 15).Select(i => M("Câu " + i)).ToList();
        var vb = Dung(s: nhieu);
        Assert.Contains($"## 2. Câu bạn từng làm sai ({RevisionPackBuilder.MaxMistakes})", vb);
    }

    [Fact]
    public void GhiChu_NhomTheoTaiLieu()
    {
        var vb = Dung(g: new[]
        {
            new RevisionPackBuilder.Note("Bài 1", 3, "Nhớ định nghĩa", "Dự án là..."),
            new RevisionPackBuilder.Note("Bài 1", 1, null, null),
            new RevisionPackBuilder.Note("Bài 2", 5, "Xem lại sơ đồ", null),
        });
        Assert.Contains("### Bài 1", vb);
        Assert.Contains("### Bài 2", vb);
        Assert.Contains("_chỉ tô sáng_", vb);
        Assert.True(vb.IndexOf("(đoạn 1)") < vb.IndexOf("(đoạn 3)"));   // trong một tài liệu, sắp theo đoạn
    }

    [Fact]
    public void ThoatDauGachDung_DeKhongVoBangMarkdown()
    {
        var vb = Dung(y: new[] { new RevisionPackBuilder.WeakTopic("A | B", 10, 1, 2) });
        Assert.Contains("A \\| B", vb);
    }

    [Fact]
    public void GhiChuNhieuDong_DonVeMotDong()
    {
        var vb = Dung(g: new[] { new RevisionPackBuilder.Note("D", 1, "dòng 1\ndòng 2", null) });
        Assert.DoesNotContain("dòng 1\ndòng 2", vb);
        Assert.Contains("dòng 1 dòng 2", vb);
    }

    [Fact]
    public void TenTep_CoNgayGio()
        => Assert.Equal("goi-on-thi-20260913-2130.md", RevisionPackBuilder.SuggestFileName(Now));
}
