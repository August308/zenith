using Xunit;
using Zenith.Application.Features.Courses;
using Zenith.Domain.Entities;

namespace Zenith.Application.Tests;

/// <summary>🆕 (2026-09-13, đợt 12) Bảng xếp hạng đề thi cuối khoá.</summary>
public class CourseExamRulesTests
{
    private static readonly DateTime T0 = new(2026, 9, 13, 8, 0, 0, DateTimeKind.Utc);
    private static QuizAttempt A(Guid u, int diem, int giay, int phutSau)
        => new() { UserId = u, Score = diem, TimeTakenSeconds = giay, CompletedAt = T0.AddMinutes(phutSau) };

    private static readonly Guid An = Guid.NewGuid(), Binh = Guid.NewGuid(), Cuong = Guid.NewGuid();
    private static Dictionary<Guid, string> Ten => new() { [An] = "An", [Binh] = "Bình", [Cuong] = "Cường" };

    [Fact]
    public void MoiNguoiMotDong_LayLuotCaoNhat()
    {
        var bang = CourseExamRules.Leaderboard(new[] { A(An, 40, 300, 0), A(An, 90, 400, 5), A(Binh, 70, 200, 1) }, Ten, An);
        Assert.Equal(2, bang.Count);
        Assert.Equal("An", bang[0].Name);
        Assert.Equal(90, bang[0].Score);
        Assert.True(bang[0].IsMe);
        Assert.False(bang[1].IsMe);
    }

    [Fact]
    public void DongDiem_AiLamNhanhHonDungTruoc()
    {
        var bang = CourseExamRules.Leaderboard(new[] { A(An, 80, 900, 0), A(Binh, 80, 300, 9) }, Ten, Cuong);
        Assert.Equal("Bình", bang[0].Name);
        Assert.Equal(1, bang[0].Rank);
        Assert.Equal(2, bang[1].Rank);
    }

    [Fact]
    public void KhongCoThoiGian_KhongDuocXepTruocNguoiCoDoThoiGian()
    {
        // TimeTakenSeconds = 0 nghĩa là KHÔNG ĐO ĐƯỢC (bài cũ, mất mạng giữa chừng), không phải
        // "làm trong 0 giây" — nếu coi là 0 thì những lượt đó luôn chiếm hạng nhất một cách vô lý.
        var bang = CourseExamRules.Leaderboard(new[] { A(An, 80, 0, 0), A(Binh, 80, 600, 1) }, Ten, An);
        Assert.Equal("Bình", bang[0].Name);
    }

    [Fact]
    public void CatTheoTake()
        => Assert.Single(CourseExamRules.Leaderboard(new[] { A(An, 90, 100, 0), A(Binh, 80, 100, 1) }, Ten, An, take: 1));

    [Fact]
    public void ThuHang_TinhTrenToanBoDuLieu_KhongBiCatBoiTake()
    {
        var luot = new[] { A(An, 95, 100, 0), A(Binh, 90, 100, 1), A(Cuong, 50, 100, 2) };
        Assert.Equal(3, CourseExamRules.RankOf(luot, Cuong));
        Assert.Equal(1, CourseExamRules.RankOf(luot, An));
    }

    [Fact]
    public void ChuaLam_ThiKhongCoThuHang()
        => Assert.Null(CourseExamRules.RankOf(new[] { A(An, 95, 100, 0) }, Binh));

    [Fact]
    public void TenDe_CoTenKhoaVaNgay()
        => Assert.Equal("Đề thi cuối khoá: CSDL (13/09)", CourseExamRules.BuildTitle("CSDL", new DateTime(2026, 9, 13)));

    [Fact]
    public void NguoiDaXoa_VanHienDuocMotNhan()
        => Assert.Equal("(đã xoá)", CourseExamRules.Leaderboard(new[] { A(An, 10, 10, 0) }, new Dictionary<Guid, string>(), An)[0].Name);
}
