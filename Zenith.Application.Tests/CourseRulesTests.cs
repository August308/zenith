using Xunit;
using Zenith.Application.Features.Courses;
using Zenith.Domain.Enums;

namespace Zenith.Application.Tests;

/// <summary>🆕 (2026-09-12, đợt 10) Bảng quyết định quyền đọc + luật duyệt câu hỏi.</summary>
public class CourseRulesTests
{
    [Fact] public void ChuSoHuu_LuonDuocDoc() => Assert.True(CourseRules.CanRead(true, false, false, false, false, false));
    [Fact] public void DoCaNhanNguoiKhac_KeCaAdmin_KhongDuocDoc() => Assert.False(CourseRules.CanRead(false, false, true, true, true, true));
    [Fact] public void Admin_DocDuocDoKhoaHoc_DeDuyet() => Assert.True(CourseRules.CanRead(false, true, true, false, false, false));
    [Fact] public void SinhVien_DuDieuKien_DuocDoc() => Assert.True(CourseRules.CanRead(false, true, false, true, true, true));

    [Theory]
    [InlineData(false, true, true)]   // chưa ghi danh
    [InlineData(true, false, true)]   // khoá còn nháp
    [InlineData(true, true, false)]   // quiz chưa duyệt
    public void SinhVien_ThieuMotDieuKien_KhongDuocDoc(bool enrolled, bool coursePub, bool itemPub)
        => Assert.False(CourseRules.CanRead(false, true, false, enrolled, coursePub, itemPub));

    [Fact] public void KhoaHoc_TenTrong_BaoLoi() => Assert.Single(CourseRules.Validate("  ", null));
    [Fact] public void KhoaHoc_HopLe() => Assert.Empty(CourseRules.Validate("CSDL", "Mô tả"));

    [Fact]
    public void DuyetCau_DapAnKhongKhopLuaChon_BaoLoi()
    {
        var opts = new List<string> { "A. Khoá chính (PK)", "B. Khoá ngoại" };
        var loi = QuizReviewRules.Validate(QuestionType.MultipleChoice, "Câu?", opts, "A. Khoá chính", "CSDL");
        Assert.Contains(loi, l => l.Contains("NGUYÊN VĂN"));
    }

    [Fact]
    public void DuyetCau_HopLe_KhongLoi()
    {
        var opts = QuizReviewRules.ParseOptions("A. Một\r\n\r\nB. Hai\n");
        Assert.Equal(2, opts.Count);
        Assert.Empty(QuizReviewRules.Validate(QuestionType.MultipleChoice, "Câu?", opts, "B. Hai", "Số"));
    }

    [Fact]
    public void DuyetCau_LuaChonTrung_BaoLoi()
        => Assert.Contains(QuizReviewRules.Validate(QuestionType.MultipleChoice, "C", new() { "X", "X" }, "X", "T"), l => l.Contains("trùng"));

    [Fact]
    public void DuyetCau_DienKhuyet_KhongCanLuaChon()
        => Assert.Empty(QuizReviewRules.Validate(QuestionType.FillInBlank, "Thủ đô VN là ___", new(), "Hà Nội", "Địa lý"));

    [Fact]
    public void OptionsJson_Hong_TraRong() => Assert.Empty(QuizReviewRules.OptionsFromJson("{hỏng"));
}

/// <summary>🆕 (2026-09-13, đợt 11) Tiến độ khoá học.</summary>
public class CourseProgressTests
{
    [Theory]
    [InlineData(0, 0, 0)]      // khoá rỗng ⇒ 0%, không phải 100%
    [InlineData(0, 4, 0)]
    [InlineData(1, 3, 33)]
    [InlineData(2, 4, 50)]
    [InlineData(4, 4, 100)]
    [InlineData(9, 4, 100)]    // làm nhiều lượt hơn số quiz vẫn chặn ở 100
    [InlineData(-1, 4, 0)]
    public void PhanTramTienDo(int done, int total, int mongDoi)
        => Assert.Equal(mongDoi, Zenith.Application.Features.Courses.CourseRules.ProgressPercent(done, total));
}
