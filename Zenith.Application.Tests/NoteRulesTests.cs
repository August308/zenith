using Xunit;
using Zenith.Application.Features.Documents;

namespace Zenith.Application.Tests;

/// <summary>
/// 🆕 (2026-09-03, đợt 5) Test cho luật kiểm tra và chuẩn hoá ghi chú tài liệu.
///
/// ⚠️ Kỳ vọng của NormalizeSelectedText và Preview đã đối chiếu bằng bản mô phỏng Python
/// (sim_note.py) trước khi viết — phép gộp khoảng trắng và phép cắt ở ranh giới từ đều là
/// loại vòng lặp rất dễ sai lệch một đơn vị.
/// </summary>
public class NoteRulesTests
{
    // ── ① Chuẩn hoá phần bôi đen ─────────────────────────────────────────────

    [Fact]
    public void GopMoiKhoangTrangLienTiepThanhMotDauCach()
    {
        // Người dùng bôi đen qua nhiều dòng thì trình duyệt trả về cả xuống dòng lẫn thụt lề
        // của HTML. Giữ nguyên thì việc tìm lại chuỗi đó trong đoạn để tô sáng sẽ THẤT BẠI,
        // vì nội dung đoạn lưu trong cơ sở dữ liệu không có những khoảng trắng trình bày đó.
        var ketQua = NoteRules.NormalizeSelectedText("  Tầng   giao vận\n\n\tchịu trách nhiệm  ");

        Assert.Equal("Tầng giao vận chịu trách nhiệm", ketQua);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   \n\t  ")]
    public void ChuoiRongHoacToanKhoangTrang_ChoRaChuoiRong(string? dauVao)
    {
        Assert.Equal(string.Empty, NoteRules.NormalizeSelectedText(dauVao));
    }

    [Fact]
    public void CatDungBangGioiHanCotCoSoDuLieu()
    {
        // Vượt giới hạn cột thì EF ném DbUpdateException lúc lưu — một lỗi 500 khó hiểu cho
        // người dùng chỉ vì họ bôi đen hơi nhiều. Cắt ở tầng luật là đúng chỗ.
        var dai = new string('x', 1500);
        Assert.Equal(NoteRules.MaxSelectedLength, NoteRules.NormalizeSelectedText(dai).Length);
    }

    [Fact]
    public void NoiDungGhiChu_CatDungBangGioiHanCot()
    {
        var dai = new string('y', 3000);
        Assert.Equal(NoteRules.MaxContentLength, NoteRules.NormalizeContent(dai)!.Length);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("    ")]
    public void NoiDungRong_ChoRaNull_NghiaLaChiToSang(string? dauVao)
    {
        Assert.Null(NoteRules.NormalizeContent(dauVao));
    }

    // ── ② Danh sách trắng nhãn màu ───────────────────────────────────────────

    [Theory]
    [InlineData("vang", "vang")]
    [InlineData("xanh", "xanh")]
    [InlineData("do", "do")]
    [InlineData("VANG", "vang")]      // hoa thường không quan trọng
    [InlineData("  xanh  ", "xanh")]
    public void NhanMauHopLe_DuocGiuNguyen(string dauVao, string mongDoi)
    {
        Assert.Equal(mongDoi, NoteRules.NormalizeColorTag(dauVao));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("tim")]
    [InlineData("red")]
    [InlineData("\" onmouseover=\"alert(1)")]   // thử tiêm mã qua thuộc tính class
    [InlineData("vang; background:url(x)")]
    public void NhanMauLA_LuonQuyVeGiaTriMacDinh(string? dauVao)
    {
        // Giá trị này đi THẲNG vào tên lớp CSS trong Razor (note-tag-@ColorTag). Không có danh
        // sách trắng thì một giá trị tuỳ ý từ client thoát được ra khỏi thuộc tính class và
        // trở thành đường tiêm mã. Đây là ràng buộc BẢO MẬT, không phải kiểm tra hình thức.
        var ketQua = NoteRules.NormalizeColorTag(dauVao);

        Assert.Equal(NoteRules.DefaultColorTag, ketQua);
        Assert.Contains(ketQua, NoteRules.ValidColorTags);
    }

    [Fact]
    public void MoiNhanMauHopLeDeuChiGomChuThuong_AnToanKhiGhepVaoTenLopCss()
    {
        Assert.All(NoteRules.ValidColorTags,
            tag => Assert.True(tag.All(char.IsLower) && tag.All(char.IsLetter),
                               $"nhãn '{tag}' có ký tự không an toàn cho tên lớp CSS"));
    }

    [Fact]
    public void MoiNhanMauDeuCoTenTiengVietRieng()
    {
        var nhan = NoteRules.ValidColorTags.Select(NoteRules.ColorLabel).ToList();

        Assert.All(nhan, n => Assert.False(string.IsNullOrWhiteSpace(n)));
        Assert.Equal(NoteRules.ValidColorTags.Count, nhan.Distinct().Count());
    }

    // ── ③ Kiểm tra hợp lệ ────────────────────────────────────────────────────

    [Fact]
    public void BoiDenQuaNgan_BiTuChoi_KemLyDoDocDuoc()
    {
        var loi = NoteRules.Validate("abc", 0);

        Assert.NotNull(loi);
        Assert.Contains(NoteRules.MinSelectedLength.ToString(), loi);
    }

    [Fact]
    public void ChiSoDoanAm_BiTuChoi()
    {
        Assert.NotNull(NoteRules.Validate("một đoạn văn đủ dài", -1));
    }

    [Fact]
    public void BoiDenDuDaiVaChiSoHopLe_ThiQUA()
    {
        Assert.Null(NoteRules.Validate("một đoạn văn đủ dài để ghi chú", 0));
        Assert.Null(NoteRules.Validate("một đoạn văn đủ dài để ghi chú", 42));
    }

    // ── ④ Đoạn xem trước ─────────────────────────────────────────────────────

    [Fact]
    public void NganHonTran_ThiGiuNguyen_KhongThemDauBaCham()
    {
        var s = "Tầng giao vận";
        Assert.Equal(s, NoteRules.Preview(s));
    }

    [Fact]
    public void DaiHonTran_ThiCatORanhGioiTu()
    {
        var s = "Tầng giao vận chịu trách nhiệm bảo đảm dữ liệu tới nơi nguyên vẹn và đúng thứ tự";
        var p = NoteRules.Preview(s, 60);

        Assert.EndsWith("…", p);
        Assert.True(p.Length <= 61, $"quá dài: {p.Length}");
        // Cắt giữa từ trông như dữ liệu bị hỏng — ký tự ngay trước dấu ba chấm phải là ký tự
        // cuối của một từ trọn vẹn, không phải một chữ cái lơ lửng giữa từ.
        Assert.False(p[..^1].EndsWith(' '), "không được để khoảng trắng ngay trước dấu ba chấm");
    }

    [Fact]
    public void MotTuRatDaiKhongCoDauCach_VanCatDuoc_KhongTreo()
    {
        // Không có dấu cách nào để cắt theo ⇒ phải lùi về cắt cứng, không được rơi vào vòng
        // lặp vô tận hay ném IndexOutOfRange.
        var p = NoteRules.Preview(new string('A', 100), 60);

        Assert.EndsWith("…", p);
        Assert.Equal(61, p.Length);
    }
}
