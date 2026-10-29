using Xunit;
using Zenith.Application.Features.Chat;
using Zenith.Application.Features.Dashboard;
using Zenith.Application.Features.Documents;

namespace Zenith.Application.Tests;

/// <summary>
/// 🆕 (2026-10-07, đợt 23) Test cho các luật thuần của nhóm "luồng học": nhận ra tệp không có chữ,
/// bản tóm lược để học, "hôm nay học gì", và câu trả lời dự phòng theo phạm vi hỏi.
/// </summary>
public class ExtractionQualityTests
{
    private static string Chu(int soKyTu) => new('a', soKyTu);

    [Fact]
    public void PdfQuet_NhieuTrangGanNhuKhongCoChu_BiNhanRa()
    {
        // 40 trang, mỗi trang chỉ còn lại số trang do máy quét chèn.
        var text = string.Join("\n", Enumerable.Range(1, 40).Select(i => "Trang " + i));
        Assert.Equal(ExtractionQuality.TextQuality.LikelyScannedPdf, ExtractionQuality.Assess("pdf", text, 40));
    }

    [Fact]
    public void PdfRongHoanToan_LaBanQuet_KhongPhaiTepKhongCoChu()
    {
        // Lời hướng dẫn "dùng công cụ OCR" hữu ích hơn câu "tệp không có chữ".
        Assert.Equal(ExtractionQuality.TextQuality.LikelyScannedPdf, ExtractionQuality.Assess("pdf", "", 12));
    }

    [Fact]
    public void GiaoTrinhThat_KhongBiTuChoi()
        => Assert.Equal(ExtractionQuality.TextQuality.Ok, ExtractionQuality.Assess("pdf", Chu(2000 * 30), 30));

    [Fact]
    public void BoSlideThuaChu_KhongBiTuChoiOan()
    {
        // 30 slide, mỗi slide ~60 ký tự chữ: ít, nhưng là chữ thật. Từ chối nhầm ca này tệ hơn
        // nhiều so với để lọt một bản quét có sẵn vài dòng chữ.
        Assert.Equal(ExtractionQuality.TextQuality.Ok, ExtractionQuality.Assess("pdf", Chu(60 * 30), 30));
    }

    [Fact]
    public void NguongTrang_DungTaiBien()
    {
        var vuaDu = Chu(ExtractionQuality.MinLettersPerPdfPage * 10);
        Assert.Equal(ExtractionQuality.TextQuality.Ok, ExtractionQuality.Assess("pdf", vuaDu, 10));
        Assert.Equal(ExtractionQuality.TextQuality.LikelyScannedPdf, ExtractionQuality.Assess("pdf", vuaDu[1..], 10));
    }

    [Theory]
    [InlineData("docx")]
    [InlineData("pptx")]
    public void DocxVaPptx_KhongBaoGioBiGoiLaBanQuet(string loai)
    {
        // "Bản quét" là khái niệm của PDF. PPTX toàn hình thì là "không có chữ" — lời hướng dẫn khác.
        Assert.Equal(ExtractionQuality.TextQuality.NoText, ExtractionQuality.Assess(loai, "ab", 50));
        Assert.Equal(ExtractionQuality.TextQuality.Ok, ExtractionQuality.Assess(loai, Chu(500), 50));
    }

    [Fact]
    public void PdfMotTrangItChu_LaKhongCoChu()
    {
        // 30 chữ trên 1 trang: vượt ngưỡng "bản quét" (25/trang) nhưng chưa đủ để hỏi đáp.
        Assert.Equal(ExtractionQuality.TextQuality.NoText, ExtractionQuality.Assess("pdf", Chu(30), 1));
    }

    [Fact]
    public void DemChu_BoKhoangTrangVaDauCau_NhanChuTiengViet()
    {
        Assert.Equal(0, ExtractionQuality.CountLetters("  \n\t .,;!? — "));
        Assert.Equal(0, ExtractionQuality.CountLetters(null));
        Assert.Equal(8, ExtractionQuality.CountLetters("Mạng máy, 3!"));   // M ạ n g m á y 3
    }

