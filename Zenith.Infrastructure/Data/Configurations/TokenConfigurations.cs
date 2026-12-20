using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Zenith.Domain.Entities;

namespace Zenith.Infrastructure.Data.Configurations;

/// <summary>
/// 🆕 (2026-12-17, đợt 55) Bảng TokenWallets — một dòng mỗi người dùng, khoá chính = mã người dùng.
/// </summary>
public class TokenWalletConfiguration : IEntityTypeConfiguration<TokenWallet>
{
    public void Configure(EntityTypeBuilder<TokenWallet> builder)
    {
        builder.HasKey(x => x.Id);
        // Id do Zenith gán (= User.Id), không để cơ sở dữ liệu tự sinh.
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.Ignore(x => x.UserId);
        builder.Property(x => x.Version).IsConcurrencyToken();

        // Khoá ngoại từ chính khoá chính sang Users: ví không thể tồn tại cho một người dùng không có thật, và (nếu sau
        // này có xoá tài khoản) ví đi theo người dùng. Chỉ một đường Users → TokenWallets nên CASCADE không vướng lỗi
        // "multiple cascade paths".
        builder.HasOne<User>().WithOne().HasForeignKey<TokenWallet>(x => x.Id).OnDelete(DeleteBehavior.Cascade);
    }
}

/// <summary>🆕 (2026-12-17, đợt 55) Bảng TokenUsageLogs — truy vấn duy nhất là "của người này, từ mốc này".</summary>
public class TokenUsageLogConfiguration : IEntityTypeConfiguration<TokenUsageLog>
{
    public void Configure(EntityTypeBuilder<TokenUsageLog> builder)
    {
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Feature).IsRequired().HasMaxLength(40);
        builder.HasIndex(x => new { x.UserId, x.CreatedAt });
        // Trang quản trị tính tổng cả hệ thống theo ngày/tuần — chỉ mục theo thời gian để không quét cả bảng.
        builder.HasIndex(x => x.CreatedAt);
        builder.HasOne<User>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
    }
}

/// <summary>🆕 (2026-12-17, đợt 55) Bảng TokenTopUpOrders.</summary>
public class TokenTopUpOrderConfiguration : IEntityTypeConfiguration<TokenTopUpOrder>
{
    public void Configure(EntityTypeBuilder<TokenTopUpOrder> builder)
    {
        builder.HasKey(x => x.Id);
        builder.Property(x => x.TxnRef).IsRequired().HasMaxLength(32);
        // Duy nhất: IPN tra đơn bằng mã này; hai đơn trùng mã thì không biết cộng token cho ai.
        builder.HasIndex(x => x.TxnRef).IsUnique();
        builder.Property(x => x.PackageCode).IsRequired().HasMaxLength(20);
        builder.Property(x => x.Provider).IsRequired().HasMaxLength(16);
        builder.Property(x => x.ProviderTransactionNo).HasMaxLength(40);
        builder.Property(x => x.BankCode).HasMaxLength(20);
        builder.Property(x => x.ResponseCode).HasMaxLength(8);
        builder.Property(x => x.Note).HasMaxLength(200);
        // Xem chú thích lớp TokenTopUpOrder: chặn cộng token hai lần khi IPN và trang quay về tới cùng lúc.
        builder.Property(x => x.Status).IsConcurrencyToken();
        builder.HasIndex(x => new { x.UserId, x.CreatedAt });
        builder.HasOne<User>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
    }
}
