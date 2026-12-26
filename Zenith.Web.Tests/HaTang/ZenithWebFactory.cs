using System.Text.RegularExpressions;
using Hangfire;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Zenith.Application.Common;
using Zenith.Application.Common.Interfaces;
using Zenith.Infrastructure.Data;

namespace Zenith.Web.Tests.HaTang;

/// <summary>
/// 🆕 (2026-11-23, đợt 43) Chạy ỨNG DỤNG THẬT (Program.cs, toàn bộ middleware, filter, DI) trong bộ nhớ.
///
/// Chỉ thay những thứ chạm ra ngoài máy:
///  • SQL Server → SQLite in-memory: test không cần cài SQL Server và mỗi lần chạy là một CSDL sạch.
///  • AI, vector, rerank, lưu trữ, email, Hangfire → <see cref="DichVuGia{T}"/>: không gọi mạng, không tốn
///    tiền API, và GHI LẠI mọi lần bị gọi để test IDOR biết dữ liệu của người khác có bị đẩy ra ngoài không.
///  • Bộ đếm truy vấn (<see cref="BoDemTruyVan"/>) gắn vào DbContext để test bắt được N+1.
/// </summary>
public sealed class ZenithWebFactory : WebApplicationFactory<Program>
{
    // Program.cs đọc cấu hình NGAY khi dựng builder (JWT, admin seed, Qdrant…), trước khi ConfigureWebHost
    // kịp chen vào — nên phải đặt bằng biến môi trường từ trước. Chuỗi kết nối trỏ vào cổng 1 (không có gì
    // nghe) để nếu lỡ còn chỗ nào dùng SQL Server thật thì test hỏng ngay thay vì âm thầm ghi vào máy dev.
    static ZenithWebFactory()
    {
        Environment.SetEnvironmentVariable("ConnectionStrings__DefaultConnection", "Server=127.0.0.1,1;Database=khong-dung;User Id=x;Password=y;Connect Timeout=1");
        Environment.SetEnvironmentVariable("Jwt__Secret", "khoa-bi-mat-chi-dung-cho-integration-test-0123456789");
        Environment.SetEnvironmentVariable("Jwt__Issuer", "Zenith");
        Environment.SetEnvironmentVariable("Jwt__Audience", "ZenithUsers");
        Environment.SetEnvironmentVariable("Jwt__ExpiryMinutes", "600");
        Environment.SetEnvironmentVariable("Admin__Email", "admin@test.local");
        Environment.SetEnvironmentVariable("Admin__Password", "Test@123456789");
        Environment.SetEnvironmentVariable("Qdrant__Host", "127.0.0.1");
        Environment.SetEnvironmentVariable("Qdrant__Port", "1");
    }

    /// <summary>
    /// 🆕 (2026-12-13, đợt 54) Bật/tắt nhóm game/động lực cho ứng dụng thử. Mặc định BẬT: phần lớn bộ test (phân quyền mọi
    /// trang, CSRF mọi POST, IDOR mọi action) phải chạm được cả /duel, /wordshooter, /leaderboard. Ứng dụng có nhóm game TẮT
    /// — đúng như bản deploy — dựng riêng qua <see cref="UngDungTatGameFixture"/>.
    /// </summary>
    public bool NhomGame { get; init; } = true;

    /// <summary>
    /// 🆕 (2026-12-24, đợt 61) Nhóm mục phụ (Features:Extras). Null ⇒ đi theo <see cref="NhomGame"/>: ứng dụng thử chính bật cả hai
    /// để quét được mọi trang, ứng dụng "như bản deploy" tắt cả hai.
    /// </summary>
    public bool? MucPhu { get; init; }

    /// <summary>
    /// 🆕 (2026-12-17, đợt 55) Cổng VNPay của ứng dụng thử. Mặc định null ⇒ giữ cấu hình thật của Program.cs (không có
    /// khoá ⇒ thanh toán mô phỏng). <see cref="UngDungVnPayFixture"/> đặt một khoá thử để đi trọn luồng ký → IPN → cộng token.
    /// </summary>
    public Zenith.Application.Features.Tokens.VnPayConfig? VnPay { get; init; }

    /// <summary>
    /// 🆕 (2026-12-24, đợt 63) Mở thêm một máy chủ Kestrel THẬT (cổng ngẫu nhiên trên 127.0.0.1) chạy cùng cấu hình và cùng CSDL thử.
    /// Cần cho thứ TestServer không có: giới hạn dung lượng yêu cầu — TestServer bỏ qua [RequestSizeLimit] nên lỗi "tệp quá lớn" không
    /// bao giờ lộ ra ở đó.
    /// </summary>
    public bool ChayKestrel { get; init; }
    public Uri? DiaChiKestrel { get; private set; }
    private IHost? _mayKestrel;

