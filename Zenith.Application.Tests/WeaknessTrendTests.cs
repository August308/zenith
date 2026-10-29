using System.Text.Json;
using Xunit;
using Zenith.Application.Features.Analysis;
using Zenith.Application.Features.Analysis.Queries;
using Zenith.Domain.Entities;
using Zenith.Domain.Enums;

namespace Zenith.Application.Tests;

/// <summary>
/// 🆕 (2026-09-01) Test cho BIỂU ĐỒ XU HƯỚNG ĐIỂM YẾU.
///
/// Bảng WeaknessSnapshots đã được ghi hằng đêm suốt từ đầu nhưng chưa từng có màn hình nào
/// đọc ra. Test ở đây tập trung vào ba chỗ dễ sai nhất khi biến dữ liệu thô đó thành biểu đồ:
///   ① gộp nhiều bản ghi trong cùng một ngày (nếu không, biểu đồ dồn cục);
///   ② chỉ vẽ chủ đề có ít nhất 2 mốc (một điểm đơn lẻ không thành đường);
///   ③ so sánh tiến bộ theo lần xuất hiện ĐẦU/CUỐI của từng chủ đề, không phải mốc đầu/cuối
///      của cả biểu đồ (nếu không, chủ đề mới học luôn "tiến bộ vượt bậc" một cách giả tạo).
/// </summary>
public class WeaknessTrendTests
{
    private static WeaknessSnapshot Snap(
        DateTime ngay,
        double riskScore,
        Dictionary<string, double>? diemChuDe = null,
        List<string>? patterns = null,
        // 🆕 (2026-09-20, đợt 17) Mặc định là thang ĐANG DÙNG, để mọi test cũ giữ nguyên ý
        // nghĩa: chúng kiểm chuyện gộp ngày và tính tiến bộ, không kiểm chuyện thang đo.
        // Ca thang cũ được viết riêng bên dưới bằng cách truyền tham số này.
        int? scaleVersion = null)
        => new()
        {
            UserId               = Guid.Empty,
            SnapshotDate         = ngay,
            RiskScore            = riskScore,
            RiskLevel            = riskScore >= 65 ? RiskLevel.High : riskScore >= 35 ? RiskLevel.Medium : RiskLevel.Safe,
            TopicScoresJson      = JsonSerializer.Serialize(diemChuDe ?? new Dictionary<string, double>()),
            PatternsDetectedJson = JsonSerializer.Serialize(patterns ?? new List<string>()),
            ScaleVersion         = scaleVersion ?? WeaknessSnapshotScale.Current
        };

    private static readonly DateTime Ngay1 = new(2026, 8, 1, 2, 0, 0, DateTimeKind.Utc);

    // ── Trường hợp không đủ dữ liệu ──────────────────────────────────────────

    [Fact]
    public void KhongCoSnapshotNao_ThiKhongDuDuLieu()
    {
        var xuHuong = GetWeaknessTrendQueryHandler.BuildTrend(new List<WeaknessSnapshot>());

        Assert.False(xuHuong.HasEnoughData);
        Assert.Empty(xuHuong.Points);
        Assert.Equal(0, xuHuong.RiskDelta);
    }

    [Fact]
    public void ChiMotMoc_ThiKhongVeDuocDuong()
    {
        var xuHuong = GetWeaknessTrendQueryHandler.BuildTrend(new[] { Snap(Ngay1, 50) });

        Assert.False(xuHuong.HasEnoughData);
        Assert.Single(xuHuong.Points);
    }

    // ── ① Gộp theo ngày ──────────────────────────────────────────────────────

    [Fact]
    public void NhieuBanGhiCungNgay_GopThanhMotDiem()
    {
        // Tình huống thật: người dùng mở trang Phân tích nhiều lần trong một buổi chiều.
        // Không gộp thì biểu đồ dồn cục ở một ngày rồi trống trơn ở những ngày khác.
        var xuHuong = GetWeaknessTrendQueryHandler.BuildTrend(new[]
        {
            Snap(Ngay1.AddHours(1),  80),
            Snap(Ngay1.AddHours(5),  70),
            Snap(Ngay1.AddHours(9),  60),
            Snap(Ngay1.AddDays(1),   50)
        });

        Assert.Equal(2, xuHuong.Points.Count);
    }

    [Fact]
    public void GopTheoNgay_LayBanGhiMOINHATTrongNgay()
    {
        var xuHuong = GetWeaknessTrendQueryHandler.BuildTrend(new[]
        {
            Snap(Ngay1.AddHours(1), 80),
            Snap(Ngay1.AddHours(9), 60),   // mới nhất trong ngày
            Snap(Ngay1.AddDays(1),  50)
        });

        Assert.Equal(60, xuHuong.Points[0].RiskScore);
    }

