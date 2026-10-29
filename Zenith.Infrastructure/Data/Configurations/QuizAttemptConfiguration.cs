using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Zenith.Domain.Entities;

namespace Zenith.Infrastructure.Data.Configurations;

/// <summary>
/// ♻️ EduRAG: Giữ nguyên Submission index pattern.
/// Index (UserId, QuizId, CompletedAt) — dùng cho WeaknessEngine GetAllAttemptsByUser.
/// </summary>
public class QuizAttemptConfiguration : IEntityTypeConfiguration<QuizAttempt>
{
    public void Configure(EntityTypeBuilder<QuizAttempt> builder)
    {
        builder.HasKey(x => x.Id);
        // ♻️ EduRAG: IX_Submissions_UserQuizDate pattern
        builder.HasIndex(x => new { x.UserId, x.QuizId, x.CompletedAt });
        builder.HasIndex(x => x.CompletedAt);  // ♻️ EduRAG: IX_Submissions_SubmittedAt
        // NoAction vì QuizAttempt cần giữ lại dù Quiz bị xóa (historical data)
        builder.HasOne(x => x.Quiz).WithMany(x => x.Attempts)
            .HasForeignKey(x => x.QuizId).OnDelete(DeleteBehavior.NoAction);
    }
}