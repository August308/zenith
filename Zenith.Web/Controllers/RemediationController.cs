using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Caching.Memory;
using Zenith.Application.Common.Interfaces;
using Zenith.Application.Features.Analysis;
using Zenith.Application.Features.Analysis.Remediation;
using Zenith.Domain.Interfaces;

namespace Zenith.Web.Controllers;

/// <summary>
/// 🆕 (2026-10-26, đợt 29) VÒNG CHỮA ĐIỂM YẾU — /tutor/case/{id}, /tutor/due. "Gia sư AI nâng cấp thành vòng chữa"
/// (August chốt): phiên gia sư cũ (/tutor, tutor.js) vẫn giữ cho học nhanh một chủ đề; còn CA CHỮA là thứ có
/// trạng thái lâu dài (bảng WeaknessCases) — vì kiểm trễ 1 · 3 · 7 ngày không thể sống trong trình duyệt.
///
/// Vì sao dựng bằng biểu mẫu máy chủ (POST → chuyển hướng) thay vì JSON + JavaScript như tutor.js: mọi bước của ca
/// phải còn nguyên khi người học đóng máy rồi quay lại ngày hôm sau; trang dựng từ CSDL mỗi lần mở là đúng nhất.
/// Không có thuộc tính sự kiện nội tuyến (CSP). Các bước gọi AI mang [EnableRateLimiting("ai")] ⇒ vào hạn mức AI.
/// </summary>
[Route("tutor")]
public class RemediationController : ZenithControllerBase
{
    private readonly RemediationService _svc;
    private readonly IMemoryCache _cache;

    public RemediationController(RemediationService svc, IMemoryCache cache, ICurrentUserService currentUser, IUnitOfWork uow) : base(currentUser, uow)
    {
        _svc = svc;
        _cache = cache;
    }

    // 🔧 (2026-10-29, đợt 33) KẾT QUẢ LƯỢT KIỂM + BẢN NHÁP TỰ GIẢI THÍCH đi qua BỘ NHỚ ĐỆM MÁY CHỦ, không qua TempData.
    //
    // TempData mặc định nằm trong COOKIE (mã hoá + base64). Bộ chuyển JSON của nó thoát mọi chữ có dấu thành \uXXXX
    // (6 byte/ký tự) — năm câu kèm lời giải tiếng Việt thành cookie 15–20 KB, bản nháp 4000 ký tự cũng cỡ đó. Trên máy
    // cá nhân Kestrel nhận tới 32 KB nên không ai thấy; sau proxy của Render/Cloudflare (giới hạn mỗi tiêu đề ~16 KB)
    // trình duyệt gửi kèm cookie quá cỡ ⇒ yêu cầu bị chặn trước khi tới ứng dụng, cookie không được đọc nên không được
    // xoá, và MỌI trang sau đó cùng lỗi cho tới khi người học đóng trình duyệt. Bộ nhớ đệm chỉ cần một khoá ngắn theo
    // (người, ca); máy chủ khởi động lại thì mất kết quả vừa nộp — chỉ mất phần hiển thị, điểm và giai đoạn đã lưu CSDL.
    private static readonly TimeSpan HanKetQua = TimeSpan.FromMinutes(10);
    private static string KhoaKetQua(Guid nguoi, Guid ca) => $"rc:check:{nguoi:N}:{ca:N}";
    private static string KhoaNhap(Guid nguoi, Guid ca) => $"rc:draft:{nguoi:N}:{ca:N}";
    private static string KhoaDue(Guid nguoi) => $"rc:due:{nguoi:N}";

    /// <summary>Lấy rồi XOÁ — kết quả chỉ hiện một lần sau chuyển hướng, đúng như TempData trước đây.</summary>
    private T? LayMotLan<T>(string khoa) where T : class
    {
        if (!_cache.TryGetValue(khoa, out T? giaTri)) return null;
        _cache.Remove(khoa);
        return giaTri;
    }

