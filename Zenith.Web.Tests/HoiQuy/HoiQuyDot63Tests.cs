using System.Net;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Zenith.Application.Common.Interfaces;
using Zenith.Application.Features.Analysis;
using Zenith.Domain.Entities;
using Zenith.Domain.Enums;
using Zenith.Infrastructure.Services.AI;
using Zenith.Web.Tests.HaTang;

namespace Zenith.Web.Tests.HoiQuy;

/// <summary>
/// 🆕 (2026-12-24, đợt 63) Các lỗi trong "Báo cáo kiểm thử Zenith (Đợt 61)". Số ở tên vùng là số lỗi trong báo cáo đó.
/// </summary>
[Collection(UngDungCollection.Ten)]
public class HoiQuyDot63Tests
{
    private readonly UngDungFixture _app;
    public HoiQuyDot63Tests(UngDungFixture app) => _app = app;

    // ── Lỗi 1: ví token không trừ khi dùng AI qua biểu mẫu ──────────────────────────────────────────────────────────

    /// <summary>
    /// Duyệt MỌI action mang chính sách "ai" (dấu cho biết action có gọi mô hình), không phải danh sách viết tay: thêm một chức
    /// năng AI mới mà người trả token bị rơi giữa đường thì test này đỏ ngay.
    /// </summary>
    [Fact]
    public async Task MoiActionGoiAi_NguoiTraTokenCoMat_KhiActionChay()
    {
        var sp = _app.Factory.Services;
        var ds = DanhSachEndpoint.Lay(sp)
            .Where(e => e.Endpoint.Metadata.OfType<EnableRateLimitingAttribute>().Any(a => a.PolicyName == "ai")).ToList();
        Assert.True(ds.Count >= 18, $"chỉ thấy {ds.Count} action gọi AI");

        var sai = new List<string>();
        foreach (var ep in ds)
        {
            var nguoi = await _app.NguoiMoiAsync();
            var url = DanhSachEndpoint.DuongDan(sp, ep, _ => Guid.NewGuid());
            Assert.NotNull(url);
            await nguoi.DamBaoTokenAsync();
            var tu = GhiNguoiTraVi.SoLan;
            _ = ep.NhanJson ? await nguoi.PostJsonAsync(url!, "{}") : await nguoi.PostFormAsync(url!);
            var lan = GhiNguoiTraVi.TuLan(tu).Where(x => x.Action == ep.Ten).ToList();
            if (lan.Count == 0) sai.Add($"{ep}: action không chạy");
            else if (lan[^1].NguoiTra != nguoi.UserId) sai.Add($"{ep}: người trả = {lan[^1].NguoiTra?.ToString() ?? "không có"}");
            else if (lan[^1].ChucNang != ep.Action.ControllerName) sai.Add($"{ep}: chức năng = {lan[^1].ChucNang}");
        }
        Assert.True(sai.Count == 0, string.Join("\n", sai));
    }

    [Fact]
    public async Task Admin_KhongCoNguoiTraToken_KhiGoiAi()
    {
        var tu = GhiNguoiTraVi.SoLan;
        await _app.DangNhapAdmin().PostFormAsync("/quiz/generate");
        var lan = GhiNguoiTraVi.TuLan(tu).Last(x => x.Action == "Quiz.Generate");
        Assert.Null(lan.NguoiTra);
    }

    // ── Lỗi 2: vòng chữa đúng 5/5 mà vẫn "Chưa đạt" ở lượt thứ hai ──────────────────────────────────────────────────

    private static readonly string[] PA = { "A. Lọc các dòng thoả điều kiện", "B. Sắp xếp kết quả", "C. Gom nhóm", "D. Đổi tên cột" };