    [Fact]
    public void SoTrangKhongDuong_KhongGayChiaChoKhong_VaKhongGoiLaBanQuet()
    {
        Assert.Equal(ExtractionQuality.TextQuality.NoText, ExtractionQuality.Assess("pdf", "", 0));
        Assert.Equal(ExtractionQuality.TextQuality.Ok, ExtractionQuality.Assess("pdf", Chu(500), 0));
    }

    [Fact]
    public void LoiGiaiThich_NoiRoBanQuetVaCachXuLy()
    {
        var loi = ExtractionQuality.Explain(ExtractionQuality.TextQuality.LikelyScannedPdf, "pdf", 40, 12);

        Assert.NotNull(loi);
        Assert.Contains("BẢN QUÉT", loi);
        Assert.Contains("40 trang", loi);
        Assert.Contains("OCR", loi);
        Assert.Null(ExtractionQuality.Explain(ExtractionQuality.TextQuality.Ok, "pdf", 40, 99999));
    }
}

public class StudyBriefTests
{
    private const string HopLe =
        "{\"y_chinh\": [\"TCP thiết lập kết nối bằng bắt tay ba bước.\", \"UDP không đảm bảo thứ tự gói tin.\", " +
        "\"Cửa sổ trượt điều khiển lưu lượng giữa hai đầu.\", \"Số hiệu cổng phân biệt các ứng dụng trên một máy.\", " +
        "\"Kiểm soát tắc nghẽn giảm tốc khi mất gói.\"], " +
        "\"thuat_ngu\": [{\"ten\": \"Bắt tay ba bước\", \"nghia\": \"Trao đổi SYN, SYN-ACK, ACK để mở kết nối.\"}], " +
        "\"cau_hoi\": [\"Vì sao TCP cần bắt tay ba bước?\", \"UDP phù hợp với ứng dụng nào?\"]}";

    [Fact]
    public void DocBanHopLe()
    {
        var b = StudyBrief.Parse(HopLe);

        Assert.True(b.IsUsable);
        Assert.Equal(5, b.KeyPoints.Count);
        Assert.Single(b.Terms);
        Assert.Equal("Bắt tay ba bước", b.Terms[0].Name);
        Assert.Equal(2, b.Questions.Count);
    }

