using Xunit;
using Zenith.Application.Features.Chat;

namespace Zenith.Application.Tests;

/// <summary>
/// 🆕 (2026-09-02, đợt 4) Test cho bộ bóc 3 câu hỏi gợi ý.
///
/// ━━ VÌ SAO PHẦN NÀY CẦN NHIỀU TEST ĐẾN VẬY ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
/// Phía bên kia là một MÔ HÌNH NGÔN NGỮ, không phải một API có hợp đồng. Cùng một lời nhắc,
/// hôm nay nó trả về ba dòng gạch đầu dòng sạch sẽ, ngày mai nó thêm câu dẫn "Đây là 3 câu
/// hỏi gợi ý:", ngày kia nó đánh số và bọc trong dấu sao Markdown. Mỗi biến thể chưa lường
/// trước sẽ hiện lên giao diện thành một chip rác — mà chip rác thì tệ hơn hẳn không có chip
/// nào, vì nó làm người học mất tin vào cả phần gợi ý.
/// </summary>
public class FollowUpSuggestionsTests
{
    // ── Các dạng định dạng mà mô hình hay trả về ───────────────────────────

    [Fact]
    public void GachDauDong_BocDuocDayDu()
    {
        var raw = "- TCP xử lý mất gói tin như thế nào?\n"
                + "- Cửa sổ trượt hoạt động ra sao?\n"
                + "- Khi nào nên chọn UDP thay cho TCP?";

        var result = FollowUpSuggestions.Parse(raw);

        Assert.Equal(3, result.Count);
        Assert.Equal("TCP xử lý mất gói tin như thế nào?", result[0]);
        Assert.Equal("Khi nào nên chọn UDP thay cho TCP?", result[2]);
    }

    [Fact]
    public void DanhSoThuTu_CungBocDuoc()
    {
        var raw = "1. TCP xử lý mất gói tin như thế nào?\n"
                + "2) Cửa sổ trượt hoạt động ra sao?\n"
                + "3. Khi nào nên chọn UDP thay cho TCP?";

        Assert.Equal(3, FollowUpSuggestions.Parse(raw).Count);
    }

    [Fact]
    public void BocDuocNamGiuaCauDanThua()
    {
        // Mô hình rất hay thêm câu dẫn dù lời nhắc đã yêu cầu "KHÔNG viết gì khác".
        var raw = "Đây là 3 câu hỏi gợi ý cho bạn:\n\n"
                + "- TCP xử lý mất gói tin như thế nào?\n"
                + "- Cửa sổ trượt hoạt động ra sao?\n\n"
                + "Hy vọng giúp ích cho bạn!";

        var result = FollowUpSuggestions.Parse(raw);

        Assert.Equal(2, result.Count);
        Assert.DoesNotContain(result, x => x.Contains("Hy vọng"));
        Assert.DoesNotContain(result, x => x.Contains("Đây là"));
    }

    [Fact]
    public void NhanManhMarkdown_BiBocBo()
    {
        var raw = "- **TCP xử lý mất gói tin như thế nào?**\n"
                + "- \"Cửa sổ trượt hoạt động ra sao?\"";

        var result = FollowUpSuggestions.Parse(raw);

        Assert.Equal("TCP xử lý mất gói tin như thế nào?", result[0]);
        Assert.Equal("Cửa sổ trượt hoạt động ra sao?", result[1]);
    }

    // ── Lọc rác ────────────────────────────────────────────────────────────

    [Fact]
    public void DongKhongPhaiCauHoi_BiLoai()
    {
        // Không có dấu hỏi ⇒ gần như chắc chắn là câu dẫn hoặc lời kết, không phải gợi ý.
        var raw = "- Đây là một câu khẳng định khá dài về giao thức TCP.\n"
                + "- TCP xử lý mất gói tin như thế nào?";

        var result = FollowUpSuggestions.Parse(raw);

        Assert.Single(result);
        Assert.EndsWith("?", result[0]);
    }

    [Fact]
    public void CauQuaNgan_BiLoai()
    {
        // "Tại sao?" đúng là câu hỏi nhưng chẳng gợi ý được gì.
        var result = FollowUpSuggestions.Parse("- Tại sao?\n- Thế à?");

        Assert.Empty(result);
    }

    [Fact]
    public void CauQuaDai_BiLoai()
    {
        // Chip dài quá thì không đọc lướt được, mà đọc lướt được mới là mục đích của nó.
        var qua_dai = "- " + new string('a', FollowUpSuggestions.MaxLength + 10) + "?";

        Assert.Empty(FollowUpSuggestions.Parse(qua_dai));
    }

    [Fact]
    public void CauTrungLap_ChiGiuMotLan()
    {
        var raw = "- TCP xử lý mất gói tin như thế nào?\n"
                + "- tcp XỬ LÝ mất gói tin như thế nào?\n"
                + "- Cửa sổ trượt hoạt động ra sao?";

        var result = FollowUpSuggestions.Parse(raw);

        Assert.Equal(2, result.Count);
    }

    [Fact]
    public void KhongBaoGioTraVeQuaSoLuongQuyDinh()
    {
        var raw = string.Join("\n", Enumerable.Range(1, 10)
            .Select(i => $"- Câu hỏi thử nghiệm số {i} là gì?"));

        Assert.Equal(FollowUpSuggestions.Count, FollowUpSuggestions.Parse(raw).Count);
    }

    // ── Đầu vào hỏng ───────────────────────────────────────────────────────

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("Xin lỗi, tôi không thể trả lời yêu cầu này.")]
    [InlineData("{\"error\": \"rate limit exceeded\"}")]
    public void PhanHoiRac_TraVeDanhSachRONGChuKhongNemLoi(string? raw)
    {
        // Rỗng là trạng thái HỢP LỆ: giao diện chỉ đơn giản không hiện phần gợi ý.
        var result = FollowUpSuggestions.Parse(raw);

        Assert.NotNull(result);
        Assert.Empty(result);
    }

    // ── Lời nhắc ───────────────────────────────────────────────────────────

    [Fact]
    public void LoiNhac_ChuaCaCauHoiVaCauTraLoi()
    {
        var prompt = FollowUpSuggestions.BuildPrompt("TCP là gì?", "TCP là giao thức hướng kết nối.");

        Assert.Contains("TCP là gì?", prompt);
        Assert.Contains("giao thức hướng kết nối", prompt);
        Assert.Contains(FollowUpSuggestions.Count.ToString(), prompt);
    }

    [Fact]
    public void LoiNhac_CatBotCauTraLoiQuaDai()
    {
        // Câu trả lời dài vài nghìn ký tự nhét trọn vào lời nhắc chỉ tốn hạn mức — muốn gợi ý
        // câu hỏi tiếp theo thì chỉ cần biết vừa nói về chuyện gì.
        var answerDai = new string('x', 5000);

        var prompt = FollowUpSuggestions.BuildPrompt("Hỏi gì đó?", answerDai);

        Assert.True(prompt.Length < 5000,
            $"Lời nhắc phải được cắt ngắn, hiện dài {prompt.Length} ký tự");
        Assert.Contains(new string('x', FollowUpSuggestions.MaxAnswerChars), prompt);
    }
}
