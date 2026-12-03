using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Zenith.Application.Common.DTOs.Auth;
using Zenith.Application.Common.Interfaces;
using Zenith.Application.Features.Auth.Commands;
using Zenith.Application.Features.Demo;
using Zenith.Application.Features.Documents.Commands;
using Zenith.Domain.Entities;
using Zenith.Domain.Enums;
using Zenith.Infrastructure.Data;
using Zenith.Web.Tests.HaTang;

namespace Zenith.Web.Tests.HoiQuy;

/// <summary>
/// 🆕 (2026-11-30, đợt 47) Tài khoản thử nghiệm cho buổi chấm online (DemoAccountSeeder) và chốt chặn "Xử lý lại" với tài
/// liệu không có tệp gốc. Chạy trên CSDL SQLite + DI thật của ứng dụng, đăng nhập bằng đúng handler trang đăng nhập dùng.
/// Mỗi test dùng email riêng vì cả collection dùng chung một CSDL.
/// </summary>
[Collection(UngDungCollection.Ten)]
public class HoiQuyDot47Tests
{
    private readonly UngDungFixture _app;
    public HoiQuyDot47Tests(UngDungFixture app) => _app = app;

    private const string MatKhau = "MatKhauThu@2026";
    private static int _so;

    private static (string Sv, string Ad) EmailMoi()
    {
        var n = Interlocked.Increment(ref _so);
        return ($"sv{n}.dot47@test.local", $"ad{n}.dot47@test.local");
    }

    private static IConfiguration CauHinh(params (string K, string? V)[] ds)
        => new ConfigurationBuilder()
            .AddInMemoryCollection(ds.Select(x => new KeyValuePair<string, string?>(x.K, x.V)))
            .Build();

    private static IConfiguration DuCauHinh(string sv, string ad) => CauHinh(
        ("DemoAccounts:Student:Email", sv), ("DemoAccounts:Student:Password", MatKhau),
        ("DemoAccounts:Admin:Email", ad), ("DemoAccounts:Admin:Password", MatKhau));

    private async Task<DemoAccountSeeder.Result> ChayAsync(IConfiguration c, DateTime? luc = null)
    {
        using var scope = _app.Factory.Services.CreateScope();
        return await DemoAccountSeeder.SeedAsync(
            scope.ServiceProvider.GetRequiredService<AppDbContext>(), c,
            scope.ServiceProvider.GetRequiredService<IPasswordHasher>(),
            NullLogger.Instance, luc ?? DateTime.UtcNow);
    }

    private async Task<bool> DangNhapDuocAsync(string email, string matKhau)
    {
        using var scope = _app.Factory.Services.CreateScope();
        var kq = await scope.ServiceProvider.GetRequiredService<LoginCommandHandler>()
            .HandleAsync(new LoginCommand { Dto = new LoginDto { Email = email, Password = matKhau } });
        return kq.IsSuccess;
    }

    [Fact]
    public async Task KhongCauHinh_KhongTaoTaiKhoanNao()
    {
        var truoc = await _app.DocCsdlAsync(db => db.Users.CountAsync());
        var kq = await ChayAsync(CauHinh());
        Assert.Null(kq.StudentId);
        Assert.Null(kq.AdminId);
        Assert.Null(kq.CourseId);
        Assert.Equal(truoc, await _app.DocCsdlAsync(db => db.Users.CountAsync()));
    }

    [Fact]
    public async Task DuCauHinh_TaoMoiVaiTroMotTaiKhoan_DangNhapDuocBangMatKhauCongBo()
    {
        var (sv, ad) = EmailMoi();
        var kq = await ChayAsync(DuCauHinh(sv.ToUpperInvariant(), ad));   // email cấu hình viết hoa vẫn phải khớp

        Assert.NotNull(kq.StudentId);
        Assert.NotNull(kq.AdminId);
        Assert.Equal(UserRole.Student, await _app.DocCsdlAsync(db => db.Users.Where(u => u.Id == kq.StudentId).Select(u => u.Role).FirstAsync()));
        Assert.Equal(UserRole.Admin, await _app.DocCsdlAsync(db => db.Users.Where(u => u.Id == kq.AdminId).Select(u => u.Role).FirstAsync()));
        Assert.True(await DangNhapDuocAsync(sv, MatKhau));
        Assert.True(await DangNhapDuocAsync(ad, MatKhau));
        Assert.False(await DangNhapDuocAsync(sv, MatKhau + "x"));
    }

