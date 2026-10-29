using Hangfire;
using Hangfire.SqlServer;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.DataProtection;   // 🆕 (2026-10-29, đợt 33) SetApplicationName — khoá Data Protection trong CSDL
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using Serilog;
using System.Text;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.RateLimiting;
using Zenith.Application.Common.Interfaces;
using Zenith.Application.Features.Analysis.Queries;
using Zenith.Application.Features.Auth.Commands;
using Zenith.Application.Features.Quizzes.Queries;
using Zenith.Application.Features.Flashcards.Queries;
using Zenith.Application.Features.Chat;          // 🆕 (2026-09-01) RagRetrievalService
using Zenith.Application.Features.Chat.Queries;
using Zenith.Application.Features.Chat.Commands;
using Zenith.Application.Features.Profile.Queries;
using Zenith.Application.Features.Profile.Commands;
using Zenith.Application.Features.Dashboard.Queries;
using Zenith.Application.Features.Documents.Commands;
using Zenith.Application.Features.Documents.Queries;
using Zenith.Application.Features.Leaderboard.Queries;
using Zenith.Application.Features.Flashcards.Commands;
using Zenith.Application.Features.Quizzes.Commands;
using Zenith.Application.Features.Search.Queries;
using Zenith.Domain.Interfaces;
using Zenith.Infrastructure.Data;
using Zenith.Infrastructure.Identity;
using Zenith.Infrastructure.Repositories;
using Zenith.Infrastructure.Services.AI;
using Zenith.Infrastructure.Services.Background;
using Zenith.Infrastructure.Services.Documents;
using Zenith.Infrastructure.Services.Email;
using Zenith.Infrastructure.Services.Health;
using Zenith.Infrastructure.Services.Notification;
using Zenith.Infrastructure.Services.Notification.Hubs;
using Zenith.Infrastructure.Services.Storage;
using Zenith.Web.Middleware;

// ─────────────────────────────────────────────────────────────
// SERILOG CONFIG ♻️ Copy từ EduRAG Program.cs
// ─────────────────────────────────────────────────────────────
// 🔧 (2026-09-03) ĐÃ BỎ System.Environment.SetEnvironmentVariable("TZ", "Asia/Ho_Chi_Minh").
// Dòng đó KHÔNG có tác dụng: trên Linux, .NET đọc múi giờ hệ thống một lần rồi cache vào
// TimeZoneInfo.Local, và đặt biến TZ sau khi tiến trình đã khởi động thì không ai gọi
// tzset() để nạp lại. Nó chỉ tạo cảm giác an tâm giả trong khi DateTime.Now vẫn là giờ UTC.
// Chỗ nào thật sự cần giờ Việt Nam thì dùng Zenith.Application.Common.VietnamTime — tường
// minh, tự kiểm được, và có bản dự phòng +07:00 khi máy không có dữ liệu múi giờ.

// 🔧 (2026-10-29, đợt 33) Ghi tệp nhật ký CHỈ khi KHÔNG chạy trong container (xem cuối khối).
var cauHinhNhatKy = new LoggerConfiguration()
    .MinimumLevel.Information()
    .MinimumLevel.Override("Microsoft", Serilog.Events.LogEventLevel.Warning)
    // 🔧 (2026-09-01) MỞ LẠI riêng Microsoft.Hosting.Lifetime.
    //
    // Dòng override "Microsoft" ở trên nuốt luôn thông báo quan trọng nhất lúc khởi động:
    //     Now listening on: https://localhost:7107
    //     Now listening on: http://localhost:5221
    // Thiếu nó thì không có cách nào biết app đang lắng nghe ở ĐÂU. Đã gây ra một lần chẩn
    // đoán nhầm thật: `dotnet run` (không kèm --launch-profile) lấy profile ĐẦU TIÊN trong
    // launchSettings.json, hồi đó là "http" → cổng 5221; trình duyệt mở 7107 nên không kết
    // nối được, và service worker của PWA đúng theo thiết kế đã hiện trang "Bạn đang ngoại
    // tuyến" — trông y như app chết, trong khi app vẫn chạy ngon lành ở cổng bên cạnh.
    // Lifetime chỉ ghi vài dòng lúc khởi động và lúc tắt, không hề gây ồn.
    .MinimumLevel.Override("Microsoft.Hosting.Lifetime", Serilog.Events.LogEventLevel.Information)
    .MinimumLevel.Override("Hangfire", Serilog.Events.LogEventLevel.Warning)
    .Enrich.FromLogContext()
    .WriteTo.Console();

// Trong container (Render, Docker): ổ đĩa là TẠM — mất sạch mỗi lần deploy/khởi động lại, nên tệp Logs/ chỉ tốn chỗ mà
// không ai đọc được; tiến trình chạy bằng tài khoản không phải root còn có thể không được ghi vào thư mục ứng dụng.
// Nhật ký ra màn hình (Console) là thứ Render thu và hiện ở tab Logs. DOTNET_RUNNING_IN_CONTAINER do chính image .NET
// chính thức đặt sẵn = true — máy Windows của August không có biến này nên vẫn ghi Logs/zenith-*.log như cũ.
if (!string.Equals(Environment.GetEnvironmentVariable("DOTNET_RUNNING_IN_CONTAINER"), "true", StringComparison.OrdinalIgnoreCase))
{
    cauHinhNhatKy = cauHinhNhatKy.WriteTo.File(
        path: "Logs/zenith-.log",
        rollingInterval: RollingInterval.Day,
        outputTemplate: "{Timestamp:yyyy-MM-dd HH:mm:ss.fff zzz} [{Level:u3}] {Message:lj}{NewLine}{Exception}"
    );
}
Log.Logger = cauHinhNhatKy.CreateLogger();

var builder = WebApplication.CreateBuilder(args);

// 🆕 (2026-09-11, đợt 10) Tài khoản Admin đầu tiên nằm ở tệp RIÊNG appsettings.Admin.json
// (optional: không có tệp thì bỏ qua). Tách khỏi appsettings.json vì tệp đó giữ khoá API thật
// và theo quy tắc bàn giao KHÔNG BAO GIỜ được ghi đè; tệp Admin cũng nằm trong .gitignore.
builder.Configuration.AddJsonFile("appsettings.Admin.json", optional: true, reloadOnChange: false);
builder.Host.UseSerilog(); // ♻️ EduRAG

// ─────────────────────────────────────────────────────────────
// MVC + SIGNALR
// ─────────────────────────────────────────────────────────────
builder.Services.AddControllersWithViews();

// 🆕 (2026-10-27, đợt 32) NÉN TỆP TĨNH (Brotli trước, Gzip dự phòng).
// Vì sao: trước đợt này zenith-ui.css (~270 KB, nhiều chú thích tiếng Việt) và zenith.js (~150 KB) đi nguyên trạng
// tới trình duyệt — lần mở đầu tiên tải ~440 KB chỉ riêng hai tệp. Nén lúc gửi còn khoảng 1/5 (đo bằng gzip -9: CSS
// 268 KB → 54 KB, JS 151 KB → 46 KB; Brotli còn nhỏ hơn).
// ⚠️ CHỈ nén CSS/JS/SVG/manifest — KHÔNG nén text/html hay application/json. Lý do bảo mật (BREACH): trang HTML chứa
// token chống CSRF và có thể phản chiếu dữ liệu người dùng; nén trên HTTPS các phản hồi như vậy cho phép kẻ tấn công
// đoán dần bí mật qua độ dài gói. Tệp tĩnh không chứa bí mật nên nén an toàn (EnableForHttps = true chỉ áp cho
// danh sách MimeTypes bên dưới). Mức Fastest: nén mỗi lần gửi, mức cao hơn tốn CPU máy chủ mà chỉ bớt thêm vài KB —
// và nhờ Cache-Control "immutable" (UseStaticFiles bên dưới) mỗi trình duyệt chỉ tải một lần cho mỗi phiên bản tệp.
builder.Services.AddResponseCompression(o =>
{
    o.EnableForHttps = true;
    o.Providers.Add<Microsoft.AspNetCore.ResponseCompression.BrotliCompressionProvider>();
    o.Providers.Add<Microsoft.AspNetCore.ResponseCompression.GzipCompressionProvider>();
    o.MimeTypes = new[] { "text/css", "application/javascript", "text/javascript", "image/svg+xml", "application/manifest+json" };
});
builder.Services.Configure<Microsoft.AspNetCore.ResponseCompression.BrotliCompressionProviderOptions>(o => o.Level = System.IO.Compression.CompressionLevel.Fastest);
builder.Services.Configure<Microsoft.AspNetCore.ResponseCompression.GzipCompressionProviderOptions>(o => o.Level = System.IO.Compression.CompressionLevel.Fastest);
builder.Services.AddSignalR(options =>
{
    // 🔧 (2026-10-04, đợt 22) Chỉ bật chi tiết lỗi ở máy phát triển. Bật cứng `true` thì ngoài
    // máy dev, một ngoại lệ trong hub gửi nguyên thông báo của nó (tên bảng, câu SQL, đường dẫn
    // tệp) về trình duyệt của bất kỳ ai đang nối — trong khi GlobalExceptionMiddleware cẩn thận
    // chỉ nói "Lỗi hệ thống" cho đúng loại lỗi đó ở phía HTTP.
    options.EnableDetailedErrors = builder.Environment.IsDevelopment();
    options.KeepAliveInterval = TimeSpan.FromSeconds(15);
    options.ClientTimeoutInterval = TimeSpan.FromSeconds(30);
});
builder.Services.AddMemoryCache();             // ♻️ EduRAG
// 🔧 (2026-10-04, đợt 22) ĐÃ BỎ AddResponseCaching + UseResponseCaching: không action nào mang
// [ResponseCache] nên middleware đó chạy cho mọi request mà không bao giờ đệm được gì. Và với
// một ứng dụng mà gần như mọi trang đều là dữ liệu riêng của từng người, bật nó lên thật là một
// rủi ro (trang của người này trả cho người kia) chứ không phải một tối ưu.
builder.Services.AddHttpContextAccessor();

