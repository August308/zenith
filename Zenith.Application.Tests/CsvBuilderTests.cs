using Xunit;
using Zenith.Application.Features.Admin;

namespace Zenith.Application.Tests;

/// <summary>🆕 (2026-09-13, đợt 11) CSV báo cáo lớp — chỗ dễ làm lệch cột nhất là tên người Việt.</summary>
public class CsvBuilderTests
{
    [Fact] public void OThuong_KhongBoc() => Assert.Equal("Nguyễn Văn A", CsvBuilder.Cell("Nguyễn Văn A"));
    [Fact] public void ODauPhay_DuocBoc() => Assert.Equal("\"A, lớp 23DTH\"", CsvBuilder.Cell("A, lớp 23DTH"));
    [Fact] public void ONhayKep_DuocNhanDoi() => Assert.Equal("\"Chủ đề \"\"khó\"\"\"", CsvBuilder.Cell("Chủ đề \"khó\""));
    [Fact] public void OXuongDong_DuocBoc() => Assert.StartsWith("\"", CsvBuilder.Cell("dòng 1\ndòng 2"));
    [Fact] public void ONull_ThanhRong() => Assert.Equal("", CsvBuilder.Cell(null));

    [Theory]
    [InlineData("=1+1", "'=1+1")]
    [InlineData("+A1", "'+A1")]
    [InlineData("-2", "'-2")]
    [InlineData("@SUM(A1)", "'@SUM(A1)")]
    public void OBatDauBangCongThuc_BiVoHieuHoa(string vao, string mongDoi)
        => Assert.Equal(mongDoi, CsvBuilder.Cell(vao));

    [Fact]
    public void GhepDayDu()
    {
        var csv = CsvBuilder.Build(
            new[] { "Tên", "Điểm" },
            new[] { new string?[] { "A, B", "80" }, new string?[] { "C", null } });
        Assert.Equal("Tên,Điểm\r\n\"A, B\",80\r\nC,\r\n", csv);
    }

    [Fact]
    public void CoBomUtf8_DeExcelDocDungTiengViet()
    {
        var bytes = CsvBuilder.ToFileBytes("Tên\r\n");
        Assert.Equal(new byte[] { 0xEF, 0xBB, 0xBF }, bytes.Take(3));
    }
}
