using Xunit;
using Zenith.Application.Features.Quizzes;

namespace Zenith.Application.Tests;

/// <summary>
/// 🆕 (2026-09-18, đợt 15) Kiểm sai số chuẩn của θ.
///
/// Con số này vốn đã được vòng lặp Newton tính ra rồi vứt đi, nên θ của người trả lời 3 câu và
/// của người trả lời 300 câu trông y hệt nhau. Giờ nó được trả ra.
/// </summary>
public class AbilityErrorTests
{
    private static List<AbilityEstimator.Response> Bo(int soCau, bool dung, double doKho = 0)
        => Enumerable.Range(0, soCau).Select(_ => new AbilityEstimator.Response(doKho, dung)).ToList();

    [Fact]
    public void ChuaTraLoiCauNao_ThiSaiSoBang1_VaThetaBang0()
    {
        var (theta, se) = AbilityEstimator.EstimateWithError(new List<AbilityEstimator.Response>());
        Assert.Equal(0, theta, 6);
        Assert.Equal(1.0, se, 6);
    }

    [Fact]
    public void CangNhieuCau_SaiSoCangNho()
    {
        var it = AbilityEstimator.EstimateWithError(Bo(3, true));
        var nhieu = AbilityEstimator.EstimateWithError(Bo(30, true));
        Assert.True(nhieu.StandardError < it.StandardError);
    }

    [Fact]
    public void SaiSoLuonDuongVaHuuHan()
    {
        foreach (var n in new[] { 0, 1, 5, 50 })
        {
            var (_, se) = AbilityEstimator.EstimateWithError(Bo(n, n % 2 == 0));
            Assert.True(se > 0 && double.IsFinite(se), $"n={n} cho sai số {se}");
        }
    }

    [Fact]
    public void ThetaKhopVoiBanKhongCoSaiSo()
    {
        var bo = Bo(10, true, 0.5);
        Assert.Equal(AbilityEstimator.Estimate(bo), AbilityEstimator.EstimateWithError(bo).Theta, 9);
    }

    [Fact]
    public void LamDungCauKho_ThiNangLucCaoHonLamDungCauDe()
    {
        var de = AbilityEstimator.EstimateWithError(Bo(10, true, -1.5)).Theta;
        var kho = AbilityEstimator.EstimateWithError(Bo(10, true, 1.5)).Theta;
        Assert.True(kho > de, $"làm đúng câu khó ({kho}) phải cho θ cao hơn câu dễ ({de})");
    }
}