    /// <summary>
    /// Ca đang chữa với kho 12 câu như RemediationService tạo: 4 câu Vận dụng, 3 câu Đúng/Sai. Lượt đầu ưu tiên mức cao nên dùng
    /// hết cả 4 câu Vận dụng — đúng điều kiện sinh ra lỗi trong báo cáo.
    /// </summary>
    private async Task<(PhienDangNhap P, Guid Ca, string ChuDe)> CaKhoCanVanDungAsync(int soVanDung = 4, int soDungSai = 3)
    {
        var p = await _app.NguoiMoiAsync();
        var chuDe = "Truy vấn SQL " + Guid.NewGuid().ToString("N")[..8];
        var kho = new Quiz { UserId = p.UserId, Title = "Kho chữa: " + chuDe, IsActive = false, IsAdaptive = true, TotalQuestions = 12 };
        for (var i = 0; i < 12; i++)
        {
            // Câu Đúng/Sai nằm ở cuối (mức thấp) để lượt đầu chỉ lấy một câu — kho vẫn còn hai dạng cho lượt sau.
            var dungSai = i >= 12 - soDungSai;
            kho.Questions.Add(new Question
            {
                QuizId = kho.Id, Topic = chuDe, OrderIndex = i, Type = dungSai ? QuestionType.TrueFalse : QuestionType.MultipleChoice,
                Content = $"Câu kiểm {i + 1}: mệnh đề WHERE trong truy vấn SQL dùng để làm gì ở tình huống {i + 1}?",
                OptionsJson = JsonSerializer.Serialize(dungSai ? new[] { "Đúng", "Sai" } : PA), CorrectAnswer = dungSai ? "Đúng" : PA[0],
                CognitiveLevel = i < soVanDung ? 3 : 1 + i % 2, DifficultyLevel = 2,
            });
        }
        var ca = new WeaknessCase
        {
            UserId = p.UserId, Topic = chuDe, PoolQuizId = kho.Id, Factor = (int)WeaknessDiagnosis.Factor.Quen,
            Stage = (int)RemediationPolicy.Stage.DangChua, LessonText = "Bài giảng mẫu.", LessonAttempt = 1,
        };
        await _app.GhiCsdlAsync(db =>
        {
            var d = new Document { UserId = p.UserId, Title = "Cơ sở dữ liệu", FilePath = "https://res.cloudinary.com/x/raw/upload/sql.pdf",
                FileType = "pdf", Status = DocumentStatus.Ready, TotalChunks = 1 };
            db.Documents.Add(d);
            db.DocumentChunks.Add(new DocumentChunk { DocumentId = d.Id, ChunkIndex = 0, TokenCount = 30,
                Content = $"{chuDe}: mệnh đề WHERE lọc các dòng thoả điều kiện trước khi gom nhóm; HAVING lọc sau khi gom nhóm." });
            db.Quizzes.Add(kho);
            db.WeaknessCases.Add(ca);
            return Task.CompletedTask;
        });
        return (p, ca.Id, chuDe);
    }

    private Task<WeaknessCase> DocCaAsync(Guid ca) => _app.DocCsdlAsync(db => db.WeaknessCases.AsNoTracking().FirstAsync(x => x.Id == ca));

    /// <summary>Mở một lượt kiểm rồi nộp: đúng hết hoặc sai hết. Trả về các câu của lượt.</summary>
    private async Task<List<Question>> LamLuotKiemAsync(PhienDangNhap p, Guid ca, bool dungHet)
    {
        await p.PostFormAsync($"/tutor/case/{ca}/start");
        var ids = JsonSerializer.Deserialize<List<Guid>>((await DocCaAsync(ca)).PendingCheckJson ?? "[]")!;
        var cau = await _app.DocCsdlAsync(db => db.Questions.AsNoTracking().Where(q => ids.Contains(q.Id)).ToListAsync());
        var form = new List<KeyValuePair<string, string>> { new("seconds", "90") };
        foreach (var c in cau)
            form.Add(new($"a[{c.Id}]", dungHet ? c.CorrectAnswer : c.Type == QuestionType.TrueFalse ? "Sai" : PA[1]));
        await p.PostFormAsync($"/tutor/case/{ca}/submit", form);
        return cau;
    }

