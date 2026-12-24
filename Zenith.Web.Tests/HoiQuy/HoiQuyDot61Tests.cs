using System.Net;
using System.Text.RegularExpressions;
using Zenith.Domain.Entities;
using Zenith.Domain.Enums;
using Zenith.Web.Tests.HaTang;

namespace Zenith.Web.Tests.HoiQuy;

/// <summary>
/// 🆕 (2026-12-24, đợt 61) Ẩn mục phụ (Features:Extras) trên ứng dụng thật.
///
/// Ẩn một mục dễ sai theo hai chiều: còn sót một nút dẫn vào trang đã ẩn (người dùng bấm và gặp 404), hoặc chặn nhầm một
/// chức năng chính. Vì vậy ngoài danh sách 404, lớp dưới đi HẾT các trang chính, gom mọi liên kết và mọi form rồi gọi thử.
/// </summary>
internal static partial class Dot61
{
    /// <summary>Đường dẫn GET của mục phụ. {tl} = tài liệu, {quiz} = quiz của người gọi.</summary>
    public static readonly string[] TrangPhu =
    {
        "/tutor", "/report", "/reminder", "/quiz/export/{quiz}", "/flashcard/export", "/analysis/revisionpack",
        "/document/mindmap/{tl}", "/document/audio/{tl}", "/document/audiotranscript/{tl}",
        "/document/outline/{tl}", "/document/studyguide/{tl}", "/document/read/{tl}",
    };

    /// <summary>Đường dẫn POST của mục phụ.</summary>
    public static readonly string[] VietPhu =
    {
        "/quiz/mockexam", "/analysis/misconceptions", "/chat/togglesocratic", "/document/generatebrief/{tl}",
        "/document/generatemindmap/{tl}", "/document/generateaudio/{tl}", "/document/savenote/{tl}", "/document/selectioncards/{tl}",
        "/reminder/create", "/tutor/teach",
    };

    public static string Dien(string mau, Guid taiLieu, Guid quiz) => mau.Replace("{tl}", taiLieu.ToString()).Replace("{quiz}", quiz.ToString());

    [GeneratedRegex("<a\\b[^>]*?\\bhref=\"(/[^\"#]*)")] private static partial Regex LienKet();
    [GeneratedRegex("<form\\b[^>]*>", RegexOptions.Singleline)] private static partial Regex Form();
    [GeneratedRegex("\\baction=\"(/[^\"#]*)")] private static partial Regex DichForm();

    /// <summary>Mọi liên kết và form (POST) nội bộ trong một trang.</summary>
    public static IEnumerable<(string Url, bool LaPost)> LoiRa(string html)
    {
        foreach (Match m in LienKet().Matches(html)) yield return (WebUtility.HtmlDecode(m.Groups[1].Value), false);
        foreach (Match m in Form().Matches(html))
        {
            var dich = DichForm().Match(m.Value);
            if (!dich.Success) continue;
            yield return (WebUtility.HtmlDecode(dich.Groups[1].Value), m.Value.Contains("method=\"post\"", StringComparison.OrdinalIgnoreCase));
        }
    }

    /// <summary>
    /// Mở từng trang (phải 200), gọi thử mọi lối ra. Form được gọi KHÔNG kèm token chống CSRF: đường dẫn có thật dừng ở 400,
    /// đường dẫn đã ẩn dừng ở 404 — nên không có thao tác ghi nào chạy. Trả về các lối ra hỏng, kèm trang chứa nó.
    /// </summary>
    public static async Task<(List<string> Hong, int DaThu)> DiHetAsync(PhienDangNhap nguoi, IEnumerable<string> trang)
    {
        var hong = new List<string>();
        var daThu = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var url in trang)
        {
            var (ma, html) = await nguoi.GetTextAsync(url);
            if (ma != 200) { hong.Add($"{url} → {ma}"); continue; }
            foreach (var (dich, laPost) in LoiRa(html))
            {
                if (dich.StartsWith("//", StringComparison.Ordinal) || dich.Contains("logout", StringComparison.OrdinalIgnoreCase)) continue;
                if (!daThu.Add((laPost ? "POST " : "GET ") + dich)) continue;
                var maDich = laPost
                    ? (int)(await nguoi.PostFormAsync(dich, kemToken: false)).StatusCode
                    : (int)(await nguoi.GetAsync(dich)).StatusCode;
                if (maDich is 404 or 405 or >= 500) hong.Add($"{(laPost ? "POST " : "")}{dich} → {maDich} (ở {url})");
            }
        }
        return (hong, daThu.Count);
    }
}

