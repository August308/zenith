using System.Diagnostics;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
// 🔧 (2026-09-11) THÊM using cho AttemptScoring.
// AttemptScoring nằm ở Features.Analysis chứ không ở Features.Quizzes như AnswerMatcher,
// nên khi job này bắt đầu dùng chung quy tắc ShouldCount thì thiếu đúng dòng này →
// CS0103 và cả dự án Infrastructure không biên dịch. Bộ công cụ cũ không bắt được vì
// tree-sitter chỉ kiểm cú pháp, không phân giải tên — nay có thêm bước quét using.
using Zenith.Application.Features.Analysis;
using Zenith.Application.Features.Quizzes;
using Zenith.Domain.Interfaces;
using Zenith.Infrastructure.Data;

namespace Zenith.Infrastructure.Services.Background;

/// <summary>
/// 🆕 (2026-09-03, đợt 5) Job Hangfire HẰNG TUẦN — học lại độ khó THẬT của từng câu hỏi từ
/// dữ liệu trả lời của mọi người học. Xem <see cref="ItemCalibration"/> để biết thuật toán.
///
/// ━━ SONG SINH VỚI FsrsTrainingJob ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
/// Hai job này là hai nửa của cùng một ý tưởng: hệ thống TỰ HIỆU CHỈNH TỪ DỮ LIỆU thay vì tin
/// vào tham số mặc định.
///   • FsrsTrainingJob học về NGƯỜI HỌC   — trí nhớ mỗi người một khác.
///   • ItemCalibrationJob học về CÂU HỎI  — độ khó thật khác nhãn AI tự phong.
/// Cùng nhịp hằng tuần, cùng nguyên tắc "thà giữ nguyên còn hơn đổi theo nhiễu", cùng cách ghi
/// nhật ký để luôn giải thích được vì sao một câu chưa được hiệu chuẩn.
///
/// ━━ VÌ SAO KHÔNG TÍNH NGAY LÚC NỘP BÀI ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
/// Độ khó của một câu phụ thuộc vào NĂNG LỰC của mọi người đã làm nó, mà năng lực lại ước
/// lượng từ toàn bộ câu họ đã làm. Đây là bài toán toàn cục: thêm một lượt trả lời về nguyên
/// tắc làm dịch chuyển ước lượng của mọi câu khác. Tính lại toàn bộ ở mỗi lần nộp bài là điều
/// không thể; mà tính cục bộ thì sai đúng cái sai mà mô hình Rasch sinh ra để tránh.
///
/// ━━ NGUYÊN TẮC AN TOÀN ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
/// ① Chỉ ghi đè DifficultyLevel khi câu đã đạt ngưỡng mẫu tối thiểu (ItemCalibration lo).
/// ② Lỗi ở một lô KHÔNG được làm dừng cả lượt chạy.
/// ③ Ghi rõ số câu đã đổi bậc, để mỗi tuần đều đối chiếu được nhãn AI với thực tế — chính con
///    số này là bằng chứng cho luận điểm "nhãn AI không đáng tin" khi bảo vệ đồ án.
/// </summary>
public class ItemCalibrationJob
{
    /// <summary>
    /// Chỉ xét lượt làm bài trong khoảng này.
    ///
    /// VÌ SAO CÓ CỬA SỔ THỜI GIAN: độ khó cảm nhận của một câu thay đổi khi chương trình học
    /// thay đổi, và dữ liệu từ hai năm trước có thể nói về một nhóm người học khác hẳn. 365
    /// ngày phủ trọn một năm học mà vẫn loại được dữ liệu đã quá cũ.
    /// </summary>
    public const int LookbackDays = 365;

    /// <summary>
    /// Số câu ghi xuống mỗi lô. Ghi từng câu một sẽ là hàng nghìn lượt đi lại cơ sở dữ liệu;
    /// gộp tất cả vào một lần lưu thì một lỗi làm hỏng cả lượt chạy. 200 là điểm giữa.
    /// </summary>
    public const int BatchSize = 200;

