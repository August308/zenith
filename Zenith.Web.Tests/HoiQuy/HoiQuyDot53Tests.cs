using System.Net;
using Zenith.Application.Features.Flashcards;
using Zenith.Application.Features.Flashcards.Queries;
using Zenith.Domain.Entities;
using Zenith.Domain.Enums;
using Zenith.Infrastructure.Services.Background;
using Zenith.Web.Tests.HaTang;

namespace Zenith.Web.Tests.HoiQuy;

/// <summary>
/// 🆕 (2026-12-11, đợt 53) Cá nhân hoá FSRS trên ứng dụng thật:
///  • ô "Nhịp quên của bạn" ở trang Ôn thẻ nói ĐÚNG trạng thái (lịch chung + số lần ôn / lịch riêng),
///  • trang Quản trị → Cá nhân hoá FSRS: số liệu thật đọc từ CSDL, phòng thử nghiệm chạy đúng bộ huấn luyện, chỉ Admin.
/// </summary>
[Collection(UngDungCollection.Ten)]
public class HoiQuyDot53Tests
{
    private readonly UngDungFixture _app;
    public HoiQuyDot53Tests(UngDungFixture app) => _app = app;

    private Task CoMotTheAsync(Guid userId)
        => _app.GhiCsdlAsync(db =>
        {
            db.Flashcards.Add(new Flashcard { UserId = userId, Front = "Khoá ngoại", Back = "Cột tham chiếu khoá chính" });
            return Task.CompletedTask;
        });

    private Task GhiLanOnAsync(Guid userId, int soLan)
        => _app.GhiCsdlAsync(db =>
        {
            for (var i = 0; i < soLan; i++)
                db.UserActivityLogs.Add(new UserActivityLog
                {
                    UserId = userId, Action = FsrsPersonalization.ReviewActionPrefix + Guid.NewGuid(),
                    Timestamp = DateTime.UtcNow.AddDays(-i)
                });
            return Task.CompletedTask;
        });

    [Fact]
    public void NguongTrangThai_KhopNguongCuaJobHuanLuyen()
        => Assert.Equal(FsrsTrainingJob.MinReviewsToConsider, GetFsrsStatusQueryHandler.Threshold);

    [Fact]
    public async Task TrangOnThe_ChuaCaNhanHoa_NoiThatLichChungVaSoLanOn()
    {
        var nguoi = await _app.NguoiMoiAsync();
        await CoMotTheAsync(nguoi.UserId);
        await GhiLanOnAsync(nguoi.UserId, 3);

        var (ma, than) = await nguoi.GetTextAsync("/flashcard");
        Assert.Equal(200, ma);
        than = WebUtility.HtmlDecode(than);
        Assert.Contains("Nhịp quên của bạn", than);
        Assert.Contains("Lịch chung", than);
        Assert.Contains("3 / 150 lần ôn", than);
        Assert.Contains("147 lần", than);
        Assert.DoesNotContain("Lịch riêng", than);
    }

    [Fact]
    public async Task TrangOnThe_DaCaNhanHoa_HienLichRieng()
    {
        var nguoi = await _app.NguoiMoiAsync();
        await CoMotTheAsync(nguoi.UserId);
        await _app.GhiCsdlAsync(async db =>
        {
            var u = await db.Users.FindAsync(nguoi.UserId);
            u!.FsrsParametersJson = FsrsPersonalization.Serialize(FsrsLab.ParametersFor(FsrsLab.LearnerProfile.QuenNhanh));
            u.FsrsParametersUpdatedAt = new DateTime(2026, 12, 6, 20, 30, 0, DateTimeKind.Utc);   // 03:30 07/12 giờ VN
        });

        var (_, than) = await nguoi.GetTextAsync("/flashcard");
        than = WebUtility.HtmlDecode(than);
        Assert.Contains("Lịch riêng", than);
        Assert.Contains("cập nhật 07/12/2026", than);
        Assert.DoesNotContain("học từ", than);   // số lần ôn hiện tại ≠ số lần ôn lúc huấn luyện — không ghép vào một câu
        Assert.DoesNotContain("lần ôn nữa", than);
    }

    [Fact]
    public async Task TrangOnThe_ChuaCoThe_KhongHienO()
    {
        var nguoi = await _app.NguoiMoiAsync();
        var (_, than) = await nguoi.GetTextAsync("/flashcard");
        Assert.DoesNotContain("Nhịp quên của bạn", WebUtility.HtmlDecode(than));
    }

