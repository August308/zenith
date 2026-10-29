using Xunit;
using Zenith.Application.Features.Documents.Commands;
using Zenith.Application.Features.Flashcards.Commands;
using Zenith.Application.Features.Quizzes.Commands;

namespace Zenith.Application.Tests;

/// <summary>
/// 🆕 (2026-10-21, đợt 25) Test cho các hàm chuẩn hoá dữ liệu nhập thêm trong đợt soát lỗi 25.
///
/// Cả ba hàm cùng chặn MỘT loại lỗi: chuỗi dài hơn giới hạn cột trong cơ sở dữ liệu làm
/// SaveChanges ném lỗi SAU KHI việc tốn kém (tải tệp lên, gọi AI) đã làm xong. Test kiểm hai phía:
/// chuỗi bình thường đi qua NGUYÊN VẸN, chuỗi quá dài / rỗng được sửa về dạng lưu được.
/// </summary>
public class Dot25InputLimitsTests
{
    // ── Tên tài liệu khi tải lên ────────────────────────────────────────────────────────────

    [Fact]
    public void TieuDeTaiLieu_BinhThuong_GiuNguyenSauKhiCatKhoangTrang()
        => Assert.Equal("Giáo trình CTDL", UploadDocumentCommandHandler.ChuanHoaTieuDe("  Giáo trình CTDL  ", "a.pdf"));

    [Fact]
    public void TieuDeTaiLieu_Rong_LayTenTepBoDuoi()
        => Assert.Equal("chuong-3", UploadDocumentCommandHandler.ChuanHoaTieuDe("   ", "chuong-3.pdf"));

    [Fact]
    public void TieuDeTaiLieu_RongCaTenTep_DungTenMacDinh()
        => Assert.Equal("Tài liệu", UploadDocumentCommandHandler.ChuanHoaTieuDe(null, ".pdf"));

    [Fact]
    public void TieuDeTaiLieu_QuaDai_CatVuaCot()
    {
        var kq = UploadDocumentCommandHandler.ChuanHoaTieuDe(new string('a', 400), "x.pdf");
        Assert.Equal(UploadDocumentCommandHandler.MaxTitleLength, kq.Length);
    }

    // ── Chủ đề câu hỏi do AI ghi ────────────────────────────────────────────────────────────

    [Fact]
    public void ChuDe_BinhThuong_GiuNguyen()
        => Assert.Equal("Cây AVL", GenerateQuizCommandHandler.ChuanHoaChuDe("Cây AVL"));

    [Fact]
    public void ChuDe_KhoangTrangThua_GomLaiMotDauCach()
        => Assert.Equal("Cây AVL", GenerateQuizCommandHandler.ChuanHoaChuDe("  Cây   AVL "));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void ChuDe_Rong_VeGeneral(string? dauVao)
        => Assert.Equal("General", GenerateQuizCommandHandler.ChuanHoaChuDe(dauVao));

    [Fact]
    public void ChuDe_QuaDai_KhongVuotGioiHanCot()
    {
        var kq = GenerateQuizCommandHandler.ChuanHoaChuDe(string.Join(' ', Enumerable.Repeat("chủ đề", 40)));
        Assert.True(kq.Length <= GenerateQuizCommandHandler.MaxTopicLength);
        Assert.False(kq.EndsWith(' '));
    }

    // ── Tên bài quiz ────────────────────────────────────────────────────────────────────────

    [Fact]
    public void TenQuiz_Rong_LayTenTaiLieu()
        => Assert.Equal("Giáo trình CTDL", GenerateQuizCommandHandler.ChuanHoaTenQuiz("", "Giáo trình CTDL"));

    [Fact]
    public void TenQuiz_RongCaTenTaiLieu_DungTenMacDinh()
        => Assert.Equal("Quiz", GenerateQuizCommandHandler.ChuanHoaTenQuiz(null, null));

    [Fact]
    public void TenQuiz_QuaDai_CatVuaCot()
        => Assert.Equal(GenerateQuizCommandHandler.MaxTitleLength,
                        GenerateQuizCommandHandler.ChuanHoaTenQuiz(new string('q', 300), "x").Length);

    // ── Xử lý lại tài liệu ──────────────────────────────────────────────────────────────────

    private static readonly DateTime Gio = new(2026, 10, 21, 8, 0, 0, DateTimeKind.Utc);

    [Theory]
    [InlineData(Zenith.Domain.Enums.DocumentStatus.Ready)]
    [InlineData(Zenith.Domain.Enums.DocumentStatus.Failed)]
    public void XuLyLai_DaXongHoacLoi_ChoPhep(Zenith.Domain.Enums.DocumentStatus trangThai)
        => Assert.True(ReprocessRules.CanReprocess(trangThai, Gio, Gio));

    [Fact]
    public void XuLyLai_DangXuLyBinhThuong_KhongChoChayChong()
        => Assert.False(ReprocessRules.CanReprocess(Zenith.Domain.Enums.DocumentStatus.Processing, Gio.AddMinutes(-5), Gio));

    [Fact]
    public void XuLyLai_KetQuaLau_ChoPhepCuu()
        => Assert.True(ReprocessRules.CanReprocess(Zenith.Domain.Enums.DocumentStatus.Processing, Gio - ReprocessRules.StuckAfter, Gio));

    // ── Chống chấm trùng thẻ ────────────────────────────────────────────────────────────────

    [Fact]
    public void KhoangChongChamTrung_NganHonThoiGianOnThat()
    {
        // Đủ dài để bắt bấm đúp / lặp phím, nhưng phải ngắn hơn hẳn thời gian lật và đọc một thẻ —
        // nếu ai đó nới con số này lên vài chục giây thì lượt ôn thật cũng bị nuốt mất.
        Assert.InRange(RateFlashcardCommandHandler.KhoangChongChamTrung.TotalSeconds, 1, 10);
    }
}
