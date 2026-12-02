using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Zenith.Application.Common;
using Zenith.Application.Common.DTOs.Auth;
using Zenith.Application.Common.DTOs.Quiz;
using Zenith.Application.Common.Interfaces;
using Zenith.Application.Features.Auth.Commands;
using Zenith.Application.Features.Quizzes;
using Zenith.Application.Features.Quizzes.Commands;
using Zenith.Domain.Entities;
using Zenith.Domain.Enums;
using Zenith.Domain.Interfaces;
using Zenith.Domain.Interfaces.Repositories;
using Zenith.Web.Helpers;
using Zenith.Web.Tests.HaTang;

namespace Zenith.Web.Tests.HoiQuy;

/// <summary>
/// 🆕 (2026-11-25, đợt 45) Hồi quy cho các lỗi của bản review đợt 45 — mỗi test chạy đúng kịch bản gây lỗi qua cả ứng
/// dụng (route, model binder, service, CSDL), để lần sau ai sửa lại đúng chỗ đó thì test đỏ và tên test nói luôn lỗ hổng.
/// Trước đợt này 1.900+ test không test nào chạm hai lỗi toàn vẹn điểm số (#1 farm XP, #2 dò đáp án bài thích ứng).
/// </summary>
[Collection(UngDungCollection.Ten)]
public class HoiQuyDot45Tests
{
    private readonly UngDungFixture _app;
    public HoiQuyDot45Tests(UngDungFixture app) => _app = app;

    private static List<KeyValuePair<string, string>> F(params (string K, string V)[] ds)
        => ds.Select(x => new KeyValuePair<string, string>(x.K, x.V)).ToList();

    private const string Dung = "Phương án A";
    private const string Sai = "Phương án B";
    private static readonly string PhuongAn = JsonSerializer.Serialize(new[] { "Phương án A", "Phương án B", "Phương án C", "Phương án D" });

    /// <summary>Quiz riêng của một người: <paramref name="soCau"/> câu trắc nghiệm, đáp án đúng luôn là "Phương án A".</summary>
    private async Task<(Guid Quiz, List<Guid> Cau)> TaoQuizAsync(Guid userId, bool thichUng, int soCau = 5, int doDai = 3)
    {
        var quiz = new Quiz
        {
            UserId = userId, Title = "Quiz đợt 45 " + Guid.NewGuid().ToString("N")[..6], TotalQuestions = soCau,
            IsActive = true, IsAdaptive = thichUng, AdaptiveLength = thichUng ? doDai : 0
        };
        for (var i = 0; i < soCau; i++)
            quiz.Questions.Add(new Question
            {
                Content = "Câu hỏi " + i, OptionsJson = PhuongAn, CorrectAnswer = Dung, Topic = "Chủ đề " + (i % 2),
                Type = QuestionType.MultipleChoice, DifficultyLevel = 1 + i % 3, OrderIndex = i
            });
        await _app.GhiCsdlAsync(async db => { db.Quizzes.Add(quiz); await Task.CompletedTask; });
        var cau = await _app.DocCsdlAsync(db => db.Questions.Where(q => q.QuizId == quiz.Id).OrderBy(q => q.OrderIndex).Select(q => q.Id).ToListAsync());
        return (quiz.Id, cau);
    }

    private async Task<Zenith.Application.Common.Result<QuizResultDto>> NopAsync(Guid userId, Guid quiz, Dictionary<Guid, string> dapAn)
    {
        using var scope = _app.Factory.Services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<SubmitQuizCommandHandler>().HandleAsync(new SubmitQuizCommand
        {
            UserId = userId,
            Dto = new SubmitQuizDto { QuizId = quiz, TimeTakenSeconds = 60, Answers = dapAn, QuestionTimingsJson = "{}" }
        });
    }

    private Task<int> XpAsync(Guid userId)
        => _app.DocCsdlAsync(db => db.Users.Where(u => u.Id == userId).Select(u => u.XpPoints).FirstAsync());

