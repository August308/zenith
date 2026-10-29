using Xunit;
using Zenith.Application.Common.DTOs.Quiz;
using Zenith.Application.Features.Quizzes;
using Zenith.Application.Features.Documents;
using Zenith.Application.Features.Documents.Queries;
using Zenith.Domain.Enums;

namespace Zenith.Application.Tests;

/// <summary>
/// 🆕 (2026-09-02, đợt 4) Test cho luật chấm đáp án dùng chung, bộ kiểm câu điền khuyết, và
/// việc biến câu sai thành flashcard.
///
/// ⚠️ Mọi kỳ vọng về chuẩn hoá tiếng Việt đã được đối chiếu bằng bản mô phỏng Python trước
/// khi viết — phần bỏ dấu có những chỗ dễ nhầm (chữ "đ" không phải là "d" cộng dấu).
/// </summary>
public class AnswerMatcherTests
{
    // ── Trắc nghiệm / Đúng-Sai: KHÔNG khoan dung ───────────────────────────

    [Fact]
    public void TracNghiem_SoSanhTuyetDoi()
    {
        Assert.True(AnswerMatcher.IsCorrect(QuestionType.MultipleChoice, "A. TCP", "A. TCP"));
        Assert.True(AnswerMatcher.IsCorrect(QuestionType.MultipleChoice, "  A. TCP  ", "A. TCP"));
    }

    [Fact]
    public void TracNghiem_KHONGKhoanDungHoaThuong()
    {
        // Người học CHỌN từ danh sách có sẵn nên chuỗi luôn khớp tuyệt đối. Nới lỏng ở đây chỉ
        // tạo rủi ro hai phương án khác nhau bị coi là một.
        Assert.False(AnswerMatcher.IsCorrect(QuestionType.MultipleChoice, "a. tcp", "A. TCP"));
    }

    [Fact]
    public void DungSai_SoSanhTuyetDoi()
    {
        Assert.True(AnswerMatcher.IsCorrect(QuestionType.TrueFalse, "Dung", "Dung"));
        Assert.False(AnswerMatcher.IsCorrect(QuestionType.TrueFalse, "Sai", "Dung"));
    }

    // ── Điền khuyết: khoan dung có chủ ý ───────────────────────────────────

    [Theory]
    [InlineData("Giao thức TCP")]
    [InlineData("giao thức tcp")]
    [InlineData("GIAO THỨC TCP")]
    [InlineData("  Giao  thức   TCP  ")]
    [InlineData("giao thuc tcp")]          // gõ không dấu
    [InlineData("Giao thức TCP.")]         // có dấu chấm cuối
    public void DienKhuyet_ChapNhanMoiBienTheGoPhim(string daGo)
    {
        Assert.True(AnswerMatcher.IsCorrect(QuestionType.FillInBlank, daGo, "Giao thức TCP"),
            $"Đáng lẽ phải chấp nhận: {daGo}");
    }

    [Fact]
    public void DienKhuyet_VanBatDuocDapAnSAI()
    {
        // Khoan dung KHÔNG có nghĩa là dễ dãi — đáp án khác nội dung thì vẫn sai.
        Assert.False(AnswerMatcher.IsCorrect(QuestionType.FillInBlank, "UDP", "TCP"));
        Assert.False(AnswerMatcher.IsCorrect(QuestionType.FillInBlank, "giao thức UDP", "Giao thức TCP"));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData(null)]
    public void DienKhuyet_BoTrongLaSAI(string? daGo)
    {
        Assert.False(AnswerMatcher.IsCorrect(QuestionType.FillInBlank, daGo, "TCP"));
    }

