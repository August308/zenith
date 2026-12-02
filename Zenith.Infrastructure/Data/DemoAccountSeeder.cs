using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Zenith.Application.Common.Interfaces;
using Zenith.Application.Features.Auth.Commands;
using Zenith.Application.Features.Demo;
using Zenith.Domain.Entities;
using Zenith.Domain.Enums;

namespace Zenith.Infrastructure.Data;

/// <summary>
/// 🆕 (2026-11-30, đợt 47) TÀI KHOẢN THỬ NGHIỆM cho giảng viên chấm bản chạy online — mỗi vai trò một tài khoản, có sẵn
/// dữ liệu mẫu, tự tạo lúc khởi động từ cấu hình (biến môi trường trên Render).
///
/// ━━ VÌ SAO TỰ TẠO LÚC KHỞI ĐỘNG, KHÔNG TẠO TAY MỘT LẦN ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
/// Yêu cầu của thầy: "chuẩn bị sẵn dữ liệu mẫu, cung cấp tài khoản đăng nhập thử nghiệm cho từng vai trò". Tạo tay trên
/// web rồi ghi mật khẩu vào báo cáo thì chỉ cần MỘT người chấm đổi mật khẩu, khoá tài khoản hay xoá khoá học là người chấm
/// sau mở ra thấy hỏng. Ở đây mỗi lần Render khởi động (gói miễn phí ngủ sau 15 phút rảnh ⇒ gần như mỗi lượt chấm là một
/// lần khởi động) tài khoản được đưa về đúng trạng thái đã hứa trong README/báo cáo.
///
/// ━━ HÀNH VI ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
/// • Không có "DemoAccounts:&lt;Vai trò&gt;:Email" + ":Password" ⇒ KHÔNG làm gì (máy cá nhân, CI chạy y như cũ).
/// • Có ⇒ tạo tài khoản nếu chưa có; đã có thì mở khoá và ĐẶT LẠI mật khẩu nếu ai đó đã đổi (khác AdminSeeder, vốn giữ
///   mật khẩu cũ: tài khoản ở đây là tài khoản DÙNG CHUNG, mật khẩu đúng phải luôn là mật khẩu đã công bố).
/// • Email Sinh viên trùng một tài khoản Admin ⇒ bỏ qua, không bao giờ hạ quyền Admin thật hay đổ dữ liệu mẫu vào đó.
/// • Sinh viên: gieo bộ dữ liệu 30 ngày của <see cref="DemoSeeder"/> khi chưa có, hoặc khi bộ đang có đã cũ hơn một
///   ngày — dữ liệu đặt theo mốc "hôm nay" nên để lâu thì chuỗi ngày học đứt và bản đồ nhiệt trống dần ở đầu gần.
/// • Một khoá học mẫu do Admin sở hữu (đã công khai, 1 tài liệu + 1 quiz 10 câu thật), sinh viên thử nghiệm được ghi
///   danh sẵn — để vai trò Admin có thứ để quản lý và vai trò Sinh viên thấy được luồng khoá học.
///
/// ━━ VÌ SAO KHOÁ HỌC MẪU KHÔNG MANG NHÃN [DEMO] ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
/// DemoSeeder.ClearAsync xoá mọi tài liệu/quiz mang nhãn [DEMO] của một người. Nếu Admin bấm "Xoá dữ liệu trình diễn" trên
/// tài khoản của mình mà tài liệu/quiz khoá học cũng mang nhãn thì chúng bị xoá theo — trong khi lượt làm bài của sinh
/// viên vẫn trỏ vào quiz đó (khoá ngoại NoAction) ⇒ lỗi giữa buổi chấm. Khoá học mẫu nhận diện bằng tên + người tạo.
/// </summary>
public static class DemoAccountSeeder
{
    public const string StudentSection = "DemoAccounts:Student";
    public const string AdminSection = "DemoAccounts:Admin";

