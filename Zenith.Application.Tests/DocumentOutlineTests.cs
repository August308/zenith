using Xunit;
using Zenith.Application.Features.Documents;

namespace Zenith.Application.Tests;

/// <summary>
/// 🆕 (2026-09-04, đợt 6) Test cho cây mục lục tài liệu và mức thành thạo từng mục.
///
/// ⚠️ Kỳ vọng số học đã đối chiếu bằng bản mô phỏng Python (sim_outline.py) trước khi viết —
/// phần CỘNG DỒN LÊN CHA đặc biệt dễ sai và mắt người đọc mã rất khó bắt.
/// </summary>
public class DocumentOutlineTests
{
    private static DocumentOutline.ChunkRef C(int i, string content) => new(i, content);
    private static DocumentOutline.TopicResult T(string topic, int total, int correct)
        => new(topic, total, correct);

    /// <summary>Tài liệu mẫu dùng chung: 2 chương, chương 1 có 2 mục con.</summary>
    private static List<DocumentOutline.ChunkRef> TaiLieuMau() => new()
    {
        C(0, "[1 Tong quan mang may tinh]\nnoi dung a"),
        C(1, "[1 Tong quan mang may tinh]\nnoi dung b"),
        C(2, "[1.1 Mo hinh OSI]\nnoi dung c"),
        C(3, "[1.2 Dinh tuyen]\nnoi dung d"),
        C(4, "[2 Giao thuc TCP]\nnoi dung e"),
        C(5, "khong co tieu de nao ca"),
    };

    // ══ ① ĐỌC NHÃN TIÊU ĐỀ ════════════════════════════════════════════════════

    [Fact]
    public void NhanTieuDe_KhopVoiDinhDangCuaSemanticChunker()
    {
        // ⚠️ TEST NÀY LÀ HỢP ĐỒNG GIỮA HAI LỚP. DocumentOutline đọc lại nhãn do
        // SemanticChunker.Compose ghi ra ("[tiêu đề]\n" + nội dung), và hàm đọc đó nằm ở lớp
        // khác nên trình biên dịch KHÔNG bảo vệ được mối liên hệ này. Nếu ai đổi định dạng
        // nhãn ở SemanticChunker mà quên chỗ này thì cây mục lục sẽ RỖNG — im lặng, không lỗi.
        // Nên ở đây gọi thẳng chunker thật rồi đọc lại, chứ không dựng chuỗi bằng tay.
        var chunks = SemanticChunker.Chunk(
            "2.1 Mo hinh OSI\n\n" + string.Join(" ", Enumerable.Repeat("noi dung mang may tinh", 40)),
            chunkSizeTokens: 200, overlapTokens: 0);

        Assert.NotEmpty(chunks);
        Assert.Contains(chunks, c => DocumentOutline.HeadingOf(c) == "2.1 Mo hinh OSI");
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("khong co nhan")]
    [InlineData("[thieu xuong dong]")]
    [InlineData("khong bat dau bang ngoac\n[a]")]
    [InlineData("[]\nnhan rong")]
    public void KhongPhaiNhan_TraNull(string? content)
        => Assert.Null(DocumentOutline.HeadingOf(content));

    // ══ ② TÁCH SỐ VÀ SUY CẤP ══════════════════════════════════════════════════

    [Theory]
    [InlineData("1 Tong quan", "1", 0)]
    [InlineData("1.1 Mo hinh", "1.1", 1)]
    [InlineData("2.3.4 Chi tiet", "2.3.4", 2)]
    [InlineData("1.1. Co dau cham cuoi", "1.1", 1)]
    [InlineData("Ket luan", "", 0)]
    [InlineData("TONG QUAN", "", 0)]
    public void TachSo_VaSuyCap(string heading, string soMongDoi, int capMongDoi)
    {
        var (so, _) = DocumentOutline.SplitNumber(heading);
        Assert.Equal(soMongDoi, so);
        Assert.Equal(capMongDoi, DocumentOutline.DepthOf(so));
    }

    [Fact]
    public void DongCHI_CO_SO_KhongDuocCoiLaMucDanhSo()
    {
        // Số trang hay số hình lạc dòng khi rút chữ từ PDF. Coi nó là mục đánh số sẽ sinh ra
        // một nhánh RỖNG trong cây và làm lệch toàn bộ quan hệ cha-con phía sau.
        var (so, chu) = DocumentOutline.SplitNumber("2.1");
        Assert.Equal("", so);
        Assert.Equal("2.1", chu);
    }

