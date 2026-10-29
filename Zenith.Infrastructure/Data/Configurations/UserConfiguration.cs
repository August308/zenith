using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Zenith.Domain.Entities;

namespace Zenith.Infrastructure.Data.Configurations;

/// <summary>EF Core Fluent API configuration cho User entity.</summary>
public class UserConfiguration : IEntityTypeConfiguration<User>
{
    public void Configure(EntityTypeBuilder<User> builder)
    {
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Email).HasMaxLength(256).IsRequired();
        builder.HasIndex(x => x.Email).IsUnique();  // Email phải unique
        builder.Property(x => x.FullName).HasMaxLength(128).IsRequired();
        builder.Property(x => x.PasswordHash).IsRequired();

        // 🆕 (2026-09-18, đợt 15) Dấu phiên bản dòng để chặn ghi đè đồng thời khi cộng XP.
        //
        // PHẢI khai báo tường minh: EF Core KHÔNG có quy ước tự nhận một thuộc tính tên
        // "RowVersion" là dấu phiên bản (EF6 thì có — đây là chỗ rất dễ tưởng nhầm). Thiếu
        // dòng này thì cột vẫn được tạo nhưng EF không đưa nó vào mệnh đề WHERE, và toàn bộ
        // cơ chế chống mất XP im lặng không hoạt động.
        builder.Property(x => x.RowVersion).IsRowVersion();

        // Relationships
        builder.HasMany(x => x.Documents).WithOne(x => x.User)
            .HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
        builder.HasMany(x => x.QuizAttempts).WithOne(x => x.User)
            .HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
        builder.HasMany(x => x.Flashcards).WithOne(x => x.User)
            .HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
        builder.HasMany(x => x.ActivityLogs).WithOne(x => x.User)
            .HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
    }
}