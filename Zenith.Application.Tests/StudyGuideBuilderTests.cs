using Xunit;
using Zenith.Application.Features.Documents;
using Zenith.Application.Features.Export;

namespace Zenith.Application.Tests;

/// <summary>
/// 🆕 (2026-09-07, đợt 7) Test cho đề cương ôn tập tự động.
///
/// Phần dễ sai nhất là GẮN GHI CHÚ VÀO MỤC: nó dựa vào khoảng chỉ số đoạn suy từ mục kế
/// tiếp, nên một sai lệch một đơn vị sẽ đẩy toàn bộ ghi chú sang mục bên cạnh — và người
/// đọc đề cương KHÔNG có cách nào nhận ra, vì bản in vẫn trông hoàn toàn hợp lý.
/// </summary>
public class StudyGuideBuilderTests
{
    private static readonly DateTime Now = new(2026, 9, 7, 14, 30, 0);

    private static DocumentOutline.OutlineNode Node(
        string label, int depth, int first, int total = 0, int correct = 0)
        => new(Number: "", Label: label, Depth: depth, FirstChunkIndex: first,
               ChunkCount: 1, TotalQuestions: total, CorrectCount: correct);

    private static StudyGuideBuilder.Note Note(int chunk, string chon, string? noi = null, string mau = "vang")
        => new(chunk, chon, noi, mau);

    /// <summary>Ba mục: đoạn 0-2, 3-5, 6-9 (tài liệu 10 đoạn).</summary>
    private static List<DocumentOutline.OutlineNode> BaMuc() => new()
    {
        Node("1 Chuong mot", 0, 0),
        Node("1.1 Muc con", 1, 3),
        Node("2 Chuong hai", 0, 6),
    };

    // ══ ① KHOẢNG CHỈ SỐ ĐOẠN ══════════════════════════════════════════════════

    [Fact]
    public void KhoangDoan_LayTuMucKE_TIEP_MucCuoiChayHetTaiLieu()
    {
        var nodes = BaMuc();
        Assert.Equal((0, 3),  StudyGuideBuilder.RangeOf(nodes, 0, 10, outlineTruncated: false));
        Assert.Equal((3, 6),  StudyGuideBuilder.RangeOf(nodes, 1, 10, outlineTruncated: false));
        Assert.Equal((6, 10), StudyGuideBuilder.RangeOf(nodes, 2, 10, outlineTruncated: false));
    }

    [Fact]
    public void KhoangDoan_LuonCoIT_NHAT_MotDoan()
    {
        // Bảo vệ trước dữ liệu hỏng: nếu totalChunks nhỏ hơn chỉ số đoạn của mục cuối (tài
        // liệu bị xử lý lại và ngắn đi, mà mục lục dựng từ dữ liệu cũ) thì khoảng sẽ ÂM, và
        // mọi phép so "nằm trong khoảng" trở nên vô nghĩa mà không ném gì cả.
        var nodes = new List<DocumentOutline.OutlineNode> { Node("Muc", 0, 8) };
        var (from, to) = StudyGuideBuilder.RangeOf(nodes, 0, totalChunks: 2, outlineTruncated: false);
        Assert.True(to > from);
    }

    // ══ ② GẮN GHI CHÚ ═════════════════════════════════════════════════════════

    [Fact]
    public void GhiChu_VaoDungMucTheoChiSoDoan()
    {
        var guide = StudyGuideBuilder.Build("Tai lieu", BaMuc(), new[]
        {
            Note(0, "ghi chu cua chuong mot"),
            Note(4, "ghi chu cua muc con"),
            Note(9, "ghi chu cua chuong hai"),
        }, totalChunks: 10, outlineTruncated: false, nowVn: Now);

        var md = guide.Markdown;
        // Mỗi trích dẫn phải nằm SAU tiêu đề mục của nó và TRƯỚC tiêu đề mục kế tiếp.
        Assert.True(md.IndexOf("1 Chuong mot", StringComparison.Ordinal)
                    < md.IndexOf("ghi chu cua chuong mot", StringComparison.Ordinal));
        Assert.True(md.IndexOf("ghi chu cua chuong mot", StringComparison.Ordinal)
                    < md.IndexOf("1.1 Muc con", StringComparison.Ordinal));
        Assert.True(md.IndexOf("ghi chu cua muc con", StringComparison.Ordinal)
                    < md.IndexOf("2 Chuong hai", StringComparison.Ordinal));
        Assert.Equal(3, guide.SectionsWithNotes);
    }