    // ══ ③ DỰNG CÂY ════════════════════════════════════════════════════════════

    [Fact]
    public void DoanLienTiepCungTieuDe_GomThanhMOT_Muc()
    {
        var nodes = DocumentOutline.Build(TaiLieuMau(), Array.Empty<DocumentOutline.TopicResult>());

        Assert.Equal(4, nodes.Count);                 // 5 đoạn có nhãn → 4 mục (hai đoạn đầu gộp)
        Assert.Equal(2, nodes[0].ChunkCount);
        Assert.Equal(0, nodes[0].FirstChunkIndex);
    }

    [Fact]
    public void DoanKhongCoTieuDe_KhongVaoMucLuc()
    {
        var nodes = DocumentOutline.Build(TaiLieuMau(), Array.Empty<DocumentOutline.TopicResult>());
        Assert.DoesNotContain(nodes, n => n.Label.Contains("khong co tieu de"));
    }

    [Fact]
    public void Cap_SuyDungTuSoThuTu()
    {
        var nodes = DocumentOutline.Build(TaiLieuMau(), Array.Empty<DocumentOutline.TopicResult>());
        Assert.Equal(new[] { 0, 1, 1, 0 }, nodes.Select(n => n.Depth).ToArray());
    }

    [Fact]
    public void DoanKhongSapSan_VanCho_DUNG_THU_TU_TaiLieu()
    {
        // Thứ tự dòng EF trả về không được đặc tả; cây phải phụ thuộc ChunkIndex chứ không
        // phụ thuộc thứ tự danh sách đầu vào.
        var xaoTron = TaiLieuMau();
        xaoTron.Reverse();

        var nodes = DocumentOutline.Build(xaoTron, Array.Empty<DocumentOutline.TopicResult>());
        Assert.Equal(new[] { 0, 2, 3, 4 }, nodes.Select(n => n.FirstChunkIndex).ToArray());
    }

    [Fact]
    public void TieuDeTrungTenONHAINOI_KhongBiGopLai()
    {
        // "Bài tập" ở cuối mỗi chương là hai mục KHÁC NHAU. Gộp chúng sẽ cho một mục trải khắp
        // tài liệu và chỉ số đoạn đầu tiên trỏ sai chỗ.
        var chunks = new List<DocumentOutline.ChunkRef>
        {
            C(0, "[1 Chuong mot]\na"),
            C(1, "[Bai tap]\nb"),
            C(2, "[2 Chuong hai]\nc"),
            C(3, "[Bai tap]\nd"),
        };

        var nodes = DocumentOutline.Build(chunks, Array.Empty<DocumentOutline.TopicResult>());
        Assert.Equal(4, nodes.Count);
        Assert.Equal(2, nodes.Count(n => n.Label == "Bai tap"));
    }

    [Fact]
    public void TaiLieuRong_TraDanhSachRong()
    {
        Assert.Empty(DocumentOutline.Build(
            Array.Empty<DocumentOutline.ChunkRef>(), Array.Empty<DocumentOutline.TopicResult>()));
        Assert.Empty(DocumentOutline.Build(
            new List<DocumentOutline.ChunkRef> { C(0, "khong nhan") },
            Array.Empty<DocumentOutline.TopicResult>()));
    }

    // ══ ④ GẮN CÂU HỎI VÀ CỘNG DỒN ═════════════════════════════════════════════

    [Fact]
    public void CongDonLenCha_KhopBanMoPhong()
    {
        // Số liệu lấy nguyên từ sim_outline.py:
        //   1 Tong quan   → 14 câu / 7 đúng = 50%   (toàn bộ đến từ hai mục con)
        //   1.1 Mo hinh OSI → 10 / 6 = 60%
        //   1.2 Dinh tuyen  →  4 / 1 = 25%
        //   2 Giao thuc TCP →  5 / 5 = 100%
        var nodes = DocumentOutline.Build(TaiLieuMau(), new[]
        {
            T("Mo hinh OSI", 10, 6),
            T("Dinh tuyen", 4, 1),
            T("Giao thuc TCP", 5, 5),
        });

        Assert.Equal(14, nodes[0].TotalQuestions);
        Assert.Equal(7, nodes[0].CorrectCount);
        Assert.Equal(50.0, nodes[0].MasteryPercent!.Value, 6);

        Assert.Equal(60.0, nodes[1].MasteryPercent!.Value, 6);
        Assert.Equal(25.0, nodes[2].MasteryPercent!.Value, 6);
        Assert.Equal(100.0, nodes[3].MasteryPercent!.Value, 6);
    }

