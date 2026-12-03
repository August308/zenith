using Xunit;
using Zenith.Application.Features.Analysis;
using Zenith.Application.Features.Chat;
using Zenith.Application.Features.Dashboard;
using Zenith.Application.Features.Documents;
using Zenith.Application.Features.Quizzes;

namespace Zenith.Application.Tests;

/// <summary>
/// 🆕 (2026-12-02, đợt 47) Hồi quy cho các lỗi tìm ra khi CHẠY THỬ TRÊN WEB THẬT bằng một tài khoản thật: tải tài liệu,
/// hỏi đáp, sinh quiz, làm bài, ôn thẻ. Mỗi ca ghi lại đúng điều đã thấy trên màn hình.
/// </summary>
public class Dot47DungThatTests
{
    // ── Đáp án luôn ở A ────────────────────────────────────────────────────────────────────────
    // Bài quiz 10 câu AI sinh từ tài liệu CSDL: đáp án đúng ở A cả 10 câu. Bấm A cả bài là 100%.

    private static readonly string[] BonPhuongAn =
    {
        "A. Ràng buộc toàn vẹn thực thể", "B. Ràng buộc toàn vẹn tham chiếu", "C. Ràng buộc miền giá trị", "D. Ràng buộc duy nhất"
    };

    [Fact]
    public void XaoPhuongAn_DapAnDungKhongConLuonO_A_VaPhanBoDuBonViTri()
    {
        var rng = new Random(20261202);
        var demViTri = new int[4];
        for (var lan = 0; lan < 400; lan++)
        {
            var kq = OptionShuffler.Shuffle(BonPhuongAn, "A. Ràng buộc toàn vẹn thực thể", rng);
            Assert.True(kq.DaXao);
            demViTri[kq.Options.IndexOf(kq.CorrectAnswer)]++;
        }
        // 400 lần, kỳ vọng ~100 mỗi vị trí; chỉ cần chắc chắn KHÔNG dồn về một chỗ.
        Assert.All(demViTri, n => Assert.InRange(n, 60, 140));
    }

    [Fact]
    public void XaoPhuongAn_GiuNguyenNoiDung_GanLaiNhanTheoViTri_DapAnTroDungNoiDungCu()
    {
        var kq = OptionShuffler.Shuffle(BonPhuongAn, "A. Ràng buộc toàn vẹn thực thể", new Random(7));
        Assert.Equal(4, kq.Options.Count);
        for (var i = 0; i < 4; i++) Assert.StartsWith($"{(char)('A' + i)}. ", kq.Options[i]);
        Assert.Equal(
            BonPhuongAn.Select(DistractorNotes.StripLetter).OrderBy(x => x),
            kq.Options.Select(DistractorNotes.StripLetter).OrderBy(x => x));
        Assert.Contains(kq.CorrectAnswer, kq.Options);
        Assert.Equal("Ràng buộc toàn vẹn thực thể", DistractorNotes.StripLetter(kq.CorrectAnswer));
    }

    [Fact]
    public void XaoPhuongAn_DapAnGhiKhongNhan_VanNhanRaVaTraVeDungChuoiCoNhanMoi()
    {
        // Mô hình đôi khi ghi correctAnswer không kèm "A. " — so theo nội dung, không theo nguyên chuỗi.
        var kq = OptionShuffler.Shuffle(BonPhuongAn, "Ràng buộc miền giá trị", new Random(3));
        Assert.True(kq.DaXao);
        Assert.Contains(kq.CorrectAnswer, kq.Options);
        Assert.Equal("Ràng buộc miền giá trị", DistractorNotes.StripLetter(kq.CorrectAnswer));
    }

    [Theory]
    [InlineData("D. Tất cả các đáp án trên")]
    [InlineData("D. Cả A và B")]
    public void XaoPhuongAn_CoPhuongAnNoiVeViTri_KhongXao(string phuongAnCuoi)
    {
        var ds = new[] { "A. TCP", "B. UDP", "C. IP", phuongAnCuoi };
        var kq = OptionShuffler.Shuffle(ds, "A. TCP", new Random(1));
        Assert.False(kq.DaXao);
        Assert.Equal(ds, kq.Options);
        Assert.Equal("A. TCP", kq.CorrectAnswer);
    }