    [Fact]
    public void GhiChu_DungRANH_GIOI_KhongLechMotDonVi()
    {
        // Đoạn 3 là đoạn ĐẦU TIÊN của mục con — phải thuộc mục con, không phải chương một.
        // Đây chính là chỗ một dấu <= viết nhầm thành < sẽ đẩy sai toàn bộ.
        var guide = StudyGuideBuilder.Build("T", BaMuc(), new[]
        {
            Note(2, "cuoi chuong mot"),
            Note(3, "dau muc con"),
        }, totalChunks: 10, outlineTruncated: false, nowVn: Now);

        var md = guide.Markdown;
        var viTriMucCon = md.IndexOf("1.1 Muc con", StringComparison.Ordinal);
        Assert.True(md.IndexOf("cuoi chuong mot", StringComparison.Ordinal) < viTriMucCon);
        Assert.True(md.IndexOf("dau muc con", StringComparison.Ordinal) > viTriMucCon);
    }

    [Fact]
    public void GhiChu_TruocMucDauTien_KHONG_BiVutDi()
    {
        // Im lặng đánh rơi ghi chú của người dùng là điều tệ nhất một công cụ xuất dữ liệu
        // có thể làm — nên phần "chưa xếp được vào mục" phải tồn tại.
        var nodes = new List<DocumentOutline.OutlineNode> { Node("1 Chuong mot", 0, first: 5) };
        var guide = StudyGuideBuilder.Build("T", nodes, new[]
        {
            Note(0, "ghi chu o loi noi dau"),
        }, totalChunks: 10, outlineTruncated: false, nowVn: Now);

        Assert.Contains("chưa xếp được vào mục", guide.Markdown);
        Assert.Contains("ghi chu o loi noi dau", guide.Markdown);
        Assert.Equal(1, guide.NoteCount);
    }

    [Fact]
    public void GhiChu_XepTheoTHU_TU_DOC()
    {
        var guide = StudyGuideBuilder.Build("T", BaMuc(), new[]
        {
            Note(2, "ghi sau"),
            Note(0, "ghi truoc"),
        }, totalChunks: 10, outlineTruncated: false, nowVn: Now);

        Assert.True(guide.Markdown.IndexOf("ghi truoc", StringComparison.Ordinal)
                    < guide.Markdown.IndexOf("ghi sau", StringComparison.Ordinal));
    }

    // ══ ③ PHÁT HIỆN "YẾU MÀ KHÔNG CÓ GHI CHÚ" ═════════════════════════════════

    [Fact]
    public void MucYEU_MaKHONG_CoGhiChu_DuocNeuRieng()
    {
        // Đây là giá trị trung tâm của cả tính năng: một phần đã đọc lướt qua mà tưởng là
        // hiểu. Người học không tự phát hiện được, vì với họ phần đó "không có gì đáng ghi".
        var nodes = new List<DocumentOutline.OutlineNode>
        {
            Node("1 Phan yeu", 0, 0, total: 10, correct: 3),    // 30%
            Node("2 Phan vung", 0, 5, total: 10, correct: 10),  // 100%
        };

        var guide = StudyGuideBuilder.Build("T", nodes, Array.Empty<StudyGuideBuilder.Note>(),
            totalChunks: 10, outlineTruncated: false, nowVn: Now);

        Assert.Equal(1, guide.WeakSectionsWithoutNotes);
        Assert.Contains("Đang yếu mà chưa có ghi chú", guide.Markdown);

        var canhBao = guide.Markdown[..guide.Markdown.IndexOf("## Nội dung", StringComparison.Ordinal)];
        Assert.Contains("1 Phan yeu", canhBao);
        Assert.DoesNotContain("2 Phan vung", canhBao);
    }