    [Fact]
    public void BocVoKhoiMaVaLoiDan()
        => Assert.True(StudyBrief.Parse("Đây là bản tóm lược:\n```json\n" + HopLe + "\n```\nChúc bạn học tốt!").IsUsable);

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("Xin lỗi, tôi không thể.")]
    [InlineData("{\"y_chinh\": [")]
    [InlineData("[1, 2, 3]")]
    [InlineData("{\"y_chinh\": \"không phải mảng\"}")]
    public void PhanHoiHong_TraBanRong_KhongNem(string? raw)
    {
        var b = StudyBrief.Parse(raw);
        Assert.False(b.IsUsable);
        Assert.Empty(b.KeyPoints);
    }

    [Fact]
    public void ItHonBaYChinh_KhongDungDuoc()
        => Assert.False(StudyBrief.Parse("{\"y_chinh\": [\"Chỉ có một ý duy nhất ở đây.\", \"Và ý thứ hai nữa thôi.\"]}").IsUsable);

    [Fact]
    public void CatSoLuong_BoTrung_BoMucRong()
    {
        var nhieu = string.Join(",", Enumerable.Range(1, 12).Select(i => $"\"Ý chính số {i} đủ dài để được nhận.\""));
        var thuatNgu = string.Join(",", Enumerable.Range(1, 15).Select(i => $"{{\"ten\": \"Thuật ngữ {i}\", \"nghia\": \"Nghĩa của nó.\"}}"));
        var raw = "{\"y_chinh\": [" + nhieu + ", \"…\", 42], " +
                  "\"thuat_ngu\": [{\"ten\": \"Lặp\", \"nghia\": \"a\"}, {\"ten\": \"lặp\", \"nghia\": \"b\"}, {\"ten\": \"\", \"nghia\": \"thiếu tên\"}, " + thuatNgu + "], " +
                  "\"cau_hoi\": [\"Câu hỏi giống nhau?\", \"Câu hỏi giống nhau?\", \"Câu hỏi khác hẳn?\"]}";

        var b = StudyBrief.Parse(raw);

        Assert.Equal(StudyBrief.KeyPointCount, b.KeyPoints.Count);
        Assert.Equal(StudyBrief.MaxTerms, b.Terms.Count);
        Assert.Single(b.Terms, t => t.Name.Equals("lặp", StringComparison.OrdinalIgnoreCase));
        Assert.Equal(2, b.Questions.Count);
    }

    [Fact]
    public void YQuaDai_BiCat()
    {
        var b = StudyBrief.Parse("{\"y_chinh\": [\"" + new string('x', 5000) + "\", \"Ý thứ hai bình thường.\", \"Ý thứ ba bình thường.\"]}");
        Assert.True(b.KeyPoints[0].Length <= StudyBrief.MaxPointChars + 1);   // +1 cho dấu "…"
    }

    [Fact]
    public void LuuRoiDocLai_GiuNguyen()
    {
        var goc = StudyBrief.Parse(HopLe);
        var lai = StudyBrief.Deserialize(StudyBrief.Serialize(goc));

        Assert.NotNull(lai);
        Assert.Equal(goc.KeyPoints, lai!.KeyPoints);
        Assert.Equal(goc.Terms[0], lai.Terms[0]);
        Assert.Equal(goc.Questions, lai.Questions);
    }

    [Fact]
    public void BanLuuThieuDanhSachPhu_VanDocDuoc_VaKhongDeNullLotRa()
    {
        var json = "{\"keyPoints\": [\"Ý chính thứ nhất đủ dài.\", \"Ý chính thứ hai đủ dài.\", \"Ý chính thứ ba đủ dài.\"]}";
        var b = StudyBrief.Deserialize(json);

        Assert.NotNull(b);
        Assert.Empty(b!.Terms);
        Assert.Empty(b.Questions);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("{hỏng")]
    [InlineData("{}")]                                                         // thiếu mọi trường ⇒ KeyPoints null, không được ném
    [InlineData("{\"keyPoints\": [], \"terms\": [], \"questions\": []}")]    // lưu được nhưng rỗng ⇒ coi như chưa soạn
    public void BanLuuHongHoacRong_TraNull(string? json)
        => Assert.Null(StudyBrief.Deserialize(json));

    [Fact]
    public void Prompt_CoTenTaiLieu_SoLuongYeuCau_VaNoiDung()
    {
        var p = StudyBrief.BuildPrompt("Mạng máy tính", "NỘI DUNG MẪU");

        Assert.Contains("Mạng máy tính", p);
        Assert.Contains("NỘI DUNG MẪU", p);
        Assert.Contains("y_chinh", p);
        Assert.Contains(StudyBrief.KeyPointCount.ToString(), p);
    }
}

public class TodaySessionTests
{
    private static TodaySession.Input NguoiMoi() => new(
        TotalDocuments: 0, ReadyDocuments: 0, HasAskedAi: false, TotalAttempts: 0, DueCards: 0,
        WeakTopic: null, WeakPercent: 0, WeakIsDim: false, WeakDaysSince: 0,
        HasDailyChallenge: false, DailyChallengeUrl: null,
        ReminderDue: false, ReminderTitle: null, ReminderUrl: null,
        LatestReadyDocumentId: null, LatestReadyDocumentTitle: null);

    private static TodaySession.Input DangHoc() => NguoiMoi() with
    {
        TotalDocuments = 3, ReadyDocuments = 3, HasAskedAi = true, TotalAttempts = 5,
        LatestReadyDocumentId = Guid.NewGuid(), LatestReadyDocumentTitle = "Mạng máy tính"
    };

    [Fact]
    public void NguoiMoi_ThayBaBuoc_BuocDauLaViecChinh()
    {
        var k = TodaySession.Build(NguoiMoi());

        Assert.True(k.IsOnboarding);
        Assert.Equal(3, k.Steps.Count);
        Assert.Equal(0, k.DoneCount);
        Assert.Same(k.Steps[0], k.Next);
        Assert.Equal("/document", k.Next!.Url);
    }

