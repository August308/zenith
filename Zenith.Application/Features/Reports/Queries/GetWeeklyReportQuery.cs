using System.Text.Json;
using Zenith.Application.Common;
using Zenith.Application.Features.Analysis;
using Zenith.Application.Features.Analysis.Queries;
using Zenith.Application.Features.Dashboard;
using Zenith.Domain.Entities;
using Zenith.Domain.Enums;
using Zenith.Domain.Interfaces;

namespace Zenith.Application.Features.Reports.Queries;

/// <summary>🆕 (2026-10-21, đợt 26) Báo cáo tiến bộ tuần của một người học — xem WeeklyReport.</summary>
public class GetWeeklyReportQuery
{
    /// <summary>Người đang xem.</summary>
    public Guid ViewerId { get; set; }

    /// <summary>Người được báo cáo. Null = chính người xem. Khác người xem thì người xem phải là Admin.</summary>
    public Guid? StudentId { get; set; }

    /// <summary>0 = tuần này, 1 = tuần trước… (kẹp trong 0…WeeklyReport.MaxWeeksBack).</summary>
    public int WeeksBack { get; set; }
}

public class WeeklyReportDto
{
    public WeeklyReport.Report Report { get; set; } = null!;
    public Guid StudentId { get; set; }
    public string StudentName { get; set; } = string.Empty;
    public string StudentEmail { get; set; } = string.Empty;
    /// <summary>Đang xem báo cáo của chính mình (không phải Admin xem hộ) — quyết định có hiện nút "Luyện ngay" không.</summary>
    public bool IsOwnReport { get; set; }
    public int WeeksBack { get; set; }
    public string RangeLabel { get; set; } = string.Empty;
}

/// <summary>
/// Gom dữ liệu thật cho <see cref="WeeklyReport.Build"/>. Mọi phép tính nằm ở lớp thuần; handler chỉ
/// lo QUYỀN và việc lấy đúng dữ liệu của đúng khoảng thời gian.
///
/// ━━ QUYỀN ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
/// Sinh viên chỉ xem được báo cáo của chính mình. Admin (giảng viên) xem được của bất kỳ ai — đây là
/// "góc nhìn giảng viên". Người không đủ quyền nhận NotFound chứ không phải "không có quyền": không
/// xác nhận cho người dò mã rằng một mã người dùng là có thật.
///
/// ━━ HAI MỐC ĐIỂM CHỦ ĐỀ ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
///   • TRƯỚC tuần: ảnh chụp WeaknessSnapshot gần nhất trước thứ Hai 00:00.
///   • CUỐI tuần: tuần hiện tại ⇒ tính trực tiếp từ toàn bộ bài làm (cùng hàm BuildReport của trang
///     Điểm yếu, nên hai trang không bao giờ nói hai con số khác nhau); tuần đã qua ⇒ ảnh chụp gần
///     nhất trước Chủ nhật 24:00, NHƯNG chỉ nhận nếu nó được chụp TRONG tuần — nếu không thì mốc "cuối
///     tuần" chính là mốc "trước tuần" và mọi chủ đề sẽ hiện "đứng yên" một cách sai lệch.
/// Hai mốc phải cùng thang đo (WeaknessSnapshotScale.Comparable); khác thang thì coi như không có.
/// </summary>
public class GetWeeklyReportQueryHandler
{
    private readonly IUnitOfWork _uow;
    public GetWeeklyReportQueryHandler(IUnitOfWork uow) { _uow = uow; }

