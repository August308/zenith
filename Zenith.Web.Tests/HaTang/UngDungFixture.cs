using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Zenith.Application.Common.Interfaces;
using Zenith.Domain.Entities;
using Zenith.Domain.Enums;
using Zenith.Infrastructure.Data;

namespace Zenith.Web.Tests.HaTang;

/// <summary>
/// 🆕 (2026-11-23, đợt 43) MỘT ứng dụng dùng chung cho mọi test (collection fixture).
///
/// Vì sao không dựng riêng cho từng lớp test: mỗi lần dựng tốn vài giây (DI, Razor, lược đồ ~60 bảng) và
/// Program.cs gán Serilog vào Log.Logger tĩnh. Dùng chung thì các test chạy TUẦN TỰ trong một collection —
/// đổi lại, mỗi test tự tạo người dùng mới cho mình (<see cref="NguoiMoiAsync"/>) để không giẫm dữ liệu nhau.
/// </summary>
public class UngDungFixture : IAsyncLifetime
{
    public UngDungFixture() : this(nhomGame: true) { }

    // 🆕 (2026-12-13, đợt 54) Cho lớp con dựng ứng dụng có nhóm game tắt (UngDungTatGameFixture).
    // 🔧 (2026-12-24, đợt 61) mucPhu: null ⇒ theo nhomGame (xem ZenithWebFactory.MucPhu).
    protected UngDungFixture(bool nhomGame, bool? mucPhu = null)
        => Factory = new ZenithWebFactory { NhomGame = nhomGame, MucPhu = mucPhu };

    // 🆕 (2026-12-17, đợt 55) Cho UngDungVnPayFixture dựng ứng dụng có cổng VNPay (khoá thử).
    protected UngDungFixture(Zenith.Application.Features.Tokens.VnPayConfig vnpay)
        => Factory = new ZenithWebFactory { VnPay = vnpay };

    // 🆕 (2026-12-24, đợt 63) Cho UngDungKestrelFixture mở thêm máy chủ Kestrel thật.
    protected UngDungFixture(ZenithWebFactory factory) => Factory = factory;

    public ZenithWebFactory Factory { get; }
    public HttpClient Client { get; private set; } = null!;
    public DuLieuMau Mau { get; private set; } = null!;
    private int _soNguoi;

    public async Task InitializeAsync()
    {
        // Tắt tự chuyển hướng và tự giữ cookie: test cần THẤY mã 302 và tự quyết cookie của từng người.
        Client = Factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false, HandleCookies = false });
        Factory.TaoLuocDo();
        Mau = await DuLieuMau.GieoAsync(Factory.Services);
    }

    public Task DisposeAsync()
    {
        // 🔧 (2026-12-03, đợt 48) Client có thể chưa được tạo: khi ứng dụng KHÔNG khởi động được (vd appsettings.json
        // hỏng cú pháp), InitializeAsync ném trước dòng gán Client. Gọi thẳng Client.Dispose() khi đó ném thêm
        // NullReferenceException — mỗi collection đẻ thêm một dòng "Cleanup Failure" che mất lỗi gốc trong log-test.txt.
        Client?.Dispose();
        Factory.Dispose();
        return Task.CompletedTask;
    }

    public PhienDangNhap DangNhap(User u)
    {
        using var scope = Factory.Services.CreateScope();
        var jwt = scope.ServiceProvider.GetRequiredService<IJwtService>().GenerateAccessToken(u);
        return new PhienDangNhap(Client, u.Id, jwt);
    }

    public PhienDangNhap DangNhapA() => DangNhap(Mau.A);
    public PhienDangNhap DangNhapAdmin() => DangNhap(Mau.Admin);

    /// <summary>Tạo một tài khoản trắng. Mỗi yêu cầu tấn công dùng một tài khoản riêng để không chạm hạn mức rate limit theo user.</summary>
    public async Task<PhienDangNhap> NguoiMoiAsync(UserRole vaiTro = UserRole.Student)
    {
        using var scope = Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var so = Interlocked.Increment(ref _soNguoi);
        var u = new User
        {
            FullName = "Người thử " + so,
            Email = $"nguoi{so}@test.local",
            PasswordHash = "khong-dang-nhap-bang-mat-khau",
            Role = vaiTro,
            RowVersion = new byte[8]
        };
        db.Users.Add(u);
        await db.SaveChangesAsync();
        return DangNhap(u);
    }

    /// <summary>Tài khoản mới có sẵn bộ dữ liệu demo (tài liệu, quiz đã làm, thẻ…) — cho test cần dữ liệu riêng để ghi.</summary>
    public async Task<(PhienDangNhap Phien, Guid TaiLieu, Guid Quiz)> NguoiCoDuLieuDemoAsync()
    {
        var p = await NguoiMoiAsync();
        await GhiCsdlAsync(db => DemoSeeder.SeedAsync(db, p.UserId, DateTime.UtcNow));
        var (taiLieu, quiz) = await DocCsdlAsync(async db => (
            (await db.Documents.FirstAsync(x => x.UserId == p.UserId)).Id,
            (await db.Quizzes.OrderBy(x => x.CreatedAt).FirstAsync(x => x.UserId == p.UserId)).Id));
        return (p, taiLieu, quiz);
    }

    /// <summary>Chạy một thao tác trên DbContext riêng (scope mới) — đọc trạng thái CSDL sau request.</summary>
    public async Task<T> DocCsdlAsync<T>(Func<AppDbContext, Task<T>> doc)
    {
        using var scope = Factory.Services.CreateScope();
        return await doc(scope.ServiceProvider.GetRequiredService<AppDbContext>());
    }

    public async Task GhiCsdlAsync(Func<AppDbContext, Task> ghi)
    {
        using var scope = Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        await ghi(db);
        await db.SaveChangesAsync();
    }
}

