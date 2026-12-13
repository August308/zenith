using Microsoft.AspNetCore.Mvc;
using Zenith.Application.Common.Interfaces;
using Zenith.Application.Features.Exams;
using Zenith.Application.Features.Quizzes;
using Zenith.Domain.Entities;
using Zenith.Domain.Enums;
using Zenith.Domain.Interfaces;
using Zenith.Web.Models;

namespace Zenith.Web.Controllers;

/// <summary>
/// 🆕 (2026-10-08, đợt 24) NGÂN HÀNG CÂU HỎI — nơi câu hỏi được nhập, phân loại (chủ đề + mức độ nhận
/// thức) và DUYỆT trước khi được rút vào đề. Chỉ Admin (AdminControllerBase trả 404 cho người khác).
///
/// Hai đường đưa câu hỏi vào: soạn tay, hoặc NHẬP từ một bài quiz đã có (kể cả quiz AI sinh từ tài
/// liệu) — đường thứ hai là chỗ hệ thống này khác các phần mềm trộn đề thông thường: giảng viên
/// không phải gõ lại từng câu, chỉ phải duyệt. Câu nhập từ quiz vào ở trạng thái CHỜ DUYỆT: mô hình
/// sinh câu hỏi sai được, và một câu sai trong đề thi có giá khác hẳn một câu sai trong bài luyện.
/// </summary>
[Route("admin/bank")]
public class AdminBankController : ExamAdminControllerBase
{
    private const int PageSize = 30;

    public AdminBankController(ICurrentUserService currentUser, IUnitOfWork uow, ExamBankScope bankScope) : base(currentUser, uow, bankScope) { }

    [HttpGet("")]
    public async Task<IActionResult> Index([FromServices] Zenith.Application.Common.FeatureFlags tinhNang,
        Guid? courseId = null, string? topic = null, int? level = null,
        string? status = null, string? q = null, int page = 1, CancellationToken ct = default)
    {
        var nhan = await ScopeLabelAsync(courseId, ct);
        if (nhan == null) return NotFound();

        var kho = await LoadBankAsync(courseId, ct);

        IEnumerable<BankQuestion> loc = kho;
        if (!string.IsNullOrWhiteSpace(topic))
        {
            var khoaChuDe = BankRules.TopicKey(topic);
            loc = loc.Where(x => BankRules.TopicKey(x.Topic) == khoaChuDe);
        }
        if (level is >= BankRules.MinLevel and <= BankRules.MaxLevel) loc = loc.Where(x => x.Level == level.Value);
        else level = null;
        if (BankQuestionStatus.IsKnown(status)) loc = loc.Where(x => x.Status == status);
        else status = null;
        if (!string.IsNullOrWhiteSpace(q))
        {
            // Tìm không dấu, không phân biệt hoa thường — cùng phép chuẩn hoá với khoá chủ đề.
            var tu = AnswerMatcher.Normalize(q);
            if (tu.Length > 0) loc = loc.Where(x => AnswerMatcher.Normalize(x.Content).Contains(tu, StringComparison.Ordinal));
        }

        var ketQua = loc.OrderBy(x => x.Topic).ThenBy(x => x.Level).ThenByDescending(x => x.CreatedAt).ToList();
        var tongTrang = Math.Max(1, (int)Math.Ceiling(ketQua.Count / (double)PageSize));
        var trang = Math.Clamp(page, 1, tongTrang);

        // 🔧 (2026-12-13, đợt 54.1) Tài khoản Admin cũng được job sinh thử thách mỗi sáng. Tắt nhóm game ⇒ không đưa các bài đó
        // vào ô "nhập từ quiz" — chúng chiếm hết 60 chỗ mới nhất và câu bên trong chỉ là bản sao câu đã có.
        var quizCuaToi = (await Uow.Quizzes.GetByUserIdAsync(Me, ct))
            .Where(z => z.IsActive && z.TotalQuestions > 0 && !DailyChallengeRules.HiddenFromLists(tinhNang.Gamification, z.Title)).ToList();
        if (courseId is Guid maKhoa)
        {
            var quizKhoa = await Uow.Quizzes.FindAsync(z => z.CourseId == maKhoa && z.IsActive, ct);
            quizCuaToi = quizCuaToi.Concat(quizKhoa).GroupBy(z => z.Id).Select(g => g.First()).ToList();
        }

        return View("~/Views/AdminBank/Index.cshtml", new BankIndexViewModel
        {
            Scopes = await ScopesAsync(ct),
            CourseId = courseId,
            ScopeLabel = nhan,
            Questions = ketQua.Skip((trang - 1) * PageSize).Take(PageSize).Select(BankQuestionInfo.From).ToList(),
            TotalMatching = ketQua.Count,
            Page = trang,
            TotalPages = tongTrang,
            FilterTopic = string.IsNullOrWhiteSpace(topic) ? null : topic.Trim(),
            FilterLevel = level,
            FilterStatus = status,
            Search = string.IsNullOrWhiteSpace(q) ? null : q.Trim(),
            Topics = TopicsOf(kho),
            DraftCount = kho.Count(x => x.Status == BankQuestionStatus.Draft),
            ApprovedCount = kho.Count(x => x.Status == BankQuestionStatus.Approved),
            RetiredCount = kho.Count(x => x.Status == BankQuestionStatus.Retired),
            Availability = ExamBlueprint.Availability(ApprovedPool(kho)),
            ImportableQuizzes = quizCuaToi.OrderByDescending(z => z.CreatedAt).Take(60).Select(z => (z.Id, z.Title, z.TotalQuestions)).ToList()
        });
    }

