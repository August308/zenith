using System.Reflection;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Zenith.Application.Common;
using Zenith.Application.Common.Interfaces;
using Zenith.Application.Features.Flashcards.Commands;
using Zenith.Application.Common.DTOs.Flashcard;
using Zenith.Domain.Entities;
using Zenith.Domain.Enums;
using Zenith.Domain.Interfaces;
using Zenith.Infrastructure.Services.Background;
using Zenith.Infrastructure.Services.Storage;
using Zenith.Web.Tests.HaTang;

namespace Zenith.Web.Tests.HoiQuy;

/// <summary>
/// 🆕 (2026-12-09, đợt 50) Các lỗi tìm được ở lượt rà soát toàn bộ mã trước buổi bảo vệ — phần cần CSDL/DI:
///  1. Xử lý tài liệu hỏng thì trang Tài liệu và thông báo hiện nguyên ex.Message ("Cohere embed API failed after 3
///     attempts", "Document is encrypted"…) — đợt 43 đã thêm ThongBaoAi cho đúng việc này nhưng sót job nền.
///  2. Tạo flashcard: AI trả mảng rỗng vẫn báo XANH "Đã tạo 0 thẻ"; thẻ rỗng vẫn lưu; bấm hai lần ra thẻ trùng.
///  3. Tải tệp tên có "#", "&amp;", "+", "%"… lên Cloudinary bị từ chối vì public id dán nguyên tên tệp.
/// Phần hàm thuần nằm ở Zenith.Application.Tests/Dot50Tests.
/// </summary>
[Collection(UngDungCollection.Ten)]
public class HoiQuyDot50Tests
{
    private readonly UngDungFixture _app;
    public HoiQuyDot50Tests(UngDungFixture app) => _app = app;

    // ── #1 Câu báo khi xử lý tài liệu hỏng ───────────────────────────────────────────────────────────────────

    private async Task<Guid> TaiLieuDangXuLyAsync(Guid chu, string loai = "pdf")
    {
        var tl = new Document
        {
            UserId = chu, Title = "Tài liệu thử đợt 50", FileType = loai, FileSizeBytes = 100,
            FilePath = "https://res.cloudinary.com/demo/raw/upload/v1/zenith/documents/thu-dot-50",
            Status = DocumentStatus.Processing
        };
        await _app.GhiCsdlAsync(db => { db.Documents.Add(tl); return Task.CompletedTask; });
        return tl.Id;
    }

    [Fact]
    public async Task XuLyTaiLieu_KhongTaiDuocTepGoc_GhiCauTiengVietCuaBuoc1_KhongLoLoiGoc()
    {
        var nguoi = await _app.NguoiMoiAsync();
        var maTl = await TaiLieuDangXuLyAsync(nguoi.UserId);

        // Kho lưu trữ giả của bộ test NÉM InvalidOperationException(ThongDiepLoi) ở mọi lời gọi ⇒ hỏng ngay bước 1.
        using (var scope = _app.Factory.Services.CreateScope())
            await scope.ServiceProvider.GetRequiredService<DocumentProcessingJob>().ProcessAsync(maTl);

        var tl = await _app.DocCsdlAsync(db => db.Documents.AsNoTracking().FirstAsync(d => d.Id == maTl));
        Assert.Equal(DocumentStatus.Failed, tl.Status);
        Assert.Equal(ThongBaoAi.XuLyTaiLieuHong(1), tl.ErrorMessage);
        Assert.DoesNotContain(DichVuGia<IStorageService>.ThongDiepLoi, tl.ErrorMessage);
    }

    [Fact]
    public async Task XuLyTaiLieu_TepKhongDocDuoc_GhiCauCuaBuoc2_KhuyenTaiLenLai()
    {
        var nguoi = await _app.NguoiMoiAsync();
        var maTl = await TaiLieuDangXuLyAsync(nguoi.UserId);

        // Tải về được nhưng nội dung không phải PDF ⇒ PdfPig ném ở bước 2 (đọc chữ). Bản cũ ghi nguyên câu tiếng Anh của PdfPig.
        using (var scope = _app.Factory.Services.CreateScope())
        {
            var job = ActivatorUtilities.CreateInstance<DocumentProcessingJob>(scope.ServiceProvider, KhoTraVe.Tao("không phải PDF"u8.ToArray()));
            await job.ProcessAsync(maTl);
        }

        var tl = await _app.DocCsdlAsync(db => db.Documents.AsNoTracking().FirstAsync(d => d.Id == maTl));
        Assert.Equal(DocumentStatus.Failed, tl.Status);
        Assert.Equal(ThongBaoAi.XuLyTaiLieuHong(2), tl.ErrorMessage);
    }

    // ── #2 Tạo flashcard từ tài liệu ─────────────────────────────────────────────────────────────────────────

