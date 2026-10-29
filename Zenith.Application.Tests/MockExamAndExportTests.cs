using Xunit;
using Zenith.Application.Features.Export;
using Zenith.Application.Features.Quizzes;
using Zenith.Domain.Entities;
using Zenith.Domain.Enums;

namespace Zenith.Application.Tests;

/// <summary>
/// 🆕 (2026-09-03, đợt 5) Test cho luật dựng đề thi thử và cho hai bộ định dạng xuất tệp.
/// </summary>
public class MockExamAndExportTests
{
    // ── Trợ giúp ─────────────────────────────────────────────────────────────

    private static Question Cau(string topic, int mucKho, int stt) => new()
    {
        Content         = $"Câu {stt} thuộc chủ đề {topic}",
        Topic           = topic,
        DifficultyLevel = mucKho,
        CorrectAnswer   = "A",
        OptionsJson     = "[\"A\",\"B\",\"C\",\"D\"]",
        Type            = QuestionType.MultipleChoice
    };

    /// <summary>Kho câu hỏi: mỗi chủ đề <paramref name="moiChuDe"/> câu, trải đều ba mức khó.</summary>
    private static List<Question> Kho(int soChuDe, int moiChuDe)
    {
        var ds = new List<Question>();
        var stt = 0;
        for (var t = 0; t < soChuDe; t++)
            for (var i = 0; i < moiChuDe; i++)
                ds.Add(Cau($"ChuDe{t}", (i % 3) + 1, stt++));
        return ds;
    }

    // ── ① Đề thi thử: số lượng và kẹp biên ───────────────────────────────────

    [Fact]
    public void KhoRong_TraVeRong_KhongNem()
    {
        Assert.Empty(MockExamRules.PickQuestions(Array.Empty<Question>(), 30, new Random(1)));
    }

    [Theory]
    [InlineData(0,   MockExamRules.MinQuestions)]
    [InlineData(-5,  MockExamRules.MinQuestions)]
    [InlineData(5,   MockExamRules.MinQuestions)]
    [InlineData(30,  30)]
    [InlineData(999, MockExamRules.MaxQuestions)]
    public void KepSoCauVeKhoangHopLe(int yeuCau, int mongDoi)
    {
        // Chặn ở PHÍA MÁY CHỦ: thanh trượt trên giao diện là ràng buộc phía client, một POST
        // tự dựng bỏ qua nó hoàn toàn.
        Assert.Equal(mongDoi, MockExamRules.ClampQuestionCount(yeuCau));
    }

    [Fact]
    public void KhongBaoGioLayNhieuHonSoCauCoTrongKho()
    {
        var kho = Kho(soChuDe: 2, moiChuDe: 6);   // 12 câu
        var de = MockExamRules.PickQuestions(kho, 60, new Random(1));

        Assert.Equal(12, de.Count);
    }

    [Fact]
    public void KhongLayTrungMotCauHaiLan()
    {
        var kho = Kho(3, 10);
        var de = MockExamRules.PickQuestions(kho, 30, new Random(7));

        Assert.Equal(de.Count, de.Select(q => q.Id).Distinct().Count());
    }

    // ── ② TÍNH CHẤT CỐT LÕI: phủ đều chủ đề ──────────────────────────────────

    [Fact]
    public void ChuDeIT_CAU_VanCoMatTrongDe_KhongBiChuDeLonLanAt()
    {
        // Đây là khác biệt then chốt so với bốc ngẫu nhiên trên toàn kho: nếu một chủ đề chiếm
        // 90% ngân hàng câu hỏi thì bốc ngẫu nhiên sẽ cho nó chiếm luôn 90% đề, và chủ đề nhỏ
        // gần như chắc chắn vắng mặt. Một đề bỏ sót nguyên một chương thì vô dụng cho việc
        // ước lượng điểm.
        var kho = new List<Question>();
        for (var i = 0; i < 90; i++) kho.Add(Cau("ChuDeLon", (i % 3) + 1, i));
        for (var i = 0; i < 4; i++)  kho.Add(Cau("ChuDeNho", (i % 3) + 1, 100 + i));

        var de = MockExamRules.PickQuestions(kho, 20, new Random(42));

        var soNho = de.Count(q => q.Topic == "ChuDeNho");
        Assert.True(soNho >= 4, $"cả 4 câu của chủ đề nhỏ phải có mặt, thực tế {soNho}");
    }

