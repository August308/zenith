using System.Text.Json;
using Xunit;
using Zenith.Application.Features.Quizzes;
using Zenith.Domain.Entities;

namespace Zenith.Application.Tests;

/// <summary>
/// 🆕 (2026-09-01, đợt 2) Test cho KIỂM ĐỊNH CHẤT LƯỢNG CÂU HỎI.
///
/// Trước đây bất cứ thứ gì mô hình trả về đều lưu thẳng vào DB. Lỗi nặng nhất — và đã xảy ra
/// thật — là đáp án đúng KHÔNG nằm trong danh sách lựa chọn: người học chọn gì cũng sai, bị
/// trừ điểm oan, và WeaknessEngine kết luận nhầm rằng họ yếu chủ đề đó.
/// </summary>
public class QuestionQualityValidatorTests
{
    private static readonly List<string> BonPhuongAn = new()
    {
        "A. Giao thức hướng kết nối",
        "B. Giao thức không kết nối",
        "C. Giao thức định tuyến",
        "D. Giao thức phân giải tên"
    };

    private static Question Cau(List<string> options, string correct, string content = "TCP là gì?")
        => new()
        {
            Content       = content,
            OptionsJson   = JsonSerializer.Serialize(options),
            CorrectAnswer = correct,
            Topic         = "Mạng"
        };

    // ── Câu hợp lệ ───────────────────────────────────────────────────────────

    [Fact]
    public void CauHopLe_DuocGiuLai()
    {
        var verdict = QuestionQualityValidator.Validate(Cau(BonPhuongAn, "A. Giao thức hướng kết nối"));
        Assert.True(verdict.IsValid);
    }

    [Fact]
    public void CauDungSaiHaiPhuongAn_LaHopLe()
    {
        // Hai phương án là ĐỦ với câu Đúng/Sai — không được coi là "thiếu phương án".
        var verdict = QuestionQualityValidator.Validate(
            Cau(new List<string> { "Đúng", "Sai" }, "Đúng", "TCP là giao thức tin cậy?"));
        Assert.True(verdict.IsValid);
    }

    [Fact]
    public void DapAnGhiKhongKemNhan_VanKhopVoiPhuongAnCoNhan()
    {
        // Mô hình rất hay ghi "A. TCP" ở phương án nhưng chỉ "TCP" ở đáp án. Không xử lý thì
        // loại oan hàng loạt câu hỏi vốn hoàn toàn đúng.
        var verdict = QuestionQualityValidator.Validate(Cau(BonPhuongAn, "Giao thức hướng kết nối"));
        Assert.True(verdict.IsValid);
    }

    // ── ① Đáp án đúng không có trong lựa chọn — lỗi nặng nhất ────────────────

    [Fact]
    public void DapAnDungKHONGCoTrongLuaChon_ThiLoai()
    {
        var verdict = QuestionQualityValidator.Validate(Cau(BonPhuongAn, "E. Một đáp án không tồn tại"));

        Assert.False(verdict.IsValid);
        Assert.Equal(QuestionQualityValidator.RejectReason.CorrectAnswerNotInOptions, verdict.Reason);
    }

    [Fact]
    public void DapAnDungRong_ThiLoai()
    {
        var verdict = QuestionQualityValidator.Validate(Cau(BonPhuongAn, "   "));

        Assert.False(verdict.IsValid);
        Assert.Equal(QuestionQualityValidator.RejectReason.CorrectAnswerNotInOptions, verdict.Reason);
    }

    // ── ② Phương án trùng nhau ───────────────────────────────────────────────

    [Fact]
    public void HaiPhuongAnTrungNoiDung_ThiLoai()
    {
        // Nếu một trong hai là đáp án đúng thì câu hỏi có HAI đáp án đúng.
        var trung = new List<string>
        {
            "A. Giao thức hướng kết nối",
            "B. Giao thức hướng kết nối",   // chỉ khác nhãn
            "C. Giao thức định tuyến",
            "D. Giao thức phân giải tên"
        };

        var verdict = QuestionQualityValidator.Validate(Cau(trung, "A. Giao thức hướng kết nối"));

        Assert.False(verdict.IsValid);
        Assert.Equal(QuestionQualityValidator.RejectReason.DuplicateOptions, verdict.Reason);
    }

    // ── ③ Đáp án đúng dài bất thường ─────────────────────────────────────────

    [Fact]
    public void DapAnDungDaiGapDoiCacPhuongAnSai_ThiLoai()
    {
        // Mẹo đoán mò kinh điển: chọn đáp án dài nhất. Bài kiểm tra mất giá trị đo lường.
        var lech = new List<string>
        {
            "A. Giao thức hướng kết nối, bảo đảm dữ liệu đến đúng thứ tự, không mất gói và có kiểm soát tắc nghẽn đầy đủ",
            "B. Không kết nối",
            "C. Định tuyến gói",
            "D. Phân giải tên miền"
        };

        var verdict = QuestionQualityValidator.Validate(Cau(lech, lech[0]));

        Assert.False(verdict.IsValid);
        Assert.Equal(QuestionQualityValidator.RejectReason.CorrectAnswerTooLong, verdict.Reason);
    }

    [Fact]
    public void PhuongAnNganNhu_TCP_UDP_KhongBiLoaiOanViDoDai()
    {
        // Với phương án 3–4 ký tự thì tỉ lệ độ dài chỉ là nhiễu — không được dùng làm căn cứ.
        var ngan = new List<string> { "A. TCP", "B. UDP", "C. IP", "D. ICMP" };

        var verdict = QuestionQualityValidator.Validate(Cau(ngan, "A. TCP"));
        Assert.True(verdict.IsValid);
    }

