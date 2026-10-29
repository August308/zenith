using Xunit;
using Zenith.Application.Features.Chat;

namespace Zenith.Application.Tests;

/// <summary>
/// 🆕 (2026-09-04, đợt 6) Test cho việc dựng biểu thức CONTAINS của chỉ mục toàn văn.
///
/// ━━ VÌ SAO LỚP NÀY ĐÁNG ĐƯỢC TEST KỸ ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
/// Chuỗi nó sinh ra đi thẳng vào CONTAINSTABLE. Một dấu nháy hay toán tử lạc KHÔNG gây SQL
/// injection (chuỗi vẫn đi qua tham số), nhưng làm CONTAINSTABLE ném lỗi cú pháp — và lỗi đó
/// xảy ra GIỮA một lượt chat, tức người dùng thấy câu hỏi của mình biến mất không lý do.
/// Đây đúng loại lỗi chỉ lộ ra với dữ liệu thật của người dùng, nên phải khoá bằng test.
/// </summary>
public class FullTextQueryTests
{
    // ══ ① LÀM SẠCH TỪNG TỪ ════════════════════════════════════════════════════

    [Theory]
    [InlineData("mạng", "mạng")]
    [InlineData("TCP", "TCP")]
    [InlineData("giaothuc", "giaothuc")]
    [InlineData("RFC793", "RFC793")]
    [InlineData("TCP_NODELAY", "TCP_NODELAY")]
    public void GiuLaiChuSoVaGachDuoi(string vao, string ra)
        => Assert.Equal(ra, FullTextQuery.Sanitize(vao));

    [Theory]
    [InlineData("\"AND\"", "AND")]               // dấu nháy bị loại, chữ AND còn lại nằm trong nháy nên vô hại
    [InlineData("a*b", "ab")]
    [InlineData("x~y", "xy")]
    // 🔧 (2026-09-11) "(a)" → "(ab)". Ca cũ mâu thuẫn với luật MinTermLength = 2 mà chính tệp
    // này kiểm ở TuKhongDungDuoc_TraNull("a"): "(a)" sau khi bỏ ngoặc còn "a" nên PHẢI ra
    // null. Test này chỉ muốn kiểm ngoặc bị loại, nên đổi dữ liệu chứ không đổi luật.
    [InlineData("(ab)", "ab")]
    [InlineData("a&b|c", "abc")]
    public void LOAI_MoiKyTuMangNghiaCuaNgonNguCONTAINS(string vao, string ra)
    {
        // Dùng DANH SÁCH TRẮNG chứ không phải danh sách đen: ngôn ngữ của CONTAINS có nhiều
        // ký tự mang nghĩa và một danh sách đen thì mãi mãi thiếu.
        Assert.Equal(ra, FullTextQuery.Sanitize(vao));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("a")]        // một ký tự chữ — gần như luôn nằm trong danh sách từ bỏ qua
    [InlineData("!!!")]      // không còn ký tự nào sau khi lọc
    public void TuKhongDungDuoc_TraNull(string? vao)
        => Assert.Null(FullTextQuery.Sanitize(vao));

    [Fact]
    public void CHU_SO_MOT_KY_TU_VanDuocGiu()
    {
        // Giữ đúng luật của VietnameseText.ExtractKeywords ("5" giữ, "à" bỏ). Hai nơi cùng nói
        // về "từ khoá" mà lệch nhau thì nhánh toàn văn và nhánh BM25 tìm trên hai tập từ khác
        // nhau, và không ai nhận ra.
        Assert.Equal("5", FullTextQuery.Sanitize("5"));
    }

    // ══ ② DỰNG CẢ BIỂU THỨC ═══════════════════════════════════════════════════

    [Fact]
    public void Build_TACH_CumNhieuTuThanhNhieuNhanh()
    {
        // ⚠️ Hàm này công khai và hợp đồng nói "danh sách từ khoá", nên sớm muộn sẽ có người
        // đưa vào cả một cụm. Gộp cụm thành một chuỗi dính liền ("giaothuc") cho ra một từ
        // KHÔNG tồn tại trong chỉ mục ⇒ nhánh toàn văn im lặng trả rỗng trong khi BM25 vẫn
        // khớp — đúng kiểu mất kết quả âm thầm mà tính năng này sinh ra để loại bỏ.
        Assert.Equal("\"giao\" OR \"thuc\"", FullTextQuery.Build(new[] { "  giao thuc  " }));
    }

    [Fact]
    public void Build_NoiBangOR_VaBaoTungTuTrongNhayKep()
    {
        Assert.Equal("\"mạng\" OR \"TCP\"", FullTextQuery.Build(new[] { "mạng", "TCP" }));
    }