    [Fact]
    public async Task QuanTri_HocVien_Nhan404()
    {
        var (ma, _) = await _app.DangNhapA().GetTextAsync("/admin/fsrs-lab");
        Assert.Equal(404, ma);
    }

    [Fact]
    public async Task QuanTri_SoLieuThat_DocTuCsdl()
    {
        var nguoi = await _app.NguoiMoiAsync();
        await GhiLanOnAsync(nguoi.UserId, 151);
        await _app.GhiCsdlAsync(async db =>
        {
            var u = await db.Users.FindAsync(nguoi.UserId);
            u!.FsrsParametersJson = FsrsPersonalization.Serialize(FsrsScheduler.DefaultParameters);
        });

        var (ma, than) = await _app.DangNhapAdmin().GetTextAsync("/admin/fsrs-lab");
        Assert.Equal(200, ma);
        than = WebUtility.HtmlDecode(than);
        Assert.Contains("Trên dữ liệu thật", than);
        // Collection dùng chung CSDL ⇒ chỉ chắc chắn "ít nhất" như vừa ghi; người ôn nhiều nhất ≥ 151.
        var maxOn = await _app.DocCsdlAsync(db => Task.FromResult(db.UserActivityLogs
            .Where(l => l.Action.StartsWith(FsrsPersonalization.ReviewActionPrefix))
            .GroupBy(l => l.UserId).Select(g => g.Count()).Max()));
        Assert.True(maxOn >= 151);
        Assert.Contains($"<b>{maxOn}</b><small>lần ôn nhiều nhất</small>", than);
        Assert.DoesNotContain("Lịch hẹn một thẻ mới", than);   // chưa chọn kiểu người học ⇒ chưa chạy thí nghiệm
    }

    [Theory]
    [InlineData(1, 30, 8, "Giữ lịch chung")]
    [InlineData(0, 60, 12, "Nhận lịch riêng")]
    public async Task QuanTri_PhongThuNghiem_ChayDungBoHuanLuyen(int hoSo, int soThe, int soLan, string kyVong)
    {
        var (ma, than) = await _app.DangNhapAdmin().GetTextAsync($"/admin/fsrs-lab?hoSo={hoSo}&the={soThe}&lan={soLan}&lanMp=0");
        Assert.Equal(200, ma);
        than = WebUtility.HtmlDecode(than);
        Assert.Contains(kyVong, than);
        Assert.Contains("Mô phỏng", than);
        // 🔧 (2026-12-24, đợt 62) Trang chỉ còn một bảng; cỡ dữ liệu đã chạy đọc ở hai ô chọn, đáp án là một hàng của bảng.
        Assert.Contains("Lịch hẹn một thẻ mới", than);
        Assert.Contains("<th scope=\"row\">Đáp án</th>", than);
        Assert.Contains($"<option value=\"{soThe}\" selected=\"selected\">", than);
        Assert.Contains($"<option value=\"{soLan}\" selected=\"selected\">", than);
    }

    [Fact]
    public async Task QuanTri_PhongThuNghiem_ThieuDuLieu_KhongCoBangLich_KhongLoi()
    {
        // 10 thẻ × 4 lần: chưa tới bước huấn luyện ⇒ không có bộ ứng viên, log-loss/sai số là NaN. Trang phải hiện lý do,
        // không hiện bảng lịch ôn, và không được ném lỗi vì NaN.
        var (ma, than) = await _app.DangNhapAdmin().GetTextAsync("/admin/fsrs-lab?hoSo=0&the=10&lan=4&lanMp=0");
        Assert.Equal(200, ma);
        than = WebUtility.HtmlDecode(than);
        Assert.Contains("cần tối thiểu", than);
        Assert.DoesNotContain("Lịch hẹn một thẻ mới", than);
    }

    [Fact]
    public async Task QuanTri_DauVaoLa_BiChanVeKhoangChoPhep()
    {
        var (ma, than) = await _app.DangNhapAdmin().GetTextAsync("/admin/fsrs-lab?hoSo=7&the=99999&lan=-1&lanMp=42");
        Assert.Equal(200, ma);
        than = WebUtility.HtmlDecode(than);
        Assert.DoesNotContain("Lịch hẹn một thẻ mới", than);   // hồ sơ không tồn tại ⇒ không chạy
        Assert.DoesNotContain("aria-pressed=\"true\"", than);
        Assert.Contains("<option value=\"60\" selected=\"selected\">60 thẻ</option>", than);
    }
}