    [Fact]
    public void DienKhuyet_ChapNhanNhieuCachViet()
    {
        const string dapAn = "giao thức TCP|TCP|Transmission Control Protocol";

        Assert.True(AnswerMatcher.IsCorrect(QuestionType.FillInBlank, "TCP", dapAn));
        Assert.True(AnswerMatcher.IsCorrect(QuestionType.FillInBlank, "giao thuc tcp", dapAn));
        Assert.True(AnswerMatcher.IsCorrect(QuestionType.FillInBlank, "transmission control protocol", dapAn));
        Assert.False(AnswerMatcher.IsCorrect(QuestionType.FillInBlank, "UDP", dapAn));
    }

    // ── Chuẩn hoá ──────────────────────────────────────────────────────────

    [Theory]
    [InlineData("Giao thức TCP",       "giao thuc tcp")]
    [InlineData("  Giao  thức   TCP ", "giao thuc tcp")]
    [InlineData("TCP.",                "tcp")]
    [InlineData("(TCP)",               "tcp")]
    [InlineData("Mô hình OSI",         "mo hinh osi")]
    [InlineData("RFC 793",             "rfc 793")]
    public void Normalize_DungNhuMongDoi(string vao, string mong)
    {
        Assert.Equal(mong, AnswerMatcher.Normalize(vao));
    }

    [Theory]
    [InlineData("Đúng",         "dung")]
    [InlineData("đường truyền", "duong truyen")]
    [InlineData("ĐỘ BỀN",       "do ben")]
    public void Normalize_ChuDPhaiThayBangTay(string vao, string mong)
    {
        // ⭐ "đ" KHÔNG phải là "d" cộng dấu mà là một chữ cái riêng trong Unicode, nên phép
        // tách dấu tổ hợp hoàn toàn không đụng tới nó. Bỏ sót chỗ này thì "đúng" và "dung"
        // vẫn bị coi là khác nhau — đúng cái mà cả hàm này sinh ra để tránh.
        Assert.Equal(mong, AnswerMatcher.Normalize(vao));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("!!!")]
    public void Normalize_DauVaoRongHoacToanDauCau_TraChuoiRong(string? vao)
    {
        Assert.Equal(string.Empty, AnswerMatcher.Normalize(vao));
    }

    // ── Hiển thị đáp án ────────────────────────────────────────────────────

    [Fact]
    public void DisplayAnswer_GomNhieuCachVietThanhMotCauDocDuoc()
    {
        var hien = AnswerMatcher.DisplayAnswer(QuestionType.FillInBlank, "TCP|giao thức TCP");

        Assert.StartsWith("TCP", hien);
        Assert.Contains("giao thức TCP", hien);
        Assert.DoesNotContain("|", hien);   // dấu gạch dứng lộ ra trông như lỗi dữ liệu
    }

    [Fact]
    public void DisplayAnswer_TracNghiemGiuNguyen()
    {
        Assert.Equal("A. TCP", AnswerMatcher.DisplayAnswer(QuestionType.MultipleChoice, "A. TCP"));
    }

    // ── Quy đổi chuỗi loại câu hỏi ─────────────────────────────────────────

    [Theory]
    [InlineData("multiple_choice", QuestionType.MultipleChoice)]
    [InlineData("true_false",      QuestionType.TrueFalse)]
    [InlineData("fill_blank",      QuestionType.FillInBlank)]
    [InlineData("FILL_BLANK",      QuestionType.FillInBlank)]
    [InlineData("khong biet",      QuestionType.MultipleChoice)]
    [InlineData(null,              QuestionType.MultipleChoice)]
    public void ParseType_DungChoMoiGiaTri(string? raw, QuestionType mong)
    {
        Assert.Equal(mong, AnswerMatcher.ParseType(raw));
    }

    // ── Kiểm định câu điền khuyết ──────────────────────────────────────────

    [Fact]
    public void KiemDinh_CauDienKhuyetHopLe_ThiDuocGiu()
    {
        var v = QuestionQualityValidator.ValidateFillInBlank(
            "Tầng vận chuyển dùng ___ để đảm bảo truyền tin cậy.", "TCP");

        Assert.True(v.IsValid, QuestionQualityValidator.Describe(v.Reason));
    }