    // ── Mở ca ─────────────────────────────────────────────────────────────────────────────────

    [HttpPost("case/open")]
    [ValidateAntiForgeryToken]
    [EnableRateLimiting("ai")]
    public async Task<IActionResult> Open(string? topic, Guid? documentId, CancellationToken ct)
    {
        if (CurrentUser.UserId is not Guid toi) return RedirectToAction("Login", "Auth");
        if (string.IsNullOrWhiteSpace(topic)) { TempData["Error"] = "Chọn một chủ đề để chữa."; return Redirect("/analysis"); }
        var kq = await _svc.OpenAsync(toi, topic, documentId, ct);
        if (!kq.IsSuccess) { TempData["Error"] = kq.Message; return Redirect("/analysis"); }
        return Redirect("/tutor/case/" + kq.Data);
    }

    // ── Trang ca ──────────────────────────────────────────────────────────────────────────────

    [HttpGet("case/{id:guid}")]
    public async Task<IActionResult> Case(Guid id, CancellationToken ct)
    {
        if (CurrentUser.UserId is not Guid toi) return RedirectToAction("Login", "Auth");
        var ca = await _svc.GetCaseAsync(toi, id, ct);
        if (ca is null) return NotFound();
        var vm = new CaseViewModel
        {
            Case = ca,
            Stage = (RemediationPolicy.Stage)ca.Stage,
            Factor = (WeaknessDiagnosis.Factor)ca.Factor,
            Evidence = RemediationService.ReadEvidence(ca.EvidenceJson),
            Grade = RemediationService.ReadGrade(ca.ExplanationFeedback),
            NeedsExplanation = RemediationPolicy.NeedsExplanation((WeaknessDiagnosis.Factor)ca.Factor),
            ExplanationBlocks = RemediationService.ExplanationBlocks(ca),
            Due = RemediationPolicy.IsDue((RemediationPolicy.Stage)ca.Stage, ca.NextCheckAt, DateTime.UtcNow),
            HasPool = ca.PoolQuizId.HasValue,
        };
        // Lượt kiểm đang mở (chưa nộp) ⇒ hiện lại đúng các câu đó, không chọn câu mới.
        if (RemediationService.DocDangCho(ca.PendingCheckJson).Count > 0)
        {
            var mo = await _svc.StartCheckAsync(ca, ct);
            if (mo.IsSuccess) vm.Check = mo.Data;
        }
        vm.LastResult = LayMotLan<LastCheck>(KhoaKetQua(toi, id));
        vm.Draft = LayMotLan<string>(KhoaNhap(toi, id));
        return View("~/Views/Tutor/Case.cshtml", vm);
    }

    [HttpPost("case/{id:guid}/teach")]
    [ValidateAntiForgeryToken]
    [EnableRateLimiting("ai")]
    public async Task<IActionResult> Teach(Guid id, CancellationToken ct)
    {
        if (CurrentUser.UserId is not Guid toi) return RedirectToAction("Login", "Auth");
        var ca = await _svc.GetCaseAsync(toi, id, ct);
        if (ca is null) return NotFound();
        var kq = await _svc.TeachAsync(ca, ct);
        if (!kq.IsSuccess) TempData["Error"] = kq.Message;
        return Redirect($"/tutor/case/{id}#buoc-giang");
    }

    [HttpPost("case/{id:guid}/explain")]
    [ValidateAntiForgeryToken]
    [EnableRateLimiting("ai")]
    public async Task<IActionResult> Explain(Guid id, string? text, CancellationToken ct)
    {
        if (CurrentUser.UserId is not Guid toi) return RedirectToAction("Login", "Auth");
        var ca = await _svc.GetCaseAsync(toi, id, ct);
        if (ca is null) return NotFound();
        var kq = await _svc.ExplainAsync(ca, text, ct);
        if (!kq.IsSuccess)
        {
            TempData["Error"] = kq.Message;
            // Giữ bài viết dở để người học khỏi gõ lại (xem chú thích "bộ nhớ đệm máy chủ" ở đầu lớp). Kẹp 4000 như ô nhập.
            if (!string.IsNullOrEmpty(text))
                _cache.Set(KhoaNhap(toi, id), text.Length <= 4000 ? text : text[..4000], TimeSpan.FromMinutes(30));
        }
        return Redirect($"/tutor/case/{id}#buoc-giai-thich");
    }

