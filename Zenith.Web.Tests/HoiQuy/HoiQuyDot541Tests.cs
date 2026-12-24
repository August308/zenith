using System.Net;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Zenith.Application.Common.DTOs.Quiz;
using Zenith.Application.Features.Quizzes;
using Zenith.Application.Features.Quizzes.Commands;
using Zenith.Domain.Entities;
using Zenith.Domain.Enums;
using Zenith.Web.Tests.HaTang;

namespace Zenith.Web.Tests.HoiQuy;

/// <summary>
/// 🆕 (2026-12-13, đợt 54.1) Rà lỗi sau đợt 54: tắt nhóm game mới chỉ ẩn bài "🎯 Thử thách ngày" khỏi trang /quiz, còn
/// chuông, con số đếm, ô tìm kiếm và các bộ chọn quiz vẫn đọc thẳng danh sách đầy đủ. Tài khoản dùng lâu (kể cả tài khoản
/// demo trên web thật) có hàng chục bài như vậy vì job sinh thử thách chạy mỗi sáng từ cuối tháng 10.
///
/// Mỗi test dựng đúng trạng thái đó: một quiz thật + bài thử thách do job sinh trước khi tắt nhóm.
/// </summary>
internal static class Dot541
{
    public const string QuizThat = "Quiz thật đợt 54.1";

    /// <summary>Người mới (hoặc Admin mới) có một quiz thật và <paramref name="soThuThach"/> bài thử thách MỚI HƠN quiz thật.</summary>
    public static async Task<PhienDangNhap> NguoiCoThuThachAsync(UngDungFixture app, int soThuThach = 1, UserRole vaiTro = UserRole.Student)
    {
        var nguoi = await app.NguoiMoiAsync(vaiTro);
        var bayGio = DateTime.UtcNow;
        await app.GhiCsdlAsync(db =>
        {
            // Quiz thật cũ hơn mọi bài thử thách (vẫn trong cửa sổ 7 ngày của chuông) — đúng thứ tự trên tài khoản thật:
            // người học tạo quiz một lần, job thì sinh thêm một bài MỖI SÁNG.
            db.Quizzes.Add(new Quiz { UserId = nguoi.UserId, Title = QuizThat, IsActive = true, TotalQuestions = 5, CreatedAt = bayGio.AddDays(-3) });
            for (var i = 0; i < soThuThach; i++)
                db.Quizzes.Add(new Quiz
                {
                    UserId = nguoi.UserId, IsActive = true, TotalQuestions = 5,
                    Title = DailyChallengeRules.BuildTitle(new DateTime(2026, 12, 12).AddDays(-i)),
                    CreatedAt = bayGio.AddMinutes(-i)
                });
            return Task.CompletedTask;
        });
        return nguoi;
    }

    /// <summary>Tiêu đề mọi mục trong chuông. Đọc qua JSON vì bộ mã hoá mặc định viết chữ có dấu thành \uXXXX.</summary>
    public static async Task<List<string>> TieuDeChuongAsync(PhienDangNhap nguoi)
    {
        var (ma, than) = await nguoi.GetTextAsync("/notification/list");
        Assert.Equal(200, ma);
        using var json = JsonDocument.Parse(than);
        return json.RootElement.EnumerateArray().Select(e => e.GetProperty("title").GetString() ?? "").ToList();
    }

    /// <summary>Tiêu đề kết quả tìm kiếm ⌘K.</summary>
    public static async Task<List<string>> TimAsync(PhienDangNhap nguoi, string q)
    {
        var (ma, than) = await nguoi.GetTextAsync("/search/query?q=" + Uri.EscapeDataString(q));
        Assert.Equal(200, ma);
        using var json = JsonDocument.Parse(than);
        return json.RootElement.GetProperty("results").EnumerateArray().Select(e => e.GetProperty("title").GetString() ?? "").ToList();
    }
}

[Collection(UngDungTatGameCollection.Ten)]
public class HoiQuyDot541TatTests
{
    private readonly UngDungTatGameFixture _app;
    public HoiQuyDot541TatTests(UngDungTatGameFixture app) => _app = app;