    [Fact]
    public void KiemDinh_ThieuChoTrong_ThiBiLoai()
    {
        var v = QuestionQualityValidator.ValidateFillInBlank("Tầng vận chuyển dùng TCP.", "TCP");

        Assert.False(v.IsValid);
        Assert.Equal(QuestionQualityValidator.RejectReason.MissingBlankMarker, v.Reason);
    }

    [Fact]
    public void KiemDinh_DapAnLoNgayTrongDe_ThiBiLoai()
    {
        // ⭐ Lỗi nguy hiểm nhất của dạng điền khuyết, vì nó KHÔNG lộ ra ở đâu cả: bài chấm vẫn
        // đúng, điểm vẫn cao, và cả người học lẫn WeaknessEngine đều tin rằng chủ đề đã nắm
        // vững — trong khi câu hỏi chỉ đo được khả năng chép lại từ trong đề.
        var v = QuestionQualityValidator.ValidateFillInBlank(
            "Giao thức TCP là giao thức ___ kết nối.", "TCP");

        Assert.False(v.IsValid);
        Assert.Equal(QuestionQualityValidator.RejectReason.AnswerRevealedInQuestion, v.Reason);
    }

    [Fact]
    public void KiemDinh_LoDapAnBatDuocKeCaKhiKhacDauVaHoaThuong()
    {
        var v = QuestionQualityValidator.ValidateFillInBlank(
            "GIAO THỨC là tập quy tắc ___ giữa hai máy.", "giao thuc");

        Assert.False(v.IsValid);
        Assert.Equal(QuestionQualityValidator.RejectReason.AnswerRevealedInQuestion, v.Reason);
    }

    [Fact]
    public void KiemDinh_DapAnDaiCaCau_ThiBiLoai()
    {
        var v = QuestionQualityValidator.ValidateFillInBlank(
            "Định nghĩa của giao thức là ___.", new string('a', 100));

        Assert.False(v.IsValid);
        Assert.Equal(QuestionQualityValidator.RejectReason.CorrectAnswerTooLong, v.Reason);
    }

    [Fact]
    public void KiemDinh_CauDienKhuyetKHONGBiLoaiVIThieuLuaChon()
    {
        // ⭐ Nếu không rẽ nhánh theo loại câu hỏi thì bộ luật trắc nghiệm sẽ loại SẠCH mọi câu
        // điền khuyết vì "không đủ số phương án" (options của chúng cố tình rỗng), và người
        // dùng nhận thông báo "AI sinh câu hỏi không hợp lệ" mãi mãi.
        var q = new Zenith.Domain.Entities.Question
        {
            Type          = QuestionType.FillInBlank,
            Content       = "Tầng vận chuyển dùng ___ để truyền tin cậy.",
            OptionsJson   = "[]",
            CorrectAnswer = "TCP"
        };

        Assert.True(QuestionQualityValidator.Validate(q).IsValid);
    }

    // ── Câu sai → flashcard ────────────────────────────────────────────────

    private static QuestionResultDto Cau(
        string content, string correct, bool isCorrect,
        QuestionType type = QuestionType.MultipleChoice, string? explanation = null)
        => new()
        {
            QuestionId = Guid.NewGuid(),
            Content = content,
            CorrectAnswer = correct,
            Explanation = explanation,
            Topic = "Mạng",
            IsCorrect = isCorrect,
            Type = type
        };

    [Fact]
    public void CauSaiThanhThe_ChiLayCauSAI()
    {
        var cards = MistakeFlashcards.SelectMistakes(new[]
        {
            Cau("Câu đúng?", "A. Đúng", isCorrect: true),
            Cau("Câu sai?",  "B. Sai",  isCorrect: false)
        });

        Assert.Single(cards);
        Assert.Equal("Câu sai?", cards[0].Front);
    }

