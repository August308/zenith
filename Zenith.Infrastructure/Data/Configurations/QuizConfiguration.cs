using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Zenith.Domain.Entities;

namespace Zenith.Infrastructure.Data.Configurations;

public class QuizConfiguration : IEntityTypeConfiguration<Quiz>
{
    public void Configure(EntityTypeBuilder<Quiz> builder)
    {
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Title).HasMaxLength(256).IsRequired();
        builder.HasIndex(x => x.UserId);
        builder.HasIndex(x => x.CourseId);   // 🆕 (đợt 10)

        // 🆕 (2026-11-25, đợt 45) Mỗi lượt làm chỉ sinh ĐƯỢC MỘT bài "Làm lại câu sai". Kiểm trước khi tạo ở
        // CreateRetryQuizCommandHandler là chưa đủ: hai cú bấm song song cùng qua phép kiểm đó. Chỉ mục duy nhất chặn
        // bản thứ hai ở tầng CSDL. Lọc IS NOT NULL vì SQL Server coi các NULL là bằng nhau trong chỉ mục duy nhất —
        // thiếu bộ lọc thì mỗi người chỉ có được MỘT bài thường.
        builder.HasIndex(x => new { x.UserId, x.RetryOfAttemptId })
            .IsUnique()
            .HasFilter("[RetryOfAttemptId] IS NOT NULL");
        builder.HasMany(x => x.Questions).WithOne(x => x.Quiz)
            .HasForeignKey(x => x.QuizId).OnDelete(DeleteBehavior.Cascade);
    }
}