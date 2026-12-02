using Xunit;
using Zenith.Application.Common.DTOs.Analysis;

namespace Zenith.Application.Tests;

/// <summary>
/// 🆕 (2026-09-20, đợt 17) Test cho CỔNG AN TOÀN khi đưa năng lực θ ra màn hình.
///
/// ━━ VÌ SAO CẦN CỔNG ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
/// AbilityTheta được tính từ đợt 15 và LUÔN có giá trị — kể cả khi người học chưa trả lời câu
/// nào thuộc chủ đề đó, vì tiên nghiệm N(0,1) cho θ = 0, quy ra đúng 50%. Hiện thẳng con số
/// đó là nói với người chưa làm bài rằng họ ở mức trung bình: một khẳng định bịa ra từ chỗ
/// không có dữ liệu, đúng loại sai lầm mà cả đợt 15 đi sửa.
///
/// Test ở đây chốt rằng con số chỉ ra màn hình khi qua CẢ HAI cổng (đủ chứng cứ Wilson và sai
/// số θ đủ nhỏ), và rằng lúc chưa qua thì giao diện nhận về null chứ không phải một con số.
///
/// Đối chiếu bằng tools/kiem-tra/ability_sim.py (mô phỏng lại ngưỡng sai số từ công thức gốc).
/// </summary>
public class AbilityDisplayTests
{
    private static TopicStatDto Stat(
        bool isConfident,
        double abilityError,
        double predicted,
        double adjusted = 55,
        int totalQuestions = 20)
        => new()
        {
            Topic = "Chuẩn hoá dữ liệu",
            TotalQuestions = totalQuestions,
            AdjustedPercent = adjusted,
            IsConfident = isConfident,
            AbilityError = abilityError,
            PredictedPercent = predicted
        };

    // ── Cổng an toàn ────────────────────────────────────────────────────────

    [Fact]
    public void ChuaLamCauNao_ThiKhongHienTrinhDo()
    {
        // Đây chính là ca nguy hiểm: θ = 0 ⇒ PredictedPercent = 50, một con số trông rất hợp lý
        // nhưng hoàn toàn không dựa trên dữ liệu nào.
        var stat = Stat(isConfident: false, abilityError: 1.0, predicted: 50, totalQuestions: 0);

        Assert.False(stat.AbilityIsReliable);
        Assert.Null(stat.AbilityPredicted);
        Assert.Contains("Chưa đủ dữ liệu", stat.AbilityText);
    }

    [Fact]
    public void DuChungCuNhungSaiSoLon_ThiVanKhongHien()
    {
        // 30 câu cùng một mức dễ: Wilson rất chắc chắn, nhưng các câu không rải quanh trình độ
        // người học nên θ vẫn mù mờ. Hai cổng đo hai chuyện khác nhau, đây là lý do cần cả hai.
        var stat = Stat(isConfident: true, abilityError: 0.85, predicted: 88, totalQuestions: 30);

        Assert.False(stat.AbilityIsReliable);
        Assert.Null(stat.AbilityPredicted);
    }

    [Fact]
    public void SaiSoNhoNhungChungCuChuaDu_ThiVanKhongHien()
    {
        var stat = Stat(isConfident: false, abilityError: 0.4, predicted: 72, totalQuestions: 3);

        Assert.False(stat.AbilityIsReliable);
        Assert.Null(stat.AbilityPredicted);
    }

    [Fact]
    public void SaiSoDungBangNguong_ThiKhongHien()
    {
        // So sánh CHẶT (<), không phải <=. Chốt lại để lần sửa sau không âm thầm nới ra.
        var stat = Stat(isConfident: true, abilityError: TopicStatDto.NguongSaiSoNangLuc, predicted: 72);

        Assert.False(stat.AbilityIsReliable);
    }