    [Theory]
    [InlineData("E. Không có")]          // không khớp phương án nào
    [InlineData("")]
    public void XaoPhuongAn_KhongXacDinhDuocDapAn_KhongXao(string dapAn)
    {
        var kq = OptionShuffler.Shuffle(BonPhuongAn, dapAn, new Random(1));
        Assert.False(kq.DaXao);
        Assert.Equal(BonPhuongAn, kq.Options);
    }

    [Fact]
    public void XaoPhuongAn_HaiPhuongAnTrungNoiDung_KhongXao()
    {
        var ds = new[] { "A. Khoá chính", "B. Khoá ngoại", "C. khoá chính", "D. Siêu khoá" };
        Assert.False(OptionShuffler.Shuffle(ds, "A. Khoá chính", new Random(1)).DaXao);
    }

    [Fact]
    public void XaoPhuongAn_KhongNhanChuCai_XaoMaKhongGanNhan()
    {
        var ds = new[] { "WHERE", "HAVING", "SELECT", "ORDER BY" };
        var kq = OptionShuffler.Shuffle(ds, "WHERE", new Random(11));
        Assert.True(kq.DaXao);
        Assert.Equal(ds.OrderBy(x => x), kq.Options.OrderBy(x => x));
        Assert.Equal("WHERE", kq.CorrectAnswer);
    }

    [Fact]
    public void XaoPhuongAn_NhanHieuNhamDocTruocKhiXao_VanTraDungSauKhiDoiNhan()
    {
        // GenerateQuizCommand đọc nhãn hiểu nhầm theo thứ tự GỐC rồi mới xáo; TagFor tra theo nội dung bỏ nhãn chữ cái.
        var nhan = System.Text.Json.JsonSerializer.Serialize(new Dictionary<string, string>
        {
            ["B. Ràng buộc toàn vẹn tham chiếu"] = "Nhầm khoá chính với khoá ngoại"
        });
        var kq = OptionShuffler.Shuffle(BonPhuongAn, "A. Ràng buộc toàn vẹn thực thể", new Random(5));
        var phuongAnSai = kq.Options.Single(o => o.EndsWith("Ràng buộc toàn vẹn tham chiếu"));
        Assert.Equal("Nhầm khoá chính với khoá ngoại", DistractorNotes.TagFor(nhan, phuongAnSai));
    }

    // ── Trích dẫn + lời chào trong câu trả lời hỏi đáp ─────────────────────────────────────────

    [Fact]
    public void LoiNhacHoiDap_YeuCauTrichDanDangNgan_VaKhongChaoHoi()
    {
        Assert.Contains("[1]", RagPromptBuilder.SystemPrompt);
        Assert.Contains("KHONG ghi chu \"Doan\"", RagPromptBuilder.SystemPrompt);
        Assert.Contains("KHONG chao hoi", RagPromptBuilder.SystemPrompt);
        Assert.Contains("KHONG duoc bia dat", RagPromptBuilder.SystemPrompt);   // điều cũ vẫn còn
    }

    // ── Tổng quan in mã hành động thô ──────────────────────────────────────────────────────────

    [Theory]
    [InlineData("RetryQuiz:5d3f0c1e-0000-0000-0000-000000000001", "Làm lại các câu đã sai")]
    [InlineData("MistakeFlashcards:5d3f0c1e-0000-0000-0000-000000000001", "Biến câu sai thành thẻ ghi nhớ")]
    [InlineData("SelectionFlashcards:5d3f0c1e-0000-0000-0000-000000000001", "Tạo thẻ từ đoạn đã bôi đen")]
    public void HoatDongGanDay_MoiMaHanhDongHocDeuCoCauDich(string ma, string mongDoi)
        => Assert.Equal(mongDoi, ActivityText.Describe(ma, null, null).Text);