    [Fact]
    public void MucYEU_MaCO_GhiChu_KHONG_BiNeu()
    {
        // Yếu nhưng đã ghi chú nghĩa là người học BIẾT phần này khó — không phải trường hợp
        // "đọc lướt mà tưởng hiểu", nên nêu lên chỉ làm loãng danh sách cảnh báo.
        var nodes = new List<DocumentOutline.OutlineNode> { Node("1 Phan yeu", 0, 0, 10, 3) };
        var guide = StudyGuideBuilder.Build("T", nodes, new[] { Note(0, "co ghi chu roi") },
            totalChunks: 10, outlineTruncated: false, nowVn: Now);

        Assert.Equal(0, guide.WeakSectionsWithoutNotes);
        Assert.DoesNotContain("Đang yếu mà chưa có ghi chú", guide.Markdown);
    }

    [Fact]
    public void MucCHUA_CO_DU_LIEU_KhongBiCoiLaYeu()
    {
        // MasteryPercent null nghĩa là CHƯA BIẾT, không phải "0%". Coi nó là yếu sẽ khiến
        // mọi tài liệu chưa làm quiz nào hiện ra một danh sách cảnh báo dài dằng dặc — và
        // danh sách nào cũng cảnh báo thì không còn ai đọc cảnh báo nữa.
        var nodes = new List<DocumentOutline.OutlineNode> { Node("1 Chua do", 0, 0) };
        var guide = StudyGuideBuilder.Build("T", nodes, Array.Empty<StudyGuideBuilder.Note>(),
            totalChunks: 10, outlineTruncated: false, nowVn: Now);

        Assert.Equal(0, guide.WeakSectionsWithoutNotes);
    }

    [Theory]
    [InlineData(10, 6, false)]   // 60% — dưới ngưỡng 70 ⇒ yếu
    [InlineData(10, 7, true)]    // 70% — ĐÚNG ngưỡng ⇒ KHÔNG yếu
    [InlineData(10, 9, true)]
    public void NguongYeu_DungBangConfidentThresholdCuaStudyPlanBuilder(int tong, int dung, bool vung)
    {
        var nodes = new List<DocumentOutline.OutlineNode> { Node("Muc", 0, 0, tong, dung) };
        var guide = StudyGuideBuilder.Build("T", nodes, Array.Empty<StudyGuideBuilder.Note>(),
            totalChunks: 5, outlineTruncated: false, nowVn: Now);

        Assert.Equal(vung ? 0 : 1, guide.WeakSectionsWithoutNotes);
    }

    // ══ ④ ĐỊNH DẠNG MARKDOWN ══════════════════════════════════════════════════

    [Fact]
    public void TieuDeMuc_KhongBaoGioBiCatDoiBoiXUONG_DONG()
    {
        // Một dấu xuống dòng lọt vào giữa tiêu đề Markdown sẽ cắt tiêu đề làm đôi và phần sau
        // thành đoạn văn thường — bố cục vỡ mà không có gì báo. Tiêu đề mục đến từ văn bản
        // rút ra khỏi PDF, nơi xuống dòng là chuyện thường.
        var nodes = new List<DocumentOutline.OutlineNode> { Node("Tieu de\nbi xuong dong", 0, 0) };
        var guide = StudyGuideBuilder.Build("T", nodes, new[] { Note(0, "x") },
            totalChunks: 3, outlineTruncated: false, nowVn: Now);

        Assert.Contains("Tieu de bi xuong dong", guide.Markdown);
        Assert.DoesNotContain("Tieu de\nbi xuong dong", guide.Markdown);
    }