    [Fact]
    public void MoiChuDeDeuXuatHien_KhiDeDuDaiDeChuaHet()
    {
        var kho = Kho(soChuDe: 5, moiChuDe: 10);
        var de = MockExamRules.PickQuestions(kho, 30, new Random(3));

        var chuDe = de.Select(q => q.Topic).Distinct().ToList();
        Assert.Equal(5, chuDe.Count);
    }

    // ── ③ Cân độ khó ─────────────────────────────────────────────────────────

    [Fact]
    public void DeCoDuCaBaMucKho_KhongDonVeMotMuc()
    {
        var kho = Kho(4, 15);
        var de = MockExamRules.PickQuestions(kho, 30, new Random(11));

        var mucKho = de.Select(q => q.DifficultyLevel).Distinct().OrderBy(x => x).ToList();
        Assert.Equal(new[] { 1, 2, 3 }, mucKho);
    }

    [Fact]
    public void TiLeDoKhoTiemCan_30_50_20()
    {
        var kho = Kho(5, 40);
        var de = MockExamRules.PickQuestions(kho, 40, new Random(2026));

        var de1 = de.Count(q => q.DifficultyLevel == 1) / (double)de.Count;
        var de3 = de.Count(q => q.DifficultyLevel == 3) / (double)de.Count;

        // Cho phép sai lệch 15 điểm phần trăm: việc PHỦ CHỦ ĐỀ được ưu tiên hơn, nên tỉ lệ độ
        // khó là mục tiêu chứ không phải ràng buộc cứng — xem chú thích ở PickQuestions.
        Assert.InRange(de1, MockExamRules.EasyRatio - 0.15, MockExamRules.EasyRatio + 0.15);
        Assert.InRange(de3, MockExamRules.HardRatio - 0.15, MockExamRules.HardRatio + 0.15);
    }

    // ── ④ Tất định và xáo trộn ───────────────────────────────────────────────

    [Fact]
    public void CungHatRandom_ChoDungMotKetQua()
    {
        var kho = Kho(4, 12);

        var lan1 = MockExamRules.PickQuestions(kho, 25, new Random(999)).Select(q => q.Id).ToList();
        var lan2 = MockExamRules.PickQuestions(kho, 25, new Random(999)).Select(q => q.Id).ToList();

        Assert.Equal(lan1, lan2);
    }

    [Fact]
    public void KhongLamHongThuTuDanhSachGocDuocTruyenVao()
    {
        // Xáo TẠI CHỖ sẽ phá thứ tự của danh sách bên gọi — mà đó có thể là chính
        // ICollection Questions của một thực thể EF đang được theo dõi.
        var kho = Kho(3, 8);
        var thuTuGoc = kho.Select(q => q.Id).ToList();

        MockExamRules.PickQuestions(kho, 20, new Random(5));

        Assert.Equal(thuTuGoc, kho.Select(q => q.Id).ToList());
    }

    [Fact]
    public void CacCauCungChuDe_KhongNamLienNhauHetTrongDe()
    {
        // Nhóm các câu cùng chủ đề liền nhau thì người làm đoán được mạch đề, và câu trước
        // thường gợi ý cho câu sau.
        var kho = Kho(4, 12);
        var de = MockExamRules.PickQuestions(kho, 24, new Random(77));

        var soLanDoiChuDe = 0;
        for (var i = 1; i < de.Count; i++)
            if (de[i].Topic != de[i - 1].Topic) soLanDoiChuDe++;

        // Nếu bị gom cụm hoàn toàn thì chỉ đổi 3 lần (4 chủ đề). Đã xáo thì phải nhiều hơn hẳn.
        Assert.True(soLanDoiChuDe > 8, $"đề bị gom cụm theo chủ đề, chỉ đổi {soLanDoiChuDe} lần");
    }