    protected override IHost CreateHost(IHostBuilder builder)
    {
        if (!ChayKestrel) return base.CreateHost(builder);
        // 🔧 (2026-12-24, đợt 64) Máy thứ nhất phải chạy XONG phần khởi động rồi mới dựng máy thứ hai — xem ChayToiKhiSanSang.
        var mayThu = builder.Build();
        ChayToiKhiSanSang(mayThu);
        builder.ConfigureWebHost(w => w.UseKestrel(o => o.Listen(System.Net.IPAddress.Loopback, 0)));
        _mayKestrel = builder.Build();
        ChayToiKhiSanSang(_mayKestrel);
        DiaChiKestrel = new Uri(_mayKestrel.Services.GetRequiredService<Microsoft.AspNetCore.Hosting.Server.IServer>().Features
            .Get<Microsoft.AspNetCore.Hosting.Server.Features.IServerAddressesFeature>()!.Addresses.Last());
        return mayThu;
    }

    /// <summary>
    /// 🆕 (2026-12-24, đợt 64) Khởi động một máy và chờ tới khi Program.cs đi tới app.Run().
    ///
    /// Vì sao không chỉ gọi Start(): hai máy dựng từ CÙNG một builder dùng chung một cờ "đã chạy" bên trong WebApplicationFactory, nên Start()
    /// của máy thứ hai trả về ngay dù máy đó còn đang gieo tài khoản Admin. Khi ấy hai luồng cùng động vào MỘT SqliteConnection: EF Core
    /// đăng ký các hàm ef_* vào Dictionary thường của kết nối, còn KetNoi.Open() đang duyệt chính Dictionary đó ⇒ NullReferenceException
    /// trong SQLitePCL. Lỗi chỉ thỉnh thoảng mới trúng: máy August đỏ 1/284 lúc 19:07 ngày 24/12, lần đẩy đó phải dừng.
    /// </summary>
    private static void ChayToiKhiSanSang(IHost may)
    {
        may.Start();
        var daChay = may.Services.GetRequiredService<IHostApplicationLifetime>().ApplicationStarted;
        if (!daChay.WaitHandle.WaitOne(TimeSpan.FromMinutes(2)))
            throw new TimeoutException("Ứng dụng thử không khởi động xong trong 2 phút.");
    }

    public SqliteConnection KetNoi { get; } = new("DataSource=:memory:");
    public BoDemTruyVan BoDem { get; } = new();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Development");
        builder.ConfigureServices(s =>
        {
            s.RemoveAll<DbContextOptions<AppDbContext>>();
            s.RemoveAll<AppDbContext>();
            s.AddDbContext<AppDbContext>(o => o.UseSqlite(KetNoi).AddInterceptors(BoDem));

            // Hangfire server, máy đồng bộ… là IHostedService: bỏ hết để test không chạy việc nền ngoài ý muốn.
            foreach (var hs in s.Where(x => x.ServiceType == typeof(IHostedService)).ToList()) s.Remove(hs);
            s.RemoveAll<JobStorage>(); s.AddSingleton<JobStorage>(new KhoViecGia());
            // Program gọi AddHangfire(cfg => cfg.UseSqlServerStorage(...)): hành động cấu hình đó chạy khi UseHangfireDashboard
            // lấy IGlobalConfiguration ⇒ dựng SqlServerStorage, tự cài lược đồ, thử kết nối SQL Server 3 lần rồi ghi cảnh báo.
            // Không làm test sai nhưng làm nhật ký đầy SqlException (dễ che mất lỗi thật) và tốn thời gian chờ. Thay bằng cấu
            // hình chỉ trỏ tới kho việc giả.
            s.RemoveAll<IGlobalConfiguration>();
            s.AddSingleton<IGlobalConfiguration>(sp => GlobalConfiguration.Configuration.UseStorage(sp.GetRequiredService<JobStorage>()));

            s.RemoveAll<IAiService>(); s.AddScoped(_ => DichVuGia<IAiService>.Tao());
            s.RemoveAll<IVectorService>(); s.AddScoped(_ => DichVuGia<IVectorService>.Tao());
            s.RemoveAll<IRerankService>(); s.AddScoped(_ => DichVuGia<IRerankService>.Tao());
            s.RemoveAll<IStorageService>(); s.AddScoped(_ => DichVuGia<IStorageService>.Tao());
            s.RemoveAll<IEmailService>(); s.AddScoped(_ => DichVuGia<IEmailService>.Tao());
            s.RemoveAll<IBackgroundJobService>(); s.AddScoped(_ => DichVuGia<IBackgroundJobService>.Tao());

            s.AddSingleton<IStartupFilter, GanIpThuNghiem>();
            // 🆕 (2026-12-24, đợt 63) Ghi lại "ai trả token" nhìn từ BÊN TRONG action — xem GhiNguoiTraVi.
            s.Configure<Microsoft.AspNetCore.Mvc.MvcOptions>(o => o.Filters.Add(new GhiNguoiTraVi()));

            // Thay công tắc đọc từ cấu hình bằng giá trị của ứng dụng thử này. Program.cs lấy FeatureFlags từ DI SAU khi Build
            // (map hub, lịch job), nên thay ở đây là đủ — không cần biến môi trường dùng chung cho cả tiến trình.
            s.RemoveAll<FeatureFlags>(); s.AddSingleton(new FeatureFlags(NhomGame, MucPhu ?? NhomGame));

            if (VnPay != null)
            {
                s.RemoveAll<Zenith.Application.Features.Tokens.VnPayConfig>();
                s.AddSingleton(VnPay);
            }
        });
    }

    /// <summary>
    /// Dựng lược đồ trên SQLite. Không dùng EnsureCreated vì model khai báo kiểu cột riêng của SQL Server
    /// (nvarchar(max), datetime2) — lấy script rồi đổi các kiểu đó sang TEXT, phần còn lại SQLite chấp nhận.
    /// </summary>
    public void TaoLuocDo()
    {
        if (KetNoi.State != System.Data.ConnectionState.Open) KetNoi.Open();
        using var scope = Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var kichBan = db.Database.GenerateCreateScript();
        kichBan = Regex.Replace(kichBan, @"n?varchar\((max|\d+)\)", "TEXT", RegexOptions.IgnoreCase);
        kichBan = Regex.Replace(kichBan, @"datetime2(\(\d+\))?", "TEXT", RegexOptions.IgnoreCase);
        using var lenh = KetNoi.CreateCommand();
        lenh.CommandText = kichBan;
        lenh.ExecuteNonQuery();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) _mayKestrel?.Dispose();
        base.Dispose(disposing);
        if (disposing) KetNoi.Dispose();
    }
}