    [Fact]
    public void MatSauThe_BoNhanLuaChonVaKemGiaiThich()
    {
        var back = MistakeFlashcards.BuildBack(
            QuestionType.MultipleChoice, "B. Cửa sổ trượt", "Cửa sổ trượt điều tiết tốc độ gửi.");

        Assert.StartsWith("Cửa sổ trượt", back);            // nhãn "B. " đã bị bỏ
        Assert.Contains("điều tiết tốc độ gửi", back);       // giải thích được giữ
    }

    [Fact]
    public void MatSauThe_KhongCoGiaiThichThiChiCoDapAn()
    {
        Assert.Equal("Cửa sổ trượt",
            MistakeFlashcards.BuildBack(QuestionType.MultipleChoice, "B. Cửa sổ trượt", null));
    }

    [Fact]
    public void MatTruocThe_CauDienKhuyetDoiChoTrongThanhDauChamLung()
    {
        var front = MistakeFlashcards.BuildFront(
            QuestionType.FillInBlank, "Tầng vận chuyển dùng ___ để truyền tin cậy.");

        Assert.DoesNotContain("___", front);
        Assert.Contains(MistakeFlashcards.BlankDisplay, front);
    }

    [Fact]
    public void CauSaiThanhThe_BoTrungTrongCungMotLuot()
    {
        var cards = MistakeFlashcards.SelectMistakes(new[]
        {
            Cau("Cùng một câu?", "A", isCorrect: false),
            Cau("Cùng một câu?", "A", isCorrect: false)
        });

        Assert.Single(cards);
    }

    [Fact]
    public void CauSaiThanhThe_BoCauThieuDapAn()
    {
        var cards = MistakeFlashcards.SelectMistakes(new[]
        {
            Cau("Dữ liệu hỏng?", "", isCorrect: false)
        });

        Assert.Empty(cards);
    }

    [Fact]
    public void CauSaiThanhThe_CoTranSoThe()
    {
        var nhieu = Enumerable.Range(0, MistakeFlashcards.MaxCardsPerAttempt + 15)
            .Select(i => Cau($"Câu số {i}?", "Đáp án", isCorrect: false));

        Assert.Equal(MistakeFlashcards.MaxCardsPerAttempt,
            MistakeFlashcards.SelectMistakes(nhieu).Count);
    }

    [Fact]
    public void CauSaiThanhThe_LamDungHet_ThiKhongTaoThe()
    {
        var cards = MistakeFlashcards.SelectMistakes(new[]
        {
            Cau("A?", "x", isCorrect: true),
            Cau("B?", "y", isCorrect: true)
        });

        Assert.Empty(cards);
    }
}

/// <summary>
/// 🆕 (2026-09-02, đợt 4) Test phân trang của trình đọc tài liệu.
///
/// Phép tính này nhỏ nhưng đúng là loại hay sai lệch một đơn vị (off-by-one) mà đọc mã bằng
/// mắt rất khó bắt — và sai thì hậu quả là đoạn cuối cùng của tài liệu không bao giờ hiện ra,
/// hoặc trang cuối trống trơn.
/// </summary>
public class ReaderPaginationTests
{
    [Theory]
    [InlineData(0,  5, 1)]    // tài liệu rỗng vẫn phải có một trang để hiển thị thông báo
    [InlineData(1,  5, 1)]
    [InlineData(5,  5, 1)]    // vừa đúng một trang, KHÔNG được thành hai
    [InlineData(6,  5, 2)]
    [InlineData(10, 5, 2)]
    [InlineData(11, 5, 3)]
    [InlineData(97, 5, 20)]
    public void TotalPages_LamTronLEN(int soDoan, int moiTrang, int mongDoi)
    {
        Assert.Equal(mongDoi, ReaderPagination.TotalPages(soDoan, moiTrang));
    }

    [Fact]
    public void TotalPages_ChiaChoKhongKhongDuocLamSap()
    {
        Assert.Equal(1, ReaderPagination.TotalPages(10, 0));
        Assert.Equal(1, ReaderPagination.TotalPages(-5, 5));
    }

