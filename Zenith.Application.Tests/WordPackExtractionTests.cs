using Xunit;
using Zenith.Application.Features.WordShooter;

namespace Zenith.Application.Tests;

/// <summary>
/// 🆕 (2026-09-29, đợt 20) Bộ LỌC đầu ra của AI thành bộ thẻ chơi được.
///
/// Câu hỏi các ca dưới đây trả lời: "với đầu ra THẬT của mô hình, bộ lọc giữ được bao nhiêu và
/// có loại OAN thẻ nào không". Loại oan tệ hơn cho lọt: cho lọt thì người chơi gặp một thẻ khó
/// bắn, còn loại oan thì bộ 40 khái niệm còn 3 thẻ và người dùng kết luận game bị lỗi.
///
/// Đối chiếu bằng tools/kiem-tra/shooter_sim.py (luật 2.4 bước 3).
/// </summary>
public class WordPackExtractionTests
{
    private static (string?, string?, string?) T(string? prompt, string? answer, string? hint = "")
        => (prompt, answer, hint);

    /// <summary>
    /// Đầu ra điển hình THẬT của mô hình trên một tài liệu mạng máy tính: có thẻ tốt, có định
    /// nghĩa dài, có thẻ cho không, có thẻ trùng, có thẻ thiếu trường.
    /// </summary>
    private static readonly List<(string?, string?, string?)> DauRaThat = new()
    {
        T("giao thức vận chuyển đảm bảo thứ tự gói tin", "TCP", "3 ký tự"),
        T("số cổng mặc định của HTTPS", "443"),
        T("giao thức TCP là gì", "TCP"),                                        // gợi nhắc chứa đáp án
        T("điều kiện để cây AVL cân bằng", "hiệu chiều cao hai cây con không vượt quá 1"),
        T("tầng nào của mô hình OSI lo định tuyến", "tầng mạng", null),
        T("số cổng mặc định của giao thức web bảo mật", "443"),                 // trùng đáp án
        T("", "UDP"),                                                           // thiếu gợi nhắc
        T("giao thức không đảm bảo thứ tự", "udp")
    };

    [Fact]
    public void DauRaThat_GiuDungBonThe()
    {
        var kq = WordPackExtraction.Filter(DauRaThat);

        Assert.Equal(4, kq.Cards.Count);
        Assert.Equal(8, kq.RawCount);
    }

    [Fact]
    public void DauRaThat_DemDungTungLyDoLoai()
    {
        var kq = WordPackExtraction.Filter(DauRaThat);

        Assert.Equal(1, kq.Rejected[WordPackExtraction.LyDoLoai.GoiNhacChuaDapAn]);
        Assert.Equal(1, kq.Rejected[WordPackExtraction.LyDoLoai.DapAnQuaDai]);
        Assert.Equal(1, kq.Rejected[WordPackExtraction.LyDoLoai.TrungDapAn]);
        Assert.Equal(1, kq.Rejected[WordPackExtraction.LyDoLoai.ThieuNoiDung]);
    }

    [Fact]
    public void GiuNGUYENThuTuAiSinhRa()
    {
        var kq = WordPackExtraction.Filter(DauRaThat);
        Assert.Equal(new[] { "TCP", "443", "tầng mạng", "udp" }, kq.Cards.Select(c => c.Answer));
    }

    /// <summary>
    /// Gợi ý rỗng phải thành null, không phải chuỗi rỗng: cột Hint cho phép null, và chuỗi rỗng
    /// trong cơ sở dữ liệu làm mọi phép kiểm "có gợi ý không" phải xét cả hai dạng.
    /// </summary>
    [Fact]
    public void GoiYRongThanhNull()
    {
        var kq = WordPackExtraction.Filter(DauRaThat);
        Assert.Equal("3 ký tự", kq.Cards[0].Hint);
        Assert.Null(kq.Cards[1].Hint);
        Assert.Null(kq.Cards[2].Hint);   // null vào cũng ra null
    }