// ─────────────────────────────────────────────────────────────
// DATABASE — EF Core + SQL Server
// ─────────────────────────────────────────────────────────────
// 🔧 (2026-10-29, đợt 33) Thử lại khi lỗi THOÁNG QUA (EnableRetryOnFailure).
// Azure SQL bản miễn phí tự TẠM DỪNG sau 15 phút không ai dùng; lần kết nối đầu sau đó nhận lỗi 40613 ("cơ sở dữ liệu
// chưa sẵn sàng") trong lúc nó thức dậy (~30–60 giây). Không thử lại thì đúng người đầu tiên mở trang nhận lỗi 500,
// và lần di chuyển cấu trúc lúc khởi động (Database:AutoMigrate) làm sập cả tiến trình. 6 lần, chờ tăng dần tới 30 giây
// ⇒ chịu được khoảng hai phút thức dậy. An toàn với dự án này vì không nơi nào mở giao dịch tay (BeginTransaction) —
// thứ mà chiến lược thử lại của EF không cho dùng chung.
builder.Services.AddDbContext<AppDbContext>(options =>
    options.UseSqlServer(
        builder.Configuration.GetConnectionString("DefaultConnection"),
        sql => sql.CommandTimeout(60)
                  .EnableRetryOnFailure(maxRetryCount: 6, maxRetryDelay: TimeSpan.FromSeconds(30), errorNumbersToAdd: null)
    ));

// 🆕 (2026-10-29, đợt 33) KHOÁ DATA PROTECTION nằm trong CSDL khi bật "DataProtection:PersistToDatabase".
// ASP.NET Core dùng các khoá này để ký token chống CSRF trong mọi biểu mẫu và mã hoá cookie TempData (dải thông báo).
// Mặc định chúng nằm trong thư mục người dùng — trên Windows của August thì sống mãi, nhưng trong container của Render
// thì MẤT mỗi lần deploy/khởi động lại (gói miễn phí còn ngủ sau 15 phút). Khoá mới ⇒ mọi trang đang mở trở thành
// "token không hợp lệ" (lỗi 400 khi bấm nộp) và thông báo đang chờ biến mất. Ghi khoá vào CSDL thì sống qua mọi lần
// khởi động. Tắt mặc định để máy cá nhân giữ nguyên hành vi cũ. Xem SqlDataProtectionKeyRepository.
if (string.Equals(builder.Configuration["DataProtection:PersistToDatabase"], "true", StringComparison.OrdinalIgnoreCase))
{
    var chuoiKetNoi = builder.Configuration.GetConnectionString("DefaultConnection")
        ?? throw new InvalidOperationException("DataProtection:PersistToDatabase = true nhưng thiếu ConnectionStrings:DefaultConnection");
    builder.Services.AddDataProtection().SetApplicationName("Zenith");
    builder.Services.Configure<Microsoft.AspNetCore.DataProtection.KeyManagement.KeyManagementOptions>(o =>
        o.XmlRepository = new SqlDataProtectionKeyRepository(chuoiKetNoi));
}

// ─────────────────────────────────────────────────────────────
// JWT AUTHENTICATION 🆕 (EduRAG dùng Cookie Session)
// ─────────────────────────────────────────────────────────────

// 🆕 (2026-09-20, đợt 17) CHẶN KHỞI ĐỘNG nếu khoá ký còn là chuỗi mẫu.
//
// ━━ VÌ SAO PHẢI LÀ LỖI CHẾT CHỨ KHÔNG PHẢI CẢNH BÁO ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
// Khoá này ký mọi thẻ đăng nhập. Ai đọc được nó thì tự ký được một thẻ ghi vai trò Admin và
// đăng nhập với quyền cao nhất — không cần mật khẩu của ai cả. Mà chuỗi mẫu thì nằm ngay
// trong mã nguồn nộp kèm, tức là mọi người cầm bài nộp đều có nó.
//
// Cảnh báo trong nhật ký là vô dụng ở đúng tình huống cần: nhật ký lúc khởi động cuộn qua
// rất nhanh và không ai đọc. Chỉ có việc không chạy được mới buộc người ta xử lý.
//
// Chỉ chặn ngoài môi trường Development: máy phát triển cần chạy được ngay sau khi tải mã về,
// và ở đó khoá yếu không gây hại vì không ai ngoài máy đó truy cập tới.
{
    var khoaKy = builder.Configuration["Jwt:Secret"];

    // Danh sách chuỗi mẫu từng xuất hiện trong dự án. Giữ nguyên cả những chuỗi đã bỏ: bản
    // sao lưu cũ hoặc một máy đồng đội vẫn có thể còn chúng.
    var mauCu = new[]
    {
        "ZenithSuperSecretKey2026MustBe32Chars!!",
        "CHANGE_ME",
        "your-secret-key-here"
    };

    if (!builder.Environment.IsDevelopment())
    {
        if (string.IsNullOrWhiteSpace(khoaKy))
            throw new InvalidOperationException(
                "Jwt:Secret chưa cấu hình. Đặt bằng: dotnet user-secrets set \"Jwt:Secret\" \"<chuỗi ngẫu nhiên ≥32 ký tự>\"");

        if (mauCu.Contains(khoaKy, StringComparer.Ordinal))
            throw new InvalidOperationException(
                "Jwt:Secret vẫn là chuỗi MẪU có trong mã nguồn — ai cầm bài nộp cũng tự ký được thẻ Admin. " +
                "Đổi trước khi chạy ngoài máy phát triển: dotnet user-secrets set \"Jwt:Secret\" \"<chuỗi ngẫu nhiên ≥32 ký tự>\"");

        // 32 byte là độ dài tối thiểu cho HMAC-SHA256; ngắn hơn thì thư viện ném lỗi khó hiểu
        // ở tận lúc ký thẻ đầu tiên, tức là khi người dùng đầu tiên đăng nhập chứ không phải
        // lúc khởi động. Bắt ngay ở đây để lỗi xuất hiện đúng chỗ người ta sửa được.
        if (Encoding.UTF8.GetByteCount(khoaKy) < 32)
            throw new InvalidOperationException(
                $"Jwt:Secret chỉ dài {Encoding.UTF8.GetByteCount(khoaKy)} byte, cần ít nhất 32 byte cho HMAC-SHA256.");
    }
}

builder.Services.AddAuthentication(options =>
{
    options.DefaultAuthenticateScheme = JwtBearerDefaults.AuthenticationScheme;
    options.DefaultChallengeScheme = JwtBearerDefaults.AuthenticationScheme;
})
.AddJwtBearer(options =>
{
    options.TokenValidationParameters = new TokenValidationParameters
    {
        ValidateIssuer = true,
        ValidateAudience = true,
        ValidateLifetime = true,
        ValidateIssuerSigningKey = true,
        ValidIssuer = builder.Configuration["Jwt:Issuer"],
        ValidAudience = builder.Configuration["Jwt:Audience"],
        IssuerSigningKey = new SymmetricSecurityKey(
            Encoding.UTF8.GetBytes(builder.Configuration["Jwt:Secret"]
                ?? throw new InvalidOperationException("Jwt:Secret chưa cấu hình"))),
        ClockSkew = TimeSpan.Zero
    };
    // Đọc JWT từ cookie (JwtCookieMiddleware set Authorization header trước)
    options.Events = new JwtBearerEvents
    {
        // 🔧 (2026-09-07, đợt 7) VIẾT LẠI HOÀN TOÀN. Bản cũ có HAI lỗi độc lập, cả hai
        // đều im lặng và cả hai đều làm hỏng trải nghiệm ở đúng lúc người dùng dễ bực nhất.
        //
        // ━━ LỖI ①: PHÂN LOẠI YÊU CẦU BẰNG ĐƯỜNG DẪN "/api" ━━━━━━━━━━━━━━━━━━━━━━━━
        // Dự án này KHÔNG có endpoint nào nằm dưới /api. Mọi endpoint trả JSON đều là
        // /chat/send, /chat/stream, /chat/suggestions, /flashcard/rate, /search/query.
        // Nên điều kiện trên LUÔN đúng, và một token hết hạn khiến lời gọi fetch nhận
        // chuyển hướng 302 về trang đăng nhập. fetch mặc định ĐI THEO chuyển hướng, nên
        // JavaScript nhận HTTP 200 kèm một trang HTML. Nó qua được `if (!response.ok)`,
        // rồi `response.json()` ném vì gặp "<!DOCTYPE", và khối catch hiện
        // "❌ Không thể kết nối. Thử lại sau." — người dùng bị đăng xuất nhưng được báo
        // là lỗi mạng, và bấm thử lại bao nhiêu lần cũng không bao giờ thành công.
        //
        // Cách đúng là hỏi CHÍNH YÊU CẦU muốn gì (Accept / X-Requested-With), không đoán
        // theo hình dạng đường dẫn. Trả 401 cho lời gọi nền để JavaScript xử lý được.
        //
        // ━━ LỖI ②: VỨT MẤT ĐƯỜNG DẪN NGƯỜI DÙNG ĐANG MUỐN VÀO ━━━━━━━━━━━━━━━━━━━━━
        // Chuyển hướng tới "/auth/login" trần. AuthController.Login ĐÃ nhận returnUrl và
        // đã kiểm Url.IsLocalUrl tử tế — nhưng không ai truyền vào. Hệ quả: mở một liên
        // kết được chia sẻ tới /document/read/{id}, hoặc hết phiên giữa lúc làm bài, đều
        // bị ném về Bảng điều khiển và mất trang đang cần. Cookie đặt SameSite=Strict nên
        // MỌI lần vào từ ngoài (email, tin nhắn) đều đi qua đúng nhánh này.
        OnChallenge = context =>
        {
            var req = context.Request;

            // "Trình duyệt đang điều hướng trang" hay "JavaScript đang gọi nền"?
            // fetch() của dự án gửi X-Requested-With: fetch (xem zenith.js), còn điều
            // hướng thật luôn kèm Accept: text/html.
            var laGoiNen = req.Headers["X-Requested-With"] == "fetch"
                           || !req.Headers["Accept"].ToString().Contains("text/html");

            if (laGoiNen) return Task.CompletedTask;   // để nguyên 401 cho JavaScript

            context.HandleResponse();

            // Giữ lại cả đường dẫn lẫn chuỗi truy vấn. EscapeDataString là bắt buộc:
            // thiếu nó thì một URL có sẵn "?" hoặc "&" sẽ tự cắt returnUrl làm đôi.
            var dichDen = req.Path + req.QueryString;
            context.Response.Redirect("/auth/login?returnUrl=" + Uri.EscapeDataString(dichDen));

            return Task.CompletedTask;
        }
    };
});
builder.Services.AddAuthorization();