    [Fact]
    public async Task SinhVienThuNghiem_CoDuLieu30Ngay_VaKhoaHocMauDaGhiDanh()
    {
        var (sv, ad) = EmailMoi();
        var kq = await ChayAsync(DuCauHinh(sv, ad));
        Assert.True(kq.DemoDataSeeded);
        var svId = kq.StudentId!.Value;

        // Dữ liệu 30 ngày: tài liệu, lượt làm bài, thẻ — và tài liệu mẫu được ghi theo định dạng hiện hành.
        var demo = await _app.DocCsdlAsync(db => db.Documents.SingleAsync(d => d.UserId == svId && d.Title.Contains(DemoPlan.Marker)));
        Assert.Equal(Document.CurrentTextFormat, demo.TextFormatVersion);
        Assert.True(await _app.DocCsdlAsync(db => db.QuizAttempts.CountAsync(a => a.UserId == svId)) >= 10);
        Assert.True(await _app.DocCsdlAsync(db => db.Flashcards.CountAsync(f => f.UserId == svId)) > 0);

        // Khoá học mẫu: Admin thử nghiệm làm chủ, đã công khai, sinh viên đã ghi danh.
        var khoa = await _app.DocCsdlAsync(db => db.Courses.SingleAsync(c => c.Id == kq.CourseId));
        Assert.Equal(DemoAccountSeeder.CourseTitle, khoa.Title);
        Assert.Equal(kq.AdminId, khoa.CreatedByUserId);
        Assert.True(khoa.IsPublished);
        Assert.True(await _app.DocCsdlAsync(db => db.Enrollments.AnyAsync(e => e.CourseId == khoa.Id && e.UserId == svId)));

        // Quiz khoá học: 10 câu, đã công khai, đáp án đúng NẰM TRONG phương án, chủ đề trùng chủ đề DemoPlan
        // (để Phân tích điểm yếu gộp chung) và đáp án không dồn vào một vị trí.
        var quiz = await _app.DocCsdlAsync(db => db.Quizzes.Include(q => q.Questions).SingleAsync(q => q.CourseId == khoa.Id));
        Assert.True(quiz.IsPublished && quiz.IsActive);
        Assert.Equal(10, quiz.Questions.Count);
        Assert.Equal(10, quiz.TotalQuestions);
        var chuDe = DemoPlan.Topics.Select(t => t.Name).ToHashSet();
        var viTri = new HashSet<int>();
        foreach (var c in quiz.Questions)
        {
            var pa = JsonSerializer.Deserialize<string[]>(c.OptionsJson)!;
            Assert.Equal(4, pa.Length);
            Assert.Equal(4, pa.Distinct().Count());
            Assert.Contains(c.CorrectAnswer, pa);
            Assert.True(chuDe.Contains(c.Topic), $"chủ đề lạ: {c.Topic}");
            Assert.False(string.IsNullOrWhiteSpace(c.Explanation));
            viTri.Add(Array.IndexOf(pa, c.CorrectAnswer));
        }
        Assert.True(viTri.Count >= 3, "đáp án đúng dồn vào quá ít vị trí");

        var taiLieuKhoa = await _app.DocCsdlAsync(db => db.Documents.Include(d => d.Chunks).SingleAsync(d => d.CourseId == khoa.Id));
        Assert.Equal(DocumentStatus.Ready, taiLieuKhoa.Status);
        Assert.Equal(taiLieuKhoa.TotalChunks, taiLieuKhoa.Chunks.Count);
        Assert.DoesNotContain(DemoPlan.Marker, taiLieuKhoa.Title);   // xem chú thích lớp: không mang nhãn [DEMO]
        Assert.DoesNotContain(DemoPlan.Marker, quiz.Title);
    }