    [Fact]
    public void ChuDeKhopCA_CHA_LAN_CON_ChiDuocDemMOT_LAN()
    {
        // ⚠️ ĐÂY LÀ LỖI THẬT ĐÃ CÓ TRONG BẢN ĐẦU. Chủ đề "Dinh tuyen" khớp cả "1 Dinh tuyen"
        // lẫn "1.1 Dinh tuyen tinh" (Overlap chia cho số từ của CHỦ ĐỀ, mà tập từ mục con là
        // tập cha mở rộng). Bản đầu cộng thẳng số của con vào cha nên chương báo 20 câu / 12
        // đúng trong khi cả lịch sử chỉ có 10 câu — một con số KHÔNG THỂ CÓ THẬT.
        var chunks = new List<DocumentOutline.ChunkRef>
        {
            C(0, "[1 Dinh tuyen]\nnoi dung a"),
            C(1, "[1.1 Dinh tuyen tinh]\nnoi dung b"),
        };

        var nodes = DocumentOutline.Build(chunks, new[] { T("Dinh tuyen", 10, 6) });

        Assert.Equal(10, nodes[0].TotalQuestions);
        Assert.Equal(6, nodes[0].CorrectCount);
        Assert.Equal(10, nodes[1].TotalQuestions);
    }

    [Fact]
    public void TongCuaCha_KhongBaoGioVuotTongSoCauCoThat()
    {
        // Bất biến toàn cục, không phụ thuộc hình dạng cây: không mục nào được báo nhiều câu
        // hơn tổng số câu trong lịch sử làm bài. Nếu bất biến này vỡ thì người học nhìn thấy
        // ngay và mất tin vào toàn bộ màn hình.
        var topics = new[] { T("Dinh tuyen", 10, 6), T("Dinh tuyen tinh", 4, 1), T("Mang", 5, 5) };
        var tongThat = topics.Sum(t => t.Total);

        var chunks = new List<DocumentOutline.ChunkRef>
        {
            C(0, "[1 Dinh tuyen]\na"),
            C(1, "[1.1 Dinh tuyen tinh]\nb"),
            C(2, "[1.1.1 Dinh tuyen tinh nang cao]\nc"),
            C(3, "[2 Mang]\nd"),
        };

        foreach (var node in DocumentOutline.Build(chunks, topics))
            Assert.True(node.TotalQuestions <= tongThat,
                $"mục \"{node.Label}\" báo {node.TotalQuestions} câu, nhiều hơn {tongThat} câu có thật");
    }

    [Fact]
    public void ChamTranMucLuc_VanDemDU_SoDoanCuaMucCUOI()
    {
        // ⚠️ Bản đầu `break` ngay sau khi thêm mục thứ MaxNodes, nên mục cuối luôn báo "1 đoạn"
        // dù nó trải bao nhiêu đoạn đi nữa — một con số sai hiện thẳng trên giao diện mà test
        // đếm số mục không thể thấy.
        var chunks = new List<DocumentOutline.ChunkRef>();
        for (var i = 0; i < DocumentOutline.MaxNodes; i++)
            chunks.Add(C(i, $"[{i + 1} Muc so {i}]\nnoi dung"));

        // Năm đoạn nữa vẫn thuộc mục CUỐI (cùng tiêu đề, liên tiếp).
        var nhanCuoi = $"[{DocumentOutline.MaxNodes} Muc so {DocumentOutline.MaxNodes - 1}]";
        for (var k = 0; k < 5; k++)
            chunks.Add(C(DocumentOutline.MaxNodes + k, nhanCuoi + "\nnoi dung them"));

        var nodes = DocumentOutline.Build(chunks, Array.Empty<DocumentOutline.TopicResult>());

        Assert.Equal(DocumentOutline.MaxNodes, nodes.Count);
        Assert.Equal(6, nodes[^1].ChunkCount);   // 1 đoạn gốc + 5 đoạn gộp thêm
    }

    [Fact]
    public void ChuDeNull_KhongNem()
        => Assert.NotEmpty(DocumentOutline.Build(TaiLieuMau(), null!));

