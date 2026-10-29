using Microsoft.Extensions.Diagnostics.HealthChecks;
using Zenith.Application.Common.Interfaces;

namespace Zenith.Infrastructure.Services.Health;

/// <summary>
/// 🆕 (2026-08-25) Health check cho Qdrant — dùng IVectorService.IsHealthyAsync (đã implement ở
/// task Qdrant). Dùng IHealthCheck có sẵn trong ASP.NET Core shared framework
/// (Microsoft.Extensions.Diagnostics.HealthChecks) — KHÔNG cần thêm NuGet package nào, an toàn
/// với sandbox không truy cập được api.nuget.org.
/// </summary>
public class QdrantHealthCheck : IHealthCheck
{
    private readonly IVectorService _vector;
    public QdrantHealthCheck(IVectorService vector) { _vector = vector; }

    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken ct = default)
    {
        try
        {
            var healthy = await _vector.IsHealthyAsync(ct);
            return healthy
                ? HealthCheckResult.Healthy("Qdrant đang hoạt động")
                : HealthCheckResult.Unhealthy("Qdrant không phản hồi");
        }
        catch (Exception ex)
        {
            return HealthCheckResult.Unhealthy("Qdrant health check lỗi", ex);
        }
    }
}