[Collection(UngDungTatGameCollection.Ten)]
public class HoiQuyDot61TatTests
{
    private readonly UngDungTatGameFixture _app;
    public HoiQuyDot61TatTests(UngDungTatGameFixture app) => _app = app;

    [Fact]
    public async Task MucPhu_GoThangDuongDan_Nhan404()
    {
        var a = _app.DangNhapA();
        var sai = new List<string>();
        foreach (var mau in Dot61.TrangPhu)
        {
            var (ma, _) = await a.GetTextAsync(Dot61.Dien(mau, _app.Mau.TaiLieuA, _app.Mau.QuizA));
            if (ma != 404) sai.Add($"{mau} → {ma}");
        }
        foreach (var mau in Dot61.VietPhu)
        {
            var res = await a.PostFormAsync(Dot61.Dien(mau, _app.Mau.TaiLieuA, _app.Mau.QuizA));
            if (res.StatusCode != HttpStatusCode.NotFound) sai.Add($"POST {mau} → {(int)res.StatusCode}");
        }
        var (maAdmin, _) = await _app.DangNhapAdmin().GetTextAsync("/admin/eval");
        if (maAdmin != 404) sai.Add($"/admin/eval → {maAdmin}");
        Assert.Empty(sai);
    }

    [Fact]
    public async Task SinhVien_DiHetTrangChinh_KhongLoiRaNaoHong()
    {
        var (p, tl, quiz) = await _app.NguoiCoDuLieuDemoAsync();
        var khoa = await KhoaCoTaiLieuAsync(p.UserId);
        var (hong, daThu) = await Dot61.DiHetAsync(p, new[]
        {
            "/dashboard", "/document", $"/document/detail/{tl}", $"/document/study/{tl}", "/chat", $"/chat?documentId={tl}",
            "/quiz", "/quiz/create", $"/quiz/take/{quiz}", "/flashcard", "/analysis", "/course", $"/course/detail/{khoa.Khoa}",
            "/exam", "/token", "/profile", "/support",
        });
        Assert.True(daThu > 30, $"Chỉ thử được {daThu} lối ra — bộ gom liên kết có thể đã hỏng.");
        Assert.Empty(hong);
    }

    [Fact]
    public async Task QuanTri_DiHetTrangChinh_KhongLoiRaNaoHong()
    {
        var (hong, daThu) = await Dot61.DiHetAsync(_app.DangNhapAdmin(), new[]
        {
            "/admin", "/admin/users", "/admin/course", "/admin/bank", "/admin/exams", "/admin/exams/new", "/admin/tokens",
            "/admin/chat-filter", "/admin/fsrs-lab", "/admin/model-eval", "/admin/support",
        });
        Assert.True(daThu > 15, $"Chỉ thử được {daThu} lối ra — bộ gom liên kết có thể đã hỏng.");
        Assert.Empty(hong);
    }