    [Fact]
    public void TrichDanNhieuDong_MoiDongDeuCoDauLonHon()
    {
        // Markdown chỉ nối dòng vào khối trích dẫn khi dòng đó cũng bắt đầu bằng ">". Thiếu
        // dấu ở dòng thứ hai thì phần sau rơi hẳn ra ngoài khối và trông như văn bản lạc.
        var nodes = new List<DocumentOutline.OutlineNode> { Node("Muc", 0, 0) };
        var guide = StudyGuideBuilder.Build("T", nodes, new[] { Note(0, "dong mot\ndong hai") },
            totalChunks: 3, outlineTruncated: false, nowVn: Now);

        Assert.Contains("> dong mot\n> dong hai", guide.Markdown);
    }

    [Fact]
    public void TrichDanQuaDai_BiCatOR_RANH_GIOI_TU()
    {
        var dai = string.Join(" ", Enumerable.Repeat("tu", 400));
        var nodes = new List<DocumentOutline.OutlineNode> { Node("Muc", 0, 0) };
        var guide = StudyGuideBuilder.Build("T", nodes, new[] { Note(0, dai) },
            totalChunks: 3, outlineTruncated: false, nowVn: Now);

        Assert.Contains("…", guide.Markdown);
        // Cắt xong không được để lại một từ dở dang ("t" thay vì "tu").
        Assert.DoesNotContain(" t…", guide.Markdown);
    }

    [Fact]
    public void CapMucQuySangCapTIEU_DE_MarkdownVaCoTRAN()
    {
        // Cấp 0 → "###" (dưới hai cấp tiêu đề của chính đề cương). Cấp sâu hơn 3 phải dừng ở
        // "######" — Markdown không có tiêu đề cấp 7, và "#######" render ra chữ thường kèm
        // một đống dấu thăng.
        var nodes = new List<DocumentOutline.OutlineNode>
        {
            Node("Cap 0", 0, 0),
            Node("Cap 4", 4, 1),
        };
        var guide = StudyGuideBuilder.Build("T", nodes,
            new[] { Note(0, "a"), Note(1, "b") }, totalChunks: 3, outlineTruncated: false, nowVn: Now);

        Assert.Contains("### Cap 0", guide.Markdown);
        Assert.Contains("###### Cap 4", guide.Markdown);
        Assert.DoesNotContain("####### ", guide.Markdown);
    }

    [Fact]
    public void MucKHONG_GhiChu_VaKHONG_SoLieu_ThiBoHAN()
    {
        // In ra chỉ làm đề cương dài thêm mà không mang một thông tin nào.
        var nodes = new List<DocumentOutline.OutlineNode>
        {
            Node("Muc co ghi chu", 0, 0),
            Node("Muc trong hoan toan", 0, 5),
        };
        var guide = StudyGuideBuilder.Build("T", nodes, new[] { Note(0, "x") },
            totalChunks: 10, outlineTruncated: false, nowVn: Now);

        Assert.Contains("Muc co ghi chu", guide.Markdown);
        Assert.DoesNotContain("Muc trong hoan toan", guide.Markdown);
    }

    [Fact]
    public void MucCO_SoLieu_NhungKHONG_GhiChu_VanDuocIn()
    {
        // Con số CHÍNH LÀ thông tin, kể cả khi không có ghi chú nào.
        var nodes = new List<DocumentOutline.OutlineNode> { Node("Muc da do", 0, 0, 10, 8) };
        var guide = StudyGuideBuilder.Build("T", nodes, Array.Empty<StudyGuideBuilder.Note>(),
            totalChunks: 3, outlineTruncated: false, nowVn: Now);

        Assert.Contains("Muc da do", guide.Markdown);
        Assert.Contains("80%", guide.Markdown);
        Assert.Contains("Chưa có ghi chú nào ở mục này", guide.Markdown);
    }