    [Fact]
    public async Task ChayNhieuLanTrongNgay_KhongNhanDoiGiCa()
    {
        var (sv, ad) = EmailMoi();
        var c = DuCauHinh(sv, ad);
        var lan1 = await ChayAsync(c);
        var docLan1 = await _app.DocCsdlAsync(db => db.Documents.Where(d => d.UserId == lan1.StudentId && d.Title.Contains(DemoPlan.Marker)).Select(d => d.Id).SingleAsync());
        var xpLan1 = await _app.DocCsdlAsync(db => db.Users.Where(u => u.Id == lan1.StudentId).Select(u => u.XpPoints).FirstAsync());

        var lan2 = await ChayAsync(c);
        Assert.False(lan2.DemoDataSeeded);
        Assert.Equal(lan1.StudentId, lan2.StudentId);
        Assert.Equal(lan1.CourseId, lan2.CourseId);
        Assert.Equal(docLan1, await _app.DocCsdlAsync(db => db.Documents.Where(d => d.UserId == lan1.StudentId && d.Title.Contains(DemoPlan.Marker)).Select(d => d.Id).SingleAsync()));
        Assert.Equal(1, await _app.DocCsdlAsync(db => db.Courses.CountAsync(k => k.CreatedByUserId == lan1.AdminId && k.Title == DemoAccountSeeder.CourseTitle)));
        Assert.Equal(1, await _app.DocCsdlAsync(db => db.Enrollments.CountAsync(e => e.UserId == lan1.StudentId)));
        Assert.Equal(xpLan1, await _app.DocCsdlAsync(db => db.Users.Where(u => u.Id == lan1.StudentId).Select(u => u.XpPoints).FirstAsync()));
    }

    [Fact]
    public async Task DuLieuMauCuHonMotNgay_GieoLaiMoi_KhongDonXp()
    {
        var (sv, ad) = EmailMoi();
        var c = DuCauHinh(sv, ad);
        var bayGio = DateTime.UtcNow;
        var lan1 = await ChayAsync(c, bayGio.AddDays(-3));
        var svId = lan1.StudentId!.Value;
        var docCu = await _app.DocCsdlAsync(db => db.Documents.Where(d => d.UserId == svId && d.Title.Contains(DemoPlan.Marker)).Select(d => d.Id).SingleAsync());
        var xpCu = await _app.DocCsdlAsync(db => db.Users.Where(u => u.Id == svId).Select(u => u.XpPoints).FirstAsync());

        var lan2 = await ChayAsync(c, bayGio);
        Assert.True(lan2.DemoDataSeeded);
        var docMoi = await _app.DocCsdlAsync(db => db.Documents.Where(d => d.UserId == svId && d.Title.Contains(DemoPlan.Marker)).Select(d => d.Id).SingleAsync());
        Assert.NotEqual(docCu, docMoi);
        // Lượt làm bài gần nhất phải là "hôm nay" theo mốc mới, không phải 3 ngày trước.
        var ganNhat = await _app.DocCsdlAsync(db => db.QuizAttempts.Where(a => a.UserId == svId).MaxAsync(a => a.CompletedAt));
        Assert.True(ganNhat > bayGio.AddDays(-2));
        Assert.Equal(xpCu, await _app.DocCsdlAsync(db => db.Users.Where(u => u.Id == svId).Select(u => u.XpPoints).FirstAsync()));
    }

    [Fact]
    public async Task GieoLai_KhiNguoiChamDaMoPhienHoiDapVaTaoQuizTuTaiLieuMau_VanThanhCong_GiuQuizCuaNguoiDung()
    {
        var (sv, ad) = EmailMoi();
        var c = DuCauHinh(sv, ad);
        var bayGio = DateTime.UtcNow;
        var lan1 = await ChayAsync(c, bayGio.AddDays(-3));
        var svId = lan1.StudentId!.Value;
        var docCu = await _app.DocCsdlAsync(db => db.Documents.Where(d => d.UserId == svId && d.Title.Contains(DemoPlan.Marker)).Select(d => d.Id).SingleAsync());

        // Người chấm mở "Đọc + hỏi" (phiên hỏi đáp gắn tài liệu mẫu) và "Tạo quiz" từ tài liệu mẫu rồi làm bài — cả hai
        // đều bị khoá ngoại NoAction trỏ vào tài liệu, trước đây chặn luôn việc gieo lại.
        var quizNguoiDung = await _app.DocCsdlAsync(async db =>
        {
            db.ChatSessions.Add(new ChatSession { UserId = svId, DocumentId = docCu, Title = "Phiên của người chấm", LastActiveAt = bayGio });
            var q = new Quiz { UserId = svId, DocumentId = docCu, Title = "Quiz người chấm tự tạo", TotalQuestions = 1, IsActive = true };
            db.Quizzes.Add(q);
            db.Questions.Add(new Question { QuizId = q.Id, Content = "Câu?", OptionsJson = "[\"A\",\"B\"]", CorrectAnswer = "A", Topic = "Chuẩn hoá dữ liệu" });
            db.QuizAttempts.Add(new QuizAttempt { UserId = svId, QuizId = q.Id, Score = 100, CorrectCount = 1, TotalCount = 1, AnswersJson = "{}", CompletedAt = bayGio });
            await db.SaveChangesAsync();
            return q.Id;
        });

        var lan2 = await ChayAsync(c, bayGio);
        Assert.True(lan2.DemoDataSeeded);
        Assert.NotEqual(docCu, await _app.DocCsdlAsync(db => db.Documents.Where(d => d.UserId == svId && d.Title.Contains(DemoPlan.Marker)).Select(d => d.Id).SingleAsync()));
        Assert.False(await _app.DocCsdlAsync(db => db.ChatSessions.AnyAsync(s => s.DocumentId == docCu)));
        // Quiz và lượt làm bài THẬT của người dùng còn nguyên, chỉ mất liên kết tới tài liệu mẫu đã bị thay.
        var q2 = await _app.DocCsdlAsync(db => db.Quizzes.SingleAsync(q => q.Id == quizNguoiDung));
        Assert.Null(q2.DocumentId);
        Assert.True(await _app.DocCsdlAsync(db => db.QuizAttempts.AnyAsync(a => a.QuizId == quizNguoiDung)));
    }