    [Fact]
    public void TaiLieuDangXuLy_BuocMotChuaXong_NhungNoiRoDangXuLy()
    {
        var k = TodaySession.Build(NguoiMoi() with { TotalDocuments = 1 });

        Assert.False(k.Steps[0].Done);
        Assert.Contains("đang được xử lý", k.Steps[0].Detail);
    }

    [Fact]
    public void CoTaiLieuSanSang_ViecChinhChuyenSangHoi_VaMoManDocHoi()
    {
        var ma = Guid.NewGuid();
        var k = TodaySession.Build(NguoiMoi() with { TotalDocuments = 1, ReadyDocuments = 1, LatestReadyDocumentId = ma });

        Assert.True(k.IsOnboarding);
        Assert.Equal(1, k.DoneCount);
        Assert.Same(k.Steps[1], k.Next);
        Assert.Equal("/document/study/" + ma, k.Next!.Url);
    }

    [Fact]
    public void LamQuizTruocKhiHoi_VanConBuocHoi()
    {
        // Thứ tự làm không bắt buộc: người làm quiz trước thì việc chính còn lại là "hỏi một câu".
        var k = TodaySession.Build(DangHoc() with { HasAskedAi = false });

        Assert.True(k.IsOnboarding);
        Assert.Equal(2, k.DoneCount);
        Assert.Equal("Hỏi tài liệu một câu", k.Next!.Title);
    }

    [Fact]
    public void XongCaBa_HetCheDoNguoiMoi()
        => Assert.False(TodaySession.Build(DangHoc()).IsOnboarding);

    [Fact]
    public void DangHoc_XepTheoMucCanKip_ToiDaBaViec()
    {
        var k = TodaySession.Build(DangHoc() with
        {
            ReminderDue = true, ReminderTitle = "Ôn chương 3", ReminderUrl = "/flashcard/review",
            DueCards = 12,
            WeakTopic = "Định tuyến", WeakPercent = 41.6, WeakIsDim = true, WeakDaysSince = 9,
            HasDailyChallenge = true, DailyChallengeUrl = "/quiz/take/abc"
        });

        Assert.False(k.IsOnboarding);
        Assert.Equal(TodaySession.MaxSteps, k.Steps.Count);
        Assert.Equal(TodaySession.StepKind.Reminder, k.Steps[0].Kind);
        Assert.Equal(TodaySession.StepKind.Flashcards, k.Steps[1].Kind);
        Assert.Equal(TodaySession.StepKind.WeakTopic, k.Steps[2].Kind);
        Assert.DoesNotContain(k.Steps, s => s.Kind == TodaySession.StepKind.DailyChallenge);
        Assert.Contains("42%", k.Steps[2].Detail);
        // 🆕 (đợt 26) Việc "chủ đề yếu" mở gia sư AI về đúng chủ đề đó (tên chủ đề đã mã hoá cho URL).
        Assert.Equal("/tutor?topic=" + Uri.EscapeDataString("Định tuyến"), k.Steps[2].Url);
    }

    [Fact]
    public void TongSoPhut_LaTongCacViecTrongPhien()
    {
        var k = TodaySession.Build(DangHoc() with { DueCards = 10, HasDailyChallenge = true, DailyChallengeUrl = "/quiz" });

        Assert.Equal(2, k.Steps.Count);
        Assert.Equal(TodaySession.CardMinutes(10) + TodaySession.DailyChallengeMinutes, k.TotalMinutes);
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(1, 1)]
    [InlineData(10, 4)]       // 10 × 24 giây = 240 giây
    [InlineData(30, 12)]
    [InlineData(500, 12)]     // phiên chỉ nhắm 30 thẻ dù có 500 thẻ đến hạn
    public void SoPhutOnThe(int soThe, int phut)
        => Assert.Equal(phut, TodaySession.CardMinutes(soThe));

    [Fact]
    public void NhieuTheHonMotPhien_NoiRoConLaiBaoNhieu()
    {
        var k = TodaySession.Build(DangHoc() with { DueCards = 80 });

        Assert.Contains("30", k.Steps[0].Title);
        Assert.Contains("50", k.Steps[0].Detail);
    }