    [Theory]
    [InlineData(-3, 4, 0)]    // sửa tay trên thanh địa chỉ ⇒ về trang đầu
    [InlineData(0,  4, 0)]
    [InlineData(3,  4, 3)]
    [InlineData(9,  4, 3)]    // vượt quá ⇒ về trang cuối, KHÔNG phải trang lỗi
    public void ClampPage_LuonTraVeTrangHopLe(int yeuCau, int tongTrang, int mongDoi)
    {
        Assert.Equal(mongDoi, ReaderPagination.ClampPage(yeuCau, tongTrang));
    }

    [Fact]
    public void ClampPage_KhongCoTrangNao_ThiVeTrang0()
    {
        Assert.Equal(0, ReaderPagination.ClampPage(5, 0));
    }

    [Fact]
    public void MoiDoanDeuXuatHienDungMotLanQuaCacTrang()
    {
        // Ràng buộc thật sự quan trọng: duyệt hết mọi trang phải thấy đủ và không trùng đoạn nào.
        const int soDoan = 23, moiTrang = 5;
        var tongTrang = ReaderPagination.TotalPages(soDoan, moiTrang);

        var daThay = new List<int>();
        for (var p = 0; p < tongTrang; p++)
            daThay.AddRange(Enumerable.Range(0, soDoan).Skip(p * moiTrang).Take(moiTrang));

        Assert.Equal(soDoan, daThay.Count);
        Assert.Equal(soDoan, daThay.Distinct().Count());
    }
}

/// <summary>
/// 🆕 (2026-09-02, đợt 4) Test cho luật xử lý hình ảnh trong tài liệu.
///
/// Phần lọc hình là chỗ đáng test nhất của cả tính năng: một file trình chiếu 40 trang chứa
/// hàng trăm ảnh mà tuyệt đại đa số là logo, đường kẻ và hoa tiết. Lọc sai theo hướng quá
/// rộng thì tốn hàng trăm lượt gọi mô hình và nhồi hàng trăm đoạn rác vào chỉ mục; lọc sai
/// theo hướng quá chặt thì bỏ sót đúng những sơ đồ mà tính năng sinh ra để đọc.
/// </summary>
public class DocumentImageRulesTests
{
    // ── Lọc hình ───────────────────────────────────────────────────────────

    [Fact]
    public void SoDoKichThuocThat_ThiDuocMoTa()
    {
        Assert.True(DocumentImageRules.IsWorthDescribing(800, 600, 120_000));
    }

    [Theory]
    [InlineData(120, 400)]    // hẹp ngang
    [InlineData(400, 120)]    // thấp
    [InlineData(50, 50)]      // biểu tượng nhỏ
    public void HinhQuaNho_ThiBoQua(int rong, int cao)
    {
        Assert.False(DocumentImageRules.IsWorthDescribing(rong, cao, 50_000));
    }

    [Fact]
    public void DaiVaMANH_ThiBoQua_ViDoLaDuongKeTrangTri()
    {
        // 1800×200 vượt cả hai ngưỡng kích thước và diện tích, nhưng tỉ lệ cạnh 9:1 nói rõ
        // đây là một dải trang trí hoặc thanh tiêu đề, không phải sơ đồ.
        Assert.False(DocumentImageRules.IsWorthDescribing(1800, 200, 200_000));
    }

    [Fact]
    public void TepQuaLon_ThiBoQua()
    {
        Assert.False(DocumentImageRules.IsWorthDescribing(
            2000, 2000, DocumentImageRules.MaxImageBytes + 1));
    }

    [Fact]
    public void TepRong_ThiBoQua()
    {
        Assert.False(DocumentImageRules.IsWorthDescribing(800, 600, 0));
    }

    // ── Nhận dạng định dạng bằng byte đầu tệp ──────────────────────────────