    [Fact]
    public async Task VongChua_LuotHai_KhoHetCauVanDung_AiKhongSoanDuoc_DungHetThiDat()
    {
        var (p, ca, _) = await CaKhoCanVanDungAsync();

        var lan1 = await LamLuotKiemAsync(p, ca, dungHet: false);
        Assert.Equal(4, lan1.Count(c => c.CognitiveLevel >= RemediationPolicy.VanDung));      // tiền đề: lượt đầu dùng hết câu Vận dụng
        Assert.Equal((int)RemediationPolicy.Stage.DangChua, (await DocCaAsync(ca)).Stage);

        var lan2 = await LamLuotKiemAsync(p, ca, dungHet: true);                              // dịch vụ AI giả luôn lỗi ⇒ không có câu Vận dụng mới
        Assert.Equal(5, lan2.Count);
        Assert.DoesNotContain(lan2, c => c.CognitiveLevel >= RemediationPolicy.VanDung);
        Assert.Equal((int)RemediationPolicy.Stage.DatTam, (await DocCaAsync(ca)).Stage);
    }

    [Fact]
    public async Task VongChua_LuotHai_KhoHetCauVanDung_SoanThemRoiMoiKiem()
    {
        var (p, ca, chuDe) = await CaKhoCanVanDungAsync();
        await LamLuotKiemAsync(p, ca, dungHet: false);

        // Bốn phương án dài ngang nhau: QuestionQualityValidator loại câu có đáp án đúng dài hẳn hơn các phương án sai.
        var pa = new[] { "WHERE đặt trước GROUP BY", "HAVING đặt trước GROUP BY", "ORDER BY đặt trước WHERE", "GROUP BY đặt trước WHERE" };
        var them = JsonSerializer.Serialize(new { questions = Enumerable.Range(1, 3).Select(i => new {
            type = "mc", level = 3, content = $"Tình huống mới {i}: bảng đơn hàng có một triệu dòng, cần lấy đơn của khách số {i} thì viết mệnh đề nào?",
            options = pa, correctAnswer = pa[0], explanation = "WHERE lọc dòng trước khi gom nhóm." }) });
        using var _ = KichBanDichVu.Dat("GenerateStructuredJsonAsync", chuDe, them);

        var lan2 = await LamLuotKiemAsync(p, ca, dungHet: true);
        Assert.Contains(lan2, c => c.CognitiveLevel >= RemediationPolicy.VanDung);             // tiêu chuẩn "vận dụng" vẫn được giữ
        Assert.Equal((int)RemediationPolicy.Stage.DatTam, (await DocCaAsync(ca)).Stage);
    }

    /// <summary>Cùng gốc với lỗi trên: luật "đúng ở 2 dạng câu" cũng từng xét cả kho, kể cả dạng đã dùng hết ở lượt trước.</summary>
    [Fact]
    public async Task VongChua_LuotHai_ChiConMotDangCau_DungHetThiDat()
    {
        var (p, ca, _) = await CaKhoCanVanDungAsync(soVanDung: 4, soDungSai: 1);
        await LamLuotKiemAsync(p, ca, dungHet: false);
        var lan2 = await LamLuotKiemAsync(p, ca, dungHet: true);
        Assert.Single(lan2.Select(c => c.Type).Distinct());
        Assert.Equal((int)RemediationPolicy.Stage.DatTam, (await DocCaAsync(ca)).Stage);
    }

    // ── Lỗi 3 và 6: AI đứt giữa chừng / AI trả về rỗng ở trang Hỏi tài liệu ─────────────────────────────────────────

    /// <summary>Tài liệu có một đoạn chứa từ khoá riêng của test ⇒ nhánh BM25 tìm ra và mô hình được gọi.</summary>
    private Task<Guid> TaiLieuCoTuKhoaAsync(Guid userId, string tuKhoa) => _app.DocCsdlAsync(async db =>
    {
        var d = new Document { UserId = userId, Title = "Tài liệu " + tuKhoa, FilePath = "https://res.cloudinary.com/x/raw/upload/k.pdf",
            FileType = "pdf", Status = DocumentStatus.Ready, TotalChunks = 1 };
        db.Documents.Add(d);
        db.DocumentChunks.Add(new DocumentChunk { DocumentId = d.Id, ChunkIndex = 0, TokenCount = 20,
            Content = $"Khoá ngoại {tuKhoa} là cột tham chiếu tới khoá chính của một bảng khác, giữ toàn vẹn tham chiếu giữa hai bảng." });
        await db.SaveChangesAsync();
        return d.Id;
    });