    // ── ⑤ Thời gian và nhận xét ──────────────────────────────────────────────

    [Theory]
    [InlineData(10, 900)]
    [InlineData(30, 2700)]
    [InlineData(40, 3600)]     // đúng nhịp đề 40 câu / 60 phút quen thuộc
    public void GioiHanThoiGianTheoSoCau(int soCau, int giayMongDoi)
    {
        Assert.Equal(giayMongDoi, MockExamRules.TimeLimitFor(soCau));
    }

    [Fact]
    public void GioiHanThoiGian_KhongBaoGioBangKhongDuSoCauVoLy()
    {
        Assert.True(MockExamRules.TimeLimitFor(0) > 0);
        Assert.True(MockExamRules.TimeLimitFor(-5) > 0);
    }

    [Fact]
    public void HetGioMaConCauBoTrong_ThiNhanXetVeTOCDO_KhongPhaiKienThuc()
    {
        // Sai vì không biết và sai vì không kịp cần hai cách khắc phục hoàn toàn khác nhau,
        // mà nhìn con số điểm thì không phân biệt được. Đây là giá trị riêng của chế độ thi thử.
        var nx = MockExamRules.BuildVerdict(scorePercent: 40, answeredCount: 20, totalCount: 30, ranOutOfTime: true);

        Assert.Contains("TỐC ĐỘ", nx);
        Assert.Contains("10", nx);   // số câu bỏ trống
    }

    [Fact]
    public void LamHetBaiDiemCao_ThiNhanXetTichCuc()
    {
        var nx = MockExamRules.BuildVerdict(85, 30, 30, ranOutOfTime: false);
        Assert.DoesNotContain("TỐC ĐỘ", nx);
        Assert.False(string.IsNullOrWhiteSpace(nx));
    }

    [Fact]
    public void DiemQuaThap_ThiKhuyenQUAYLAIDOC_KhongPhaiLuyenThemDe()
    {
        var nx = MockExamRules.BuildVerdict(20, 30, 30, ranOutOfTime: false);
        Assert.Contains("tài liệu", nx);
    }

    // ── ⑥ Xuất Anki ──────────────────────────────────────────────────────────

    [Fact]
    public void AnkiTsv_CoDuBaDongChiThiODau()
    {
        // Thiếu chỉ thị thì người dùng phải tự cấu hình trong hộp thoại nhập của Anki, và phần
        // lớn sẽ làm sai ở lần đầu rồi bỏ cuộc.
        var tsv = ExportFormatter.ToAnkiTsv(new[]
        {
            new ExportFormatter.ExportCard("Mặt trước", "Mặt sau", "TCP")
        });

        Assert.StartsWith("#separator:tab\n", tsv);
        Assert.Contains("#html:false", tsv);
        Assert.Contains("#tags column:3", tsv);
    }

    [Fact]
    public void AnkiTsv_MoiTheMotDongBaCot()
    {
        var tsv = ExportFormatter.ToAnkiTsv(new[]
        {
            new ExportFormatter.ExportCard("Trước 1", "Sau 1", "Tag1"),
            new ExportFormatter.ExportCard("Trước 2", "Sau 2", null),
        });

        var dong = tsv.Split('\n', StringSplitOptions.RemoveEmptyEntries)
                      .Where(d => !d.StartsWith('#')).ToList();

        Assert.Equal(2, dong.Count);
        Assert.All(dong, d => Assert.Equal(3, d.Split('\t').Length));
        Assert.EndsWith("Zenith", dong[1]);   // thẻ không có tag thì mặc định "Zenith"
    }