    [Fact]
    public void HoatDongGanDay_MoiTienToTinhLaHocDeuCoCauDich_KhongInMaTho()
    {
        // Mọi hành động được tính là "học" đều hiện ở mục Gần đây ⇒ mỗi cái phải có câu dịch, không rơi về nhánh mặc định.
        foreach (var tienTo in StudyStreak.StudyActionPrefixes)
        {
            var dong = ActivityText.Describe(tienTo + ":" + Guid.NewGuid(), null, null);
            Assert.False(dong.Text.StartsWith(tienTo, StringComparison.Ordinal), $"{tienTo} chưa có câu dịch");
        }
    }
}

/// <summary>🆕 (2026-12-02, đợt 47) Phân cấp tiêu đề trong trình đọc — August chụp màn Đọc + hỏi: tên tài liệu và chương
/// lẫn vào nội dung, "[1. …]" còn nguyên ngoặc, không có gì đậm.</summary>
public class Dot47ReaderHeadingTests
{
    [Theory]
    [InlineData("Cơ sở dữ liệu — Ôn tập", 0, 1)]   // nhãn đoạn 0 không đánh số ⇒ tên tài liệu
    [InlineData("1. Mô hình quan hệ và khoá", 0, 2)] // tài liệu mở đầu bằng mục 1 ⇒ không có tên riêng
    [InlineData("1. Mô hình quan hệ và khoá", 3, 2)]
    [InlineData("2.1 Dạng chuẩn 1", 4, 3)]
    [InlineData("3.2.1 Khoá ngoại", 4, 3)]
    [InlineData("Chương 2 — Chuẩn hoá", 0, 2)]
    [InlineData("Bảng tóm tắt", 5, 2)]
    public void CapTieuDe(string nhan, int doan, int mongDoi) => Assert.Equal(mongDoi, ReaderHeadings.LevelOf(nhan, doan));

    [Fact]
    public void DongDauDoan0_LaTenTaiLieu_KhiNganVaKhongPhaiCau()
    {
        Assert.True(ReaderHeadings.FirstParagraphIsTitle(new[] { "Cơ sở dữ liệu — Tài liệu ôn tập chương 1–5", "Tài liệu tóm tắt…" }, 0));
        Assert.False(ReaderHeadings.FirstParagraphIsTitle(new[] { "Cơ sở dữ liệu", "x" }, 1));                       // không phải đoạn 0
        Assert.False(ReaderHeadings.FirstParagraphIsTitle(new[] { "Đây là một câu hoàn chỉnh.", "x" }, 0));           // kết thúc như câu
        Assert.False(ReaderHeadings.FirstParagraphIsTitle(new[] { "1. Giới thiệu", "x" }, 0));                        // là mục
        Assert.False(ReaderHeadings.FirstParagraphIsTitle(new[] { "Chỉ có một đoạn" }, 0));                           // không còn gì sau
        Assert.False(ReaderHeadings.FirstParagraphIsTitle(new[] { "| a | b |", "x" }, 0));                             // hàng bảng
    }

    [Theory]
    [InlineData("Dạng chuẩn 1 (1NF): mọi thuộc tính đều mang giá trị nguyên tố.", "Dạng chuẩn 1 (1NF):")]
    [InlineData("Nguyên tố (Atomicity): hoặc mọi thao tác đều có hiệu lực.", "Nguyên tố (Atomicity):")]
    [InlineData("Ví dụ: DangKy(MaSV, MaMH, Diem) có MaSV là khoá ngoại.", "Ví dụ:")]
    public void CauDan_InDamPhanTruocHaiCham(string doan, string dan) => Assert.Equal(dan, ReaderHeadings.LeadIn(doan)?.LeadIn);

    [Theory]
    [InlineData("Truy cập https://zenith-fnon.onrender.com để xem.")]                    // dấu hai chấm không có khoảng trắng sau
    [InlineData("Buổi học bắt đầu lúc 10:30 sáng.")]                                     // giờ: sau dấu hai chấm không có khoảng trắng
    [InlineData("Một câu rất dài có nhiều hơn tám từ trước dấu hai chấm như thế này: nội dung")]
    [InlineData("Không có dấu hai chấm nào cả")]
    public void CauDan_KhongNhamCauThuong(string doan) => Assert.Null(ReaderHeadings.LeadIn(doan));
}