    private Task<List<ChatMessage>> TinNhanAsync(Guid userId) => _app.DocCsdlAsync(db => db.ChatMessages.AsNoTracking()
        .Where(m => db.ChatSessions.Any(x => x.Id == m.SessionId && x.UserId == userId)).OrderBy(m => m.CreatedAt).ToListAsync());

    private static List<JsonElement> SuKien(string sse) => sse.Split("\n\n", StringSplitOptions.RemoveEmptyEntries)
        .Where(k => k.StartsWith("data:")).Select(k => JsonDocument.Parse(k[5..]).RootElement.Clone()).ToList();

    [Fact]
    public async Task HoiTaiLieu_AiDutGiuaChung_BaoLoi_CauLuuCoGhiRoBiNgat_KhongKiemChungBamNguon()
    {
        var p = await _app.NguoiMoiAsync();
        var tk = "zk" + Guid.NewGuid().ToString("N")[..8];
        var docId = await TaiLieuCoTuKhoaAsync(p.UserId, tk);
        var nuaCau = $"Khoá ngoại {tk} là cột tham chiếu";
        using var _ = KichBanDichVu.Dat("GenerateTextStreamAsync", tk, nuaCau, KichBanDichVu.Dut);

        var tu = NhatKyDichVu.SoLan;
        var res = await p.PostJsonAsync("/chat/stream", new { sessionId = Guid.NewGuid(), documentId = docId, content = $"Khoá ngoại {tk} là gì?" });
        var sk = SuKien(await res.Content.ReadAsStringAsync());

        Assert.Contains(sk, e => e.GetProperty("type").GetString() == "error" && e.GetProperty("message").GetString()!.Contains("Mất kết nối tới AI"));
        var hien = string.Concat(sk.Where(e => e.GetProperty("type").GetString() == "delta").Select(e => e.GetProperty("text").GetString()));
        var luu = (await TinNhanAsync(p.UserId)).Single(m => m.Role == MessageRole.Assistant);
        Assert.StartsWith(nuaCau, luu.Content);
        Assert.Contains("bị ngắt giữa chừng", luu.Content);      // mở lại trang vẫn biết đây là câu cụt
        Assert.Equal(hien, luu.Content);                          // chữ trên màn hình = chữ được lưu
        Assert.Null(luu.GroundednessJson);
        // Nhãn "1/1 ý được tìm thấy trong tài liệu" trên một câu cụt là lời khen sai ⇒ không chạy kiểm chứng cho nó.
        Assert.DoesNotContain(NhatKyDichVu.TuLan(tu), x => x.PhuongThuc.StartsWith("IRerankService.") && x.ThamSo.Contains(nuaCau));
    }

    [Theory]
    [InlineData("")]
    [InlineData("  \n ")]
    public async Task HoiTaiLieu_AiTraRong_BaoLoi_KhongLuuBongBongTrong(string traLoi)
    {
        var p = await _app.NguoiMoiAsync();
        var tk = "zr" + Guid.NewGuid().ToString("N")[..8];
        var docId = await TaiLieuCoTuKhoaAsync(p.UserId, tk);
        using var a = KichBanDichVu.Dat("GenerateTextStreamAsync", tk, traLoi);
        using var b = KichBanDichVu.Dat("GenerateTextAsync", tk, traLoi);
        var than = new { sessionId = Guid.NewGuid(), documentId = docId, content = $"Khoá ngoại {tk} là gì?" };

        // Đường streaming: báo lỗi, không gửi mẩu chữ nào ⇒ trình duyệt tự chuyển sang /chat/send để thử lại một lần.
        var sk = SuKien(await (await p.PostJsonAsync("/chat/stream", than)).Content.ReadAsStringAsync());
        Assert.Contains(sk, e => e.GetProperty("type").GetString() == "error");
        Assert.DoesNotContain(sk, e => e.GetProperty("type").GetString() is "delta" or "done");

        // Đường dự phòng: vẫn rỗng ⇒ nói rõ, không trả bong bóng trống kèm nguồn.
        using var j = JsonDocument.Parse(await (await p.PostJsonAsync("/chat/send", than)).Content.ReadAsStringAsync());
        Assert.False(j.RootElement.GetProperty("success").GetBoolean());
        Assert.Contains("AI", j.RootElement.GetProperty("message").GetString());

        Assert.Empty(await TinNhanAsync(p.UserId));
    }

