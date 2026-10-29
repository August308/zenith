using Microsoft.Extensions.Logging;
using Zenith.Application.Features.Quizzes.Commands;
using Zenith.Domain.Interfaces;

namespace Zenith.Infrastructure.Services.Background;

/// <summary>
/// Hangfire recurring job (cron "0 8 * * *", xem Program.cs) — sinh "Thử thách hằng ngày"
/// cho mọi user đang hoạt động.
///
/// 🔧 (2026-08-29) F-LH-13: trước đây hàm này RỖNG, chỉ ghi log "not yet implemented" dù cron
/// vẫn được đăng ký đều đặn mỗi sáng — nên nút "Thử thách hôm nay" trên Dashboard chỉ dẫn sang
/// danh sách quiz chứ không có bộ đề nào được chuẩn bị sẵn. Giờ gọi thật
/// GenerateDailyChallengeCommandHandler (♻️ cùng kiểu batch với WeaknessSnapshotJob bên cạnh).
///
/// Bọc try/catch quanh TỪNG user: một tài khoản lỗi (vd chưa tạo quiz nào) không được làm hỏng
/// cả lượt chạy của những người còn lại.
/// </summary>
public class DailyDigestJob
{
    private readonly IUnitOfWork _uow;
    private readonly GenerateDailyChallengeCommandHandler _generator;
    private readonly ILogger<DailyDigestJob> _logger;

    public DailyDigestJob(IUnitOfWork uow, GenerateDailyChallengeCommandHandler generator, ILogger<DailyDigestJob> logger)
    {
        _uow = uow; _generator = generator; _logger = logger;
    }

    public async Task ExecuteAsync()
    {
        var users = await _uow.Users.GetAllAsync();
        int created = 0, skipped = 0;

        foreach (var user in users)
        {
            if (!user.IsActive) { skipped++; continue; }

            try
            {
                var result = await _generator.HandleAsync(new GenerateDailyChallengeCommand { UserId = user.Id });
                if (result.IsSuccess) created++;
                else skipped++;   // Thường là "chưa có câu hỏi nào" — hoàn toàn bình thường
            }
            catch (Exception ex)
            {
                skipped++;
                _logger.LogWarning(ex, "DailyDigestJob: bỏ qua user {UserId} do lỗi", user.Id);
            }
        }

        _logger.LogInformation("DailyDigestJob: tạo thử thách cho {Created} user, bỏ qua {Skipped}", created, skipped);
    }
}
