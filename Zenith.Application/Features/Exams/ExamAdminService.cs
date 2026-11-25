using Zenith.Application.Common;
using Zenith.Application.Common.Interfaces;
using Zenith.Application.Features.Admin;
using Zenith.Domain.Entities;
using Zenith.Domain.Interfaces;

namespace Zenith.Application.Features.Exams;

// ── Dữ liệu các trang quản trị đề thi ─────────────────────────────────────────────────────────────────────────

public sealed record ExamPaperRow(ExamPaperInfo Paper, int QuestionCount, int SessionCount, string ScopeLabel);
public sealed record ExamIndexPage(List<BankScopeOption> Scopes, List<ExamPaperRow> Papers);

/// <summary>Phần đọc từ kho của trang lập ma trận (phần người dùng nhập do controller giữ).</summary>
public sealed record ExamNewFormData(List<BankScopeOption> Scopes, List<string> Topics, Dictionary<string, int> Availability, int ApprovedTotal);

public sealed record ExamSessionRow(ExamSessionAdminInfo Session, ExamSessionRules.SessionState State, int Started, int Submitted);

public sealed record ExamDetailPage(ExamPaperInfo Paper, string ScopeLabel, List<ExamItemInfo> Items, List<ExamBlueprint.Row> Blueprint,
    Dictionary<int, double> LevelShare, List<string> VersionCodes, List<ExamSessionRow> Sessions, bool IsLocked,
    List<BankScopeOption> Scopes, DateTime NowLocal);

public sealed record ExamPrintPage(Guid PaperId, List<ExamPrintModel.PrintPaper> Papers, List<ExamPrintModel.KeyRow> Key);

public sealed record ExamSubmissionRow(ExamSubmissionInfo Submission, string FullName, string Email, string Code);

public sealed record ExamMonitorPage(ExamSessionAdminInfo Session, ExamPaperInfo Paper, ExamSessionRules.SessionState State,
    string? CourseTitle, int QuestionCount, List<ExamSubmissionRow> Rows);

public sealed record ExamSessionStateDto(string State, int Started, int Submitted);

public sealed record ExamAnalysisPage(ExamSessionAdminInfo Session, ExamPaperInfo Paper, ItemAnalysis.Report Report,
    List<ExamItemInfo> Items, HashSet<Guid> RetiredBankIds);

public sealed record FileDownload(byte[] Bytes, string ContentType, string FileName);

/// <summary>Đầu vào tạo đề — controller đọc biểu mẫu (ô c_{hàng}_{mức}, điểm theo văn hoá bất biến) rồi gửi sang.</summary>
public sealed record ExamCreateInput(Guid? CourseId, string? Title, string? Subject, int DurationMinutes, int VersionCount,
    bool ShuffleQuestions, bool ShuffleOptions, List<ExamBlueprint.Row> Rows);

public sealed record ExamSettingsInput(string? Title, string? Subject, int DurationMinutes, int VersionCount, bool ShuffleQuestions, bool ShuffleOptions);

public sealed record ExamSessionInput(string? Title, DateTime? OpensAtLocal, DateTime? ClosesAtLocal, int DurationMinutes,
    Guid? CourseId, bool ShowResultImmediately);

/// <summary>
/// 🆕 (2026-11-23, đợt 43) ĐỀ THI và CA THI phía giảng viên — toàn bộ nghiệp vụ trước đây nằm trong AdminExamController
/// (37 KB). Controller nay chỉ đọc biểu mẫu, gọi các hàm dưới đây rồi chọn view / chuyển hướng / thông báo.
///
/// Vòng đời (đợt 24): ma trận đề → RÚT câu từ ngân hàng thành đề gốc (bản chụp) → trộn mã đề, in / xuất Word →
/// mở ca thi → theo dõi → kết quả và phân tích câu hỏi.
///
/// ━━ KHOÁ ĐỀ ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
/// Từ lúc có NGƯỜI ĐẦU TIÊN bắt đầu làm bài, đề bị khoá: không đổi câu, không đổi cách trộn, không giảm số mã đề.
/// Mã đề được tính lại từ hạt giống mỗi lần chấm (ExamShuffler), nên đổi một trong ba thứ đó sau khi đã có bài làm
/// là đổi luôn "câu 7 mã 103 là câu nào" của những bài đã nộp. TĂNG số mã đề thì vẫn được (luật ③ của ExamShuffler).
///
/// Quy ước kết quả: Result.NotFound = không có / không được xem (controller trả 404, không xác nhận đề tồn tại);
/// Result.Failure(…, 400) = thao tác bị từ chối kèm lời giải thích cho người dùng.
/// </summary>
public class ExamAdminService
{
    private readonly IUnitOfWork _uow;
    private readonly ExamBankScope _scope;
    private readonly IExamDocumentWriter _docx;

    public ExamAdminService(IUnitOfWork uow, ExamBankScope scope, IExamDocumentWriter docx)
    {
        _uow = uow; _scope = scope; _docx = docx;
    }

