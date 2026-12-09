using System.Text.Json;
using Xunit;
using Zenith.Application.Common;
using Zenith.Application.Features.Flashcards.Commands;

namespace Zenith.Application.Tests;

/// <summary>
/// 🆕 (2026-12-09, đợt 50) Hồi quy cho các lỗi tìm ra ở lượt rà soát toàn bộ mã trước buổi bảo vệ — phần HÀM THUẦN.
/// Phần cần CSDL/DI (job xử lý tài liệu, handler tạo thẻ, public id Cloudinary) nằm ở Zenith.Web.Tests/HoiQuy/HoiQuyDot50Tests.
/// </summary>
public class Dot50Tests
{
    // ── Câu báo khi xử lý tài liệu hỏng ─────────────────────────────────────────────────────────────────────
    // Trước đợt 50 trang Tài liệu hiện nguyên ex.Message: "Cohere embed API failed after 3 attempts".

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(6)]
    [InlineData(8)]
    [InlineData(99)]
    public void XuLyTaiLieuHong_MoiBuocDeuCoCauTiengViet_KhongLoTenNhaCungCap(int buoc)
    {
        var cau = ThongBaoAi.XuLyTaiLieuHong(buoc);
        Assert.False(string.IsNullOrWhiteSpace(cau));
        foreach (var cam in new[] { "Cohere", "OpenRouter", "Qdrant", "Cloudinary", "API", "Exception", "failed" })
            Assert.DoesNotContain(cam, cau, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void XuLyTaiLieuHong_BaNhomNguyenNhan_BaLoiKhuyenKhacNhau()
    {
        var taiTep = ThongBaoAi.XuLyTaiLieuHong(1);
        var docTep = ThongBaoAi.XuLyTaiLieuHong(2);
        var conLai = ThongBaoAi.XuLyTaiLieuHong(6);
        Assert.Equal(3, new[] { taiTep, docTep, conLai }.Distinct().Count());

        // Tệp không đọc được thì bấm "Xử lý lại" bao nhiêu lần cũng vậy — lời khuyên phải là lưu lại tệp.
        Assert.DoesNotContain("Xử lý lại", docTep);
        Assert.Contains("tải lên lại", docTep);
        // Trục trặc tạm thời (tải tệp về, AI, CSDL) thì chỉ đúng nút có trên trang: "Xử lý lại".
        Assert.Contains("Xử lý lại", taiTep);
        Assert.Contains("Xử lý lại", conLai);
        // Bước 0 (dọn chỉ mục cũ, chưa tới bước 1) là lỗi CSDL — dùng câu chung, không nói chuyện tải tệp.
        Assert.Equal(conLai, ThongBaoAi.XuLyTaiLieuHong(0));
    }

    // ── Đọc thẻ AI trả về ───────────────────────────────────────────────────────────────────────────────────
    // Bản cũ: mảng rỗng ⇒ báo xanh "Đã tạo 0 thẻ"; thẻ rỗng vẫn lưu; một thẻ thiếu "back" làm mất cả lô.

    [Fact]
    public void DocThe_BoQuaTungMucHong_GiuCacMucTot()
    {
        const string json = """
            [
              {"front":"  Khoá chính ","back":" Thuộc tính định danh duy nhất mỗi bộ "},
              {"front":"Khoá ngoại"},
              {"front":"","back":"Rỗng mặt trước"},
              {"front":"Chuẩn hoá","back":"   "},
              {"front":42,"back":"Số thay vì chữ"},
              "không phải đối tượng",
              {"front":"Phụ thuộc hàm","back":"X xác định Y"}
            ]
            """;
        var the = GenerateFlashcardsCommandHandler.DocThe(json);
        Assert.Equal(2, the.Count);
        Assert.Equal(("Khoá chính", "Thuộc tính định danh duy nhất mỗi bộ"), the[0]);
        Assert.Equal(("Phụ thuộc hàm", "X xác định Y"), the[1]);
    }

    [Theory]
    [InlineData("[]")]
    [InlineData("{}")]
    [InlineData("{\"flashcards\":[]}")]
    [InlineData("")]
    [InlineData(null)]
    public void DocThe_KhongCoTheNao_TraDanhSachRong_KhongNem(string? json)
        => Assert.Empty(GenerateFlashcardsCommandHandler.DocThe(json));

    [Fact]
    public void DocThe_KhongPhaiJson_NemJsonException_DeHandlerBaoBamTaoLai()
        => Assert.ThrowsAny<JsonException>(() => GenerateFlashcardsCommandHandler.DocThe("<html>lỗi máy chủ</html>"));

    // ── Kho câu cho Thi thử / Thử thách: gộp theo câu gốc ────────────────────────────────────────────────────
    // Bản cũ: câu gốc + bản sao trong bài làm lại + bản sao trong thử thách cũ đều vào kho ⇒ một đề có thể lặp câu.

    private static Zenith.Domain.Entities.Question Cau(string chuDe, Guid? goc = null)
        => new() { Topic = chuDe, Content = "Câu " + chuDe, SourceQuestionId = goc, DifficultyLevel = 2 };

    [Fact]
    public void GopTheoCauGoc_GiuCauGoc_BoBanSao_GiuBanSaoKhiMatCauGoc()
    {
        var a = Cau("Khoá chính");
        var b = Cau("Khoá ngoại");
        var banSaoA1 = Cau("Khoá chính", a.Id);   // từ bài làm lại
        var banSaoA2 = Cau("Khoá chính", a.Id);   // từ thử thách cũ
        var conMoCoi = Cau("Chuẩn hoá", Guid.NewGuid());   // quiz gốc đã xoá, chỉ còn bản sao

        var kho = Zenith.Application.Features.Quizzes.MockExamRules.DistinctBySource(
            new[] { banSaoA1, a, b, banSaoA2, conMoCoi });

        Assert.Equal(3, kho.Count);
        Assert.Contains(a, kho);              // câu gốc được giữ, không phải bản sao đứng trước nó
        Assert.DoesNotContain(banSaoA1, kho);
        Assert.DoesNotContain(banSaoA2, kho);
        Assert.Contains(conMoCoi, kho);
    }

    [Fact]
    public void ThiThu_KhoCoBanSao_DeKhongBaoGioLapCau()
    {
        var goc = Enumerable.Range(0, 12).Select(i => Cau("Chủ đề " + (i % 4))).ToList();
        var khoTho = goc.Concat(goc.Select(q => Cau(q.Topic, q.Id))).Concat(goc.Take(5).Select(q => Cau(q.Topic, q.Id))).ToList();
        var kho = Zenith.Application.Features.Quizzes.MockExamRules.DistinctBySource(khoTho);

        for (var hat = 0; hat < 50; hat++)
        {
            var de = Zenith.Application.Features.Quizzes.MockExamRules.PickQuestions(kho, 12, new Random(hat));
            Assert.Equal(de.Count, de.Select(q => q.SourceQuestionId ?? q.Id).Distinct().Count());
        }
    }
}
