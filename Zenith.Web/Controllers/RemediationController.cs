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
        // 🔧 (2026-11-23, đợt 43) Phần tính toán (giai đoạn, đến hạn, lượt kiểm đang mở…) chuyển vào RemediationService;
        // controller chỉ ghép thêm thứ hiện-một-lần từ bộ nhớ đệm.
        var trang = await _svc.GetCasePageAsync(toi, id, ct);
        if (trang is null) return NotFound();
        var vm = new CaseViewModel
        {
            Case = trang.Case,
            Stage = trang.Stage,
            Factor = trang.Factor,
            Evidence = trang.Evidence,
            Grade = trang.Grade,
            NeedsExplanation = trang.NeedsExplanation,
            ExplanationBlocks = trang.ExplanationBlocks,
            Due = trang.Due,
            HasPool = trang.HasPool,
            Check = trang.Check,
            LastResult = LayMotLan<LastCheck>(KhoaKetQua(toi, id)),
            Draft = LayMotLan<string>(KhoaNhap(toi, id)),
        };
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
    // 🔧 (2026-11-23, đợt 43) [FromForm(Name = "a")] — KHÔNG được bỏ Name.
    // Dictionary là tham số phức hợp: khi form không có khoá a[...] nào (người học bấm Nộp mà chưa chọn đáp án),
    // model binder của MVC lùi về TIỀN TỐ RỖNG và cố đọc MỌI khoá của form ("seconds", "__RequestVerificationToken")
    // làm khoá Guid ⇒ FormatException ⇒ trang 500. Đặt tên tường minh thì binder chỉ tìm "a[...]" và trả về rỗng.
    public async Task<IActionResult> Submit(Guid id, [FromForm(Name = "a")] Dictionary<Guid, string>? a, int seconds, CancellationToken ct)
    {
        if (CurrentUser.UserId is not Guid toi) return RedirectToAction("Login", "Auth");
        var ca = await _svc.GetCaseAsync(toi, id, ct);
        if (ca is null) return NotFound();
        var kq = await _svc.SubmitCheckAsync(ca, a, seconds, ct);
        if (!kq.IsSuccess) { TempData["Error"] = kq.Message; return Redirect($"/tutor/case/{id}#buoc-kiem"); }
        _cache.Set(KhoaKetQua(toi, id), LastCheck.From(kq.Data!), HanKetQua);
        return Redirect($"/tutor/case/{id}#ket-qua");
    }

    // ── Kiểm trễ đến hạn — trộn nhiều chủ đề ─────────────────────────────────────────────────

    [HttpGet("due")]
    public async Task<IActionResult> Due(CancellationToken ct)
    {
        if (CurrentUser.UserId is not Guid toi) return RedirectToAction("Login", "Auth");
        var trang = await _svc.GetDuePageAsync(toi, ct);
        return View("~/Views/Tutor/Due.cshtml", new DueViewModel
        {
            Groups = trang.Groups,
            Interleaved = trang.Interleaved,
            NeedPool = trang.NeedPool,
            Results = LayMotLan<List<RemediationService.DueResult>>(KhoaDue(toi)) ?? new(),
        });
    }

    /// <summary>
    /// 🆕 (2026-12-22, đợt 56) Soạn thêm câu kiểm cho các chủ đề đến hạn mà kho đã cạn. Tách khỏi trang GET vì sinh câu là
    /// một lượt AI: phải POST + [EnableRateLimiting("ai")] thì cổng ví token và hạn mức mới chặn được (xem
    /// RemediationService.StartCheckAsync, tham số allowAi).
    /// </summary>
    [HttpPost("due/prepare")]
    [ValidateAntiForgeryToken]
    [EnableRateLimiting("ai")]
    public async Task<IActionResult> DuePrepare(CancellationToken ct)
    {
        if (CurrentUser.UserId is not Guid toi) return RedirectToAction("Login", "Auth");
        var (ok, hong) = await _svc.PrepareDueAsync(toi, ct);
        if (hong > 0)
            TempData["Error"] = $"Chưa soạn được câu cho {hong} chủ đề — kiểm tra tài liệu đã xử lý xong chưa, rồi thử lại sau ít phút.";
        else if (ok > 0)
            TempData["Success"] = $"Đã soạn câu kiểm mới cho {ok} chủ đề.";
        return Redirect("/tutor/due");
    }

    [HttpPost("due")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> DueSubmit([FromForm(Name = "a")] Dictionary<Guid, string>? a, int seconds, CancellationToken ct)
    {
        if (CurrentUser.UserId is not Guid toi) return RedirectToAction("Login", "Auth");
        var kq = await _svc.SubmitDueAsync(toi, a, seconds, ct);
        if (!kq.IsSuccess) TempData["Error"] = kq.Message;
        else _cache.Set(KhoaDue(toi), kq.Data!, HanKetQua);
        return Redirect("/tutor/due");
    }

    // ── View model ────────────────────────────────────────────────────────────────────────────

    public sealed class CaseViewModel
    {
        public RemediationService.CaseInfo Case { get; set; } = null!;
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
        public List<RemediationService.DueGroup> Groups { get; init; } = new();
        public List<RemediationService.DueItem> Interleaved { get; init; } = new();
        /// <summary>🆕 (đợt 56) Chủ đề đến hạn nhưng hết câu chưa gặp — hiện nút "Soạn câu kiểm".</summary>
        public List<RemediationService.CaseInfo> NeedPool { get; init; } = new();
        public List<RemediationService.DueResult> Results { get; init; } = new();
    }
}