    [HttpGet("new")]
    public async Task<IActionResult> New(Guid? courseId = null, CancellationToken ct = default)
    {
        var nhan = await ScopeLabelAsync(courseId, ct);
        if (nhan == null) return NotFound();
        var kho = await LoadBankAsync(courseId, ct);
        return View("~/Views/AdminBank/Edit.cshtml", new BankEditViewModel
        {
            CourseId = courseId,
            ScopeLabel = nhan,
            Options = new List<string> { "", "", "", "" },
            KnownTopics = TopicsOf(kho)
        });
    }

    [HttpGet("edit/{id:guid}")]
    public async Task<IActionResult> Edit(Guid id, CancellationToken ct)
    {
        var cau = await Uow.BankQuestions.GetByIdAsync(id, ct);
        if (cau == null || !CanEdit(cau.OwnerId, cau.CourseId)) return NotFound();

        var phuongAn = BankRules.ParseOptions(cau.OptionsJson);
        var kho = await LoadBankAsync(cau.CourseId, ct);
        return View("~/Views/AdminBank/Edit.cshtml", new BankEditViewModel
        {
            Id = cau.Id,
            CourseId = cau.CourseId,
            ScopeLabel = await ScopeLabelAsync(cau.CourseId, ct) ?? MyBankLabel,
            Type = (int)cau.Type,
            Content = cau.Content,
            Options = phuongAn,
            CorrectIndex = BankRules.CorrectIndex(phuongAn, cau.CorrectAnswer),
            CorrectAnswer = cau.CorrectAnswer,
            Topic = cau.Topic,
            Level = cau.Level,
            Explanation = cau.Explanation,
            FixedOptionOrder = cau.FixedOptionOrder,
            Status = cau.Status,
            KnownTopics = TopicsOf(kho)
        });
    }