    // ── ĐỀ THI ───────────────────────────────────────────────────────────────────────────────────────────────

    public async Task<ExamIndexPage> GetIndexAsync(Guid me, CancellationToken ct)
    {
        var de = (await _uow.ExamPapers.FindAsync(p => p.CourseId != null || p.OwnerId == me, ct)).OrderByDescending(p => p.CreatedAt).ToList();
        var maDe = de.Select(p => p.Id).ToList();
        var cau = maDe.Count == 0 ? new List<ExamPaperItem>() : (await _uow.ExamPaperItems.FindAsync(i => maDe.Contains(i.ExamPaperId), ct)).ToList();
        var ca = maDe.Count == 0 ? new List<ExamSession>() : (await _uow.ExamSessions.FindAsync(s => maDe.Contains(s.ExamPaperId), ct)).ToList();
        var phamVi = await _scope.ScopesAsync(ct);
        return new ExamIndexPage(phamVi, de.Select(p => new ExamPaperRow(ExamPaperInfo.From(p),
            cau.Count(i => i.ExamPaperId == p.Id), ca.Count(s => s.ExamPaperId == p.Id),
            phamVi.FirstOrDefault(x => x.CourseId == p.CourseId)?.Label ?? "(khoá đã xoá)")).ToList());
    }

    public async Task<ExamNewFormData> GetNewFormDataAsync(Guid me, Guid? courseId, CancellationToken ct)
    {
        var kho = await _scope.LoadBankAsync(me, courseId, ct);
        var daDuyet = kho.Where(q => q.Status == BankQuestionStatus.Approved).ToList();
        return new ExamNewFormData(await _scope.ScopesAsync(ct), ExamBankScope.TopicsOf(daDuyet),
            ExamBlueprint.Availability(ExamBankScope.ApprovedPool(kho)), daDuyet.Count);
    }

    /// <summary>
    /// Tạo đề: rút câu theo ma trận rồi CHỤP lại vào đề gốc. Kho thiếu ở BẤT KỲ ô nào thì KHÔNG tạo đề — một đề thiếu
    /// câu so với ma trận mà vẫn được lưu sẽ được in ra trước khi ai đó đếm lại. Thất bại trả Failure(lời giải thích)
    /// để controller dựng lại trang với đúng những gì đã nhập.
    /// </summary>
    /// <returns>Id đề + thông báo thành công.</returns>
    public async Task<Result<(Guid PaperId, string Message)>> CreateAsync(Guid me, ExamCreateInput input, CancellationToken ct)
    {
        var maTran = ExamBlueprint.Normalize(input.Rows);
        var loi = ExamBlueprint.Validate(maTran, input.DurationMinutes);
        var ten = (input.Title ?? string.Empty).Trim();
        if (ten.Length < 3) loi.Add("Tên đề cần ít nhất 3 ký tự.");
        if (ten.Length > 200) loi.Add("Tên đề dài tối đa 200 ký tự.");
        if (loi.Count > 0) return Result<(Guid, string)>.Failure(string.Join(" ", loi), 400);

        var kho = await _scope.LoadBankAsync(me, input.CourseId, ct);
        var hatGiong = ExamShuffler.NewSeed();
        var rut = ExamBlueprint.Draw(maTran, ExamBankScope.ApprovedPool(kho), hatGiong);
        if (!rut.IsComplete)
            return Result<(Guid, string)>.Failure("Ngân hàng không đủ câu đã duyệt cho ma trận này: "
                + string.Join("; ", rut.Shortages.Select(t => $"“{t.Topic}” mức {BankRules.LevelLabel(t.Level)} cần {t.Wanted}, chỉ có {t.Available}"))
                + ". Giảm số câu ở các ô đó hoặc duyệt thêm câu hỏi.", 400);

        var de = new ExamPaper
        {
            OwnerId = me,
            CourseId = input.CourseId,
            Title = ten,
            Subject = CatMon(input.Subject),
            DurationMinutes = input.DurationMinutes,
            BlueprintJson = ExamBlueprint.Serialize(maTran),
            Seed = hatGiong,
            VersionCount = ExamShuffler.ClampVersions(input.VersionCount),
            ShuffleQuestions = input.ShuffleQuestions,
            ShuffleOptions = input.ShuffleOptions
        };
        await _uow.ExamPapers.AddAsync(de, ct);
        var theoMa = kho.ToDictionary(q => q.Id);
        var thuTu = 0;
        foreach (var p in rut.Picked)
            await _uow.ExamPaperItems.AddAsync(ExamPaperMap.Snapshot(theoMa[p.Id], de.Id, thuTu++, p.Points), ct);
        await _uow.ActivityLogs.LogAsync(me, $"ExamCreate:{de.Id}:{rut.Picked.Count}", null, ct);
        await _uow.SaveChangesAsync(ct);
        return Result<(Guid, string)>.Success((de.Id, $"Đã rút {rut.Picked.Count} câu theo ma trận và tạo {de.VersionCount} mã đề."));
    }

