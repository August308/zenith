using System.Diagnostics;
using Microsoft.Extensions.Logging;

namespace Zenith.Application.Common;

/// <summary>
/// 🆕 (2026-08-29) NF-P-01…06 — đo thời gian các thao tác mà SRS mục 2.2.1 đặt mốc cụ thể.
///
/// VẤN ĐỀ NÓ GIẢI QUYẾT: SRS ghi 6 con số mục tiêu (chat &lt; 8s, sinh quiz &lt; 15s, xử lý tài
/// liệu &lt; 60s, tìm vector &lt; 200ms, phân tích điểm yếu &lt; 500ms...) nhưng không có chỗ nào
/// trong mã đo đạc cả — nên không ai điền được cột "Đo bằng" trong báo cáo.
///
/// CÁCH DÙNG:
/// <code>
/// using (PerfTimer.Start(_logger, "AiChat", 8000))
/// {
///     ... đoạn cần đo ...
/// }
/// </code>
/// Khi khối kết thúc, một dòng log được ghi ra với tiền tố cố định [PERF]. Vượt ngưỡng thì ghi
/// mức Warning thay vì Information, để lọc nhanh những lần chạy chậm.
///
/// CÁCH ĐỌC SỐ (điền vào báo cáo):
/// <code>
/// findstr "[PERF]" Logs\zenith-*.log          (Windows)
/// grep "\[PERF\]" Logs/zenith-*.log           (Linux/macOS)
/// </code>
///
/// Là <c>readonly struct</c> nên không cấp phát trên heap — đặt trong vòng lặp nóng cũng không
/// tạo rác cho bộ dọn bộ nhớ.
/// </summary>
public readonly struct PerfTimer : IDisposable
{
    private readonly ILogger? _logger;
    private readonly string _operation;
    private readonly long _startTicks;
    private readonly int _budgetMs;

    private PerfTimer(ILogger? logger, string operation, int budgetMs)
    {
        _logger = logger;
        _operation = operation;
        _budgetMs = budgetMs;
        _startTicks = Stopwatch.GetTimestamp();
    }

    /// <param name="budgetMs">Mốc mục tiêu theo SRS. Vượt mốc thì log lên mức Warning.</param>
    public static PerfTimer Start(ILogger? logger, string operation, int budgetMs)
        => new(logger, operation, budgetMs);

    public void Dispose()
    {
        // default(PerfTimer) (struct chưa qua Start) có _operation == null — không có gì để ghi.
        if (_operation == null) return;

        var elapsedMs = (int)Stopwatch.GetElapsedTime(_startTicks).TotalMilliseconds;

        // 🆕 (2026-10-07, đợt 23) Giữ số đo lại cho trang /admin/eval — xem PerfStats. Đặt TRƯỚC
        // phép kiểm logger: nơi gọi không có logger vẫn là một lần đo thật, không có lý do bỏ.
        PerfStats.Record(_operation, elapsedMs, _budgetMs);

        if (_logger == null) return;

        if (elapsedMs > _budgetMs)
        {
            _logger.LogWarning("[PERF] {Operation} mất {ElapsedMs}ms — VƯỢT mốc {BudgetMs}ms",
                _operation, elapsedMs, _budgetMs);
        }
        else
        {
            _logger.LogInformation("[PERF] {Operation} mất {ElapsedMs}ms (mốc {BudgetMs}ms)",
                _operation, elapsedMs, _budgetMs);
        }
    }
}