    /// <summary>
    /// Lưu một câu (thêm mới khi id rỗng). Biểu mẫu gửi phương án thành danh sách <c>options</c> và vị
    /// trí đáp án thành <c>correctIndex</c>; ở đây đổi vị trí đó thành NGUYÊN VĂN phương án rồi mới
    /// giao cho BankRules.Validate — luật chỉ biết một cách biểu diễn đáp án.
    /// </summary>
    [HttpPost("save")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Save(Guid? id, Guid? courseId, int type, string? content, List<string>? options,
        int? correctIndex, string? tfAnswer, string? fillAnswer, string? topic, int level, string? explanation,
        bool fixedOptionOrder, bool approve, CancellationToken ct)
    {
        BankQuestion? cau = null;
        if (id is Guid ma)
        {
            cau = await Uow.BankQuestions.GetByIdAsync(ma, ct);
            if (cau == null || !CanEdit(cau.OwnerId, cau.CourseId)) return NotFound();
            courseId = cau.CourseId;   // không cho đổi phạm vi qua biểu mẫu sửa
        }

        // Câu ĐANG SỬA mà khoá học của nó đã bị xoá: vẫn cho lưu (cùng cách với trang Edit), chỉ câu MỚI mới
        // đòi phạm vi phải tồn tại.
        var nhan = await ScopeLabelAsync(courseId, ct) ?? (cau != null ? MyBankLabel : null);
        if (nhan == null) return NotFound();

        var loai = Enum.IsDefined(typeof(QuestionType), type) ? (QuestionType)type : QuestionType.MultipleChoice;

        // int? chứ không phải int: không ô tròn nào được tick thì trường này KHÔNG được gửi lên, và
        // một tham số int sẽ lặng lẽ nhận 0 — tức là "phương án đầu tiên là đáp án" mà không ai chọn.
        var viTriChon = correctIndex ?? -1;
        var phuongAnGo = (options ?? new List<string>()).Select(x => x ?? string.Empty).ToList();

        // Vị trí đáp án tính trên danh sách ĐÃ GỬI (còn nguyên ô trống). Phải lấy nguyên văn TRƯỚC khi
        // Validate bỏ các ô trống — bỏ rồi thì chỉ số lệch.
        // Đúng/Sai và điền khuyết có ô đáp án RIÊNG (tên khác nhau) — ba ô cùng tên trong một biểu mẫu
        // thì trình duyệt gửi cả ba và máy chủ lấy ô đầu, tức là đáp án của loại câu KHÁC.
        var dapAn = loai switch
        {
            QuestionType.TrueFalse   => tfAnswer,
            QuestionType.FillInBlank => fillAnswer,
            _ => viTriChon >= 0 && viTriChon < phuongAnGo.Count ? phuongAnGo[viTriChon] : string.Empty
        };

        var kiem = BankRules.Validate(new BankRules.Draft(loai, content, phuongAnGo, dapAn, topic, level, explanation, fixedOptionOrder));
        if (!kiem.IsValid)
        {
            var kho = await LoadBankAsync(courseId, ct);
            return View("~/Views/AdminBank/Edit.cshtml", new BankEditViewModel
            {
                Id = id, CourseId = courseId, ScopeLabel = nhan, Type = (int)loai,
                Content = content ?? string.Empty, Options = phuongAnGo, CorrectIndex = viTriChon,
                CorrectAnswer = dapAn ?? string.Empty, Topic = topic ?? string.Empty, Level = BankRules.ClampLevel(level),
                Explanation = explanation, FixedOptionOrder = fixedOptionOrder,
                Status = cau?.Status ?? BankQuestionStatus.Draft,
                KnownTopics = TopicsOf(kho), Errors = kiem.Errors
            });
        }

        var sach = kiem.Value!;
        if (cau == null)
        {
            cau = new BankQuestion { OwnerId = Me, CourseId = courseId };
            await Uow.BankQuestions.AddAsync(cau, ct);
        }

        cau.Type = sach.Type;
        cau.Content = sach.Content;
        cau.OptionsJson = BankRules.SerializeOptions(sach.Options);
        cau.CorrectAnswer = sach.CorrectAnswer;
        cau.Topic = sach.Topic;
        cau.Level = sach.Level;
        cau.Explanation = sach.Explanation;
        cau.FixedOptionOrder = sach.FixedOptionOrder;
        cau.UpdatedAt = DateTime.UtcNow;

        // Sửa NỘI DUNG một câu đã duyệt không tự hạ nó về "chờ duyệt": người sửa ở đây chính là người
        // có quyền duyệt. Nút "Lưu và duyệt" chỉ để khỏi bấm hai lần với câu mới.
        if (approve) cau.Status = BankQuestionStatus.Approved;

        await Uow.SaveChangesAsync(ct);
        TempData["Success"] = approve ? "Đã lưu và duyệt câu hỏi." : "Đã lưu câu hỏi.";
        return Redirect(courseId.HasValue ? "/admin/bank?courseId=" + courseId.Value : "/admin/bank");
    }

    /// <summary>Đổi trạng thái hoặc xoá NHIỀU câu một lượt (các ô đã tick ở danh sách).</summary>
    [HttpPost("bulk")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Bulk(List<Guid>? ids, string? act, string? returnUrl, CancellationToken ct)
    {
        var ve = Url.IsLocalUrl(returnUrl) && returnUrl!.StartsWith("/admin/bank", StringComparison.Ordinal) ? returnUrl : "/admin/bank";
        var maChon = (ids ?? new List<Guid>()).Distinct().Take(500).ToList();
        if (maChon.Count == 0) { TempData["Error"] = "Chưa chọn câu hỏi nào."; return Redirect(ve); }

        var dem = 0;
        foreach (var ma in maChon)
        {
            var cau = await Uow.BankQuestions.GetByIdAsync(ma, ct);
            if (cau == null || !CanEdit(cau.OwnerId, cau.CourseId)) continue;

            switch (act)
            {
                case "approve": cau.Status = BankQuestionStatus.Approved; break;
                case "retire":  cau.Status = BankQuestionStatus.Retired; break;
                case "draft":   cau.Status = BankQuestionStatus.Draft; break;
                // Xoá hẳn không làm hỏng đề đã ra: đề giữ BẢN CHỤP của câu hỏi (ExamPaperItem), và
                // cột BankQuestionId ở đó không có khoá ngoại.
                case "delete":  await Uow.BankQuestions.DeleteAsync(cau, ct); break;
                default: TempData["Error"] = "Thao tác không hợp lệ."; return Redirect(ve);
            }
            cau.UpdatedAt = DateTime.UtcNow;
            dem++;
        }

        await Uow.SaveChangesAsync(ct);
        TempData["Success"] = act switch
        {
            "approve" => $"Đã duyệt {dem} câu.",
            "retire"  => $"Đã ngừng dùng {dem} câu.",
            "draft"   => $"Đã đưa {dem} câu về chờ duyệt.",
            _         => $"Đã xoá {dem} câu."
        };
        return Redirect(ve);
    }

    /// <summary>
    /// Nhập câu hỏi từ một bài quiz vào ngân hàng. Bỏ qua câu đã nhập (theo SourceQuestionId) và câu
    /// trùng nội dung với câu đang có (theo BankRules.DuplicateKey); câu không qua được
    /// BankRules.Validate bị đếm riêng và báo lại — không âm thầm biến mất.
    /// </summary>
    [HttpPost("import")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Import(Guid quizId, Guid? courseId, CancellationToken ct)
    {
        var nhan = await ScopeLabelAsync(courseId, ct);
        if (nhan == null) return NotFound();
        var ve = courseId.HasValue ? "/admin/bank?courseId=" + courseId.Value : "/admin/bank";

        var quiz = await Uow.Quizzes.GetWithQuestionsAsync(quizId, ct);
        var duocDoc = quiz != null && (quiz.UserId == Me || (quiz.CourseId.HasValue && quiz.CourseId == courseId));
        if (quiz == null || !duocDoc) { TempData["Error"] = "Không tìm thấy bài quiz này."; return Redirect(ve); }

        var kho = await LoadBankAsync(courseId, ct);
        var daNhap = kho.Where(x => x.SourceQuestionId.HasValue).Select(x => x.SourceQuestionId!.Value).ToHashSet();
        var daCo = kho.Select(x => BankRules.DuplicateKey(x.Type, x.Content)).ToHashSet(StringComparer.Ordinal);

        int them = 0, trung = 0, hong = 0;
        foreach (var cauQuiz in quiz.Questions.OrderBy(x => x.OrderIndex))
        {
            var khoa = BankRules.DuplicateKey(cauQuiz.Type, cauQuiz.Content);
            if (daNhap.Contains(cauQuiz.Id) || !daCo.Add(khoa)) { trung++; continue; }

            var kiem = BankRules.Validate(BankRules.FromQuizQuestion(cauQuiz));
            if (!kiem.IsValid) { hong++; daCo.Remove(khoa); continue; }

            var sach = kiem.Value!;
            await Uow.BankQuestions.AddAsync(new BankQuestion
            {
                OwnerId = Me,
                CourseId = courseId,
                Type = sach.Type,
                Content = sach.Content,
                OptionsJson = BankRules.SerializeOptions(sach.Options),
                CorrectAnswer = sach.CorrectAnswer,
                Topic = sach.Topic,
                Level = sach.Level,
                Explanation = sach.Explanation,
                FixedOptionOrder = sach.FixedOptionOrder,
                Status = BankQuestionStatus.Draft,
                SourceQuestionId = cauQuiz.Id
            }, ct);
            them++;
        }

        await Uow.SaveChangesAsync(ct);

        var loiNhan = $"Đã nhập {them} câu từ “{quiz.Title}” vào trạng thái chờ duyệt.";
        if (trung > 0) loiNhan += $" Bỏ qua {trung} câu đã có.";
        if (hong > 0) loiNhan += $" {hong} câu không hợp lệ (thiếu phương án hoặc đáp án không khớp) nên không nhập.";
        TempData[them > 0 ? "Success" : "Error"] = them > 0 ? loiNhan : (trung > 0 ? "Mọi câu của bài quiz này đã có trong ngân hàng." : "Bài quiz này không có câu nào nhập được.");
        return Redirect(them > 0 ? ve + (ve.Contains('?') ? "&" : "?") + "status=" + BankQuestionStatus.Draft : ve);
    }
}
