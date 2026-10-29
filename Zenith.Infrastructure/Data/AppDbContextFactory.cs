using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace Zenith.Infrastructure.Data;

/// <summary>
/// Design-time factory cho EF Core Migrations.
/// </summary>
public class AppDbContextFactory : IDesignTimeDbContextFactory<AppDbContext>
{
    public AppDbContext CreateDbContext(string[] args)
    {
        var optionsBuilder = new DbContextOptionsBuilder<AppDbContext>();
        optionsBuilder.UseSqlServer(
            "Server=localhost\\SQLEXPRESS01;Database=ZenithDB;Trusted_Connection=True;TrustServerCertificate=True",
            sql => sql.CommandTimeout(60)
        );
        return new AppDbContext(optionsBuilder.Options);
    }
}