    [Fact]
    public void KhopChuDe_KhongPhanBietHOA_THUONG()
    {
        // ⚠️ Bản đầu tên là "...KhongPhanBietDauVaHoaThuong" nhưng CẢ HAI vế đều có dấu, nên
        // nó chỉ kiểm phần hoa/thường — một cái tên hứa nhiều hơn thứ nó chứng minh.
        var chunks = new List<DocumentOutline.ChunkRef> { C(0, "[2.1 Mô hình OSI bảy tầng]\nnoi dung") };
        var nodes = DocumentOutline.Build(chunks, new[] { T("mÔ HÌNH osi", 6, 3) });

        Assert.Equal(6, nodes[0].TotalQuestions);
        Assert.Equal(50.0, nodes[0].MasteryPercent!.Value, 6);
    }

    [Fact]
    public void ChuDeVIET_KHONG_DAU_KHONG_KhopMucCoDau_GioiHanCoY()
    {
        // Khoá lại một GIỚI HẠN, không phải một tính năng: VietnameseText.Tokenize CỐ Ý giữ
        // dấu (bỏ dấu sẽ làm "má" = "mà" = "ma"). Hệ quả là chủ đề viết không dấu không khớp
        // mục có dấu. Ghi thành test để nếu sau này ai đó đổi Tokenize sang bỏ dấu thì test
        // này đỏ và buộc phải cân nhắc hệ quả, thay vì hành vi đổi âm thầm.
        var chunks = new List<DocumentOutline.ChunkRef> { C(0, "[2.1 Mô hình OSI]\nnoi dung") };
        var nodes = DocumentOutline.Build(chunks, new[] { T("mo hinh osi", 6, 3) });

        Assert.Equal(0, nodes[0].TotalQuestions);
    }

    [Fact]
    public void MOT_TuChungKHONG_DuDeKhop()
    {
        // Ngưỡng quá bán tồn tại chính vì ca này: nếu một từ chung là đủ thì mọi chủ đề sẽ
        // khớp mọi mục và cây trở nên vô nghĩa mà nhìn vẫn có vẻ hoạt động.
        var chunks = new List<DocumentOutline.ChunkRef> { C(0, "[1 Giao thuc dinh tuyen dong]\nnoi dung") };
        var nodes = DocumentOutline.Build(chunks, new[] { T("Giao thuc HTTP tren web", 9, 9) });

        Assert.Equal(0, nodes[0].TotalQuestions);
        Assert.Null(nodes[0].MasteryPercent);
    }

    [Fact]
    public void SoTrongTieuDe_KhongDuocDungDeKHOP()
    {
        // ⚠️ Bản đầu của test này dùng chủ đề "Bai 2" và tiêu đề "[2 Tang mang]". Nó XANH kể
        // cả khi xoá hẳn luật bỏ token thuần chữ số — vì "2" đã bị luật ĐỘ DÀI (< 2 ký tự)
        // loại trước đó rồi. Tức là nó kiểm nhầm luật. Dùng số NHIỀU CHỮ SỐ thì luật độ dài
        // không còn che được nữa, và test mới thật sự khoá đúng thứ nó nói.
        var chunks = new List<DocumentOutline.ChunkRef> { C(0, "[2024 Tang mang]\nnoi dung") };
        var nodes = DocumentOutline.Build(chunks, new[] { T("Bai 2024", 9, 9) });

        Assert.Equal(0, nodes[0].TotalQuestions);
    }

    [Fact]
    public void DuLieuMONG_KhongCongBoMucThanhThao()
    {
        // Dưới MinQuestionsForMastery thì kết luận là nhiễu chứ không phải thông tin — cùng
        // ngưỡng với StudyPlanBuilder để hai màn hình không mâu thuẫn nhau.
        var chunks = new List<DocumentOutline.ChunkRef> { C(0, "[1 Dinh tuyen tinh]\nnoi dung") };

        var it = DocumentOutline.Build(chunks,
            new[] { T("Dinh tuyen tinh", DocumentOutline.MinQuestionsForMastery - 1, 0) });
        Assert.Null(it[0].MasteryPercent);
        Assert.Equal("Chưa có dữ liệu", it[0].MasteryLabel);

        var du = DocumentOutline.Build(chunks,
            new[] { T("Dinh tuyen tinh", DocumentOutline.MinQuestionsForMastery, 0) });
        Assert.NotNull(du[0].MasteryPercent);
    }