    [Fact]
    public async Task TaiKhoanMangBoDuLieuCu_MotQuizMau_GieoLaiNgayKhongDoiMotNgay()
    {
        var (sv, ad) = EmailMoi();
        var c = DuCauHinh(sv, ad);
        var lan1 = await ChayAsync(c);
        var svId = lan1.StudentId!.Value;

        // Dựng lại đúng hình dạng bộ cũ (trước 02/12): một tài liệu + MỘT quiz mẫu, gieo trong ngày hôm nay.
        await _app.GhiCsdlAsync(async db =>
        {
            await DemoSeeder.ClearAsync(db, svId);
            var d = new Document { UserId = svId, Title = DemoPlan.Marker + " Cơ sở dữ liệu — Chương 3", FilePath = "", FileType = "pdf", Status = DocumentStatus.Ready, CreatedAt = DateTime.UtcNow.AddDays(-DemoPlan.Days) };
            db.Documents.Add(d);
            db.Quizzes.Add(new Quiz { UserId = svId, DocumentId = d.Id, Title = DemoPlan.Marker + " Kiểm tra chương 3", TotalQuestions = 0, IsActive = true });
            await db.SaveChangesAsync();
        });

        var lan2 = await ChayAsync(c);
        Assert.True(lan2.DemoDataSeeded);
        Assert.True(await _app.DocCsdlAsync(db => db.Quizzes.CountAsync(q => q.UserId == svId && q.Title.Contains(DemoPlan.Marker))) >= 15);
    }

    [Fact]
    public async Task NguoiChamDoiMatKhauVaKhoaTaiKhoan_KhoiDongLaiThiTraVeTrangThaiCongBo()
    {
        var (sv, ad) = EmailMoi();
        var c = DuCauHinh(sv, ad);
        var lan1 = await ChayAsync(c);

        string bamKhac;
        using (var scope = _app.Factory.Services.CreateScope())
            bamKhac = scope.ServiceProvider.GetRequiredService<IPasswordHasher>().Hash("MatKhauKhac@123");
        await _app.DocCsdlAsync(async db =>
        {
            var u = await db.Users.FirstAsync(x => x.Id == lan1.StudentId);
            u.PasswordHash = bamKhac;
            u.IsActive = false;
            u.RefreshToken = "phien-cu";
            u.RefreshTokenExpiry = DateTime.UtcNow.AddDays(7);
            return await db.SaveChangesAsync();
        });
        Assert.False(await DangNhapDuocAsync(sv, MatKhau));

        await ChayAsync(c);
        // Kiểm phiên cũ đã bị thu hồi TRƯỚC khi đăng nhập lại (đăng nhập sẽ cấp refresh token mới).
        var sau = await _app.DocCsdlAsync(db => db.Users.FirstAsync(x => x.Id == lan1.StudentId));
        Assert.True(sau.IsActive);
        Assert.Null(sau.RefreshToken);
        Assert.True(await DangNhapDuocAsync(sv, MatKhau));
    }

