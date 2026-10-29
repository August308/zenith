using System.Text.Json;
using Zenith.Application.Common;
using Zenith.Application.Features.Analysis.Queries;
using Zenith.Application.Features.Quizzes;
using Zenith.Domain.Interfaces;

namespace Zenith.Application.Features.Export.Queries;

/// <summary>
/// 🆕 (2026-09-13, đợt 12) Gom dữ liệu cho GÓI ÔN THI (xem <see cref="RevisionPackBuilder"/>).
///
/// Handler này chỉ ĐỌC và ghép; mọi quyết định về hình thức nằm ở lớp thuần có test. Ba nguồn
/// dữ liệu đều đã có sẵn — điểm mới duy nhất là chúng được đặt cạnh nhau trong một tệp.
/// </summary>
public class ExportRevisionPackQuery
{
    public Guid UserId { get; set; }
}

public class ExportRevisionPackQueryHandler
{
    private readonly IUnitOfWork _uow;
    public ExportRevisionPackQueryHandler(IUnitOfWork uow) { _uow = uow; }

    public async Task<Result<ExportFileDto>> HandleAsync(ExportRevisionPackQuery query, CancellationToken ct = default)
    {
        var user = await _uow.Users.GetByIdAsync(query.UserId, ct);
        if (user == null) return Result<ExportFileDto>.NotFound("Không tìm thấy người dùng");

        var attempts = await _uow.Quizzes.GetAllAttemptsByUserAsync(query.UserId, ct);

        // Độ chính xác tổng thể tính trên SỐ CÂU chứ không phải trung bình điểm các lượt: một
        // bài 5 câu và một bài 40 câu không có cùng trọng lượng, lấy trung bình điểm sẽ cho hai
        // bài đó ảnh hưởng ngang nhau.
        var tongCau = attempts.Sum(a => a.TotalCount);
        var tongDung = attempts.Sum(a => a.CorrectCount);
        var doChinhXac = tongCau == 0 ? 0 : 100.0 * tongDung / tongCau;

        var report = attempts.Count > 0 ? GetWeaknessReportQueryHandler.BuildReport(attempts) : null;
        var nhanRuiRo = report?.RiskLevel switch
        {
            Domain.Enums.RiskLevel.Safe => "An toàn",
            Domain.Enums.RiskLevel.Medium => "Trung bình",
            Domain.Enums.RiskLevel.High => "Cao",
            _ => "Chưa đủ dữ liệu"
        };

        // 🔧 (2026-09-28, đợt 18) Dùng CẬN TRÊN + IsConfident, đúng luật của dự án.
        //
        // Bản cũ lọc theo tỉ lệ THÔ, nên gói ôn tập tải về liệt kê những chủ đề mà trang Phân
        // tích đang nói "Chưa rõ" — hai bản in ra từ cùng một dữ liệu lại không khớp nhau.
        //
        // Con số đưa vào gói vẫn là AdjustedPercent (cùng thang với màn hình), không phải cận
        // trên: cận trên dùng để QUYẾT ĐỊNH có yếu hay không, còn để HIỂN THỊ thì mức ước lượng
        // mới là con số người học cần đọc.
        var yeu = (report?.TopicStats ?? new())
            .Where(t => t.IsConfident && t.UpperBound < 70)
            .Select(t => new RevisionPackBuilder.WeakTopic(t.Topic, t.AdjustedPercent, t.TotalQuestions - t.CorrectCount, t.TotalQuestions))
            .OrderBy(t => t.AccuracyPercent)
            .ToList();

        // ── Câu từng làm sai ────────────────────────────────────────────────────────────
        // Duyệt từ lượt MỚI NHẤT và giữ lần gặp đầu tiên của mỗi câu: nếu một câu từng sai rồi
        // sau đó làm đúng, lần gặp mới nhất sẽ là lần đúng và câu đó tự rơi khỏi danh sách —
        // đúng ý nghĩa "những gì tôi CÒN chưa nắm", không phải "mọi lỗi trong quá khứ".
        // Gộp theo NỘI DUNG câu hỏi, không theo Id: bài "làm lại câu sai" và bài luyện có chủ đích
        // đều NHÂN BẢN câu hỏi với Id mới (xem CreateRetryQuizCommand). Gộp theo Id thì một câu
        // đã làm đúng ở lượt làm lại vẫn nằm trong gói ôn — đúng thứ người học không cần nữa.
        var daXet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var sai = new List<RevisionPackBuilder.Mistake>();
        foreach (var luot in attempts.OrderByDescending(a => a.CompletedAt))
        {
            Dictionary<Guid, string> chon;
            try
            {
                chon = string.IsNullOrWhiteSpace(luot.AnswersJson)
                    ? new Dictionary<Guid, string>()
                    : JsonSerializer.Deserialize<Dictionary<Guid, string>>(luot.AnswersJson) ?? new Dictionary<Guid, string>();
            }
            catch (JsonException) { continue; }   // bản ghi hỏng: bỏ qua lượt này, không làm hỏng cả tệp

            // 🔧 (2026-09-28, đợt 18) CHẶN Quiz null, cùng lý do với GetWeaknessReportQuery và
            // GetStudyPlanQuery: chỉ cần thêm một bộ lọc mềm-xoá cho Quiz là chỗ này ném
            // NullReferenceException, và triệu chứng là nút "Tải gói ôn tập" hỏng 500 trong khi
            // trang Phân tích vẫn chạy — kiểu hỏng lệch rất khó lần ra.
            if (luot.Quiz == null) continue;

            foreach (var q in luot.Quiz.Questions)
            {
                if (!chon.ContainsKey(q.Id) && luot.Quiz.IsAdaptive) continue;   // câu chưa từng được hỏi
                if (!daXet.Add(q.Content.Trim())) continue;

                chon.TryGetValue(q.Id, out var traLoi);
                if (AnswerMatcher.IsCorrect(q.Type, traLoi, q.CorrectAnswer)) continue;

                sai.Add(new RevisionPackBuilder.Mistake(
                    q.Content, AnswerMatcher.DisplayAnswer(q.Type, q.CorrectAnswer), traLoi, q.Explanation,
                    q.Topic, VietnamTime.FromUtc(luot.CompletedAt)));
            }
        }

        // ── Ghi chú ─────────────────────────────────────────────────────────────────────
        var notes = await _uow.DocumentNotes.FindAsync(n => n.UserId == query.UserId, ct);
        var docIds = notes.Select(n => n.DocumentId).Distinct().ToList();
        var tenTaiLieu = docIds.Count == 0
            ? new Dictionary<Guid, string>()
            : (await _uow.Documents.FindAsync(d => docIds.Contains(d.Id), ct)).ToDictionary(d => d.Id, d => d.Title);

        var gc = notes
            .OrderBy(n => tenTaiLieu.GetValueOrDefault(n.DocumentId, "")).ThenBy(n => n.ChunkIndex)
            .Select(n => new RevisionPackBuilder.Note(
                tenTaiLieu.GetValueOrDefault(n.DocumentId, "Tài liệu đã xoá"), n.ChunkIndex, n.Content, n.SelectedText))
            .ToList();

        var nowVn = VietnamTime.Now;
        return Result<ExportFileDto>.Success(new ExportFileDto
        {
            Content = RevisionPackBuilder.Build(user.FullName, nowVn, doChinhXac, nhanRuiRo, yeu, sai, gc),
            FileName = RevisionPackBuilder.SuggestFileName(nowVn),
            ContentType = "text/markdown; charset=utf-8"
        });
    }
}