    public async Task<Result<ExamDetailPage>> GetDetailAsync(Guid me, Guid id, CancellationToken ct)
    {
        var de = await NapDeAsync(me, id, ct);
        if (de == null) return Result<ExamDetailPage>.NotFound();
        var (paper, items) = de.Value;
        var ca = (await _uow.ExamSessions.FindAsync(s => s.ExamPaperId == id, ct)).OrderByDescending(s => s.OpensAt).ToList();
        var maCa = ca.Select(s => s.Id).ToList();
        var bai = maCa.Count == 0 ? new List<ExamSubmission>() : (await _uow.ExamSubmissions.FindAsync(b => maCa.Contains(b.ExamSessionId), ct)).ToList();
        var bayGio = DateTime.UtcNow;
        var maTran = ExamBlueprint.Parse(paper.BlueprintJson);
        return Result<ExamDetailPage>.Success(new ExamDetailPage(
            ExamPaperInfo.From(paper),
            await _scope.ScopeLabelAsync(paper.CourseId, ct) ?? "(khoá đã xoá)",
            items.Select(ExamItemInfo.From).ToList(),
            maTran,
            ExamBlueprint.LevelShare(maTran),
            Enumerable.Range(0, ExamShuffler.ClampVersions(paper.VersionCount)).Select(ExamShuffler.CodeOf).ToList(),
            ca.Select(s => new ExamSessionRow(ExamSessionAdminInfo.From(s), ExamSessionRules.StateOf(s.OpensAt, s.ClosesAt, s.IsCancelled, bayGio),
                bai.Count(b => b.ExamSessionId == s.Id), bai.Count(b => b.ExamSessionId == s.Id && b.SubmittedAt != null))).ToList(),
            bai.Count > 0,
            await _scope.ScopesAsync(ct),
            VietnamTime.FromUtc(bayGio)));
    }

    /// <summary>Sửa thông tin và cách trộn. Đề đã khoá thì chỉ nhận tên, môn và việc TĂNG số mã đề.</summary>
    /// <returns>Thông báo thành công cho người dùng.</returns>
    public async Task<Result<string>> UpdateSettingsAsync(Guid me, Guid id, ExamSettingsInput input, CancellationToken ct)
    {
        var paper = await _uow.ExamPapers.GetByIdAsync(id, ct);
        if (paper == null || !ExamBankScope.CanEdit(me, paper.OwnerId, paper.CourseId)) return Result<string>.NotFound();
        var ten = (input.Title ?? string.Empty).Trim();
        if (ten.Length < 3 || ten.Length > 200) return Result<string>.Failure("Tên đề phải từ 3 đến 200 ký tự.", 400);

        var daKhoa = await DaCoBaiLamAsync(id, ct);
        var soMa = ExamShuffler.ClampVersions(input.VersionCount);
        paper.Title = ten;
        paper.Subject = CatMon(input.Subject);
        string thongBao;
        if (daKhoa)
        {
            paper.VersionCount = Math.Max(paper.VersionCount, soMa);
            thongBao = "Đã lưu. Đề đã có người làm bài nên chỉ đổi được tên, môn và tăng số mã đề.";
        }
        else
        {
            if (input.DurationMinutes >= ExamBlueprint.MinDurationMinutes && input.DurationMinutes <= ExamBlueprint.MaxDurationMinutes)
                paper.DurationMinutes = input.DurationMinutes;
            paper.VersionCount = soMa;
            paper.ShuffleQuestions = input.ShuffleQuestions;
            paper.ShuffleOptions = input.ShuffleOptions;
            thongBao = "Đã lưu cài đặt đề.";
        }
        paper.UpdatedAt = DateTime.UtcNow;
        await _uow.SaveChangesAsync(ct);
        return Result<string>.Success(thongBao);
    }