// 🆕 (2026-09-07, đợt 7) Cho phép gửi token chống CSRF qua HEADER.
//
// Bốn endpoint POST trả JSON (/chat/send, /chat/stream, /flashcard/rate,
// /auth/refreshtoken) được gọi bằng fetch nên không có <form> nào để đặt trường ẩn.
// Mặc định ASP.NET Core chỉ đọc token từ trường form, vì vậy chúng buộc phải bỏ
// [ValidateAntiForgeryToken] — và đó là lý do duy nhất chúng chưa được bảo vệ.
//
// Đặt HeaderName rồi thì JavaScript gửi kèm tiêu đề này là đủ (xem hàm zenithFetch
// trong zenith.js), và có thể bật lại thuộc tính kiểm token trên cả bốn.
//
// Rủi ro trước khi sửa vốn THẤP (cookie đặt SameSite=Strict, và ba trong bốn endpoint
// đòi Content-Type: application/json mà form chéo trang không tạo được) — nhưng "thấp"
// không phải "không", và đây là phòng thủ nhiều lớp đúng nghĩa.
builder.Services.AddAntiforgery(o => o.HeaderName = "RequestVerificationToken");

// ─────────────────────────────────────────────────────────────
// RATE LIMITING 🆕 (2026-08-29) — NF-S-05
// .NET 8 có sẵn middleware này trong shared framework, KHÔNG cần thêm gói NuGet nào.
//
// Cố ý KHÔNG đặt giới hạn toàn cục: file tĩnh (css/js/icon) và kết nối SignalR chạy rất nhiều
// request nhỏ, giới hạn toàn cục sẽ chặn nhầm chúng và làm hỏng giao diện. Thay vào đó chỉ gắn
// [EnableRateLimiting("...")] lên đúng những action đắt hoặc dễ bị lạm dụng.
// ─────────────────────────────────────────────────────────────
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;

    // "auth" — chống dò mật khẩu / spam đăng ký. Phân vùng theo ĐỊA CHỈ IP vì lúc này người
    // dùng chưa đăng nhập nên chưa có userId để phân biệt.
    options.AddPolicy("auth", httpContext =>
        RateLimitPartition.GetFixedWindowLimiter(
            partitionKey: httpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown",
            factory: _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = 10,
                Window      = TimeSpan.FromMinutes(1),
                QueueLimit  = 0        // Vượt hạn mức thì từ chối luôn, không xếp hàng chờ
            }));

    // "ai" — các thao tác gọi model AI, vừa chậm vừa tốn tiền thật. Phân vùng theo USER để một
    // người bấm loạn không ảnh hưởng người khác đang dùng chung mạng.
    options.AddPolicy("ai", httpContext =>
        RateLimitPartition.GetFixedWindowLimiter(
            partitionKey: httpContext.User?.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value
                          ?? httpContext.Connection.RemoteIpAddress?.ToString()
                          ?? "unknown",
            factory: _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = 20,
                Window      = TimeSpan.FromMinutes(1),
                QueueLimit  = 0
            }));

    // 🆕 (2026-10-08, đợt 24) "examcode" — chống DÒ MÃ VÀO THI. Mã có 6 ký tự trên bảng 31 chữ (gần
    // 900 triệu khả năng) nên dò mù là vô vọng, nhưng không có lý do gì để cho thử không giới hạn.
    // Phân vùng theo USER, không theo IP như "auth": cả phòng máy đi chung một địa chỉ IP, chia
    // theo IP thì 40 sinh viên gõ mã cùng lúc sẽ chặn lẫn nhau ngay phút đầu ca thi.
    options.AddPolicy("examcode", httpContext =>
        RateLimitPartition.GetFixedWindowLimiter(
            partitionKey: httpContext.User?.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value
                          ?? httpContext.Connection.RemoteIpAddress?.ToString()
                          ?? "unknown",
            factory: _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = 10,
                Window      = TimeSpan.FromMinutes(1),
                QueueLimit  = 0
            }));

    // Thông báo tiếng Việt thay vì trang 429 trống trơn của server
    options.OnRejected = async (context, ct) =>
    {
        context.HttpContext.Response.ContentType = "text/plain; charset=utf-8";
        await context.HttpContext.Response.WriteAsync(
            "Bạn thao tác hơi nhanh — vui lòng chờ khoảng một phút rồi thử lại.", ct);
    };
});

// ─────────────────────────────────────────────────────────────
// HANGFIRE 🆕 (EduRAG dùng Task.Run + IServiceScopeFactory)
// ─────────────────────────────────────────────────────────────
// 🔧 (2026-10-29, đợt 33) Hai núm chỉnh qua cấu hình, KHÔNG đặt thì giữ nguyên mặc định của Hangfire như mọi đợt trước:
//   • Hangfire:QueuePollSeconds — bao lâu hỏi CSDL "có việc mới chưa" một lần;
//   • Hangfire:WorkerCount      — số luồng chạy việc nền (mặc định = 5 × số lõi, tối thiểu 20).
// Vì sao cần trên Render: gói miễn phí chỉ có 0,1 CPU và 512 MB. Hai mươi luồng chờ việc cộng với hỏi CSDL liên tục là
// tiêu phần lớn chỗ CPU ít ỏi đó cho việc... chờ; còn Azure SQL miễn phí tính tiền theo giây CPU nên hỏi dồn dập cũng
// ăn vào hạn mức tháng. Việc nền của dự án (xử lý tài liệu) là việc nặng chạy vài lần mỗi giờ — 2 luồng là đủ.
var tuyChonHangfire = new SqlServerStorageOptions();
if (int.TryParse(builder.Configuration["Hangfire:QueuePollSeconds"], out var giayHoiHangfire) && giayHoiHangfire > 0)
    tuyChonHangfire.QueuePollInterval = TimeSpan.FromSeconds(giayHoiHangfire);
builder.Services.AddHangfire(config => config
    .SetDataCompatibilityLevel(CompatibilityLevel.Version_180)
    .UseSimpleAssemblyNameTypeSerializer()
    .UseRecommendedSerializerSettings()
    .UseSqlServerStorage(builder.Configuration.GetConnectionString("DefaultConnection"), tuyChonHangfire));
builder.Services.AddHangfireServer(o =>
{
    if (int.TryParse(builder.Configuration["Hangfire:WorkerCount"], out var soLuong) && soLuong > 0)
        o.WorkerCount = soLuong;
});

// ─────────────────────────────────────────────────────────────
// HTTP CLIENT — OpenRouter API (dùng model Gemini PAID qua OpenRouter).
// 🔧 (2026-08-25) Quyết định cuối: KHÔNG gọi Google trực tiếp nữa. Google chỉ còn
// cấp key dạng "AQ." (Authentication Key) — key này bị lỗi 400/401 chập chờn không rõ
// nguyên nhân (bug đã xác nhận trên Google Developer Forum, chưa có fix). OpenRouter
// key auth ổn định 100% các lần test thực tế → dùng OpenRouter, model Gemini PAID rẻ
// (vd "google/gemini-3.5-flash-lite") để tránh việc OpenRouter rút model free bất kỳ lúc nào.
// ⚠️ Gemini:ApiKey trong appsettings.json PHẢI là key OpenRouter (dạng "sk-or-v1-...")
// lấy tại https://openrouter.ai/keys — KHÔNG phải key Google (AIzaSy... / AQ....).
// ─────────────────────────────────────────────────────────────
builder.Services.AddHttpClient("Gemini", client =>
{
    client.BaseAddress = new Uri("https://openrouter.ai/api/v1/");
    client.Timeout = TimeSpan.FromSeconds(60);
    client.DefaultRequestHeaders.Add("User-Agent", "Zenith/1.0");
});

