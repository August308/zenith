using Xunit;
using Zenith.Application.Features.Chat;

namespace Zenith.Application.Tests;

/// <summary>
/// 🆕 (2026-09-03, đợt 5) Test cho việc kiểm chứng câu trả lời có bám nguồn không.
///
/// ⚠️ Toàn bộ kỳ vọng của phần TÁCH MỆNH ĐỀ đã được đối chiếu bằng bản mô phỏng Python
/// (sim_ground.py) trước khi viết — tách câu tiếng Việt có nhiều ca dễ nhầm, đặc biệt là số
/// thập phân và khối mã.
/// </summary>
public class GroundednessAnalyzerTests
{
    // ── ① Tách mệnh đề ───────────────────────────────────────────────────────

    [Fact]
    public void CauTraLoiRong_KhongCoMenhDeNao()
    {
        Assert.Empty(GroundednessAnalyzer.SplitClaims(null));
        Assert.Empty(GroundednessAnalyzer.SplitClaims(""));
        Assert.Empty(GroundednessAnalyzer.SplitClaims("   \n\t  "));
    }

    [Fact]
    public void SoThapPhan_KHONG_CatCauLamDoi()
    {
        // Nếu không xử lý, "99.99" biến một câu thành hai mảnh vô nghĩa — mà câu trả lời kỹ
        // thuật thì đầy số thập phân.
        var claims = GroundednessAnalyzer.SplitClaims(
            "Giao thức TCP có độ tin cậy 99.99 phần trăm trong điều kiện bình thường. " +
            "Đó là con số rất cao đối với hệ thống mạng hiện nay.");

        Assert.Equal(2, claims.Count);
        Assert.Contains("99.99", claims[0]);
    }

    [Fact]
    public void CauQuaNgan_BiBoQua()
    {
        // "Chào bạn." và "Đúng vậy." không khẳng định gì về tài liệu — chấm điểm chúng vừa tốn
        // một lượt gọi vừa làm loãng tỉ lệ bám nguồn.
        var claims = GroundednessAnalyzer.SplitClaims(
            "Chào bạn. Đúng vậy. Giao thức TCP bảo đảm dữ liệu tới nơi theo đúng thứ tự đã gửi đi.");

        Assert.Single(claims);
        Assert.StartsWith("Giao thức TCP", claims[0]);
    }

    [Fact]
    public void KhoiMa_BiLoaiBoHoanToan()
    {
        var claims = GroundednessAnalyzer.SplitClaims(
            "Đoạn mã sau minh hoạ cách mở một kết nối socket cơ bản.\n" +
            "```csharp\nvar s = new Socket();\ns.Connect(host, 80);\n```\n" +
            "Sau khi kết nối thành công thì có thể gửi dữ liệu qua stream.");

        Assert.Equal(2, claims.Count);
        Assert.DoesNotContain(claims, c => c.Contains("new Socket"));
    }

    [Fact]
    public void KhoiMaChuaDong_ThiBoLuonPhanDuoi()
    {
        // Luồng stream bị đứt giữa chừng là chuyện có thật. Để nguyên phần đuôi sẽ sinh ra
        // hàng loạt mệnh đề rác từ mã nguồn.
        var claims = GroundednessAnalyzer.SplitClaims(
            "Ví dụ minh hoạ cách khai báo một lớp trong ngôn ngữ C sharp như bên dưới đây.\n" +
            "```csharp\nvar x = 1;\nvar y = 2;");

        Assert.Single(claims);
        Assert.DoesNotContain(claims, c => c.Contains("var x"));
    }

    [Fact]
    public void MaNoiTuyen_GiuLaiNoiDung_ChiBoDauNhayNguoc()
    {
        // Khác khối mã: mã nội tuyến thường là một thuật ngữ nằm GIỮA câu, xoá đi thì câu mất
        // nghĩa và không còn đối chiếu được với tài liệu.
        var claims = GroundednessAnalyzer.SplitClaims(
            "Phương thức `Connect` sẽ chặn luồng hiện tại cho tới khi bắt tay ba bước hoàn tất.");

        Assert.Single(claims);
        Assert.Contains("Connect", claims[0]);
        Assert.DoesNotContain("`", claims[0]);
    }

