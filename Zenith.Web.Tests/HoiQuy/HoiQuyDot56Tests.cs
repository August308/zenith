using System.Net;
using System.Text.Json;
using Zenith.Application.Features.Analysis;
using Zenith.Domain.Entities;
using Zenith.Domain.Enums;
using Zenith.Web.Tests.HaTang;

namespace Zenith.Web.Tests.HoiQuy;

/// <summary>
/// 🆕 (2026-12-22, đợt 56) Rà lỗi trước bảo vệ: trang GET của vòng chữa điểm yếu (/tutor/due, /tutor/case/{id}) từng gọi AI
/// sinh kho câu mà KHÔNG qua cổng ví token — cổng và hạn mức "ai" chỉ gắn trên action POST mang [EnableRateLimiting("ai")].
/// Hậu quả: người đã hết token vẫn tiêu thêm khi mở trang; AI lỗi thì mỗi lần tải lại trang lại gọi tiếp; và nếu mọi chủ đề
/// đến hạn đều hỏng thì trang báo "không có chủ đề nào đến hạn" — sai sự thật.
///
/// Mọi lần gọi dịch vụ ngoài (AI, vector…) trong ứng dụng thử đều ghi vào NhatKyDichVu, nên "không có dòng nhật ký mới"
/// chính là "không tốn token". Kho trong các test này dựng y như RemediationService.EnsurePoolAsync tạo, và người học
/// có một đoạn tài liệu khớp chủ đề — nên bản CŨ thật sự đi tới lời gọi AI (test đỏ trên mã cũ).
/// </summary>
[Collection(UngDungCollection.Ten)]
public class HoiQuyDot56Tests
{
    private readonly UngDungFixture _app;
    public HoiQuyDot56Tests(UngDungFixture app) => _app = app;

    private static readonly string[] PA = { "A. Lọc các dòng thoả điều kiện", "B. Sắp xếp kết quả", "C. Gom nhóm", "D. Đổi tên cột" };
    private const string ChuDe = "Truy vấn SQL";

    /// <summary>
    /// Một ca chữa với kho <paramref name="soCau"/> câu (chưa gặp câu nào), kèm một tài liệu có đoạn khớp chủ đề để
    /// EnsurePoolAsync đi được tới bước gọi AI nếu nó được gọi.
    /// </summary>
    private async Task<(PhienDangNhap P, Guid Ca, List<Question> Cau)> CaAsync(
        RemediationPolicy.Stage giaiDoan, DateTime? henKiem, int soCau, bool coLuotDangMo)
    {
        var p = await _app.NguoiMoiAsync();
        var kho = new Quiz { UserId = p.UserId, Title = "Kho chữa: " + ChuDe, IsActive = false, IsAdaptive = true };
        var cau = new List<Question>();
        for (var i = 0; i < soCau; i++)
        {
            cau.Add(new Question
            {
                QuizId = kho.Id, Topic = ChuDe, OrderIndex = i, Type = QuestionType.MultipleChoice,
                Content = $"Câu kiểm {i + 1}: mệnh đề WHERE trong truy vấn SQL dùng để làm gì ở tình huống {i + 1}?",
                OptionsJson = JsonSerializer.Serialize(PA), CorrectAnswer = PA[0],
                CognitiveLevel = 1 + i % 3, DifficultyLevel = 1 + i % 3,
            });
        }
        kho.Questions = cau;
        kho.TotalQuestions = cau.Count;
        var ca = new WeaknessCase
        {
            UserId = p.UserId, Topic = ChuDe, PoolQuizId = kho.Id, Factor = (int)WeaknessDiagnosis.Factor.Quen,
            Stage = (int)giaiDoan, NextCheckAt = henKiem, LessonText = "Bài giảng mẫu.", LessonAttempt = 1,
            PendingCheckJson = coLuotDangMo ? JsonSerializer.Serialize(cau.Select(c => c.Id).ToList()) : null,
        };
        await _app.GhiCsdlAsync(db =>
        {
            var d = new Document
            {
                UserId = p.UserId, Title = "Cơ sở dữ liệu — truy vấn", FilePath = "https://res.cloudinary.com/x/raw/upload/sql.pdf",
                FileType = "pdf", Status = DocumentStatus.Ready, TotalChunks = 1
            };
            db.Documents.Add(d);
            db.DocumentChunks.Add(new DocumentChunk
            {
                DocumentId = d.Id, ChunkIndex = 0, TokenCount = 30,
                Content = "Truy vấn SQL: mệnh đề WHERE lọc các dòng thoả điều kiện trước khi gom nhóm; HAVING lọc sau khi gom nhóm."
            });
            db.Quizzes.Add(kho);
            db.WeaknessCases.Add(ca);
            return Task.CompletedTask;
        });
        return (p, ca.Id, cau);
    }

    private static bool LaLoiGoiAi((string PhuongThuc, string ThamSo) x) => x.PhuongThuc.StartsWith("IAiService.");

    /// <summary>Razor mã hoá ký tự ngoài ASCII thành &amp;#x…; ⇒ giải mã trước khi tìm chữ có dấu (cùng cách HoiQuyDot51Tests).</summary>
    private static async Task<(int Ma, string Html)> TrangAsync(PhienDangNhap p, string url)
    {
        var (ma, than) = await p.GetTextAsync(url);
        return (ma, WebUtility.HtmlDecode(than));
    }