    [Theory]
    [InlineData(10, 10, "Đã vững")]
    [InlineData(10,  8, "Gần vững")]
    [InlineData(10,  5, "Chưa nhớ chắc")]
    [InlineData(10,  2, "Chưa có nền")]
    public void NhanThanhThao_KhopNguongCuaStudyPlanBuilder(int tong, int dung, string nhan)
    {
        var chunks = new List<DocumentOutline.ChunkRef> { C(0, "[1 Dinh tuyen tinh]\nnoi dung") };
        var nodes = DocumentOutline.Build(chunks, new[] { T("Dinh tuyen tinh", tong, dung) });
        Assert.Equal(nhan, nodes[0].MasteryLabel);
    }

    [Fact]
    public void SoMucBiCHAN_TranTren()
    {
        // Giáo trình 300 trang có thể có hàng trăm mục; đổ hết ra một trang thì vừa chậm vừa
        // không ai đọc.
        var chunks = Enumerable.Range(0, DocumentOutline.MaxNodes + 50)
            .Select(i => C(i, $"[{i + 1} Muc so {i}]\nnoi dung"))
            .ToList();

        var nodes = DocumentOutline.Build(chunks, Array.Empty<DocumentOutline.TopicResult>());
        Assert.Equal(DocumentOutline.MaxNodes, nodes.Count);
    }

    [Fact]
    public void DaySoHONG_VanChoCayHopLe()
    {
        // Tài liệu thật đánh số thiếu nhất quán: nhảy từ 1.1 sang 3.2 mà không có 3, trộn mục
        // đánh số với mục không đánh số. Luật "cấp nhỏ hơn gần nhất" phải chịu được mọi dãy.
        var chunks = new List<DocumentOutline.ChunkRef>
        {
            C(0, "[1.1 Bat dau ngay o cap hai]\na"),
            C(1, "[Khong danh so]\nb"),
            C(2, "[3.2.1 Nhay coc]\nc"),
        };

        var nodes = DocumentOutline.Build(chunks, new[] { T("Nhay coc", 8, 4) });

        Assert.Equal(3, nodes.Count);
        // "Khong danh so" ở cấp 0 nên nó là cha gần nhất của mục cấp 2 phía sau.
        Assert.Equal(8, nodes[1].TotalQuestions);
        // Mục cấp 1 đứng ĐẦU không có cha nào phía trước ⇒ không nhận số liệu của ai.
        Assert.Equal(0, nodes[0].TotalQuestions);
    }

    // ══ CỜ CẮT MỤC LỤC (🆕 2026-09-07, đợt 7) ═════════════════════════════════

    [Fact]
    public void BuildDetailed_TaiLieuNgan_KhongDanhDauLaBiCat()
    {
        var chunks = Enumerable.Range(0, 5)
            .Select(i => new DocumentOutline.ChunkRef(i, $"[Muc {i}]\nnoi dung"))
            .ToList();

        var outline = DocumentOutline.BuildDetailed(chunks, Array.Empty<DocumentOutline.TopicResult>());

        Assert.False(outline.Truncated);
        Assert.Equal(5, outline.Nodes.Count);
    }

    [Fact]
    public void BuildDetailed_DUNG_MaxNodes_VAN_KhongPhaiBiCat()
    {
        // Ca then chốt: số mục trả về BẰNG trần, nhưng vòng lặp chưa hề dừng sớm. Đây chính
        // là ca mà phép suy "nodes.Count >= MaxNodes" hiểu sai, và là lý do cờ phải do nơi
        // dựng nói ra.
        var chunks = Enumerable.Range(0, DocumentOutline.MaxNodes)
            .Select(i => new DocumentOutline.ChunkRef(i, $"[Muc {i}]\nnoi dung"))
            .ToList();

        var outline = DocumentOutline.BuildDetailed(chunks, Array.Empty<DocumentOutline.TopicResult>());

        Assert.Equal(DocumentOutline.MaxNodes, outline.Nodes.Count);
        Assert.False(outline.Truncated);
    }

    [Fact]
    public void BuildDetailed_VUOT_MaxNodes_ThiDanhDauLaBiCat()
    {
        var chunks = Enumerable.Range(0, DocumentOutline.MaxNodes + 30)
            .Select(i => new DocumentOutline.ChunkRef(i, $"[Muc {i}]\nnoi dung"))
            .ToList();

        var outline = DocumentOutline.BuildDetailed(chunks, Array.Empty<DocumentOutline.TopicResult>());

        Assert.Equal(DocumentOutline.MaxNodes, outline.Nodes.Count);
        Assert.True(outline.Truncated);
    }
}