    [Fact]
    public async Task Chuong_KhongNhacBaiThuThach_VanNhacQuizThat()
    {
        // Lỗi: chuông bỏ qua bài thử thách nhờ so Id với "thử thách đang hiệu lực" — tắt nhóm thì Id đó là null, nên bài thử
        // thách hiện thành "Quiz “🎯 Thử thách ngày 12/12” chưa làm".
        var nguoi = await Dot541.NguoiCoThuThachAsync(_app);
        var tieuDe = await Dot541.TieuDeChuongAsync(nguoi);
        Assert.DoesNotContain(tieuDe, t => t.Contains(DailyChallengeRules.TitlePrefix, StringComparison.Ordinal));
        Assert.Contains(tieuDe, t => t.Contains(Dot541.QuizThat, StringComparison.Ordinal));
    }

    [Fact]
    public async Task Chuong_MuoiBaiThuThachMoiHon_KhongDayMatQuizThat()
    {
        // Chuông chỉ xét 10 quiz mới nhất. Lọc SAU khi cắt thì mười bài thử thách mới hơn chiếm hết chỗ, quiz thật bị bỏ sót.
        var nguoi = await Dot541.NguoiCoThuThachAsync(_app, soThuThach: 11);
        var tieuDe = await Dot541.TieuDeChuongAsync(nguoi);
        Assert.Contains(tieuDe, t => t.Contains(Dot541.QuizThat, StringComparison.Ordinal));
    }

    [Fact]
    public async Task TongQuan_DemQuiz_KhongTinhBaiThuThach()
    {
        // Danh sách /quiz đã ẩn bài thử thách; con số "N quiz" phải nói cùng một chuyện với danh sách đó.
        var nguoi = await Dot541.NguoiCoThuThachAsync(_app, soThuThach: 3);

        var (_, tongQuan) = await nguoi.GetTextAsync("/dashboard");
        Assert.Contains("<b>1</b> quiz", tongQuan);
    }

    [Fact]
    public async Task TimKiem_KhongTraBaiThuThach()
    {
        var nguoi = await Dot541.NguoiCoThuThachAsync(_app);
        Assert.Empty(await Dot541.TimAsync(nguoi, "Thử thách"));
        Assert.Contains(Dot541.QuizThat, await Dot541.TimAsync(nguoi, "Quiz thật"));
    }

    [Fact]
    public async Task BoChonQuiz_QuanTri_KhongCoBaiThuThach()
    {
        // Tài khoản Admin cũng là người dùng đang hoạt động ⇒ job sinh thử thách cho cả Admin.
        var admin = await Dot541.NguoiCoThuThachAsync(_app, vaiTro: UserRole.Admin);
        var khoa = new Course { Title = "Khoá đợt 54.1", CreatedByUserId = admin.UserId };
        await _app.GhiCsdlAsync(db => { db.Courses.Add(khoa); return Task.CompletedTask; });

        foreach (var url in new[] { "/admin/bank", $"/admin/course/{khoa.Id}" })
        {
            var (ma, than) = await admin.GetTextAsync(url);
            Assert.Equal(200, ma);
            than = WebUtility.HtmlDecode(than);
            Assert.Contains(Dot541.QuizThat, than);
            Assert.DoesNotContain(DailyChallengeRules.TitlePrefix, than);
        }
    }

