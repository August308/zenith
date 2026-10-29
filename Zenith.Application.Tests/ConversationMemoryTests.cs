using Xunit;
using Zenith.Application.Features.Chat;
using Zenith.Domain.Enums;

namespace Zenith.Application.Tests;

/// <summary>
/// 🆕 (2026-09-01) Test cho TRÍ NHỚ HỘI THOẠI của RAG.
///
/// Lỗi được sửa: trước đây câu hỏi nối tiếp ("Nó khác UDP ở điểm nào?") bị đem đi embed
/// nguyên văn, nên vector của "nó" không trỏ tới chủ đề đang nói và hệ thống trả lời trượt.
/// Xem ConversationMemory.cs.
/// </summary>
public class ConversationMemoryTests
{
    private static ConversationMemory.HistoryTurn Hoi(string noiDung)
        => new(MessageRole.User, noiDung);

    private static ConversationMemory.HistoryTurn Dap(string noiDung)
        => new(MessageRole.Assistant, noiDung);

    private static readonly List<ConversationMemory.HistoryTurn> LichSuMau = new()
    {
        Hoi("Giao thức TCP hoạt động thế nào?"),
        Dap("TCP thiết lập kết nối ba bước rồi truyền dữ liệu có kiểm soát lỗi.")
    };

    // ── Cửa chặn: khi nào mới cần gọi mô hình viết lại ───────────────────────

    [Fact]
    public void KhongCoLichSu_ThiKhongCanVietLai()
    {
        // Không có gì để tham chiếu ngược ⇒ gọi mô hình chỉ là đốt tiền và thêm 1 giây chờ.
        Assert.False(ConversationMemory.NeedsContextualization("Nó là gì?", historyMessageCount: 0));
    }

    [Theory]
    [InlineData("Nó khác UDP ở điểm nào?")]
    [InlineData("Còn UDP?")]
    [InlineData("Tại sao lại thế?")]
    [InlineData("Cho ví dụ đi")]
    [InlineData("Giải thích thêm giúp mình phần đó")]
    [InlineData("Vậy thì khi nào nên dùng cái này")]
    public void CauHoiPhuThuocNguCanh_ThiCanVietLai(string cauHoi)
    {
        Assert.True(ConversationMemory.NeedsContextualization(cauHoi, historyMessageCount: 2),
            $"Câu \"{cauHoi}\" tự nó không đủ nghĩa để đi tìm kiếm");
    }

    [Theory]
    [InlineData("Tầng vận chuyển gồm những giao thức nào và chức năng ra sao")]
    [InlineData("Mô hình OSI bảy tầng khác mô hình TCP IP bốn tầng chỗ nào")]
    public void CauHoiDaDocLap_ThiKHONGCanVietLai(string cauHoi)
    {
        // Đa số câu hỏi vốn đã độc lập — viết lại cho chúng là lãng phí thuần tuý.
        Assert.False(ConversationMemory.NeedsContextualization(cauHoi, historyMessageCount: 2));
    }

    [Fact]
    public void CauQuaNgAN_ThiCoiLaPhuThuocNguCanh()
    {
        // "Còn UDP?" chỉ 2 từ — gần như chắc chắn là câu hỏi nối tiếp.
        Assert.True(ConversationMemory.NeedsContextualization("Còn UDP?", 2));
    }