    /// <summary>
    /// Đổi MỘT câu trong đề bằng một câu khác cùng ô (chủ đề + mức) chưa có trong đề — dùng khi đọc lại đề thấy một câu
    /// không ưng. Chỉ khi đề chưa khoá.
    /// </summary>
    /// <returns>OrderIndex của câu vừa đổi (để controller cuộn về đúng chỗ).</returns>
    public async Task<Result<int>> SwapAsync(Guid me, Guid id, Guid itemId, CancellationToken ct)
    {
        var de = await NapDeAsync(me, id, ct);
        if (de == null) return Result<int>.NotFound();
        var (paper, items) = de.Value;
        if (!ExamBankScope.CanEdit(me, paper.OwnerId, paper.CourseId)) return Result<int>.NotFound();
        var cu = items.FirstOrDefault(i => i.Id == itemId);
        if (cu == null) return Result<int>.NotFound();
        if (await DaCoBaiLamAsync(id, ct)) return Result<int>.Failure("Đề đã có người làm bài nên không đổi câu được nữa.", 400);

        var kho = await _scope.LoadBankAsync(me, paper.CourseId, ct);
        var dangDung = items.Where(i => i.BankQuestionId.HasValue).Select(i => i.BankQuestionId!.Value).ToHashSet();
        var mot = new List<ExamBlueprint.Row> { new(cu.Topic, cu.Level, 1, cu.Points) };
        // Hạt giống con lấy theo số lần đề đã được sửa (UpdatedAt) để bấm "đổi" lần hai ra câu khác.
        var rut = ExamBlueprint.Draw(mot, ExamBankScope.ApprovedPool(kho), paper.Seed ^ paper.UpdatedAt.Ticks, dangDung);
        if (rut.Picked.Count == 0)
            return Result<int>.Failure($"Ngân hàng không còn câu đã duyệt nào khác ở “{cu.Topic}” mức {BankRules.LevelLabel(cu.Level)}.", 400);

        var moi = kho.First(q => q.Id == rut.Picked[0].Id);
        var theoDoi = await _uow.ExamPaperItems.GetByIdAsync(cu.Id, ct);
        if (theoDoi == null) return Result<int>.NotFound();
        // Ghi đè lên CHÍNH dòng cũ (giữ Id và OrderIndex) thay vì xoá–thêm: vị trí của câu trong đề gốc không đổi nên
        // thứ tự các câu khác trong mọi mã đề cũng không đổi.
        theoDoi.BankQuestionId = moi.Id;
        theoDoi.Topic = moi.Topic;
        theoDoi.Level = moi.Level;
        theoDoi.Type = moi.Type;
        theoDoi.Content = moi.Content;
        theoDoi.OptionsJson = moi.OptionsJson;
        theoDoi.CorrectAnswer = moi.CorrectAnswer;
        theoDoi.Explanation = moi.Explanation;
        theoDoi.FixedOptionOrder = moi.FixedOptionOrder;
        theoDoi.UpdatedAt = DateTime.UtcNow;
        var theoDoiDe = await _uow.ExamPapers.GetByIdAsync(id, ct);
        if (theoDoiDe != null) theoDoiDe.UpdatedAt = DateTime.UtcNow;
        await _uow.SaveChangesAsync(ct);
        return Result<int>.Success(cu.OrderIndex);
    }

    public async Task<Result<bool>> DeleteAsync(Guid me, Guid id, CancellationToken ct)
    {
        var paper = await _uow.ExamPapers.GetByIdAsync(id, ct);
        if (paper == null || !ExamBankScope.CanEdit(me, paper.OwnerId, paper.CourseId)) return Result<bool>.NotFound();
        // Khoá ngoại ExamSessions → ExamPapers CHẶN xoá; kiểm trước để báo bằng lời thay vì để SQL Server ném lỗi ràng buộc.
        if (await _uow.ExamSessions.AnyAsync(s => s.ExamPaperId == id, ct))
            return Result<bool>.Failure("Đề này đã có ca thi nên không xoá được (bài làm và kết quả phân tích đang dựa vào nó).", 400);
        await _uow.ExamPapers.DeleteAsync(paper, ct);
        await _uow.SaveChangesAsync(ct);
        return Result<bool>.Success(true);
    }

    // ── IN VÀ XUẤT ─────────────────────────────────────────────────────────────────────────────────────────────

    /// <summary>Trang in: <paramref name="version"/> = số thứ tự mã đề, null hoặc ngoài khoảng = mọi mã.</summary>
    public async Task<Result<ExamPrintPage>> GetPrintAsync(Guid me, Guid id, int? version, CancellationToken ct)
    {
        var de = await NapDeAsync(me, id, ct);
        if (de == null) return Result<ExamPrintPage>.NotFound();
        var tatCa = DungMaDe(de.Value.Paper, de.Value.Items);
        var chon = version is int so && so >= 0 && so < tatCa.Count ? new List<ExamPrintModel.PrintPaper> { tatCa[so] } : tatCa;
        return Result<ExamPrintPage>.Success(new ExamPrintPage(id, chon, ExamPrintModel.KeyTable(chon)));
    }

    public async Task<Result<FileDownload>> GetDocxAsync(Guid me, Guid id, bool withKey, CancellationToken ct)
    {
        var de = await NapDeAsync(me, id, ct);
        if (de == null) return Result<FileDownload>.NotFound();
        var (paper, items) = de.Value;
        if (items.Count == 0) return Result<FileDownload>.NotFound();
        var tep = _docx.WritePapers(DungMaDe(paper, items), withKey);
        var ten = "de-thi-" + VietnamTime.FromUtc(paper.CreatedAt).ToString("yyyyMMdd") + "-" + paper.Id.ToString("N")[..6] + ".docx";
        return Result<FileDownload>.Success(new FileDownload(tep, "application/vnd.openxmlformats-officedocument.wordprocessingml.document", ten));
    }

    // ── CA THI ─────────────────────────────────────────────────────────────────────────────────────────────────

