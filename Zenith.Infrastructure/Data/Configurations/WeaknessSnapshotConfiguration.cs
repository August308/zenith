using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Zenith.Domain.Entities;

namespace Zenith.Infrastructure.Data.Configurations;

public class WeaknessSnapshotConfiguration : IEntityTypeConfiguration<WeaknessSnapshot>
{
    public void Configure(EntityTypeBuilder<WeaknessSnapshot> builder)
    {
        builder.HasKey(x => x.Id);
        builder.Property(x => x.WeakTopicsJson).HasColumnType("nvarchar(max)");
        builder.Property(x => x.TopicScoresJson).HasColumnType("nvarchar(max)");
        builder.Property(x => x.SuggestionsJson).HasColumnType("nvarchar(max)");
        builder.Property(x => x.PatternsDetectedJson).HasColumnType("nvarchar(max)");
        builder.Property(x => x.RiskLevel).HasConversion<int>();
        // Lấy snapshot mới nhất của user → index
        builder.HasIndex(x => new { x.UserId, x.SnapshotDate });
    }
}