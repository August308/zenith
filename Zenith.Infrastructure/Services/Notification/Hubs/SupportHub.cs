using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using System.Security.Claims;
using Zenith.Domain.Enums;
using Zenith.Infrastructure.Data;

namespace Zenith.Infrastructure.Services.Notification.Hubs;

/// <summary>
/// 🆕 (2026-09-12, đợt 10) Kênh thời gian thực cho hộp thư hỗ trợ. Nhóm "user-{id}" cho từng người
/// và nhóm "admins" cho mọi Admin đang mở trang.
///
/// ━━ VÌ SAO HUB KHÔNG CÓ HÀM GỬI TIN ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
/// Tin nhắn đi qua POST của controller (có chống CSRF, kiểm dữ liệu, lưu cơ sở dữ liệu) rồi
/// controller mới đẩy qua IHubContext. Nếu hub cũng nhận tin thì có HAI đường ghi với hai bộ kiểm
/// — và mất mạng giữa chừng thì tin "đã hiện" bên kia nhưng không có trong cơ sở dữ liệu. Một
/// đường ghi duy nhất: hub chỉ là loa phát.
///
/// Vai trò Admin đọc từ cơ sở dữ liệu lúc kết nối (không từ claim JWT), cùng lý do AdminControllerBase.
/// </summary>
[Authorize]
public class SupportHub : Hub
{
    public const string AdminsGroup = "admins";
    private readonly AppDbContext _db;
    public SupportHub(AppDbContext db) { _db = db; }

    public override async Task OnConnectedAsync()
    {
        var raw = Context.User?.FindFirst(ClaimTypes.NameIdentifier)?.Value;
        if (Guid.TryParse(raw, out var userId))
        {
            await Groups.AddToGroupAsync(Context.ConnectionId, $"user-{userId}");
            var laAdmin = await _db.Users.AsNoTracking().AnyAsync(u => u.Id == userId && u.IsActive && u.Role == UserRole.Admin);
            if (laAdmin) await Groups.AddToGroupAsync(Context.ConnectionId, AdminsGroup);
        }
        await base.OnConnectedAsync();
    }
}