    [Fact]
    public void CacDiemSapTheoThoiGianTangDan()
    {
        var xuHuong = GetWeaknessTrendQueryHandler.BuildTrend(new[]
        {
            Snap(Ngay1,            80),
            Snap(Ngay1.AddDays(1), 70),
            Snap(Ngay1.AddDays(2), 60)
        });

        for (var i = 0; i < xuHuong.Points.Count - 1; i++)
            Assert.True(xuHuong.Points[i].Date < xuHuong.Points[i + 1].Date);
    }

    // ── Chênh lệch rủi ro ────────────────────────────────────────────────────

    [Fact]
    public void RuiRoGiam_ThiChenhLechAM()
    {
        // ÂM là TIN TỐT ở đây — chỗ này rất dễ đọc ngược nên view phải diễn giải thành chữ.
        var xuHuong = GetWeaknessTrendQueryHandler.BuildTrend(new[]
        {
            Snap(Ngay1,            80),
            Snap(Ngay1.AddDays(7), 45)
        });

        Assert.Equal(-35, xuHuong.RiskDelta);
    }

    [Fact]
    public void RuiRoTang_ThiChenhLechDUONG()
    {
        var xuHuong = GetWeaknessTrendQueryHandler.BuildTrend(new[]
        {
            Snap(Ngay1,            30),
            Snap(Ngay1.AddDays(7), 62)
        });

        Assert.Equal(32, xuHuong.RiskDelta);
    }

    // ── ② Chủ đề nào vẽ được đường ───────────────────────────────────────────

    [Fact]
    public void ChiTheoDoiChuDeCoITNHATHaiMoc()
    {
        // Chủ đề mới học hôm qua chỉ có một điểm — vẽ ra thì Chart.js nối bừa qua khoảng
        // trống và tạo ra một đường hoàn toàn bịa.
        var xuHuong = GetWeaknessTrendQueryHandler.BuildTrend(new[]
        {
            Snap(Ngay1,            60, new Dictionary<string, double> { ["Mạng"] = 50 }),
            Snap(Ngay1.AddDays(1), 55, new Dictionary<string, double> { ["Mạng"] = 65, ["Bảo mật"] = 40 })
        });

        Assert.Contains("Mạng", xuHuong.TrackedTopics);
        Assert.DoesNotContain("Bảo mật", xuHuong.TrackedTopics);
    }

    // ── ③ Tiến bộ / tụt lùi theo chủ đề ──────────────────────────────────────

    [Fact]
    public void TimDungChuDeTienBoNhatVaTutNhat()
    {
        var xuHuong = GetWeaknessTrendQueryHandler.BuildTrend(new[]
        {
            Snap(Ngay1, 60, new Dictionary<string, double>
            {
                ["Mạng"] = 40, ["Bảo mật"] = 80, ["OOP"] = 60
            }),
            Snap(Ngay1.AddDays(7), 55, new Dictionary<string, double>
            {
                ["Mạng"] = 75,   // +35 — tiến bộ nhất
                ["Bảo mật"] = 55, // −25 — tụt nhất
                ["OOP"] = 62      // +2
            })
        });

        Assert.Equal("Mạng", xuHuong.MostImprovedTopic);
        Assert.Equal(35, xuHuong.MostImprovedDelta);

        Assert.Equal("Bảo mật", xuHuong.MostDeclinedTopic);
        Assert.Equal(-25, xuHuong.MostDeclinedDelta);
    }

    [Fact]
    public void MoiChuDeSoSanhTheoLanXuatHienDAUVaCUOICuaCHINHNo()
    {
        // "Bảo mật" chỉ xuất hiện từ mốc thứ 2. Nếu lấy mốc đầu của cả biểu đồ làm gốc và coi
        // như 0 điểm thì nó sẽ luôn "tiến bộ vượt bậc" — một con số hoàn toàn bịa.
        var xuHuong = GetWeaknessTrendQueryHandler.BuildTrend(new[]
        {
            Snap(Ngay1,            60, new Dictionary<string, double> { ["Mạng"] = 50 }),
            Snap(Ngay1.AddDays(1), 58, new Dictionary<string, double> { ["Mạng"] = 52, ["Bảo mật"] = 70 }),
            Snap(Ngay1.AddDays(2), 56, new Dictionary<string, double> { ["Mạng"] = 54, ["Bảo mật"] = 78 })
        });

        // Bảo mật: 70 → 78 = +8 (KHÔNG phải +78 như khi lấy mốc đầu biểu đồ làm gốc).
        // Mạng chỉ +4 nên Bảo mật thắng — chênh lệch đủ rõ để không phụ thuộc luật phá hoà.
        Assert.Equal("Bảo mật", xuHuong.MostImprovedTopic);
        Assert.Equal(8, xuHuong.MostImprovedDelta);
    }

