using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Zenith.Application.Common;
using Zenith.Application.Common.Interfaces;
using Zenith.Application.Features.Tokens;

namespace Zenith.Infrastructure.Services.Tokens;

/// <summary>
/// 🆕 (2026-12-17, đợt 55) Nhận số token từ GeminiAiService sau mỗi lượt gọi mô hình và trừ vào ví của người trả
/// (<see cref="AiBilling.Current"/>).
///
/// ━━ VÌ SAO DÙNG MỘT PHẠM VI DI RIÊNG ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
/// Lượt AI xảy ra GIỮA một handler: handler có thể đang giữ những thay đổi chưa lưu (một tin nhắn chat vừa thêm, một
/// quiz đang dựng). Ghi ví bằng chính DbContext đó là lưu luôn cả nửa việc của handler — hoặc, khi ví va chạm và phải
/// ClearTracking, xoá mất việc của handler. Phạm vi riêng = DbContext riêng: ví ghi độc lập, handler không bị chạm tới.
///
/// Singleton: không giữ trạng thái, chỉ giữ IServiceScopeFactory.
/// </summary>
public sealed class TokenUsageRecorder : IAiUsageRecorder
{
    private readonly IServiceScopeFactory _scopes;
    private readonly ILogger<TokenUsageRecorder> _logger;

    public TokenUsageRecorder(IServiceScopeFactory scopes, ILogger<TokenUsageRecorder> logger)
    {
        _scopes = scopes;
        _logger = logger;
    }

    public async Task RecordAsync(AiUsage usage, CancellationToken ct = default)
    {
        var nguoiTra = AiBilling.Current;
        if (nguoiTra == null || usage.TotalTokens <= 0) return;
        try
        {
            using var phamVi = _scopes.CreateScope();
            var vi = phamVi.ServiceProvider.GetRequiredService<TokenService>();
            // CancellationToken.None CÓ CHỦ Ý: người dùng đóng tab khi câu trả lời vừa xong thì token đã bị nhà cung cấp
            // tính rồi — huỷ việc ghi sổ lúc đó chỉ biến lượt ấy thành miễn phí.
            var tru = await vi.ChargeAsync(nguoiTra.UserId, usage, nguoiTra.Feature, DateTime.UtcNow, CancellationToken.None);
            if (tru == null)
                _logger.LogWarning("Không ghi được {Tokens} token cho {UserId} ({Feature}) sau nhiều lần thử",
                    usage.TotalTokens, nguoiTra.UserId, nguoiTra.Feature);
        }
        catch (Exception ex)
        {
            // Hợp đồng IAiUsageRecorder: không bao giờ ném — câu trả lời người dùng đã chờ quan trọng hơn một dòng sổ.
            _logger.LogError(ex, "Ghi token thất bại cho {UserId} ({Feature}, {Tokens} token)",
                nguoiTra.UserId, nguoiTra.Feature, usage.TotalTokens);
        }
    }
}