    private async Task<Guid> TaiLieuCoDoanAsync(Guid chu)
    {
        var tl = new Document
        {
            UserId = chu, Title = "CSDL nhập môn", FileType = "pdf", FilePath = "", Status = DocumentStatus.Ready, TotalChunks = 1
        };
        tl.Chunks.Add(new DocumentChunk
        {
            DocumentId = tl.Id, ChunkIndex = 0,
            Content = "Khoá chính là thuộc tính định danh duy nhất mỗi bộ. Khoá ngoại tham chiếu khoá chính của bảng khác."
        });
        await _app.GhiCsdlAsync(db => { db.Documents.Add(tl); return Task.CompletedTask; });
        return tl.Id;
    }

    private async Task<(Result<List<FlashcardDto>> Kq, List<Flashcard> The)> TaoTheAsync(Guid nguoi, Guid maTl, string jsonAi)
    {
        Result<List<FlashcardDto>> kq;
        using (var scope = _app.Factory.Services.CreateScope())
        {
            var sp = scope.ServiceProvider;
            var handler = new GenerateFlashcardsCommandHandler(
                sp.GetRequiredService<IUnitOfWork>(), AiTraJson.Tao(jsonAi),
                sp.GetRequiredService<IStorageService>(), sp.GetRequiredService<IDocumentTextExtractor>());
            kq = await handler.HandleAsync(new GenerateFlashcardsCommand
            {
                UserId = nguoi, Dto = new GenerateFlashcardsDto { DocumentId = maTl, Count = 10 }
            });
        }
        var the = await _app.DocCsdlAsync(db => db.Flashcards.AsNoTracking().Where(f => f.DocumentId == maTl).ToListAsync());
        return (kq, the);
    }

    [Theory]
    [InlineData("[]")]
    [InlineData("[{\"front\":\"\",\"back\":\"\"},{\"front\":\"Khoá chính\"}]")]
    public async Task TaoThe_AiKhongTraTheNaoDung_BaoLoi_KhongBaoXanhKhongTaoThe(string jsonAi)
    {
        var nguoi = await _app.NguoiMoiAsync();
        var maTl = await TaiLieuCoDoanAsync(nguoi.UserId);

        var (kq, the) = await TaoTheAsync(nguoi.UserId, maTl, jsonAi);

        Assert.False(kq.IsSuccess);
        Assert.DoesNotContain("Đã tạo 0", kq.Message);
        Assert.Empty(the);
    }

    [Fact]
    public async Task TaoThe_BoTheRong_BoTrungVoiTheCuVaTrongCungLo_BaoSoTheBiBo()
    {
        var nguoi = await _app.NguoiMoiAsync();
        var maTl = await TaiLieuCoDoanAsync(nguoi.UserId);
        await _app.GhiCsdlAsync(db =>
        {
            db.Flashcards.Add(new Flashcard { UserId = nguoi.UserId, DocumentId = maTl, Front = "Khoá chính", Back = "Thẻ cũ" });
            return Task.CompletedTask;
        });

        const string jsonAi = """
            [
              {"front":"khoá chính","back":"Trùng thẻ cũ (khác hoa thường)"},
              {"front":"Khoá ngoại","back":"Tham chiếu khoá chính bảng khác"},
              {"front":"","back":"Mặt trước rỗng"},
              {"front":"Khoá ngoại","back":"Trùng ngay trong lô"}
            ]
            """;
        var (kq, the) = await TaoTheAsync(nguoi.UserId, maTl, jsonAi);

        Assert.True(kq.IsSuccess, kq.Message);
        Assert.Equal(2, the.Count);   // thẻ cũ + đúng MỘT thẻ mới
        Assert.Single(the, t => t.Front == "Khoá ngoại" && t.Back == "Tham chiếu khoá chính bảng khác");
        Assert.DoesNotContain(the, t => string.IsNullOrWhiteSpace(t.Front) || string.IsNullOrWhiteSpace(t.Back));
        Assert.Contains("bỏ 2 thẻ trùng", kq.Message);
    }

    // ── #3 Public id Cloudinary ──────────────────────────────────────────────────────────────────────────────

    [Theory]
    [InlineData("Lập trình C#.pdf")]
    [InlineData("Hỏi & đáp?.docx")]
    [InlineData("Chương 1+2 (50%).pptx")]
    [InlineData(" khoảng trắng đầu.pdf")]
    [InlineData("a<b>c\\d.pdf")]
    [InlineData("Bài 1, 2; 3.pdf")]
    public void PublicId_KhongChuaKyTuCloudinaryCam_KhongBatDauBangKhoangTrang(string tenTep)
    {
        var id = CloudinaryStorageService.TaoPublicId(tenTep);
        foreach (var cam in new[] { '?', '&', '#', '\\', '%', '<', '>', '+', ' ', '/', ',', ';', '(', ')' })
            Assert.DoesNotContain(cam, id);
        Assert.False(id.StartsWith('-') || id.StartsWith('_'), id);
    }