    [Fact]
    public async Task EmailSinhVienThuNghiemTrungAdminThat_KhongHaQuyen_KhongDoDuLieuMau()
    {
        var (sv, _) = EmailMoi();
        var adminThat = await _app.DocCsdlAsync(async db =>
        {
            var u = new User { FullName = "Admin thật", Email = sv, PasswordHash = "khong-doi", Role = UserRole.Admin, RowVersion = new byte[8] };
            db.Users.Add(u);
            await db.SaveChangesAsync();
            return u.Id;
        });

        var kq = await ChayAsync(CauHinh(("DemoAccounts:Student:Email", sv), ("DemoAccounts:Student:Password", MatKhau)));
        Assert.Null(kq.StudentId);
        var sau = await _app.DocCsdlAsync(db => db.Users.FirstAsync(x => x.Id == adminThat));
        Assert.Equal(UserRole.Admin, sau.Role);
        Assert.Equal("khong-doi", sau.PasswordHash);
        Assert.False(await _app.DocCsdlAsync(db => db.Documents.AnyAsync(d => d.UserId == adminThat)));
    }

    [Fact]
    public async Task MatKhauNganHonTrangDangKy_BoQua()
    {
        var (sv, _) = EmailMoi();
        var kq = await ChayAsync(CauHinh(("DemoAccounts:Student:Email", sv), ("DemoAccounts:Student:Password", "1234567")));
        Assert.Null(kq.StudentId);
        Assert.False(await _app.DocCsdlAsync(db => db.Users.AnyAsync(u => u.Email == sv)));
    }

    [Fact]
    public async Task KhongCoAdminThuNghiem_DungAdminChinhLamChuKhoaHoc()
    {
        var (sv, ad) = EmailMoi();
        var adminChinh = await _app.DocCsdlAsync(async db =>
        {
            var u = new User { FullName = "Admin chính", Email = ad, PasswordHash = "x", Role = UserRole.Admin, RowVersion = new byte[8] };
            db.Users.Add(u);
            await db.SaveChangesAsync();
            return u.Id;
        });

        var kq = await ChayAsync(CauHinh(("DemoAccounts:Student:Email", sv), ("DemoAccounts:Student:Password", MatKhau), ("Admin:Email", ad)));
        Assert.Null(kq.AdminId);
        Assert.NotNull(kq.CourseId);
        Assert.Equal(adminChinh, await _app.DocCsdlAsync(db => db.Courses.Where(k => k.Id == kq.CourseId).Select(k => k.CreatedByUserId).FirstAsync()));
    }

    // ── 🆕 (2026-12-02) Bộ dữ liệu mẫu theo mô hình bằng chứng đợt 46 ─────────────────────────────────────────────────

    [Fact]
    public async Task DuLieuMau_NhatQuan_TungLuotKhopDapAn_BanSaoTroVeCauGoc()
    {
        var (sv, ad) = EmailMoi();
        var kq = await ChayAsync(DuCauHinh(sv, ad));
        var svId = kq.StudentId!.Value;
        var quizzes = await _app.DocCsdlAsync(db => db.Quizzes.Include(q => q.Questions)
            .Where(q => q.UserId == svId && q.Title.Contains(DemoPlan.Marker)).ToListAsync());
        Assert.True(quizzes.Count >= 15, $"chỉ có {quizzes.Count} buổi luyện tập");
        var tatCaCau = quizzes.SelectMany(q => q.Questions).ToDictionary(q => q.Id);
        foreach (var quiz in quizzes)
        {
            Assert.Equal(quiz.TotalQuestions, quiz.Questions.Count);
            foreach (var c in quiz.Questions)
            {
                var pa = JsonSerializer.Deserialize<string[]>(c.OptionsJson)!;
                Assert.Equal(4, pa.Distinct().Count());
                Assert.Contains(c.CorrectAnswer, pa);
                if (c.SourceQuestionId is Guid goc)
                {
                    // Bản sao ôn lại phải trỏ về một câu gốc có thật, cùng nội dung và đáp án.
                    Assert.True(tatCaCau.TryGetValue(goc, out var g), "câu gốc không tồn tại");
                    Assert.Null(g!.SourceQuestionId);
                    Assert.Equal(g.CorrectAnswer, c.CorrectAnswer);
                }
            }
        }
        // Điểm, số câu đúng và AnswersJson của mỗi lượt nói cùng một điều.
        var luot = await _app.DocCsdlAsync(db => db.QuizAttempts.Where(a => a.UserId == svId).ToListAsync());
        Assert.Equal(DemoPlan.BuildAttempts(DemoPlan.BuildDays()).Count, luot.Count);
        foreach (var a in luot)
        {
            var traLoi = JsonSerializer.Deserialize<Dictionary<Guid, string>>(a.AnswersJson)!;
            Assert.Equal(a.TotalCount, traLoi.Count);
            Assert.Equal(a.CorrectCount, traLoi.Count(x => tatCaCau[x.Key].CorrectAnswer == x.Value));
            Assert.Equal(a.CorrectCount * 100 / a.TotalCount, a.Score);
            Assert.False(string.IsNullOrEmpty(a.QuestionTimingsJson));
        }
    }