// ─────────────────────────────────────────────────────────────
// HTTP CLIENT — Cohere Embed API (RAG embedding, tách riêng khỏi OpenRouter vì
// OpenRouter không có embedding endpoint). Xem GeminiAiService.GenerateEmbeddingAsync.
// ⚠️ Cần Cohere:ApiKey trong appsettings.json (Trial key, free) từ
// https://dashboard.cohere.com/api-keys.
// ─────────────────────────────────────────────────────────────
builder.Services.AddHttpClient("Cohere", client =>
{
    client.BaseAddress = new Uri("https://api.cohere.com/v2/");
    client.Timeout = TimeSpan.FromSeconds(30);
    client.DefaultRequestHeaders.Add("User-Agent", "Zenith/1.0");
});

// ─────────────────────────────────────────────────────────────
// DEPENDENCY INJECTION — Application Services
// ─────────────────────────────────────────────────────────────

// Domain / Infrastructure
builder.Services.AddScoped<IUnitOfWork, UnitOfWork>();
// 🔧 (2026-09-03) ĐÃ XOÁ `builder.Services.AddScoped<AppDbContext>();`
// AddDbContext<AppDbContext>(...) ở phần cấu hình phía trên đã đăng ký AppDbContext là
// Scoped, kèm theo DbContextOptions và hạ tầng nội bộ của EF. Dòng thừa đó đăng ký THÊM
// một descriptor nữa, mà trong DI của .NET descriptor CUỐI thắng khi resolve — nghĩa là
// ứng dụng chạy bằng đường khởi tạo constructor trần, đi vòng qua toàn bộ thứ AddDbContext
// đã dựng sẵn. Hiện vẫn chạy được nên lỗi hoàn toàn im lặng, và sẽ nổ đúng lúc chuyển sang
// DbContext pooling hoặc thêm interceptor — tức là lúc khó gỡ nhất.

// Identity
builder.Services.AddScoped<IJwtService, JwtService>();
builder.Services.AddScoped<IPasswordHasher, PasswordHasher>();
builder.Services.AddScoped<ICurrentUserService, CurrentUserService>();

// AI + Storage 🆕
builder.Services.AddScoped<IAiService, GeminiAiService>();
// 🔧 (2026-09-03) QdrantClient là SINGLETON.
// Nó sở hữu một GrpcChannel (kết nối HTTP/2 giữ mở) và là IDisposable. Trước đây
// QdrantVectorService tự `new` một client trong constructor của mình, mà service lại là
// Scoped ⇒ mỗi lượt chat / mỗi lần health check dựng một channel mới và không bao giờ đóng
// — rò socket và phình bộ nhớ. QdrantClient an toàn đa luồng nên dùng chung cả tiến trình là
// đúng; container DI sẽ dispose nó khi ứng dụng tắt.
builder.Services.AddSingleton(sp =>
{
    var cfg    = sp.GetRequiredService<IConfiguration>();
    var host   = cfg["Qdrant:Host"] ?? "localhost";
    var port   = int.TryParse(cfg["Qdrant:Port"], out var p) ? p : 6334;
    var https  = bool.TryParse(cfg["Qdrant:Https"], out var h) && h;
    var apiKey = cfg["Qdrant:ApiKey"];
    if (string.IsNullOrWhiteSpace(apiKey)) apiKey = null;  // null = không xác thực (Docker cục bộ)
    return new Qdrant.Client.QdrantClient(host, port, https, apiKey);
});
builder.Services.AddScoped<IVectorService, QdrantVectorService>();
builder.Services.AddScoped<IStorageService, CloudinaryStorageService>();
builder.Services.AddScoped<IChunkingService, ChunkingService>(); // 🆕 chunk 500/50 cho RAG indexing
builder.Services.AddScoped<IDocumentTextExtractor, DocumentTextExtractor>(); // 🆕 dùng chung PdfPig/OpenXml extract
builder.Services.AddScoped<IExamDocumentWriter, Zenith.Infrastructure.Services.Exams.ExamDocxWriter>(); // 🆕 (2026-10-08, đợt 24) xuất đề thi ra Word
builder.Services.AddScoped<IDocumentImageExtractor, PdfImageExtractor>(); // 🆕 (2026-09-02, đợt 4) rút hình trong PDF để mô tả thành chữ

// 🆕 (2026-09-01) Nâng cấp RAG: xếp hạng lại bằng cross-encoder + đường truy hồi lai.
// CohereRerankService tự tắt an toàn nếu thiếu Cohere:ApiKey (xem IsEnabled) — không cần
// đăng ký có điều kiện ở đây, và cũng không được phép làm chat chết khi rerank hỏng.
builder.Services.AddScoped<IRerankService, CohereRerankService>();
builder.Services.AddScoped<RagRetrievalService>();

// 🆕 (2026-09-01, đợt 2) Bộ nhớ đệm ngữ nghĩa cho câu trả lời RAG.
// SINGLETON có chủ ý: dữ liệu đệm phải sống XUYÊN QUA các request thì mới có tác dụng. Đăng
// ký Scoped thì mỗi lượt hỏi lại tạo một bộ đệm rỗng mới và không bao giờ trúng lần nào —
// tính năng vẫn "chạy" nhưng vô dụng hoàn toàn, mà không có lỗi nào để lần ra.
// An toàn vì lớp này chỉ phụ thuộc IMemoryCache (đã singleton, thread-safe) và ILogger.
builder.Services.AddSingleton<SemanticAnswerCache>();

// 🆕 (2026-10-07, đợt 23) Hạn mức AI theo NGÀY cho mỗi người dùng (lớp chặn thứ hai, sau hạn mức
// theo phút của chính sách "ai" bên trên). Singleton: bộ đếm phải sống xuyên các request.
// Cấu hình "Ai:DailyQuotaPerUser" — không có thì dùng mặc định, ghi rõ 0 mới là không giới hạn.
// Kiểm ở ZenithControllerBase cho mọi action mang [EnableRateLimiting("ai")].
// 🔧 (2026-10-29, đợt 33) Thêm trần CHUNG "Ai:GlobalDailyQuota" (mặc định tắt) — xem AiDailyQuota.GlobalLimit.
builder.Services.AddSingleton(new Zenith.Application.Common.AiDailyQuota(
    Zenith.Application.Common.AiQuotaRules.ResolveLimit(builder.Configuration["Ai:DailyQuotaPerUser"]),
    Zenith.Application.Common.AiQuotaRules.ResolveGlobalLimit(builder.Configuration["Ai:GlobalDailyQuota"])));

// 🆕 (2026-09-19, đợt 16) Kho đồ thị tiên quyết. Singleton vì nó là BỘ NHỚ ĐỆM dùng chung —
// đăng ký Scoped thì mỗi request có một kho rỗng riêng và lượt gọi mô hình không bao giờ được
// tiết kiệm, tức là mất trắng lý do tồn tại của lớp này.
builder.Services.AddSingleton<Zenith.Application.Features.Analysis.Queries.IPrerequisiteMapCache,
    Zenith.Application.Features.Analysis.PrerequisiteMapCache>();

// Background Jobs 🆕 (♻️ pattern từ EduRAG AIRefreshService)
builder.Services.AddScoped<DocumentProcessingJob>();
builder.Services.AddScoped<IBackgroundJobService, HangfireBackgroundJobService>();
builder.Services.AddScoped<DailyDigestJob>();
builder.Services.AddScoped<WeaknessSnapshotJob>();
builder.Services.AddScoped<FsrsTrainingJob>(); // 🆕 (2026-09-02, đợt 4) huấn luyện tham số FSRS riêng từng người, chạy hằng tuần
builder.Services.AddScoped<ItemCalibrationJob>(); // 🆕 (2026-09-03, đợt 5) học độ khó THẬT của từng câu hỏi từ dữ liệu, chạy hằng tuần
builder.Services.AddScoped<RagEvalJob>(); // 🆕 (2026-10-07, đợt 23) bộ đánh giá RAG: sinh câu hỏi + đo Recall/MRR/độ trễ ba cấu hình truy hồi

// Email ♻️ EduRAG
builder.Services.AddTransient<IEmailService, EmailService>();
builder.Services.AddScoped<INotificationService, SignalRNotificationService>();

