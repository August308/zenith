using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;
using System.Security.Claims;

namespace Zenith.Infrastructure.Services.Notification.Hubs;

/// <summary>
/// Hub DUY NHẤT đẩy thông báo riêng về từng người dùng: tài liệu xử lý xong / hỏng
/// (DocumentReady, DocumentFailed) và tín hiệu "chuông có thay đổi" (NotificationChanged).
/// Nhóm: "user-{userId}" — mỗi người chỉ nhận tin của mình (♻️ EduRAG "notify_{userId}").
///
/// 🔧 (2026-10-04, đợt 22) DocumentHub đã GỘP vào đây. Hai lớp vốn giống nhau từng dòng, nên mỗi
/// trang mở hai WebSocket để làm việc của một. Tên sự kiện giữ nguyên, chỉ đổi đường đi.
///
/// 🔧 (2026-08-25) Vì sao hub nằm ở tầng Infrastructure chứ không ở Zenith.Web: để
/// SignalRNotificationService tiêm thẳng được IHubContext&lt;NotificationHub&gt;. Đặt ở Web thì
/// Infrastructure phải tham chiếu ngược lên Web — trái chiều phụ thuộc của Clean Architecture.
/// Program.cs chỉ `using` namespace này để MapHub.
/// </summary>
[Authorize]
public class NotificationHub : Hub
{
    public override async Task OnConnectedAsync()
    {
        // ♻️ EduRAG pattern: GetByClaimTypes thay vì Session.GetInt32
        var userId = Context.User?.FindFirst(ClaimTypes.NameIdentifier)?.Value;
        if (!string.IsNullOrEmpty(userId))
            await Groups.AddToGroupAsync(Context.ConnectionId, $"user-{userId}");
        await base.OnConnectedAsync();
    }

    public override async Task OnDisconnectedAsync(Exception? exception)
    {
        var userId = Context.User?.FindFirst(ClaimTypes.NameIdentifier)?.Value;
        if (!string.IsNullOrEmpty(userId))
            await Groups.RemoveFromGroupAsync(Context.ConnectionId, $"user-{userId}");
        await base.OnDisconnectedAsync(exception);
    }
}