    [Fact]
    public void NhanDangJPEG()
    {
        var jpeg = new byte[] { 0xFF, 0xD8, 0xFF, 0xE0, 0, 0, 0, 0, 0, 0, 0, 0 };
        Assert.Equal("image/jpeg", DocumentImageRules.DetectMimeType(jpeg));
    }

    [Fact]
    public void NhanDangPNG()
    {
        var png = new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0, 0, 0, 0 };
        Assert.Equal("image/png", DocumentImageRules.DetectMimeType(png));
    }

    [Fact]
    public void MauDiemAnhTHO_ThiTraNull()
    {
        // ⭐ Đây là bộ lọc an toàn quan trọng nhất: PDF lưu nhiều ảnh dưới dạng mẫu điểm ảnh
        // thô, muốn gửi đi phải mã hoá lại thành tệp — cần một thư viện xử lý ảnh mà dự án cố
        // ý không thêm. Nhận null ⇒ bỏ qua hình đó, thay vì gửi đi một mớ byte vô nghĩa.
        var tho = new byte[] { 0x12, 0x34, 0x56, 0x78, 1, 2, 3, 4, 5, 6, 7, 8 };
        Assert.Null(DocumentImageRules.DetectMimeType(tho));
    }

    [Fact]
    public void MangQuaNganHoacNull_ThiTraNull()
    {
        Assert.Null(DocumentImageRules.DetectMimeType(new byte[] { 0xFF, 0xD8 }));
        Assert.Null(DocumentImageRules.DetectMimeType(Array.Empty<byte>()));
        Assert.Null(DocumentImageRules.DetectMimeType(null!));
    }

    // ── Lọc mô tả trả về ───────────────────────────────────────────────────

    [Fact]
    public void MoTaCoNoiDung_ThiDungDuoc()
    {
        Assert.True(DocumentImageRules.IsUsableDescription(
            "Sơ đồ mô hình OSI gồm bảy tầng: Vật lý, Liên kết dữ liệu, Mạng, Vận chuyển, Phiên, Trình diễn, Ứng dụng."));
    }

    [Theory]
    [InlineData("BOQUA")]
    [InlineData("boqua")]
    [InlineData("BOQUA - day chi la logo truong")]
    public void MoHinhBaoBoQua_ThiKhongDanhChiMuc(string moTa)
    {
        Assert.False(DocumentImageRules.IsUsableDescription(moTa));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("Một hình.")]        // quá ngắn ⇒ mô hình không thấy gì đáng kể
    public void MoTaRongHoacCut_ThiKhongDanhChiMuc(string? moTa)
    {
        Assert.False(DocumentImageRules.IsUsableDescription(moTa));
    }

    // ── Nội dung đoạn ──────────────────────────────────────────────────────

    [Fact]
    public void DoanMoTaHinh_LuonCoNhanRoRangLaMoTaHinh()
    {
        // ⭐ Không có nhãn thì mô tả hình trông y như văn bản trong tài liệu — tức hệ thống
        // đang trình bày LỜI CỦA MÔ HÌNH như thể đó là lời của tài liệu. Với một hệ thống
        // sinh ra để chống bịa đặt thì đó là lỗi nghiêm trọng, không phải chuyện hiển thị.
        var noiDung = DocumentImageRules.BuildChunkContent(7, "Sơ đồ ba khối A, B, C nối tiếp nhau.");

        Assert.StartsWith(DocumentImageRules.ChunkPrefix, noiDung);
        Assert.Contains("7", noiDung);
        Assert.Contains("Sơ đồ ba khối", noiDung);
    }

    [Fact]
    public void LoiNhac_DoiChuTrongHinhVaCamDoanBua()
    {
        var prompt = DocumentImageRules.BuildPrompt("Mạng máy tính", 3);

        Assert.Contains("Mạng máy tính", prompt);
        Assert.Contains("3", prompt);
        Assert.Contains("KHONG suy dien", prompt);              // cấm bịa
        Assert.Contains(DocumentImageRules.SkipToken, prompt);   // có đường thoát cho ảnh trang trí
    }
}
