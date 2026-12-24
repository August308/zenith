using System.Net;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Zenith.Application.Features.Chat;
using Zenith.Domain.Entities;
using Microsoft.Extensions.DependencyInjection;
using Zenith.Web.Tests.HaTang;

namespace Zenith.Web.Tests.HoiQuy;

/// <summary>
/// 🆕 (2026-11-23, đợt 43) Mỗi lỗi review đợt 42 tìm ra có một test ở đây, viết theo đúng kịch bản gây lỗi —
/// sửa sai hoặc vô tình gỡ bản sửa thì test đỏ.
/// </summary>
[Collection(UngDungCollection.Ten)]
public class HoiQuyDot43Tests
{
    private readonly UngDungFixture _app;
    public HoiQuyDot43Tests(UngDungFixture app) => _app = app;

    private static List<KeyValuePair<string, string>> F(params (string K, string V)[] ds)
        => ds.Select(x => new KeyValuePair<string, string>(x.K, x.V)).ToList();

    /// <summary>Chữ người dùng thấy: Razor mã hoá chữ có dấu thành &amp;#x…; còn JSON/SSE thoát thành \uXXXX — giải cả hai.</summary>
    private static async Task<string> ChuAsync(HttpResponseMessage res)
    {
        var than = await res.Content.ReadAsStringAsync();
        var ra = new System.Text.StringBuilder(WebUtility.HtmlDecode(than));
        foreach (var dong in than.Split('\n'))
        {
            var json = dong.StartsWith("data: ") ? dong[6..] : dong;
            if (!json.TrimStart().StartsWith("{")) continue;
            try { using var d = JsonDocument.Parse(json); foreach (var p in d.RootElement.EnumerateObject()) ra.Append('\n').Append(p.Value.ToString()); }
            catch (JsonException) { }
        }
        return ra.ToString();
    }

    // ── Gia sư: nộp lượt kiểm khi chưa chọn đáp án ──────────────────────────────────────────────

    private async Task<(PhienDangNhap P, Guid Ca, List<Guid> Cau)> CaDangKiemAsync()
    {
        var (p, doc, quiz) = await _app.NguoiCoDuLieuDemoAsync();
        var cau = await _app.DocCsdlAsync(db => db.Questions.Where(q => q.QuizId == quiz).OrderBy(q => q.OrderIndex).Select(q => q.Id).Take(3).ToListAsync());
        var ca = new WeaknessCase
        {
            UserId = p.UserId, Topic = "Chuẩn hoá dữ liệu", DocumentId = doc, PoolQuizId = quiz, Stage = 1, Factor = 2,
            PendingCheckJson = JsonSerializer.Serialize(cau)
        };
        await _app.GhiCsdlAsync(async db => { db.WeaknessCases.Add(ca); await Task.CompletedTask; });
        return (p, ca.Id, cau);
    }

    [Fact]
    public async Task Nop_luot_kiem_chua_chon_dap_an_nao_thi_nhac_lai_khong_sap_500()
    {
        var (p, ca, _) = await CaDangKiemAsync();
        var soLuotTruoc = await _app.DocCsdlAsync(db => db.QuizAttempts.CountAsync(x => x.UserId == p.UserId));

        // Đúng thứ trình duyệt gửi khi không radio nào được chọn: chỉ có thời gian + token.
        var res = await p.PostFormAsync($"/tutor/case/{ca}/submit", F(("seconds", "30")));

        Assert.Equal(HttpStatusCode.Redirect, res.StatusCode);
        Assert.Equal($"/tutor/case/{ca}#buoc-kiem", res.Headers.Location?.OriginalString);
        // Không chấm, không đẩy lùi giai đoạn: lượt kiểm vẫn mở nguyên.
        Assert.Equal(soLuotTruoc, await _app.DocCsdlAsync(db => db.QuizAttempts.CountAsync(x => x.UserId == p.UserId)));
        Assert.NotNull(await _app.DocCsdlAsync(db => db.WeaknessCases.Where(x => x.Id == ca).Select(x => x.PendingCheckJson).FirstAsync()));
    }

    [Fact]
    public async Task Nop_luot_kiem_co_dap_an_van_duoc_cham_binh_thuong()
    {
        var (p, ca, cau) = await CaDangKiemAsync();
        var form = F(("seconds", "30"));
        foreach (var c in cau) form.Add(new($"a[{c}]", "A"));

        var res = await p.PostFormAsync($"/tutor/case/{ca}/submit", form);

        Assert.Equal($"/tutor/case/{ca}#ket-qua", res.Headers.Location?.OriginalString);
        Assert.Null(await _app.DocCsdlAsync(db => db.WeaknessCases.Where(x => x.Id == ca).Select(x => x.PendingCheckJson).FirstAsync()));
    }