    [Fact]
    public async Task HocVienTrongKhoa_DocDuocTaiLieuCuaKhoa()
    {
        // Trang Khoá học trước đây mở trình đọc (nay là mục phụ) ⇒ đổi sang trang Học. Học viên không phải chủ tài liệu, nên phải
        // chắc rằng trang mới cho họ vào; người ngoài khoá thì không.
        var hocVien = await _app.NguoiMoiAsync();
        var (khoa, tl) = await KhoaCoTaiLieuAsync(hocVien.UserId);
        var (_, trangKhoa) = await hocVien.GetTextAsync($"/course/detail/{khoa}");
        Assert.Contains($"href=\"/document/study/{tl}\"", trangKhoa);
        var (ma, than) = await hocVien.GetTextAsync($"/document/study/{tl}");
        Assert.Equal(200, ma);
        Assert.Contains("Tài liệu khoá đợt 61", WebUtility.HtmlDecode(than));
        // Trang Học nạp chữ qua /document/chunks ⇒ học viên phải đọc được cả ở đó, không chỉ mở được khung trang.
        var (_, doan) = await hocVien.GetTextAsync($"/document/chunks/{tl}?page=0");
        using var json = System.Text.Json.JsonDocument.Parse(doan);
        Assert.True(json.RootElement.GetProperty("success").GetBoolean());
        Assert.Equal(1, json.RootElement.GetProperty("chunks").GetArrayLength());

        var nguoiNgoai = await (await _app.NguoiMoiAsync()).GetAsync($"/document/study/{tl}");
        Assert.NotEqual(HttpStatusCode.OK, nguoiNgoai.StatusCode);
    }

    [Fact]
    public async Task BangLenh_DocCoMucPhu()
    {
        var (_, than) = await _app.DangNhapA().GetTextAsync("/dashboard");
        Assert.Contains("data-extras=\"0\"", than);   // zenith.js đọc cờ này để bỏ Gia sư, Báo cáo tuần, Lịch học khỏi bảng lệnh ⌘K
    }

    private async Task<(Guid Khoa, Guid TaiLieu)> KhoaCoTaiLieuAsync(Guid hocVien)
    {
        var khoa = new Course { Title = "Khoá đợt 61 " + Guid.NewGuid().ToString("N")[..6], CreatedByUserId = _app.Mau.Admin.Id, IsPublished = true };
        var tl = new Document { UserId = _app.Mau.Admin.Id, Title = "Tài liệu khoá đợt 61", FilePath = "x", FileType = "pdf", Status = DocumentStatus.Ready, CourseId = khoa.Id };
        await _app.GhiCsdlAsync(db =>
        {
            db.Courses.Add(khoa);
            db.Documents.Add(tl);
            db.DocumentChunks.Add(new DocumentChunk { DocumentId = tl.Id, ChunkIndex = 0, Content = "Nội dung thử đợt 61: ngăn xếp là cấu trúc vào sau ra trước." });
            db.Enrollments.Add(new Enrollment { CourseId = khoa.Id, UserId = hocVien });
            return Task.CompletedTask;
        });
        return (khoa.Id, tl.Id);
    }
}

[Collection(UngDungCollection.Ten)]
public class HoiQuyDot61BatTests
{
    private readonly UngDungFixture _app;
    public HoiQuyDot61BatTests(UngDungFixture app) => _app = app;

    [Fact]
    public async Task BatLai_MoiTrangPhuVanMoDuoc()
    {
        // Công tắc chỉ có giá trị khi chiều BẬT còn chạy: mọi trang đang ẩn phải mở được trở lại, không cần sửa mã.
        var a = _app.DangNhapA();
        var sai = new List<string>();
        // Trang "audiotranscript" chỉ có khi tài liệu đã sinh bản nghe, bộ dữ liệu mẫu thì không.
        foreach (var mau in Dot61.TrangPhu.Where(m => !m.Contains("audiotranscript", StringComparison.Ordinal)))
        {
            var ma = (int)(await a.GetAsync(Dot61.Dien(mau, _app.Mau.TaiLieuA, _app.Mau.QuizA))).StatusCode;
            if (ma is 404 or >= 500) sai.Add($"{mau} → {ma}");
        }
        Assert.Empty(sai);
        var (_, than) = await a.GetTextAsync("/dashboard");
        Assert.Contains("data-extras=\"1\"", than);
        Assert.Contains("href=\"/tutor\"", than);
    }
}
