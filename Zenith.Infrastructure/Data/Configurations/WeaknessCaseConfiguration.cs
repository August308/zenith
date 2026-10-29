using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Zenith.Domain.Entities;

namespace Zenith.Infrastructure.Data.Configurations;

/// <summary>
/// 🆕 (2026-10-26, đợt 29) Bảng WeaknessCases. Không khoá ngoại về Users/Documents/Quizzes — cùng chính sách với
/// QuizStarts và các bảng thi (đợt 24): thêm khoá ngoại tạo nhiều đường xoá dây chuyền tới cùng bảng, SQL Server từ
/// chối lúc tạo bảng. Người dùng xoá tài liệu thì ca vẫn còn (DocumentId trỏ vào khoảng trống) — trang ca tự lùi về
/// tìm đoạn trong mọi tài liệu của người học.
/// </summary>
public class WeaknessCaseConfiguration : IEntityTypeConfiguration<WeaknessCase>
{
    public void Configure(EntityTypeBuilder<WeaknessCase> builder)
    {
        builder.Property(x => x.Topic).HasMaxLength(120).IsRequired();
        builder.Property(x => x.ExplanationText).HasMaxLength(4000);
        builder.Property(x => x.ExplanationFeedback).HasMaxLength(2000);
        builder.Property(x => x.PendingCheckJson).HasMaxLength(2000);
        // Trang Phân tích và trang Gia sư đều đọc "mọi ca của người này"; lượt kiểm đến hạn lọc thêm theo NextCheckAt.
        builder.HasIndex(x => new { x.UserId, x.Stage });
        builder.HasIndex(x => new { x.UserId, x.NextCheckAt });
    }
}