// ── Feature Handlers ──────────────────────────────────────────
// Auth
builder.Services.AddScoped<RegisterCommandHandler>();
builder.Services.AddScoped<LoginCommandHandler>();
builder.Services.AddScoped<RefreshTokenCommandHandler>();
builder.Services.AddScoped<ForgotPasswordCommandHandler>();
// Documents
builder.Services.AddScoped<UploadDocumentCommandHandler>();
builder.Services.AddScoped<DeleteDocumentCommandHandler>();
builder.Services.AddScoped<GetDocumentsQueryHandler>();
builder.Services.AddScoped<GetDocumentReaderQueryHandler>();                    // 🆕 (2026-09-02, đợt 4) trình đọc tài liệu trong app
builder.Services.AddScoped<GenerateStudyBriefCommandHandler>();                 // 🆕 (2026-10-07, đợt 23) bản tóm lược để học: ý chính + thuật ngữ + câu hỏi gợi ý
builder.Services.AddScoped<ReprocessDocumentCommandHandler>();                  // 🆕 (2026-10-21, đợt 25) xử lý lại tài liệu lỗi / kẹt / khi đổi kho vector
builder.Services.AddScoped<GenerateMindMapCommandHandler>();                     // 🆕 (2026-10-21, đợt 26) sơ đồ tư duy tự sinh
builder.Services.AddScoped<GenerateAudioOverviewCommandHandler>();               // 🆕 (2026-10-22, đợt 27) tổng quan âm thanh
builder.Services.AddScoped<Zenith.Application.Features.Reports.Queries.GetWeeklyReportQueryHandler>();   // 🆕 (đợt 26) báo cáo tiến bộ tuần
builder.Services.AddScoped<Zenith.Application.Features.Tutor.Queries.GetTutorHomeQueryHandler>();        // 🆕 (đợt 26) gia sư AI: màn mở đầu
builder.Services.AddScoped<Zenith.Application.Features.Tutor.Commands.TutorTeachCommandHandler>();       // 🆕 (đợt 26) gia sư AI: bài giảng
builder.Services.AddScoped<Zenith.Application.Features.Analysis.Remediation.RemediationService>();      // 🆕 (2026-10-26, đợt 29) vòng chữa điểm yếu
builder.Services.AddScoped<CreateFlashcardsFromSelectionCommandHandler>();      // 🆕 (2026-09-02, đợt 4) bôi đen → flashcard
// 🆕 (2026-09-03, đợt 5) Ghi chú và tô sáng trong trình đọc
builder.Services.AddScoped<SaveDocumentNoteCommandHandler>();
builder.Services.AddScoped<DeleteDocumentNoteCommandHandler>();
builder.Services.AddScoped<GetDocumentNotesQueryHandler>();
builder.Services.AddScoped<GetDocumentOutlineQueryHandler>();               // 🆕 (2026-09-04, đợt 6) lộ trình học theo mục lục tài liệu
builder.Services.AddScoped<Zenith.Application.Features.Export.Queries.ExportStudyGuideQueryHandler>();  // 🆕 (2026-09-07, đợt 7) xuất đề cương ôn tập
// Quizzes
builder.Services.AddScoped<GenerateQuizCommandHandler>();
builder.Services.AddScoped<SubmitQuizCommandHandler>();
builder.Services.AddScoped<GenerateDailyChallengeCommandHandler>(); // 🆕 (2026-08-29) F-LH-13 thử thách hằng ngày
builder.Services.AddScoped<GenerateMockExamCommandHandler>();       // 🆕 (2026-09-03, đợt 5) đề thi thử tổng hợp có đếm ngược
// 🆕 (2026-09-03, đợt 5) Xuất tệp — bộ thẻ cho Anki, đề ôn để in
builder.Services.AddScoped<Zenith.Application.Features.Export.Queries.ExportFlashcardsQueryHandler>();
builder.Services.AddScoped<Zenith.Application.Features.Export.Queries.ExportQuizQueryHandler>();
// Chat
builder.Services.AddScoped<SendMessageCommandHandler>();
builder.Services.AddScoped<SendMessageStreamCommandHandler>(); // 🆕 (2026-08-27) chat streaming SSE (/chat/stream)
builder.Services.AddScoped<GetChatHistoryQueryHandler>();
builder.Services.AddScoped<GetOrCreateChatSessionQueryHandler>();
builder.Services.AddScoped<GetDocumentChunkQueryHandler>(); // 🆕 (2026-09-01, đợt 2) chip nguồn bấm xem được
builder.Services.AddScoped<GetFollowUpQuestionsQueryHandler>(); // 🆕 (2026-09-02, đợt 4) 3 câu hỏi gợi ý sau mỗi câu trả lời
// 🆕 (2026-09-03, đợt 5) Kiểm chứng câu trả lời có bám vào tài liệu không.
// Scoped chứ không Singleton: nó phụ thuộc IRerankService (Scoped) — Singleton giữ một
// thể hiện Scoped là captive dependency, đúng lỗi mà di_deep_check.py canh chừng.
builder.Services.AddScoped<GroundednessChecker>();
// Profile 🆕 (2026-08-29) F-AU-06 — hồ sơ cá nhân
builder.Services.AddScoped<GetProfileQueryHandler>();
builder.Services.AddScoped<UpdateProfileCommandHandler>();
// Flashcards
builder.Services.AddScoped<GenerateFlashcardsCommandHandler>();
builder.Services.AddScoped<RateFlashcardCommandHandler>();
// Analysis + Dashboard
builder.Services.AddScoped<GetWeaknessReportQueryHandler>();
builder.Services.AddScoped<GetWeaknessTrendQueryHandler>(); // 🆕 (2026-09-01) biểu đồ xu hướng điểm yếu theo thời gian
builder.Services.AddScoped<GetStudyPlanQueryHandler>(); // 🆕 (2026-09-02, đợt 3) kế hoạch ôn tập từ báo cáo điểm yếu
builder.Services.AddScoped<Zenith.Application.Features.Practice.Commands.GenerateTargetedPracticeCommandHandler>(); // 🆕 (2026-09-02, đợt 3) sinh quiz/flashcard nhắm đúng chủ đề yếu
builder.Services.AddScoped<GetDashboardQueryHandler>();
builder.Services.AddScoped<GetLeaderboardQueryHandler>(); // 🆕 (2026-08-25) Bảng xếp hạng — ý tưởng từ EduRAG
// Quiz Queries (additional)
builder.Services.AddScoped<GetQuizzesQueryHandler>();
builder.Services.AddScoped<GetQuizDetailQueryHandler>();
builder.Services.AddScoped<GetQuizAttemptQueryHandler>(); // 🆕 dựng lại kết quả cho trang Result
builder.Services.AddScoped<DeleteQuizCommandHandler>(); // 🆕 (2026-08-25) fix nút 🗑 Xóa quiz 404
builder.Services.AddScoped<Zenith.Application.Features.Export.Queries.ExportRevisionPackQueryHandler>();  // 🆕 (đợt 12) gói ôn thi
builder.Services.AddScoped<Zenith.Application.Features.Analysis.Queries.ExplainMisconceptionsQueryHandler>();  // 🆕 (đợt 15) chẩn đoán hiểu nhầm
builder.Services.AddScoped<Zenith.Application.Features.Analysis.Queries.FindRootCausesQueryHandler>();      // 🆕 (đợt 16) truy gốc rễ theo bản đồ tiên quyết
// 🆕 (2026-09-13, đợt 12) Kho phòng thi đấu: SINGLETON — trạng thái trận đấu phải sống lâu hơn
// một request. Đăng ký Scoped thì mỗi lời gọi hub thấy một kho rỗng khác nhau (xem DuelRoomStore).
builder.Services.AddSingleton<Zenith.Infrastructure.Services.Notification.DuelRoomStore>();
builder.Services.AddScoped<ExplainMistakeCommandHandler>();               // 🆕 (2026-09-13, đợt 12) AI giảng lại câu sai
builder.Services.AddScoped<CreateRetryQuizCommandHandler>();              // 🆕 (2026-09-02, đợt 4) làm lại chỉ câu sai
builder.Services.AddScoped<CreateFlashcardsFromMistakesCommandHandler>(); // 🆕 (2026-09-02, đợt 4) câu sai → flashcard

// 🆕 (2026-09-29, đợt 20) Game Bắn Chữ. Tên đầy đủ vì namespace này chưa được `using` ở đầu tệp.
builder.Services.AddScoped<Zenith.Application.Features.WordShooter.Commands.GenerateWordPackCommandHandler>();
builder.Services.AddScoped<Zenith.Application.Features.WordShooter.Commands.SaveWordShooterRunCommandHandler>();
builder.Services.AddScoped<Zenith.Application.Features.WordShooter.Commands.ReviewMissedCardsCommandHandler>();
builder.Services.AddScoped<Zenith.Application.Features.WordShooter.Queries.GetWordPacksQueryHandler>();
builder.Services.AddScoped<Zenith.Application.Features.WordShooter.Queries.GetWordPackForPlayQueryHandler>();
// Singleton, cùng lý do với DuelRoomStore ngay trên: phòng đấu sống XUYÊN các request.
builder.Services.AddSingleton<Zenith.Infrastructure.Services.Notification.WordShooterRoomStore>();
// Flashcard Queries (additional)
builder.Services.AddScoped<GetFlashcardsQueryHandler>();
builder.Services.AddScoped<GetDueFlashcardQueryHandler>();
// Chat Queries (additional)
builder.Services.AddScoped<GetChatSessionsQueryHandler>();
// Search 🆕 (2026-08-25) backend cho modal ⌘K
builder.Services.AddScoped<GlobalSearchQueryHandler>();