    [Fact]
    public void DauHieuPhuThuoc_KhongKhopNhamGiuaTu()
    {
        // "đó" là dấu hiệu, nhưng "đóng gói" thì không được coi là chứa "đó".
        Assert.False(ConversationMemory.NeedsContextualization(
            "Kích cỡ đóng gói tối đa của một khung Ethernet là bao nhiêu byte", 2));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void CauHoiRong_ThiKhongVietLai(string? cauHoi)
    {
        Assert.False(ConversationMemory.NeedsContextualization(cauHoi, 2));
    }

    // ── Cắt lịch sử ──────────────────────────────────────────────────────────

    [Fact]
    public void ChiGiuBaLuotGanNhat()
    {
        // 10 lượt = 20 tin nhắn; chỉ 3 lượt cuối (6 tin nhắn) được đưa vào prompt.
        var dai = new List<ConversationMemory.HistoryTurn>();
        for (var i = 0; i < 10; i++) { dai.Add(Hoi("hỏi " + i)); dai.Add(Dap("đáp " + i)); }

        var ganNhat = ConversationMemory.TakeRecentHistory(dai);

        Assert.Equal(ConversationMemory.MaxHistoryTurns * 2, ganNhat.Count);
        Assert.Equal("hỏi 7", ganNhat[0].Content);
        Assert.Equal("đáp 9", ganNhat[^1].Content);
    }

    [Fact]
    public void LichSuNganHonHanMuc_ThiGiuNguyenTatCa()
    {
        var ganNhat = ConversationMemory.TakeRecentHistory(LichSuMau);
        Assert.Equal(2, ganNhat.Count);
    }

    [Fact]
    public void CatBotTinNhanQuaDai()
    {
        // Không cắt thì prompt phình theo độ dài câu trả lời trước, và mỗi lượt lại phình thêm.
        var raiDai = new string('x', 2000);
        var ganNhat = ConversationMemory.TakeRecentHistory(new[] { Dap(raiDai) });

        Assert.True(ganNhat[0].Content.Length <= ConversationMemory.MaxHistoryCharsPerMessage + 1,
            $"Tin nhắn dài phải bị cắt, hiện đang {ganNhat[0].Content.Length} ký tự");
    }

    [Fact]
    public void XuongDongBiThayBangKhoangTrang()
    {
        // Xuống dòng trong nội dung sẽ phá cấu trúc "mỗi lượt một dòng" của khối lịch sử.
        var ganNhat = ConversationMemory.TakeRecentHistory(new[] { Dap("dòng một\ndòng hai") });
        Assert.DoesNotContain("\n", ganNhat[0].Content);
    }

    // ── Dựng khối lịch sử ────────────────────────────────────────────────────

    [Fact]
    public void KhoiLichSu_PhanBietRoAiNoiCauNao()
    {
        var khoi = ConversationMemory.BuildHistoryBlock(LichSuMau);

        Assert.Contains("Sinh viên:", khoi);
        Assert.Contains("Trợ lý:", khoi);
        Assert.Contains("Giao thức TCP hoạt động thế nào?", khoi);
    }

    [Fact]
    public void KhoiLichSuRong_TraChuoiRong()
    {
        Assert.Equal(string.Empty,
            ConversationMemory.BuildHistoryBlock(new List<ConversationMemory.HistoryTurn>()));
    }

    // ── Prompt viết lại ──────────────────────────────────────────────────────

    [Fact]
    public void PromptVietLai_ChuaCaLichSuLanCauHoiMoi()
    {
        var prompt = ConversationMemory.BuildContextualizationPrompt(LichSuMau, "Nó khác UDP ở điểm nào?");

        Assert.Contains("Giao thức TCP hoạt động thế nào?", prompt);
        Assert.Contains("Nó khác UDP ở điểm nào?", prompt);
    }

    [Fact]
    public void PromptVietLai_CamMoHinhTraLoiThayViVietLai()
    {
        var prompt = ConversationMemory.BuildContextualizationPrompt(LichSuMau, "Nó là gì?");
        Assert.Contains("KHONG tra loi", prompt);
    }

    // ── Làm sạch đầu ra của mô hình ──────────────────────────────────────────

    [Fact]
    public void LamSach_BoLoiDanThuaODau()
    {
        var sach = ConversationMemory.SanitizeRewritten(
            "Câu hỏi viết lại: TCP khác UDP ở điểm nào?", "Nó khác UDP ở điểm nào?");

        Assert.Equal("TCP khác UDP ở điểm nào?", sach);
    }

    [Fact]
    public void LamSach_BoNgoacKepBaoNgoai()
    {
        var sach = ConversationMemory.SanitizeRewritten("\"TCP là gì?\"", "Nó là gì?");
        Assert.Equal("TCP là gì?", sach);
    }

    [Fact]
    public void LamSach_ChiLayDongDauTien()
    {
        var sach = ConversationMemory.SanitizeRewritten(
            "TCP khác UDP thế nào?\nNgoài ra bạn có thể hỏi thêm về...", "Nó khác gì?");

        Assert.Equal("TCP khác UDP thế nào?", sach);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void LamSach_DauRaRong_ThiDungLaiCauGoc(string? dauRa)
    {
        Assert.Equal("Nó là gì?", ConversationMemory.SanitizeRewritten(dauRa, "Nó là gì?"));
    }

    [Fact]
    public void LamSach_MoHinhDiTraLoiThayViVietLai_ThiDungLaiCauGoc()
    {
        // Rủi ro thật: mô hình phớt lờ chỉ dẫn và trả về nguyên một đoạn giải thích. Đem cả
        // đoạn văn đó đi embed thì chắc chắn tìm trượt — dùng câu gốc còn hơn.
        var moHinhDiLac = new string('x', 900);
        Assert.Equal("Nó là gì?", ConversationMemory.SanitizeRewritten(moHinhDiLac, "Nó là gì?"));
    }

    [Fact]
    public void LamSach_DauRaDaiGapNhieuLanCauGoc_ThiDungLaiCauGoc()
    {
        var quaDai = string.Join(" ", Enumerable.Repeat("giải thích dài dòng", 12));
        Assert.Equal("Nó là gì?", ConversationMemory.SanitizeRewritten(quaDai, "Nó là gì?"));
    }

    [Fact]
    public void LamSach_CauVietLaiHopLe_ThiGiuNguyen()
    {
        var hopLe = "Giao thức TCP khác giao thức UDP ở điểm nào?";
        Assert.Equal(hopLe, ConversationMemory.SanitizeRewritten(hopLe, "Nó khác UDP ở điểm nào?"));
    }
}