    // ── Lỗi 11: "Dựng lại" sơ đồ tư duy lúc AI hỏng đè mất bản tốt ───────────────────────────────────────────────────

    [Fact]
    public async Task SoDoTuDuy_DungLaiLucAiHong_GiuNguyenBanCu()
    {
        var p = await _app.NguoiMoiAsync();
        const string banTot = "{\"root\":\"Khoá\",\"branches\":[{\"label\":\"Khoá chính\",\"children\":[]},{\"label\":\"Khoá ngoại\",\"children\":[]},{\"label\":\"Chỉ mục\",\"children\":[]}],\"source\":\"ai\"}";
        var docId = await _app.DocCsdlAsync(async db =>
        {
            var d = new Document { UserId = p.UserId, Title = "Giáo trình khoá", FilePath = "https://res.cloudinary.com/x/raw/upload/k.pdf",
                FileType = "pdf", Status = DocumentStatus.Ready, TotalChunks = 4, MindMapJson = banTot };
            db.Documents.Add(d);
            // Mục lục đánh số ⇒ đường dự phòng "dựng từ mục lục" chạy được — đúng điều kiện làm bản tốt bị đè.
            for (var i = 0; i < 4; i++)
                db.DocumentChunks.Add(new DocumentChunk { DocumentId = d.Id, ChunkIndex = i, TokenCount = 20, Content = $"[{i + 1} Chương số {i + 1} về khoá]\nNội dung của chương {i + 1} nói về khoá chính và khoá ngoại." });
            await db.SaveChangesAsync();
            return d.Id;
        });
        Task<string?> LuuAsync() => _app.DocCsdlAsync(db => db.Documents.AsNoTracking().Where(d => d.Id == docId).Select(d => d.MindMapJson).SingleAsync());

        await p.PostFormAsync($"/document/generatemindmap/{docId}", new[] { new KeyValuePair<string, string>("force", "true") });
        Assert.Equal(banTot, await LuuAsync());

        // Tiền đề của test: tài liệu này THẬT SỰ dựng được sơ đồ từ mục lục khi chưa có bản nào.
        await _app.GhiCsdlAsync(async db => (await db.Documents.SingleAsync(d => d.Id == docId)).MindMapJson = null);
        await p.PostFormAsync($"/document/generatemindmap/{docId}", new[] { new KeyValuePair<string, string>("force", "true") });
        Assert.Contains("\"source\":\"outline\"", await LuuAsync());
    }

    // ── Lỗi 12: dữ liệu sai khuôn ra mã 500 ─────────────────────────────────────────────────────────────────────────