    [Fact]
    public async Task Nop_kiem_tre_chua_chon_dap_an_nao_khong_sap_500()
    {
        var p = await _app.NguoiMoiAsync();
        var res = await p.PostFormAsync("/tutor/due", F(("seconds", "30")));
        Assert.Equal(HttpStatusCode.Redirect, res.StatusCode);
        Assert.Equal("/tutor/due", res.Headers.Location?.OriginalString);
    }

    // ── Chat: documentId phải tồn tại và đọc được ───────────────────────────────────────────────

    [Fact]
    public async Task Chat_voi_tai_lieu_khong_ton_tai_ve_trang_chat_khong_sap_500()
    {
        var p = await _app.NguoiMoiAsync();
        var res = await p.GetAsync($"/chat?documentId={Guid.NewGuid()}");
        Assert.Equal(HttpStatusCode.Redirect, res.StatusCode);
        Assert.Equal(0, await _app.DocCsdlAsync(db => db.ChatSessions.CountAsync(x => x.UserId == p.UserId && x.DocumentId != null)));
    }

    [Fact]
    public async Task Moi_cua_vao_chat_tu_choi_tai_lieu_cua_nguoi_khac()
    {
        var b = await _app.NguoiMoiAsync();
        var taiLieuA = _app.Mau.TaiLieuA;

        var resTrang = await b.GetAsync($"/chat?documentId={taiLieuA}");
        var resToggle = await b.PostFormAsync("/Chat/ToggleSocratic", F(("socratic", "true"), ("documentId", taiLieuA.ToString())));
        var resSend = await b.PostJsonAsync("/Chat/Send", new { sessionId = Guid.Empty, documentId = taiLieuA, content = "Tóm tắt giúp mình" });
        var resStream = await b.PostJsonAsync("/Chat/Stream", new { sessionId = Guid.Empty, documentId = taiLieuA, content = "Tóm tắt giúp mình" });

        Assert.Equal(HttpStatusCode.Redirect, resTrang.StatusCode);
        Assert.DoesNotContain(DuLieuMau.Dau, await ChuAsync(resTrang));
        Assert.Equal(HttpStatusCode.Redirect, resToggle.StatusCode);
        Assert.Contains(ChatRules.TaiLieuKhongHopLe, await ChuAsync(resSend));
        Assert.Contains(ChatRules.TaiLieuKhongHopLe, await ChuAsync(resStream));
        // Quan trọng nhất: KHÔNG phiên nào của B trỏ vào tài liệu của A.
        Assert.Equal(0, await _app.DocCsdlAsync(db => db.ChatSessions.CountAsync(x => x.UserId == b.UserId && x.DocumentId == taiLieuA)));
    }

    [Fact]
    public async Task Chat_tai_lieu_cua_chinh_minh_van_mo_binh_thuong()
    {
        var (p, doc, _) = await _app.NguoiCoDuLieuDemoAsync();
        var res = await p.GetAsync($"/chat?documentId={doc}");
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        // 🔧 (2026-12-24, đợt 61) Dòng "Đang hỏi trên một tài liệu" đã bỏ (ô chọn tài liệu nói đúng điều đó) ⇒ kiểm chính phạm vi gửi đi.
        Assert.Contains($"name=\"documentId\" value=\"{doc}\"", await ChuAsync(res));
    }

    // ── Chat: giới hạn độ dài câu hỏi ───────────────────────────────────────────────────────────

    [Fact]
    public async Task Cau_hoi_qua_dai_bi_chan_truoc_khi_goi_AI()
    {
        var p = await _app.NguoiMoiAsync();
        var dai = new string('a', ChatRules.MaxQuestionLength + 1);
        var soGoi = NhatKyDichVu.SoLan;

        var send = await ChuAsync(await p.PostJsonAsync("/Chat/Send", new { sessionId = Guid.Empty, content = dai }));
        var stream = await ChuAsync(await p.PostJsonAsync("/Chat/Stream", new { sessionId = Guid.Empty, content = dai }));

        Assert.Contains("4.000 ký tự", send);
        Assert.Contains("4.000 ký tự", stream);
        Assert.Equal(soGoi, NhatKyDichVu.SoLan);
    }

    // ── Quiz: nộp hai lần liên tiếp ─────────────────────────────────────────────────────────────