    [Fact]
    public async Task TrangKiemTre_KhoCan_KhongGoiAi_VaMoiBamSoanCau()
    {
        // Đạt tạm, đến hạn, kho chỉ còn 2 câu chưa gặp (< 3 câu của lượt kiểm trễ).
        var (p, _, _) = await CaAsync(RemediationPolicy.Stage.DatTam, DateTime.UtcNow.AddDays(-1), soCau: 2, coLuotDangMo: false);

        var truoc = NhatKyDichVu.SoLan;
        var (ma, than) = await TrangAsync(p, "/tutor/due");

        Assert.Equal(200, ma);
        Assert.DoesNotContain(NhatKyDichVu.TuLan(truoc), LaLoiGoiAi);   // mở trang GET không tốn một token nào
        Assert.Contains("/tutor/due/prepare", than);                     // có nút soạn câu (POST, qua cổng ví)
        Assert.Contains(ChuDe, than);
        Assert.DoesNotContain("không có chủ đề nào đến hạn", than);      // trước đây: chủ đề biến mất, trang nói sai
    }

    [Fact]
    public async Task SoanCauKiemTre_PostQuaCong_GoiAi_AiLoiThiBaoLoi()
    {
        var (p, _, _) = await CaAsync(RemediationPolicy.Stage.DatTam, DateTime.UtcNow.AddDays(-1), soCau: 2, coLuotDangMo: false);

        var truoc = NhatKyDichVu.SoLan;
        var res = await p.PostFormAsync("/tutor/due/prepare");

        Assert.Equal(HttpStatusCode.Redirect, res.StatusCode);
        Assert.Equal("/tutor/due", res.Headers.Location!.OriginalString);
        // Dịch vụ giả luôn lỗi ⇒ đúng MỘT lượt sinh kho được thử, rồi báo lỗi cho người học (không trang 500).
        Assert.Single(NhatKyDichVu.TuLan(truoc), LaLoiGoiAi);
        // Phiên thử không mang cookie TempData sang request sau ⇒ kiểm thông báo lỗi ở chính lần chuyển hướng (cùng cách
        // HoiQuyDot50Tests): có cookie TempData nghĩa là trang /tutor/due sẽ hiện dải lỗi.
        Assert.True(res.Headers.TryGetValues("Set-Cookie", out var cookie)
                    && cookie.Any(c => c.Contains("CookieTempDataProvider", StringComparison.Ordinal)),
            "Không có TempData (thông báo lỗi) đi kèm lần chuyển hướng");
    }

    [Fact]
    public async Task SoanCauKiemTre_HetToken_BiCongChan_KhongGoiAi()
    {
        var (p, _, _) = await CaAsync(RemediationPolicy.Stage.DatTam, DateTime.UtcNow.AddDays(-1), soCau: 2, coLuotDangMo: false);
        await Dot55.VoiTokenServiceAsync(_app, t => t.SetFreeUsageAsync(p.UserId, exhaust: true, DateTime.UtcNow));

        var truoc = NhatKyDichVu.SoLan;
        var res = await p.PostFormAsync("/tutor/due/prepare");

        Assert.Equal(HttpStatusCode.Redirect, res.StatusCode);
        Assert.Equal("blocked", res.Headers.GetValues("X-Zenith-Tokens").Single());
        Assert.DoesNotContain(NhatKyDichVu.TuLan(truoc), LaLoiGoiAi);
    }

    [Fact]
    public async Task TrangCa_LuotKiemDangMo_HienLaiCauCu_KhongGoiAi()
    {
        // Lượt kiểm đầu đang mở với 3 câu — ít hơn 5 câu chưa gặp mà EnsurePoolAsync đòi. Bản cũ gọi EnsurePoolAsync TRƯỚC
        // khi lấy câu đang chờ ⇒ gọi AI mỗi lần mở trang Ca. Bản mới trả lại đúng 3 câu đó, không gọi gì.
        var (p, ca, cau) = await CaAsync(RemediationPolicy.Stage.DangChua, null, soCau: 3, coLuotDangMo: true);

        var truoc = NhatKyDichVu.SoLan;
        var (ma, than) = await TrangAsync(p, $"/tutor/case/{ca}");

        Assert.Equal(200, ma);
        Assert.DoesNotContain(NhatKyDichVu.TuLan(truoc), LaLoiGoiAi);
        foreach (var c in cau) Assert.Contains(c.Content, than);
    }

    [Fact]
    public async Task TrangKiemTre_KhoDu_VanMoLuotKiemNhuCu()
    {
        // Kho đủ câu ⇒ hành vi cũ giữ nguyên: mở lượt kiểm 3 câu, không có nút soạn câu, không gọi AI.
        var (p, _, _) = await CaAsync(RemediationPolicy.Stage.DatTam, DateTime.UtcNow.AddDays(-1), soCau: 6, coLuotDangMo: false);

        var truoc = NhatKyDichVu.SoLan;
        var (ma, than) = await TrangAsync(p, "/tutor/due");

        Assert.Equal(200, ma);
        Assert.DoesNotContain(NhatKyDichVu.TuLan(truoc), LaLoiGoiAi);
        Assert.Contains("Nộp 3 câu (1 chủ đề)", than);
        Assert.DoesNotContain("/tutor/due/prepare", than);
    }
}