    public async Task<Result<WeeklyReportDto>> HandleAsync(GetWeeklyReportQuery query, CancellationToken ct = default)
    {
        var nguoiXem = await _uow.Users.GetByIdAsync(query.ViewerId, ct);
        if (nguoiXem == null) return Result<WeeklyReportDto>.NotFound("Không tìm thấy người dùng");

        var maHocVien = query.StudentId ?? query.ViewerId;
        var laCuaMinh = maHocVien == query.ViewerId;
        if (!laCuaMinh && nguoiXem.Role != UserRole.Admin)
            return Result<WeeklyReportDto>.NotFound("Không tìm thấy báo cáo này");

        var hocVien = laCuaMinh ? nguoiXem : await _uow.Users.GetByIdAsync(maHocVien, ct);
        if (hocVien == null) return Result<WeeklyReportDto>.NotFound("Không tìm thấy người học này");

        var bayGioVn = VietnamTime.Now;
        var luiTuan = WeeklyReport.ClampWeeksBack(query.WeeksBack);
        var dauTuanVn = WeeklyReport.WeekStartFor(bayGioVn, luiTuan);
        var dauTuanUtc = VietnamTime.ToUtc(dauTuanVn);
        var cuoiTuanUtc = VietnamTime.ToUtc(dauTuanVn.AddDays(7));
        var dauTuanTruocUtc = VietnamTime.ToUtc(dauTuanVn.AddDays(-7));

        // Nhật ký hai tuần (tuần này + tuần trước để so sánh). Lọc dưới SQL theo người và khoảng thời gian.
        var nhatKy = await _uow.ActivityLogs.FindAsync(
            x => x.UserId == maHocVien && x.Timestamp >= dauTuanTruocUtc && x.Timestamp < cuoiTuanUtc, ct);

        // Toàn bộ bài làm (mới nhất trước) — cần đủ lịch sử cho điểm chủ đề hiện tại; phần của hai tuần
        // thì lọc trong bộ nhớ. Cùng truy vấn trang Tổng quan đang dùng.
        var tatCaBai = await _uow.Quizzes.GetAllAttemptsByUserAsync(maHocVien, ct);
        var baiHaiTuan = tatCaBai
            .Where(a => a.CompletedAt >= dauTuanTruocUtc && a.CompletedAt < cuoiTuanUtc)
            .Select(a => new WeeklyReport.Attempt(a.CompletedAt, a.QuizId, a.Quiz?.Title ?? "Quiz",
                a.Score, a.CorrectCount, a.TotalCount, a.TimeTakenSeconds))
            .ToList();

        // ── Hai mốc điểm chủ đề ───────────────────────────────────────────────────────────────
        var anhTruoc = await _uow.WeaknessSnapshots.GetLatestBeforeAsync(maHocVien, dauTuanUtc, ct);
        var diemTruoc = DocDiemChuDe(anhTruoc);

        IReadOnlyDictionary<string, double>? diemNay;
        if (luiTuan == 0)
        {
            diemNay = tatCaBai.Count == 0
                ? null
                : GetWeaknessReportQueryHandler.BuildReport(tatCaBai).TopicStats
                    .GroupBy(t => t.Topic, StringComparer.Ordinal)
                    .ToDictionary(g => g.Key, g => g.First().AdjustedPercent, StringComparer.Ordinal);
        }
        else
        {
            var anhCuoi = await _uow.WeaknessSnapshots.GetLatestBeforeAsync(maHocVien, cuoiTuanUtc, ct);
            diemNay = anhCuoi != null && anhCuoi.SnapshotDate >= dauTuanUtc ? DocDiemChuDe(anhCuoi) : null;
        }

        // ── Chỉ có nghĩa với tuần hiện tại ────────────────────────────────────────────────────
        var theDenHan = 0;
        var chuoi = 0;
        if (luiTuan == 0)
        {
            var moc = DateTime.UtcNow.AddDays(7);
            theDenHan = await _uow.Flashcards.CountAsync(f => f.UserId == maHocVien && f.NextReviewAt <= moc, ct);
            var theoNgay = await _uow.ActivityLogs.GetDailyActivityAsync(maHocVien, DateTime.MinValue, StudyStreak.StudyActionPrefixes, ct);
            chuoi = StudyStreak.Build(theoNgay.Select(t => new StudyStreak.DailyCount(t.DateVn, t.Count)).ToList(), bayGioVn.Date).CurrentStreak;
        }

        var baoCao = WeeklyReport.Build(new WeeklyReport.Input(
            dauTuanVn,
            nhatKy.Select(l => new WeeklyReport.Event(l.Timestamp, l.Action, l.MetadataJson)).ToList(),
            baiHaiTuan,
            diemTruoc,
            diemNay,
            theDenHan,
            chuoi,
            bayGioVn));

        return Result<WeeklyReportDto>.Success(new WeeklyReportDto
        {
            Report = baoCao,
            StudentId = hocVien.Id,
            StudentName = hocVien.FullName,
            StudentEmail = hocVien.Email,
            IsOwnReport = laCuaMinh,
            WeeksBack = luiTuan,
            RangeLabel = WeeklyReport.RangeLabel(dauTuanVn)
        });
    }

    /// <summary>Điểm chủ đề của một ảnh chụp; khác thang đo hoặc JSON hỏng ⇒ null (coi như chưa có mốc).</summary>
    private static IReadOnlyDictionary<string, double>? DocDiemChuDe(WeaknessSnapshot? anh)
    {
        if (anh == null || !WeaknessSnapshotScale.Comparable(anh.ScaleVersion) || string.IsNullOrWhiteSpace(anh.TopicScoresJson))
            return null;
        try
        {
            return JsonSerializer.Deserialize<Dictionary<string, double>>(anh.TopicScoresJson);
        }
        catch (JsonException) { return null; }
    }
}
