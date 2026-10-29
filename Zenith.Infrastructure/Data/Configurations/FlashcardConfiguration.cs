using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Zenith.Domain.Entities;

namespace Zenith.Infrastructure.Data.Configurations;

public class FlashcardConfiguration : IEntityTypeConfiguration<Flashcard>
{
    public void Configure(EntityTypeBuilder<Flashcard> builder)
    {
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Front).IsRequired();
        builder.Property(x => x.Back).IsRequired();
        // Index NextReviewAt — GetDueForReviewAsync dùng WHERE NextReviewAt <= now
        builder.HasIndex(x => new { x.UserId, x.NextReviewAt });
    }
}