    [Fact]
    public void DapAnDungDaiHonMotChut_VANHopLe()
    {
        // Đáp án đúng thường đầy đủ hơn một chút — đó là bình thường, không phải lỗi.
        var hoiLech = new List<string>
        {
            "A. Giao thức hướng kết nối tin cậy",
            "B. Giao thức không kết nối",
            "C. Giao thức định tuyến",
            "D. Giao thức phân giải"
        };

        Assert.True(QuestionQualityValidator.Validate(Cau(hoiLech, hoiLech[0])).IsValid);
    }

    // ── ④ Thiếu / rỗng ───────────────────────────────────────────────────────

    [Fact]
    public void NoiDungCauHoiRong_ThiLoai()
    {
        var verdict = QuestionQualityValidator.Validate(Cau(BonPhuongAn, BonPhuongAn[0], content: "   "));

        Assert.False(verdict.IsValid);
        Assert.Equal(QuestionQualityValidator.RejectReason.EmptyContent, verdict.Reason);
    }

    [Fact]
    public void ChiCoMotPhuongAn_ThiLoai()
    {
        var verdict = QuestionQualityValidator.Validate(
            Cau(new List<string> { "A. Chỉ có mỗi đáp án này" }, "A. Chỉ có mỗi đáp án này"));

        Assert.False(verdict.IsValid);
        Assert.Equal(QuestionQualityValidator.RejectReason.TooFewOptions, verdict.Reason);
    }

    [Fact]
    public void CoPhuongAnRong_ThiLoai()
    {
        var coRong = new List<string> { "A. TCP", "", "C. IP", "D. ICMP" };
        var verdict = QuestionQualityValidator.Validate(Cau(coRong, "A. TCP"));

        Assert.False(verdict.IsValid);
        Assert.Equal(QuestionQualityValidator.RejectReason.EmptyOption, verdict.Reason);
    }

    [Fact]
    public void OptionsJsonHong_ThiLoai_ChuKhongNemLoi()
    {
        // JSON hỏng mà lọt vào DB thì view sẽ ném lỗi ngay khi render câu hỏi đó.
        var hong = new Question
        {
            Content       = "TCP là gì?",
            OptionsJson   = "{ đây không phải JSON hợp lệ",
            CorrectAnswer = "A. TCP"
        };

        var verdict = QuestionQualityValidator.Validate(hong);
        Assert.False(verdict.IsValid);
    }

    // ── Bỏ nhãn ──────────────────────────────────────────────────────────────

    [Theory]
    [InlineData("A. Nội dung", "Nội dung")]
    [InlineData("B) Nội dung", "Nội dung")]
    [InlineData("1. Nội dung", "Nội dung")]
    [InlineData("Nội dung không nhãn", "Nội dung không nhãn")]
    [InlineData("", "")]
    public void BoNhanDauPhuongAn(string dauVao, string mongDoi)
    {
        Assert.Equal(mongDoi, QuestionQualityValidator.StripLabel(dauVao));
    }

    // ── Lọc cả danh sách ─────────────────────────────────────────────────────

    [Fact]
    public void Loc_GiuCauTotVaBoCauHong()
    {
        var danhSach = new List<Question>
        {
            Cau(BonPhuongAn, BonPhuongAn[0]),                    // hợp lệ
            Cau(BonPhuongAn, "E. Không tồn tại"),                // hỏng
            Cau(BonPhuongAn, BonPhuongAn[2]),                    // hợp lệ
        };

        var (giuLai, biLoai) = QuestionQualityValidator.Filter(danhSach);

        Assert.Equal(2, giuLai.Count);
        Assert.Equal(1, biLoai[QuestionQualityValidator.RejectReason.CorrectAnswerNotInOptions]);
    }

    [Fact]
    public void Loc_DanhSoLaiOrderIndexLienTuc()
    {
        // Không đánh số lại thì OrderIndex có lỗ hổng (0, 2, 3...) và màn làm bài — vốn phân
        // trang theo OrderIndex — sẽ nhảy cóc hoặc hiện trang trắng.
        var danhSach = new List<Question>
        {
            Cau(BonPhuongAn, BonPhuongAn[0]),
            Cau(BonPhuongAn, "E. Không tồn tại"),
            Cau(BonPhuongAn, BonPhuongAn[1]),
            Cau(BonPhuongAn, BonPhuongAn[2])
        };
        for (var i = 0; i < danhSach.Count; i++) danhSach[i].OrderIndex = i;

        var (giuLai, _) = QuestionQualityValidator.Filter(danhSach);

        Assert.Equal(new[] { 0, 1, 2 }, giuLai.Select(q => q.OrderIndex));
    }

    [Fact]
    public void Loc_DanhSachRong_KhongNemLoi()
    {
        var (giuLai, biLoai) = QuestionQualityValidator.Filter(new List<Question>());

        Assert.Empty(giuLai);
        Assert.Empty(biLoai);
    }

    [Fact]
    public void MoiLyDoLoaiDeuCoMoTaTiengViet()
    {
        foreach (QuestionQualityValidator.RejectReason reason in Enum.GetValues<QuestionQualityValidator.RejectReason>())
            Assert.False(string.IsNullOrWhiteSpace(QuestionQualityValidator.Describe(reason)));
    }
}
