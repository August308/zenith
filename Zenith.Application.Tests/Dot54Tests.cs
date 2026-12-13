using Xunit;
using Zenith.Application.Common;

namespace Zenith.Application.Tests;

/// <summary>
/// 🆕 (2026-12-13, đợt 54) Luật đọc công tắc nhóm chức năng. Điều quan trọng nhất cần giữ: thiếu hoặc gõ sai giá trị
/// thì nhóm game vẫn TẮT — một lỗi gõ trên Render không được âm thầm bật lại thứ đang muốn ẩn trước hội đồng.
/// </summary>
public class Dot54Tests
{
    [Theory]
    [InlineData("true")]
    [InlineData("True")]
    [InlineData(" 1 ")]
    [InlineData("on")]
    [InlineData("YES")]
    public void ParseSwitch_GiaTriBat(string raw) => Assert.True(FeatureFlags.ParseSwitch(raw, macDinh: false));

    [Theory]
    [InlineData("false")]
    [InlineData("0")]
    [InlineData("off")]
    [InlineData("No")]
    public void ParseSwitch_GiaTriTat(string raw) => Assert.False(FeatureFlags.ParseSwitch(raw, macDinh: true));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("ture")]       // gõ nhầm
    [InlineData("bật")]
    public void ParseSwitch_ThieuHoacLa_LayMacDinh(string? raw)
    {
        Assert.False(FeatureFlags.ParseSwitch(raw, macDinh: false));
        Assert.True(FeatureFlags.ParseSwitch(raw, macDinh: true));
    }

    [Fact]
    public void FromConfig_KhongCauHinh_NhomGameTat() => Assert.False(FeatureFlags.FromConfig(null).Gamification);

    [Fact]
    public void FromConfig_GoSai_NhomGameVanTat() => Assert.False(FeatureFlags.FromConfig("ture").Gamification);

    [Fact]
    public void FromConfig_Bat() => Assert.True(FeatureFlags.FromConfig("true").Gamification);

    [Fact]
    public void KhoaCauHinh_KhopTenBienMoiTruongTrenRender()
        // Render đặt biến dạng Features__Gamification; .NET đổi "__" thành ":" — khoá trong mã phải khớp đúng dạng đó.
        => Assert.Equal("Features__Gamification", FeatureFlags.GamificationKey.Replace(":", "__"));
}
