using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Zenith.Domain.Entities;

namespace Zenith.Infrastructure.Data.Configurations;

/// <summary>🆕 (2026-09-11, đợt 9) Cấu hình bảng StudyReminders.</summary>
public class StudyReminderConfiguration : IEntityTypeConfiguration<StudyReminder>
{
    public void Configure(EntityTypeBuilder<StudyReminder> builder)
    {
        builder.HasKey(x => x.Id);
        // Giới hạn độ dài khớp ReminderRules (MaxTitle/MaxNote) — lệch nhau thì hoặc form nhận
        // chuỗi mà cơ sở dữ liệu cắt, hoặc cơ sở dữ liệu nhận chuỗi mà form không bao giờ gửi.
        builder.Property(x => x.Title).IsRequired().HasMaxLength(120);
        builder.Property(x => x.TargetKind).IsRequired().HasMaxLength(20);
        builder.Property(x => x.Url).IsRequired().HasMaxLength(300);
        builder.Property(x => x.Note).HasMaxLength(500);
        builder.HasIndex(x => new { x.UserId, x.DueAtUtc });

        // CASCADE an toàn ở đây: chỉ có MỘT đường Users → StudyReminders (không qua bảng nào
        // khác), nên không vướng lỗi "multiple cascade paths" như DocumentNotes.
        builder.HasOne(x => x.User)
               .WithMany()
               .HasForeignKey(x => x.UserId)
               .OnDelete(DeleteBehavior.Cascade);
    }
}
