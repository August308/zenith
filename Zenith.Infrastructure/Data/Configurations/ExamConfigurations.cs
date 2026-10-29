using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Zenith.Domain.Entities;

namespace Zenith.Infrastructure.Data.Configurations;

// 🆕 (2026-10-08, đợt 24) Cấu hình năm bảng của hệ thống ra đề.
//
// Về khoá ngoại: chỉ ba quan hệ "cha chứa con" có khoá ngoại —
//   ExamPapers → ExamPaperItems        xoá theo  (câu trong đề chỉ tồn tại trong đề)
//   ExamPapers → ExamSessions          CHẶN xoá  (đề đã có ca thi thì không được biến mất kéo theo bài làm)
//   ExamSessions → ExamSubmissions     xoá theo
// Các cột OwnerId / UserId / CourseId / BankQuestionId cố ý KHÔNG có khoá ngoại, cùng cách với
// Documents.CourseId và QuizStarts: thêm khoá ngoại về Users và Courses ở đây tạo nhiều đường xoá
// dây chuyền tới cùng một bảng, thứ SQL Server từ chối ngay lúc tạo bảng.

public class BankQuestionConfiguration : IEntityTypeConfiguration<BankQuestion>
{
    public void Configure(EntityTypeBuilder<BankQuestion> builder)
    {
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Topic).IsRequired().HasMaxLength(120);
        builder.Property(x => x.Content).IsRequired().HasMaxLength(2000);
        builder.Property(x => x.OptionsJson).IsRequired();
        builder.Property(x => x.CorrectAnswer).IsRequired().HasMaxLength(1000);
        builder.Property(x => x.Explanation).HasMaxLength(2000);
        builder.Property(x => x.Status).IsRequired().HasMaxLength(20);

        // Truy vấn chính của ngân hàng: "câu đã duyệt của khoá X, theo chủ đề và mức độ".
        builder.HasIndex(x => new { x.CourseId, x.Status, x.Level });
        builder.HasIndex(x => x.OwnerId);
        builder.HasIndex(x => x.SourceQuestionId);
    }
}

public class ExamPaperConfiguration : IEntityTypeConfiguration<ExamPaper>
{
    public void Configure(EntityTypeBuilder<ExamPaper> builder)
    {
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Title).IsRequired().HasMaxLength(200);
        builder.Property(x => x.Subject).HasMaxLength(200);
        builder.Property(x => x.BlueprintJson).IsRequired();
        builder.HasIndex(x => new { x.OwnerId, x.CreatedAt });
    }
}

public class ExamPaperItemConfiguration : IEntityTypeConfiguration<ExamPaperItem>
{
    public void Configure(EntityTypeBuilder<ExamPaperItem> builder)
    {
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Topic).IsRequired().HasMaxLength(120);
        builder.Property(x => x.Content).IsRequired().HasMaxLength(2000);
        builder.Property(x => x.OptionsJson).IsRequired();
        builder.Property(x => x.CorrectAnswer).IsRequired().HasMaxLength(1000);
        builder.Property(x => x.Explanation).HasMaxLength(2000);
        builder.HasIndex(x => new { x.ExamPaperId, x.OrderIndex });

        builder.HasOne(x => x.ExamPaper)
               .WithMany(p => p.Items)
               .HasForeignKey(x => x.ExamPaperId)
               .OnDelete(DeleteBehavior.Cascade);
    }
}

public class ExamSessionConfiguration : IEntityTypeConfiguration<ExamSession>
{
    public void Configure(EntityTypeBuilder<ExamSession> builder)
    {
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Title).IsRequired().HasMaxLength(200);
        builder.Property(x => x.AccessCode).IsRequired().HasMaxLength(12);
        builder.HasIndex(x => x.AccessCode);
        builder.HasIndex(x => new { x.CourseId, x.ClosesAt });

        builder.HasOne(x => x.ExamPaper)
               .WithMany()
               .HasForeignKey(x => x.ExamPaperId)
               .OnDelete(DeleteBehavior.Restrict);
    }
}

public class ExamSubmissionConfiguration : IEntityTypeConfiguration<ExamSubmission>
{
    public void Configure(EntityTypeBuilder<ExamSubmission> builder)
    {
        builder.HasKey(x => x.Id);
        builder.Property(x => x.AnswersJson).IsRequired();
        builder.Property(x => x.RowVersion).IsRowVersion();   // lưu tự động ↔ nộp bài: xem ExamSubmission.RowVersion

        // "Mỗi người một lượt mỗi ca" là ràng buộc của CSDL: hai request bắt đầu cùng lúc (bấm đúp,
        // hai tab) thì request thứ hai nhận lỗi trùng khoá chứ không sinh ra bài làm thứ hai.
        builder.HasIndex(x => new { x.ExamSessionId, x.UserId }).IsUnique();
        builder.HasIndex(x => x.UserId);

        builder.HasOne(x => x.ExamSession)
               .WithMany(s => s.Submissions)
               .HasForeignKey(x => x.ExamSessionId)
               .OnDelete(DeleteBehavior.Cascade);
    }
}