    [Fact]
    public void KhongCoViecDenHan_VanDeNghiMotViec_KhongBaoGioRong()
    {
        var k = TodaySession.Build(DangHoc());

        Assert.NotEmpty(k.Steps);
        Assert.Equal(TodaySession.StepKind.Reading, k.Steps[0].Kind);
        Assert.StartsWith("/document/study/", k.Steps[0].Url);
    }

    [Fact]
    public void ChuDeYeuNhungChuaMo_KhongThanhViec()
    {
        var k = TodaySession.Build(DangHoc() with { WeakTopic = "Định tuyến", WeakPercent = 55, WeakIsDim = false });
        Assert.DoesNotContain(k.Steps, s => s.Kind == TodaySession.StepKind.WeakTopic);
    }

    [Theory]
    [InlineData("//ke-xau.example/x")]
    [InlineData("https://ke-xau.example")]
    [InlineData("javascript:alert(1)")]
    [InlineData("/\\ke-xau.example")]
    [InlineData("")]
    [InlineData(null)]
    public void DuongDanLichHocKhongNoiBo_BiThayBangMacDinh(string? url)
    {
        var k = TodaySession.Build(DangHoc() with { ReminderDue = true, ReminderTitle = "Ôn", ReminderUrl = url });
        Assert.Equal("/reminder", k.Steps[0].Url);
    }

    [Fact]
    public void LichDaToiGioNhungKhongCoTen_BoQua()
    {
        var k = TodaySession.Build(DangHoc() with { ReminderDue = true, ReminderTitle = "  ", DueCards = 3 });
        Assert.Equal(TodaySession.StepKind.Flashcards, k.Steps[0].Kind);
    }
}

public class ChatScopeTests
{
    [Fact]
    public void BaPhamVi_BaCauDuPhongKhacNhau()
    {
        var a = RagPromptBuilder.BuildNoContextAnswer(RagPromptBuilder.ScopeKind.AllMyDocuments);
        var b = RagPromptBuilder.BuildNoContextAnswer(RagPromptBuilder.ScopeKind.Document);
        var c = RagPromptBuilder.BuildNoContextAnswer(RagPromptBuilder.ScopeKind.Course);

        Assert.Equal(3, new[] { a, b, c }.Distinct().Count());
        Assert.Contains("khoá học", c);
    }

    [Fact]
    public void HoiTrenMoiTaiLieu_KhongConBaoNguoiHocDiChoKhac()
    {
        // Bản cũ: "hãy mở chat từ một tài liệu cụ thể" — coi việc hỏi nhiều tài liệu là thao tác sai.
        var a = RagPromptBuilder.BuildNoContextAnswer(RagPromptBuilder.ScopeKind.AllMyDocuments);
        Assert.DoesNotContain("hãy mở chat từ một tài liệu", a);
        Assert.Contains("các tài liệu của bạn", a);
    }

    [Fact]
    public void XacDinhPhamVi_TaiLieuUuTienHonKhoaHoc()
    {
        var g = Guid.NewGuid();
        Assert.Equal(RagPromptBuilder.ScopeKind.Document, RagPromptBuilder.ScopeKindOf(g, g));
        Assert.Equal(RagPromptBuilder.ScopeKind.Course, RagPromptBuilder.ScopeKindOf(null, g));
        Assert.Equal(RagPromptBuilder.ScopeKind.AllMyDocuments, RagPromptBuilder.ScopeKindOf(null, null));
    }

    [Fact]
    public void KhoaPhamViBoDem_PhienKhoaHocKhongDungChungVoiPhienMoiTaiLieu()
    {
        var khoa = Guid.NewGuid();
        var phienChung = new Zenith.Domain.Entities.ChatSession();
        var phienKhoa = new Zenith.Domain.Entities.ChatSession { CourseId = khoa };

        Assert.Null(RagRetrievalService.CacheScopeOf(phienChung));
        Assert.Equal(khoa, RagRetrievalService.CacheScopeOf(phienKhoa));
    }
}
