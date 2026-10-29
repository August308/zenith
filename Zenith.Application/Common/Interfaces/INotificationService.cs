namespace Zenith.Application.Common.Interfaces;

/// <summary>
/// Interface cho SignalR notification service.
/// ♻️ EduRAG: Giữ group-based pattern từ NotificationHub.
/// Groups: "user-{userId}" cho personal notifications.
///         "doc-{documentId}" cho document processing status.
/// </summary>
public interface INotificationService
{
    /// <summary>
    /// Notify user khi document processing xong.
    /// ♻️ EduRAG: SendAsync("DocumentIndexed", ...) pattern từ RagController.
    /// </summary>
    Task NotifyDocumentReadyAsync(Guid userId, Guid documentId, string title, int totalChunks, CancellationToken ct = default);

    /// <summary>Notify document processing thất bại.</summary>
    Task NotifyDocumentFailedAsync(Guid userId, Guid documentId, string errorMessage, CancellationToken ct = default);

    /// <summary>Notify chung cho user — quiz mới, reminder, daily digest.</summary>
    Task NotifyUserAsync(Guid userId, string eventName, object payload, CancellationToken ct = default);
}
