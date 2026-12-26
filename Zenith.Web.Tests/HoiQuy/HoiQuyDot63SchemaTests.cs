using System.Reflection;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore.Migrations;
using Zenith.Infrastructure.Data;

namespace Zenith.Web.Tests.HoiQuy;

/// <summary>
/// 🆕 (2026-12-24, đợt 63) Lỗi 9: thêm migration mà quên sinh lại database/schema.sql thì người chấm dựng CSDL bằng script sẽ thiếu
/// bảng (ba bảng ví token của đợt 55 từng thiếu). Test so tệp nộp kèm với danh sách migration thật trong mã.
/// </summary>
public class HoiQuyDot63SchemaTests
{
    private static string GocKho()
    {
        var d = new DirectoryInfo(AppContext.BaseDirectory);
        while (d != null && !File.Exists(Path.Combine(d.FullName, "database", "schema.sql"))) d = d.Parent;
        return d?.FullName ?? throw new InvalidOperationException("Không tìm thấy database/schema.sql từ thư mục chạy test");
    }

    private static List<string> Migration() => typeof(AppDbContext).Assembly.GetTypes()
        .Select(t => t.GetCustomAttribute<MigrationAttribute>()?.Id).OfType<string>().OrderBy(x => x, StringComparer.Ordinal).ToList();

    [Fact]
    public void SchemaSql_ChuaMoiMigration_VaBaBangViToken()
    {
        var sql = File.ReadAllText(Path.Combine(GocKho(), "database", "schema.sql"));
        var thieu = Migration().Where(m => !sql.Contains($"VALUES (N'{m}'")).ToList();
        Assert.True(thieu.Count == 0, "schema.sql thiếu migration (sinh lại theo database/README.md): " + string.Join(", ", thieu));
        foreach (var bang in new[] { "TokenWallets", "TokenUsageLogs", "TokenTopUpOrders" }) Assert.Contains($"CREATE TABLE [{bang}]", sql);
    }

    [Theory]
    [InlineData("README.md")]
    [InlineData("database/README.md")]
    public void Readme_GhiDungSoMigration(string tep)
    {
        var so = Regex.Match(File.ReadAllText(Path.Combine(GocKho(), tep)), @"(\d+) migration");
        Assert.True(so.Success, tep + " không còn câu ghi số migration");
        Assert.Equal(Migration().Count.ToString(), so.Groups[1].Value);
    }
}