    [Fact]
    public void DongTieuDeMarkdown_BiBoQua()
    {
        var claims = GroundednessAnalyzer.SplitClaims(
            "# Tổng quan về giao thức mạng\n" +
            "Giao thức TCP hoạt động ở tầng giao vận của mô hình OSI bảy tầng.");

        Assert.Single(claims);
        Assert.DoesNotContain(claims, c => c.StartsWith("#"));
    }

    [Fact]
    public void DauDauMucVaSoThuTu_BiCatBo()
    {
        var claims = GroundednessAnalyzer.SplitClaims(
            "- Tầng giao vận chịu trách nhiệm bảo đảm dữ liệu tới nơi nguyên vẹn và đúng thứ tự.\n" +
            "1. Tầng mạng lo việc định tuyến gói tin giữa các mạng khác nhau trên đường đi.");

        Assert.Equal(2, claims.Count);
        Assert.StartsWith("Tầng giao vận", claims[0]);
        Assert.StartsWith("Tầng mạng", claims[1]);
    }

    [Fact]
    public void SoMenhDeBiChanOTranMaxClaims()
    {
        var dai = string.Concat(Enumerable.Range(0, 30)
            .Select(i => $"Đây là câu văn đủ dài để vượt ngưỡng hai lăm ký tự, số {i}. "));

        Assert.Equal(GroundednessAnalyzer.MaxClaims, GroundednessAnalyzer.SplitClaims(dai).Count);
    }

    [Fact]
    public void MenhDeBatDauBangSoThapPhan_KHONG_BiCatCut()
    {
        // 🔧 Lỗi đã sửa: luật "bỏ số thứ tự đầu dòng" không đòi hỏi khoảng trắng sau dấu chấm,
        // nên "3.14 là giá trị xấp xỉ..." biến thành "14 là giá trị xấp xỉ...". Mệnh đề méo đó
        // vừa được gửi cho bộ xếp hạng (⇒ điểm sai) vừa hiện nguyên văn lên giao diện.
        var claims = GroundednessAnalyzer.SplitClaims(
            "3.14 là giá trị xấp xỉ của số pi thường dùng trong các bài toán kỹ thuật.");

        Assert.Single(claims);
        Assert.StartsWith("3.14", claims[0]);
    }

    [Fact]
    public void SoThuTuDauDong_VanBiCatBoDung()
    {
        // Ràng buộc ngược lại của test trên: bản sửa không được làm mất chức năng gốc.
        var claims = GroundednessAnalyzer.SplitClaims(
            "2) Tầng mạng lo việc định tuyến gói tin giữa các mạng khác nhau trên đường đi.");

        Assert.Single(claims);
        Assert.StartsWith("Tầng mạng", claims[0]);
    }

    [Fact]
    public void DauBaCham_LaMOTDauKetCau_KhongPhaiBa()
    {
        // Chú thích cũ nói "dấu ba chấm được xử lý bên dưới" nhưng không có mã nào làm, nên
        // một câu có "..." bị tách thành mệnh đề đầu + hai mảnh "." vô nghĩa + vế sau.
        var claims = GroundednessAnalyzer.SplitClaims(
            "Giao thức TCP đảm bảo thứ tự gói tin... nhưng đánh đổi bằng độ trễ cao hơn UDP.");

        Assert.Equal(2, claims.Count);
        Assert.DoesNotContain(claims, c => c.Trim() == "." || c.Trim() == "..");
    }

    [Fact]
    public void TiLeBamNguon_PhaiNoiRO_KhiChiKiemDuocMotPhan()
    {
        // 🔧 Lỗi đã sửa: bản trước chia cho số mệnh đề ĐÃ CẮT. Câu trả lời 40 ý mà 12 ý đầu
        // bám tài liệu ⇒ báo cáo ghi "12/12 ý được tìm thấy" = 100%, đúng thứ mà cả lớp này
        // sinh ra để chống.
        var daCham = Enumerable.Range(0, 12)
            .Select(i => new GroundednessAnalyzer.ScoredClaim($"Mệnh đề số {i} đủ dài để tính", 0.9, 0))
            .ToList();

        var bc = GroundednessAnalyzer.Build(daCham, totalClaimsBeforeCap: 40);

        Assert.Equal(100, bc.GroundedPercent);          // tỉ lệ trên phần ĐÃ kiểm, không thể khác
        Assert.Contains("40", bc.Summary);              // nhưng câu tóm tắt PHẢI nói tổng thật
        Assert.Contains("12 ý đầu", bc.Summary);
    }

