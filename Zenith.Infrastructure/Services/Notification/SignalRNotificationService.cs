using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.Logging;
using Zenith.Application.Common.Interfaces;
using Zenith.Infrastructure.Services.Notification.Hubs;

namespace Zenith.Infrastructure.Services.Notification;

/// <summary>
/// Implementation thật của INotificationService — dùng IHubContext để đẩy event realtime.
/// ♻️ EduRAG: group "user-{userId}" pattern (giống hệt logic OnConnectedAsync trong 2 Hub).
/// Lỗi SignalR không được làm crash luồng nghiệp vụ chính (vd document vẫn phải chuyển
/// Status=Ready trong DB dù client không nhận được toast) — mọi lỗi ở đây chỉ log, không throw.
/// </summary>
public class SignalRNotificationService : INotificationService
{
    private readonly ILogger<SignalRNotificationService> _logger;
    private readonly IHubContext<NotificationHub> _notificationHub;

    public SignalRNotificationService(
        ILogger<SignalRNotificationService> logger,
        IHubContext<NotificationHub> notificationHub)
    {
        _logger = logger;
        _notificationHub = notificationHub;
    }

    public async Task NotifyDocumentReadyAsync(Guid userId, Guid documentId, string title, int totalChunks, CancellationToken ct = default)
    {
        try
        {
            await _notificationHub.Clients.Group($"user-{userId}").SendAsync("DocumentReady", new
            {
                documentId,
                title,
                totalChunks
            }, ct);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "SignalR NotifyDocumentReadyAsync thất bại cho document {DocumentId}", documentId);
        }
    }

    public async Task NotifyDocumentFailedAsync(Guid userId, Guid documentId, string errorMessage, CancellationToken ct = default)
    {
        try
        {
            await _notificationHub.Clients.Group($"user-{userId}").SendAsync("DocumentFailed", new
            {
                documentId,
                errorMessage
            }, ct);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "SignalR NotifyDocumentFailedAsync thất bại cho document {DocumentId}", documentId);
        }
    }

    public async Task NotifyUserAsync(Guid userId, string eventName, object payload, CancellationToken ct = default)
    {
        try
        {
            await _notificationHub.Clients.Group($"user-{userId}").SendAsync(eventName, payload, ct);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "SignalR NotifyUserAsync({Event}) thất bại cho user {UserId}", eventName, userId);
        }
    }
}