    private Task<QuizStart?> MocMoAsync(Guid userId, Guid quiz)
        => _app.DocCsdlAsync(db => db.QuizStarts.AsNoTracking()
            .Where(s => s.UserId == userId && s.QuizId == quiz && s.ConsumedAt == null)
            .OrderByDescending(s => s.StartedAt).FirstOrDefaultAsync());

    // ── #1 Farm XP qua "Làm lại câu sai" ─────────────────────────────────────────────────────────

    [Fact]
    public async Task Lam_lai_cau_sai_bam_nhieu_lan_chi_tao_mot_bai_va_bai_do_khong_cong_XP()
    {
        var p = await _app.NguoiMoiAsync();
        var (quiz, cau) = await TaoQuizAsync(p.UserId, thichUng: false);
        var luot = await NopAsync(p.UserId, quiz, cau.ToDictionary(c => c, c => c == cau[0] ? Sai : Dung));
        Assert.True(luot.IsSuccess, luot.Message);
        var maLuot = luot.Data!.AttemptId;

        async Task<Guid> LamLaiAsync()
        {
            using var scope = _app.Factory.Services.CreateScope();
            var kq = await scope.ServiceProvider.GetRequiredService<CreateRetryQuizCommandHandler>()
                .HandleAsync(new CreateRetryQuizCommand { UserId = p.UserId, AttemptId = maLuot });
            Assert.True(kq.IsSuccess, kq.Message);
            return kq.Data!.Id;
        }
        var lan1 = await LamLaiAsync();
        var lan2 = await LamLaiAsync();

        // Triệu chứng trước đợt 45: mỗi cú bấm tạo một bài mới ⇒ N tab là N bài, mỗi bài +XP ở lượt đầu.
        Assert.Equal(lan1, lan2);
        Assert.Equal(1, await _app.DocCsdlAsync(db => db.Quizzes.CountAsync(q => q.RetryOfAttemptId == maLuot)));

        // Đúng đường người dùng bấm nút (POST /quiz/retry): cũng quay về chính bài đó.
        var res = await p.PostFormAsync("/quiz/retry", F(("attemptId", maLuot.ToString())));
        Assert.Equal(HttpStatusCode.Redirect, res.StatusCode);
        Assert.Contains(lan1.ToString(), res.Headers.Location?.OriginalString ?? "", StringComparison.OrdinalIgnoreCase);

        // Nộp đúng hết bài làm lại ⇒ lượt vẫn được lưu (phân tích điểm yếu cần) nhưng XP không đổi.
        var xpTruoc = await XpAsync(p.UserId);
        var cauLamLai = await _app.DocCsdlAsync(db => db.Questions.Where(q => q.QuizId == lan1).Select(q => q.Id).ToListAsync());
        var kqLamLai = await NopAsync(p.UserId, lan1, cauLamLai.ToDictionary(c => c, _ => Dung));
        Assert.True(kqLamLai.IsSuccess, kqLamLai.Message);
        Assert.True(kqLamLai.Data!.IsRetryQuiz);
        Assert.Equal(100, kqLamLai.Data.Score);
        Assert.Equal(xpTruoc, await XpAsync(p.UserId));
    }

    // ── #2 Bài thích ứng: dò đáp án bằng cách sửa câu đã trả lời ────────────────────────────────

