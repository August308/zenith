using Xunit;
using Zenith.Application.Features.Demo;

namespace Zenith.Application.Tests;

/// <summary>
/// 🆕 (2026-09-15, đợt 14) Kiểm KỊCH BẢN dữ liệu trình diễn.
///
/// Những thứ kiểm ở đây đều là thứ chỉ lộ ra trên màn hình lúc đang demo — tức là lúc không
/// sửa được: lịch sử rơi vào tương lai, chuỗi ngày không đứt (nên bản đồ nhiệt phẳng lì), điểm
/// không chia hết cho số câu (ra "7.3/10 câu đúng"), hay không có chủ đề nào đủ yếu để trang
/// Phân tích nói được điều gì.
/// </summary>
public class DemoPlanTests
{
    private static List<DemoPlan.Day> Ngay() => DemoPlan.BuildDays();

    [Fact]
    public void DungSoNgayVaKhongCoNgayTuongLai()
    {
        var ds = Ngay();
        Assert.Equal(DemoPlan.Days, ds.Count);
        Assert.All(ds, d => Assert.InRange(d.DayOffset, 0, DemoPlan.Days - 1));
        Assert.Equal(ds.Select(d => d.DayOffset).Distinct().Count(), ds.Count);
    }

    [Fact]
    public void TaiLap_HaiLanGoiRaCungKetQua()
    {
        // Mất tính tái lập thì không tập dượt trước buổi demo được.
        Assert.Equal(DemoPlan.BuildDays(), DemoPlan.BuildDays());
        Assert.Equal(DemoPlan.BuildAttempts(Ngay()), DemoPlan.BuildAttempts(Ngay()));
    }

    [Fact]
    public void ChuoiHienTaiDung6Ngay()
    {
        var ds = Ngay().ToDictionary(d => d.DayOffset);
        var chuoi = 0;
        for (var i = 0; i < DemoPlan.Days && ds[i].Studied; i++) chuoi++;
        Assert.Equal(6, chuoi);
    }

    [Fact]
    public void ChuoiDaiNhatDaiHonChuoiHienTai()
    {
        // Hai con số bằng nhau thì bản đồ nhiệt không kể được câu chuyện nào.
        var ds = Ngay().OrderByDescending(d => d.DayOffset).ToList();
        int dai = 0, chay = 0;
        foreach (var d in ds) { chay = d.Studied ? chay + 1 : 0; dai = Math.Max(dai, chay); }
        Assert.True(dai >= 13, $"chuỗi dài nhất = {dai}, cần ít nhất 13");
    }

    [Fact]
    public void CoNgayNghi_DeBanDoNhietKhongPhangLi()
        => Assert.Contains(Ngay(), d => !d.Studied);

    [Fact]
    public void NgayNghiKhongCoHoatDong_VaNgayHocThiCo()
    {
        Assert.All(Ngay(), d =>
        {
            if (d.Studied) Assert.True(d.Actions > 0);
            else Assert.Equal(0, d.Actions);
        });
    }

    [Fact]
    public void MoiLuotLamBaiDeuRoiVaoNgayCoHoc()
    {
        var ds = Ngay();
        // Dùng coHoc.Contains(...) thay cho Assert.Contains(x, tap): Assert.Contains có cả quá tải
        // nhận ISet<T> lẫn IEnumerable<T>, và tuỳ phiên bản xUnit mà chúng có thể nhập nhằng.
        var coHoc = ds.Where(d => d.Studied).Select(d => d.DayOffset).ToHashSet();

        // 🔧 (2026-09-30, đợt 20) TẮT xUnit2017 tại đúng chỗ này, kèm lý do.
        //
        // Bộ phân tích khuyên đổi sang Assert.Contains — nhưng đó chính là thứ chú thích ngay trên
        // đã cân nhắc và loại. Đây là cảnh báo DUY NHẤT của cả bản dựng 1248 ca test, và để nguyên
        // thì mỗi lần chạy `dotnet test` nó lại xuất hiện, làm người đọc log tưởng có việc chưa làm.
        //
        // Tắt hẹp trong hai dòng chứ không tắt ở mức tệp hay mức project: nếu về sau có ai viết
        // Assert.True(...Contains(...)) thật sự do sơ suất, bộ phân tích vẫn bắt được.
#pragma warning disable xUnit2017
        Assert.All(DemoPlan.BuildAttempts(ds), a => Assert.True(coHoc.Contains(a.DayOffset)));
#pragma warning restore xUnit2017
    }