    /// <summary>Mở một ca thi trên đề. Giờ mở / đóng nhập theo GIỜ VIỆT NAM (ô datetime-local), lưu UTC.</summary>
    /// <returns>Id ca + mã vào thi.</returns>
    public async Task<Result<(Guid SessionId, string AccessCode)>> CreateSessionAsync(Guid me, Guid id, ExamSessionInput input, CancellationToken ct)
    {
        var de = await NapDeAsync(me, id, ct);
        if (de == null) return Result<(Guid, string)>.NotFound();
        var (paper, items) = de.Value;
        if (!ExamBankScope.CanEdit(me, paper.OwnerId, paper.CourseId)) return Result<(Guid, string)>.NotFound();
        if (items.Count == 0) return Result<(Guid, string)>.Failure("Đề chưa có câu hỏi nào.", 400);
        if (input.OpensAtLocal == null || input.ClosesAtLocal == null) return Result<(Guid, string)>.Failure("Cần nhập cả giờ mở và giờ đóng.", 400);

        var mo = VietnamTime.ToUtc(input.OpensAtLocal.Value);
        var dong = VietnamTime.ToUtc(input.ClosesAtLocal.Value);
        var loi = ExamSessionRules.Validate(input.Title, mo, dong, input.DurationMinutes);
        if (dong <= DateTime.UtcNow) loi.Add("Giờ đóng đã qua.");
        if (input.CourseId is Guid maKhoa && await _uow.Courses.GetByIdAsync(maKhoa, ct) == null) loi.Add("Khoá học không tồn tại.");
        if (loi.Count > 0) return Result<(Guid, string)>.Failure(string.Join(" ", loi), 400);

        // Mã vào thi: sinh ngẫu nhiên THẬT và thử lại nếu trùng một ca CÒN HIỆU LỰC. Hạt giống lấy từ bộ sinh số MẬT MÃ:
        // mã vào thi là thứ duy nhất chắn giữa một đường dẫn và đề thi, không được suy ra được từ Random.Shared.
        var maDangDung = (await _uow.ExamSessions.FindAsync(s => !s.IsCancelled && s.ClosesAt > DateTime.UtcNow, ct))
            .Select(s => s.AccessCode).ToHashSet(StringComparer.Ordinal);
        var boSinh = new SeededRandom(BitConverter.ToUInt64(System.Security.Cryptography.RandomNumberGenerator.GetBytes(8)));
        var ma = ExamSessionRules.GenerateCode(boSinh);
        for (var lan = 0; lan < 20 && maDangDung.Contains(ma); lan++) ma = ExamSessionRules.GenerateCode(boSinh);

        var ca = new ExamSession
        {
            ExamPaperId = id,
            CourseId = input.CourseId,
            Title = input.Title!.Trim(),
            AccessCode = ma,
            OpensAt = mo,
            ClosesAt = dong,
            DurationMinutes = input.DurationMinutes,
            ShowResultImmediately = input.ShowResultImmediately,
            CreatedByUserId = me
        };
        await _uow.ExamSessions.AddAsync(ca, ct);
        await _uow.ActivityLogs.LogAsync(me, $"ExamSessionCreate:{ca.Id}", null, ct);
        await _uow.SaveChangesAsync(ct);
        return Result<(Guid, string)>.Success((ca.Id, ma));
    }

    public async Task<Result<ExamMonitorPage>> GetMonitorAsync(Guid me, Guid sid, CancellationToken ct)
    {
        var nap = await NapCaAsync(me, sid, ct);
        if (nap == null) return Result<ExamMonitorPage>.NotFound();
        var (ca, paper, items) = nap.Value;
        var bai = await ChotBaiQuaHanAsync(ca, items, ct);
        var nguoi = await NguoiLamAsync(bai, ct);
        var khoa = ca.CourseId is Guid mk ? await _uow.Courses.GetByIdAsync(mk, ct) : null;
        return Result<ExamMonitorPage>.Success(new ExamMonitorPage(
            ExamSessionAdminInfo.From(ca), ExamPaperInfo.From(paper),
            ExamSessionRules.StateOf(ca.OpensAt, ca.ClosesAt, ca.IsCancelled, DateTime.UtcNow),
            khoa?.Title, items.Count,
            bai.OrderBy(b => b.StartedAt).Select(b => new ExamSubmissionRow(ExamSubmissionInfo.From(b),
                nguoi.TryGetValue(b.UserId, out var u) ? u.FullName : "(tài khoản đã xoá)",
                nguoi.TryGetValue(b.UserId, out var u2) ? u2.Email : "",
                ExamShuffler.CodeOf(b.VersionNo))).ToList()));
    }

    /// <summary>Trạng thái gọn cho màn theo dõi hỏi lại mỗi vài giây — xem initSessionMonitor trong exam.js.</summary>
    public async Task<Result<ExamSessionStateDto>> GetStateAsync(Guid me, Guid sid, CancellationToken ct)
    {
        var ca = await _uow.ExamSessions.GetByIdAsync(sid, ct);
        if (ca == null) return Result<ExamSessionStateDto>.NotFound();
        // Cùng phép kiểm phạm vi với mọi thao tác khác của ca thi (đề riêng của người khác thì 404).
        var de = await _uow.ExamPapers.GetByIdAsync(ca.ExamPaperId, ct);
        if (de == null || !(de.CourseId.HasValue || de.OwnerId == me)) return Result<ExamSessionStateDto>.NotFound();
        var bai = await _uow.ExamSubmissions.FindAsync(b => b.ExamSessionId == sid, ct);
        var trangThai = ExamSessionRules.StateOf(ca.OpensAt, ca.ClosesAt, ca.IsCancelled, DateTime.UtcNow);
        return Result<ExamSessionStateDto>.Success(new ExamSessionStateDto(trangThai.ToString(), bai.Count, bai.Count(b => b.SubmittedAt != null)));
    }