// Health checks 🆕 (2026-08-25) — phần "polish" còn thiếu trong Phase 1 SRS. Check DB (SQL Server)
// + Qdrant. Không dùng gói NuGet health-check chuyên biệt nào (SqlServer/EF Core) — tự viết bằng
// API có sẵn để tránh phụ thuộc NuGet mới trong sandbox không truy cập được api.nuget.org.
builder.Services.AddHealthChecks()
    .AddCheck<DatabaseHealthCheck>("database")
    .AddCheck<QdrantHealthCheck>("qdrant");

// ─────────────────────────────────────────────────────────────
// BUILD APP
// ─────────────────────────────────────────────────────────────
var app = builder.Build();

// 🆕 (2026-10-29, đợt 33) ĐỊA CHỈ THẬT CỦA NGƯỜI DÙNG khi chạy sau proxy của Render — PHẢI là middleware đầu tiên.
// Bật bằng "Proxy:TrustCloudflareHeaders" = true. Xem chú thích trong RenderProxyHeadersMiddleware.
if (string.Equals(app.Configuration["Proxy:TrustCloudflareHeaders"], "true", StringComparison.OrdinalIgnoreCase))
    app.UseMiddleware<RenderProxyHeadersMiddleware>();

// 🆕 (2026-10-29, đợt 33) TỰ CHẠY MIGRATION lúc khởi động khi bật "Database:AutoMigrate" (Render + Azure SQL).
// Vì sao: trên máy cá nhân August chạy TAO-MIGRATION-THAT.cmd / `dotnet ef database update` bằng tay; trên Render không
// có chỗ nào để gõ lệnh (gói miễn phí không có shell, không có "pre-deploy command"), còn mở tường lửa Azure cho máy cá
// nhân rồi chạy tay mỗi lần đổi cấu trúc thì sớm muộn sẽ quên một lần ⇒ web mới chạy trên cấu trúc cũ, lỗi 500 khắp nơi.
// Chạy TRƯỚC AdminSeeder (bảng Users phải có trước khi gieo Admin). Lỗi thì DỪNG tiến trình chứ không chạy tiếp trên
// cấu trúc dở dang: Render thấy bản mới không lên được thì giữ nguyên bản cũ đang chạy. Tắt mặc định — máy cá nhân giữ
// đúng quy trình cũ (migration là việc có chủ ý, chạy bằng tay).
if (string.Equals(app.Configuration["Database:AutoMigrate"], "true", StringComparison.OrdinalIgnoreCase))
{
    using var phamVi = app.Services.CreateScope();
    var nhatKyMigrate = phamVi.ServiceProvider.GetRequiredService<ILoggerFactory>().CreateLogger("AutoMigrate");
    try
    {
        var csdl = phamVi.ServiceProvider.GetRequiredService<AppDbContext>();
        var conCho = (await csdl.Database.GetPendingMigrationsAsync()).ToList();
        if (conCho.Count > 0)
        {
            nhatKyMigrate.LogInformation("Đang áp dụng {SoLuong} migration: {Ten}", conCho.Count, string.Join(", ", conCho));
            await csdl.Database.MigrateAsync();
        }
        nhatKyMigrate.LogInformation("Cấu trúc CSDL đã mới nhất");
    }
    catch (Exception ex)
    {
        nhatKyMigrate.LogCritical(ex, "Không áp dụng được migration — dừng khởi động");
        Log.CloseAndFlush();
        throw;
    }
}

// 🆕 (2026-09-11, đợt 10) Tạo/nâng tài khoản Admin từ cấu hình. Bọc try: cơ sở dữ liệu chưa
// chạy migration (thiếu cột Role) thì ghi cảnh báo rồi vẫn khởi động — web không được chết chỉ
// vì bước phụ này.
using (var scope = app.Services.CreateScope())
{
    var log = scope.ServiceProvider.GetRequiredService<ILoggerFactory>().CreateLogger("AdminSeeder");
    try
    {
        await Zenith.Infrastructure.Data.AdminSeeder.SeedAsync(
            scope.ServiceProvider.GetRequiredService<AppDbContext>(),
            app.Configuration,
            scope.ServiceProvider.GetRequiredService<Zenith.Application.Common.Interfaces.IPasswordHasher>(),
            log);
    }
    catch (Exception ex) { log.LogWarning(ex, "AdminSeeder thất bại — kiểm tra đã chạy dotnet ef database update chưa"); }
}

app.UseSerilogRequestLogging(); // ♻️ EduRAG

// 🆕 (2026-09-13, đợt 11) Trang lỗi TUỲ BIẾN cho 404/403.
//
// Trước đây gõ sai một đường dẫn (hoặc mở trang quản trị bằng tài khoản sinh viên — nơi
// AdminControllerBase cố ý trả 404) thì trình duyệt hiện trang trắng mặc định của nó: không
// thanh điều hướng, không lối quay lại, trông y như web sập. ReExecute giữ nguyên mã trạng
// thái HTTP (quan trọng cho công cụ tìm kiếm và cho việc chẩn đoán) nhưng render trang của
// mình. Đặt TRƯỚC UseHttpsRedirection và mọi thứ khác để bắt được lỗi từ mọi tầng phía sau.
//
// CHỈ áp dụng cho request MỞ TRANG. Lời gọi nền (zenithFetch gửi kèm "X-Requested-With: fetch",
// các endpoint trả JSON, và kênh SignalR /hubs) phải nhận đúng thân phản hồi rỗng/JSON như cũ:
// nếu chúng nhận về một trang HTML đầy đủ, JS đang chờ JSON sẽ ném lỗi phân tích cú pháp và
// hỏng theo kiểu khó lần ra hơn hẳn lỗi ban đầu.
app.UseWhen(
    ctx => !ctx.Request.Path.StartsWithSegments("/hubs")
           && ctx.Request.Headers["X-Requested-With"] != "fetch"
           && !(ctx.Request.Headers.Accept.ToString()?.Contains("application/json", StringComparison.OrdinalIgnoreCase) ?? false),
    nhanh => nhanh.UseStatusCodePagesWithReExecute("/Home/Status/{0}"));

if (!app.Environment.IsDevelopment())
{
    // 🔧 (2026-09-28, đợt 18) ĐÃ BỎ app.UseExceptionHandler("/Home/Error") ở đây.
    //
    // Nó là MÃ CHẾT, không phải một lớp bảo vệ. Middleware lồng nhau như vỏ hành: dòng này là
    // lớp NGOÀI, còn GlobalExceptionMiddleware (đăng ký bên dưới) là lớp TRONG và nó bắt sạch
    // mọi ngoại lệ trong một khối try/catch. Không có ngoại lệ nào nổi lên tới đây bao giờ.
    //
    // Vì sao phải bỏ chứ không để im: nó tạo ra một câu trả lời sai cho câu hỏi "tầng xử lý lỗi
    // của dự án là cái nào". Ai sửa /Home/Error rồi trông vào dòng này sẽ tưởng mình đã đổi
    // được hành vi, trong khi thứ quyết định nằm ở GlobalExceptionMiddleware. Một lớp bảo vệ
    // không hoạt động mà trông như đang hoạt động thì tệ hơn là không có.
    app.UseHsts();
}

app.UseHttpsRedirection();

// 🆕 (2026-10-27, đợt 32) PHẢI đứng TRƯỚC UseStaticFiles — middleware nén chỉ bọc được phản hồi do các middleware
// đứng SAU nó sinh ra. Đặt sau thì tệp tĩnh đã gửi xong trước khi kịp nén. Xem AddResponseCompression ở trên.
app.UseResponseCompression();

// 🆕 (2026-08-27) PWA: khai báo TƯỜNG MINH content type cho .webmanifest.
// Lý do phải làm thủ công: UseStaticFiles() KHÔNG phục vụ file có phần mở rộng lạ — nó trả
// 404 im lặng chứ không báo lỗi gì. Nếu .webmanifest không được ánh xạ, trình duyệt tải
// manifest thất bại và nút "Cài app" sẽ không bao giờ xuất hiện, rất khó đoán nguyên nhân.
// Cũng chặn cache service worker để người dùng luôn nhận bản sw.js mới nhất khi deploy lại
// (nếu không, trình duyệt có thể giữ sw.js cũ tới 24 giờ).
var contentTypes = new Microsoft.AspNetCore.StaticFiles.FileExtensionContentTypeProvider();
contentTypes.Mappings[".webmanifest"] = "application/manifest+json";

app.UseStaticFiles(new StaticFileOptions
{
    ContentTypeProvider = contentTypes,
    OnPrepareResponse = ctx =>
    {
        if (ctx.File.Name.Equals("sw.js", StringComparison.OrdinalIgnoreCase))
        {
            ctx.Context.Response.Headers["Cache-Control"] = "no-cache, no-store, must-revalidate";
            return;
        }
        // 🆕 (2026-10-27, đợt 32) Tệp gọi kèm ?v=… (asp-append-version — giá trị là MÃ BĂM nội dung) không bao giờ đổi
        // nội dung dưới cùng một địa chỉ: sửa tệp ⇒ mã băm đổi ⇒ địa chỉ mới. Nên cho trình duyệt giữ 1 năm và đánh dấu
        // immutable để nó KHỎI hỏi lại máy chủ khi chuyển trang (trước đây không có Cache-Control nên trình duyệt tự đoán
        // thời hạn và thường gửi yêu cầu kiểm tra lại). Phông chữ và thư viện (không có ?v=) đổi rất hiếm ⇒ 30 ngày.
        if (ctx.Context.Request.Query.ContainsKey("v"))
            ctx.Context.Response.Headers["Cache-Control"] = "public, max-age=31536000, immutable";
        else if (ctx.Context.Request.Path.StartsWithSegments("/fonts") || ctx.Context.Request.Path.StartsWithSegments("/lib"))
            ctx.Context.Response.Headers["Cache-Control"] = "public, max-age=2592000";
    }
});