    [Fact]
    public void MoiNgayNhieuNhatMotLuot()
    {
        var at = DemoPlan.BuildAttempts(Ngay());
        Assert.All(at.GroupBy(a => a.DayOffset), g => Assert.Single(g));
    }

    [Fact]
    public void DiemChiaHetChoSoCau_DeSoCauDungLaSoNguyen()
    {
        // 62% trên 10 câu là "6.2 câu đúng" — con số không tồn tại, và trang Kết quả sẽ lộ ngay.
        Assert.All(DemoPlan.BuildAttempts(Ngay()),
            a => Assert.Equal(0, a.Score * a.TotalCount % 100));
    }

    [Fact]
    public void DiemNamTrongKhoangHopLe()
        => Assert.All(DemoPlan.BuildAttempts(Ngay()), a => Assert.InRange(a.Score, 0, 100));

    [Fact]
    public void MoiChuDeDeuCoItNhatMotLuot()
    {
        var at = DemoPlan.BuildAttempts(Ngay());
        foreach (var cd in DemoPlan.Topics)
            Assert.Contains(at, a => a.Topic == cd.Name);
    }

    [Fact]
    public void CoChuDeDuYeu_DeTrangPhanTichNoiDuocDieuGiDo()
    {
        var at = DemoPlan.BuildAttempts(Ngay());
        var trungBinh = at.GroupBy(a => a.Topic)
            .Select(g => (g.Key, Tb: g.Average(x => x.Score)))
            .ToList();
        Assert.Contains(trungBinh, t => t.Tb < 70);   // có chỗ yếu
        Assert.Contains(trungBinh, t => t.Tb >= 70);  // và có chỗ khá, để biểu đồ có tương phản
    }

    [Fact]
    public void DiemCaiThienDanTheoThoiGian()
    {
        // Nửa gần đây phải khá hơn nửa xa — nếu không thì biểu đồ xu hướng đi ngang và mất hẳn ý nghĩa.
        var at = DemoPlan.BuildAttempts(Ngay());
        var gan = at.Where(a => a.DayOffset < DemoPlan.Days / 2).Average(a => a.Score);
        var xa = at.Where(a => a.DayOffset >= DemoPlan.Days / 2).Average(a => a.Score);
        Assert.True(gan > xa, $"gần={gan:F1} không cao hơn xa={xa:F1}");
    }

    [Fact]
    public void ThoiGianLamBaiLaSoDuong()
        => Assert.All(DemoPlan.BuildAttempts(Ngay()), a => Assert.True(a.TimeTakenSeconds > 0));

    [Fact]
    public void XpLaSoDuongVaTangTheoSoLuot()
    {
        var ds = Ngay();
        var at = DemoPlan.BuildAttempts(ds);
        var xp = DemoPlan.XpFor(at, ds);
        Assert.True(xp > 0);
        Assert.True(xp > DemoPlan.XpFor(at.Take(1).ToList(), ds));
    }

    [Fact]
    public void NhanDemoKhongRong_VaChuDeKhongTrungTen()
    {
        Assert.False(string.IsNullOrWhiteSpace(DemoPlan.Marker));
        Assert.Equal(DemoPlan.Topics.Count, DemoPlan.Topics.Select(t => t.Name).Distinct().Count());
    }
}