/// <summary>
/// TestServer để trống địa chỉ IP nên mọi request vô danh rơi chung một ô rate limit ("unknown") và sau vài
/// chục request sẽ nhận 429 — che mất việc action có thật sự đòi đăng nhập hay không. Cho test tự đặt IP qua
/// tiêu đề X-Test-Ip để mỗi request vô danh có ô riêng. Chỉ tồn tại trong test, app thật không có bộ lọc này.
/// </summary>
internal sealed class GanIpThuNghiem : IStartupFilter
{
    public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
    {
        app.Use((ctx, tiep) =>
        {
            if (ctx.Request.Headers.TryGetValue("X-Test-Ip", out var ip) && System.Net.IPAddress.TryParse(ip, out var diaChi))
                ctx.Connection.RemoteIpAddress = diaChi;
            return tiep();
        });
        next(app);
    };
}

/// <summary>
/// 🆕 (2026-12-24, đợt 63) Bộ lọc chạy SÁT action nhất (Order lớn nhất, sau OnActionExecutionAsync của ZenithControllerBase):
/// thứ nó thấy ở AiBilling.Current là đúng thứ dịch vụ AI sẽ thấy khi action chạy. Test chỉ gọi thẳng TokenUsageRecorder với người
/// trả đặt bằng tay (đợt 55) không thấy được việc người trả bị xoá TRƯỚC khi action chạy — đó là lỗi ví token ở báo cáo kiểm thử.
/// </summary>
internal sealed class GhiNguoiTraVi : Microsoft.AspNetCore.Mvc.Filters.IAsyncActionFilter, Microsoft.AspNetCore.Mvc.Filters.IOrderedFilter
{
    public int Order => int.MaxValue;

    private static readonly System.Collections.Concurrent.ConcurrentQueue<(Guid? NguoiTra, string? ChucNang, string Action)> Ds = new();
    public static int SoLan => Ds.Count;
    public static IReadOnlyList<(Guid? NguoiTra, string? ChucNang, string Action)> TuLan(int batDau) => Ds.Skip(batDau).ToList();

    public Task OnActionExecutionAsync(Microsoft.AspNetCore.Mvc.Filters.ActionExecutingContext context, Microsoft.AspNetCore.Mvc.Filters.ActionExecutionDelegate next)
    {
        var cad = context.ActionDescriptor as Microsoft.AspNetCore.Mvc.Controllers.ControllerActionDescriptor;
        Ds.Enqueue((AiBilling.Current?.UserId, AiBilling.Current?.Feature, $"{cad?.ControllerName}.{cad?.ActionName}"));
        return next();
    }
}

/// <summary>Hangfire cần một JobStorage để dựng dashboard; test không chạy việc nền nên kho này không làm gì.</summary>
internal sealed class KhoViecGia : JobStorage
{
    public override Hangfire.Storage.IMonitoringApi GetMonitoringApi() => throw new NotSupportedException("Không có Hangfire trong integration test.");
    public override Hangfire.Storage.IStorageConnection GetConnection() => throw new NotSupportedException("Không có Hangfire trong integration test.");
}