    [Fact]
    public async Task Bai_thich_ung_khong_doi_duoc_dap_an_da_chot_va_nop_cham_theo_ban_may_chu()
    {
        var p = await _app.NguoiMoiAsync();
        var (quiz, _) = await TaoQuizAsync(p.UserId, thichUng: true, soCau: 5, doDai: 3);

        Assert.Equal(HttpStatusCode.OK, (await p.GetAsync($"/Quiz/Take/{quiz}")).StatusCode);
        var cau1 = (await MocMoAsync(p.UserId, quiz))?.ServedQuestionId;
        Assert.NotNull(cau1);

        // Trả lời SAI câu đang phục vụ ⇒ được chốt, máy chủ chuyển sang câu khác.
        var r1 = await p.PostFormAsync("/quiz/next", F(("quizId", quiz.ToString()), ("questionId", cau1!.Value.ToString()), ("answer", Sai)));
        Assert.Equal(HttpStatusCode.OK, r1.StatusCode);
        var cau2 = (await MocMoAsync(p.UserId, quiz))?.ServedQuestionId;
        Assert.NotNull(cau2);
        Assert.NotEqual(cau1, cau2);

        // Cách dò cũ: gửi lại câu 1 với đáp án khác rồi nhìn năng lực ước lượng đổi theo. Nay bị bỏ qua hẳn.
        var r2 = await p.PostFormAsync("/quiz/next", F(("quizId", quiz.ToString()), ("questionId", cau1.Value.ToString()), ("answer", Dung)));
        Assert.Equal(HttpStatusCode.OK, r2.StatusCode);
        var moc = await MocMoAsync(p.UserId, quiz);
        Assert.Equal(cau2, moc!.ServedQuestionId);
        var tienTrinh = AdaptiveProgress.Read(moc.AdaptiveAnswersJson);
        Assert.Single(tienTrinh);
        Assert.Equal(Sai, tienTrinh[0].Value);

        // Nộp kèm đáp án "đã sửa" cho câu 1 ⇒ chấm theo bản máy chủ giữ, chỉ nhận thêm đáp án của câu đang phục vụ.
        var form = F(("QuizId", quiz.ToString()), ("TimeTakenSeconds", "60"), ("RanOutOfTime", "false"), ("QuestionTimingsJson", "{}"),
            ("Answers[0].Key", cau1.Value.ToString()), ("Answers[0].Value", Dung),
            ("Answers[1].Key", cau2!.Value.ToString()), ("Answers[1].Value", Dung));
        var nop = await p.PostFormAsync("/quiz/submit", form);
        Assert.Equal(HttpStatusCode.Redirect, nop.StatusCode);
        Assert.Contains("Result", nop.Headers.Location?.OriginalString ?? "", StringComparison.OrdinalIgnoreCase);

        var luot = await _app.DocCsdlAsync(db => db.QuizAttempts.SingleAsync(a => a.UserId == p.UserId && a.QuizId == quiz));
        var daLuu = JsonSerializer.Deserialize<Dictionary<Guid, string>>(luot.AnswersJson)!;
        Assert.Equal(Sai, daLuu[cau1.Value]);
        Assert.Equal(Dung, daLuu[cau2.Value]);
        Assert.Equal(1, luot.CorrectCount);
    }

    [Fact]
    public async Task Nop_bai_thich_ung_khi_chua_mo_luot_nao_bi_tu_choi()
    {
        // POST thẳng tới Submit mà chưa từng mở trang làm bài: không có tiến trình nào ở máy chủ để chấm. Nhận
        // dto.Answers lúc này là mở lại đúng lỗ hổng #2 (chọn sẵn mọi đáp án đúng đã dò được).
        var p = await _app.NguoiMoiAsync();
        var (quiz, cau) = await TaoQuizAsync(p.UserId, thichUng: true);

        var kq = await NopAsync(p.UserId, quiz, cau.ToDictionary(c => c, _ => Dung));

        Assert.False(kq.IsSuccess);
        Assert.Equal(0, await _app.DocCsdlAsync(db => db.QuizAttempts.CountAsync(a => a.UserId == p.UserId && a.QuizId == quiz)));
    }

    // ── #13 Bảng xếp hạng: lượt đầu, không tính bài làm lại ─────────────────────────────────────

