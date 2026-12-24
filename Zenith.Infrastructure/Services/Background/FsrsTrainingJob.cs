using System.Diagnostics;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using Zenith.Application.Features.Flashcards;
using Zenith.Domain.Interfaces;

namespace Zenith.Infrastructure.Services.Background;

/// <summary>
/// 🆕 (2026-09-02, đợt 4) Job Hangfire chạy HẰNG TUẦN — học lại bộ 21 tham số FSRS riêng cho
/// từng người học đã có đủ lịch sử ôn tập. Xem <see cref="FsrsOptimizer"/> để biết thuật toán.
///
/// ━━ VÌ SAO LÀ JOB NỀN, KHÔNG PHẢI TÍNH NGAY LÚC ÔN ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
/// Một lượt huấn luyện phát lại toàn bộ lịch sử ôn tập vài nghìn lần (6 vòng × 21 tham số ×
/// 25 lần dò). Với người dùng có 2000 lần ôn thì đó là vài triệu phép tính — mất vài giây.
/// Nhét vào đường bấm nút "Nhớ / Quên" sẽ biến một thao tác lẽ ra tức thì thành treo màn hình.
///
/// ━━ VÌ SAO HẰNG TUẦN, KHÔNG PHẢI HẰNG ĐÊM ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
/// Thêm một ngày dữ liệu vào vài trăm lần ôn thì bộ tham số gần như không đổi, nên chạy hằng
/// đêm chỉ tốn CPU. Quan trọng hơn: tham số đổi thì LỊCH ÔN của người học đổi theo, và một
/// người thấy khoảng cách ôn nhảy nhót mỗi ngày sẽ mất niềm tin vào hệ thống. Hằng tuần là
/// nhịp đủ để dữ liệu mới thực sự nói lên điều gì đó.
///
/// ━━ NGUYÊN TẮC AN TOÀN ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
/// Job này KHÔNG BAO GIỜ được phép làm lịch ôn tệ đi. Bốn lớp bảo vệ:
///   ① FsrsOptimizer chỉ trả Accepted = true khi bộ mới thắng bộ mặc định TRÊN PHẦN KIỂM
///      CHỨNG (dữ liệu nó chưa từng được nhìn khi huấn luyện).
///   ② Lỗi ở MỘT người dùng không được làm dừng cả lượt chạy — bắt lỗi trong vòng lặp.
///   ③ Từ chối cũng được ghi nhật ký kèm lý do, nên luôn giải thích được vì sao một người
///      chưa được cá nhân hoá.
///   ④ 🆕 (đợt 60) Lượt này bị từ chối mà bộ riêng ĐANG DÙNG thua lịch chung rõ rệt ⇒ gỡ bộ riêng. Trước đó một bộ nhận
///      nhầm nằm lại vĩnh viễn: tuần nào cũng "từ chối", và từ chối nghĩa là không đụng tới bộ cũ.
/// </summary>
public class FsrsTrainingJob
{
    /// <summary>
    /// Số lần ôn tối thiểu để một người được đưa vào diện huấn luyện. Lọc sơ bộ ở SQL cho rẻ;
    /// FsrsOptimizer còn kiểm chặt hơn (đếm số lần ôn LẠI cách nhau ≥ 1 ngày).
    /// </summary>
    public const int MinReviewsToConsider = 150;

    private readonly IUnitOfWork _uow;
    private readonly ILogger<FsrsTrainingJob> _logger;

    public FsrsTrainingJob(IUnitOfWork uow, ILogger<FsrsTrainingJob> logger)
    { _uow = uow; _logger = logger; }