    [Fact]
    public async Task DuLieuMau_TrangDiemYeu_DuBangChung_CoChuDeYeuVaChuDeVung()
    {
        var (sv, ad) = EmailMoi();
        var kq = await ChayAsync(DuCauHinh(sv, ad));
        var nguoi = _app.DangNhap(await _app.DocCsdlAsync(db => db.Users.FirstAsync(u => u.Id == kq.StudentId)));
        var (ma, than) = await nguoi.GetTextAsync("/analysis");
        Assert.Equal(200, ma);
        var chu = System.Net.WebUtility.HtmlDecode(than);
        // Bản trước (một quiz 10 câu làm 20 lần) chỉ còn 2 câu lần-đầu mỗi chủ đề ⇒ trang báo "Chưa đủ dữ liệu".
        Assert.DoesNotContain("Chưa đủ dữ liệu để chẩn đoán", chu);
        Assert.DoesNotContain("Chưa đủ dữ liệu để chỉ ra điểm yếu", chu);
        Assert.Contains("Chuẩn hoá dữ liệu", chu);
        Assert.Contains("Vững", chu);
    }

    [Fact]
    public async Task TenTaiKhoanThuNghiem_LaTenNguoiThat_TenCuDuocDoi()
    {
        var (sv, ad) = EmailMoi();
        var kq = await ChayAsync(DuCauHinh(sv, ad));
        Assert.Equal(DemoAccountSeeder.DefaultStudentName, await _app.DocCsdlAsync(db => db.Users.Where(u => u.Id == kq.StudentId).Select(u => u.FullName).FirstAsync()));
        Assert.Equal(DemoAccountSeeder.DefaultAdminName, await _app.DocCsdlAsync(db => db.Users.Where(u => u.Id == kq.AdminId).Select(u => u.FullName).FirstAsync()));

        // Tài khoản tạo bởi bản 30/11 mang tên "Sinh viên (thử nghiệm)" ⇒ trang Tổng quan chào "NGHIỆM)". Khởi động lại phải đổi.
        await _app.DocCsdlAsync(async db =>
        {
            var u = await db.Users.FirstAsync(x => x.Id == kq.StudentId);
            u.FullName = "Sinh viên (thử nghiệm)";
            return await db.SaveChangesAsync();
        });
        await ChayAsync(CauHinh(("DemoAccounts:Student:Email", sv), ("DemoAccounts:Student:Password", MatKhau),
                                ("DemoAccounts:Student:FullName", "Sinh viên thử nghiệm")));
        Assert.Equal(DemoAccountSeeder.DefaultStudentName, await _app.DocCsdlAsync(db => db.Users.Where(u => u.Id == kq.StudentId).Select(u => u.FullName).FirstAsync()));
    }

    // ── Chốt chặn "Xử lý lại" ─────────────────────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task XuLyLai_TaiLieuKhongCoTepGoc_BiTuChoi_TrangThaiGiuNguyen()
    {
        var (sv, ad) = EmailMoi();
        var kq = await ChayAsync(DuCauHinh(sv, ad));
        var svId = kq.StudentId!.Value;
        var docId = await _app.DocCsdlAsync(db => db.Documents.Where(d => d.UserId == svId).Select(d => d.Id).SingleAsync());

        using (var scope = _app.Factory.Services.CreateScope())
        {
            var h = scope.ServiceProvider.GetRequiredService<ReprocessDocumentCommandHandler>();
            Assert.False((await h.HandleAsync(new ReprocessDocumentCommand { UserId = svId, DocumentId = docId })).IsSuccess);
            // "Đánh chỉ mục lại tất cả" — đúng nút sẽ bấm sau khi đổi cụm Qdrant.
            Assert.False((await h.HandleAsync(new ReprocessDocumentCommand { UserId = svId })).IsSuccess);
        }
        Assert.Equal(DocumentStatus.Ready, await _app.DocCsdlAsync(db => db.Documents.Where(d => d.Id == docId).Select(d => d.Status).FirstAsync()));
    }

