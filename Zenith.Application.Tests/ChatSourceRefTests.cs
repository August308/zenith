using Xunit;
using Zenith.Application.Features.Chat;

namespace Zenith.Application.Tests;

/// <summary>
/// 🆕 (2026-09-01, đợt 2) Test cho tham chiếu nguồn BẤM ĐƯỢC.
///
/// Điều quan trọng nhất được khoá lại ở đây là TƯƠNG THÍCH NGƯỢC: mọi tin nhắn đã lưu trước
/// đợt nâng cấp đều mang dạng cũ ("3") và sẽ còn nằm trong DB rất lâu. Đọc sai dạng đó thì
/// toàn bộ lịch sử chat cũ hiện sai nguồn — hoặc tệ hơn là ném lỗi khi render.
/// </summary>
public class ChatSourceRefTests
{
    private static readonly Guid DocId = Guid.Parse("11112222-3333-4444-5555-666677778888");

    [Fact]
    public void DangMoi_DungLaiDuocCaHaiPhan()
    {
        var raw = ChatSourceRef.Format(DocId, 7);
        var parsed = ChatSourceRef.Parse(raw);

        Assert.Equal(DocId, parsed.DocumentId);
        Assert.Equal(7, parsed.ChunkIndex);
        Assert.True(parsed.IsClickable);
    }

    [Fact]
    public void DangCU_VanDocDuoc_ChiLaKhongBamDuoc()
    {
        // Tin nhắn lưu trước đợt nâng cấp — vẫn phải hiện chip "Đoạn #3" bình thường.
        var parsed = ChatSourceRef.Parse("3");

        Assert.Null(parsed.DocumentId);
        Assert.Equal(3, parsed.ChunkIndex);
        Assert.False(parsed.IsClickable);
        Assert.Equal("Đoạn #3", parsed.Display);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("hoàn toàn không phải định dạng nào")]
    [InlineData("khong-phai-guid:5")]
    public void ChuoiHong_KHONGNemLoi(string? raw)
    {
        // Dữ liệu này chỉ để hiển thị — không đáng làm vỡ cả trang lịch sử chat.
        var parsed = ChatSourceRef.Parse(raw);
        Assert.False(string.IsNullOrWhiteSpace(parsed.Display));

        // 🔧 (2026-09-04) Assert cũ LUÔN ĐÚNG: Display là "Đoạn #" + ChunkIndex nên không thể
        // rỗng với bất kỳ đầu vào nào. Test chỉ còn tác dụng "không ném". Thêm hai khẳng định
        // thật về hành vi mong muốn với chuỗi hỏng.
        Assert.False(parsed.IsClickable);
    }

    [Fact]
    public void ChuoiHongNhungConSoDoan_ThiVanLayDuocSoDoan()
    {
        var parsed = ChatSourceRef.Parse("khong-phai-guid:5");

        Assert.Null(parsed.DocumentId);
        Assert.Equal(5, parsed.ChunkIndex);
        Assert.False(parsed.IsClickable);
    }

    [Fact]
    public void DocumentIdRong_ThiGhiNhuDangCU()
    {
        // Guid.Empty nghĩa là không biết tài liệu nào — ghi kèm chỉ tạo một chip chết bấm ra lỗi.
        Assert.Equal("4", ChatSourceRef.Format(Guid.Empty, 4));
    }

    [Fact]
    public void NhanHienThiLuonChuaSoDoan()
    {
        Assert.Equal("Đoạn #12", ChatSourceRef.Parse(ChatSourceRef.Format(DocId, 12)).Display);
    }

    [Fact]
    public void DoanSoKhong_VanHopLe()
    {
        // Đoạn đầu tiên của tài liệu có ChunkIndex = 0 — không được nhầm với "không có dữ liệu".
        var parsed = ChatSourceRef.Parse(ChatSourceRef.Format(DocId, 0));

        Assert.Equal(0, parsed.ChunkIndex);
        Assert.True(parsed.IsClickable);
    }
}

/// <summary>
/// 🆕 (2026-09-01, đợt 2) Test cho phép so sánh vector — nền tảng của bộ nhớ đệm ngữ nghĩa.
/// Sai ở đây thì bộ đệm trả nhầm câu trả lời của một câu hỏi KHÁC, và người dùng không có
/// cách nào biết. Đó là loại lỗi tệ nhất một hệ thống học tập có thể mắc.
/// </summary>
public class VectorMathTests
{
    [Fact]
    public void HaiVectorGiongHetNhau_ChoDoTuongDongBangMot()
    {
        var v = new[] { 1f, 2f, 3f, 4f };
        Assert.Equal(1.0, VectorMath.CosineSimilarity(v, v), precision: 9);
    }