    [Fact]
    public void KhongBiCat_ThiCauTomTatKhongThemPhamVi()
    {
        var daCham = new[]
        {
            new GroundednessAnalyzer.ScoredClaim("Một mệnh đề đủ dài để được tính", 0.9, 0)
        };

        var bc = GroundednessAnalyzer.Build(daCham, totalClaimsBeforeCap: 1);
        Assert.DoesNotContain("ý đầu", bc.Summary);
    }

    [Fact]
    public void SplitClaimsWithTotal_TraDungTongTruocKhiCat()
    {
        var dai = string.Concat(Enumerable.Range(0, 20)
            .Select(i => $"Đây là câu văn đủ dài để vượt ngưỡng hai lăm ký tự, số {i}. "));

        var (claims, tong) = GroundednessAnalyzer.SplitClaimsWithTotal(dai);

        Assert.Equal(GroundednessAnalyzer.MaxClaims, claims.Count);
        Assert.Equal(20, tong);
    }

    // ── ② Gắn nhãn ───────────────────────────────────────────────────────────

    [Theory]
    [InlineData(0.95, GroundednessAnalyzer.ClaimSupport.CoTrongTaiLieu)]
    [InlineData(0.55, GroundednessAnalyzer.ClaimSupport.CoTrongTaiLieu)]   // đúng biên
    [InlineData(0.54, GroundednessAnalyzer.ClaimSupport.GanDung)]
    [InlineData(0.30, GroundednessAnalyzer.ClaimSupport.GanDung)]          // đúng biên
    [InlineData(0.29, GroundednessAnalyzer.ClaimSupport.AiSuyLuan)]
    [InlineData(0.0, GroundednessAnalyzer.ClaimSupport.AiSuyLuan)]
    public void GanNhanTheoNguong(double diem, GroundednessAnalyzer.ClaimSupport mongDoi)
    {
        Assert.Equal(mongDoi, GroundednessAnalyzer.Classify(diem));
    }

    [Fact]
    public void NguongKiemChung_PhaiCHATHON_NguongTruyHoi()
    {
        // Truy hồi cần bao rộng để không bỏ sót; kiểm chứng cần chặt để không cấp "giấy chứng
        // nhận có nguồn" cho một câu chỉ liên quan mơ hồ. Hai việc khác nhau, hai ngưỡng khác
        // nhau — test này khoá lại quan hệ đó để không ai vô tình hạ ngưỡng kiểm chứng.
        Assert.True(GroundednessAnalyzer.SupportedThreshold > GroundednessAnalyzer.PartialThreshold);
        Assert.True(GroundednessAnalyzer.SupportedThreshold >= 0.5);
    }

    // ── ③ Dựng báo cáo ───────────────────────────────────────────────────────

    [Fact]
    public void KhongCoMenhDe_ThiBaoCaoRong()
    {
        var bc = GroundednessAnalyzer.Build(Array.Empty<GroundednessAnalyzer.ScoredClaim>());

        Assert.Empty(bc.Claims);
        Assert.Equal(0, bc.GroundedPercent);
        Assert.False(string.IsNullOrWhiteSpace(bc.Summary));
    }

    [Fact]
    public void TiLeBamNguon_CHI_TinhMenhDeCoTrongTaiLieu()
    {
        // "Gần đúng" KHÔNG được tính vào tỉ lệ. Đếm nó vào là làm con số đẹp lên một cách
        // không trung thực — mà toàn bộ giá trị của tính năng này nằm ở chỗ nó trung thực.
        var bc = GroundednessAnalyzer.Build(new[]
        {
            new GroundednessAnalyzer.ScoredClaim("Mệnh đề có nguồn rõ ràng trong tài liệu", 0.90, 1),
            new GroundednessAnalyzer.ScoredClaim("Mệnh đề chỉ liên quan mơ hồ tới tài liệu", 0.40, 2),
            new GroundednessAnalyzer.ScoredClaim("Mệnh đề hoàn toàn nằm ngoài tài liệu gốc", 0.05, -1),
            new GroundednessAnalyzer.ScoredClaim("Mệnh đề thứ hai cũng có nguồn rõ ràng", 0.80, 3),
        });

        Assert.Equal(4, bc.Claims.Count);
        Assert.Equal(50, bc.GroundedPercent);   // 2/4, KHÔNG phải 3/4
    }