    [Fact]
    public void KhongChuDeNaoTut_ThiKhongCoChuDeTutNhat()
    {
        var xuHuong = GetWeaknessTrendQueryHandler.BuildTrend(new[]
        {
            Snap(Ngay1,            60, new Dictionary<string, double> { ["Mạng"] = 40 }),
            Snap(Ngay1.AddDays(1), 50, new Dictionary<string, double> { ["Mạng"] = 60 })
        });

        Assert.Null(xuHuong.MostDeclinedTopic);
        Assert.Equal(0, xuHuong.MostDeclinedDelta);
    }

    // ── Chịu được dữ liệu hỏng ───────────────────────────────────────────────

    [Fact]
    public void JsonHong_ThiBoQuaChuDeChuKhongLamHongCaBieuDo()
    {
        // Dữ liệu này do các phiên bản mã TRƯỚC ĐÓ ghi ra và sẽ còn nằm trong DB rất lâu.
        // Một bản ghi sai định dạng không được phép làm chết cả trang Phân tích.
        var hong = Snap(Ngay1, 60);
        hong.TopicScoresJson = "{ đây không phải JSON";

        var xuHuong = GetWeaknessTrendQueryHandler.BuildTrend(new[]
        {
            hong,
            Snap(Ngay1.AddDays(1), 50, new Dictionary<string, double> { ["Mạng"] = 60 })
        });

        Assert.Equal(2, xuHuong.Points.Count);
        Assert.Empty(xuHuong.Points[0].TopicScores);
    }

    [Fact]
    public void JsonRongHoacNull_KhongNemLoi()
    {
        var trong = Snap(Ngay1, 60);
        trong.TopicScoresJson = null;
        trong.PatternsDetectedJson = "";

        var xuHuong = GetWeaknessTrendQueryHandler.BuildTrend(new[] { trong, Snap(Ngay1.AddDays(1), 50) });

        Assert.Equal(2, xuHuong.Points.Count);
        Assert.Empty(xuHuong.Points[0].TopicScores);
        Assert.Empty(xuHuong.Points[0].Patterns);
    }

    [Fact]
    public void DocDuocDanhSachPatternDaLuu()
    {
        var xuHuong = GetWeaknessTrendQueryHandler.BuildTrend(new[]
        {
            Snap(Ngay1, 70, null, new List<string> { "FailStreak", "IsPlateauing" }),
            Snap(Ngay1.AddDays(1), 60)
        });

        Assert.Contains("FailStreak", xuHuong.Points[0].Patterns);
        Assert.Contains("IsPlateauing", xuHuong.Points[0].Patterns);
    }

    [Fact]
    public void GiuNguyenMucRuiRoDaLuu()
    {
        var xuHuong = GetWeaknessTrendQueryHandler.BuildTrend(new[]
        {
            Snap(Ngay1, 80),                 // High
            Snap(Ngay1.AddDays(1), 20)       // Safe
        });

        Assert.Equal(RiskLevel.High, xuHuong.Points[0].RiskLevel);
        Assert.Equal(RiskLevel.Safe, xuHuong.Points[1].RiskLevel);
    }

    // ── 🆕 (2026-09-20, đợt 17) LỌC THEO THANG ĐO ────────────────────────────
    //
    // Ảnh chụp trước đợt 16 ghi tỉ lệ THÔ, ảnh sau ghi tỉ lệ ĐÃ TRỪ MAY RỦI. Vẽ chung một trục
    // thì đúng ngày đổi cách tính sẽ có một cú rơi 25–50 điểm trông như sa sút thật. Nhóm test
    // này chốt rằng mốc cũ bị bỏ, và bị ĐẾM để màn hình còn giải thích được.

    [Fact]
    public void AnhChupThangCu_BiBoKhoiBieuDo()
    {
        var xuHuong = GetWeaknessTrendQueryHandler.BuildTrend(new[]
        {
            Snap(Ngay1,               90, new Dictionary<string, double> { ["SQL"] = 85 }, null, WeaknessSnapshotScale.Raw),
            Snap(Ngay1.AddDays(1),    88, new Dictionary<string, double> { ["SQL"] = 83 }, null, WeaknessSnapshotScale.Raw),
            Snap(Ngay1.AddDays(2),    40, new Dictionary<string, double> { ["SQL"] = 60 }),
            Snap(Ngay1.AddDays(3),    38, new Dictionary<string, double> { ["SQL"] = 62 })
        });

        Assert.Equal(2, xuHuong.Points.Count);
        Assert.Equal(2, xuHuong.SkippedLegacyPoints);
        Assert.True(xuHuong.HasLegacyGap);

        // Chốt đúng điều quan trọng nhất: cú rơi giả không được lọt vào. Nếu còn mốc thang thô
        // thì RiskDelta sẽ là 38 − 90 = −52 ("tiến bộ vượt bậc" bịa ra); đúng phải là 38 − 40.
        Assert.Equal(-2, xuHuong.RiskDelta);
    }