    private readonly IUnitOfWork _uow;
    private readonly AppDbContext _db;
    private readonly ILogger<ItemCalibrationJob> _logger;

    public ItemCalibrationJob(IUnitOfWork uow, AppDbContext db, ILogger<ItemCalibrationJob> logger)
    { _uow = uow; _db = db; _logger = logger; }

    public async Task ExecuteAsync()
    {
        var dongHo = Stopwatch.StartNew();

        var tuNgay = DateTime.UtcNow.AddDays(-LookbackDays);
        var attempts = await _uow.Quizzes.GetAttemptsForCalibrationAsync(tuNgay);

        if (attempts.Count == 0)
        {
            _logger.LogInformation("ItemCalibrationJob: chưa có lượt làm bài nào trong {Days} ngày — bỏ qua",
                LookbackDays);
            return;
        }

        // ── ① Dựng ma trận trả lời ──────────────────────────────────────────────────────
        // Dùng CHUNG luật với mọi nơi chấm điểm khác (AttemptScoring.ShouldDiagnose — câu chưa kịp đọc vì hết giờ không
        // phải "trả lời sai"; AnswerMatcher — chấm điền khuyết khoan dung y hệt lúc nộp bài). Từ đợt 46 hai luật đó nằm
        // trong LearningEvidence, nên chỗ này không còn tự duyệt AnswersJson.
        //
        // 🔧 (2026-11-30, đợt 46) CHỈ LẦN ĐẦU mỗi người gặp mỗi câu gốc. Độ khó là xác suất một người CHƯA thấy đáp án làm
        // đúng; lần nộp lại ngay sau khi xem đáp án, hay bản sao của "Làm lại câu sai", gần như luôn đúng và kéo độ khó
        // ước lượng xuống — con số sai ấy theo câu hỏi mãi mãi và ảnh hưởng tới MỌI người làm sau (chọn câu thích ứng,
        // IRT ở trang Phân tích). Lần gặp đầu nằm trước cửa sổ LookbackDays thì lần gặp lại trong cửa sổ bị coi là lần đầu:
        // sai lệch nhỏ, chấp nhận được, vì cửa sổ dài hơn nhiều so với nhịp làm lại thường gặp.
        var luot = new List<ItemCalibration.ItemResponse>();

        foreach (var cuaMotNguoi in attempts.Where(a => a.Quiz is not null && DocDapAn(a.AnswersJson).Count > 0).GroupBy(a => a.UserId))
        {
            var bangChung = LearningEvidence.Build(cuaMotNguoi.ToList());
            foreach (var i in bangChung.Items.Where(i => i.IsFirstExposure))
                luot.Add(new ItemCalibration.ItemResponse(i.QuestionId, cuaMotNguoi.Key, i.Correct));
        }

        if (luot.Count == 0)
        {
            _logger.LogInformation("ItemCalibrationJob: không rút được lượt trả lời nào dùng được — bỏ qua");
            return;
        }

        // ── ② Hiệu chuẩn ────────────────────────────────────────────────────────────────
        var ketQua = ItemCalibration.Calibrate(luot);

        _logger.LogInformation(
            "ItemCalibrationJob: {Responses} lượt trả lời trên {Attempts} bài → hiệu chuẩn được {Items} câu",
            luot.Count, attempts.Count, ketQua.Count);

        if (ketQua.Count == 0) return;

        // ── ③ Ghi kết quả ───────────────────────────────────────────────────────────────
        int daCapNhat = 0, doiBac = 0, loi = 0;
        var lech = new Dictionary<string, int>(StringComparer.Ordinal);

        foreach (var lo in ChiaLo(ketQua, BatchSize))
        {
            try
            {
                var ids = lo.Select(x => x.QuestionId).ToList();

                // Nạp CÓ THEO DÕI (không AsNoTracking) vì đây là đường GHI: để EF tự nhận ra
                // đúng những cột đã đổi và chỉ sinh UPDATE cho chúng. Dùng DbSet.Update trên
                // thực thể tách rời sẽ đánh dấu toàn bộ cột là Modified và ghi đè cả nội dung
                // câu hỏi — đúng lỗi đã sửa ở FsrsTrainingJob.
                var cauHoi = await _db.Questions.Where(q => ids.Contains(q.Id)).ToListAsync();
                var theoId = cauHoi.ToDictionary(q => q.Id);

                foreach (var item in lo)
                {
                    if (!theoId.TryGetValue(item.QuestionId, out var q)) continue;   // câu đã bị xoá

                    var bacCu = q.DifficultyLevel;

                    q.CalibratedDifficulty  = item.Difficulty;
                    q.CalibrationSampleSize = item.SampleSize;
                    q.CalibratedAt          = DateTime.UtcNow;
                    q.DifficultyLevel       = item.Level;

                    daCapNhat++;
                    if (bacCu != item.Level)
                    {
                        doiBac++;
                        var khoa = $"{bacCu}→{item.Level}";
                        lech[khoa] = lech.TryGetValue(khoa, out var c) ? c + 1 : 1;
                    }
                }

                await _uow.SaveChangesAsync();

                // Dọn ChangeTracker sau mỗi lô — nếu không, DetectChanges là O(n²) theo số thực
                // thể đang theo dõi và job sẽ chậm dần tới mức không kết thúc trên kho lớn.
                _uow.ClearTracking();
            }
            catch (Exception ex)
            {
                loi++;
                _logger.LogError(ex, "ItemCalibrationJob: một lô ghi thất bại — bỏ qua lô này, tiếp tục lô sau");

                // Bắt buộc dọn sau khi SaveChanges ném: các thực thể vẫn ở trạng thái Modified,
                // và lần lưu sau sẽ thử ghi lại đúng những dòng vừa lỗi rồi ném tiếp.
                _uow.ClearTracking();
            }
        }

        // ━━ DÒNG NHẬT KÝ QUAN TRỌNG NHẤT CỦA CẢ JOB ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
        // "Bao nhiêu câu bị AI gán sai bậc" chính là bằng chứng định lượng cho lý do tính năng
        // này tồn tại. Khi bảo vệ đồ án, đây là con số trả lời câu hỏi "sao phải hiệu chuẩn,
        // AI gán không đủ tốt à?".
        _logger.LogInformation(
            "ItemCalibrationJob: cập nhật {Updated} câu, trong đó {Changed} câu ĐỔI BẬC so với nhãn AI " +
            "({Percent:F1}%) — chi tiết: {Detail}. Lô lỗi: {Failed}. Mất {Ms} ms",
            daCapNhat, doiBac,
            daCapNhat == 0 ? 0 : doiBac * 100.0 / daCapNhat,
            lech.Count == 0 ? "không có" : string.Join(", ", lech.OrderBy(k => k.Key, StringComparer.Ordinal)
                                                              .Select(k => $"{k.Key}: {k.Value}")),
            loi, dongHo.ElapsedMilliseconds);
    }

    /// <summary>
    /// Đọc cột AnswersJson. KHÔNG BAO GIỜ ném — một bản ghi cũ có JSON hỏng không được phép
    /// làm dừng cả lượt hiệu chuẩn. Cùng cách xử lý với bốn nơi khác đọc chính cột này.
    /// </summary>
    private static Dictionary<Guid, string> DocDapAn(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return new Dictionary<Guid, string>();
        try
        {
            return JsonSerializer.Deserialize<Dictionary<Guid, string>>(json)
                   ?? new Dictionary<Guid, string>();
        }
        catch (JsonException) { return new Dictionary<Guid, string>(); }
    }

    private static IEnumerable<List<T>> ChiaLo<T>(IReadOnlyList<T> nguon, int kichThuoc)
    {
        for (var i = 0; i < nguon.Count; i += kichThuoc)
            yield return nguon.Skip(i).Take(kichThuoc).ToList();
    }
}