    [Fact]
    public void KHONG_CO_GHI_CHU_NAO_ThiChiDanCachTao()
    {
        var guide = StudyGuideBuilder.Build("T", BaMuc(), Array.Empty<StudyGuideBuilder.Note>(),
            totalChunks: 10, outlineTruncated: false, nowVn: Now);

        Assert.Equal(0, guide.NoteCount);
        Assert.Contains("bôi đen đoạn", guide.Markdown);
    }

    [Fact]
    public void NhanMauDungChungLuatVoiNoteRules()
    {
        // Hai nơi cùng gọi tên một màu mà lệch nhau thì bản in và màn hình nói khác nhau.
        var nodes = new List<DocumentOutline.OutlineNode> { Node("Muc", 0, 0) };
        var guide = StudyGuideBuilder.Build("T", nodes,
            new[] { Note(0, "chon", "loi ghi", "xanh") }, totalChunks: 3, outlineTruncated: false, nowVn: Now);

        Assert.Contains("**" + NoteRules.ColorLabel("xanh") + ":** loi ghi", guide.Markdown);
    }

    // ══ ⑤ CÁC LỖI TÌM RA KHI RÀ SOÁT ═════════════════════════════════════════

    [Fact]
    public void MucCHA_CoGhiChuOMUC_CON_KHONG_BiBaoLaTrong()
    {
        // ⚠️ LỖI THẬT CỦA BẢN ĐẦU, và nó nổ ra trên ĐÚNG loại tài liệu tính năng này nhắm
        // tới. Ghi chú gắn vào mục SÂU NHẤT, nên khoảng riêng của một chương chỉ gồm mấy
        // đoạn mở đầu. Xét riêng khoảng đó thì một chương được ghi chú dày đặc khắp các mục
        // con vẫn bị kết luận "chưa đánh dấu gì khi đọc" — một lời buộc tội sai mà người
        // dùng không có cách nào biết là sai.
        var nodes = new List<DocumentOutline.OutlineNode>
        {
            Node("1 Chuong", 0, 0, total: 10, correct: 3),      // 30% ⇒ yếu
            Node("1.1 Muc con", 1, 1, total: 10, correct: 3),   // cũng yếu
        };

        var guide = StudyGuideBuilder.Build("T", nodes,
            new[] { Note(2, "ghi chu nam trong muc con") }, totalChunks: 5, outlineTruncated: false, nowVn: Now);

        // Cả chương lẫn mục con đều KHÔNG được nêu: cây con có ghi chú.
        Assert.Equal(0, guide.WeakSectionsWithoutNotes);
        Assert.DoesNotContain("Đang yếu mà chưa có ghi chú", guide.Markdown);
    }

    [Fact]
    public void MucCHA_MaCA_CAY_CON_DEU_TRONG_ThiVanBiNeu()
    {
        // Mặt còn lại của luật: cây con thật sự rỗng thì vẫn phải cảnh báo, nếu không thì bản
        // sửa ở trên đã vô hiệu hoá luôn cả tính năng.
        var nodes = new List<DocumentOutline.OutlineNode>
        {
            Node("1 Chuong", 0, 0, total: 10, correct: 3),
            Node("1.1 Muc con", 1, 1, total: 10, correct: 3),
        };

        var guide = StudyGuideBuilder.Build("T", nodes, Array.Empty<StudyGuideBuilder.Note>(),
            totalChunks: 5, outlineTruncated: false, nowVn: Now);

        Assert.Equal(2, guide.WeakSectionsWithoutNotes);
    }

    [Fact]
    public void KhongCoMucLucNaoThiLoiGiaiThichPhaiNoiDUNG_LY_DO()
    {
        // Trang Lộ trình quảng cáo hẳn nút "Xuất ghi chú" cho tài liệu không dựng được mục
        // lục. Khi đó 100% ghi chú rơi vào nhóm "chưa xếp mục", nên câu giải thích cố định
        // "nằm trước tiêu đề đầu tiên" sai với 100% trường hợp.
        var guide = StudyGuideBuilder.Build("T",
            Array.Empty<DocumentOutline.OutlineNode>(),
            new[] { Note(0, "ghi chu duy nhat") }, totalChunks: 5, outlineTruncated: false, nowVn: Now);

        Assert.Contains("chưa dựng được mục lục", guide.Markdown);
        Assert.DoesNotContain("trước tiêu đề đầu tiên", guide.Markdown);
        Assert.Contains("ghi chu duy nhat", guide.Markdown);
    }