    [Fact]
    public async Task Nop_quiz_hai_lan_giong_het_chi_tao_mot_luot_lam()
    {
        var (p, _, quiz) = await _app.NguoiCoDuLieuDemoAsync();
        await p.GetAsync($"/Quiz/Take/{quiz}");
        var cau = await _app.DocCsdlAsync(db => db.Questions.Where(q => q.QuizId == quiz).Select(q => new { q.Id, q.CorrectAnswer }).ToListAsync());
        List<KeyValuePair<string, string>> Form()
        {
            var f = F(("QuizId", quiz.ToString()), ("TimeTakenSeconds", "90"), ("RanOutOfTime", "false"), ("QuestionTimingsJson", "{}"));
            for (var i = 0; i < cau.Count; i++) { f.Add(new($"Answers[{i}].Key", cau[i].Id.ToString())); f.Add(new($"Answers[{i}].Value", cau[i].CorrectAnswer)); }
            return f;
        }
        var truoc = await _app.DocCsdlAsync(db => db.QuizAttempts.CountAsync(x => x.UserId == p.UserId && x.QuizId == quiz));

        var lan1 = await p.PostFormAsync("/quiz/submit", Form());
        var lan2 = await p.PostFormAsync("/quiz/submit", Form());

        Assert.Equal(truoc + 1, await _app.DocCsdlAsync(db => db.QuizAttempts.CountAsync(x => x.UserId == p.UserId && x.QuizId == quiz)));
        Assert.Equal(lan1.Headers.Location, lan2.Headers.Location);
    }

    // ── /quiz: số truy vấn không tăng theo số quiz ──────────────────────────────────────────────

    [Fact]
    public async Task Trang_quiz_khong_N_cong_1()
    {
        var (p, _, _) = await _app.NguoiCoDuLieuDemoAsync();
        await p.GetAsync("/quiz");                       // làm ấm bộ nhớ đệm khung trang
        var dem1 = await DemTruyVanAsync(() => p.GetAsync("/quiz"));

        await _app.GhiCsdlAsync(async db =>
        {
            for (var i = 0; i < 6; i++)
            {
                var q = new Quiz { UserId = p.UserId, Title = "Quiz thêm " + i, TotalQuestions = 5, IsActive = true };
                db.Quizzes.Add(q);
                await db.SaveChangesAsync();
                db.QuizAttempts.Add(new QuizAttempt { UserId = p.UserId, QuizId = q.Id, Score = 50 + i, TotalCount = 5, CorrectCount = 2, CompletedAt = DateTime.UtcNow, AnswersJson = "{}" });
            }
        });
        var dem2 = await DemTruyVanAsync(() => p.GetAsync("/quiz"));

        Assert.True(dem2 <= dem1, $"Thêm 6 quiz làm số truy vấn tăng từ {dem1} lên {dem2} — có N+1.");
    }

    private async Task<int> DemTruyVanAsync(Func<Task<HttpResponseMessage>> goi)
    {
        var truoc = _app.Factory.BoDem.SoLenh;
        var res = await goi();
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        return _app.Factory.BoDem.SoLenh - truoc;
    }

    // ── Quản trị người dùng: phân trang ở CSDL, không lộ cột bí mật ────────────────────────────

    [Fact]
    public async Task Trang_nguoi_dung_quan_tri_phan_trang_va_kep_so_trang()
    {
        var qt = _app.DangNhapAdmin();
        foreach (var url in new[] { "/admin/users", "/admin/users?page=2", "/admin/users?page=-3", "/admin/users?page=999999", "/admin/users?q=nguoi" })
        {
            var (ma, than) = await qt.GetTextAsync(url);
            Assert.True(ma == 200, $"{url} → {ma}");
            Assert.DoesNotContain(_app.Mau.A.PasswordHash, than);
        }
    }

    // ── Lỗi dịch vụ ngoài không lộ thông điệp exception ────────────────────────────────────────

    [Fact]
    public async Task Loi_AI_bao_bang_cau_tieng_Viet_khong_lo_exception()
    {
        var (p, doc, _) = await _app.NguoiCoDuLieuDemoAsync();
        using var scope = _app.Factory.Services.CreateScope();
        var quiz = scope.ServiceProvider.GetRequiredService<Zenith.Application.Features.Quizzes.Commands.GenerateQuizCommandHandler>();
        var the = scope.ServiceProvider.GetRequiredService<Zenith.Application.Features.Flashcards.Commands.CreateFlashcardsFromSelectionCommandHandler>();

        var kq1 = await quiz.HandleAsync(new Zenith.Application.Features.Quizzes.Commands.GenerateQuizCommand
        {
            UserId = p.UserId,
            Dto = new Zenith.Application.Common.DTOs.Quiz.GenerateQuizDto { DocumentId = doc, Title = "Thử", QuestionCount = 5 }
        });
        var kq2 = await the.HandleAsync(new Zenith.Application.Features.Flashcards.Commands.CreateFlashcardsFromSelectionCommand
        {
            UserId = p.UserId, DocumentId = doc, SelectedText = "Chuẩn hoá dữ liệu giúp giảm dư thừa và tránh dị thường khi cập nhật bảng."
        });

        foreach (var kq in new[] { kq1.Message, kq2.Message })
        {
            Assert.DoesNotContain(DichVuGia<object>.ThongDiepLoi, kq);
            Assert.Contains("AI", kq);
        }
        Assert.False(kq1.IsSuccess);
        Assert.False(kq2.IsSuccess);
    }
}