    [Fact]
    public void ToanBoLaThangCu_ThiKhongVeGiCaNhungVanDem()
    {
        var xuHuong = GetWeaknessTrendQueryHandler.BuildTrend(new[]
        {
            Snap(Ngay1,            90, null, null, WeaknessSnapshotScale.Raw),
            Snap(Ngay1.AddDays(1), 80, null, null, WeaknessSnapshotScale.Raw)
        });

        Assert.False(xuHuong.HasEnoughData);
        Assert.Empty(xuHuong.Points);
        // Vẫn phải đếm: màn hình cần phân biệt "chưa học gì" với "có học nhưng tính theo cách cũ".
        Assert.Equal(2, xuHuong.SkippedLegacyPoints);
    }

    [Fact]
    public void ThangDoTuongLai_CungBiBo()
    {
        // Ảnh chụp mang thang đo mới hơn mã đang chạy (gặp khi hạ cấp phiên bản, hoặc hai máy
        // cùng trỏ vào một cơ sở dữ liệu). Cũng không so được — thà bỏ còn hơn trộn hai thang.
        var xuHuong = GetWeaknessTrendQueryHandler.BuildTrend(new[]
        {
            Snap(Ngay1,            50, null, null, WeaknessSnapshotScale.Current + 1),
            Snap(Ngay1.AddDays(1), 45)
        });

        Assert.Single(xuHuong.Points);
        Assert.Equal(1, xuHuong.SkippedLegacyPoints);
    }

    // ── 🔧 (2026-09-28, đợt 18) ĐẾM MỐC, KHÔNG ĐẾM BẢN GHI ───────────────────
    //
    // Bản đợt 17 lấy hiệu số lượng BẢN GHI, nhưng biểu đồ gộp mỗi ngày một điểm và mỗi ngày có
    // thể có 4–5 bản ghi (job 2 giờ sáng + mỗi lần mở trang cách nhau hơn 6 giờ). Hệ quả: 8 ngày
    // dữ liệu cũ hiện thành "40 mốc cũ không hiện" — đúng dòng chữ dựng ra để trấn an lại thành
    // con số vô lý người xem bắt lỗi được.

    [Fact]
    public void NhieuBanGhiTrongMotNgay_ChiTinhLaMotMocBiBo()
    {
        var xuHuong = GetWeaknessTrendQueryHandler.BuildTrend(new[]
        {
            Snap(Ngay1.AddHours(0),  90, null, null, WeaknessSnapshotScale.Raw),
            Snap(Ngay1.AddHours(7),  89, null, null, WeaknessSnapshotScale.Raw),
            Snap(Ngay1.AddHours(14), 88, null, null, WeaknessSnapshotScale.Raw),
            Snap(Ngay1.AddHours(20), 87, null, null, WeaknessSnapshotScale.Raw),
            Snap(Ngay1.AddDays(1),   40),
            Snap(Ngay1.AddDays(2),   38)
        });

        Assert.Equal(1, xuHuong.SkippedLegacyPoints);
        Assert.Equal(2, xuHuong.Points.Count);
    }

    [Fact]
    public void NgayChuyenGiao_KhongTinhLaMocBiBo()
    {
        // Cùng một ngày có cả ảnh thang cũ và ảnh thang mới: ngày đó VẪN hiện trên biểu đồ, nên
        // báo là "mốc bị bỏ" thì con số thừa lên đúng vào ngày chuyển giao — ngày mà người dùng
        // nhìn thấy dữ liệu bình thường.
        var xuHuong = GetWeaknessTrendQueryHandler.BuildTrend(new[]
        {
            Snap(Ngay1.AddHours(0),  90, null, null, WeaknessSnapshotScale.Raw),
            Snap(Ngay1.AddHours(18), 45),
            Snap(Ngay1.AddDays(1),   38)
        });

        Assert.Equal(0, xuHuong.SkippedLegacyPoints);
        Assert.False(xuHuong.HasLegacyGap);
        Assert.Equal(2, xuHuong.Points.Count);
    }

    [Fact]
    public void KhongCoAnhChupNao_ThiKhongBaoCoMocBiBo()
    {
        var xuHuong = GetWeaknessTrendQueryHandler.BuildTrend(new List<WeaknessSnapshot>());

        Assert.Equal(0, xuHuong.SkippedLegacyPoints);
        Assert.False(xuHuong.HasLegacyGap);
    }
}
