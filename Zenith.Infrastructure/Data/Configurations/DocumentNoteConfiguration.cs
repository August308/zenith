using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Zenith.Domain.Entities;

namespace Zenith.Infrastructure.Data.Configurations;

/// <summary>
/// 🆕 (2026-09-03, đợt 5) Cấu hình bảng ghi chú tài liệu.
/// </summary>
public class DocumentNoteConfiguration : IEntityTypeConfiguration<DocumentNote>
{
    public void Configure(EntityTypeBuilder<DocumentNote> builder)
    {
        builder.HasKey(x => x.Id);

        builder.Property(x => x.SelectedText).IsRequired().HasMaxLength(1000);
        builder.Property(x => x.Content).HasMaxLength(2000);
        builder.Property(x => x.ColorTag).IsRequired().HasMaxLength(16);

        // Chỉ mục cho truy vấn NÓNG NHẤT: trình đọc mở một trang và cần mọi ghi chú của đúng
        // người dùng đó trên đúng tài liệu đó, sắp theo thứ tự đoạn. Ba cột theo đúng thứ tự
        // lọc thì SQL Server dùng được chỉ mục cho cả mệnh đề WHERE lẫn ORDER BY.
        builder.HasIndex(x => new { x.UserId, x.DocumentId, x.ChunkIndex });

        // ⚠️ Xoá tài liệu ⇒ XOÁ LUÔN ghi chú (Cascade), khác hẳn cách xử lý Quiz/Flashcard.
        // Lý do: quiz và flashcard vẫn còn giá trị độc lập sau khi tài liệu biến mất (câu hỏi
        // vẫn ôn được), nên chúng chỉ bị gỡ liên kết. Còn một ghi chú neo vào đoạn số 7 của
        // một tài liệu không còn tồn tại thì không còn nghĩa gì cả — giữ lại chỉ tạo rác mà
        // người dùng không xoá được từ giao diện nào.
        builder.HasOne(x => x.Document)
               .WithMany()
               .HasForeignKey(x => x.DocumentId)
               .OnDelete(DeleteBehavior.Cascade);

        // ⚠️ Quan hệ tới User để NoAction, KHÔNG cascade.
        // Nếu cả hai đường (User→Note và User→Document→Note) đều cascade thì SQL Server từ
        // chối tạo bảng với lỗi "multiple cascade paths" — đây là lỗi lúc chạy migration, và
        // là loại lỗi rất khó đoán nếu chỉ nhìn mã C#.
        builder.HasOne(x => x.User)
               .WithMany()
               .HasForeignKey(x => x.UserId)
               .OnDelete(DeleteBehavior.NoAction);
    }
}