    /// <summary>
    /// Báo cáo chỉ ra hai chỗ (/chat/send, /quiz/submit). Quét MỌI action POST với các kiểu dữ liệu hỏng thay vì chỉ thử hai chỗ đó:
    /// mã 500 cho dữ liệu người gửi tự chế là lỗi của máy chủ, và làm nhật ký đầy lỗi giả.
    /// </summary>
    [Fact]
    public async Task MoiAction_DuLieuSaiKhuon_KhongRa500()
    {
        var sp = _app.Factory.Services;
        var hong = new List<string>();
        var soLan = 0;
        foreach (var ep in DanhSachEndpoint.Lay(sp).Where(e => e.PhuongThuc == "POST"))
        {
            var url = DanhSachEndpoint.DuongDan(sp, ep, _ => Guid.NewGuid());
            if (url is null) continue;
            var laQuanTri = ep.Action.ControllerName.StartsWith("Admin");
            async Task ThuAsync(string moTa, Func<PhienDangNhap, Task<HttpResponseMessage>> gui)
            {
                // Người riêng và IP riêng ⇒ không chạm hạn mức theo phút, và không dùng mất hạn mức của test khác.
                var p = (await _app.NguoiMoiAsync(laQuanTri ? UserRole.Admin : UserRole.Student)).VoiIp($"10.63.{++soLan / 250}.{soLan % 250 + 1}");
                var ma = (int)(await gui(p)).StatusCode;
                if (ma >= 500 || ma < 100) hong.Add($"{ep} [{moTa}] ⇒ {ma}");
            }

            if (ep.NhanJson)
            {
                foreach (var than in new[] { "null", "[]", "{}", "\"chữ\"", "{hỏng", "" })
                    await ThuAsync("thân " + than, p => p.PostJsonAsync(url, than));
                continue;
            }
            // Biểu mẫu: mọi tham số (và thuộc tính của DTO) nhận giá trị rác, kèm khoá từ điển không phải GUID.
            var ten = ep.Action.Parameters.SelectMany(t => t.ParameterType.Namespace?.StartsWith("Zenith") == true && t.ParameterType.IsClass
                ? t.ParameterType.GetProperties().Select(x => x.Name) : new[] { t.BindingInfo?.BinderModelName ?? t.Name }).ToList();
            await ThuAsync("giá trị rác", p => p.PostFormAsync(url, ten.Select(t => new KeyValuePair<string, string>(t, "không-phải-guid"))));
            await ThuAsync("khoá rác", p => p.PostFormAsync(url, ten.Select(t => new KeyValuePair<string, string>(t + "[khong-phai-guid]", "x"))));
        }
        Assert.True(hong.Count == 0, string.Join("\n", hong));
    }

    [Fact]
    public async Task NopQuiz_KhoaRac_BoQuaKhoaRac_VanChamCauDung()
    {
        var (p, _, _) = await _app.NguoiCoDuLieuDemoAsync();
        var quiz = await _app.DocCsdlAsync(async db =>
        {
            var q = new Quiz { UserId = p.UserId, Title = "Bài khoá rác", IsActive = true, TotalQuestions = 1 };
            q.Questions.Add(new Question { QuizId = q.Id, Topic = "SQL", Type = QuestionType.MultipleChoice, Content = "Mệnh đề nào lọc dòng?",
                OptionsJson = JsonSerializer.Serialize(PA), CorrectAnswer = PA[0], DifficultyLevel = 1 });
            db.Quizzes.Add(q);
            await db.SaveChangesAsync();
            return q;
        });
        var res = await p.PostFormAsync("/quiz/submit", new KeyValuePair<string, string>[]
        {
            new("QuizId", quiz.Id.ToString()), new("TimeTakenSeconds", "30"),
            new("Answers[khong-phai-guid]", "x"), new($"Answers[{quiz.Questions.Single().Id}]", PA[0]),
        });
        Assert.Equal(HttpStatusCode.Redirect, res.StatusCode);
        var luot = await _app.DocCsdlAsync(db => db.QuizAttempts.AsNoTracking().SingleAsync(a => a.QuizId == quiz.Id));
        Assert.Equal(1, luot.CorrectCount);
    }
}

