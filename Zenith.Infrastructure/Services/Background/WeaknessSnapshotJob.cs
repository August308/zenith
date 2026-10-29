using Microsoft.Extensions.Logging;
using Zenith.Application.Features.Analysis.Queries;
using Zenith.Domain.Interfaces;

namespace Zenith.Infrastructure.Services.Background;

/// <summary>
/// Hangfire recurring job (cron "0 2 * * *", xem Program.cs) — chạy WeaknessEngine hàng đêm cho
/// mọi user có lịch sử làm quiz, lưu WeaknessSnapshot để sau này vẽ biểu đồ xu hướng theo thời
/// gian (không chỉ xem snapshot mới nhất mỗi lần vào trang Phân tích).
/// 🔧 (2026-08-25) Trước đây chỉ log "not yet implemented" — giờ dùng lại
/// GetWeaknessReportQueryHandler.BuildReport/BuildSnapshot (♻️ pattern AIRefreshService batch
/// từ EduRAG) để không lặp lại logic 8 pattern detection.
/// </summary>
public class WeaknessSnapshotJob
{
    private readonly IUnitOfWork _uow;
    private readonly ILogger<WeaknessSnapshotJob> _logger;
    public WeaknessSnapshotJob(IUnitOfWork uow, ILogger<WeaknessSnapshotJob> logger) { _uow = uow; _logger = logger; }

    public async Task ExecuteAsync()
    {
        var users = await _uow.Users.GetAllAsync();
        int count = 0;

        foreach (var user in users)
        {
            var attempts = await _uow.Quizzes.GetAllAttemptsByUserAsync(user.Id);
            if (attempts.Count == 0) continue; // Chưa làm quiz nào → không có gì để phân tích

            var report = GetWeaknessReportQueryHandler.BuildReport(attempts);
            await _uow.WeaknessSnapshots.AddAsync(GetWeaknessReportQueryHandler.BuildSnapshot(user.Id, report));
            count++;

            // 🔧 (2026-09-03) Lưu và dọn theo TỪNG người, không gom hết tới cuối.
            //
            // Bản cũ gom mọi thay đổi rồi SaveChanges một lần duy nhất sau vòng lặp. Hai hậu
            // quả: (1) một người dùng có dữ liệu lỗi làm hỏng snapshot của TẤT CẢ, vì cả lô
            // cùng nằm trong một lệnh lưu; (2) ChangeTracker giữ dữ liệu của mọi người cùng
            // lúc, mà DetectChanges là O(n²) theo số thực thể — job chạy cho 500 người sẽ
            // chậm dần tới mức không kết thúc. Lưu từng người rồi dọn thì bộ nhớ phẳng và
            // thời gian tuyến tính.
            await _uow.SaveChangesAsync();
            _uow.ClearTracking();
        }

        _logger.LogInformation("WeaknessSnapshotJob: đã tạo snapshot cho {Count}/{Total} user", count, users.Count);
    }
}