    public async Task ExecuteAsync()
    {
        var tongThoiGian = Stopwatch.StartNew();

        var userIds = await _uow.ActivityLogs.GetUserIdsWithEnoughReviewsAsync(
            FsrsPersonalization.ReviewActionPrefix, MinReviewsToConsider);

        if (userIds.Count == 0)
        {
            _logger.LogInformation(
                "FsrsTrainingJob: chưa có người dùng nào đạt {Min} lần ôn — bỏ qua lượt này",
                MinReviewsToConsider);
            return;
        }

        int hocDuoc = 0, tuChoi = 0, goBo = 0, loi = 0;

        foreach (var userId in userIds)
        {
            try
            {
                var raw = await _uow.ActivityLogs.GetReviewLogsAsync(
                    userId, FsrsPersonalization.ReviewActionPrefix);

                var logs = FsrsPersonalization.ExtractReviewLogs(
                    raw.Select(r => (r.Action, r.MetadataJson, r.Timestamp)));

                var user = await _uow.Users.GetByIdAsync(userId);
                if (user == null) continue;

                // Bắt đầu từ bộ ĐANG DÙNG của chính người này (nếu có) thay vì luôn từ bộ mặc
                // định: tuần trước đã đi được một đoạn thì tuần này đi tiếp, không phải làm lại
                // từ đầu — vừa nhanh hơn vừa cho kết quả ổn định giữa các tuần.
                var dangDung = FsrsPersonalization.Parse(user.FsrsParametersJson);
                var result = FsrsOptimizer.Optimize(logs, dangDung);
                var lyDo = result.Reason;

                if (result.Accepted)
                {
                    user.FsrsParametersJson = FsrsPersonalization.Serialize(result.Parameters);
                    user.FsrsParametersUpdatedAt = DateTime.UtcNow;
                    // 🔧 (2026-09-03) KHÔNG gọi UpdateAsync ở đây.
                    //
                    // GetByIdAsync dùng FindAsync nên `user` đang được THEO DÕI — EF tự nhận
                    // ra đúng hai thuộc tính vừa đổi và chỉ sinh UPDATE cho hai cột đó.
                    // Ngược lại, DbSet.Update() đánh dấu TOÀN BỘ cột là Modified, tức là ghi
                    // đè cả XpPoints, Level, RefreshToken… bằng giá trị đã đọc từ đầu vòng
                    // lặp. Job này chạy hàng chục phút cho hàng trăm người: trong khoảng đó
                    // người dùng hoàn toàn có thể vừa nộp bài và được cộng XP, và bản ghi đó
                    // sẽ bị job ghi đè mất — mất dữ liệu âm thầm, không log, không lỗi.
                    hocDuoc++;

                    _logger.LogInformation(
                        "FsrsTrainingJob: người dùng {UserId} — {Reason} (cải thiện {Percent:F1}%, {Train} mẫu học / {Val} mẫu kiểm chứng)",
                        userId, result.Reason, result.ImprovementPercent,
                        result.TrainPredictions, result.ValidationPredictions);
                }
                else
                {
                    tuChoi++;
                    if (dangDung == null) lyDo += " Tiếp tục dùng lịch chung.";
                    else if (!result.StartingWorseThanDefault) lyDo += " Tiếp tục giữ bộ riêng đang dùng.";
                    else
                    {
                        goBo++;
                        user.FsrsParametersJson = null;          // null = dùng bộ mặc định, xem FsrsPersonalization.Parse
                        user.FsrsParametersUpdatedAt = null;
                        lyDo += $" Bộ riêng đang dùng dự đoán kém lịch chung rõ rệt ({result.StartingValidationLoss:F4} so với " +
                                $"{result.BaselineValidationLoss:F4}) nên trả về lịch chung.";
                    }
                    _logger.LogInformation(
                        "FsrsTrainingJob: người dùng {UserId} — {Reason}", userId, lyDo);
                }

                // Ghi nhật ký để trang Hồ sơ hiện được lịch sử cá nhân hoá, và để sau này còn
                // đối chiếu được bộ tham số nào đã dùng trong giai đoạn nào.
                await _uow.ActivityLogs.LogAsync(
                    userId,
                    FsrsPersonalization.TrainingActionPrefix + (result.Accepted ? "accepted" : "rejected"),
                    JsonSerializer.Serialize(new
                    {
                        accepted = result.Accepted,
                        reason = lyDo,
                        baselineLoss = double.IsFinite(result.BaselineValidationLoss)
                            ? Math.Round(result.BaselineValidationLoss, 4) : (double?)null,
                        trainedLoss = double.IsFinite(result.TrainedValidationLoss)
                            ? Math.Round(result.TrainedValidationLoss, 4) : (double?)null,
                        trainSamples = result.TrainPredictions,
                        validationSamples = result.ValidationPredictions,
                        sweeps = result.Sweeps
                    }));

                await _uow.SaveChangesAsync();
                // 🔧 (2026-09-03) Dọn ChangeTracker sau mỗi người — xem chú thích cùng loại ở
                // WeaknessSnapshotJob. Job này lặp qua toàn bộ người dùng có đủ lịch sử ôn.
                _uow.ClearTracking();
            }
            catch (Exception ex)
            {
                // Một người dùng có dữ liệu lạ KHÔNG được phép làm hỏng lượt chạy của những
                // người còn lại — đây là job nền, không ai ngồi canh để chạy lại.
                loi++;
                _logger.LogError(ex, "FsrsTrainingJob: lỗi khi huấn luyện cho người dùng {UserId}", userId);
            }
        }

        _logger.LogInformation(
            "FsrsTrainingJob: xong sau {Ms} ms — {Accepted} người có bộ tham số riêng, {Rejected} không nhận bộ mới (trong đó {Dropped} người được trả về lịch chung), {Errors} lỗi (trên {Total} người xét)",
            tongThoiGian.ElapsedMilliseconds, hocDuoc, tuChoi, goBo, loi, userIds.Count);
    }
}
