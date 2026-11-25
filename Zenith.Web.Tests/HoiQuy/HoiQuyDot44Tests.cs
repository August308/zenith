using System.Net;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Zenith.Application.Common.DTOs.Quiz;
using Zenith.Application.Features.Analysis;
using Zenith.Application.Features.Quizzes.Commands;
using Zenith.Domain.Entities;
using Zenith.Web.Tests.HaTang;

namespace Zenith.Web.Tests.HoiQuy;

/// <summary>
/// 🆕 (2026-11-24, đợt 44) Lỗi logic tìm được khi soát lại chính phần sửa của đợt 43 — mỗi lỗi một test chạy đúng
/// kịch bản gây lỗi qua cả ứng dụng (route, model binder, service, CSDL).
/// </summary>
[Collection(UngDungCollection.Ten)]
public class HoiQuyDot44Tests
{
    private readonly UngDungFixture _app;
    public HoiQuyDot44Tests(UngDungFixture app) => _app = app;

    private static List<KeyValuePair<string, string>> F(params (string K, string V)[] ds)
        => ds.Select(x => new KeyValuePair<string, string>(x.K, x.V)).ToList();

    private async Task<(PhienDangNhap P, Guid Ca, List<Guid> Cau)> CaAsync(RemediationPolicy.Stage giaiDoan, DateTime? henKiem)
    {
        var (p, doc, quiz) = await _app.NguoiCoDuLieuDemoAsync();
        var cau = await _app.DocCsdlAsync(db => db.Questions.Where(q => q.QuizId == quiz).OrderBy(q => q.OrderIndex).Select(q => q.Id).Take(3).ToListAsync());
        var ca = new WeaknessCase
        {
            UserId = p.UserId, Topic = "Chuẩn hoá dữ liệu", DocumentId = doc, PoolQuizId = quiz,
            Stage = (int)giaiDoan, Factor = 2, NextCheckAt = henKiem, PendingCheckJson = JsonSerializer.Serialize(cau)
        };
        await _app.GhiCsdlAsync(async db => { db.WeaknessCases.Add(ca); await Task.CompletedTask; });
        return (p, ca.Id, cau);
    }

    private Task<string?> DangChoAsync(Guid ca)
        => _app.DocCsdlAsync(db => db.WeaknessCases.Where(x => x.Id == ca).Select(x => x.PendingCheckJson).FirstAsync());

    // ── Gia sư: ô điền khuyết luôn được gửi, kể cả khi trống ────────────────────────────────────

    [Fact]
    public async Task Nop_luot_kiem_moi_o_deu_trong_van_bi_chan_khong_bi_cham_0_diem()
    {
        var (p, ca, cau) = await CaAsync(RemediationPolicy.Stage.DangChua, null);
        // Đúng thứ trình duyệt gửi khi lượt có câu điền khuyết mà người học chưa gõ gì: "a[id]=" cho từng ô.
        var form = F(("seconds", "30"));
        foreach (var c in cau) form.Add(new($"a[{c}]", ""));

        var res = await p.PostFormAsync($"/tutor/case/{ca}/submit", form);

        Assert.Equal($"/tutor/case/{ca}#buoc-kiem", res.Headers.Location?.OriginalString);
        Assert.NotNull(await DangChoAsync(ca));   // lượt kiểm vẫn mở, ca không bị đẩy lùi
    }

    [Fact]
    public async Task Nop_kiem_tre_moi_o_deu_trong_bi_chan_ca_khong_truot()
    {
        var (p, ca, cau) = await CaAsync(RemediationPolicy.Stage.DatTam, DateTime.UtcNow.AddDays(-1));
        var form = F(("seconds", "30"));
        foreach (var c in cau) form.Add(new($"a[{c}]", "  "));

        var res = await p.PostFormAsync("/tutor/due", form);

        Assert.Equal(HttpStatusCode.Redirect, res.StatusCode);
        Assert.NotNull(await DangChoAsync(ca));
        Assert.Equal((int)RemediationPolicy.Stage.DatTam, await _app.DocCsdlAsync(db => db.WeaknessCases.Where(x => x.Id == ca).Select(x => x.Stage).FirstAsync()));
    }

