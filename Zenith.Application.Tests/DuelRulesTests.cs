using Xunit;
using Zenith.Application.Features.Quizzes;

namespace Zenith.Application.Tests;

/// <summary>🆕 (2026-09-13, đợt 12) Luật thi đấu 1-1.</summary>
public class DuelRulesTests
{
    [Fact]
    public void MaPhong_DungDoDai_VaKhongCoKyTuDeDocNham()
    {
        var r = new Random(42);
        for (var i = 0; i < 200; i++)
        {
            var ma = DuelRules.NewCode(r);
            Assert.Equal(DuelRules.CodeLength, ma.Length);
            Assert.DoesNotContain('0', ma);
            Assert.DoesNotContain('O', ma);
            Assert.DoesNotContain('1', ma);
            Assert.DoesNotContain('I', ma);
            Assert.True(DuelRules.IsValidCode(ma));
        }
    }

    [Theory]
    [InlineData("abcde", true)]     // chữ thường vẫn hợp lệ sau khi chuẩn hoá
    [InlineData("  ABCDE  ", true)]
    [InlineData("ABCD", false)]
    [InlineData("ABCDEF", false)]
    [InlineData("ABCD0", false)]    // số 0 không nằm trong bảng chữ
    [InlineData("", false)]
    [InlineData(null, false)]
    public void KiemMaPhong(string? ma, bool mongDoi) => Assert.Equal(mongDoi, DuelRules.IsValidCode(ma));

    [Fact] public void ChuanHoaMa_VeChuHoa() => Assert.Equal("ABCDE", DuelRules.Normalize(" abcde "));

    [Fact] public void SaiThiKhongCoDiem() => Assert.Equal(0, DuelRules.PointsFor(false, DuelRules.QuestionSeconds));
    [Fact] public void DungVaNhanhNhat_Duoc150() => Assert.Equal(150, DuelRules.PointsFor(true, DuelRules.QuestionSeconds));
    [Fact] public void DungVaHetGio_Duoc100() => Assert.Equal(100, DuelRules.PointsFor(true, 0));

    [Fact]
    public void NhanhMaSai_KhongBaoGioThangChamMaDung()
        => Assert.True(DuelRules.PointsFor(true, 0) > DuelRules.PointsFor(false, DuelRules.QuestionSeconds));

    [Fact]
    public void ThoiGianAmHoacVuotTran_VanKep()
    {
        Assert.Equal(100, DuelRules.PointsFor(true, -5));
        Assert.Equal(150, DuelRules.PointsFor(true, 9999));
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(3, 3)]
    [InlineData(50, DuelRules.MaxQuestions)]
    public void SoCauCuaTran(int kho, int mongDoi) => Assert.Equal(mongDoi, DuelRules.QuestionCountFor(kho));

    [Fact]
    public void KetQuaTran()
    {
        Assert.Equal(DuelRules.Outcome.Win, DuelRules.ResultFor(300, 200));
        Assert.Equal(DuelRules.Outcome.Lose, DuelRules.ResultFor(100, 200));
        Assert.Equal(DuelRules.Outcome.Draw, DuelRules.ResultFor(200, 200));
        Assert.Equal("Hoà", DuelRules.OutcomeLabel(DuelRules.Outcome.Draw));
    }
}
