using Xunit;
using Zenith.Domain.Common;
using Zenith.Application.Features.Chat;

namespace Zenith.Application.Tests;

/// <summary>
/// 🆕 (2026-08-29) Test cho LevelCalculator — công thức XP/Level đã từng có lỗi thật
/// (Level đứng yên ở 1 mãi vì không ai tính lại sau khi cộng XP, xem chú thích trong
/// LevelCalculator.cs). Có test thì lỗi kiểu đó không quay lại được nữa.
/// </summary>
public class LevelCalculatorTests
{
    [Theory]
    [InlineData(0,   1)]      // Người mới
    [InlineData(50,  1)]
    [InlineData(99,  1)]      // Sát mốc, vẫn Lv.1
    [InlineData(100, 2)]      // Đúng mốc, lên Lv.2
    [InlineData(250, 3)]
    [InlineData(999, 10)]
    public void CalculateLevel_CuMoiTramXpLenMotCap(int xp, int expectedLevel)
    {
        Assert.Equal(expectedLevel, LevelCalculator.CalculateLevel(xp));
    }

    [Fact]
    public void CalculateLevel_XpAm_VanTraVeCapMotChuKhongNemLoi()
    {
        // Không nên xảy ra, nhưng dữ liệu hỏng thì không được làm sập trang
        Assert.Equal(1, LevelCalculator.CalculateLevel(-500));
    }

    [Theory]
    [InlineData(0,   0)]
    [InlineData(30,  30)]
    [InlineData(100, 0)]      // Vừa lên cấp thì thanh tiến trình quay về 0
    [InlineData(175, 75)]
    public void XpIntoCurrentLevel_TraDungPhanDuTrongCapHienTai(int xp, int expected)
    {
        Assert.Equal(expected, LevelCalculator.XpIntoCurrentLevel(xp));
    }

    [Fact]
    public void ThanhTienTrinh_DungGiaTriTaiCacMoc()
    {
        // 🔧 (2026-09-04) VIẾT LẠI — bản cũ là một TAUTOLOGY.
        //
        // XpIntoCurrentLevel là `xp % 100` còn mẫu số là hằng 100, nên tỉ lệ LUÔN nằm trong
        // [0, 100). Vòng lặp 143 lần chỉ để khẳng định lại một điều đã đúng theo định nghĩa
        // của phép chia lấy dư — không kiểm được gì cả.
        //
        // Nay khoá GIÁ TRỊ CỤ THỂ tại các mốc quan trọng: đó mới là thứ hỏng thật nếu ai đó
        // đổi công thức lên cấp (ví dụ chuyển sang mốc luỹ tiến 100/250/500).
        Assert.Equal(0,  LevelCalculator.XpIntoCurrentLevel(0));
        Assert.Equal(50, LevelCalculator.XpIntoCurrentLevel(50));
        Assert.Equal(99, LevelCalculator.XpIntoCurrentLevel(99));
        Assert.Equal(0,  LevelCalculator.XpIntoCurrentLevel(100));   // vừa lên cấp ⇒ thanh về 0
        Assert.Equal(1,  LevelCalculator.XpIntoCurrentLevel(101));
        Assert.Equal(0,  LevelCalculator.XpIntoCurrentLevel(500));

        // Và vẫn giữ ràng buộc "không tràn khung" — nhưng nay nó là ràng buộc PHỤ, không phải
        // toàn bộ nội dung test.
        for (int xp = 0; xp <= 1000; xp += 7)
        {
            var pct = (double)LevelCalculator.XpIntoCurrentLevel(xp) / LevelCalculator.XpNeededForNextLevel() * 100;
            Assert.InRange(pct, 0, 100);
        }
    }
}

/// <summary>
/// 🆕 (2026-08-29) Test cho phần dựng prompt RAG — đây là chỗ hai đường gửi tin nhắn
/// (thường và streaming) DÙNG CHUNG, nên sai ở đây là sai cả hai.
/// </summary>
public class RagPromptBuilderTests
{
    [Fact]
    public void NguongDiemKhopVoiGiaTriDaChotSauKhiDieuTraCohere()
    {
        // 0.2 chứ không phải 0.6 như SRS gốc — xem giải thích dài trong RagPromptBuilder.cs.
        // Test này tồn tại để ai đó "sửa lại cho khớp tài liệu" sẽ thấy đỏ ngay.
        Assert.Equal(0.2, RagPromptBuilder.ScoreThreshold);
    }

    [Fact]
    public void BuildContext_DanhSoTungDoan()
    {
        var context = RagPromptBuilder.BuildContext(new[] { "nội dung một", "nội dung hai" });

        Assert.Contains("[Đoạn 1]", context);
        Assert.Contains("[Đoạn 2]", context);
        Assert.Contains("nội dung một", context);
        Assert.Contains("nội dung hai", context);
    }

    [Fact]
    public void BuildContext_KhongCoDoanNao_TraChuoiRong()
    {
        Assert.Equal(string.Empty, RagPromptBuilder.BuildContext(Array.Empty<string>()));
    }

    [Fact]
    public void BuildPrompt_ChuaCaNguCanhLanCauHoi()
    {
        var prompt = RagPromptBuilder.BuildPrompt("ngữ cảnh mẫu", "TCP là gì?");

        Assert.Contains("ngữ cảnh mẫu", prompt);
        Assert.Contains("TCP là gì?", prompt);
    }

    [Fact]
    public void SystemPrompt_YeuCauKhongBiaDat()
    {
        // Yêu cầu cốt lõi của RAG: chỉ trả lời dựa trên tài liệu
        Assert.Contains("KHONG duoc bia dat", RagPromptBuilder.SystemPrompt);
    }

    [Fact]
    public void CauTraLoiDuPhong_KhacNhauTuyCoTaiLieuHayKhong()
    {
        var coTaiLieu    = RagPromptBuilder.BuildNoContextAnswer(true);
        var khongTaiLieu = RagPromptBuilder.BuildNoContextAnswer(false);

        Assert.NotEqual(coTaiLieu, khongTaiLieu);
        Assert.False(string.IsNullOrWhiteSpace(coTaiLieu));
        Assert.False(string.IsNullOrWhiteSpace(khongTaiLieu));
    }
}
