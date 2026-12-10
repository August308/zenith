using System.Net;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Zenith.Application.Features.Analysis;
using Zenith.Domain.Entities;
using Zenith.Domain.Enums;
using Zenith.Web.Tests.HaTang;

namespace Zenith.Web.Tests.HoiQuy;

/// <summary>
/// 🆕 (2026-12-10, đợt 51) Rà riêng chức năng điểm yếu trước buổi bảo vệ — phần cần route, DI và CSDL:
///  1. VÒNG CHỮA KHÔNG BAO GIỜ QUA ĐƯỢC BƯỚC KIỂM: kho chữa là quiz IsAdaptive, và từ đợt 45 SubmitQuiz chấm bài thích ứng
///     theo tiến trình máy chủ lưu ở QuizStart (rỗng với lượt kiểm của vòng chữa) ⇒ 0 câu được chấm ⇒ "Chưa đạt" dù đúng
///     hết. Test đợt 44 dùng quiz THƯỜNG làm kho nên không lộ ra. Ở đây kho dựng y như RemediationService tạo.
///  2. Trang Điểm yếu: câu cũ nhãn không dấu + câu mới có dấu hiện thành MỘT chủ đề, nhãn có dấu.
/// Phần hàm thuần nằm ở Zenith.Application.Tests/Dot51Tests.
/// </summary>
[Collection(UngDungCollection.Ten)]
public class HoiQuyDot51Tests
{
    private readonly UngDungFixture _app;
    public HoiQuyDot51Tests(UngDungFixture app) => _app = app;

    private static readonly string[] PA = { "A. Lọc các dòng thoả điều kiện", "B. Sắp xếp kết quả", "C. Gom nhóm", "D. Đổi tên cột" };

    /// <summary>Kho chữa giống hệt RemediationService.EnsurePoolAsync tạo: IsActive = false, IsAdaptive = true, tiền tố "Kho chữa: ".</summary>
    private async Task<(PhienDangNhap P, Guid Ca, List<Question> Cau)> CaCoKhoThichUngAsync(
        RemediationPolicy.Stage giaiDoan, DateTime? henKiem, bool coMocMo)
    {
        var p = await _app.NguoiMoiAsync();
        var kho = new Quiz { UserId = p.UserId, Title = "Kho chữa: Truy vấn SQL", IsActive = false, IsAdaptive = true };
        var cau = new List<Question>();
        for (var i = 0; i < 6; i++)
        {
            var dungSai = i == 4 || i == 5;
            cau.Add(new Question
            {
                QuizId = kho.Id, Topic = "Truy vấn SQL", OrderIndex = i,
                Type = dungSai ? QuestionType.TrueFalse : QuestionType.MultipleChoice,
                Content = $"Câu kiểm {i + 1}: mệnh đề WHERE trong truy vấn SQL dùng để làm gì ở tình huống {i + 1}?",
                OptionsJson = JsonSerializer.Serialize(dungSai ? new[] { "Đúng", "Sai" } : PA),
                CorrectAnswer = dungSai ? "Đúng" : PA[0],
                CognitiveLevel = 1 + i % 3, DifficultyLevel = 1 + i % 3,
            });
        }
        kho.Questions = cau;
        kho.TotalQuestions = cau.Count;
        // Lượt kiểm đầu: 5 câu có câu Vận dụng (mức 3) và đủ hai dạng — đúng như RemediationPolicy.PickCheck chọn.
        var dangCho = new List<Guid> { cau[2].Id, cau[0].Id, cau[1].Id, cau[4].Id, cau[3].Id };
        var ca = new WeaknessCase
        {
            UserId = p.UserId, Topic = "Truy vấn SQL", PoolQuizId = kho.Id, Factor = (int)WeaknessDiagnosis.Factor.Quen,
            Stage = (int)giaiDoan, NextCheckAt = henKiem, LessonText = "Bài giảng mẫu.", LessonAttempt = 1,
            PendingCheckJson = JsonSerializer.Serialize(dangCho),
        };
        await _app.GhiCsdlAsync(db =>
        {
            db.Quizzes.Add(kho);
            db.WeaknessCases.Add(ca);
            // RemediationService.StartCheckAsync ghi một mốc bắt đầu mỗi lượt kiểm — đó chính là thứ khiến SubmitQuiz bỏ
            // đáp án trình duyệt gửi lên trước đợt 51.
            if (coMocMo) db.QuizStarts.Add(new QuizStart { UserId = p.UserId, QuizId = kho.Id, StartedAt = DateTime.UtcNow.AddMinutes(-2) });
            return Task.CompletedTask;
        });
        return (p, ca.Id, cau.Where(c => dangCho.Contains(c.Id)).ToList());
    }

    private static List<KeyValuePair<string, string>> DapAnDung(IEnumerable<Question> cau)
    {
        var form = new List<KeyValuePair<string, string>> { new("seconds", "90") };
        foreach (var c in cau) form.Add(new($"a[{c.Id}]", c.CorrectAnswer));
        return form;
    }

    private Task<WeaknessCase> DocCaAsync(Guid ca) => _app.DocCsdlAsync(db => db.WeaknessCases.AsNoTracking().FirstAsync(x => x.Id == ca));

