using Xunit;
using Zenith.Application.Features.Chat;
using Zenith.Application.Features.Documents;

namespace Zenith.Application.Tests;

/// <summary>
/// 🆕 (2026-11-11, đợt 40) Hai mảnh logic mới của đợt rà giao diện:
///   • ChatTitle — tên cuộc hội thoại lấy từ câu hỏi đầu (cột hội thoại không còn toàn "Cuộc hội thoại mới").
///   • ReaderFormat.IsTocWorthy / LooksLikeTableRow — mục lục màn Đọc + hỏi không còn dòng rác.
/// Ca mục lục lấy NGUYÊN VĂN từ nhãn đoạn của báo cáo đồ án August tải lên bản Render (rà ngày 11/11).
/// </summary>
public class Dot40UiTests
{
    // ── ChatTitle ────────────────────────────────────────────────────────────────────────────────────────────

    [Fact]
    public void TenPhien_CauNgan_GiuNguyen_GopKhoangTrang()
        => Assert.Equal("TCP khác UDP thế nào?", ChatTitle.FromQuestion("  TCP   khác\nUDP thế nào?  "));

    [Fact]
    public void TenPhien_CauDai_CatORanhGioiTu_CoDauBaCham()
    {
        var cau = "Giải thích giúp mình cơ chế bắt tay ba bước của giao thức TCP và vì sao UDP lại không cần bước đó";
        var ten = ChatTitle.FromQuestion(cau);
        Assert.EndsWith("…", ten);
        Assert.True(ten.Length <= ChatTitle.MaxChars + 1);
        // Không cắt giữa từ: phần trước "…" phải là một tiền tố của câu gốc kết thúc đúng chỗ có dấu cách.
        var than = ten[..^1];
        Assert.StartsWith(than, cau);
        Assert.Equal(' ', cau[than.Length]);
    }

    [Fact]
    public void TenPhien_TuDauQuaDai_CatCung()
    {
        var ten = ChatTitle.FromQuestion(new string('x', 200));
        Assert.Equal(ChatTitle.MaxChars + 1, ten.Length);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("   ")]
    public void TenPhien_CauRong_VeMacDinh(string? cau) => Assert.Equal(ChatTitle.Default, ChatTitle.FromQuestion(cau));

    [Theory]
    [InlineData("Cuộc hội thoại mới", true)]
    [InlineData("", true)]
    [InlineData("Học kiểu Socratic", false)]   // tên mang nghĩa — không ghi đè
    [InlineData("Khoá: Mạng máy tính", false)]
    [InlineData("TCP khác UDP thế nào?", false)]   // đã đặt tên từ câu trước — không đổi theo câu sau
    public void TenPhien_ChiDoiKhiConTenMacDinh(string ten, bool doi) => Assert.Equal(doi, ChatTitle.ShouldRename(ten));

    // ── Mục lục ──────────────────────────────────────────────────────────────────────────────────────────────

    [Theory]
    [InlineData("CHƯƠNG 2: CƠ SỞ LÝ THUYẾT VÀ CÔNG NGHỆ......................................................... 14")]   // dòng của trang Mục lục
    [InlineData("2.5 điểm")]                                                                                              // chữ thường sau số
    [InlineData("100. ScoreRisk được tính dựa trên điểm trung bình của 10 bài nộp gần nhất, và sẽ")]                       // chương 100 + câu
    [InlineData("Chương 1 Tổng quan đề tài: Trình bày thực tế dẫn đến việc hình thành đề tài, lý do")]                     // câu mô tả chương
    [InlineData("Chương 2 Cơ sở lý thuyết và công nghệ: Trình bày các khái niệm lý thuyết nền tảng")]                      // sau hai chấm là câu
    public void MucLuc_LoaiNhanKhongPhaiTieuDe(string nhan) => Assert.False(ReaderFormat.IsTocWorthy(nhan));

    [Theory]
    [InlineData("CHƯƠNG 2: CƠ SỞ LÝ THUYẾT VÀ CÔNG NGHỆ")]
    [InlineData("DANH MỤC CÁC KÝ HIỆU, CHỮ VIẾT TẮT")]
    [InlineData("2.1.1. ASP.NET Core 8.0 và kiến trúc MVC")]
    [InlineData("3.2.4. Xây dựng mô-đun phân tích điểm yếu dựa trên kết quả làm bài")]   // 14 tiếng — vẫn là tiêu đề
    [InlineData("1 Giới thiệu")]
    public void MucLuc_GiuTieuDeThat(string nhan) => Assert.True(ReaderFormat.IsTocWorthy(nhan));

    private static (int, string) Doan(int i, string nhan) => (i, "[" + nhan + "]\nNội dung đoạn " + i + ".");

    [Fact]
    public void MucLuc_BoCaDayHangBang_GiuTieuDeSoTranDungLe()
    {
        var chunks = new List<(int, string)>
        {
            Doan(0, "1 Tổng quan về hệ thống quản lý học tập"),          // số trần, ≥ 7 tiếng nhưng ĐỨNG LẺ ⇒ giữ
            Doan(1, "1.1. Bối cảnh"),
            Doan(2, "DANH MỤC CÁC KÝ HIỆU, CHỮ VIẾT TẮT"),
            Doan(3, "2 API Application Programming Giao diện lập trình ứng dụng"),
            Doan(4, "3 BCrypt Blowfish Crypt Thuật toán băm mật khẩu một"),
            Doan(5, "9 LMS Learning Management Hệ thống quản lý học tập"),
            Doan(6, "15 SQL Structured Query Language Ngôn ngữ truy vấn cơ sở dữ"),
            Doan(7, "CHƯƠNG 2: CƠ SỞ LÝ THUYẾT VÀ CÔNG NGHỆ"),
        };
        var toc = ReaderFormat.BuildToc(chunks, chunksPerPage: 5);
        Assert.Equal(new[]
        {
            "1 Tổng quan về hệ thống quản lý học tập", "1.1. Bối cảnh",
            "DANH MỤC CÁC KÝ HIỆU, CHỮ VIẾT TẮT", "CHƯƠNG 2: CƠ SỞ LÝ THUYẾT VÀ CÔNG NGHỆ"
        }, toc.Select(t => t.Title).ToArray());
        // Trang vẫn tính theo vị trí THẬT của đoạn trong tài liệu, không theo vị trí trong mục lục đã lọc.
        Assert.Equal(1, toc[^1].Page);
    }

    [Fact]
    public void MucLuc_HaiNhanHangBangLienNhau_ChuaDuThanhBang_Giu()
    {
        Assert.True(ReaderFormat.LooksLikeTableRow("1 Đăng nhập Đúng email và Redirect Đạt"));
        var chunks = new List<(int, string)>
        {
            Doan(0, "1 Đăng nhập Đúng email và Redirect Đạt"),
            Doan(1, "2 Đăng nhập Sai mật khẩu Thông báo lỗi Đạt"),
            Doan(2, "3.1. Kết luận"),
        };
        Assert.Equal(3, ReaderFormat.BuildToc(chunks, chunksPerPage: 5).Count);
    }

    [Fact]
    public void MucLuc_CatTranSauKhiLoc()
    {
        var chunks = Enumerable.Range(0, 200).Select(i => Doan(i, "1." + (i + 1) + ". Mục số " + (i + 1))).ToList();
        Assert.Equal(ReaderFormat.MaxTocItems, ReaderFormat.BuildToc(chunks, chunksPerPage: 10).Count);
    }
}