[CollectionDefinition(Ten)]
public sealed class UngDungCollection : ICollectionFixture<UngDungFixture>
{
    public const string Ten = "Ứng dụng Zenith chạy trong bộ nhớ";
}

/// <summary>
/// 🆕 (2026-12-13, đợt 54) Một ứng dụng thứ hai, CSDL riêng, nhóm game/động lực TẮT — đúng cấu hình mặc định khi deploy.
/// Tách thành ứng dụng riêng vì công tắc đọc một lần lúc khởi động (hub SignalR được map hay không quyết định ngay khi dựng).
/// </summary>
public sealed class UngDungTatGameFixture : UngDungFixture
{
    public UngDungTatGameFixture() : base(nhomGame: false) { }
}

[CollectionDefinition(Ten)]
public sealed class UngDungTatGameCollection : ICollectionFixture<UngDungTatGameFixture>
{
    public const string Ten = "Ứng dụng Zenith, nhóm game tắt";
}

/// <summary>🆕 (2026-12-24, đợt 61) Nhóm game tắt nhưng mục phụ BẬT — cho các test đợt 54.1 nằm ở trang Lịch học.</summary>
public sealed class UngDungTatGameBatMucPhuFixture : UngDungFixture
{
    public UngDungTatGameBatMucPhuFixture() : base(nhomGame: false, mucPhu: true) { }
}

[CollectionDefinition(Ten)]
public sealed class UngDungTatGameBatMucPhuCollection : ICollectionFixture<UngDungTatGameBatMucPhuFixture>
{
    public const string Ten = "Ứng dụng Zenith, nhóm game tắt, mục phụ bật";
}

/// <summary>🆕 (2026-12-17, đợt 55) Ứng dụng có cổng VNPay cấu hình bằng khoá thử — xem HoiQuyDot55VnPayTests.</summary>
public sealed class UngDungVnPayFixture : UngDungFixture
{
    public static readonly Zenith.Application.Features.Tokens.VnPayConfig Cfg =
        new("ZENITH01", "TESTSECRET1234567890", Zenith.Application.Features.Tokens.VnPayConfig.SandboxUrl);

    public UngDungVnPayFixture() : base(Cfg) { }
}

[CollectionDefinition(Ten)]
public sealed class UngDungVnPayCollection : ICollectionFixture<UngDungVnPayFixture>
{
    public const string Ten = "Ứng dụng Zenith, cổng VNPay khoá thử";
}

/// <summary>🆕 (2026-12-24, đợt 63) Ứng dụng nghe trên Kestrel thật — xem ZenithWebFactory.ChayKestrel.</summary>
public sealed class UngDungKestrelFixture : UngDungFixture
{
    public UngDungKestrelFixture() : base(new ZenithWebFactory { ChayKestrel = true }) { }
}

[CollectionDefinition(Ten)]
public sealed class UngDungKestrelCollection : ICollectionFixture<UngDungKestrelFixture>
{
    public const string Ten = "Ứng dụng Zenith trên Kestrel thật";
}