    [Theory]
    [InlineData("# Khong phai tieu de")]
    [InlineData("- Khong phai gach dau dong")]
    [InlineData("> Khong phai trich dan long")]
    [InlineData("1. Khong phai danh sach")]
    [InlineData("| Khong phai bang |")]
    public void KyTuMO_KHOI_DauDongPhaiDuocTHOAT(string vanBan)
    {
        // Phần bôi đen là văn bản rút từ PDF: dòng bắt đầu bằng "#", "-", "1." là chuyện
        // hoàn toàn bình thường. Không thoát thì bố cục đề cương vỡ mà không có gì báo.
        var nodes = new List<DocumentOutline.OutlineNode> { Node("Muc", 0, 0) };
        var guide = StudyGuideBuilder.Build("T", nodes, new[] { Note(0, vanBan) },
            totalChunks: 3, outlineTruncated: false, nowVn: Now);

        Assert.Contains("\\", guide.Markdown);
        Assert.DoesNotContain("> " + vanBan, guide.Markdown);
    }

    [Fact]
    public void LoiGhiThem_BatDauBangThang_KHONG_ThanhTieuDe()
    {
        var nodes = new List<DocumentOutline.OutlineNode> { Node("Muc", 0, 0) };
        var guide = StudyGuideBuilder.Build("T", nodes,
            new[] { Note(0, "chon", "# cai nay khong phai tieu de") }, totalChunks: 3, outlineTruncated: false, nowVn: Now);

        // Nằm sau "**Nhãn:** " nên dấu thăng không còn ở đầu dòng, không mở được khối nào.
        Assert.DoesNotContain("\n# cai nay", guide.Markdown);
    }

    [Fact]
    public void LoiGhiThem_QuaDai_CungBiCat()
    {
        // NoteRules cho phép tới 2000 ký tự — gấp tám lần giới hạn của phần trích dẫn, trong
        // khi lý do đặt giới hạn ("bản rút gọn") giống hệt nhau.
        var dai = new string('x', 3000);
        var nodes = new List<DocumentOutline.OutlineNode> { Node("Muc", 0, 0) };
        var guide = StudyGuideBuilder.Build("T", nodes, new[] { Note(0, "chon", dai) },
            totalChunks: 3, outlineTruncated: false, nowVn: Now);

        Assert.DoesNotContain(dai, guide.Markdown);
        Assert.Contains("…", guide.Markdown);
    }

    [Fact]
    public void MucLucBI_CAT_ThiMucCuoiKHONG_NuotHetGhiChuPhiaSau()
    {
        // DocumentOutline dừng ở MaxNodes mục. Cho mục cuối chạy tới hết tài liệu sẽ gom mọi
        // ghi chú của phần bị cắt vào dưới tiêu đề của nó — bản in trông hợp lý và không có
        // gì báo là sai chỗ.
        //
        // 🔧 (2026-09-07, vòng rà đợt 7) Bản trước truyền vào ĐÚNG MaxNodes mục rồi mong đợi
        // hành vi "bị cắt", vì khi ấy StudyGuideBuilder tự suy cờ từ nodes.Count. Nó khẳng
        // định luôn cả câu giải thích "không còn tồn tại sau khi tài liệu được xử lý lại" —
        // tức là test ĐÓNG ĐINH một câu chữ sai vào chỗ đúng ra phải nói về việc cắt mục lục.
        // Nay cờ do người gọi truyền vào nên hai ca tách hẳn ra, và mỗi ca có test riêng.
        var nodes = Enumerable.Range(0, DocumentOutline.MaxNodes)
            .Select(i => Node($"Muc {i}", 0, i))
            .ToList();

        var guide = StudyGuideBuilder.Build("T", nodes,
            new[] { Note(DocumentOutline.MaxNodes + 50, "ghi chu o phan bi cat") },
            totalChunks: 500, outlineTruncated: true, nowVn: Now);

        Assert.Contains("chưa xếp được vào mục", guide.Markdown);
        Assert.Contains($"nhiều hơn {DocumentOutline.MaxNodes} mục", guide.Markdown);
        Assert.DoesNotContain("không còn tồn tại sau khi tài liệu được xử lý lại", guide.Markdown);
    }