    [Fact]
    public async Task Bang_xep_hang_chi_tinh_luot_dau_va_bo_qua_bai_lam_lai()
    {
        var p = await _app.NguoiMoiAsync();
        var (quiz, _) = await TaoQuizAsync(p.UserId, thichUng: false);
        var lamLai = new Quiz { UserId = p.UserId, Title = "Làm lại câu sai: thử", TotalQuestions = 1, IsActive = true, RetryOfAttemptId = Guid.NewGuid() };
        var bayGio = DateTime.UtcNow;
        await _app.GhiCsdlAsync(async db =>
        {
            db.Quizzes.Add(lamLai);
            await db.SaveChangesAsync();
            db.QuizAttempts.AddRange(
                new QuizAttempt { UserId = p.UserId, QuizId = quiz, Score = 40, TotalCount = 5, CorrectCount = 2, CompletedAt = bayGio.AddMinutes(-30), AnswersJson = "{}" },
                // Lượt thứ hai trên cùng bài (đã biết đáp án) — không được kéo điểm trung bình lên.
                new QuizAttempt { UserId = p.UserId, QuizId = quiz, Score = 100, TotalCount = 5, CorrectCount = 5, CompletedAt = bayGio.AddMinutes(-10), AnswersJson = "{}" },
                // Bài làm lại câu sai — luyện tập, không vào bảng.
                new QuizAttempt { UserId = p.UserId, QuizId = lamLai.Id, Score = 100, TotalCount = 1, CorrectCount = 1, CompletedAt = bayGio.AddMinutes(-5), AnswersJson = "{}" });
        });

        using var scope = _app.Factory.Services.CreateScope();
        var uow = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();
        var dong = (await uow.Quizzes.GetLeaderboardRowsAsync(null)).Single(r => r.UserId == p.UserId);

        Assert.Equal(1, dong.AttemptCount);
        Assert.Equal(40.0, dong.AverageScore);
        Assert.Equal(40, dong.BestScore);
    }

    // ── #4 Danh mục khoá học: đếm trong SQL ──────────────────────────────────────────────────────

    [Fact]
    public async Task Danh_muc_khoa_hoc_dem_dung_tai_lieu_va_hoc_vien()
    {
        var p = await _app.NguoiMoiAsync();
        var khac = await _app.NguoiMoiAsync();
        var khoa = new Course { Title = "Khoá đợt 45 " + Guid.NewGuid().ToString("N")[..6], CreatedByUserId = _app.Mau.Admin.Id, IsPublished = true };
        await _app.GhiCsdlAsync(async db =>
        {
            db.Courses.Add(khoa);
            await db.SaveChangesAsync();
            for (var i = 0; i < 2; i++)
                db.Documents.Add(new Document { UserId = _app.Mau.Admin.Id, Title = "Tài liệu khoá " + i, FilePath = "x", FileType = "pdf", Status = DocumentStatus.Ready, CourseId = khoa.Id });
            db.Enrollments.AddRange(new Enrollment { CourseId = khoa.Id, UserId = p.UserId }, new Enrollment { CourseId = khoa.Id, UserId = khac.UserId });
        });

        using (var scope = _app.Factory.Services.CreateScope())
        {
            var so = await scope.ServiceProvider.GetRequiredService<IUnitOfWork>().Courses.GetCatalogCountsAsync();
            Assert.Equal(new CourseCatalogCounts(2, 2), so[khoa.Id]);
        }

        var (ma, than) = await p.GetTextAsync("/course");
        Assert.Equal(200, ma);
        Assert.Contains(khoa.Title, WebUtility.HtmlDecode(than));
    }

    // ── #12 GET không có tác dụng phụ ────────────────────────────────────────────────────────────

    [Fact]
    public async Task Mo_trang_phan_tich_khong_ghi_anh_diem_yeu_nop_bai_moi_ghi()
    {
        var (p, _, _) = await _app.NguoiCoDuLieuDemoAsync();
        Task<int> DemAnhAsync() => _app.DocCsdlAsync(db => db.WeaknessSnapshots.CountAsync(s => s.UserId == p.UserId));
        // Ảnh gần nhất cũ hơn 6 giờ ⇒ bản cũ sẽ ghi một ảnh ngay ở lần mở trang đầu tiên.
        await _app.GhiCsdlAsync(async db =>
        {
            foreach (var a in await db.WeaknessSnapshots.Where(s => s.UserId == p.UserId).ToListAsync()) a.SnapshotDate = DateTime.UtcNow.AddDays(-1);
        });
        var truoc = await DemAnhAsync();

        Assert.Equal(200, (await p.GetTextAsync("/analysis")).Ma);
        Assert.Equal(200, (await p.GetTextAsync("/analysis")).Ma);
        Assert.Equal(truoc, await DemAnhAsync());

        // Nộp bài là lúc ảnh có thể khác ⇒ ghi đúng một ảnh; nộp tiếp ngay sau đó (chưa đủ 6 giờ) thì không ghi thêm.
        var (quiz, cau) = await TaoQuizAsync(p.UserId, thichUng: false);
        Assert.True((await NopAsync(p.UserId, quiz, cau.ToDictionary(c => c, _ => Dung))).IsSuccess);
        Assert.Equal(truoc + 1, await DemAnhAsync());
        Assert.True((await NopAsync(p.UserId, quiz, cau.ToDictionary(c => c, _ => Sai))).IsSuccess);
        Assert.Equal(truoc + 1, await DemAnhAsync());
    }