    [Fact]
    public async Task LamLaiCauSai_ThongBao_KhongNhacXp()
    {
        // Thông báo này hiện thành hộp "thành công" ở trang làm bài, cho MỌI người — tắt nhóm game thì chữ "XP" không còn nghĩa.
        var nguoi = await _app.NguoiMoiAsync();
        const string dung = "Phương án A", sai = "Phương án B";
        var quiz = new Quiz { UserId = nguoi.UserId, Title = "Quiz làm lại đợt 54.1", TotalQuestions = 2, IsActive = true };
        for (var i = 0; i < 2; i++)
            quiz.Questions.Add(new Question
            {
                Content = "Câu " + i, OptionsJson = JsonSerializer.Serialize(new[] { dung, sai, "Phương án C", "Phương án D" }),
                CorrectAnswer = dung, Topic = "Chủ đề", Type = QuestionType.MultipleChoice, DifficultyLevel = 1, OrderIndex = i
            });
        await _app.GhiCsdlAsync(db => { db.Quizzes.Add(quiz); return Task.CompletedTask; });
        var cau = await _app.DocCsdlAsync(db => db.Questions.Where(q => q.QuizId == quiz.Id).OrderBy(q => q.OrderIndex).Select(q => q.Id).ToListAsync());

        using var scope = _app.Factory.Services.CreateScope();
        var luot = await scope.ServiceProvider.GetRequiredService<SubmitQuizCommandHandler>().HandleAsync(new SubmitQuizCommand
        {
            UserId = nguoi.UserId,
            Dto = new SubmitQuizDto { QuizId = quiz.Id, TimeTakenSeconds = 60, Answers = new() { [cau[0]] = sai, [cau[1]] = dung }, QuestionTimingsJson = "{}" }
        });
        Assert.True(luot.IsSuccess, luot.Message);

        var lamLai = scope.ServiceProvider.GetRequiredService<CreateRetryQuizCommandHandler>();
        var lan1 = await lamLai.HandleAsync(new CreateRetryQuizCommand { UserId = nguoi.UserId, AttemptId = luot.Data!.AttemptId });
        var lan2 = await lamLai.HandleAsync(new CreateRetryQuizCommand { UserId = nguoi.UserId, AttemptId = luot.Data!.AttemptId });
        Assert.True(lan1.IsSuccess && lan2.IsSuccess);
        Assert.DoesNotContain("XP", lan1.Message);   // lần đầu: tạo bài mới
        Assert.DoesNotContain("XP", lan2.Message);   // lần sau: mở lại đúng bài đó
    }
}

[Collection(UngDungCollection.Ten)]
public class HoiQuyDot541BatTests
{
    private readonly UngDungFixture _app;
    public HoiQuyDot541BatTests(UngDungFixture app) => _app = app;

    [Fact]
    public async Task Chuong_KhiBat_KhongNhacThuThachNgayCu()
    {
        // Lỗi có từ trước đợt 54: chuông chỉ bỏ qua thử thách CỦA HÔM NAY (đã có mục riêng), còn bài của những ngày trước —
        // đã hết hiệu lực, không còn nhân đôi XP — hiện thành "quiz chưa làm", tới bảy mục một lúc.
        var nguoi = await Dot541.NguoiCoThuThachAsync(_app, soThuThach: 3);
        var tieuDe = await Dot541.TieuDeChuongAsync(nguoi);
        Assert.DoesNotContain(tieuDe, t => t.Contains(DailyChallengeRules.TitlePrefix, StringComparison.Ordinal));
        Assert.Contains(tieuDe, t => t.Contains(Dot541.QuizThat, StringComparison.Ordinal));
    }

    [Fact]
    public async Task KhiBat_DemVaTimKiem_VanCoBaiThuThach()
    {
        // Bật nhóm thì thử thách là một loại quiz bình thường: vẫn được đếm và tìm thấy như trước đợt 54.
        var nguoi = await Dot541.NguoiCoThuThachAsync(_app, soThuThach: 2);
        var (_, tongQuan) = await nguoi.GetTextAsync("/dashboard");
        Assert.Contains("<b>3</b> quiz", tongQuan);
        Assert.NotEmpty(await Dot541.TimAsync(nguoi, "Thử thách"));
    }
}

// 🔧 (2026-12-24, đợt 61) Trang Lịch học thuộc nhóm mục phụ, nay ẩn cùng cấu hình mặc định ⇒ test này chạy trên ứng dụng riêng có mục phụ bật.
[Collection(UngDungTatGameBatMucPhuCollection.Ten)]
public class HoiQuyDot541LichHocTests
{
    private readonly UngDungTatGameBatMucPhuFixture _app;
    public HoiQuyDot541LichHocTests(UngDungTatGameBatMucPhuFixture app) => _app = app;

    [Theory]
    [InlineData("/reminder")]
    [InlineData("/reminder/exam")]
    public async Task BoChonQuiz_LichHoc_KhongCoBaiThuThach(string url)
    {
        var nguoi = await Dot541.NguoiCoThuThachAsync(_app);
        var (ma, than) = await nguoi.GetTextAsync(url);
        Assert.Equal(200, ma);
        than = WebUtility.HtmlDecode(than);
        Assert.Contains(Dot541.QuizThat, than);
        Assert.DoesNotContain(DailyChallengeRules.TitlePrefix, than);
    }
}
