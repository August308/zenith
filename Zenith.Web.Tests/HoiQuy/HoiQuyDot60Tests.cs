using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Zenith.Application.Features.Flashcards;
using Zenith.Domain.Entities;
using Zenith.Domain.Interfaces;
using Zenith.Infrastructure.Services.Background;
using Zenith.Web.Tests.HaTang;

namespace Zenith.Web.Tests.HoiQuy;

/// <summary>
/// 🆕 (2026-12-24, đợt 60) Job huấn luyện FSRS chạy trên CSDL thật: khi lượt học tuần này bị từ chối mà bộ riêng ĐANG DÙNG thua lịch
/// chung rõ rệt thì phải trả người học về lịch chung. Trước đợt 60 bộ cũ nằm lại vĩnh viễn dù nhật ký ghi "giữ nguyên bộ mặc định".
/// </summary>
[Collection(UngDungCollection.Ten)]
public class HoiQuyDot60Tests
{
    private readonly UngDungFixture _app;
    public HoiQuyDot60Tests(UngDungFixture app) => _app = app;

    /// <summary>Ghi lịch sử ôn vào CSDL đúng dạng ứng dụng ghi, đặt bộ riêng đang dùng, chạy job, trả về bộ riêng sau đó và lý do ghi nhật ký.</summary>
    private async Task<(string? Json, DateTime? CapNhat, string LyDo)> ChayJobAsync(double[]? dangDung, List<FsrsOptimizer.ReviewLog> lichSu)
    {
        var nguoi = await _app.NguoiMoiAsync();
        await _app.GhiCsdlAsync(async db =>
        {
            foreach (var l in lichSu)
                db.UserActivityLogs.Add(new UserActivityLog
                {
                    UserId = nguoi.UserId, Action = FsrsPersonalization.ReviewActionPrefix + l.CardId,
                    Timestamp = l.ReviewedAtUtc, MetadataJson = JsonSerializer.Serialize(new { rating = l.Rating })
                });
            var u = await db.Users.FindAsync(nguoi.UserId);
            u!.FsrsParametersJson = dangDung == null ? null : FsrsPersonalization.Serialize(dangDung);
            u.FsrsParametersUpdatedAt = dangDung == null ? null : new DateTime(2026, 12, 6, 0, 0, 0, DateTimeKind.Utc);
        });

        using (var scope = _app.Factory.Services.CreateScope())
            await new FsrsTrainingJob(scope.ServiceProvider.GetRequiredService<IUnitOfWork>(), NullLogger<FsrsTrainingJob>.Instance).ExecuteAsync();

        return await _app.DocCsdlAsync(async db =>
        {
            var u = await db.Users.FindAsync(nguoi.UserId);
            var nk = db.UserActivityLogs.Where(l => l.UserId == nguoi.UserId && l.Action.StartsWith(FsrsPersonalization.TrainingActionPrefix)).Single();
            return (u!.FsrsParametersJson, u.FsrsParametersUpdatedAt, JsonDocument.Parse(nk.MetadataJson!).RootElement.GetProperty("reason").GetString()!);
        });
    }

    [Fact]
    public async Task BiTuChoi_BoRiengDangDungKemRoRet_TraVeLichChung()
    {
        var (json, capNhat, lyDo) = await ChayJobAsync(
            FsrsLab.ParametersFor(FsrsLab.LearnerProfile.QuenNhanh), FsrsLab.Simulate(FsrsScheduler.DefaultParameters, 60, 12, 6001));
        Assert.Null(json);
        Assert.Null(capNhat);
        Assert.Contains("trả về lịch chung", lyDo);
    }

    [Fact]
    public async Task BiTuChoi_BoRiengDangDungChuaKemRoRet_GiuLai()
    {
        // Người nhớ lâu thật, bộ riêng đúng. Lượt này không nhận bộ mới, và bộ đang dùng tình cờ kém lịch chung một chút trên phần kiểm
        // chứng ⇒ vẫn không được gỡ.
        var dung = FsrsLab.ParametersFor(FsrsLab.LearnerProfile.NhoLau);
        var (json, capNhat, lyDo) = await ChayJobAsync(dung, FsrsLab.Simulate(dung, 60, 12, 3002));
        Assert.Equal(FsrsPersonalization.Serialize(dung), json);
        Assert.NotNull(capNhat);
        Assert.Contains("Tiếp tục giữ bộ riêng đang dùng", lyDo);
    }

    [Theory]
    [InlineData("hoSo=0", "Nhận bộ riêng", false)]
    [InlineData("hoSo=1", "Từ chối — giữ lịch chung", false)]
    [InlineData("hoSo=1&lanMp=0", "Nhận bộ riêng", true)]
    public async Task PhongThuNghiem_MacDinhLaTruongHopThuongGap_LanNhanNhamThiNoiRo(string thamSo, string kyVong, bool nhanNham)
    {
        // Người trung bình được nhận là nhận NHẦM (khoảng 5% số lần, đúng mức của phép kiểm định). Trang mở mặc định ở một lần thường gặp;
        // ai chọn đúng lần hiếm đó thì trang phải giải thích, không để người xem tưởng cổng kiểm định hỏng.
        var (ma, than) = await _app.DangNhapAdmin().GetTextAsync("/admin/fsrs-lab?" + thamSo);
        Assert.Equal(200, ma);
        than = System.Net.WebUtility.HtmlDecode(than);
        Assert.Contains(kyVong, than);
        Assert.Equal(nhanNham, than.Contains("nhận nhầm do may rủi"));
    }
}