    /// <summary>
    /// 🔧 (đợt 20) Ca này tìm ra bằng cách LÀM HỎNG CỐ Ý mô phỏng (luật 2.4 bước 2).
    ///
    /// Thẻ bị loại ở bước IsPlayable — SAU khi đáp án đã được ghi vào tập chống trùng — phải trả
    /// lại chỗ, nếu không thì một thẻ hợp lệ cùng đáp án đứng sau sẽ bị loại oan vì "trùng" với
    /// một thẻ đã bị bỏ.
    ///
    /// Ca chạm được đường đó: gợi nhắc TRÙNG y nguyên đáp án, và đáp án dưới 3 ký tự nên phép
    /// "chứa sẵn" bỏ qua ⇒ lọt tới IsPlayable rồi mới bị loại ở đó.
    /// </summary>
    [Fact]
    public void TheBiLoaiOIsPlayable_KHONGGiuChoDapAn()
    {
        var kq = WordPackExtraction.Filter(new List<(string?, string?, string?)>
        {
            T("ab", "ab"),                           // bị loại ở IsPlayable, sau khi đã ghi "ab"
            T("chữ cái đầu bảng chữ cái", "ab")      // phải LỌT
        });

        Assert.Single(kq.Cards);
        Assert.Equal("ab", kq.Cards[0].Answer);
        Assert.Equal(1, kq.Rejected[WordPackExtraction.LyDoLoai.ThieuNoiDung]);
    }

    // ── Đáp án NGẮN không bị phép "chứa sẵn" loại oan ────────────────────────────────────

    /// <summary>
    /// Bỏ lá chắn "đáp án dưới 3 ký tự thì không kiểm chứa sẵn" là loại sạch mọi thẻ ký hiệu toán
    /// và biến số — đáp án "n" nằm lọt trong gần như mọi gợi nhắc tiếng Việt.
    /// </summary>
    [Theory]
    [InlineData("số phần tử trong mảng đầu vào", "n")]
    [InlineData("tỷ số chu vi trên đường kính", "pi")]
    public void DapAnDuoiBaKyTu_KhongBiLoaiOan(string prompt, string answer)
        => Assert.False(WordPackExtraction.GoiNhacChuaDapAn(prompt, answer));

    [Fact]
    public void DapAnTuBaKyTuTroLen_ThiCoKiemChuaSan()
        => Assert.True(WordPackExtraction.GoiNhacChuaDapAn("giao thức TCP hoạt động thế nào", "tcp"));

    [Fact]
    public void DapAnNganNhungTRUNGYNguyenGoiNhac_VanBiLoai()
    {
        // Lá chắn trên chỉ tắt phép "chứa sẵn"; phép so BẰNG NHAU trong IsPlayable vẫn hiệu lực.
        var kq = WordPackExtraction.Filter(new List<(string?, string?, string?)> { T("n", "n") });
        Assert.Empty(kq.Cards);
    }

    // ── Trần số thẻ ─────────────────────────────────────────────────────────────────────

    [Fact]
    public void DungOTranThiKhongTinhPhanConLaiLaBiLoai()
    {
        var nhieu = Enumerable.Range(0, 100)
            .Select(i => T("gợi nhắc số " + i, "dapan" + i)).ToList();

        var kq = WordPackExtraction.Filter(nhieu);

        Assert.Equal(WordShooterRules.MaxCardsPerPack, kq.Cards.Count);
        // Thẻ vượt trần HỢP LỆ, chỉ là không cần — báo chúng "bị loại" sẽ làm câu giải thích cho
        // người dùng sai hoàn toàn ("38 thẻ bị loại vì thiếu nội dung").
        Assert.Empty(kq.Rejected);
    }

    [Fact]
    public void TranNhoHonMotDuocKeoLenMot()
    {
        var kq = WordPackExtraction.Filter(
            new List<(string?, string?, string?)> { T("gợi nhắc đủ dài", "abc") }, maxCards: 0);
        Assert.Single(kq.Cards);
    }

    // ── Đầu vào rỗng / toàn rác ─────────────────────────────────────────────────────────

    [Fact]
    public void DauVaoRongKhongNem()
    {
        var kq = WordPackExtraction.Filter(new List<(string?, string?, string?)>());
        Assert.Empty(kq.Cards);
        Assert.Equal(0, kq.RawCount);
        Assert.Empty(kq.Rejected);
    }