    [HttpPost("case/{id:guid}/pool")]
    [ValidateAntiForgeryToken]
    [EnableRateLimiting("ai")]
    public async Task<IActionResult> Pool(Guid id, CancellationToken ct)
    {
        if (CurrentUser.UserId is not Guid toi) return RedirectToAction("Login", "Auth");
        var ca = await _svc.GetCaseAsync(toi, id, ct);
        if (ca is null) return NotFound();
        if (await _svc.EnsurePoolAsync(ca, ct, RemediationPolicy.InitialCheckSize)) TempData["Success"] = "Đã sinh kho câu mới.";
        else TempData["Error"] = "Chưa sinh được kho câu — kiểm tra tài liệu đã xử lý xong chưa, rồi thử lại.";
        return Redirect($"/tutor/case/{id}");
    }

    [HttpPost("case/{id:guid}/start")]
    [ValidateAntiForgeryToken]
    [EnableRateLimiting("ai")]   // có thể phải sinh thêm câu khi kho cạn
    public async Task<IActionResult> Start(Guid id, CancellationToken ct)
    {
        if (CurrentUser.UserId is not Guid toi) return RedirectToAction("Login", "Auth");
        var ca = await _svc.GetCaseAsync(toi, id, ct);
        if (ca is null) return NotFound();
        var kq = await _svc.StartCheckAsync(ca, ct);
        if (!kq.IsSuccess) TempData["Error"] = kq.Message;
        return Redirect($"/tutor/case/{id}#buoc-kiem");
    }