    [Fact]
    public void DuCaHaiCong_ThiHienSoDaLamTron()
    {
        var stat = Stat(isConfident: true, abilityError: 0.4, predicted: 72.4);

        Assert.True(stat.AbilityIsReliable);
        Assert.Equal(72, stat.AbilityPredicted);
        Assert.Contains("72%", stat.AbilityText);
    }

    [Fact]
    public void KhongBaoGioInLogitRaManHinh()
    {
        // θ là ngôn ngữ của mô hình. Chốt bằng cách cho θ một giá trị đặc trưng rồi đòi nó
        // không xuất hiện trong câu chữ — kể cả khi ai đó sau này "tiện tay" thêm vào.
        var stat = Stat(isConfident: true, abilityError: 0.3, predicted: 81);
        stat.AbilityTheta = 1.234;

        Assert.DoesNotContain("1.234", stat.AbilityText);
        Assert.DoesNotContain("1,234", stat.AbilityText);
        Assert.DoesNotContain("logit", stat.AbilityText, System.StringComparison.OrdinalIgnoreCase);
    }

    // ── Ghi chú so sánh năng lực với tỉ lệ đúng ─────────────────────────────

    [Fact]
    public void ChenhLechNho_ThiKhongNoiGi()
    {
        var stat = Stat(isConfident: true, abilityError: 0.4, predicted: 62, adjusted: 55);

        Assert.Null(stat.AbilityVsAccuracyNote);
    }

    [Fact]
    public void BaiThichUngKeoNguoiGioiVe70_ThiPhaiBaoLaDeKho()
    {
        // Ca có thật mà đợt 15 nêu ra: người giỏi làm bài thích ứng toàn gặp câu khó nên tỉ lệ
        // đúng chỉ quanh 50%, trong khi trình độ thật cao hơn hẳn. Không có dòng này thì họ bị
        // trang Phân tích báo "cần ôn" dù đang làm rất tốt.
        var stat = Stat(isConfident: true, abilityError: 0.35, predicted: 82, adjusted: 50);

        Assert.NotNull(stat.AbilityVsAccuracyNote);
        Assert.Contains("khó hơn", stat.AbilityVsAccuracyNote);
    }

    [Fact]
    public void DeQuaDe_ThiPhaiBaoNguocLai()
    {
        var stat = Stat(isConfident: true, abilityError: 0.35, predicted: 45, adjusted: 70);

        Assert.NotNull(stat.AbilityVsAccuracyNote);
        Assert.Contains("dễ hơn", stat.AbilityVsAccuracyNote);
    }

    [Fact]
    public void ChuaTinCay_ThiKhongBaoGioCoGhiChuSoSanh()
    {
        // Chênh lệch 70 điểm, nhưng chưa đủ chứng cứ thì vẫn phải im lặng.
        var stat = Stat(isConfident: false, abilityError: 1.0, predicted: 90, adjusted: 20);

        Assert.Null(stat.AbilityVsAccuracyNote);
    }

    [Fact]
    public void KhongDungAccuracyPercentDeKetLuan()
    {
        // Luật của dự án: kết luận dựa trên UpperBound + IsConfident, không dựa tỉ lệ thô.
        // Ca này có tỉ lệ thô đẹp (95%) nhưng chứng cứ mỏng ⇒ phải là "Chưa rõ", không phải "Tốt".
        var stat = new TopicStatDto
        {
            Topic = "Khoá ngoại",
            TotalQuestions = 2,
            CorrectCount = 2,
            AccuracyPercent = 95,
            AdjustedPercent = 90,
            LowerBound = 20,
            UpperBound = 99,
            IsConfident = false
        };

        Assert.Equal("Chưa rõ", stat.Level);
        // 🔧 (2026-11-30, đợt 46) CỐ Ý đổi "grey" → "gray": lớp CSS có thật là .badge-gray; ".badge-grey" chưa từng tồn tại,
        // nên nhãn "Chưa rõ" trước đây rơi về kiểu mặc định.
        Assert.Equal("gray", stat.LevelColor);
        Assert.Null(stat.AbilityPredicted);
    }
}