    [Fact]
    public async Task ManDoc_TaiLieuMau_KhongHienDaiDinhDangCu_TaiLieuThatCuThiVanHien()
    {
        var (sv, ad) = EmailMoi();
        var kq = await ChayAsync(DuCauHinh(sv, ad));
        var svId = kq.StudentId!.Value;
        var demoId = await _app.DocCsdlAsync(db => db.Documents.Where(d => d.UserId == svId).Select(d => d.Id).SingleAsync());

        // Tài liệu THẬT (có tệp gốc) xử lý theo định dạng cũ: dải cảnh báo + nút xử lý lại vẫn phải còn.
        var thatId = await _app.DocCsdlAsync(async db =>
        {
            var d = new Document { UserId = svId, Title = "Tài liệu thật định dạng cũ", FilePath = "https://res.cloudinary.com/x/raw/upload/a.pdf", FileType = "pdf", Status = DocumentStatus.Ready, TotalChunks = 1, TextFormatVersion = 0 };
            db.Documents.Add(d);
            db.DocumentChunks.Add(new DocumentChunk { DocumentId = d.Id, ChunkIndex = 0, Content = "Đoạn văn của tài liệu thật.", TokenCount = 6 });
            await db.SaveChangesAsync();
            return d.Id;
        });

        var nguoi = _app.DangNhap(await _app.DocCsdlAsync(db => db.Users.FirstAsync(u => u.Id == svId)));
        var (ma1, than1) = await nguoi.GetTextAsync($"/document/read/{demoId}");
        Assert.Equal(200, ma1);
        Assert.DoesNotContain("reader-legacy", than1);

        var (ma2, than2) = await nguoi.GetTextAsync($"/document/read/{thatId}");
        Assert.Equal(200, ma2);
        Assert.Contains("reader-legacy", than2);
    }

    [Fact]
    public async Task SinhVienThuNghiem_MoDuocTrangKhoaHocMau()
    {
        var (sv, ad) = EmailMoi();
        var kq = await ChayAsync(DuCauHinh(sv, ad));
        var nguoi = _app.DangNhap(await _app.DocCsdlAsync(db => db.Users.FirstAsync(u => u.Id == kq.StudentId)));

        var (ma, than) = await nguoi.GetTextAsync($"/course/detail/{kq.CourseId}");
        Assert.Equal(200, ma);
        // Razor mã hoá ký tự có dấu thành &#x…; — giải mã trước khi tìm chữ.
        var chu = System.Net.WebUtility.HtmlDecode(than);
        Assert.Contains("Quiz chương 1: Thiết kế cơ sở dữ liệu", chu);
        Assert.Contains("Bài giảng: Thiết kế cơ sở dữ liệu quan hệ", chu);
    }

    [Fact]
    public async Task GioHocHieuQua_TinhTheoGioVietNam_KhongPhaiGioUtc()
    {
        // Chạy thử trên web thật 02/12: làm bài lúc 19:50 tối (giờ Việt Nam) mà trang Điểm yếu ghi "12h – 13h".
        var (sv, _) = EmailMoi();
        var userId = await _app.DocCsdlAsync(async db =>
        {
            var u = new User { Email = sv, FullName = "Người thử giờ học", PasswordHash = "x", Role = UserRole.Student, IsActive = true };
            db.Users.Add(u);
            // Ba lượt học lúc 12:50 UTC = 19:50 giờ Việt Nam, một lượt lúc 02:00 UTC = 09:00.
            foreach (var phut in new[] { 50, 52, 55 })
                db.UserActivityLogs.Add(new UserActivityLog { UserId = u.Id, Action = "SubmitQuiz:x", Timestamp = new DateTime(2026, 12, 2, 12, phut, 0, DateTimeKind.Utc) });
            db.UserActivityLogs.Add(new UserActivityLog { UserId = u.Id, Action = "SubmitQuiz:y", Timestamp = new DateTime(2026, 12, 2, 2, 0, 0, DateTimeKind.Utc) });
            await db.SaveChangesAsync();
            return u.Id;
        });
        var gio = await _app.DocCsdlAsync(db => new Zenith.Infrastructure.Repositories.ActivityLogRepository(db).GetBestStudyHourAsync(userId));
        Assert.Equal(19, gio);
    }
}