    [HttpPost("case/{id:guid}/submit")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Submit(Guid id, [FromForm] Dictionary<Guid, string>? a, int seconds, CancellationToken ct)
    {
        if (CurrentUser.UserId is not Guid toi) return RedirectToAction("Login", "Auth");
        var ca = await _svc.GetCaseAsync(toi, id, ct);
        if (ca is null) return NotFound();
        var kq = await _svc.SubmitCheckAsync(ca, a, seconds, ct);
        if (!kq.IsSuccess) { TempData["Error"] = kq.Message; return Redirect($"/tutor/case/{id}"); }
        _cache.Set(KhoaKetQua(toi, id), LastCheck.From(kq.Data!), HanKetQua);
        return Redirect($"/tutor/case/{id}#ket-qua");
    }

    // ── Kiểm trễ đến hạn — trộn nhiều chủ đề ─────────────────────────────────────────────────

    [HttpGet("due")]
    public async Task<IActionResult> Due(CancellationToken ct)
    {
        if (CurrentUser.UserId is not Guid toi) return RedirectToAction("Login", "Auth");
        var vm = new DueViewModel();
        foreach (var ca in await _svc.DueCasesAsync(toi, ct))
        {
            var kq = await _svc.StartCheckAsync(ca, ct);
            if (kq.IsSuccess && kq.Data is { Count: > 0 } cau) vm.Groups.Add((ca, cau));
        }
        // XEN KẼ: câu 1 của chủ đề A, câu 1 của B, câu 2 của A… — buộc người học nhận ra "câu này thuộc chủ đề nào"
        // trước khi trả lời (luyện xen kẽ), thay vì làm liền một mạch một chủ đề.
        var maxLen = vm.Groups.Count == 0 ? 0 : vm.Groups.Max(g => g.Items.Count);
        for (var i = 0; i < maxLen; i++)
            foreach (var g in vm.Groups)
                if (i < g.Items.Count) vm.Interleaved.Add((g.Case, g.Items[i]));
        vm.Results = LayMotLan<List<DueResultLine>>(KhoaDue(toi)) ?? new();
        return View("~/Views/Tutor/Due.cshtml", vm);
    }

    [HttpPost("due")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> DueSubmit([FromForm] Dictionary<Guid, string>? a, int seconds, CancellationToken ct)
    {
        if (CurrentUser.UserId is not Guid toi) return RedirectToAction("Login", "Auth");
        var ketQua = new List<DueResultLine>();
        var cacCa = await _svc.DueCasesAsync(toi, ct);
        // Tính TRƯỚC vòng lặp: nộp xong một ca thì PendingCheckJson của ca đó bị xoá.
        // Thời gian chia theo số câu của từng chủ đề — chỉ để ghi nhận, không ảnh hưởng chấm.
        var tong = Math.Max(1, cacCa.Sum(c => RemediationService.DocDangCho(c.PendingCheckJson).Count));
        foreach (var ca in cacCa)
        {
            var cau = RemediationService.DocDangCho(ca.PendingCheckJson);
            if (cau.Count == 0) continue;
            var phan = cau.ToDictionary(q => q, q => a is not null && a.TryGetValue(q, out var v) ? v : "");
            var kq = await _svc.SubmitCheckAsync(ca, phan, Math.Max(1, seconds * cau.Count / tong), ct);
            if (kq.IsSuccess && kq.Data is { } d)
                ketQua.Add(new DueResultLine(ca.Id, ca.Topic, d.Outcome.Passed, d.Outcome.Title, d.Outcome.Message,
                    d.Review.Count(r => r.Correct), d.Review.Count));
        }
        if (ketQua.Count == 0) TempData["Error"] = "Không có lượt kiểm nào đang chờ.";
        _cache.Set(KhoaDue(toi), ketQua, HanKetQua);
        return Redirect("/tutor/due");
    }

    // ── View model ────────────────────────────────────────────────────────────────────────────

    public sealed class CaseViewModel
    {
        public Zenith.Domain.Entities.WeaknessCase Case { get; set; } = null!;
        public RemediationPolicy.Stage Stage { get; set; }
        public WeaknessDiagnosis.Factor Factor { get; set; }
        public RemediationService.CaseEvidence Evidence { get; set; } = null!;
        public RemediationPrompts.Grade? Grade { get; set; }
        public bool NeedsExplanation { get; set; }
        public bool ExplanationBlocks { get; set; }
        public bool Due { get; set; }
        public bool HasPool { get; set; }
        public List<RemediationService.CheckItem>? Check { get; set; }
        public LastCheck? LastResult { get; set; }
        /// <summary>🆕 (đợt 33) Bài tự giải thích chưa chấm được lần trước (AI bận) — thay cho TempData["ExplainDraft"].</summary>
        public string? Draft { get; set; }
    }

    /// <summary>Kết quả lượt kiểm vừa nộp — hiện một lần sau chuyển hướng (🔧 đợt 33: giữ trong IMemoryCache, không qua TempData).</summary>
    public sealed record LastCheck(bool Passed, string Title, string Message, bool Rote, List<RemediationService.ReviewItem> Review)
    {
        public static LastCheck From(RemediationService.CheckResult r)
            => new(r.Outcome.Passed, r.Outcome.Title, r.Outcome.Message, r.Rote, r.Review.ToList());
    }

    public sealed class DueViewModel
    {
        public List<(Zenith.Domain.Entities.WeaknessCase Case, List<RemediationService.CheckItem> Items)> Groups { get; } = new();
        public List<(Zenith.Domain.Entities.WeaknessCase Case, RemediationService.CheckItem Item)> Interleaved { get; } = new();
        public List<DueResultLine> Results { get; set; } = new();
    }

    public sealed record DueResultLine(Guid CaseId, string Topic, bool Passed, string Title, string Message, int Correct, int Total);
}