    [Theory]
    [InlineData(true)]    // có mốc bắt đầu đang mở (đường bình thường)
    [InlineData(false)]   // mốc đã mất — vẫn phải chấm được, không trả "lượt đã kết thúc"
    public async Task VongChua_KiemLanDau_DungHet_LenDatTam(bool coMocMo)
    {
        var (p, ca, cau) = await CaCoKhoThichUngAsync(RemediationPolicy.Stage.DangChua, null, coMocMo);

        var res = await p.PostFormAsync($"/tutor/case/{ca}/submit", DapAnDung(cau));

        Assert.Equal(HttpStatusCode.Redirect, res.StatusCode);
        var sau = await DocCaAsync(ca);
        Assert.Equal((int)RemediationPolicy.Stage.DatTam, sau.Stage);
        Assert.NotNull(sau.NextCheckAt);
        Assert.Null(sau.PendingCheckJson);

        // Lượt làm bài lưu ĐÚNG 5 câu đã hỏi, đúng cả 5 — không phải 0 câu.
        var luot = await _app.DocCsdlAsync(db => db.QuizAttempts.AsNoTracking().Where(a => a.UserId == p.UserId).ToListAsync());
        var l = Assert.Single(luot);
        Assert.Equal(5, l.CorrectCount);
        Assert.Equal(5, JsonSerializer.Deserialize<Dictionary<Guid, string>>(l.AnswersJson!)!.Count);
    }

    [Fact]
    public async Task VongChua_KiemLanDau_SaiHet_VanChuaDat()
    {
        var (p, ca, cau) = await CaCoKhoThichUngAsync(RemediationPolicy.Stage.DangChua, null, true);
        var form = new List<KeyValuePair<string, string>> { new("seconds", "60") };
        foreach (var c in cau) form.Add(new($"a[{c.Id}]", c.Type == QuestionType.TrueFalse ? "Sai" : PA[1]));

        await p.PostFormAsync($"/tutor/case/{ca}/submit", form);

        Assert.Equal((int)RemediationPolicy.Stage.DangChua, (await DocCaAsync(ca)).Stage);
    }

    [Fact]
    public async Task VongChua_KhongTheChenDapAnCauKhongDuocHoi()
    {
        var (p, ca, cau) = await CaCoKhoThichUngAsync(RemediationPolicy.Stage.DangChua, null, true);
        var thua = await _app.DocCsdlAsync(db => db.Questions.Where(q => q.QuizId == db.WeaknessCases.First(c => c.Id == ca).PoolQuizId)
            .Select(q => q.Id).ToListAsync());
        var form = DapAnDung(cau);
        foreach (var id in thua.Except(cau.Select(c => c.Id))) form.Add(new($"a[{id}]", PA[0]));   // câu KHÔNG được hỏi

        await p.PostFormAsync($"/tutor/case/{ca}/submit", form);

        var l = await _app.DocCsdlAsync(db => db.QuizAttempts.AsNoTracking().FirstAsync(a => a.UserId == p.UserId));
        Assert.Equal(5, JsonSerializer.Deserialize<Dictionary<Guid, string>>(l.AnswersJson!)!.Count);
    }

    [Fact]
    public async Task VongChua_KiemTreDenHan_DungHet_TangVongKiem_KhongTinhTaiPhat()
    {
        var (p, ca, cau) = await CaCoKhoThichUngAsync(RemediationPolicy.Stage.DatTam, DateTime.UtcNow.AddDays(-1), true);

        var res = await p.PostFormAsync("/tutor/due", DapAnDung(cau));

        Assert.Equal(HttpStatusCode.Redirect, res.StatusCode);
        var sau = await DocCaAsync(ca);
        Assert.Equal(1, sau.CheckRound);
        Assert.Equal(0, sau.RelapseCount);
    }

    // ── Trang Điểm yếu: nhãn không dấu (câu cũ) + có dấu (câu mới) là MỘT chủ đề ─────────────────────────────

    [Fact]
    public async Task TrangDiemYeu_NhanKhongDauVaCoDau_HienMotChuDeCoDau()
    {
        var p = await _app.NguoiMoiAsync();
        var bay = DateTime.UtcNow;
        await _app.GhiCsdlAsync(db =>
        {
            void Bai(string chuDe, int n, int dung, DateTime luc)
            {
                var q = new Quiz { UserId = p.UserId, Title = "Bài " + chuDe, IsActive = true, TotalQuestions = n, CreatedAt = luc };
                var tl = new Dictionary<Guid, string>();
                for (var i = 0; i < n; i++)
                {
                    var c = new Question { QuizId = q.Id, Topic = chuDe, OrderIndex = i, Type = QuestionType.MultipleChoice,
                        Content = $"{chuDe} câu {i + 1}: phát biểu nào đúng về truy vấn trong cơ sở dữ liệu?",
                        OptionsJson = JsonSerializer.Serialize(PA), CorrectAnswer = PA[0], DifficultyLevel = 2 };
                    q.Questions.Add(c);
                    tl[c.Id] = i < dung ? PA[0] : PA[1];
                }
                db.Quizzes.Add(q);
                db.QuizAttempts.Add(new QuizAttempt { UserId = p.UserId, QuizId = q.Id, CompletedAt = luc, CreatedAt = luc, Score = 100 * dung / n,
                    CorrectCount = dung, TotalCount = n, TimeTakenSeconds = 30 * n, AnswersJson = JsonSerializer.Serialize(tl) });
            }
            Bai("Truy van SQL", 6, 5, bay.AddDays(-12));
            Bai("Truy vấn SQL", 8, 2, bay.AddDays(-1));
            return Task.CompletedTask;
        });

        // Razor mã hoá ký tự ngoài ASCII thành &#x…; ⇒ giải mã trước khi tìm chữ có dấu.
        var html = System.Net.WebUtility.HtmlDecode(await (await p.GetAsync("/analysis")).Content.ReadAsStringAsync());

        Assert.Contains("Truy vấn SQL", html);
        Assert.DoesNotContain("Truy van SQL", html);
    }
}
