using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Zenith.Domain.Entities;

namespace Zenith.Infrastructure.Data.Configurations;

/// <summary>🆕 (2026-09-29, đợt 20) Bộ thẻ game Bắn Chữ.</summary>
public class WordPackConfiguration : IEntityTypeConfiguration<WordPack>
{
    public void Configure(EntityTypeBuilder<WordPack> builder)
    {
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Name).IsRequired().HasMaxLength(200);
        builder.Property(x => x.Request).HasMaxLength(500);

        // Truy vấn duy nhất trên bảng này là "các bộ của tôi, mới nhất trước".
        builder.HasIndex(x => new { x.UserId, x.IsActive });

        // Cascade: xoá bộ thì xoá thẻ trong bộ. An toàn vì thẻ không có ý nghĩa nào ngoài bộ
        // chứa nó, và ván chơi cũ đã chép prompt/answer vào MissedJson nên không mất nội dung.
        builder.HasMany(x => x.Items)
               .WithOne(x => x.WordPack!)
               .HasForeignKey(x => x.WordPackId)
               .OnDelete(DeleteBehavior.Cascade);
    }
}

/// <summary>🆕 (2026-09-29, đợt 20) Thẻ trong bộ.</summary>
public class WordPackItemConfiguration : IEntityTypeConfiguration<WordPackItem>
{
    public void Configure(EntityTypeBuilder<WordPackItem> builder)
    {
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Prompt).IsRequired().HasMaxLength(500);

        // 🔧 Giới hạn 50 chứ không 20 dù luật chơi chặn ở 20 (WordShooterRules.MaxAnswerChars).
        //
        // Cột chặt bằng đúng luật là bẫy: siết luật xuống 16 thì không sao, nhưng NỚI lên 24 sẽ
        // đòi một migration nữa, và nếu quên thì SqlException "String or binary data would be
        // truncated" ném ngay lúc lưu bộ — người dùng thấy "sinh bộ thất bại" mà không hiểu vì sao.
        // Cột rộng hơn luật một quãng thì luật đổi tự do, còn phép chặn thật vẫn nằm ở lớp luật.
        builder.Property(x => x.Answer).IsRequired().HasMaxLength(50);
        builder.Property(x => x.Hint).HasMaxLength(200);

        builder.HasIndex(x => new { x.WordPackId, x.OrderIndex });
    }
}

/// <summary>🆕 (2026-09-29, đợt 20) Ván chơi đã kết thúc.</summary>
public class WordShooterRunConfiguration : IEntityTypeConfiguration<WordShooterRun>
{
    public void Configure(EntityTypeBuilder<WordShooterRun> builder)
    {
        builder.HasKey(x => x.Id);

        // Truy vấn: "các ván của tôi, mới nhất trước" (bảng tiến bộ) và "ván này của tôi chứ?"
        builder.HasIndex(x => new { x.UserId, x.CreatedAt });

        // ⚠️ Restrict, KHÔNG Cascade. Xoá một bộ thẻ thì KHÔNG được xoá lịch sử ván chơi — đó là
        // dữ liệu học tập, và người học dọn bộ thẻ cũ không có nghĩa là muốn mất luôn đường tiến
        // bộ của mình. Kéo theo: muốn xoá bộ thì phải ẩn (IsActive = false), đúng như entity
        // WordPack đã thiết kế.
        builder.HasOne(x => x.WordPack)
               .WithMany()
               .HasForeignKey(x => x.WordPackId)
               .OnDelete(DeleteBehavior.Restrict);
    }
}