    /// <summary>Tên khoá học mẫu — cũng là khoá nhận diện (cùng người tạo) để chạy nhiều lần không sinh bản trùng.</summary>
    public const string CourseTitle = "Nhập môn Cơ sở dữ liệu (khoá học mẫu)";

    /// <summary>
    /// 🔧 (2026-12-02, đợt 47) Tên hiển thị mặc định là TÊN NGƯỜI THẬT. Trang Tổng quan chào bằng TỪ CUỐI của họ tên (cách
    /// gọi tên người Việt), nên tên cũ "Sinh viên (thử nghiệm)" hiện thành "CHÀO BUỔI TRƯA, NGHIỆM)" ngay màn đầu tiên
    /// giảng viên nhìn thấy; "Sinh viên thử nghiệm" cũng thành "NGHIỆM".
    /// </summary>
    public const string DefaultStudentName = "Nguyễn Minh An";
    public const string DefaultAdminName = "Trần Thu Hà";

    /// <summary>Tên mặc định của các bản trước — gặp ở CSDL hoặc ở cấu hình (render.yaml cũ) thì đổi sang tên mặc định mới.</summary>
    private static readonly HashSet<string> LegacyNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "Sinh viên (thử nghiệm)", "Quản trị viên (thử nghiệm)", "Sinh viên thử nghiệm", "Quản trị viên thử nghiệm"
    };

    /// <summary>Kết quả để ghi nhật ký và để test kiểm — không chứa mật khẩu.</summary>
    public sealed record Result(Guid? StudentId, Guid? AdminId, bool DemoDataSeeded, Guid? CourseId);

    public static async Task<Result> SeedAsync(AppDbContext db, IConfiguration config, IPasswordHasher hasher,
        ILogger logger, DateTime nowUtc, CancellationToken ct = default)
    {
        var admin = await EnsureAccountAsync(db, config, AdminSection, UserRole.Admin, DefaultAdminName, hasher, logger, ct);
        var student = await EnsureAccountAsync(db, config, StudentSection, UserRole.Student, DefaultStudentName, hasher, logger, ct);

        // Không có sinh viên thử nghiệm thì dừng ở đây: dữ liệu mẫu và khoá học mẫu đều để phục vụ tài khoản đó, và máy
        // không cấu hình DemoAccounts không phải chạy thêm câu truy vấn nào lúc khởi động.
        if (student == null) return new Result(null, admin?.Id, false, null);

        var daGieo = await EnsureDemoDataAsync(db, student.Id, nowUtc, logger, ct);

        // Khoá học cần một Admin làm chủ: ưu tiên Admin thử nghiệm, không có thì dùng Admin chính (mục "Admin" của cấu
        // hình, do AdminSeeder tạo ngay trước đó). Không có Admin nào thì thôi — không tự phong Admin cho ai.
        var chu = admin ?? await FindMainAdminAsync(db, config, ct);
        Guid? khoaHoc = chu == null ? null : await EnsureCourseAsync(db, chu.Id, student.Id, nowUtc, ct);

        return new Result(student.Id, admin?.Id, daGieo, khoaHoc);
    }

    /// <summary>
    /// Đưa một tài khoản thử nghiệm về đúng trạng thái đã công bố. Trả về null khi mục cấu hình bị bỏ trống hoặc không
    /// dùng được (mật khẩu quá ngắn, email trùng Admin thật) — khi đó KHÔNG đụng vào CSDL.
    /// </summary>
    private static async Task<User?> EnsureAccountAsync(AppDbContext db, IConfiguration config, string section,
        UserRole role, string defaultName, IPasswordHasher hasher, ILogger logger, CancellationToken ct)
    {
        var email = config[$"{section}:Email"]?.Trim().ToLowerInvariant();
        var password = config[$"{section}:Password"];
        if (string.IsNullOrWhiteSpace(email) || string.IsNullOrEmpty(password)) return null;

        // Cùng ngưỡng với trang đăng ký: mật khẩu công bố cho người chấm mà trang đăng ký còn không nhận thì đó là lỗi
        // cấu hình, nói to trong nhật ký thay vì lặng lẽ tạo một tài khoản yếu hơn mọi tài khoản thật.
        if (password.Length < AuthLimits.MinPasswordLength)
        {
            logger.LogWarning("DemoAccountSeeder: {Section}:Password ngắn hơn {Min} ký tự — bỏ qua tài khoản {Email}",
                section, AuthLimits.MinPasswordLength, email);
            return null;
        }

        var fullName = config[$"{section}:FullName"]?.Trim();
        if (string.IsNullOrWhiteSpace(fullName) || LegacyNames.Contains(fullName)) fullName = defaultName;

        var user = await db.Users.FirstOrDefaultAsync(u => u.Email.ToLower() == email, ct);
        if (user == null)
        {
            user = new User { FullName = fullName.Trim(), Email = email, PasswordHash = hasher.Hash(password), Role = role, IsActive = true };
            db.Users.Add(user);
            await db.SaveChangesAsync(ct);
            logger.LogInformation("DemoAccountSeeder: đã tạo tài khoản thử nghiệm {Role} {Email}", role, email);
            return user;
        }

        if (role == UserRole.Student && user.Role == UserRole.Admin)
        {
            logger.LogWarning("DemoAccountSeeder: {Email} đang là Admin — không dùng làm tài khoản Sinh viên thử nghiệm", email);
            return null;
        }

        var doi = false;
        // Tên cũng là một phần "trạng thái đã công bố": người chấm đổi tên ở trang Hồ sơ thì lần khởi động sau trả lại.
        if (user.FullName != fullName) { user.FullName = fullName; doi = true; }
        if (user.Role != role) { user.Role = role; doi = true; }
        if (!user.IsActive) { user.IsActive = true; doi = true; }
        if (!hasher.Verify(password, user.PasswordHash))
        {
            // Đặt lại mật khẩu thì THU HỒI phiên đăng nhập cũ (refresh token): ai đổi mật khẩu tài khoản dùng chung không
            // giữ được phiên riêng sau khi tài khoản đã được trả lại cho người chấm kế tiếp.
            user.PasswordHash = hasher.Hash(password);
            user.RefreshToken = null;
            user.RefreshTokenExpiry = null;
            user.PasswordResetToken = null;
            user.PasswordResetTokenExpiry = null;
            doi = true;
        }
        if (doi)
        {
            await db.SaveChangesAsync(ct);
            logger.LogInformation("DemoAccountSeeder: đã đưa tài khoản thử nghiệm {Email} về trạng thái công bố", email);
        }
        return user;
    }

    /// <summary>
    /// Gieo (lại) bộ dữ liệu 30 ngày khi chưa có hoặc đã cũ hơn một ngày. Trả về true nếu vừa gieo.
    ///
    /// Gieo lại hỏng thì GIỮ bộ cũ: dữ liệu hơi cũ vẫn trình diễn được, còn để tiến trình khởi động chết vì bước phụ này
    /// thì không. ChangeTracker được dọn để các lệnh lưu sau (khoá học mẫu) không mang theo những lệnh xoá dở dang.
    /// (Phiên hỏi đáp / quiz người chấm tạo trên tài liệu mẫu — từng chặn việc gieo lại — nay DemoSeeder.ClearAsync tự gỡ.)
    /// </summary>
    private static async Task<bool> EnsureDemoDataAsync(AppDbContext db, Guid studentId, DateTime nowUtc, ILogger logger, CancellationToken ct)
    {
        var taiLieu = await db.Documents
            .Where(d => d.UserId == studentId && d.Title.Contains(DemoPlan.Marker))
            .OrderByDescending(d => d.CreatedAt)
            .Select(d => (DateTime?)d.CreatedAt)
            .FirstOrDefaultAsync(ct);

        // DemoSeeder đặt CreatedAt của tài liệu = lúc gieo − Days, nên "lúc gieo" = CreatedAt + Days.
        // 🔧 (2026-12-02, đợt 47) Thêm điều kiện BỘ CŨ: bản trước đợt này gieo đúng MỘT quiz mẫu cho cả 30 ngày — trên mô
        // hình bằng chứng đợt 46 bộ đó cho trang Điểm yếu "Chưa đủ dữ liệu". Gặp bộ cũ thì gieo lại ngay, không đợi cũ một
        // ngày (tài khoản trên Render đã được gieo bộ cũ sáng 02/12).
        var soQuizMau = await db.Quizzes.CountAsync(q => q.UserId == studentId && q.Title.Contains(DemoPlan.Marker), ct);
        var boCu = taiLieu != null && soQuizMau < 2;
        if (taiLieu is DateTime taoLuc && !boCu && taoLuc.AddDays(DemoPlan.Days) > nowUtc.AddDays(-1)) return false;

        try
        {
            var tomTat = await DemoSeeder.SeedAsync(db, studentId, nowUtc, ct);
            logger.LogInformation("DemoAccountSeeder: đã gieo dữ liệu mẫu ({Attempts} lượt làm bài, {Cards} thẻ, {Logs} hoạt động)",
                tomTat.Attempts, tomTat.Flashcards, tomTat.Logs);
            return true;
        }
        catch (DbUpdateException ex)
        {
            db.ChangeTracker.Clear();
            logger.LogWarning(ex, "DemoAccountSeeder: không gieo lại được dữ liệu mẫu — giữ nguyên bộ đang có");
            return false;
        }
    }

    private static async Task<User?> FindMainAdminAsync(AppDbContext db, IConfiguration config, CancellationToken ct)
    {
        var email = config["Admin:Email"]?.Trim().ToLowerInvariant();
        if (string.IsNullOrWhiteSpace(email)) return null;
        return await db.Users.FirstOrDefaultAsync(u => u.Email.ToLower() == email && u.Role == UserRole.Admin && u.IsActive, ct);
    }

    /// <summary>
    /// Khoá học mẫu: tạo khi CHƯA có (theo tên + người tạo), rồi bảo đảm sinh viên thử nghiệm đã ghi danh. Khoá đã có thì
    /// không sửa nội dung — Admin chấm bài có thể đang thử chức năng sửa/ẩn khoá học, ta không giành lại giữa chừng.
    /// </summary>
    private static async Task<Guid> EnsureCourseAsync(AppDbContext db, Guid adminId, Guid studentId, DateTime nowUtc, CancellationToken ct)
    {
        var courseId = await db.Courses
            .Where(c => c.CreatedByUserId == adminId && c.Title == CourseTitle)
            .Select(c => (Guid?)c.Id)
            .FirstOrDefaultAsync(ct);

        if (courseId == null)
        {
            var course = new Course
            {
                Title = CourseTitle,
                Description = "Khoá học mẫu để trải nghiệm luồng khoá học: đọc tài liệu của giảng viên, làm quiz được giao " +
                              "và xem tiến độ. Nội dung gồm chuẩn hoá, khoá, truy vấn lồng nhau, chỉ mục và giao dịch.",
                CreatedByUserId = adminId,
                IsPublished = true,
                CreatedAt = nowUtc
            };
            db.Courses.Add(course);
            AddCourseContent(db, adminId, course.Id, nowUtc);
            await db.SaveChangesAsync(ct);
            courseId = course.Id;
        }

        if (!await db.Enrollments.AnyAsync(e => e.CourseId == courseId && e.UserId == studentId, ct))
        {
            db.Enrollments.Add(new Enrollment { CourseId = courseId.Value, UserId = studentId, CreatedAt = nowUtc });
            await db.SaveChangesAsync(ct);
        }
        return courseId.Value;
    }

    /// <summary>
    /// Một tài liệu (đọc được, các đoạn ghi thẳng vào CSDL) + một quiz 10 câu thật, đã công khai trong khoá.
    /// Chủ đề câu hỏi dùng ĐÚNG tên chủ đề của DemoPlan để Phân tích điểm yếu gộp chung với dữ liệu 30 ngày của sinh viên.
    /// </summary>
    private static void AddCourseContent(AppDbContext db, Guid adminId, Guid courseId, DateTime nowUtc)
    {
        var doc = new Document
        {
            UserId = adminId,
            CourseId = courseId,
            Title = "Bài giảng: Thiết kế cơ sở dữ liệu quan hệ",
            FilePath = "",                                  // không có tệp gốc ⇒ ReprocessRules.HasSourceFile chặn "Xử lý lại"
            FileType = "pdf",
            FileSizeBytes = 0,
            Status = DocumentStatus.Ready,
            Summary = "Tóm tắt năm ý chính của thiết kế cơ sở dữ liệu quan hệ: chuẩn hoá, khoá chính và khoá ngoại, " +
                      "truy vấn lồng nhau, chỉ mục và giao dịch.",
            TotalChunks = BaiGiang.Length,
            TextFormatVersion = Document.CurrentTextFormat,
            CreatedAt = nowUtc
        };
        db.Documents.Add(doc);
        for (var i = 0; i < BaiGiang.Length; i++)
        {
            db.DocumentChunks.Add(new DocumentChunk
            {
                DocumentId = doc.Id,
                ChunkIndex = i,
                Content = BaiGiang[i],
                // Ước lượng thô ~4 ký tự/token như phần chia đoạn; chỉ dùng để hiển thị, không ảnh hưởng tìm kiếm.
                TokenCount = Math.Max(1, BaiGiang[i].Length / 4),
                QdrantPointId = null
            });
        }

        var quiz = new Quiz
        {
            UserId = adminId,
            DocumentId = doc.Id,
            CourseId = courseId,
            IsPublished = true,
            IsActive = true,
            Title = "Quiz chương 1: Thiết kế cơ sở dữ liệu",
            TotalQuestions = CauHoi.Length,
            CreatedAt = nowUtc
        };
        db.Quizzes.Add(quiz);
        for (var i = 0; i < CauHoi.Length; i++)
        {
            var c = CauHoi[i];
            db.Questions.Add(new Question
            {
                QuizId = quiz.Id,
                Type = QuestionType.MultipleChoice,
                Content = c.NoiDung,
                OptionsJson = JsonSerializer.Serialize(c.PhuongAn),
                CorrectAnswer = c.PhuongAn[c.Dung],
                Explanation = c.GiaiThich,
                Topic = c.ChuDe,
                DifficultyLevel = c.DoKho,
                OrderIndex = i
            });
        }
    }

    // ── Nội dung khoá học mẫu ───────────────────────────────────────────────────────────────────────────────────────
    // Viết tay, kiểm từng đáp án. Đáp án đúng đặt rải ở các vị trí khác nhau: quiz thường hiển thị phương án theo đúng thứ
    // tự lưu, để cùng một vị trí thì người làm nhận ra quy luật sau vài câu và điểm không còn nói gì về hiểu biết.

    internal static readonly string[] BaiGiang =
    {
        "Chuẩn hoá dữ liệu. Chuẩn hoá là quá trình tách một bảng lớn thành các bảng nhỏ hơn để loại bỏ dư thừa và tránh " +
        "dị thường khi thêm, sửa, xoá. Bảng đạt dạng chuẩn 1 (1NF) khi mọi thuộc tính chỉ chứa giá trị nguyên tố, không có " +
        "nhóm lặp. Dạng chuẩn 2 (2NF) yêu cầu thêm: mọi thuộc tính không khoá phụ thuộc đầy đủ vào toàn bộ khoá chính chứ " +
        "không chỉ một phần của khoá. Dạng chuẩn 3 (3NF) loại bỏ phụ thuộc bắc cầu: thuộc tính không khoá không được phụ " +
        "thuộc vào một thuộc tính không khoá khác.",

        "Khoá chính và khoá ngoại. Khoá chính xác định duy nhất mỗi dòng trong bảng: giá trị không được trùng và không được " +
        "NULL, mỗi bảng chỉ có một khoá chính (có thể gồm nhiều cột). Khoá ngoại là cột (hoặc nhóm cột) tham chiếu tới khoá " +
        "của bảng khác để bảo đảm toàn vẹn tham chiếu: không thể ghi một mã lớp không tồn tại vào bảng sinh viên. Hành vi " +
        "khi xoá dòng cha (CASCADE, NO ACTION, SET NULL) cần được chọn có chủ ý.",

        "Truy vấn lồng nhau. Truy vấn con là một câu SELECT nằm trong câu lệnh khác. Truy vấn con thường chạy độc lập một lần; " +
        "truy vấn con tương quan tham chiếu tới cột của truy vấn ngoài nên được đánh giá lại cho từng dòng. Cần đặc biệt cẩn " +
        "thận với NOT IN: nếu truy vấn con trả về dù chỉ một giá trị NULL thì điều kiện không bao giờ đúng và kết quả rỗng; " +
        "NOT EXISTS không gặp vấn đề này.",

        "Chỉ mục và hiệu năng. Chỉ mục giúp tìm dòng nhanh mà không phải quét toàn bảng, nhưng mỗi thao tác INSERT, UPDATE, " +
        "DELETE phải cập nhật thêm chỉ mục nên ghi chậm hơn. Trong SQL Server mỗi bảng có tối đa một clustered index vì nó " +
        "quyết định thứ tự lưu vật lý của các dòng; các chỉ mục còn lại là nonclustered. Nên đánh chỉ mục cho cột hay dùng " +
        "trong điều kiện lọc và phép nối.",

        "Giao dịch và khoá. Giao dịch gom nhiều thao tác thành một đơn vị tuân theo ACID: Atomicity (làm trọn hoặc không làm " +
        "gì), Consistency (giữ ràng buộc), Isolation (giao dịch đồng thời không thấy trạng thái dở dang của nhau) và Durability " +
        "(đã COMMIT thì không mất). Mức cô lập thấp có thể gây dirty read — đọc dữ liệu giao dịch khác sửa nhưng chưa COMMIT — " +
        "còn hai giao dịch chờ khoá của nhau là deadlock."
    };

    internal sealed record CauMau(string ChuDe, string NoiDung, string[] PhuongAn, int Dung, string GiaiThich, int DoKho);

    internal static readonly CauMau[] CauHoi =
    {
        new("Chuẩn hoá dữ liệu", "Một bảng đạt dạng chuẩn 1 (1NF) khi nào?",
            new[] { "Có ít nhất một khoá ngoại", "Mọi thuộc tính chỉ chứa giá trị nguyên tố, không có nhóm lặp",
                    "Không có phụ thuộc bắc cầu", "Mọi thuộc tính phụ thuộc đầy đủ vào khoá chính" },
            1, "1NF chỉ đòi hỏi giá trị nguyên tố và không có nhóm lặp; phụ thuộc đầy đủ là điều kiện của 2NF, bắc cầu là của 3NF.", 1),
        new("Chuẩn hoá dữ liệu", "Một bảng đã đạt 2NF vẫn vi phạm 3NF khi tồn tại điều gì?",
            new[] { "Thuộc tính đa trị", "Hai khoá ứng viên", "Phụ thuộc bắc cầu từ khoá chính qua một thuộc tính không khoá",
                    "Phụ thuộc vào một phần của khoá chính" },
            2, "3NF loại bỏ phụ thuộc bắc cầu; phụ thuộc vào một phần khoá đã bị 2NF loại từ trước.", 2),
        new("Khoá chính và khoá ngoại", "Khoá ngoại được dùng chủ yếu để làm gì?",
            new[] { "Bảo đảm toàn vẹn tham chiếu giữa hai bảng", "Tăng tốc mọi truy vấn trên bảng",
                    "Bảo đảm mỗi dòng trong bảng là duy nhất", "Mã hoá dữ liệu nhạy cảm" },
            0, "Khoá ngoại chặn việc tham chiếu tới một dòng không tồn tại; tính duy nhất là việc của khoá chính.", 1),
        new("Khoá chính và khoá ngoại", "Phát biểu nào ĐÚNG về khoá chính?",
            new[] { "Có thể nhận NULL nếu bảng chỉ có một dòng", "Một bảng có thể có nhiều khoá chính",
                    "Bắt buộc là kiểu số nguyên tự tăng", "Không được NULL và không được trùng giá trị" },
            3, "Khoá chính duy nhất và khác NULL; nó có thể gồm nhiều cột và không bắt buộc là số tự tăng.", 1),
        new("Truy vấn lồng nhau", "Truy vấn con tương quan khác truy vấn con thường ở điểm nào?",
            new[] { "Chỉ dùng được trong mệnh đề FROM",
                    "Tham chiếu tới cột của truy vấn ngoài nên được đánh giá lại cho từng dòng",
                    "Luôn trả về đúng một giá trị", "Không dùng được cùng EXISTS" },
            1, "Vì phụ thuộc vào dòng hiện tại của truy vấn ngoài, truy vấn con tương quan được tính lại theo từng dòng.", 2),
        new("Truy vấn lồng nhau", "Điều kiện WHERE MaSV NOT IN (SELECT MaSV FROM DangKy) trả về rỗng bất ngờ khi nào?",
            new[] { "Bảng DangKy không có chỉ mục", "Cột MaSV có kiểu chuỗi",
                    "Truy vấn con trả về nhiều hơn một dòng", "Truy vấn con trả về ít nhất một giá trị NULL" },
            3, "So sánh với NULL cho kết quả UNKNOWN nên NOT IN không bao giờ đúng; dùng NOT EXISTS để tránh.", 3),
        new("Chỉ mục và hiệu năng", "Thêm chỉ mục thường làm CHẬM loại thao tác nào?",
            new[] { "INSERT, UPDATE, DELETE trên bảng đó", "SELECT có WHERE trên cột được đánh chỉ mục",
                    "JOIN trên cột được đánh chỉ mục", "ORDER BY theo cột được đánh chỉ mục" },
            0, "Mỗi lần ghi phải cập nhật thêm cấu trúc chỉ mục; đổi lại các thao tác đọc nhanh hơn.", 2),
        new("Chỉ mục và hiệu năng", "Trong SQL Server, mỗi bảng có tối đa bao nhiêu clustered index?",
            new[] { "Không giới hạn", "Hai", "Một", "Bằng số cột của bảng" },
            2, "Clustered index quyết định thứ tự lưu vật lý của các dòng nên mỗi bảng chỉ có một.", 2),
        new("Giao dịch và khoá", "Tính chất nào của ACID bảo đảm giao dịch hoặc làm trọn vẹn hoặc không làm gì?",
            new[] { "Consistency", "Isolation", "Atomicity", "Durability" },
            2, "Atomicity (tính nguyên tử): giao dịch là một khối không chia cắt.", 1),
        new("Giao dịch và khoá", "Hiện tượng dirty read xảy ra khi nào?",
            new[] { "Hai giao dịch chờ khoá của nhau",
                    "Một giao dịch đọc dữ liệu mà giao dịch khác đã sửa nhưng chưa COMMIT",
                    "Đọc lại cùng một dòng và thấy giá trị đã đổi do giao dịch khác đã COMMIT",
                    "Đọc lại thấy xuất hiện thêm dòng mới" },
            1, "Dirty read là đọc dữ liệu chưa COMMIT; hai giao dịch chờ khoá nhau là deadlock, hai phương án sau là non-repeatable read và phantom.", 2)
    };
}