/// <summary>🆕 (2026-12-24, đợt 63) Lỗi 3 ở đúng chỗ phát sinh: GeminiAiService đọc luồng SSE của OpenRouter. HTTP giả, không gọi mạng.</summary>
public class HoiQuyDot63LuongAiTests
{
    private sealed class TraLoiGia : HttpMessageHandler
    {
        private readonly string _than, _loai;
        public int SoLan { get; private set; }
        public TraLoiGia(string than, string loai) { _than = than; _loai = loai; }
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            SoLan++;
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(_than, Encoding.UTF8, _loai) });
        }
    }

    private sealed class NhaMayGia : IHttpClientFactory
    {
        private readonly HttpMessageHandler _h;
        public NhaMayGia(HttpMessageHandler h) => _h = h;
        public HttpClient CreateClient(string name) => new(_h, disposeHandler: false) { BaseAddress = new Uri("https://openrouter.ai/api/v1/") };
    }

    private sealed class GhiLai : IAiUsageRecorder
    {
        public List<AiUsage> Ds { get; } = new();
        public Task RecordAsync(AiUsage usage, CancellationToken ct = default) { Ds.Add(usage); return Task.CompletedTask; }
    }

    private static (GeminiAiService Ai, GhiLai Ghi) Dung(string than, string loai)
    {
        var cfg = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["Gemini:ApiKey"] = "sk-test" }).Build();
        var ghi = new GhiLai();
        return (new GeminiAiService(cfg, NullLogger<GeminiAiService>.Instance, new NhaMayGia(new TraLoiGia(than, loai)), ghi), ghi);
    }

    private static string Khung(params string[] ds) => string.Concat(ds.Select(d => $"data: {d}\n\n"));
    private const string Chu = "{\"choices\":[{\"delta\":{\"content\":\"Khoá ngoại là\"}}]}";

    private static async Task<(string Nhan, Exception? Loi)> DocAsync(GeminiAiService ai)
    {
        var sb = new StringBuilder();
        try { await foreach (var d in ai.GenerateTextStreamAsync("câu hỏi")) sb.Append(d); return (sb.ToString(), null); }
        catch (Exception ex) { return (sb.ToString(), ex); }
    }

    public static IEnumerable<object[]> LuongHong() => new[]
    {
        // Dạng OpenRouter gửi khi nhà cung cấp đứt giữa chừng: mã HTTP đã là 200 nên lỗi nằm trong một khung SSE.
        new object[] { "khung error rồi [DONE]", Khung(Chu, "{\"error\":{\"code\":\"server_error\",\"message\":\"Provider disconnected\"},\"choices\":[{\"index\":0,\"delta\":{\"content\":\"\"},\"finish_reason\":\"error\"}]}", "[DONE]") },
        new object[] { "chỉ có finish_reason = error", Khung(Chu, "{\"choices\":[{\"index\":0,\"delta\":{\"content\":\"\"},\"finish_reason\":\"error\"}]}", "[DONE]") },
        new object[] { "khung error không kèm choices", Khung(Chu, "{\"error\":{\"code\":502,\"message\":\"Bad gateway\"}}") },
        new object[] { "đóng kết nối, thiếu [DONE]", Khung(Chu) },
    };

    [Theory]
    [MemberData(nameof(LuongHong))]
    public async Task Luong_DutGiuaChung_NemLoi_VanGiuPhanDaNhan_VanTinhToken(string ten, string sse)
    {
        var (ai, ghi) = Dung(sse, "text/event-stream");
        var (nhan, loi) = await DocAsync(ai);
        Assert.Equal("Khoá ngoại là", nhan);
        Assert.True(loi is not null, $"{ten}: luồng hỏng mà được coi là trả lời xong");
        Assert.Single(ghi.Ds);                                   // phần đã sinh vẫn bị nhà cung cấp tính tiền
    }

    [Theory]
    [InlineData("stop")]
    [InlineData("length")]
    public async Task Luong_ThieuDone_NhungDaCoFinishReason_LaXong(string lyDo)
    {
        var (ai, _) = Dung(Khung(Chu, "{\"choices\":[{\"delta\":{\"content\":\" cột.\"},\"finish_reason\":\"" + lyDo + "\"}]}"), "text/event-stream");
        var (nhan, loi) = await DocAsync(ai);
        Assert.Null(loi);
        Assert.Equal("Khoá ngoại là cột.", nhan);
    }

    [Fact]
    public async Task PhanHoiThuong_FinishReasonError_KhongTraNuaCau()
    {
        var (ai, _) = Dung("{\"choices\":[{\"message\":{\"content\":\"Khoá ngoại là\"},\"finish_reason\":\"error\",\"error\":{\"code\":502,\"message\":\"x\"}}]}", "application/json");
        await Assert.ThrowsAnyAsync<Exception>(() => ai.GenerateTextAsync("câu hỏi"));
    }
}