    [Fact]
    public void BaoCao_GiuNguyenThuTuVaChiSoDoan()
    {
        var bc = GroundednessAnalyzer.Build(new[]
        {
            new GroundednessAnalyzer.ScoredClaim("Mệnh đề thứ nhất trong câu trả lời này", 0.90, 7),
            new GroundednessAnalyzer.ScoredClaim("Mệnh đề thứ hai trong câu trả lời này", 0.10, -1),
        });

        Assert.StartsWith("Mệnh đề thứ nhất", bc.Claims[0].Text);
        Assert.Equal(7, bc.Claims[0].ChunkIndex);
        Assert.Equal(GroundednessAnalyzer.ClaimSupport.AiSuyLuan, bc.Claims[1].Support);
    }

    [Fact]
    public void CauTomTat_KhongBaoGioNoiCauTraLoiLaCHINHXAC()
    {
        // Hệ thống chỉ kiểm được câu trả lời có BÁM VÀO tài liệu hay không — nó KHÔNG kiểm
        // được tài liệu có đúng hay không. Nói quá phạm vi mình kiểm được cũng là một dạng
        // bịa, chỉ khác là do hệ thống bịa chứ không phải mô hình.
        foreach (var pt in new[] { 0.0, 25.0, 50.0, 75.0, 100.0 })
        {
            var tom = GroundednessAnalyzer.BuildSummary(pt, 4, (int)(pt / 25));
            Assert.DoesNotContain("chính xác", tom, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("đúng hoàn toàn", tom, StringComparison.OrdinalIgnoreCase);
        }
    }

    // ── ④ Lưu và đọc lại ─────────────────────────────────────────────────────

    [Fact]
    public void GhiRoiDocLai_GiuNguyenNoiDung()
    {
        var goc = GroundednessAnalyzer.Build(new[]
        {
            new GroundednessAnalyzer.ScoredClaim("Mệnh đề đầu tiên có nguồn trong tài liệu", 0.91, 2),
            new GroundednessAnalyzer.ScoredClaim("Mệnh đề thứ hai thì AI tự suy luận ra", 0.11, -1),
        });

        var doc = GroundednessAnalyzer.Parse(GroundednessAnalyzer.Serialize(goc));

        Assert.NotNull(doc);
        Assert.Equal(goc.GroundedPercent, doc!.Value.GroundedPercent);
        Assert.Equal(goc.Summary, doc.Value.Summary);
        Assert.Equal(goc.Claims.Count, doc.Value.Claims.Count);
        Assert.Equal(goc.Claims[0].Text, doc.Value.Claims[0].Text);
        Assert.Equal(goc.Claims[0].Support, doc.Value.Claims[0].Support);
        Assert.Equal(goc.Claims[1].ChunkIndex, doc.Value.Claims[1].ChunkIndex);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("{ hỏng")]
    [InlineData("[1,2,3]")]                      // JSON hợp lệ nhưng sai hình dạng
    [InlineData("{\"claims\": \"không phải mảng\"}")]
    [InlineData("{\"percent\": \"chuỗi chứ không phải số\"}")]
    public void DocDuLieuHong_TraVeNull_KhongBaoGioNem(string? json)
    {
        // Đây là phần TRANG TRÍ THÊM cho câu trả lời. Nó tuyệt đối không được phép làm sập
        // trang lịch sử hội thoại chỉ vì một bản ghi cũ có định dạng khác.
        var ketQua = GroundednessAnalyzer.Parse(json);
        Assert.True(ketQua == null || ketQua.Value.Claims.Count == 0);
    }

    // ── ⑤ Nhãn hiển thị ──────────────────────────────────────────────────────

    [Fact]
    public void MoiMucDeuCoNhanTiengVietVaLopCssRieng()
    {
        var moiMuc = new[]
        {
            GroundednessAnalyzer.ClaimSupport.CoTrongTaiLieu,
            GroundednessAnalyzer.ClaimSupport.GanDung,
            GroundednessAnalyzer.ClaimSupport.AiSuyLuan
        };

        var nhan = moiMuc.Select(GroundednessAnalyzer.SupportLabel).ToList();
        var css  = moiMuc.Select(GroundednessAnalyzer.SupportCssClass).ToList();

        Assert.All(nhan, n => Assert.False(string.IsNullOrWhiteSpace(n)));
        Assert.Equal(3, nhan.Distinct().Count());   // ba nhãn phải khác nhau
        Assert.Equal(3, css.Distinct().Count());    // ba lớp CSS phải khác nhau
    }
}
