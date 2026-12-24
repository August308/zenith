using System.Text;
using Microsoft.AspNetCore.Mvc;
using Zenith.Application.Common.Interfaces;
using Zenith.Application.Features.Chat;
using Zenith.Application.Features.Chat.Intent;
using Zenith.Domain.Interfaces;

namespace Zenith.Web.Controllers;

/// <summary>
/// 🆕 (2026-12-10, đợt 52) Trang quản trị BỘ LỌC TIN NHẮN CHAT — mô hình phân loại tự huấn luyện đứng trước đường RAG.
///
/// Bốn việc, theo đúng vòng đời của một mô hình chạy thật:
///   1. Đổi chế độ Off / Shadow / Enforce lúc đang chạy (không cần deploy). Đổi tay mất khi máy chủ khởi động lại —
///      cố ý: muốn bật chặn lâu dài thì ghi vào cấu hình "Chat:IntentFilter:Mode", có dấu vết rõ ràng.
///   2. Thử một câu: xem bốn xác suất và quyết định ngay trên trang — cũng là cách trình bày mô hình trước hội đồng.
///   3. Số liệu 30 ngày từ nhật ký: bao nhiêu tin mô hình muốn chặn / đã chặn, theo nhãn; các tin bị gắn cờ gần nhất
///      để soát chặn nhầm.
///   4. Tải CSV các tin bị gắn cờ, đúng định dạng huan_luyen.py --that đọc ⇒ gán nhãn thật ⇒ huấn luyện lại.
/// Kế thừa AdminControllerBase ⇒ người không phải Admin nhận 404.
/// </summary>
[Route("admin/chat-filter")]
public class AdminChatFilterController : AdminControllerBase
{
    public const int LookbackDays = 30;
    public const int MaxLogs = 5000;
    public const int RecentShown = 40;

    private readonly ChatIntentGate _gate;

    public AdminChatFilterController(ICurrentUserService currentUser, IUnitOfWork uow, ChatIntentGate gate)
        : base(currentUser, uow) => _gate = gate;

    /// <param name="FollowUpInSession">
    /// 🆕 (đợt 53, rà soát) Câu này khớp quy tắc câu nối tiếp: gõ giữa một phiên đã có hội thoại thì cổng cho qua.
    /// Ô thử không có phiên nên vẫn hiện quyết định "tin đầu phiên", kèm ghi chú này.
    /// </param>
    public sealed record TryResult(string Text, MessageIntentPrediction Prediction, bool WouldBlock, string Reply,
        bool FollowUpInSession = false);

    public sealed record PageModel(
        ChatIntentMode Mode, double Threshold, MessageIntentModel? Model,
        ChatIntentStats.Summary Stats, IReadOnlyList<ChatIntentStats.EvalRow> Evaluation,
        TryResult? Try, int LookbackDays, double? InjectionThreshold);

    [HttpGet("")]
    public async Task<IActionResult> Index(string? thu = null, CancellationToken ct = default)
    {
        var logs = await Uow.ActivityLogs.GetChatIntentLogsAsync(DateTime.UtcNow.AddDays(-LookbackDays), MaxLogs, ct);
        var model = _gate.Model;

        TryResult? thuCau = null;
        if (model != null && !string.IsNullOrWhiteSpace(thu))
        {
            // Cùng giới hạn độ dài với ô chat — trang thử không phải lối vào để đẩy chuỗi khổng lồ qua mô hình.
            var cau = thu.Length > ChatRules.MaxQuestionLength ? thu[..ChatRules.MaxQuestionLength] : thu;
            var p = model.Predict(cau);
            var muonChan = _gate.WouldBlock(model, p);
            var gia = new ChatIntentVerdict(ChatIntentMode.Enforce, muonChan ? p.BlockLabel : model.PassLabel, p.TopLabel,
                p.NonStudyProbability, _gate.Threshold, muonChan, muonChan, model.Version);
            thuCau = new TryResult(cau, p, muonChan, muonChan ? _gate.ReplyFor(gia, cau) : "",
                _gate.IsFollowUpCandidate(gia, cau));
        }

        return View("~/Views/AdminChatFilter/Index.cshtml", new PageModel(
            _gate.Mode, _gate.Threshold, model,
            ChatIntentStats.Build(logs, RecentShown),
            model == null ? Array.Empty<ChatIntentStats.EvalRow>() : ChatIntentStats.EvaluationRows(model.MetricsJson),
            thuCau, LookbackDays, _gate.InjectionThreshold));
    }

    [HttpPost("mode")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> SetMode(string? mode, CancellationToken ct)
    {
        // Không dùng ParseMode (giá trị lạ ⇒ Shadow) ở đây: bấm nhầm/sửa form thì báo lỗi, không lặng lẽ đổi chế độ.
        if (!Enum.TryParse<ChatIntentMode>(mode, ignoreCase: false, out var m) || !Enum.IsDefined(m))
        {
            TempData["Error"] = "Chế độ không hợp lệ.";
            return Redirect("/admin/chat-filter");
        }
        var cu = _gate.Mode;
        _gate.Mode = m;
        // Ghi dấu vết ai đổi, đổi từ gì sang gì — bật chặn là quyết định ảnh hưởng mọi người học.
        await Uow.ActivityLogs.LogAsync(CurrentUser.UserId!.Value, $"AdminChatFilterMode:{cu}->{m}", null, ct);
        await Uow.SaveChangesAsync(ct);
        TempData["Success"] = m switch
        {
            ChatIntentMode.Enforce => "Đã bật CHẶN: tin không phải câu hỏi học nhận câu trả lời mẫu, không gọi AI.",
            ChatIntentMode.Shadow => "Đã chuyển sang CHẠY BÓNG: chỉ ghi nhận dự đoán, không chặn tin nào.",
            _ => "Đã TẮT bộ lọc: mọi tin đi thẳng vào đường RAG như trước."
        };
        return Redirect("/admin/chat-filter");
    }

    [HttpGet("export")]
    public async Task<IActionResult> Export(CancellationToken ct)
    {
        var logs = await Uow.ActivityLogs.GetChatIntentLogsAsync(DateTime.UtcNow.AddDays(-LookbackDays), MaxLogs, ct);
        var tom = ChatIntentStats.Build(logs, MaxLogs);
        // BOM UTF-8 để Excel trên Windows mở đúng tiếng Việt.
        var bytes = Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(ChatIntentStats.ExportCsv(tom.RecentFlagged))).ToArray();
        return File(bytes, "text/csv; charset=utf-8", $"tin-bi-gan-co-{DateTime.UtcNow:yyyyMMdd}.csv");
    }
}