// CRITICAL: Middleware ordering ♻️ EduRAG lesson
// JwtCookie phải TRƯỚC UseAuthentication
//
// 🔧 (2026-09-03) GlobalExceptionMiddleware phải nằm NGOÀI CÙNG, trước cả hai cái kia.
// Middleware là các lớp vỏ lồng nhau: một handler lỗi chỉ bắt được ngoại lệ sinh ra từ
// những middleware NẰM SAU nó. Đặt sau JwtCookieMiddleware như bản cũ nghĩa là ngoại lệ
// ném ra từ chính JwtCookieMiddleware (ví dụ cookie JWT méo mó do người dùng sửa tay) và
// từ SecurityHeadersMiddleware sẽ đi thẳng ra ngoài, thành trang lỗi trần của ASP.NET —
// không được ghi log theo định dạng chung, không có trang lỗi tiếng Việt.
app.UseMiddleware<GlobalExceptionMiddleware>();    // 🆕 Global error handler

// 🆕 (2026-08-29) NF-S-04 — security header. Đặt sớm để mọi phản hồi đều có header, kể cả
// trang lỗi do middleware phía sau sinh ra.
app.UseMiddleware<SecurityHeadersMiddleware>();

app.UseMiddleware<JwtCookieMiddleware>();          // 🆕 Đọc JWT từ cookie → set header

app.UseRouting();
// KHÔNG có UseSession (♻️ EduRAG dùng Session — Zenith dùng JWT stateless)
app.UseAuthentication();   // PHẢI TRƯỚC UseAuthorization ♻️ EduRAG lesson

// 🔧 (2026-09-19) CHUYỂN XUỐNG SAU UseAuthentication. Đây là một lỗi im lặng đúng nghĩa.
//
// Chính sách "ai" chia hạn mức theo userId lấy từ HttpContext.User (xem AddRateLimiter ở
// trên), và lùi về địa chỉ IP khi chưa đăng nhập. Nhưng nếu UseRateLimiter chạy TRƯỚC
// UseAuthentication thì HttpContext.User luôn rỗng — JwtCookieMiddleware chỉ chép cookie vào
// tiêu đề Authorization chứ không dựng danh tính — nên MỌI request đều rơi vào nhánh IP.
//
// Hậu quả trên máy thật: cả phòng máy của trường đi chung một IP công cộng, nên một sinh viên
// bấm "Phân tích" hai mươi lần là cả phòng nhận 429 trên mọi endpoint gọi AI. Ngược lại, một
// người đổi IP thì gọi bao nhiêu cũng được. Lý do cũ ("chặn sớm cho đỡ tốn công xác thực")
// tiết kiệm vài micro-giây và đổi lấy việc hạn mức chia sai người.
//
// Vẫn nằm sau UseRouting nên vẫn đọc được thuộc tính [EnableRateLimiting] của endpoint.
app.UseRateLimiter();

app.UseAuthorization();

// Hangfire Dashboard (chỉ dev)
if (app.Environment.IsDevelopment())
    app.UseHangfireDashboard("/hangfire");

// CRITICAL: MapHub PHẢI sau UseRouting ♻️ EduRAG lesson
//
// 🔧 (2026-09-28, đợt 18) Ghi "nay mới xoá thật thư mục Zenith.Web/Hubs/" — nhưng tới đợt 22 hai
// tệp VẪN còn trên đĩa của August (giải nén đè lên thư mục cũ không xoá tệp thừa). Đợt 22 làm
// rỗng chúng thay vì lại ghi "đã xoá".
//
// Chú thích đợt 7 bên dưới viết là "đã xoá", nhưng hai tệp vẫn nằm nguyên trên đĩa suốt từ đó
// tới đợt 17 — lượt soi độc lập chỉ cần `ls Zenith.Web/Hubs` là thấy. Dự án vẫn biên dịch được
// CHỈ VÌ tệp này không có `using Zenith.Web.Hubs;`, đúng cái điều kiện mong manh mà chính chú
// thích đó cảnh báo. Quả mìn nằm nguyên trong khi tài liệu nói đã tháo.
//
// Bài học đáng giữ: một chú thích nói "đã xoá" mà không ai kiểm lại thì tệ hơn không viết gì —
// nó làm mọi lượt soi sau bỏ qua đúng chỗ cần soi.
//
// ── Chú thích gốc đợt 7, giữ lại vì phần giải thích VÌ SAO vẫn đúng ──────────────────────
// (đợt 7) Thư mục Zenith.Web/Hubs/ chứa hai lớp DocumentHub và
// NotificationHub TRÙNG TÊN với hai lớp thật ở Infrastructure. Chúng là dấu vết còn sót
// của lần chuyển hub sang tầng Infrastructure (đợt 25/08) và chưa bao giờ được dùng.
//
// Vì sao phải xoá chứ không kệ: hai dòng dưới đây chạy đúng CHỈ NHỜ file này tình cờ có
// `using Zenith.Infrastructure.Services.Notification.Hubs;` mà KHÔNG có `using
// Zenith.Web.Hubs;`. Thêm using thứ hai vào là biên dịch lỗi mơ hồ tên; tệ hơn, nếu một
// ngày nào đó phép phân giải nghiêng về bản ở Web thì MapHub công bố một hub KHÔNG có
// client nào, trong khi SignalRNotificationService vẫn đẩy thông báo vào bản
// Infrastructure — mọi thông báo "tài liệu đã xử lý xong" biến mất, không lỗi, không log.
// 🔧 (2026-10-04, đợt 22) Không còn /hubs/document: DocumentHub đã gộp vào NotificationHub (hai
// lớp giống nhau từng dòng). Cả hai tệp trong Zenith.Web/Hubs/ và tệp DocumentHub.cs ở
// Infrastructure nay là tệp RỖNG chỉ còn chú thích — xoá tay được, xem BAN-GIAO mục 9.
app.MapHub<NotificationHub>("/hubs/notification");
app.MapHub<SupportHub>("/hubs/support");   // 🆕 (2026-09-12, đợt 10) hộp thư hỗ trợ
app.MapHub<DuelHub>("/hubs/duel");         // 🆕 (2026-09-13, đợt 12) thi đấu 1-1
// 🆕 (2026-09-29, đợt 20) Bắn Chữ đấu tay đôi. Tên đầy đủ, KHÔNG thêm using thứ hai — xem chú
// thích ngay trên về chuyện hai hub trùng tên ở hai assembly.
app.MapHub<Zenith.Infrastructure.Services.Notification.Hubs.WordShooterHub>("/hubs/wordshooter");

app.MapControllerRoute(
    name: "default",
    pattern: "{controller=Home}/{action=Index}/{id?}");

