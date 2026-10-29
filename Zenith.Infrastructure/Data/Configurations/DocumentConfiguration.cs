using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Zenith.Domain.Entities;

namespace Zenith.Infrastructure.Data.Configurations;

public class DocumentConfiguration : IEntityTypeConfiguration<Document>
{
    public void Configure(EntityTypeBuilder<Document> builder)
    {
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Title).HasMaxLength(256).IsRequired();
        builder.Property(x => x.FileType).HasMaxLength(10);
        builder.Property(x => x.Status).HasConversion<int>();

        // Index để query nhanh theo UserId + Status
        builder.HasIndex(x => new { x.UserId, x.Status });
        builder.HasIndex(x => x.CourseId);   // 🆕 (đợt 10) trang khoá học liệt kê tài liệu theo khoá

        // Chunks cascade delete — xóa document → xóa hết chunks
        builder.HasMany(x => x.Chunks).WithOne(x => x.Document)
            .HasForeignKey(x => x.DocumentId).OnDelete(DeleteBehavior.Cascade);
        // Quizzes không cascade — giữ lại quiz khi document bị xóa
        builder.HasMany(x => x.Quizzes).WithOne(x => x.Document)
            .HasForeignKey(x => x.DocumentId).OnDelete(DeleteBehavior.NoAction);
    }
}