    [Fact]
    public async Task Goi_y_cau_hoi_tieu_han_muc_AI_nen_khong_con_nhan_GET()
    {
        // Tài khoản riêng: hạn mức "ai" tính theo người dùng, không dùng chung với các test khác.
        var p = await _app.NguoiMoiAsync();
        var phien = Guid.NewGuid();

        // Một thẻ <img src="/chat/suggestions?..."> trên trang lạ từng tiêu được hạn mức AI của người học.
        var get = await p.GetAsync($"/chat/suggestions?sessionId={phien}");
        Assert.NotEqual(HttpStatusCode.OK, get.StatusCode);

        var post = await p.PostJsonAsync($"/chat/suggestions?sessionId={phien}", new { });
        Assert.Equal(HttpStatusCode.OK, post.StatusCode);
    }

    // ── #11 Token chỉ lưu bản băm ────────────────────────────────────────────────────────────────

    [Fact]
    public async Task Refresh_token_va_token_dat_lai_mat_khau_chi_luu_ban_bam()
    {
        const string matKhau = "mat-khau-cu-123";
        var email = "bam" + Guid.NewGuid().ToString("N")[..10] + "@test.local";
        var userId = Guid.Empty;
        await _app.GhiCsdlAsync(async db =>
        {
            using var scope = _app.Factory.Services.CreateScope();
            var u = new User
            {
                FullName = "Người thử băm token", Email = email, Role = UserRole.Student, IsActive = true, RowVersion = new byte[8],
                PasswordHash = scope.ServiceProvider.GetRequiredService<IPasswordHasher>().Hash(matKhau)
            };
            db.Users.Add(u);
            userId = u.Id;
            await Task.CompletedTask;
        });
        async Task<(string? Refresh, string? Reset)> CotTokenAsync()
        {
            var dong = await _app.DocCsdlAsync(db => db.Users.Where(u => u.Id == userId)
                .Select(u => new { u.RefreshToken, u.PasswordResetToken }).FirstAsync());
            return (dong.RefreshToken, dong.PasswordResetToken);
        }

        // Đăng nhập: cookie nhận token gốc, CSDL chỉ giữ bản băm.
        string tokenGoc;
        using (var scope = _app.Factory.Services.CreateScope())
        {
            var kq = await scope.ServiceProvider.GetRequiredService<LoginCommandHandler>()
                .HandleAsync(new LoginCommand { Dto = new LoginDto { Email = email, Password = matKhau } });
            Assert.True(kq.IsSuccess, kq.Message);
            tokenGoc = kq.Data!.RefreshToken;
        }
        var (refresh, _) = await CotTokenAsync();
        Assert.NotEqual(tokenGoc, refresh);
        Assert.Equal(TokenHash.Of(tokenGoc), refresh);

        using (var scope = _app.Factory.Services.CreateScope())
        {
            var lamMoi = scope.ServiceProvider.GetRequiredService<RefreshTokenCommandHandler>();
            Assert.True((await lamMoi.HandleAsync(new RefreshTokenCommand { RefreshToken = tokenGoc })).IsSuccess);
            // Kẻ có bản sao lưu CSDL chỉ thấy bản băm — dùng nó làm token thì không được gì.
            Assert.False((await lamMoi.HandleAsync(new RefreshTokenCommand { RefreshToken = refresh! })).IsSuccess);
        }

        // Quên mật khẩu: token gốc chỉ nằm trong link gửi email (dịch vụ email giả ghi lại tham số).
        var moc = NhatKyDichVu.SoLan;
        using (var scope = _app.Factory.Services.CreateScope())
            await scope.ServiceProvider.GetRequiredService<ForgotPasswordCommandHandler>()
                .HandleForgotAsync(new ForgotPasswordCommand { Email = email, BaseUrl = "https://zenith.test" });
        var thu = NhatKyDichVu.TuLan(moc).Last(x => x.PhuongThuc.EndsWith("SendPasswordResetEmailAsync") && x.ThamSo.Contains(email));
        var tokenDatLai = Regex.Match(thu.ThamSo, "token=([0-9A-F]{64})").Groups[1].Value;
        Assert.Equal(64, tokenDatLai.Length);
        var (_, reset) = await CotTokenAsync();
        Assert.Equal(TokenHash.Of(tokenDatLai), reset);

        using (var scope = _app.Factory.Services.CreateScope())
        {
            var xuLy = scope.ServiceProvider.GetRequiredService<ForgotPasswordCommandHandler>();
            Assert.False((await xuLy.HandleResetAsync(new ResetPasswordCommand { Token = reset!, NewPassword = "mat-khau-moi-456" })).IsSuccess);
            Assert.True((await xuLy.HandleResetAsync(new ResetPasswordCommand { Token = tokenDatLai, NewPassword = "mat-khau-moi-456" })).IsSuccess);
        }
        // Đặt lại xong: token dùng một lần, phiên đang mở bị huỷ.
        var (refreshSau, resetSau) = await CotTokenAsync();
        Assert.Null(refreshSau);
        Assert.Null(resetSau);
    }