    [Fact]
    public void ToanRacThiKhongThe_NhungVanDemDuocTongTho()
    {
        var kq = WordPackExtraction.Filter(new List<(string?, string?, string?)>
        {
            T(null, null, null), T("", "", "")
        });

        Assert.Empty(kq.Cards);
        Assert.Equal(2, kq.RawCount);
        Assert.Equal(2, kq.Rejected[WordPackExtraction.LyDoLoai.ThieuNoiDung]);
    }

    /// <summary>
    /// Thẻ vướng CẢ HAI lỗi (đáp án dài VÀ gợi nhắc chứa đáp án) phải tính là "đáp án quá dài" —
    /// đó là lý do người dùng sửa được bằng cách đổi yêu cầu cho AI.
    /// </summary>
    [Fact]
    public void VuongCaHaiLoi_ThiBaoLoiDoDaiTruoc()
    {
        var dai = "định nghĩa rất dài không thể gõ kịp trong game";
        var kq = WordPackExtraction.Filter(new List<(string?, string?, string?)>
        {
            T("khái niệm: " + dai, dai)
        });

        Assert.Equal(1, kq.Rejected[WordPackExtraction.LyDoLoai.DapAnQuaDai]);
        Assert.False(kq.Rejected.ContainsKey(WordPackExtraction.LyDoLoai.GoiNhacChuaDapAn));
    }

    /// <summary>
    /// Trùng đáp án so trên dạng ĐÃ CHUẨN HOÁ.
    ///
    /// So nguyên văn thì "TCP" và "tcp" thành hai thẻ, và trong ván chơi người gõ "tcp" sẽ bắn vỡ
    /// cả hai — triệu chứng nhìn thấy: hai vật thể nổ cùng lúc bằng một phát bắn.
    /// </summary>
    [Fact]
    public void TrungDapAnSoTrenDangDaChuanHoa()
    {
        var kq = WordPackExtraction.Filter(new List<(string?, string?, string?)>
        {
            T("giao thức đảm bảo thứ tự", "TCP"),
            T("giao thức của tầng vận chuyển có bắt tay", "tcp"),
            T("giao thức có bắt tay ba bước", "  TCP  ")     // khoảng trắng đầu/cuối bị cắt
        });

        Assert.Single(kq.Cards);
        Assert.Equal(2, kq.Rejected[WordPackExtraction.LyDoLoai.TrungDapAn]);
    }

    /// <summary>
    /// 🔧 (đợt 20 — lượt soi độc lập) Ca này ghim lại một chỗ dễ hiểu sai: Normalize GOM dãy khoảng
    /// trắng thành MỘT dấu cách, nó KHÔNG XOÁ khoảng trắng bên trong.
    ///
    /// Ca test đầu tiên của đợt này viết "  T C P  " kèm chú thích "khoảng trắng cũng được gom" và
    /// kỳ vọng nó trùng với "TCP" — sai, khoá là "t c p". Mã đang ĐÚNG: người gõ "tcp" thật sự
    /// không nên khớp một đáp án viết rời "T C P".
    /// </summary>
    [Fact]
    public void KhoangTrangBenTrong_KHONGBiXoa_NenKhongTinhLaTrung()
    {
        var kq = WordPackExtraction.Filter(new List<(string?, string?, string?)>
        {
            T("giao thức đảm bảo thứ tự", "TCP"),
            T("ba chữ cái viết rời", "T C P")
        });

        Assert.Equal(2, kq.Cards.Count);
        Assert.False(kq.Rejected.ContainsKey(WordPackExtraction.LyDoLoai.TrungDapAn));
    }

    // ── Đủ thẻ để chơi hay không ────────────────────────────────────────────────────────

    [Fact]
    public void BonTheLaDuChoi()
        => Assert.True(WordPackExtraction.Filter(DauRaThat).Cards.Count >= WordShooterRules.MinCardsToPlay);

    [Fact]
    public void HaiTheThiChuaDuChoi()
    {
        var kq = WordPackExtraction.Filter(new List<(string?, string?, string?)>
        {
            T("gợi nhắc một", "aaa"), T("gợi nhắc hai", "bbb")
        });
        Assert.True(kq.Cards.Count < WordShooterRules.MinCardsToPlay);
    }

    // ── Trần độ dài (🔧 lượt soi thứ tư) ────────────────────────────────────────────────

