using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Zenith.Domain.Entities;

namespace Zenith.Infrastructure.Data.Configurations;

public class QuestionConfiguration : IEntityTypeConfiguration<Question>
{
    public void Configure(EntityTypeBuilder<Question> builder)
    {
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Content).IsRequired();
        builder.Property(x => x.OptionsJson).HasColumnType("nvarchar(max)");
        builder.Property(x => x.Topic).HasMaxLength(64);
        // Index Topic vì WeaknessEngine GroupBy(Topic) dùng rất nhiều
        builder.HasIndex(x => new { x.QuizId, x.Topic });
    }
}