    /// <summary>Đóng ngay · huỷ · gia hạn thêm N phút. Một hàm cho ba nút vì cả ba chỉ sửa hai cột của ca thi.</summary>
    /// <returns>Thông báo thành công cho người dùng.</returns>
    public async Task<Result<string>> ControlAsync(Guid me, Guid sid, string? act, int minutes, CancellationToken ct)
    {
        var ca = await _uow.ExamSessions.GetByIdAsync(sid, ct);
        if (ca == null) return Result<string>.NotFound();
        var paper = await _uow.ExamPapers.GetByIdAsync(ca.ExamPaperId, ct);
        if (paper == null || !ExamBankScope.CanEdit(me, paper.OwnerId, paper.CourseId)) return Result<string>.NotFound();

        var bayGio = DateTime.UtcNow;
        string thongBao;
        switch (act)
        {
            case "close":
                if (ca.ClosesAt > bayGio) ca.ClosesAt = bayGio;
                // Ca chưa mở mà bị đóng: kéo luôn giờ mở về hiện tại để không thành "đóng trước khi mở".
                if (ca.OpensAt > bayGio) ca.OpensAt = bayGio;
                thongBao = "Đã đóng ca thi. Các bài đang làm dở được chốt từ bản lưu tự động.";
                break;

            case "cancel":
                ca.IsCancelled = true;
                thongBao = "Đã huỷ ca thi. Bài đang làm dở bị chốt lại; người thi không xem được đáp án của ca đã huỷ.";
                break;

            case "extend":
            {
                // (đợt 24 — soát lỗi) Bản đầu gia hạn được cả ca ĐÃ HUỶ (và lặng lẽ bỏ cờ huỷ) lẫn ca đã đóng mà người nộp
                // rồi đã xem đáp án — tức là mở lại một đề kèm đáp án. Xem ExamSessionRules.CanExtend.
                var trangThai = ExamSessionRules.StateOf(ca.OpensAt, ca.ClosesAt, ca.IsCancelled, bayGio);
                var daCoNguoiNop = await _uow.ExamSubmissions.AnyAsync(b => b.ExamSessionId == sid && b.SubmittedAt != null, ct);
                if (!ExamSessionRules.CanExtend(trangThai, ca.ShowResultImmediately, daCoNguoiNop))
                    return Result<string>.Failure(trangThai == ExamSessionRules.SessionState.Cancelled
                        ? "Ca thi đã huỷ thì không gia hạn được. Hãy mở một ca mới từ trang đề."
                        : "Ca thi đã đóng và đã có người nộp bài — họ xem được đáp án rồi, nên không mở lại được. Hãy mở một ca mới (nên dùng đề khác).", 400);
                var them = Math.Clamp(minutes, 1, 120);
                // Gia hạn một ca ĐÃ đóng tính từ BÂY GIỜ, không từ giờ đóng cũ — nếu không, "thêm 10 phút" cho một ca
                // đóng từ 20 phút trước vẫn là một ca đã đóng.
                var dongMoi = (ca.ClosesAt > bayGio ? ca.ClosesAt : bayGio).AddMinutes(them);
                if ((dongMoi - ca.OpensAt).TotalHours > ExamSessionRules.MaxWindowHours)
                    return Result<string>.Failure($"Một ca thi kéo dài tối đa {ExamSessionRules.MaxWindowHours / 24} ngày.", 400);
                ca.ClosesAt = dongMoi;
                thongBao = $"Đã gia hạn thêm {them} phút. Người đang làm chỉ được hưởng nếu còn trong thời lượng làm bài của riêng họ.";
                break;
            }

            default:
                return Result<string>.Failure("Thao tác không hợp lệ.", 400);
        }
        ca.UpdatedAt = bayGio;
        await _uow.SaveChangesAsync(ct);
        return Result<string>.Success(thongBao);
    }