    /// <summary>
    /// Gợi nhắc quá dài thì LOẠI, và báo lý do RIÊNG.
    ///
    /// Lý do riêng chứ không gộp vào ThieuNoiDung vì hai ca đòi người dùng làm hai việc khác nhau:
    /// thiếu nội dung thì đổi tài liệu, còn gợi nhắc quá dài thì ghi rõ yêu cầu cho AI.
    /// </summary>
    [Fact]
    public void GoiNhacQuaDai_BiLoaiVoiLyDoRieng()
    {
        var kq = WordPackExtraction.Filter(new List<(string?, string?, string?)>
        {
            T(new string('g', WordShooterRules.MaxPromptChars + 1), "abc")
        });

        Assert.Empty(kq.Cards);
        Assert.Equal(1, kq.Rejected[WordPackExtraction.LyDoLoai.GoiNhacQuaDai]);
        Assert.False(kq.Rejected.ContainsKey(WordPackExtraction.LyDoLoai.ThieuNoiDung));
    }

    /// <summary>
    /// Gợi ý quá dài thì CẮT, KHÔNG loại thẻ.
    ///
    /// Khác cách xử lý với gợi nhắc, và cố ý: gợi ý chỉ là phần phụ của thuyền vàng, mất nó không
    /// làm thẻ hỏng — còn loại cả thẻ vì một gợi ý dài là bỏ một thẻ hoàn toàn chơi được.
    /// </summary>
    [Fact]
    public void GoiYQuaDai_BiCAT_TheVanLot()
    {
        var kq = WordPackExtraction.Filter(new List<(string?, string?, string?)>
        {
            T("gợi nhắc bình thường", "abc", new string('h', WordShooterRules.MaxHintChars + 50))
        });

        Assert.Single(kq.Cards);
        Assert.Equal(WordShooterRules.MaxHintChars, kq.Cards[0].Hint!.Length);
        Assert.Empty(kq.Rejected);
    }

    /// <summary>
    /// 🔧 (lượt soi thứ tư) Tham số `maxCards` phải được NƠI GỌI truyền vào.
    ///
    /// GenerateWordPackCommandHandler từng gọi `Filter(tho)` và để mặc định 60, nên con số người dùng
    /// nhập không có tác dụng gì: chọn 8 thẻ thì được bộ 11 thẻ (AI xin 12, lọc còn 11). Ca này chỉ
    /// khoá hành vi của chính `Filter`; phần nơi gọi truyền đúng thì không test đơn vị được.
    /// </summary>
    [Fact]
    public void TranTruyenVaoDuocTonTrong()
    {
        var raw = Enumerable.Range(0, 30).Select(i => T("gợi nhắc số " + i, "dapan" + i)).ToList();

        Assert.Equal(8, WordPackExtraction.Filter(raw, maxCards: 8).Cards.Count);
        Assert.Equal(30, WordPackExtraction.Filter(raw, maxCards: 8).RawCount);
    }

    /// <summary>
    /// Tỉ lệ lọt thực tế trên tài liệu học thuật — đây là lý do GeminiAiService xin GẤP RƯỠI số
    /// thẻ người dùng yêu cầu. Xin đúng số cần thì bấm "20 thẻ" sẽ nhận về 12.
    /// </summary>
    [Fact]
    public void TiLeLotTrenTaiLieuHocThuat_BienMinhChoViecXinGapRuoi()
    {
        var hocThuat = new List<(string?, string?, string?)>();
        for (var i = 0; i < 30; i++)
        {
            if (i % 5 < 2) hocThuat.Add(T("khái niệm " + i, "định nghĩa rất dài không thể gõ kịp " + i));
            else hocThuat.Add(T("gợi nhắc " + i, "dap" + i));
        }

        var kq = WordPackExtraction.Filter(hocThuat);
        var tiLe = (double)kq.Cards.Count / kq.RawCount;

        Assert.InRange(tiLe, 0.5, 0.7);
        // 20 thẻ yêu cầu × 1,5 = 30 thẻ xin ⇒ sau lọc còn ít nhất 15.
        Assert.True((int)(Math.Min(Math.Ceiling(20 * 1.5), 60) * tiLe) >= 15);
    }
}
