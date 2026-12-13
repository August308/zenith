namespace Zenith.Web.Helpers;

/// <summary>
/// 🆕 (2026-12-13, đợt 54) Đánh dấu controller thuộc nhóm game/động lực (Thi đấu, Bắn Chữ, Xếp hạng).
/// Chỉ là nhãn: <see cref="Zenith.Web.Middleware.FeatureGateMiddleware"/> đọc nó từ metadata của endpoint
/// và trả 404 khi <see cref="Zenith.Application.Common.FeatureFlags.Gamification"/> tắt.
///
/// Vì sao không làm filter MVC: [Authorize] được middleware UseAuthorization xử lý TRƯỚC mọi filter, nên
/// người chưa đăng nhập gõ /duel sẽ bị đẩy sang trang đăng nhập rồi mới gặp 404 — lộ ra rằng trang có tồn
/// tại. Middleware đặt ngay sau UseRouting trả 404 cho mọi người, như thể trang chưa từng có.
/// </summary>
[AttributeUsage(AttributeTargets.Class, Inherited = true)]
public sealed class GamificationFeatureAttribute : Attribute
{
}
