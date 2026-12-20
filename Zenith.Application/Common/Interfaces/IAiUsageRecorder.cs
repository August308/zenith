namespace Zenith.Application.Common.Interfaces;

/// <summary>
/// 🆕 (2026-12-17, đợt 55) Số token của MỘT lượt gọi mô hình, đúng như nhà cung cấp báo về
/// (hoặc ước lượng khi không báo — <see cref="Estimated"/>).
/// </summary>
public sealed record AiUsage(int PromptTokens, int CompletionTokens, bool Estimated = false)
{
    public int TotalTokens => Math.Max(0, PromptTokens) + Math.Max(0, CompletionTokens);
}

/// <summary>
/// 🆕 (2026-12-17, đợt 55) Nơi dịch vụ AI báo số token sau mỗi lượt gọi mô hình.
///
/// Dịch vụ AI không biết ai đang dùng (nó chỉ nhận prompt) — người trả token nằm ở <see cref="AiBilling.Current"/>,
/// do lớp gọi (controller, job nền) đặt. Bản cài đặt đọc người trả ở đó và trừ ví; không có người trả (job đánh giá
/// RAG của Admin, Admin tự dùng) thì bỏ qua.
///
/// Hợp đồng: KHÔNG BAO GIỜ ném. Ghi sổ hỏng không được làm mất câu trả lời người dùng đã chờ — lỗi chỉ được ghi log.
/// </summary>
public interface IAiUsageRecorder
{
    Task RecordAsync(AiUsage usage, CancellationToken ct = default);
}