    [Fact]
    public void AnkiTsv_KhuTabVaXuongDongTrongNoiDung()
    {
        // Mặt sau flashcard chứa xuống dòng là chuyện rất thường — AI hay trả lời nhiều dòng.
        // Không khử thì Anki hiểu thành nhiều thẻ, mỗi thẻ thiếu cột, và người dùng nhận về
        // một bộ thẻ vỡ vụn mà không hiểu vì sao.
        var tsv = ExportFormatter.ToAnkiTsv(new[]
        {
            new ExportFormatter.ExportCard("Câu\thỏi", "Dòng một\nDòng hai\r\nDòng ba", "tag")
        });

        var dong = tsv.Split('\n', StringSplitOptions.RemoveEmptyEntries)
                      .Single(d => !d.StartsWith('#'));

        Assert.Equal(3, dong.Split('\t').Length);
        Assert.Contains("Dòng một Dòng hai", dong);
    }

    [Fact]
    public void TenTepAnki_BoDauVaKyTuLa()
    {
        var ten = ExportFormatter.SuggestAnkiFileName(
            "Mạng máy tính — Chương 3: Tầng giao vận!", new DateTime(2026, 9, 3));

        Assert.EndsWith(".txt", ten);
        Assert.Contains("20260903", ten);
        Assert.DoesNotContain(" ", ten);
        Assert.All(ten, c => Assert.True(char.IsLetterOrDigit(c) || c is '-' or '.',
            $"ký tự '{c}' không hợp lệ trong tên tệp"));
    }

    [Fact]
    public void TenTepAnki_KhongRongDuTieuDeVoNghia()
    {
        foreach (var xau in new[] { null, "", "   ", "!!!", "———" })
        {
            var ten = ExportFormatter.SuggestAnkiFileName(xau, new DateTime(2026, 9, 3));
            Assert.True(ten.Length > 4, $"tên tệp quá ngắn: '{ten}'");
        }
    }

    // ── ⑦ Xuất đề ────────────────────────────────────────────────────────────

    private static ExportFormatter.ExportQuestion CauXuat(QuestionType type = QuestionType.MultipleChoice)
        => new(
            Content: "Tầng nào chịu trách nhiệm định tuyến?",
            Options: type == QuestionType.FillInBlank ? Array.Empty<string>() : new[] { "Tầng mạng", "Tầng giao vận" },
            CorrectAnswer: "Tầng mạng",
            Explanation: "Định tuyến là việc của tầng mạng.",
            Topic: "OSI",
            Type: type);

    [Fact]
    public void DeXuatRa_DapAnNamOCUOI_KhongCanhTungCau()
    {
        // Đề in ra để làm thử mà đáp án nằm ngay bên cạnh thì vô dụng. Người dùng chỉ cần
        // không in trang cuối.
        var md = ExportFormatter.ToQuizMarkdown("Đề ôn tập", new[] { CauXuat(), CauXuat() },
                                                 new DateTime(2026, 9, 3, 10, 0, 0));

        var viTriDapAn = md.IndexOf("## Đáp án", StringComparison.Ordinal);
        var viTriCau1  = md.IndexOf("**Câu 1.**", StringComparison.Ordinal);

        Assert.True(viTriCau1 >= 0 && viTriDapAn > viTriCau1,
            "mục Đáp án phải nằm sau toàn bộ phần câu hỏi");
    }

    [Fact]
    public void DeXuatRa_DanhSoCauTuMot()
    {
        var md = ExportFormatter.ToQuizMarkdown("Đề", new[] { CauXuat(), CauXuat(), CauXuat() },
                                                 new DateTime(2026, 9, 3));

        Assert.Contains("**Câu 1.**", md);
        Assert.Contains("**Câu 3.**", md);
        Assert.DoesNotContain("**Câu 0.**", md);
    }

    [Fact]
    public void CauDienKhuyet_CoCHOTRONG_ThayVìDanhSachLuaChon()
    {
        var md = ExportFormatter.ToQuizMarkdown("Đề", new[] { CauXuat(QuestionType.FillInBlank) },
                                                 new DateTime(2026, 9, 3));

        Assert.Contains("Trả lời:", md);
        Assert.Contains("____", md);
        Assert.DoesNotContain("- A.", md);
    }

