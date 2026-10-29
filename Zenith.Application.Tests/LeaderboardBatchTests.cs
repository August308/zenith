using Xunit;
using Zenith.Application.Features.Leaderboard.Queries;

namespace Zenith.Application.Tests;

/// <summary>
/// 🆕 (2026-09-20, đợt 17) Test cho phép CHIA LÔ khi nạp hồ sơ ở Bảng xếp hạng.
///
/// ━━ VÌ SAO CẦN ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
/// Bản cũ truyền cả danh sách ID vào một Contains, mà EF Core dịch thành mệnh đề IN với mỗi
/// ID là một tham số. SQL Server chỉ nhận 2.100 tham số mỗi câu lệnh ⇒ vượt ngưỡng là trang
/// NÉM LỖI và trắng, không phải chậm đi.
///
/// Chia lô là loại mã dễ sai một đơn vị nhất: sót phần tử cuối, lặp phần tử ở ranh giới, hoặc
/// treo vô hạn khi kích thước lô bằng 0. Và cái sai đó KHÔNG lộ ra ở dữ liệu nhỏ — nó chỉ hiện
/// đúng lúc dữ liệu đủ lớn, tức là ở môi trường thật.
/// </summary>
public class LeaderboardBatchTests
{
    private static List<int> DsSo(int n) => Enumerable.Range(1, n).ToList();

    [Fact]
    public void ChiaHetThiKhongCoLoThua()
    {
        var los = GetLeaderboardQueryHandler.ChiaLo(DsSo(2000), 1000).ToList();

        Assert.Equal(2, los.Count);
        Assert.All(los, lo => Assert.Equal(1000, lo.Count));
    }

    [Fact]
    public void ChiaKhongHetThiLoCuoiNganHon()
    {
        var los = GetLeaderboardQueryHandler.ChiaLo(DsSo(2500), 1000).ToList();

        Assert.Equal(3, los.Count);
        Assert.Equal(1000, los[0].Count);
        Assert.Equal(1000, los[1].Count);
        Assert.Equal(500, los[2].Count);
    }

    [Fact]
    public void KhongSotVaKhongLapPhanTuNao()
    {
        // Điều quan trọng nhất: gộp mọi lô lại phải ra ĐÚNG danh sách ban đầu, đúng thứ tự.
        // Sót một ID nghĩa là một người biến mất khỏi bảng xếp hạng — im lặng, không lỗi.
        var goc = DsSo(2500);
        var gop = GetLeaderboardQueryHandler.ChiaLo(goc, 1000).SelectMany(x => x).ToList();

        Assert.Equal(goc, gop);
    }

    [Fact]
    public void DanhSachRongThiKhongCoLoNao()
    {
        Assert.Empty(GetLeaderboardQueryHandler.ChiaLo(new List<int>(), 1000));
    }

    [Fact]
    public void ItHonMotLoThiVanRaDungMotLo()
    {
        // Ca thường gặp nhất trong thực tế — lớp vài chục người.
        var los = GetLeaderboardQueryHandler.ChiaLo(DsSo(37), 1000).ToList();

        Assert.Single(los);
        Assert.Equal(37, los[0].Count);
    }

    [Fact]
    public void DungMotPhanTu()
    {
        var los = GetLeaderboardQueryHandler.ChiaLo(DsSo(1), 1000).ToList();

        Assert.Single(los);
        Assert.Equal(new[] { 1 }, los[0]);
    }

    [Fact]
    public void DungBangMotLoChanChan()
    {
        // Ranh giới cổ điển: đúng bằng kích thước lô thì phải ra MỘT lô, không phải hai (lô thứ
        // hai rỗng là lỗi hay gặp, và nó tạo ra một truy vấn thừa với danh sách rỗng).
        var los = GetLeaderboardQueryHandler.ChiaLo(DsSo(1000), 1000).ToList();

        Assert.Single(los);
        Assert.Equal(1000, los[0].Count);
    }

    [Fact]
    public void KichThuocLoPhiLyThiKhongTreo()
    {
        // 0 hoặc số âm phải được chặn về 1. Không chặn thì vòng lặp không bao giờ tiến lên và
        // treo cả tiến trình — hỏng tệ hơn hẳn so với việc ném lỗi.
        var los = GetLeaderboardQueryHandler.ChiaLo(DsSo(3), 0).ToList();
        Assert.Equal(3, los.Count);

        var loAm = GetLeaderboardQueryHandler.ChiaLo(DsSo(3), -5).ToList();
        Assert.Equal(3, loAm.Count);
    }

    [Fact]
    public void VuotNguong2100ThamSoVanChiaDuocAnToan()
    {
        // Chính là ca mà bàn giao cảnh báo: hơn ~2.100 người trong kỳ.
        var los = GetLeaderboardQueryHandler.ChiaLo(DsSo(2101), 1000).ToList();

        Assert.All(los, lo => Assert.True(lo.Count <= 2100, "mỗi lô phải dưới trần tham số của SQL Server"));
        Assert.Equal(2101, los.Sum(l => l.Count));
    }
}