    [Fact]
    public void Build_DungOR_ChuKhongPhaiAND()
    {
        // Người học hỏi bằng câu đầy đủ; đòi mọi từ cùng xuất hiện trong MỘT đoạn thì gần như
        // luôn ra rỗng. Việc lọc tinh là của BM25 ở bước sau.
        var bieuThuc = FullTextQuery.Build(new[] { "giao", "thuc", "mang" })!;
        Assert.Contains(" OR ", bieuThuc);
        Assert.DoesNotContain(" AND ", bieuThuc);
    }

    [Fact]
    public void Build_KhongCoTuNao_TraNull()
    {
        // ⚠️ Nơi gọi PHẢI hiểu null là "không chạy được nhánh toàn văn", KHÔNG phải "tìm tất
        // cả". Hiểu nhầm chỗ này sẽ cho ra một truy vấn không có điều kiện lọc nào.
        //
        // Viết thành hai [Fact] chứ không phải [Theory] với [InlineData(null)]: với tham số
        // kiểu MẢNG, xUnit hiểu InlineData(null) là "không truyền tham số nào" chứ không phải
        // "truyền null" — một cái bẫy quen thuộc của chính thư viện test.
        Assert.Null(FullTextQuery.Build(null));
        Assert.Null(FullTextQuery.Build(Array.Empty<string>()));
    }

    [Fact]
    public void Build_MoiTuDeuKhongDungDuoc_TraNull()
        => Assert.Null(FullTextQuery.Build(new[] { "a", "!", "  " }));

    [Fact]
    public void Build_BoTrung_KhongPhanBietHoaThuong()
    {
        // Mỗi từ là một nhánh OR mà bộ tối ưu phải xử lý; lặp lại cùng một từ chỉ làm truy vấn
        // nặng thêm mà không thêm kết quả nào.
        Assert.Equal("\"TCP\"", FullTextQuery.Build(new[] { "TCP", "tcp", "Tcp" }));
    }

    [Fact]
    public void Build_CHAN_SoTuToiDa()
    {
        var nhieu = Enumerable.Range(0, FullTextQuery.MaxTerms + 10)
            .Select(i => "tu" + i).ToArray();

        var bieuThuc = FullTextQuery.Build(nhieu)!;
        Assert.Equal(FullTextQuery.MaxTerms, bieuThuc.Split(" OR ").Length);
    }

    [Fact]
    public void Build_KhongBaoGioSinhDauNhayLE()
    {
        // Bất biến quan trọng nhất của cả lớp: số dấu nháy kép phải LUÔN CHẴN, nếu không thì
        // CONTAINSTABLE ném lỗi cú pháp. Kiểm trên cả những chuỗi cố ý phá hoại.
        var hiemDoc = new[]
        {
            "\"", "\"\"", "a\"b", "\" OR \"", "'; DROP TABLE Documents; --",
            "mạng\" AND \"bí mật", "*", "NEAR((a,b),5)"
        };

        var bieuThuc = FullTextQuery.Build(hiemDoc);
        if (bieuThuc == null) return;   // lọc sạch hết cũng là kết quả hợp lệ

        Assert.Equal(0, bieuThuc.Count(c => c == '"') % 2);
        Assert.DoesNotContain("*", bieuThuc);
        Assert.DoesNotContain(";", bieuThuc);
        Assert.DoesNotContain("(", bieuThuc);
    }

    [Fact]
    public void Build_CungDauVaoChoCungKetQua_TATDINH()
    {
        var tuKhoa = new[] { "mạng", "giao", "thuc", "TCP" };
        var lan1 = FullTextQuery.Build(tuKhoa);
        for (var i = 0; i < 5; i++)
            Assert.Equal(lan1, FullTextQuery.Build(tuKhoa));
    }

    // ══ ③ NỐI VỚI NHÁNH TỪ KHOÁ THẬT ══════════════════════════════════════════

    [Fact]
    public void TuKhoaThatCuaMotCauHoiTiengViet_ChoBieuThucHopLe()
    {
        // Đi đúng đường mà RagRetrievalService đi: câu hỏi → ExtractKeywords → Build.
        var tuKhoa = VietnameseText.ExtractKeywords(
            "Mô hình OSI có bao nhiêu tầng và tầng vận chuyển làm gì?");

        var bieuThuc = FullTextQuery.Build(tuKhoa);

        Assert.NotNull(bieuThuc);
        Assert.Contains("\"osi\"", bieuThuc!);
        Assert.Equal(0, bieuThuc!.Count(c => c == '"') % 2);
    }

    [Fact]
    public void CauHoiTOAN_TU_DUNG_ChoNull_ChuKhongPhaiBieuThucRong()
    {
        // "là gì và tại sao" — mọi từ đều là từ dừng. Phải trả null để repository lùi về đường
        // cũ, chứ không được trả một chuỗi rỗng rồi đưa vào CONTAINSTABLE.
        var tuKhoa = VietnameseText.ExtractKeywords("là gì và tại sao");
        Assert.Empty(tuKhoa);
        Assert.Null(FullTextQuery.Build(tuKhoa));
    }
}