    // ── #10 Quy tắc "phản hồi lỗi dạng JSON" dùng chung ─────────────────────────────────────────

    [Theory]
    [InlineData("fetch", "", true)]
    [InlineData("Fetch", "", true)]   // trước đợt 45: middleware nói "có", nhánh trang lỗi trong Program.cs nói "không"
    [InlineData("", "application/json", true)]
    [InlineData("", "text/html,application/xhtml+xml", false)]
    [InlineData("", "", false)]
    public void Quy_tac_phan_hoi_loi_dang_JSON_dung_chung_mot_ham(string xRequestedWith, string accept, bool mongDoi)
    {
        var ctx = new DefaultHttpContext();
        if (xRequestedWith.Length > 0) ctx.Request.Headers["X-Requested-With"] = xRequestedWith;
        if (accept.Length > 0) ctx.Request.Headers.Accept = accept;
        Assert.Equal(mongDoi, ctx.Request.WantsJsonError());
    }

    // ── #5 Mọi ô nhập có nhãn ────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task Moi_o_nhap_tren_moi_trang_deu_co_nhan()
    {
        var loi = new List<string>();
        var a = _app.DangNhapA();
        var qt = _app.DangNhapAdmin();
        foreach (var ep in DanhSachEndpoint.Lay(_app.Factory.Services)
                     .Where(x => x.PhuongThuc == "GET" && x.Action.ControllerName != "Auth"
                                 && !(x.Action.ControllerName == "Home" && x.Action.ActionName is "Error" or "Status")))
        {
            var duong = DanhSachEndpoint.DuongDan(_app.Factory.Services, ep, IdTheoTen);
            if (duong == null) continue;
            var (ma, than) = await (ep.Action.ControllerName.StartsWith("Admin") ? qt : a).GetTextAsync(duong);
            if (ma != 200) continue;
            loi.AddRange(OKhongNhan(than).Select(o => $"{duong}: {o}"));
        }

        // Trang công khai (chưa đăng nhập) — đúng các form mà lần đo trên web thật báo labels = 0.
        foreach (var duong in new[] { "/auth/login", "/auth/register", "/auth/forgotpassword", "/auth/resetpassword?token=abc" })
        {
            var req = new HttpRequestMessage(HttpMethod.Get, duong);
            req.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("text/html"));
            var res = await _app.Client.SendAsync(req);
            if (res.StatusCode != HttpStatusCode.OK) continue;
            loi.AddRange(OKhongNhan(await res.Content.ReadAsStringAsync()).Select(o => $"{duong}: {o}"));
        }