    [Fact]
    public void MucLucDU_DUNG_MaxNodes_MucCuoiVAN_ChayHetTaiLieu()
    {
        // Ca đối xứng, và là lý do DocumentOutline.BuildDetailed phải nói ra cờ cắt: một tài
        // liệu có ĐÚNG MaxNodes mục cho ra danh sách y hệt một tài liệu bị cắt. Suy cờ từ
        // nodes.Count sẽ đẩy ghi chú cuối tài liệu này ra nhóm "chưa xếp được vào mục" kèm
        // lời giải thích sai, dù mục lục hoàn toàn đầy đủ.
        var nodes = Enumerable.Range(0, DocumentOutline.MaxNodes)
            .Select(i => Node($"Muc {i}", 0, i))
            .ToList();

        var guide = StudyGuideBuilder.Build("T", nodes,
            new[] { Note(DocumentOutline.MaxNodes + 50, "ghi chu o cuoi tai lieu") },
            totalChunks: 500, outlineTruncated: false, nowVn: Now);

        Assert.DoesNotContain("chưa xếp được vào mục", guide.Markdown);
        Assert.Contains("ghi chu o cuoi tai lieu", guide.Markdown);
    }

    [Fact]
    public void DauVaoNull_KhongNem()
    {
        var guide = StudyGuideBuilder.Build("T", null!, null!, 0, false, Now);
        Assert.Equal(0, guide.NoteCount);
        Assert.Contains("Đề cương ôn tập", guide.Markdown);
    }

    [Fact]
    public void TenTep_KhongCoKyTuLa_VaCoDuoiMd()
    {
        var ten = StudyGuideBuilder.SuggestFileName("Mạng máy tính / chương 2", Now);

        Assert.EndsWith(".md", ten);
        Assert.DoesNotContain("/", ten);
        Assert.All(ten, c => Assert.True(c < 128, $"ký tự ngoài ASCII trong tên tệp: {c}"));
    }

    [Fact]
    public void GhiChuThutLeSau_KhongMoKhoiMaMarkdown()
    {
        // Dòng thụt vào từ 4 dấu cách là khối mã trong Markdown — bên trong đó mọi ký tự
        // thoát ở trên đều mất tác dụng.
        var nodes = BaMuc();
        var guide = StudyGuideBuilder.Build("T", nodes,
            new[] { Note(0, "dong dau\n        dong thut sau") },
            totalChunks: 10, outlineTruncated: false, nowVn: Now);

        Assert.DoesNotContain("\n>     ", guide.Markdown);
        Assert.Contains("dong thut sau", guide.Markdown);
    }

    [Fact]
    public void GhiChuThutLeBangTAB_KhongMoKhoiMaMarkdown()
    {
        // Markdown quy MỘT dấu TAB về 4 dấu cách, nên nó mở khối mã dù chỉ dài một ký tự —
        // phép đếm độ dài chuỗi thụt lề không bắt được ca này.
        var guide = StudyGuideBuilder.Build("T", BaMuc(),
            new[] { Note(0, "dong dau\n\tdong thut bang tab") },
            totalChunks: 10, outlineTruncated: false, nowVn: Now);

        Assert.DoesNotContain("\t", guide.Markdown);
        Assert.Contains("dong thut bang tab", guide.Markdown);
    }
}
