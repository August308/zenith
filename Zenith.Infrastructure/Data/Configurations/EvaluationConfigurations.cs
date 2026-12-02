using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Zenith.Domain.Entities;

namespace Zenith.Infrastructure.Data.Configurations;

/// <summary>🆕 (2026-10-07, đợt 23) Câu hỏi của bộ đánh giá RAG.</summary>
public class EvalQuestionConfiguration : IEntityTypeConfiguration<EvalQuestion>
{
    public void Configure(EntityTypeBuilder<EvalQuestion> builder)
    {
        builder.HasKey(x => x.Id);

        // Rộng gấp đôi trần của luật (EvalQuestionGenerator.MaxQuestionChars = 500, MaxAnswerChars
        // = 1000) — cùng lý do với WordPackItem.Answer: nới luật không phải kéo theo migration.
        builder.Property(x => x.Question).IsRequired().HasMaxLength(1000);
        builder.Property(x => x.ExpectedAnswer).IsRequired().HasMaxLength(2000);

        builder.HasIndex(x => new { x.DocumentId, x.ExpectedChunkIndex });

        // Cascade: câu hỏi vô nghĩa khi tài liệu (và các đoạn mà nó trỏ tới) không còn.
        builder.HasOne(x => x.Document)
               .WithMany()
               .HasForeignKey(x => x.DocumentId)
               .OnDelete(DeleteBehavior.Cascade);
    }
}

/// <summary>🆕 (2026-10-07, đợt 23) Lượt chạy bộ đánh giá RAG.</summary>
public class EvalRunConfiguration : IEntityTypeConfiguration<EvalRun>
{
    public void Configure(EntityTypeBuilder<EvalRun> builder)
    {
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Status).IsRequired().HasMaxLength(20);
        builder.Property(x => x.ErrorMessage).HasMaxLength(1000);

        builder.HasIndex(x => new { x.DocumentId, x.CreatedAt });

        // UserId là cột trần, KHÔNG khoá ngoại: User → Document → EvalRun đã là một đường xoá dây
        // chuyền; thêm User → EvalRun là đường thứ hai và SQL Server từ chối ("multiple cascade
        // paths"). Chỉ dùng để ghi ai đã bấm chạy.
        builder.HasOne(x => x.Document)
               .WithMany()
               .HasForeignKey(x => x.DocumentId)
               .OnDelete(DeleteBehavior.Cascade);
    }
}

/// <summary>🆕 (2026-10-07, đợt 23) Dấu mốc bắt đầu làm bài, ghi ở máy chủ.</summary>
public class QuizStartConfiguration : IEntityTypeConfiguration<QuizStart>
{
    public void Configure(EntityTypeBuilder<QuizStart> builder)
    {
        builder.HasKey(x => x.Id);

        // Truy vấn duy nhất: "dấu mốc đang mở của người này trên bài này".
        builder.HasIndex(x => new { x.UserId, x.QuizId, x.ConsumedAt });

        // 🆕 (2026-11-25, đợt 45) Câu đang phục vụ của bài thích ứng là concurrency token: EF đưa giá trị CŨ vào mệnh đề
        // WHERE khi cập nhật, nên hai request "Câu tiếp" chạy song song cho cùng một câu thì request đến sau ghi không
        // được (TrySaveChangesAsync trả false) thay vì ghi đè đáp án đã chốt. Xem AdaptiveProgress.
        builder.Property(x => x.ServedQuestionId).IsConcurrencyToken();

        // Cả UserId lẫn QuizId là cột trần. Đây là dữ liệu tạm (chỉ có nghĩa từ lúc mở bài tới lúc
        // nộp); bài bị xoá thì dòng mồ côi vô hại, còn khai báo hai khoá ngoại sẽ lại dính
        // "multiple cascade paths" qua User → Quiz.
    }
}