    public async Task<Result<FileDownload>> GetCsvAsync(Guid me, Guid sid, CancellationToken ct)
    {
        var nap = await NapCaAsync(me, sid, ct);
        if (nap == null) return Result<FileDownload>.NotFound();
        var (ca, _, items) = nap.Value;
        var bai = await ChotBaiQuaHanAsync(ca, items, ct);
        var nguoi = await NguoiLamAsync(bai, ct);
        var csv = CsvBuilder.Build(
            new[] { "Họ tên", "Email", "Mã đề", "Bắt đầu", "Nộp lúc", "Số câu đúng", "Tổng số câu", "Điểm (thang 10)", "Ghi chú" },
            bai.OrderBy(b => nguoi.TryGetValue(b.UserId, out var u) ? u.FullName : "").Select(b => (IEnumerable<string?>)new[]
            {
                nguoi.TryGetValue(b.UserId, out var u1) ? u1.FullName : "(tài khoản đã xoá)",
                nguoi.TryGetValue(b.UserId, out var u2) ? u2.Email : "",
                ExamShuffler.CodeOf(b.VersionNo),
                VietnamTime.FromUtc(b.StartedAt).ToString("dd/MM/yyyy HH:mm:ss"),
                b.SubmittedAt is DateTime nop ? VietnamTime.FromUtc(nop).ToString("dd/MM/yyyy HH:mm:ss") : "đang làm",
                b.SubmittedAt != null ? b.CorrectCount.ToString() : "",
                b.TotalCount.ToString(),
                b.SubmittedAt != null ? b.Score.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture) : "",
                b.AutoSubmitted ? "Máy chủ tự chốt (hết giờ)" : ""
            }));
        return Result<FileDownload>.Success(new FileDownload(CsvBuilder.ToFileBytes(csv), "text/csv; charset=utf-8",
            $"ket-qua-ca-thi-{VietnamTime.FromUtc(ca.OpensAt):yyyyMMdd-HHmm}.csv"));
    }

    public async Task<Result<ExamAnalysisPage>> GetAnalysisAsync(Guid me, Guid sid, CancellationToken ct)
    {
        var nap = await NapCaAsync(me, sid, ct);
        if (nap == null) return Result<ExamAnalysisPage>.NotFound();
        var (ca, paper, items) = nap.Value;
        var bai = (await ChotBaiQuaHanAsync(ca, items, ct)).Where(b => b.SubmittedAt != null).ToList();
        // Chấm LẠI từ AnswersJson thay vì đọc cột Score: phân tích cần câu trả lời từng câu, và chấm lại bằng đúng hàm
        // đã chấm lúc nộp thì hai con số không thể lệch nhau.
        var khoaCham = ExamPaperMap.GradingKey(items);
        var phieu = bai.Select(b => ExamPaperMap.ToSheet(ExamGrading.Grade(khoaCham, ExamGrading.ParseAnswers(b.AnswersJson)))).ToList();
        var baoCao = ItemAnalysis.Analyze(ExamPaperMap.AnalysisKey(items), phieu);
        var maNganHang = items.Where(i => i.BankQuestionId.HasValue).Select(i => i.BankQuestionId!.Value).Distinct().ToList();
        var daNgung = maNganHang.Count == 0
            ? new HashSet<Guid>()
            : (await _uow.BankQuestions.FindAsync(q => maNganHang.Contains(q.Id) && q.Status == BankQuestionStatus.Retired, ct)).Select(q => q.Id).ToHashSet();
        return Result<ExamAnalysisPage>.Success(new ExamAnalysisPage(ExamSessionAdminInfo.From(ca), ExamPaperInfo.From(paper), baoCao,
            items.Select(ExamItemInfo.From).ToList(), daNgung));
    }

    /// <summary>Từ trang phân tích: ngừng dùng câu ngân hàng đứng sau một câu của đề (câu bị gắn cờ "có vấn đề").</summary>
    public async Task<Result<string>> RetireAsync(Guid me, Guid sid, Guid itemId, CancellationToken ct)
    {
        var item = await _uow.ExamPaperItems.GetByIdAsync(itemId, ct);
        var ca = await _uow.ExamSessions.GetByIdAsync(sid, ct);
        if (item == null || ca == null || item.ExamPaperId != ca.ExamPaperId || item.BankQuestionId is not Guid maCau) return Result<string>.NotFound();
        var cau = await _uow.BankQuestions.GetByIdAsync(maCau, ct);
        if (cau == null) return Result<string>.Failure("Câu hỏi gốc không còn trong ngân hàng.", 400);
        if (!ExamBankScope.CanEdit(me, cau.OwnerId, cau.CourseId)) return Result<string>.NotFound();
        cau.Status = BankQuestionStatus.Retired;
        cau.UpdatedAt = DateTime.UtcNow;
        await _uow.SaveChangesAsync(ct);
        return Result<string>.Success("Đã ngừng dùng câu hỏi này trong ngân hàng — nó sẽ không được rút vào đề mới. Đề và kết quả hiện tại không đổi.");
    }

    // ── phần dùng chung ───────────────────────────────────────────────────────────────────────────────────────

    private static string? CatMon(string? mon) => string.IsNullOrWhiteSpace(mon) ? null : mon.Trim()[..Math.Min(mon.Trim().Length, 200)];

    /// <summary>Đề + các câu theo thứ tự, nếu người này được xem (đề của khoá học, hoặc đề riêng của chính mình).</summary>
    private async Task<(ExamPaper Paper, List<ExamPaperItem> Items)?> NapDeAsync(Guid me, Guid id, CancellationToken ct)
    {
        var paper = await _uow.ExamPapers.GetByIdAsync(id, ct);
        if (paper == null || !(paper.CourseId.HasValue || paper.OwnerId == me)) return null;
        var items = ExamPaperMap.Ordered(await _uow.ExamPaperItems.FindAsync(i => i.ExamPaperId == id, ct));
        return (paper, items);
    }

    private async Task<(ExamSession Session, ExamPaper Paper, List<ExamPaperItem> Items)?> NapCaAsync(Guid me, Guid sid, CancellationToken ct)
    {
        var ca = await _uow.ExamSessions.GetByIdAsync(sid, ct);
        if (ca == null) return null;
        var de = await NapDeAsync(me, ca.ExamPaperId, ct);
        if (de == null) return null;
        return (ca, de.Value.Paper, de.Value.Items);
    }

    /// <summary>Đề đã KHOÁ chưa — tức đã có ai bắt đầu làm bài ở bất kỳ ca nào của đề (xem phần KHOÁ ĐỀ ở đầu lớp).</summary>
    private async Task<bool> DaCoBaiLamAsync(Guid paperId, CancellationToken ct)
    {
        var maCa = (await _uow.ExamSessions.FindAsync(s => s.ExamPaperId == paperId, ct)).Select(s => s.Id).ToList();
        return maCa.Count > 0 && await _uow.ExamSubmissions.AnyAsync(b => maCa.Contains(b.ExamSessionId), ct);
    }

    private async Task<Dictionary<Guid, User>> NguoiLamAsync(List<ExamSubmission> bai, CancellationToken ct)
    {
        var maNguoi = bai.Select(b => b.UserId).Distinct().ToList();
        return maNguoi.Count == 0 ? new Dictionary<Guid, User>() : (await _uow.Users.FindAsync(u => maNguoi.Contains(u.Id), ct)).ToDictionary(u => u.Id);
    }

    private static List<ExamPrintModel.PrintPaper> DungMaDe(ExamPaper paper, List<ExamPaperItem> items)
        => ExamPaperMap.Versions(paper, items).Select(v => ExamPrintModel.Build(paper, items, v)).ToList();

    /// <summary>
    /// Nạp mọi bài làm của ca và CHỐT những bài đã quá hạn mà chưa nộp (ExamSessionRules.NeedsFinalize): chấm từ bản lưu
    /// tự động, đánh dấu AutoSubmitted. Gọi ở mọi màn đọc kết quả, để điểm và phân tích không bao giờ thiếu người "đang
    /// làm" mãi mãi vì họ đóng trình duyệt.
    /// </summary>
    private async Task<List<ExamSubmission>> ChotBaiQuaHanAsync(ExamSession ca, List<ExamPaperItem> items, CancellationToken ct)
    {
        var bai = (await _uow.ExamSubmissions.FindAsync(b => b.ExamSessionId == ca.Id, ct)).ToList();
        var bayGio = DateTime.UtcNow;
        var khoaCham = ExamPaperMap.GradingKey(items);
        var coDoi = false;
        for (var i = 0; i < bai.Count; i++)
        {
            var b = bai[i];
            if (b.SubmittedAt != null) continue;
            var han = ExamSessionRules.DeadlineOf(b.StartedAt, ca.DurationMinutes, ca.ClosesAt);
            // Ca bị huỷ thì chốt ngay mọi bài đang dở, không chờ tới hạn của từng người.
            if (!ca.IsCancelled && !ExamSessionRules.NeedsFinalize(b.SubmittedAt, han, bayGio)) continue;

            var theoDoi = await _uow.ExamSubmissions.GetByIdAsync(b.Id, ct);
            if (theoDoi == null) continue;
            bai[i] = theoDoi;   // dù chốt ở đây hay đã được chốt ở nơi khác, danh sách trả về phải mang bản mới
            if (theoDoi.SubmittedAt != null) continue;
            var kq = ExamGrading.Grade(khoaCham, ExamGrading.ParseAnswers(theoDoi.AnswersJson));
            theoDoi.Score = kq.Score;
            theoDoi.CorrectCount = kq.Correct;
            theoDoi.TotalCount = kq.Total;
            theoDoi.SubmittedAt = bayGio < han ? bayGio : han;   // ghi HẠN NỘP (hoặc lúc huỷ), không ghi "lúc có người mở trang này"
            theoDoi.AutoSubmitted = true;
            theoDoi.UpdatedAt = bayGio;
            coDoi = true;
        }
        // Một bài vừa được chính người thi nộp trong lúc vòng lặp trên chạy ⇒ dấu phiên bản dòng lệch, lượt ghi này bị
        // từ chối. Không sao: bỏ thay đổi của mình, đọc lại — bài kia đã chốt đúng; những bài còn lại sẽ được chốt ở lần
        // mở trang kế tiếp.
        if (coDoi && !await _uow.TrySaveChangesAsync(ct))
        {
            _uow.ClearTracking();
            bai = (await _uow.ExamSubmissions.FindAsync(x => x.ExamSessionId == ca.Id, ct)).ToList();
        }
        return bai;
    }
}