// 🆕 (2026-08-25) /health — trả JSON chi tiết trạng thái từng dependency (database, qdrant) thay vì
// chỉ text "Healthy"/"Unhealthy" mặc định, hữu ích khi debug production.
// 🔧 (2026-09-20, đợt 17) CHI TIẾT chỉ dành cho Admin; người lạ chỉ thấy còn sống hay không.
//
// Bản cũ trả cho BẤT KỲ AI danh sách tên từng dịch vụ phụ thuộc kèm trạng thái và câu mô tả
// lỗi. Đó là bản đồ hạ tầng cho không: biết hệ thống đứng trên SQL Server và Qdrant, biết cái
// nào đang chết — tức là biết nên tấn công lúc nào và nhằm vào đâu. Câu mô tả lỗi còn tệ hơn,
// vì thông điệp của nhà cung cấp hay kèm tên máy chủ hoặc tên cơ sở dữ liệu.
//
// Vẫn phải giữ một đầu mối MỞ, không chi tiết: bộ cân bằng tải và công cụ giám sát cần biết
// tiến trình còn sống, và chúng không đăng nhập được. Nên tách làm hai mức trên cùng một
// đường dẫn — người lạ nhận đúng một chữ, quản trị viên nhận đủ thông tin để chẩn đoán.
app.MapHealthChecks("/health", new Microsoft.AspNetCore.Diagnostics.HealthChecks.HealthCheckOptions
{
    ResponseWriter = async (httpContext, report) =>
    {
        httpContext.Response.ContentType = "application/json";

        // 🔧 (2026-09-20, đợt 17) Đọc vai trò từ CƠ SỞ DỮ LIỆU, không từ claim trong JWT.
        //
        // Bản đầu của khối này dùng User.IsInRole("Admin") và LUÔN trả về false, vì JwtService
        // chỉ ký NameIdentifier/Email/Name/Jti — cả dự án không nơi nào phát claim vai trò.
        // Hậu quả: quản trị viên mở /health cũng chỉ nhận đúng một chữ, mất hẳn khả năng chẩn
        // đoán mà khối chú thích ngay trên vừa hứa. Không lỗi nào nổ ra để biết.
        //
        // Đọc từ cơ sở dữ liệu cũng là quy ước của cả dự án, có lý do riêng: xem
        // AdminControllerBase — vai trò trong JWT sống 60 phút, nên thu quyền một Admin xong
        // người đó vẫn xem được thông tin hạ tầng cho tới khi thẻ hết hạn.
        //
        // Lỗi khi tra cứu ⇒ coi như KHÔNG phải Admin: hỏng theo hướng kín, không phải hướng hở.
        var laAdmin = false;
        var idNguoi = httpContext.User?.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value;
        if (httpContext.User?.Identity?.IsAuthenticated == true && Guid.TryParse(idNguoi, out var guidNguoi))
        {
            try
            {
                var uow = httpContext.RequestServices.GetRequiredService<Zenith.Domain.Interfaces.IUnitOfWork>();
                var nguoi = await uow.Users.GetByIdAsync(guidNguoi);
                laAdmin = nguoi is { IsActive: true, Role: Zenith.Domain.Enums.UserRole.Admin };
            }
            catch
            {
                // /health hay được gọi ĐÚNG LÚC cơ sở dữ liệu đang chết — mà đó chính là lúc
                // người ta cần nó nhất. Nuốt lỗi ở đây để trang vẫn trả lời được trạng thái,
                // thay vì chính trang kiểm tra sức khoẻ lại là trang đổ trước tiên.
            }
        }
        object payload = laAdmin
            ? new
            {
                status = report.Status.ToString(),
                checks = report.Entries.Select(e => new
                {
                    name = e.Key,
                    status = e.Value.Status.ToString(),
                    description = e.Value.Description
                }),
                totalDurationMs = report.TotalDuration.TotalMilliseconds
            }
            // Người lạ: đúng một chữ. Không tên dịch vụ, không mô tả lỗi, không thời gian chạy
            // (thời gian cũng rò rỉ — phản hồi chậm bất thường cho biết dịch vụ nào đang chờ hết giờ).
            : new { status = report.Status.ToString() };

        await httpContext.Response.WriteAsync(System.Text.Json.JsonSerializer.Serialize(payload));
    }
});

// 🆕 (2026-10-29, đợt 33) /healthz — "TIẾN TRÌNH CÒN SỐNG", không hỏi CSDL hay Qdrant. Đây là đường dẫn khai cho Render
// (healthCheckPath). Không dùng /health ở trên vì Render KHỞI ĐỘNG LẠI máy khi kiểm tra trả lỗi hoặc chậm quá 5 giây:
// Azure SQL miễn phí đang ngủ cần ~1 phút để thức, Qdrant Cloud miễn phí cũng tự ngủ — /health sẽ báo hỏng đúng lúc đó,
// Render khởi động lại, lần sau lại hỏng... vòng lặp không bao giờ lên. Khởi động lại máy web không chữa được CSDL ngủ.
// Predicate = false ⇒ không chạy kiểm tra nào, chỉ trả "Healthy" (200). /health chi tiết vẫn giữ nguyên cho Admin.
app.MapHealthChecks("/healthz", new Microsoft.AspNetCore.Diagnostics.HealthChecks.HealthCheckOptions
{
    Predicate = _ => false
});

// ─────────────────────────────────────────────────────────────
// HANGFIRE RECURRING JOBS — wrap try-catch để không block startup
// ─────────────────────────────────────────────────────────────
// 🔧 (2026-10-04, đợt 22) MỌI LỊCH DƯỚI ĐÂY GHI BẰNG GIỜ UTC — và phải ghi như vậy.
//
// Hangfire hiểu biểu thức cron theo UTC khi không truyền múi giờ. Bản cũ ghi "0 8 * * *" với ý
// "8 giờ sáng" và "0 3 * * 0" với ý "3 giờ sáng Chủ nhật", nhưng thực tế chúng chạy lúc 15:00
// và 10:00 SÁNG CHỦ NHẬT giờ Việt Nam. Hậu quả:
//   • thử thách hằng ngày xuất hiện lúc 3 giờ chiều thay vì đầu ngày;
//   • hai việc nặng CPU nhất hệ thống (huấn luyện FSRS, hiệu chuẩn độ khó) chạy đúng buổi sáng
//     cuối tuần — giờ đông người học nhất — ngược hẳn với lý do đã chọn giờ đó.
// Không lỗi nào hiện ra: job vẫn chạy, vẫn "thành công", chỉ sai giờ.
//
// Vì sao đổi con số chứ không truyền TimeZoneInfo: Việt Nam không có giờ mùa hè nên UTC+7 là
// phép trừ cố định, đúng quanh năm. Truyền múi giờ thì phải tìm được "SE Asia Standard Time"
// (Windows) hoặc "Asia/Ho_Chi_Minh" (Linux) trên máy chạy — thiếu gói dữ liệu múi giờ là job
// không đăng ký được, và khối try/catch bên dưới sẽ nuốt lỗi đó thành một dòng cảnh báo.
//
//   giờ Việt Nam          →  UTC (trừ 7 giờ, lùi một ngày nếu qua nửa đêm)
//   08:00 hằng ngày       →  01:00 hằng ngày            "0 1 * * *"
//   02:00 hằng ngày       →  19:00 ngày hôm trước       "0 19 * * *"
//   03:00 Chủ nhật        →  20:00 Thứ bảy              "0 20 * * 6"
//   04:00 Chủ nhật        →  21:00 Thứ bảy              "0 21 * * 6"
try
{
    // 🔧 (2026-10-29, đợt 33) KHỞI TẠO KHO HANGFIRE TRƯỚC khi đăng ký lịch — lỗi CHỈ xảy ra ngoài môi trường Development.
    // RecurringJob.AddOrUpdate (API tĩnh) đọc JobStorage.Current, mà giá trị đó chỉ được gán khi DI dựng dịch vụ Hangfire
    // lần đầu. Trên máy August (Development) dòng app.UseHangfireDashboard phía trên đã làm việc đó nên lịch đăng ký bình
    // thường. Trên Render (Production) dashboard bị tắt ⇒ chưa ai dựng ⇒ ném "Current JobStorage instance has not been
    // initialized yet", khối catch bên dưới nuốt thành MỘT dòng cảnh báo, và bốn việc định kỳ (thử thách hằng ngày, ảnh
    // chụp điểm yếu, huấn luyện FSRS, hiệu chuẩn độ khó) KHÔNG BAO GIỜ chạy trên bản deploy. Xin JobStorage từ DI là cách
    // chính thức để buộc cấu hình Hangfire chạy (nó cũng kết nối CSDL và cài bảng Hangfire nếu chưa có).
    _ = app.Services.GetRequiredService<JobStorage>();

    // 8 giờ sáng giờ Việt Nam: sinh thử thách hằng ngày cho từng người.
    RecurringJob.AddOrUpdate<DailyDigestJob>(
        "daily-digest", job => job.ExecuteAsync(), "0 1 * * *");
    // 2 giờ sáng giờ Việt Nam: chụp ảnh điểm yếu.
    RecurringJob.AddOrUpdate<WeaknessSnapshotJob>(
        "weakness-snapshot", job => job.ExecuteAsync(), "0 19 * * *");

    // 🆕 (2026-09-02, đợt 4) Huấn luyện tham số FSRS riêng cho từng người học.
    // 3 giờ sáng Chủ nhật giờ Việt Nam. Chọn giờ đó có chủ ý: (1) đây là việc nặng CPU nhất
    // trong cả hệ thống nên phải tránh giờ người dùng đang học, (2) đặt SAU job ảnh chụp điểm
    // yếu lúc 2 giờ để hai việc nặng không chồng lên nhau, (3) hằng tuần chứ không hằng đêm —
    // xem giải thích trong FsrsTrainingJob.
    RecurringJob.AddOrUpdate<FsrsTrainingJob>(
        "fsrs-training", job => job.ExecuteAsync(), "0 20 * * 6");

    // 🆕 (2026-09-03, đợt 5) Hiệu chuẩn độ khó câu hỏi từ dữ liệu trả lời thật.
    // 4 giờ sáng Chủ nhật giờ Việt Nam — SAU job huấn luyện FSRS lúc 3 giờ. Hai job này là hai
    // nửa của cùng một ý tưởng (hệ thống tự hiệu chỉnh từ dữ liệu) nhưng đều nặng CPU, nên xếp
    // nối tiếp chứ không song song; cách nhau một tiếng là dư dả kể cả khi kho câu hỏi lớn.
    // Xem ItemCalibrationJob.
    RecurringJob.AddOrUpdate<ItemCalibrationJob>(
        "item-calibration", job => job.ExecuteAsync(), "0 21 * * 6");
    Log.Information("✅ Hangfire recurring jobs registered");
}
catch (Exception ex)
{
    Log.Warning(ex, "⚠️ Hangfire jobs not registered - DB may not be ready yet");
}

Log.Information("🚀 Zenith đang khởi động lúc {Time} (giờ Việt Nam)", Zenith.Application.Common.VietnamTime.Now);
try
{
    app.Run();
}
catch (Exception ex)
{
    Log.Fatal(ex, "❌ Host terminated unexpectedly");
}
finally
{
    Log.CloseAndFlush(); // ♻️ EduRAG
}