    [Fact]
    public void PublicId_GiuChuTiengViet_ChuanHoaNfd_CatTenDai_DuyNhat()
    {
        // Tên tệp từ macOS là dạng tổ hợp (NFD): dấu thanh là ký tự riêng. Không chuẩn hoá thì "Chương" thành "Chu-o-ng".
        var nfd = "Chương 3 Khoá ngoại.pdf".Normalize(System.Text.NormalizationForm.FormD);
        Assert.StartsWith("Chương-3-Khoá-ngoại_", CloudinaryStorageService.TaoPublicId(nfd));

        var dai = CloudinaryStorageService.TaoPublicId(new string('a', 400) + ".pdf");
        Assert.True(dai.Length <= CloudinaryStorageService.MaxTenTrongPublicId + 33, dai.Length.ToString());

        Assert.StartsWith("tep_", CloudinaryStorageService.TaoPublicId("###.pdf"));
        Assert.StartsWith("tep_", CloudinaryStorageService.TaoPublicId(null));
        Assert.NotEqual(CloudinaryStorageService.TaoPublicId("a.pdf"), CloudinaryStorageService.TaoPublicId("a.pdf"));
    }

    // ── #4 Bong bóng câu hỏi trong lịch sử chat ──────────────────────────────────────────────────────────────
    // .bubble.user dùng white-space: pre-wrap; bản cũ để xuống dòng + thụt lề của Razor quanh @msg.Content nên mở lại phiên
    // là mọi câu hỏi cũ cao gấp đôi (đo bằng Chrome: 104px so với 49px của bong bóng vừa gửi).

    [Fact]
    public async Task LichSuChat_BongBongCauHoi_KhongCoKhoangTrangThuaQuanhNoiDung()
    {
        // Phiên DuLieuMau gieo sẵn (một câu hỏi + một trả lời) — tra theo tên để không phụ thuộc test khác tạo thêm phiên.
        var maPhien = await _app.DocCsdlAsync(db => db.ChatSessions.Where(s => s.Title == "Phiên chat " + DuLieuMau.Dau).Select(s => s.Id).FirstAsync());
        var phien = _app.DangNhapA();
        var (ma, html) = await phien.GetTextAsync($"/chat?sessionId={maPhien}");
        Assert.Equal(200, ma);

        var chu = System.Net.WebUtility.HtmlDecode(html);
        var cacBongBong = System.Text.RegularExpressions.Regex.Matches(chu, "<div class=\"bubble user\"[^>]*>(.*?)</div>",
            System.Text.RegularExpressions.RegexOptions.Singleline);
        Assert.NotEmpty(cacBongBong);
        Assert.All(cacBongBong, m => Assert.Equal(m.Groups[1].Value.Trim(), m.Groups[1].Value));
        Assert.Contains(cacBongBong, m => m.Groups[1].Value == "Câu hỏi " + DuLieuMau.Dau);
    }

    // ── #5 Gửi thư hỗ trợ rỗng bằng form thường ──────────────────────────────────────────────────────────────
    // Bản cũ chuyển hướng về trang thư mà không đặt TempData["Error"] — trang tải lại im lặng, người dùng tưởng đã gửi.

    [Fact]
    public async Task HoTro_GuiThuRongBangForm_ChuyenHuongKemThongBaoLoi()
    {
        var phien = _app.DangNhapA();
        var res = await phien.PostFormAsync($"/support/send/{_app.Mau.IdCuaA["thread"][0]}",
            new[] { new KeyValuePair<string, string>("body", "   ") });

        Assert.Equal(System.Net.HttpStatusCode.Redirect, res.StatusCode);
        Assert.True(res.Headers.TryGetValues("Set-Cookie", out var cookie)
                    && cookie.Any(c => c.Contains("CookieTempDataProvider", StringComparison.Ordinal)),
            "Không có TempData (thông báo lỗi) đi kèm lần chuyển hướng");
    }

    // ── Dịch vụ giả riêng cho tệp này ────────────────────────────────────────────────────────────────────────

    /// <summary>IAiService giả chỉ trả một chuỗi JSON định sẵn cho lời gọi sinh flashcard.</summary>
    public class AiTraJson : DispatchProxy
    {
        public string Json { get; set; } = "[]";

        protected override object? Invoke(MethodInfo? phuongThuc, object?[]? thamSo)
            => phuongThuc!.Name == nameof(IAiService.GenerateFlashcardsJsonAsync)
                ? Task.FromResult(Json)
                : throw new NotSupportedException(phuongThuc.Name);

        public static IAiService Tao(string json)
        {
            var ai = Create<IAiService, AiTraJson>();
            ((AiTraJson)(object)ai).Json = json;
            return ai;
        }
    }

    /// <summary>IStorageService giả: tải về trả đúng một mảng byte định sẵn, mọi lời gọi khác ném.</summary>
    public class KhoTraVe : DispatchProxy
    {
        public byte[] Bytes { get; set; } = Array.Empty<byte>();

        protected override object? Invoke(MethodInfo? phuongThuc, object?[]? thamSo)
            => phuongThuc!.Name == nameof(IStorageService.DownloadAsync)
                ? Task.FromResult<Stream>(new MemoryStream(Bytes))
                : throw new NotSupportedException(phuongThuc.Name);

        public static IStorageService Tao(byte[] bytes)
        {
            var kho = Create<IStorageService, KhoTraVe>();
            ((KhoTraVe)(object)kho).Bytes = bytes;
            return kho;
        }
    }
}