    [Fact]
    public void HaiVectorVuongGoc_ChoKhong()
    {
        Assert.Equal(0.0, VectorMath.CosineSimilarity(new[] { 1f, 0f }, new[] { 0f, 1f }), precision: 9);
    }

    [Fact]
    public void HaiVectorNguocChieu_ChoAmMot()
    {
        Assert.Equal(-1.0, VectorMath.CosineSimilarity(new[] { 1f, 2f }, new[] { -1f, -2f }), precision: 9);
    }

    [Fact]
    public void CungHuongKhacDoDai_VanChoBangMot()
    {
        // Cosine chỉ quan tâm HƯỚNG — đúng thứ cần cho việc so nghĩa của hai câu.
        Assert.Equal(1.0, VectorMath.CosineSimilarity(new[] { 1f, 2f }, new[] { 10f, 20f }), precision: 9);
    }

    [Fact]
    public void KetQuaLuonNamTrongKhoangAmMotDenMot()
    {
        var ngauNhien = new Random(11);
        for (var lan = 0; lan < 200; lan++)
        {
            var a = Enumerable.Range(0, 32).Select(_ => (float)(ngauNhien.NextDouble() * 2 - 1)).ToArray();
            var b = Enumerable.Range(0, 32).Select(_ => (float)(ngauNhien.NextDouble() * 2 - 1)).ToArray();
            Assert.InRange(VectorMath.CosineSimilarity(a, b), -1.000001, 1.000001);
        }
    }

    [Fact]
    public void KhacChieuDai_ChoKhongChuKhongNemLoi()
    {
        // Đầu vào đến từ một dịch vụ mạng ngoài; bộ đệm hỏng chỉ nên mất phần tăng tốc.
        Assert.Equal(0, VectorMath.CosineSimilarity(new[] { 1f, 2f }, new[] { 1f, 2f, 3f }));
    }

    [Fact]
    public void VectorNullHoacRong_ChoKhong()
    {
        Assert.Equal(0, VectorMath.CosineSimilarity(null, new[] { 1f }));
        Assert.Equal(0, VectorMath.CosineSimilarity(new[] { 1f }, null));
        Assert.Equal(0, VectorMath.CosineSimilarity(Array.Empty<float>(), Array.Empty<float>()));
    }

    [Fact]
    public void VectorToanKhong_ChoKhongChuKhongChiaChoKhong()
    {
        Assert.Equal(0, VectorMath.CosineSimilarity(new[] { 0f, 0f }, new[] { 1f, 2f }));
    }

    [Fact]
    public void NguongDemDuCaoDePhanBietHaiCauHoiKhacNhau()
    {
        // Khoá lại giá trị ngưỡng: ở mức 0.90, "TCP là gì?" và "UDP là gì?" đã đủ gần để lẫn.
        // Ai hạ ngưỡng xuống sẽ thấy test này đỏ ngay và phải đọc lý do trước khi đổi.
        Assert.True(SemanticAnswerCache.SimilarityThreshold >= 0.95,
            "Hạ ngưỡng dưới 0.95 sẽ khiến bộ đệm trả nhầm câu trả lời của câu hỏi khác");
    }

    [Fact]
    public void KhoaPhamViDemLuonGomNguoiDung()
    {
        // Thiếu userId trong khoá thì người này nhận câu trả lời dựng từ tài liệu của người
        // khác — lỗ hổng nghiêm trọng hơn hẳn lợi ích tiết kiệm hạn mức API.
        var nguoiA = Guid.NewGuid();
        var nguoiB = Guid.NewGuid();
        var taiLieu = Guid.NewGuid();

        Assert.NotEqual(
            SemanticAnswerCache.BuildScopeKey(nguoiA, taiLieu),
            SemanticAnswerCache.BuildScopeKey(nguoiB, taiLieu));
    }

    [Fact]
    public void KhoaPhamViDemTachTheoTaiLieu()
    {
        var nguoi = Guid.NewGuid();

        Assert.NotEqual(
            SemanticAnswerCache.BuildScopeKey(nguoi, Guid.NewGuid()),
            SemanticAnswerCache.BuildScopeKey(nguoi, null));
    }
}