    [Fact]
    public async Task Nop_kiem_tre_co_tra_loi_van_duoc_cham()
    {
        var (p, ca, cau) = await CaAsync(RemediationPolicy.Stage.DatTam, DateTime.UtcNow.AddDays(-1));
        var form = F(("seconds", "30"));
        foreach (var c in cau) form.Add(new($"a[{c}]", "A"));

        await p.PostFormAsync("/tutor/due", form);

        Assert.Null(await DangChoAsync(ca));   // đã chấm ⇒ lượt kiểm đóng
    }

    // ── Quiz: phản hồi của lần nộp TRÙNG phải đủ như lần đầu ─────────────────────────────────────

    [Fact]
    public async Task Nop_trung_tra_ve_du_nhan_xet_thi_thu_va_co_nhu_lan_dau()
    {
        var (p, _, quiz) = await _app.NguoiCoDuLieuDemoAsync();
        await _app.GhiCsdlAsync(async db => { (await db.Quizzes.FirstAsync(q => q.Id == quiz)).IsMockExam = true; });
        var cau = await _app.DocCsdlAsync(db => db.Questions.Where(q => q.QuizId == quiz).Select(q => new { q.Id, q.CorrectAnswer }).ToListAsync());
        SubmitQuizDto Dto() => new()
        {
            QuizId = quiz, TimeTakenSeconds = 120,
            Answers = cau.Select((c, i) => (c, i)).ToDictionary(x => x.c.Id, x => x.i == 0 ? "sai-co-y" : x.c.CorrectAnswer),
            QuestionTimingsJson = JsonSerializer.Serialize(cau.ToDictionary(c => c.Id.ToString(), _ => 20.0))
        };

        QuizResultDto lan1, lan2;
        using (var s1 = _app.Factory.Services.CreateScope())
            lan1 = (await s1.ServiceProvider.GetRequiredService<SubmitQuizCommandHandler>().HandleAsync(new SubmitQuizCommand { UserId = p.UserId, Dto = Dto() })).Data!;
        using (var s2 = _app.Factory.Services.CreateScope())
            lan2 = (await s2.ServiceProvider.GetRequiredService<SubmitQuizCommandHandler>().HandleAsync(new SubmitQuizCommand { UserId = p.UserId, Dto = Dto() })).Data!;

        Assert.Equal(lan1.AttemptId, lan2.AttemptId);
        Assert.False(string.IsNullOrWhiteSpace(lan1.MockExamVerdict));
        // Triệu chứng (đợt 43): lần hai trả MockExamVerdict = null ⇒ trang Kết quả người học THẤY (phản hồi của POST
        // thứ hai) mất hẳn lời nhận xét thi thử.
        Assert.Equal(lan1.MockExamVerdict, lan2.MockExamVerdict);
        Assert.Equal(lan1.PaceVerdict, lan2.PaceVerdict);
        Assert.Equal(lan1.IsRepeatAttempt, lan2.IsRepeatAttempt);
        Assert.Equal(lan1.DoubleXpAwarded, lan2.DoubleXpAwarded);
        Assert.Equal(lan1.Score, lan2.Score);
    }

    // ── Quản trị người dùng: số trang khổng lồ ───────────────────────────────────────────────────

    [Fact]
    public async Task So_trang_khong_lo_khong_tran_so_thanh_500()
    {
        var (ma, than) = await _app.DangNhapAdmin().GetTextAsync($"/admin/users?page={int.MaxValue}");
        Assert.Equal(200, ma);
        Assert.Contains(_app.Mau.Admin.Email, than);   // đưa về trang cuối CÓ dữ liệu, không phải một bảng trống

        // SQLite chấp nhận OFFSET âm (coi như 0) nên trang trên vẫn 200 kể cả khi tràn số — SQL Server thì ném lỗi
        // ⇒ 500. Vì vậy kiểm thẳng ở tầng xử lý: số trang được kẹp về khoảng hợp lệ, không bao giờ vượt số trang thật.
        using var scope = _app.Factory.Services.CreateScope();
        var xuLy = scope.ServiceProvider.GetRequiredService<Zenith.Application.Features.Admin.Queries.GetAdminUsersQueryHandler>();
        var kq = (await xuLy.HandleAsync(new Zenith.Application.Features.Admin.Queries.GetAdminUsersQuery { Page = int.MaxValue })).Data!;
        Assert.InRange(kq.Page, 1, kq.TotalPages);
        Assert.NotEmpty(kq.Rows);
    }
}