    [Fact]
    public void TheBatDauBangDauThang_KHONG_BiAnkiNuot()
    {
        // Anki coi mọi dòng mở đầu bằng '#' là dòng chỉ thị và BỎ QUA cả dòng. Thẻ
        // "#include trong C++ là gì?" sẽ biến mất im lặng khi nhập.
        var tsv = ExportFormatter.ToAnkiTsv(new[]
        {
            new ExportFormatter.ExportCard("#include trong C++ dùng để làm gì?", "Chèn tệp tiêu đề", null)
        });

        var dong = tsv.Split('\n', StringSplitOptions.RemoveEmptyEntries)
                      .Single(d => d.Contains("include"));

        Assert.False(dong.StartsWith('#'), "ô đầu tiên không được bắt đầu bằng '#'");
        Assert.Contains("#include", dong);   // nội dung vẫn còn nguyên
    }

    [Fact]
    public void CauKhongCoLuaChon_KhongNem_DuOptionsLaNull()
    {
        // ExportQuestion là record struct nên default(...) có Options == null, và câu Đúng/Sai
        // rất dễ được dựng với Options: null.
        var md = ExportFormatter.ToQuizMarkdown("Đề",
            new[] { new ExportFormatter.ExportQuestion("Câu hỏi đúng sai", null!, "Đúng", null, "Chủ đề", QuestionType.TrueFalse) },
            new DateTime(2026, 9, 3));

        Assert.Contains("Câu hỏi đúng sai", md);
    }

    [Fact]
    public void NhanPhuongAn_TiepTucBangChuCai_KhongNhaySangSo()
    {
        // Bản trước cho ra "A B C D E F 7" với câu 7 phương án — trông như dữ liệu hỏng.
        var bay = Enumerable.Range(0, 7).Select(i => $"Phương án {i}").ToArray();
        var md = ExportFormatter.ToQuizMarkdown("Đề",
            new[] { new ExportFormatter.ExportQuestion("Câu hỏi", bay, "Phương án 0", null, "T", QuestionType.MultipleChoice) },
            new DateTime(2026, 9, 3));

        Assert.Contains("- G. Phương án 6", md);
        Assert.DoesNotContain("- 7. Phương án 6", md);
    }

    [Fact]
    public void TenTepAnki_CHI_GomKyTuASCII()
    {
        // char.IsLetterOrDigit trả true cho chữ Hán và Kirin, nên bản trước để lọt ký tự ngoài
        // ASCII vào tên tệp — đúng thứ làm hỏng header Content-Disposition.
        var ten = ExportFormatter.SuggestAnkiFileName("网络协议 chương 3", new DateTime(2026, 9, 3));

        Assert.All(ten, c => Assert.True(c < 128, $"ký tự ngoài ASCII trong tên tệp: '{c}'"));
        Assert.Contains("chuong-3", ten);
    }

    [Fact]
    public void TenTepAnki_KhongKetThucBangDauGachNoiLoLung()
    {
        // Cắt ở ký tự thứ 60 có thể để lại một dấu '-' ở cuối ⇒ "mang-may-tinh-chuong-.txt".
        var dai = string.Join(" ", Enumerable.Repeat("chuong", 20));
        var ten = ExportFormatter.SuggestAnkiFileName(dai, new DateTime(2026, 9, 3));

        Assert.DoesNotContain("-.", ten);
    }

    [Fact]
    public void DeRong_VanSinhDuocTepHopLe_KhongNem()
    {
        var md = ExportFormatter.ToQuizMarkdown("Đề rỗng", Array.Empty<ExportFormatter.ExportQuestion>(),
                                                 new DateTime(2026, 9, 3));

        Assert.Contains("Đề rỗng", md);
        Assert.Contains("## Đáp án", md);
    }
}
