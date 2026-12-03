using System.Net;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Zenith.Domain.Entities;
using Zenith.Domain.Enums;
using Zenith.Web.Tests.HaTang;

namespace Zenith.Web.Tests.HoiQuy;

/// <summary>
/// 🆕 (2026-12-03, đợt 48) Ba lỗi tìm được ở lượt rà soát trước buổi chấm:
///  1. /chat/send: mô hình sinh văn bản lỗi ⇒ HTTP 500 và trình duyệt báo "Không thể kết nối" (sai lý do);
///     câu hỏi còn bị lưu lại mà không có lời đáp.
///  2. Trang Tạo quiz bắt ô "Tên bài quiz" dù máy chủ đã tự lấy tên tài liệu khi trống.
///  3. Hình minh hoạ ở trang chủ dùng chữ 9px.
/// Chạy trên ứng dụng thật (ZenithWebFactory): AI, vector, rerank là DichVuGia — gọi tới là ném, đúng
/// như lúc OpenRouter/Cohere sập thật.
/// </summary>
[Collection(UngDungCollection.Ten)]
public class HoiQuyDot48Tests
{
    private readonly UngDungFixture _app;
    public HoiQuyDot48Tests(UngDungFixture app) => _app = app;

    /// <summary>Tài liệu sẵn sàng có một đoạn chứa đúng từ khoá câu hỏi ⇒ nhánh BM25 tìm ra, AI được gọi.</summary>
    private async Task<Guid> TaiLieuCoDoanAsync(Guid userId)
        => await _app.DocCsdlAsync(async db =>
        {
            var d = new Document
            {
                UserId = userId, Title = "Cơ sở dữ liệu — khoá ngoại", FilePath = "https://res.cloudinary.com/x/raw/upload/k.pdf",
                FileType = "pdf", Status = DocumentStatus.Ready, TotalChunks = 1
            };
            db.Documents.Add(d);
            db.DocumentChunks.Add(new DocumentChunk
            {
                DocumentId = d.Id, ChunkIndex = 0, TokenCount = 20,
                Content = "Khoá ngoại là cột tham chiếu tới khoá chính của một bảng khác, giữ toàn vẹn tham chiếu giữa hai bảng."
            });
            await db.SaveChangesAsync();
            return d.Id;
        });

    [Fact]
    public async Task ChatSend_AiSinhVanBanLoi_TraThongBaoAiBan_KhongPhai500_KhongLuuCauHoiDo()
    {
        var nguoi = await _app.NguoiMoiAsync();
        var docId = await TaiLieuCoDoanAsync(nguoi.UserId);

        var res = await nguoi.PostJsonAsync("/chat/send", new
        {
            sessionId = Guid.NewGuid(),   // phiên chưa có ⇒ handler tự tạo phiên theo documentId
            documentId = docId,
            content = "Khoá ngoại là gì?"
        });

        // Trước đợt 48: 500 ⇒ zenith.js rơi vào catch và hiện "Không thể kết nối. Thử lại sau."
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        using var json = JsonDocument.Parse(await res.Content.ReadAsStringAsync());
        Assert.False(json.RootElement.GetProperty("success").GetBoolean());
        var loi = json.RootElement.GetProperty("message").GetString()!;
        Assert.Contains("AI đang bận", loi);
        Assert.DoesNotContain(DichVuGia<object>.ThongDiepLoi, loi);

        // Không còn câu hỏi "mồ côi" trong lịch sử: hỏng thì không lưu gì, giống đường streaming.
        var soTin = await _app.DocCsdlAsync(db => db.ChatMessages
            .CountAsync(m => db.ChatSessions.Any(s => s.Id == m.SessionId && s.UserId == nguoi.UserId)));
        Assert.Equal(0, soTin);
    }

    [Fact]
    public async Task XoaTaiLieu_DaCoQuizTheVaPhienHoiDap_XoaDuoc_GiuLaiQuizTheVaPhien()
    {
        // Trước đợt 48: EF xếp DELETE Documents trước UPDATE Quizzes ⇒ vi phạm khoá ngoại ⇒ 500.
        var nguoi = await _app.NguoiMoiAsync();
        var docId = await TaiLieuCoDoanAsync(nguoi.UserId);
        var (quizId, theId, phienId) = await _app.DocCsdlAsync(async db =>
        {
            var q = new Quiz { UserId = nguoi.UserId, DocumentId = docId, Title = "Quiz khoá ngoại", TotalQuestions = 0 };
            var t = new Flashcard { UserId = nguoi.UserId, DocumentId = docId, Front = "Khoá ngoại", Back = "Cột tham chiếu khoá chính" };
            var s = new ChatSession { UserId = nguoi.UserId, DocumentId = docId };
            db.Quizzes.Add(q); db.Flashcards.Add(t); db.ChatSessions.Add(s);
            db.DocumentNotes.Add(new DocumentNote { UserId = nguoi.UserId, DocumentId = docId, SelectedText = "Khoá ngoại", Content = "ghi chú" });
            await db.SaveChangesAsync();
            return (q.Id, t.Id, s.Id);
        });

        var res = await nguoi.PostFormAsync($"/document/delete/{docId}");
        Assert.True((int)res.StatusCode < 500, $"Xoá tài liệu trả {(int)res.StatusCode}");

        Assert.False(await _app.DocCsdlAsync(db => db.Documents.AnyAsync(d => d.Id == docId)));
        // Giữ lại, chỉ gỡ liên kết — đúng thiết kế NoAction của ba khoá ngoại.
        Assert.Null(await _app.DocCsdlAsync(db => db.Quizzes.Where(x => x.Id == quizId).Select(x => x.DocumentId).SingleAsync()));
        Assert.Null(await _app.DocCsdlAsync(db => db.Flashcards.Where(x => x.Id == theId).Select(x => x.DocumentId).SingleAsync()));
        Assert.Null(await _app.DocCsdlAsync(db => db.ChatSessions.Where(x => x.Id == phienId).Select(x => x.DocumentId).SingleAsync()));
        // Ghi chú thuộc riêng tài liệu ⇒ cascade xoá theo.
        Assert.False(await _app.DocCsdlAsync(db => db.DocumentNotes.AnyAsync(n => n.DocumentId == docId)));
    }

    [Fact]
    public async Task TaoQuiz_TenBaiKhongBatBuoc_CoGioiHanDoDai()
    {
        var nguoi = await _app.NguoiMoiAsync();
        var (ma, than) = await nguoi.GetTextAsync("/quiz/create");
        Assert.Equal(200, ma);

        var o = System.Text.RegularExpressions.Regex.Match(than, "<input[^>]*id=\"quiz-title\"[^>]*>").Value;
        Assert.NotEqual("", o);
        Assert.DoesNotContain("required", o);
        Assert.Contains("maxlength=\"256\"", o);
    }

    [Fact]
    public async Task TrangChu_HinhMinhHoa_KhongConChu9px()
    {
        var res = await _app.Client.GetAsync("/");
        var than = await res.Content.ReadAsStringAsync();
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        Assert.DoesNotContain("font-size=\"9\"", than);
    }
}
