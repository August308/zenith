using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Zenith.Domain.Entities;

namespace Zenith.Infrastructure.Data.Configurations;

// 🆕 (2026-09-12, đợt 10) Cấu hình năm bảng mới. Độ dài cột khớp CourseRules/SupportRules —
// lệch nhau thì form nhận chuỗi mà cơ sở dữ liệu cắt (lỗi 500 lúc lưu).
// Không khai báo điều hướng (navigation) nào: snapshot migration viết tay đơn giản hơn, và
// không có chỗ nào cần Include — mọi truy vấn đi theo Id.

public class CourseConfiguration : IEntityTypeConfiguration<Course>
{
    public void Configure(EntityTypeBuilder<Course> b)
    {
        b.HasKey(x => x.Id);
        b.Property(x => x.Title).IsRequired().HasMaxLength(150);
        b.Property(x => x.Description).HasMaxLength(1000);
    }
}

public class EnrollmentConfiguration : IEntityTypeConfiguration<Enrollment>
{
    public void Configure(EntityTypeBuilder<Enrollment> b)
    {
        b.HasKey(x => x.Id);
        b.HasIndex(x => new { x.CourseId, x.UserId }).IsUnique();
        b.HasIndex(x => x.UserId);
        b.HasOne<Course>().WithMany().HasForeignKey(x => x.CourseId).OnDelete(DeleteBehavior.Cascade);
        b.HasOne<User>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
    }
}

public class StudentAlertConfiguration : IEntityTypeConfiguration<StudentAlert>
{
    public void Configure(EntityTypeBuilder<StudentAlert> b)
    {
        b.HasKey(x => x.Id);
        b.Property(x => x.Title).IsRequired().HasMaxLength(150);
        b.Property(x => x.Body).IsRequired().HasMaxLength(1000);
        b.Property(x => x.ActionUrl).HasMaxLength(300);
        b.HasIndex(x => new { x.ToUserId, x.ReadAtUtc });
        b.HasOne<User>().WithMany().HasForeignKey(x => x.ToUserId).OnDelete(DeleteBehavior.Cascade);
    }
}

public class SupportThreadConfiguration : IEntityTypeConfiguration<SupportThread>
{
    public void Configure(EntityTypeBuilder<SupportThread> b)
    {
        b.HasKey(x => x.Id);
        b.Property(x => x.Subject).IsRequired().HasMaxLength(150);
        b.HasIndex(x => x.UserId);
        b.HasIndex(x => x.LastMessageAtUtc);
        b.HasOne<User>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
    }
}

public class SupportMessageConfiguration : IEntityTypeConfiguration<SupportMessage>
{
    public void Configure(EntityTypeBuilder<SupportMessage> b)
    {
        b.HasKey(x => x.Id);
        b.Property(x => x.Body).IsRequired().HasMaxLength(2000);
        b.HasIndex(x => x.ThreadId);
        b.HasOne<SupportThread>().WithMany().HasForeignKey(x => x.ThreadId).OnDelete(DeleteBehavior.Cascade);
    }
}
