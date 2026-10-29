using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Zenith.Infrastructure.Data;

namespace Zenith.Infrastructure.Services.Health;

/// <summary>
/// 🆕 (2026-08-25) Health check cho SQL Server — tự viết bằng AppDbContext.Database.CanConnectAsync()
/// thay vì gói Microsoft.Extensions.Diagnostics.HealthChecks.EntityFrameworkCore / AspNetCore.HealthChecks.SqlServer
/// (đều là NuGet package riêng, không có sẵn trong shared framework — tránh rủi ro không cài được
/// package mới trong sandbox không truy cập api.nuget.org).
/// </summary>
public class DatabaseHealthCheck : IHealthCheck
{
    private readonly AppDbContext _db;
    public DatabaseHealthCheck(AppDbContext db) { _db = db; }

    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken ct = default)
    {
        try
        {
            var canConnect = await _db.Database.CanConnectAsync(ct);
            return canConnect
                ? HealthCheckResult.Healthy("SQL Server đang hoạt động")
                : HealthCheckResult.Unhealthy("Không kết nối được SQL Server");
        }
        catch (Exception ex)
        {
            return HealthCheckResult.Unhealthy("Database health check lỗi", ex);
        }
    }
}
