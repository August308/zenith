namespace Zenith.Web.Helpers;

/// <summary>
/// 🆕 (2026-12-24, đợt 61) Đánh dấu controller hoặc action thuộc nhóm mục phụ (xem
/// <see cref="Zenith.Application.Common.FeatureFlags.Extras"/>). Cùng cơ chế với <see cref="GamificationFeatureAttribute"/>:
/// chỉ là nhãn, <see cref="Zenith.Web.Middleware.FeatureGateMiddleware"/> đọc từ metadata của endpoint và trả 404 khi tắt.
///
/// Khác nhóm game ở chỗ dán được lên TỪNG action: mục phụ nằm xen trong controller của phần chính (sơ đồ tư duy ở
/// DocumentController, thi thử ở QuizController), tách controller riêng chỉ để dán nhãn sẽ đổi hết đường dẫn.
/// </summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method, Inherited = true)]
public sealed class ExtraFeatureAttribute : Attribute
{
}