        Assert.True(loi.Count == 0, "Ô nhập không có tên cho trình đọc màn hình (WCAG 1.3.1 / 4.1.2):\n  " + string.Join("\n  ", loi.Distinct()));
    }

    private static readonly Regex TheNhap = new(@"<(input|select|textarea)\b([^>]*)>", RegexOptions.IgnoreCase | RegexOptions.Singleline);

    /// <summary>
    /// Các ô nhập KHÔNG có tên đọc được: không aria-label / aria-labelledby / title, không có &lt;label for&gt; trỏ tới id
    /// của nó, và không nằm trong một &lt;label&gt;. Bỏ qua ô ẩn và các nút (hidden, submit, button, reset, image). Nội dung
    /// &lt;script&gt; bị gỡ trước: chuỗi HTML trong JavaScript không phải phần tử thật của trang.
    /// </summary>
    private static IEnumerable<string> OKhongNhan(string html)
    {
        html = Regex.Replace(html, @"<script\b[^>]*>.*?</script>", "", RegexOptions.IgnoreCase | RegexOptions.Singleline);
        html = Regex.Replace(html, @"<!--.*?-->", "", RegexOptions.Singleline);
        var choNhan = Regex.Matches(html, "<label\\b[^>]*\\bfor\\s*=\\s*\"([^\"]+)\"", RegexOptions.IgnoreCase)
            .Select(m => WebUtility.HtmlDecode(m.Groups[1].Value)).ToHashSet();

        foreach (Match m in TheNhap.Matches(html))
        {
            var thuocTinh = m.Groups[2].Value;
            var loai = (GiaTri(thuocTinh, "type") ?? "text").ToLowerInvariant();
            if (m.Groups[1].Value.Equals("input", StringComparison.OrdinalIgnoreCase)
                && loai is "hidden" or "submit" or "button" or "reset" or "image") continue;
            if (Regex.IsMatch(thuocTinh, @"(^|\s)(aria-label|aria-labelledby|title)\s*=", RegexOptions.IgnoreCase)) continue;
            var id = GiaTri(thuocTinh, "id");
            if (id != null && choNhan.Contains(WebUtility.HtmlDecode(id))) continue;
            var truoc = html[..m.Index];
            var moNhan = truoc.LastIndexOf("<label", StringComparison.OrdinalIgnoreCase);
            if (moNhan >= 0 && moNhan > truoc.LastIndexOf("</label>", StringComparison.OrdinalIgnoreCase)) continue;
            yield return m.Value.Length > 140 ? m.Value[..140] + "…" : m.Value;
        }
    }

    private static string? GiaTri(string thuocTinh, string ten)
    {
        var m = Regex.Match(thuocTinh, @"(?:^|\s)" + ten + @"\s*=\s*(?:""([^""]*)""|'([^']*)')", RegexOptions.IgnoreCase);
        return !m.Success ? null : m.Groups[1].Success ? m.Groups[1].Value : m.Groups[2].Value;
    }

    /// <summary>Cùng cách chọn id mẫu với TrangTests — mở đúng trang có dữ liệu của sinh viên A.</summary>
    private Guid IdTheoTen(string ten)
    {
        var t = ten.ToLowerInvariant();
        var m = _app.Mau;
        if (t.Contains("attempt")) return m.LuotLamA;
        if (t.Contains("quiz")) return m.QuizA;
        if (t.Contains("case")) return m.CaChuaA;
        foreach (var loai in new[] { "session", "flashcard", "note", "reminder", "pack", "run", "thread", "snapshot", "chunk", "question" })
            if (t.Contains(loai) && m.IdCuaA.TryGetValue(loai, out var ds) && ds.Count > 0) return ds[0];
        if (t == "id" || t.Contains("doc")) return m.TaiLieuA;
        return Guid.Empty;
    }
}
