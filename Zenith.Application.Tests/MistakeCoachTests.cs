using Xunit;
using Zenith.Application.Features.Quizzes;
using Zenith.Domain.Enums;

namespace Zenith.Application.Tests;

/// <summary>🆕 (2026-09-13, đợt 12) Prompt dạy lại câu sai — test khoá những mảnh BẮT BUỘC có mặt.</summary>
public class MistakeCoachTests
{
    private static readonly List<string> Opts = new() { "A. Khoá chính", "B. Khoá ngoại", "C. Chỉ mục" };

    [Fact]
    public void Prompt_CoDuCauHoi_PhuongAnChon_VaDapAnDung()
    {
        var p = MistakeCoach.BuildPrompt(QuestionType.MultipleChoice, "Khoá nào định danh duy nhất một dòng?",
            Opts, "A. Khoá chính", "B. Khoá ngoại", "CSDL", null);
        Assert.Contains("Khoá nào định danh duy nhất một dòng?", p);
        Assert.Contains("Người học đã chọn: B. Khoá ngoại", p);
        Assert.Contains("Đáp án đúng: A. Khoá chính", p);
        Assert.Contains("Chủ đề: CSDL", p);
        Assert.Contains("C. Chỉ mục", p);   // phải liệt kê cả phương án nhiễu
    }

    [Fact]
    public void Prompt_BoTrong_NoiRoLaBoTrong()
    {
        var p = MistakeCoach.BuildPrompt(QuestionType.MultipleChoice, "Câu?", Opts, "A. Khoá chính", "   ", null, null);
        Assert.Contains("ĐỂ TRỐNG", p);
        Assert.DoesNotContain("Người học đã chọn", p);
    }

    [Fact]
    public void Prompt_DienKhuyet_KhongLietKePhuongAn()
    {
        var p = MistakeCoach.BuildPrompt(QuestionType.FillInBlank, "Thủ đô VN là ___", Opts, "Hà Nội", "Huế", null, null);
        Assert.DoesNotContain("Các phương án", p);
    }

    [Fact]
    public void Prompt_CatTrichDanQuaDai()
    {
        var dai = new string('x', MistakeCoach.MaxExcerpt + 500);
        var p = MistakeCoach.BuildPrompt(QuestionType.MultipleChoice, "Câu?", Opts, "A", "B", null, dai);
        Assert.Contains("…", p);
        Assert.True(p.Length < dai.Length);
    }

    [Fact] public void DonDapAn_RongThiTraNull() => Assert.Null(MistakeCoach.Sanitize("   "));
    [Fact] public void DonDapAn_CatKhiQuaDai()
        => Assert.Equal(MistakeCoach.MaxAnswer + 1, MistakeCoach.Sanitize(new string('y', MistakeCoach.MaxAnswer + 200))!.Length);
    [Fact] public void DonDapAn_GiuNguyenKhiVua() => Assert.Equal("Ngắn gọn.", MistakeCoach.Sanitize("  Ngắn gọn.  "));
}
