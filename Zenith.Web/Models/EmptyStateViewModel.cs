namespace Zenith.Web.Models;

/// <summary>
/// 🆕 (2026-10-07, đợt 23) Dữ liệu cho partial Shared/_EmptyState.cshtml — "trạng thái rỗng" dùng
/// chung của mọi màn danh sách.
/// </summary>
/// <param name="Icon">Một emoji lớn. Thuần trang trí (aria-hidden).</param>
/// <param name="Title">Nói cái gì đang trống.</param>
/// <param name="Text">Nói vì sao trống và bước kế tiếp là gì.</param>
/// <param name="ActionLabel">Nhãn nút. null ⇒ không có nút.</param>
/// <param name="ActionUrl">Đường dẫn nội bộ nút sẽ mở. Dùng cái này HOẶC <paramref name="ActionAct"/>.</param>
/// <param name="ActionAct">Tên hành động data-act (vd "openUploadModal") cho nút mở hộp thoại ngay trên trang.</param>
public sealed record EmptyStateViewModel(
    string Icon, string Title, string Text,
    string? ActionLabel = null, string? ActionUrl = null, string? ActionAct = null);
