using Xunit;
using Zenith.Application.Features.Exams;
using Zenith.Domain.Entities;
using Zenith.Domain.Enums;

namespace Zenith.Application.Tests;

// 🆕 (2026-10-08, đợt 24) Test cho hệ thống ra đề. Các VECTƠ CỤ THỂ (dãy số, thứ tự hoán vị) lấy từ
// tools/kiem-tra/de_sim.py --vecto: bản Python và bản C# là hai lần chép độc lập của cùng thuật toán,
// nên test xanh nghĩa là hai bản khớp nhau từng bit — và mọi tính chất de_sim đã kiểm cũng đúng cho C#.

public class SeededRandomTests
{
    [Fact]
    public void SplitMix64_KhopVectoThuDaCongBo()
    {
        var r = new SeededRandom(1234567UL);
        Assert.Equal(6457827717110365317UL, r.Next());
        Assert.Equal(3203168211198807973UL, r.Next());
        Assert.Equal(9817491932198370423UL, r.Next());
    }

    [Fact]
    public void CungHatGiong_CungDaySo()
    {
        var a = new SeededRandom(42UL);
        var b = new SeededRandom(42UL);
        for (var i = 0; i < 50; i++) Assert.Equal(a.Next(), b.Next());
    }

    [Fact]
    public void Mix_KhopBanPython()
    {
        Assert.Equal(13679457532755275413UL, SeededRandom.Mix(42, 0, 0));
        Assert.Equal(3983671160441107192UL, SeededRandom.Mix(42, 3, 1001));
    }

    [Fact]
    public void Shuffle_KhopBanPython_VaLaHoanVi()
    {
        var ds = Enumerable.Range(0, 8).ToList();
        new SeededRandom(42UL).Shuffle(ds);
        Assert.Equal(new[] { 3, 1, 6, 2, 4, 0, 7, 5 }, ds);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(-5)]
    public void NextInt_KhoangKhongDuong_TraKhong_KhongChiaChoKhong(int n)
        => Assert.Equal(0, new SeededRandom(7UL).NextInt(n));

    [Fact]
    public void NextInt_LuonTrongKhoang()
    {
        var r = new SeededRandom(99UL);
        for (var i = 0; i < 2000; i++) Assert.InRange(r.NextInt(7), 0, 6);
    }
}

public class ExamShufflerTests
{
    private static readonly Guid[] Ma = Enumerable.Range(0, 40).Select(i => new Guid(i + 1, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0)).ToArray();

    private static List<ExamShuffler.ItemShape> De(int soCau, params int[] khoa)
        => Enumerable.Range(0, soCau).Select(i => new ExamShuffler.ItemShape(Ma[i], 4, !khoa.Contains(i))).ToList();

    private static int[] ThuTuCau(ExamShuffler.PaperVersion v) => v.Items.Select(x => Array.IndexOf(Ma, x.ItemId)).ToArray();

    [Fact]
    public void BonMaDe_KhopBanPython_TungCauTungPhuongAn()
    {
        var vs = ExamShuffler.BuildAll(De(6, 2), 20261008, 4, shuffleQuestions: true, shuffleOptions: true);

        Assert.Equal(new[] { "101", "102", "103", "104" }, vs.Select(v => v.Code));
        Assert.Equal(new[] { 4, 2, 3, 1, 5, 0 }, ThuTuCau(vs[0]));
        Assert.Equal(new[] { 1, 3, 5, 2, 4, 0 }, ThuTuCau(vs[1]));
        Assert.Equal(new[] { 3, 5, 1, 4, 2, 0 }, ThuTuCau(vs[2]));
        Assert.Equal(new[] { 5, 1, 0, 2, 4, 3 }, ThuTuCau(vs[3]));

        // Mã 101: câu gốc số 4 đứng đầu với phương án [0,1,3,2]; câu gốc số 2 (bị khoá) giữ [0,1,2,3].
        Assert.Equal(new[] { 0, 1, 3, 2 }, vs[0].Items[0].OptionOrder);
        Assert.Equal(new[] { 0, 1, 2, 3 }, vs[0].Items[1].OptionOrder);
        Assert.Equal(new[] { 2, 3, 0, 1 }, vs[0].Items[2].OptionOrder);
        Assert.Equal(new[] { 0, 2, 3, 1 }, vs[0].Items[5].OptionOrder);
        // Mã 102: câu gốc số 2 đứng thứ tư, vẫn không bị đảo.
        Assert.Equal(new[] { 0, 1, 2, 3 }, vs[1].Items[3].OptionOrder);
    }

    [Fact]
    public void MoiMa_LaHoanVi_CauKhoaKhongBiDao()
    {
        for (var seed = 1; seed <= 60; seed++)
        {
            var soCau = 2 + seed % 30;
            var de = De(soCau, 0, soCau - 1);
            foreach (var v in ExamShuffler.BuildAll(de, seed * 7919L, 1 + seed % 8, true, true))
            {
                Assert.Equal(Enumerable.Range(0, soCau), ThuTuCau(v).OrderBy(x => x));
                foreach (var cau in v.Items)
                {
                    Assert.Equal(new[] { 0, 1, 2, 3 }, cau.OptionOrder.OrderBy(x => x));
                    var goc = Array.IndexOf(Ma, cau.ItemId);
                    if (goc == 0 || goc == soCau - 1) Assert.Equal(new[] { 0, 1, 2, 3 }, cau.OptionOrder);
                }
            }
        }
    }

    [Fact]
    public void CacMa_KhongTrungThuTuCau()
    {
        var vs = ExamShuffler.BuildAll(De(20), 5, ExamShuffler.MaxVersions, true, true);
        Assert.Equal(ExamShuffler.MaxVersions, vs.Select(v => string.Join(",", ThuTuCau(v))).Distinct().Count());
    }

    [Fact]
    public void DeBaCau_SauMa_DuCaSauHoanVi()
    {
        var vs = ExamShuffler.BuildAll(De(3), 99, 6, true, true);
        Assert.Equal(6, vs.Select(v => string.Join(",", ThuTuCau(v))).Distinct().Count());
    }

    [Fact]
    public void DeHaiCau_SauMa_KhongTreo_HaiMaDauKhacNhau()
    {
        var vs = ExamShuffler.BuildAll(De(2), 99, 6, true, true);
        Assert.Equal(6, vs.Count);
        Assert.NotEqual(ThuTuCau(vs[0]), ThuTuCau(vs[1]));
    }

    [Fact]
    public void TangSoMa_CacMaCuGiuNguyen()
    {
        var bon = ExamShuffler.BuildAll(De(15, 3), 777, 4, true, true);
        var tam = ExamShuffler.BuildAll(De(15, 3), 777, 8, true, true);
        for (var i = 0; i < 4; i++)
        {
            Assert.Equal(ThuTuCau(bon[i]), ThuTuCau(tam[i]));
            for (var c = 0; c < 15; c++) Assert.Equal(bon[i].Items[c].OptionOrder, tam[i].Items[c].OptionOrder);
        }
    }

    [Fact]
    public void Build_MotMa_BangPhanTuTuongUngCuaBuildAll()
    {
        var tatCa = ExamShuffler.BuildAll(De(12), 31337, 6, true, true);
        var rieng = ExamShuffler.Build(De(12), 31337, 4, true, true);
        Assert.Equal(ThuTuCau(tatCa[4]), ThuTuCau(rieng));
        Assert.Equal("105", rieng.Code);
    }

    [Fact]
    public void TatCaHaiPhepDao_MoiMaGiongDeGoc()
    {
        foreach (var v in ExamShuffler.BuildAll(De(10), 5, 3, shuffleQuestions: false, shuffleOptions: false))
        {
            Assert.Equal(Enumerable.Range(0, 10), ThuTuCau(v));
            Assert.All(v.Items, x => Assert.Equal(new[] { 0, 1, 2, 3 }, x.OptionOrder));
        }
    }

    [Fact]
    public void DeRong_VaDeMotCau_KhongNo()
    {
        Assert.Equal(2, ExamShuffler.BuildAll(new List<ExamShuffler.ItemShape>(), 5, 2, true, true).Count);
        Assert.Single(ExamShuffler.BuildAll(De(1), 5, 4, true, true)[3].Items);
    }

    [Theory]
    [InlineData(0, 1)]
    [InlineData(-3, 1)]
    [InlineData(4, 4)]
    [InlineData(9999, ExamShuffler.MaxVersions)]
    public void SoMaDe_BiKep(int xin, int duoc) => Assert.Equal(duoc, ExamShuffler.ClampVersions(xin));

    [Fact]
    public void ViTriIn_CuaPhuongAnGoc()
    {
        var cau = new ExamShuffler.VersionItem(Ma[0], new[] { 2, 0, 3, 1 });
        Assert.Equal(1, ExamShuffler.PositionOf(cau, 0));   // phương án gốc 0 được in ở vị trí B
        Assert.Equal('B', ExamShuffler.Letter(ExamShuffler.PositionOf(cau, 0)));
        Assert.Equal(-1, ExamShuffler.PositionOf(cau, 7));
    }
}

public class ExamBlueprintTests
{
    private static List<ExamBlueprint.PoolItem> Kho()
    {
        var kho = new List<ExamBlueprint.PoolItem>();
        var so = 1;
        foreach (var chuDe in new[] { "Định tuyến", "Tầng giao vận", "Bảo mật" })
            for (var muc = 1; muc <= 3; muc++)
                for (var k = 0; k < 12; k++)
                    kho.Add(new ExamBlueprint.PoolItem(new Guid(so++, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0), chuDe, muc));
        return kho;
    }

    private static readonly List<ExamBlueprint.Row> MaTran = ExamBlueprint.Normalize(new[]
    {
        new ExamBlueprint.Row("Định tuyến", 1, 5), new ExamBlueprint.Row("Định tuyến", 2, 3),
        new ExamBlueprint.Row("Tầng giao vận", 1, 4), new ExamBlueprint.Row("Bảo mật", 3, 12)
    });

    [Fact]
    public void Rut_DungSoCauMoiO_KhongTrung()
    {
        var kho = Kho();
        var rut = ExamBlueprint.Draw(MaTran, kho, 2024);
        Assert.True(rut.IsComplete);
        Assert.Equal(24, rut.Picked.Count);
        Assert.Equal(24, rut.Picked.Select(p => p.Id).Distinct().Count());

        var theoMa = kho.ToDictionary(k => k.Id);
        Assert.Equal(5, rut.Picked.Count(p => theoMa[p.Id].Topic == "Định tuyến" && theoMa[p.Id].Level == 1));
        Assert.Equal(12, rut.Picked.Count(p => theoMa[p.Id].Topic == "Bảo mật" && theoMa[p.Id].Level == 3));
    }

    [Fact]
    public void Rut_KhongPhuThuocThuTuKho_VaTaiLap()
    {
        var kho = Kho();
        var daoNguoc = Enumerable.Reverse(kho).ToList();
        var a = ExamBlueprint.Draw(MaTran, kho, 2024).Picked.Select(p => p.Id).ToList();
        var b = ExamBlueprint.Draw(MaTran, daoNguoc, 2024).Picked.Select(p => p.Id).ToList();
        Assert.Equal(a, b);
        Assert.NotEqual(a, ExamBlueprint.Draw(MaTran, kho, 2025).Picked.Select(p => p.Id).ToList());
    }

    [Fact]
    public void KhoThieu_RutHetVaBaoThieu_KhongLapBangOKhac()
    {
        var rut = ExamBlueprint.Draw(ExamBlueprint.Normalize(new[] { new ExamBlueprint.Row("Định tuyến", 1, 20) }), Kho(), 1);
        Assert.False(rut.IsComplete);
        Assert.Equal(12, rut.Picked.Count);
        var thieu = Assert.Single(rut.Shortages);
        Assert.Equal(20, thieu.Wanted);
        Assert.Equal(12, thieu.Available);
    }

    [Fact]
    public void LoaiTru_CauDoiKhongTrungCauDangCo()
    {
        var kho = Kho();
        var dangCo = ExamBlueprint.Draw(MaTran, kho, 2024).Picked.Select(p => p.Id).ToHashSet();
        var doi = ExamBlueprint.Draw(ExamBlueprint.Normalize(new[] { new ExamBlueprint.Row("Định tuyến", 1, 5) }), kho, 2024, dangCo);
        Assert.DoesNotContain(doi.Picked, p => dangCo.Contains(p.Id));
        Assert.Equal(5, doi.Picked.Count);
    }

    [Fact]
    public void ChuDe_KhopKhongDau_KhongPhanBietHoaThuong()
    {
        var rut = ExamBlueprint.Draw(ExamBlueprint.Normalize(new[] { new ExamBlueprint.Row("  dinh   TUYEN ", 1, 3) }), Kho(), 9);
        Assert.True(rut.IsComplete);
        Assert.Equal(3, rut.Picked.Count);
    }

    [Fact]
    public void ChuanHoa_GopDongTrungO_BoDongKhongCau_KepMucDo()
    {
        var gon = ExamBlueprint.Normalize(new[]
        {
            new ExamBlueprint.Row("Bảo mật", 2, 3, 2), new ExamBlueprint.Row("bao mat", 2, 4, 5),
            new ExamBlueprint.Row("Bảo mật", 9, 1), new ExamBlueprint.Row("X", 1, 0), new ExamBlueprint.Row("Y", 1, -2)
        });
        Assert.Equal(2, gon.Count);
        Assert.Equal(7, gon[0].Count);
        Assert.Equal(2, gon[0].Points);                 // giữ điểm của dòng đầu
        Assert.Equal(BankRules.MaxLevel, gon[1].Level); // mức 9 bị kẹp về 4
    }

    [Fact]
    public void Kiem_MaTranRong_QuaNhieuCau_ThoiGianSai()
    {
        Assert.NotEmpty(ExamBlueprint.Validate(new List<ExamBlueprint.Row>(), 45));
        Assert.NotEmpty(ExamBlueprint.Validate(ExamBlueprint.Normalize(new[] { new ExamBlueprint.Row("A", 1, ExamBlueprint.MaxQuestions + 1) }), 45));
        Assert.NotEmpty(ExamBlueprint.Validate(MaTran, 2));
        Assert.Empty(ExamBlueprint.Validate(MaTran, 45));
    }

    [Fact]
    public void GhiRoiDocLai_GiuNguyen()
    {
        var lai = ExamBlueprint.Parse(ExamBlueprint.Serialize(MaTran));
        Assert.Equal(MaTran, lai);
        Assert.Empty(ExamBlueprint.Parse("{hỏng"));
        Assert.Empty(ExamBlueprint.Parse(null));
    }

    [Fact]
    public void TiTrongTheoMucDo_CongLaiBangMotTram()
    {
        var tiLe = ExamBlueprint.LevelShare(MaTran);
        Assert.Equal(100.0, tiLe.Values.Sum(), 1);
        Assert.Equal(37.5, tiLe[1], 1);   // 9/24
        Assert.Equal(0, tiLe[4]);
    }
}

public class BankRulesTests
{
    private static BankRules.Draft Mc(string dapAn, params string[] phuongAn)
        => new(QuestionType.MultipleChoice, "TCP thiết lập kết nối bằng cách nào?", phuongAn, dapAn, "Tầng giao vận", 2, null, false);

    [Fact]
    public void TracNghiemHopLe_ChuanHoaXong()
    {
        var kq = BankRules.Validate(Mc("Bắt tay ba bước", " Bắt tay ba bước ", "Gửi thẳng", "", "Hỏi DNS"));
        Assert.True(kq.IsValid);
        Assert.Equal(3, kq.Value!.Options.Count);            // ô trống bị bỏ
        Assert.Equal("Bắt tay ba bước", kq.Value.CorrectAnswer);
        Assert.Equal(0, BankRules.CorrectIndex(kq.Value.Options, kq.Value.CorrectAnswer));
    }

    [Fact]
    public void DapAnKhopSauChuanHoa_LayNguyenVanCuaPhuongAn()
    {
        var kq = BankRules.Validate(Mc("bat tay ba buoc", "Bắt tay ba bước", "Gửi thẳng"));
        Assert.True(kq.IsValid);
        Assert.Equal("Bắt tay ba bước", kq.Value!.CorrectAnswer);
    }

    [Fact]
    public void DapAnKhongNamTrongPhuongAn_BiTuChoi()
        => Assert.False(BankRules.Validate(Mc("UDP", "TCP", "ICMP")).IsValid);

    [Fact]
    public void PhuongAnTrungNhau_BiTuChoi()
        => Assert.False(BankRules.Validate(Mc("TCP", "TCP", "tcp", "UDP")).IsValid);

    [Fact]
    public void PhuongAnChiGomKyHieu_KhongBiCoiLaTrungNhau()
    {
        var kq = BankRules.Validate(new BankRules.Draft(QuestionType.MultipleChoice, "Toán tử nào là so sánh nhỏ hơn hoặc bằng?", new[] { "<=", ">=", "==", "!=" }, "<=", "Toán tử", 1, null, false));
        Assert.True(kq.IsValid);
    }

    [Theory]
    [InlineData("Một phương án thôi")]
    public void ItHonHaiPhuongAn_BiTuChoi(string duyNhat)
        => Assert.False(BankRules.Validate(Mc(duyNhat, duyNhat)).IsValid);

    [Theory]
    [InlineData("Đúng", BankRules.TrueText)]
    [InlineData("true", BankRules.TrueText)]
    [InlineData("SAI", BankRules.FalseText)]
    [InlineData("f", BankRules.FalseText)]
    public void DungSai_NhanNhieuCachGhi_QuyVeHaiChuChuan(string go, string chuan)
    {
        var kq = BankRules.Validate(new BankRules.Draft(QuestionType.TrueFalse, "UDP có bảo đảm thứ tự gói tin.", null, go, null, 1, null, false));
        Assert.True(kq.IsValid);
        Assert.Equal(chuan, kq.Value!.CorrectAnswer);
        Assert.Equal(new[] { BankRules.TrueText, BankRules.FalseText }, kq.Value.Options);
        Assert.True(kq.Value.FixedOptionOrder);
        Assert.Equal(BankRules.DefaultTopic, kq.Value.Topic);
    }

    [Fact]
    public void DungSai_DapAnLa_BiTuChoi()
        => Assert.False(BankRules.Validate(new BankRules.Draft(QuestionType.TrueFalse, "UDP có bảo đảm thứ tự gói tin.", null, "có lẽ", null, 1, null, false)).IsValid);

    [Fact]
    public void DienKhuyet_GomNhieuDapAn_BoMucRong()
    {
        var kq = BankRules.Validate(new BankRules.Draft(QuestionType.FillInBlank, "Giao thức tầng giao vận có kết nối là ___.", null, " TCP | | Transmission Control Protocol ", "Tầng giao vận", 1, null, true));
        Assert.True(kq.IsValid);
        Assert.Equal("TCP|Transmission Control Protocol", kq.Value!.CorrectAnswer);
        Assert.Empty(kq.Value.Options);
        Assert.False(kq.Value.FixedOptionOrder);
    }

    [Theory]
    [InlineData("")]
    [InlineData("  |  ")]
    [InlineData("?!")]
    public void DienKhuyet_KhongCoDapAnDungDuoc_BiTuChoi(string dapAn)
        => Assert.False(BankRules.Validate(new BankRules.Draft(QuestionType.FillInBlank, "Giao thức tầng giao vận có kết nối là ___.", null, dapAn, null, 1, null, false)).IsValid);

    [Fact]
    public void NoiDungQuaNgan_BiTuChoi()
        => Assert.False(BankRules.Validate(new BankRules.Draft(QuestionType.MultipleChoice, "TCP?", new[] { "a", "b" }, "a", null, 1, null, false)).IsValid);

    [Theory]
    [InlineData("Cả A và B đều đúng", true)]
    [InlineData("Tất cả các đáp án trên", true)]
    [InlineData("Không có đáp án nào đúng", true)]
    [InlineData("All of the above", true)]
    [InlineData("Cả an toàn và hiệu năng", false)]     // "cả an" không phải "cả A"
    [InlineData("Bắt tay ba bước", false)]
    public void PhuongAnNhacViTri_TuKhoaThuTu(string phuongAn, bool khoa)
    {
        Assert.Equal(khoa, BankRules.NeedsFixedOrder(new[] { "TCP", phuongAn }));
        var kq = BankRules.Validate(Mc("TCP", "TCP", phuongAn));
        Assert.True(kq.IsValid);
        Assert.Equal(khoa, kq.Value!.FixedOptionOrder);
    }

    [Fact]
    public void SaoTuQuiz_BoNhanChuCai_OCaPhuongAnVaDapAn()
    {
        var q = new Question
        {
            Type = QuestionType.MultipleChoice,
            Content = "Giao thức nào có kết nối?",
            OptionsJson = "[\"A. TCP\",\"B. UDP\",\"C. ICMP\",\"D. ARP\"]",
            CorrectAnswer = "A. TCP",
            Topic = "Tầng giao vận",
            DifficultyLevel = 3
        };
        var kq = BankRules.Validate(BankRules.FromQuizQuestion(q));
        Assert.True(kq.IsValid);
        Assert.Equal(new[] { "TCP", "UDP", "ICMP", "ARP" }, kq.Value!.Options);
        Assert.Equal("TCP", kq.Value.CorrectAnswer);
        Assert.Equal(3, kq.Value.Level);
    }

    [Fact]
    public void KhoaChuDe_KhongDau_KhongHoaThuong_GonKhoangTrang()
    {
        Assert.Equal(BankRules.TopicKey("Định tuyến"), BankRules.TopicKey("  dinh   TUYEN "));
        Assert.NotEqual(BankRules.TopicKey("Định tuyến"), BankRules.TopicKey("Định danh"));
        Assert.Equal(BankRules.DefaultTopic, BankRules.NormalizeTopic("   "));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("{hỏng")]
    [InlineData("{\"a\":1}")]
    public void DocPhuongAnHong_TraRong_KhongNem(string? json) => Assert.Empty(BankRules.ParseOptions(json));

    [Fact]
    public void KhoaTrung_CungNoiDungKhacDauCau_LaMotCau()
        => Assert.Equal(BankRules.DuplicateKey(QuestionType.MultipleChoice, "TCP là gì?"), BankRules.DuplicateKey(QuestionType.MultipleChoice, "  tcp la gi  "));
}

public class ExamGradingTests
{
    private static readonly Guid A = Guid.NewGuid(), B = Guid.NewGuid(), C = Guid.NewGuid(), D = Guid.NewGuid();

    private static readonly List<ExamGrading.KeyItem> Khoa = new()
    {
        new(A, QuestionType.MultipleChoice, new[] { "TCP", "UDP", "ICMP", "ARP" }, "ICMP", 1),
        new(B, QuestionType.TrueFalse, new[] { BankRules.TrueText, BankRules.FalseText }, BankRules.FalseText, 1),
        new(C, QuestionType.FillInBlank, Array.Empty<string>(), "TCP|Transmission Control Protocol", 2),
        new(D, QuestionType.MultipleChoice, new[] { "1", "2" }, "2", 1)
    };

    [Fact]
    public void ChamTheoChiSoGoc_VaChuDienKhuyet_ThangMuoi()
    {
        var kq = ExamGrading.Grade(Khoa, new Dictionary<Guid, string> { [A] = "2", [B] = "0", [C] = "  tcp ", [D] = "1" });
        Assert.Equal(3, kq.Correct);           // A đúng, B sai, C đúng, D đúng
        Assert.Equal(4, kq.Total);
        Assert.Equal(4, kq.Answered);
        Assert.Equal(8.0, kq.Score, 2);        // (1 + 2 + 1) / 5 × 10
    }

    [Fact]
    public void KhongTraLoiGi_KhongDiem_KhongNem()
    {
        var kq = ExamGrading.Grade(Khoa, null);
        Assert.Equal(0, kq.Score);
        Assert.Equal(0, kq.Answered);
        Assert.All(kq.Items, x => Assert.False(x.Answered));
    }

    [Theory]
    [InlineData("9")]       // ngoài khoảng
    [InlineData("-1")]
    [InlineData("abc")]
    [InlineData(" 2")]      // có khoảng trắng: không phải chỉ số hợp lệ
    public void ChiSoKhongHopLe_CoiNhuBoTrong(string giaTri)
    {
        var kq = ExamGrading.Grade(Khoa, new Dictionary<Guid, string> { [A] = giaTri });
        Assert.False(kq.Items[0].Answered);
        Assert.Equal(0, kq.Correct);
    }

    [Fact]
    public void LocBaiGuiLen_BoMaLa_BoChiSoSai_CatChuDai()
    {
        var la = Guid.NewGuid();
        var sach = ExamGrading.Sanitize(new Dictionary<Guid, string> { [A] = "3", [B] = "7", [C] = new string('x', 5000), [la] = "0" }, Khoa);
        Assert.Equal(2, sach.Count);
        Assert.Equal("3", sach[A]);
        Assert.Equal(ExamGrading.MaxFreeTextChars, sach[C].Length);
        Assert.False(sach.ContainsKey(la));
        Assert.False(sach.ContainsKey(B));
    }

    [Fact]
    public void Gop_BanGuiRong_KhongXoaBanDaLuu()
    {
        var daLuu = new Dictionary<Guid, string> { [A] = "1", [C] = "tcp" };
        var gop = ExamGrading.Merge(daLuu, new Dictionary<Guid, string>());
        Assert.Equal(2, gop.Count);
        Assert.Equal(daLuu, ExamGrading.Merge(daLuu, null));
    }

    [Fact]
    public void Gop_KhoaCoThiDe_GiaTriRongThiXoa()
    {
        var gop = ExamGrading.Merge(new Dictionary<Guid, string> { [A] = "1", [C] = "tcp" }, new Dictionary<Guid, string> { [A] = "3", [C] = "  ", [D] = "0" });
        Assert.Equal("3", gop[A]);
        Assert.False(gop.ContainsKey(C));
        Assert.Equal("0", gop[D]);
    }

    [Fact]
    public void GhiRoiDocLai_GiuNguyen()
    {
        var goc = new Dictionary<Guid, string> { [A] = "2", [C] = "Transmission Control Protocol" };
        Assert.Equal(goc, ExamGrading.ParseAnswers(ExamGrading.SerializeAnswers(goc)));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("[1,2]")]
    [InlineData("{hỏng")]
    [InlineData("{\"khong-phai-guid\":\"1\"}")]
    public void DocBaiLamHong_CoiNhuChuaTraLoi(string? json) => Assert.Empty(ExamGrading.ParseAnswers(json));

    [Fact]
    public void DocBaiLam_NhanCaSoLanChuoi()
    {
        var kq = ExamGrading.ParseAnswers("{\"" + A + "\": 2, \"" + B + "\": \"1\"}");
        Assert.Equal("2", kq[A]);
        Assert.Equal("1", kq[B]);
    }
}

public class ItemAnalysisTests
{
    // Bộ dữ liệu Guttman: 10 người xếp theo năng lực giảm dần, 4 câu từ dễ tới khó. Mọi con số kỳ vọng
    // tính tay (và de_sim.py tính lại): p = 0,8 / 0,6 / 0,4 / 0,2 · D = 2/3, 1, 1, 2/3 · KR-20 = 0,8.
    private static readonly int[][] Guttman =
    {
        new[] { 1, 1, 1, 1 }, new[] { 1, 1, 1, 1 }, new[] { 1, 1, 1, 0 }, new[] { 1, 1, 1, 0 }, new[] { 1, 1, 0, 0 },
        new[] { 1, 1, 0, 0 }, new[] { 1, 0, 0, 0 }, new[] { 1, 0, 0, 0 }, new[] { 0, 0, 0, 0 }, new[] { 0, 0, 0, 0 }
    };

    private static readonly Guid[] Ma = { Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid() };

    private static List<ItemAnalysis.ItemKey> Cau() => Ma.Select(m => new ItemAnalysis.ItemKey(m, new[] { "A", "B", "C", "D" }, 0)).ToList();

    /// <summary>Đúng thì chọn phương án 0 (đáp án); sai thì chọn phương án 1.</summary>
    private static List<ItemAnalysis.Sheet> Phieu(int[][] duLieu)
        => duLieu.Select(hang => new ItemAnalysis.Sheet(
                hang.Sum() / 4.0 * 10,
                Enumerable.Range(0, 4).ToDictionary(c => Ma[c], c => new ItemAnalysis.Answer(hang[c] == 1 ? 0 : 1, true, hang[c] == 1))))
            .ToList();

    [Fact]
    public void DoKho_PhanBiet_Kr20_KhopTinhTay()
    {
        var bc = ItemAnalysis.Analyze(Cau(), Phieu(Guttman));

        Assert.Equal(new[] { 0.8, 0.6, 0.4, 0.2 }, bc.Items.Select(i => i.Difficulty));
        Assert.Equal(0.667, bc.Items[0].Discrimination!.Value, 3);
        Assert.Equal(1.0, bc.Items[1].Discrimination!.Value, 3);
        Assert.Equal(1.0, bc.Items[2].Discrimination!.Value, 3);
        Assert.Equal(0.667, bc.Items[3].Discrimination!.Value, 3);
        Assert.Equal(0.8, bc.Exam.Kr20!.Value, 3);

        Assert.Equal(10, bc.Exam.N);
        Assert.Equal(5.0, bc.Exam.Mean, 2);
        Assert.Equal(5.0, bc.Exam.Median, 2);
        Assert.Equal(0.6, bc.Exam.PassShare, 4);    // 6/10 người từ 5 điểm
        Assert.All(bc.Items, i => Assert.True(i.PointBiserial > 0.5));
    }

    [Fact]
    public void CauGhiNhamDapAn_DAm_BiGanCoVanDe()
    {
        var saiKhoa = Guttman.Select(h => new[] { h[0], h[1], h[2], 1 - h[3] }).ToArray();
        var bc = ItemAnalysis.Analyze(Cau(), Phieu(saiKhoa));
        Assert.True(bc.Items[3].Discrimination < 0);
        Assert.True(bc.Items[3].PointBiserial < 0);
        Assert.Equal(ItemAnalysis.VerdictBad, bc.Items[3].Verdict);
        Assert.Contains(bc.Items[3].Flags, f => f.Contains("ÂM"));
    }

    [Fact]
    public void DuoiNguongCoMau_KhongTinhPhanBietVaDoTinCay()
    {
        var bc = ItemAnalysis.Analyze(Cau(), Phieu(Guttman.Take(ItemAnalysis.MinForDiscrimination - 1).ToArray()));
        Assert.False(bc.Exam.EnoughForDiscrimination);
        Assert.Null(bc.Exam.Kr20);
        Assert.All(bc.Items, i => { Assert.Null(i.Discrimination); Assert.Null(i.PointBiserial); });
    }

    [Fact]
    public void KhongCoBaiNao_KhongNem_KhongChiaChoKhong()
    {
        var bc = ItemAnalysis.Analyze(Cau(), new List<ItemAnalysis.Sheet>());
        Assert.Equal(0, bc.Exam.N);
        Assert.Equal(0, bc.Exam.Mean);
        Assert.All(bc.Items, i => Assert.Equal(ItemAnalysis.VerdictUnknown, i.Verdict));
    }

    [Fact]
    public void MoiNguoiCungDiem_Kr20KhongTinhDuoc()
    {
        var bc = ItemAnalysis.Analyze(Cau(), Phieu(Enumerable.Repeat(new[] { 1, 1, 0, 0 }, 12).ToArray()));
        Assert.Null(bc.Exam.Kr20);
        Assert.All(bc.Items, i => Assert.Null(i.PointBiserial));
    }

    [Fact]
    public void PhuongAnNhieu_KhongAiChon_BiDanhDau_DapAnThiKhong()
    {
        var bc = ItemAnalysis.Analyze(Cau(), Phieu(Guttman));
        var cauDau = bc.Items[0];
        Assert.False(cauDau.Options[0].NonFunctioning);      // đáp án không bao giờ bị coi là "nhiễu chết"
        Assert.True(cauDau.Options[2].NonFunctioning);       // không ai chọn C
        Assert.True(cauDau.Options[3].NonFunctioning);
        Assert.Equal(8, cauDau.Options[0].Count);
        Assert.Equal(2, cauDau.Options[1].Count);
    }

    [Fact]
    public void BoTrong_TinhLaSai_VaDuocDem()
    {
        var phieu = Phieu(Guttman);
        // Người đầu bảng bỏ trống câu 0.
        var boTrong = new Dictionary<Guid, ItemAnalysis.Answer>(phieu[0].ByItem) { [Ma[0]] = new ItemAnalysis.Answer(null, false, false) };
        phieu[0] = new ItemAnalysis.Sheet(phieu[0].Score, boTrong);

        var cau = ItemAnalysis.Analyze(Cau(), phieu).Items[0];
        Assert.Equal(1, cau.Omitted);
        Assert.Equal(0.7, cau.Difficulty, 4);
    }

    [Theory]
    [InlineData(10, 3)]
    [InlineData(30, 8)]
    [InlineData(100, 27)]
    [InlineData(1, 1)]
    [InlineData(0, 0)]
    public void CoNhomHaiBayPhanTram(int n, int co) => Assert.Equal(co, ItemAnalysis.GroupSize(n));

    [Fact]
    public void PhoDiem_MuoiDiemRoiVaoCotCuoi()
    {
        var cot = ItemAnalysis.Histogram(new[] { 0, 0.5, 9.99, 10, 5, 5.0, 12, -3 });
        Assert.Equal(10, cot.Length);
        Assert.Equal(3, cot[0]);    // 0 · 0,5 · −3 (kẹp về 0)
        Assert.Equal(2, cot[5]);
        Assert.Equal(3, cot[9]);    // 9,99 · 10 · 12 (kẹp về 10)
    }

    [Theory]
    [InlineData(new[] { 1.0, 3.0, 2.0 }, 2.0)]
    [InlineData(new[] { 1.0, 2.0, 3.0, 4.0 }, 2.5)]
    [InlineData(new double[0], 0.0)]
    public void TrungVi(double[] gt, double mongDoi) => Assert.Equal(mongDoi, ItemAnalysis.Median(gt), 6);
}

public class ExamSessionRulesTests
{
    private static readonly DateTime Mo = new(2026, 10, 8, 2, 0, 0, DateTimeKind.Utc);
    private static readonly DateTime Dong = Mo.AddHours(1);

    [Fact]
    public void TrangThai_TheoDongHo()
    {
        Assert.Equal(ExamSessionRules.SessionState.Scheduled, ExamSessionRules.StateOf(Mo, Dong, false, Mo.AddSeconds(-1)));
        Assert.Equal(ExamSessionRules.SessionState.Open, ExamSessionRules.StateOf(Mo, Dong, false, Mo));
        Assert.Equal(ExamSessionRules.SessionState.Open, ExamSessionRules.StateOf(Mo, Dong, false, Dong.AddSeconds(-1)));
        Assert.Equal(ExamSessionRules.SessionState.Closed, ExamSessionRules.StateOf(Mo, Dong, false, Dong));
        Assert.Equal(ExamSessionRules.SessionState.Cancelled, ExamSessionRules.StateOf(Mo, Dong, true, Mo.AddMinutes(5)));
    }

    [Fact]
    public void HanNop_LaMocToiTruoc()
    {
        Assert.Equal(Mo.AddMinutes(45), ExamSessionRules.DeadlineOf(Mo, 45, Dong));                 // vào đúng giờ: đủ 45 phút
        Assert.Equal(Dong, ExamSessionRules.DeadlineOf(Mo.AddMinutes(20), 45, Dong));              // vào trễ 20 phút: chỉ còn tới giờ đóng
    }

    [Fact]
    public void GiayConLai_KhongAm_LamTronLen()
    {
        Assert.Equal(0, ExamSessionRules.RemainingSeconds(Mo, Mo.AddSeconds(5)));
        Assert.Equal(90, ExamSessionRules.RemainingSeconds(Mo.AddSeconds(90), Mo));
        Assert.Equal(1, ExamSessionRules.RemainingSeconds(Mo.AddMilliseconds(200), Mo));
    }

    [Fact]
    public void NopTrongDungSai_DuocNhan_QuaDungSai_KhongNhan()
    {
        var han = Mo.AddMinutes(45);
        Assert.True(ExamSessionRules.AcceptsPayload(han, han.AddSeconds(ExamSessionRules.GraceSeconds)));
        Assert.False(ExamSessionRules.AcceptsPayload(han, han.AddSeconds(ExamSessionRules.GraceSeconds + 1)));
    }

    [Fact]
    public void BaiQuaHanChuaNop_CanChot_BaiDaNopThiKhong()
    {
        var han = Mo.AddMinutes(45);
        Assert.True(ExamSessionRules.NeedsFinalize(null, han, han.AddMinutes(5)));
        Assert.False(ExamSessionRules.NeedsFinalize(null, han, han.AddSeconds(3)));     // còn trong dung sai: request nộp có thể đang trên đường
        Assert.False(ExamSessionRules.NeedsFinalize(han, han, han.AddMinutes(5)));
    }

    [Fact]
    public void PhatMaDe_XoayVong()
    {
        Assert.Equal(new[] { 0, 1, 2, 3, 0, 1 }, Enumerable.Range(0, 6).Select(n => ExamSessionRules.NextVersion(n, 4)));
        Assert.Equal(0, ExamSessionRules.NextVersion(7, 0));     // số mã đề hỏng ⇒ kẹp về 1 mã
        Assert.Equal(0, ExamSessionRules.NextVersion(-3, 4));
    }

    [Fact]
    public void MaVaoThi_DungDoDai_KhongCoKyTuDeNham()
    {
        var bo = new SeededRandom(5UL);
        for (var i = 0; i < 300; i++)
        {
            var ma = ExamSessionRules.GenerateCode(bo);
            Assert.Equal(ExamSessionRules.CodeLength, ma.Length);
            Assert.DoesNotContain(ma, c => "01OIL".Contains(c));
            Assert.All(ma, c => Assert.Contains(c, ExamSessionRules.CodeAlphabet));
        }
    }

    [Theory]
    [InlineData("abc-2de", "ABC2DE", true)]
    [InlineData(" ABC 2DE ", "ABC2DE", true)]
    [InlineData("ABC2DF", "ABC2DE", false)]
    [InlineData("", "ABC2DE", false)]
    [InlineData(null, "ABC2DE", false)]
    [InlineData("", "", false)]          // hai mã rỗng KHÔNG được coi là khớp
    public void SoMa_BoKhoangTrangGachNoi_KhongPhanBietHoaThuong(string? go, string that, bool khop)
        => Assert.Equal(khop, ExamSessionRules.CodeMatches(go, that));

    [Fact]
    public void KiemCaThi_GioDongTruocGioMo_KhoangMoNganHonThoiLuong()
    {
        Assert.NotEmpty(ExamSessionRules.Validate("Giữa kỳ", Dong, Mo, 45));
        Assert.NotEmpty(ExamSessionRules.Validate("Giữa kỳ", Mo, Mo.AddMinutes(30), 45));
        Assert.NotEmpty(ExamSessionRules.Validate("G", Mo, Dong, 45));
        Assert.NotEmpty(ExamSessionRules.Validate("Giữa kỳ", Mo, Mo.AddDays(30), 45));
        Assert.Empty(ExamSessionRules.Validate("Giữa kỳ", Mo, Dong, 45));
    }

    [Fact]
    public void XemKetQua_NgayNeuChoPhep_ConKhongThiChoQuaDungSaiSauKhiDong()
    {
        Assert.True(ExamSessionRules.CanSeeResult(true, false, Dong, Mo.AddMinutes(5)));
        Assert.False(ExamSessionRules.CanSeeResult(false, false, Dong, Mo.AddMinutes(5)));
        // Đúng lúc đóng và suốt khoảng dung sai máy chủ CÒN NHẬN BÀI ⇒ chưa được mở đáp án.
        Assert.False(ExamSessionRules.CanSeeResult(false, false, Dong, Dong));
        Assert.False(ExamSessionRules.CanSeeResult(false, false, Dong, Dong.AddSeconds(ExamSessionRules.GraceSeconds)));
        Assert.True(ExamSessionRules.CanSeeResult(false, false, Dong, Dong.AddSeconds(ExamSessionRules.GraceSeconds + 1)));
    }

    [Fact]
    public void CaBiHuy_KhongBaoGioHienDapAn()
    {
        Assert.False(ExamSessionRules.CanSeeResult(true, true, Dong, Dong.AddDays(1)));
        Assert.False(ExamSessionRules.CanSeeResult(false, true, Dong, Dong.AddDays(1)));
    }

    [Fact]
    public void BaiBiKhoa_KhiDaNop_KhiCaHuy_KhiQuaHanCongDungSai()
    {
        var han = Mo.AddMinutes(45);
        Assert.False(ExamSessionRules.IsLocked(false, null, han, Mo.AddMinutes(10)));
        Assert.False(ExamSessionRules.IsLocked(false, null, han, han.AddSeconds(ExamSessionRules.GraceSeconds)));
        Assert.True(ExamSessionRules.IsLocked(false, null, han, han.AddSeconds(ExamSessionRules.GraceSeconds + 1)));
        Assert.True(ExamSessionRules.IsLocked(true, null, han, Mo.AddMinutes(10)));
        Assert.True(ExamSessionRules.IsLocked(false, Mo.AddMinutes(5), han, Mo.AddMinutes(10)));
    }

    [Theory]
    [InlineData(ExamSessionRules.SessionState.Scheduled, false, false, true)]
    [InlineData(ExamSessionRules.SessionState.Open, false, true, true)]
    [InlineData(ExamSessionRules.SessionState.Closed, false, false, true)]    // chưa ai nộp ⇒ chưa ai thấy đáp án
    [InlineData(ExamSessionRules.SessionState.Closed, false, true, false)]    // người nộp đang đọc đáp án
    [InlineData(ExamSessionRules.SessionState.Closed, true, true, true)]      // ca "cho xem ngay": đáp án vốn đã lộ theo lựa chọn của giảng viên
    [InlineData(ExamSessionRules.SessionState.Cancelled, true, false, false)]
    [InlineData(ExamSessionRules.SessionState.Cancelled, false, false, false)]
    public void GiaHan_ChiKhiKhongPhatDapAn(ExamSessionRules.SessionState trangThai, bool xemNgay, bool daCoNguoiNop, bool mongDoi)
        => Assert.Equal(mongDoi, ExamSessionRules.CanExtend(trangThai, xemNgay, daCoNguoiNop));
}

public class ExamPrintModelTests
{
    [Fact]
    public void BangDapAn_TheoThuTuDaTron_CuaTungMa()
    {
        var de = new ExamPaper { Title = "Giữa kỳ", DurationMinutes = 45, Seed = 20261008, VersionCount = 4 };
        var cau = Enumerable.Range(0, 6).Select(i => new ExamPaperItem
        {
            ExamPaperId = de.Id, OrderIndex = i, Type = QuestionType.MultipleChoice,
            Content = "Câu hỏi gốc số " + i,
            OptionsJson = BankRules.SerializeOptions(new[] { "đúng " + i, "sai a", "sai b", "sai c" }),
            CorrectAnswer = "đúng " + i,
            Points = 1
        }).ToList();

        foreach (var ma in ExamPaperMap.Versions(de, cau))
        {
            var ban = ExamPrintModel.Build(de, cau, ma);
            Assert.Equal(6, ban.Questions.Count);
            Assert.Equal(Enumerable.Range(1, 6), ban.Questions.Select(q => q.Number));

            foreach (var q in ban.Questions)
            {
                // Chữ cái trong bảng đáp án phải trỏ đúng phương án có nội dung "đúng …" SAU khi trộn.
                var theoChuCai = q.Options.Single(o => o.Letter.ToString() == q.AnswerLabel);
                Assert.StartsWith("đúng ", theoChuCai.Text);
                Assert.Equal(0, theoChuCai.OriginalIndex);
                Assert.Equal(new[] { 'A', 'B', 'C', 'D' }, q.Options.Select(o => o.Letter));
            }
        }
    }

    [Fact]
    public void DienKhuyet_KhongCoPhuongAn_DapAnInNguyenVan()
    {
        var de = new ExamPaper { Title = "Kiểm tra", Seed = 1, VersionCount = 1 };
        var cau = new List<ExamPaperItem>
        {
            new() { ExamPaperId = de.Id, OrderIndex = 0, Type = QuestionType.FillInBlank, Content = "Giao thức có kết nối là ___.", CorrectAnswer = "TCP|Transmission Control Protocol" }
        };
        var ban = ExamPrintModel.Build(de, cau, ExamPaperMap.VersionOf(de, cau, 0));
        Assert.Empty(ban.Questions[0].Options);
        Assert.Contains("TCP", ban.Questions[0].AnswerLabel);
    }

    [Fact]
    public void ChamBaiLamTheoMaDe_KhongPhuThuocMaDe()
    {
        var de = new ExamPaper { Title = "Giữa kỳ", Seed = 77, VersionCount = 3 };
        var cau = Enumerable.Range(0, 5).Select(i => new ExamPaperItem
        {
            ExamPaperId = de.Id, OrderIndex = i, Type = QuestionType.MultipleChoice, Content = "Câu hỏi gốc số " + i,
            OptionsJson = BankRules.SerializeOptions(new[] { "sai a", "đúng", "sai b", "sai c" }), CorrectAnswer = "đúng", Points = 1
        }).ToList();
        var khoa = ExamPaperMap.GradingKey(cau);

        foreach (var ma in ExamPaperMap.Versions(de, cau))
        {
            // Người thi nhìn bảng đáp án của mã mình, bấm đúng chữ cái đó ở mọi câu ⇒ phải được 10.
            var ban = ExamPrintModel.Build(de, cau, ma);
            var baiLam = ban.Questions.ToDictionary(q => q.ItemId, q => q.Options.Single(o => o.Letter.ToString() == q.AnswerLabel).OriginalIndex.ToString());
            Assert.Equal(10.0, ExamGrading.Grade(khoa, baiLam).Score, 2);
        }
    }

    [Theory]
    [InlineData(1, 40, 0.25)]
    [InlineData(2, 10, 2.0)]
    [InlineData(1, 0, 0.0)]
    public void DiemMoiCau_QuyVeThangMuoi(double diem, double tong, double mongDoi)
        => Assert.Equal(mongDoi, ExamPrintModel.PointsOnScale(diem, tong), 2);
}

// 🆕 (2026-10-08, đợt 24 — soát lỗi) Test cho các lỗi tìm ra ở vòng soát độc lập. Mỗi test ghi rõ lỗi cũ.
public class ExamReviewFixTests
{
    private static readonly Guid[] Ma = Enumerable.Range(0, 8).Select(i => new Guid(i + 1, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0)).ToArray();

    private static List<ExamShuffler.ItemShape> De(int soCau)
        => Enumerable.Range(0, soCau).Select(i => new ExamShuffler.ItemShape(Ma[i], 4, true)).ToList();

    // Lỗi cũ: đề 4 câu (đúng 24 hoán vị) xin 24 mã — chỉ "trộn lại 31 lần" thì khoảng 1/3 hạt giống ra hai mã trùng.
    [Theory]
    [InlineData(4, 24)]
    [InlineData(4, 20)]
    [InlineData(3, 6)]
    [InlineData(5, 24)]
    public void DeNganXinNhieuMa_VanKhongTrungThuTuCau(int soCau, int soMa)
    {
        for (long hatGiong = 0; hatGiong < 200; hatGiong++)
        {
            var thuTu = ExamShuffler.BuildAll(De(soCau), hatGiong, soMa, true, true)
                .Select(v => string.Join(",", v.Items.Select(x => x.ItemId))).ToList();
            Assert.Equal(soMa, thuTu.Distinct().Count());
        }
    }

    [Fact]
    public void HoanViKeTiep_DiHet24HoanViRoiQuayVeDau()
    {
        var a = new List<int> { 0, 1, 2, 3 };
        var thay = new HashSet<string>();
        for (var i = 0; i < 24; i++) { thay.Add(string.Join(",", a)); ExamShuffler.NextPermutation(a); }
        Assert.Equal(24, thay.Count);
        Assert.Equal(new[] { 0, 1, 2, 3 }, a);

        var mot = new List<int> { 7 };
        ExamShuffler.NextPermutation(mot);          // một phần tử, danh sách rỗng: không nổ
        ExamShuffler.NextPermutation(new List<int>());
        Assert.Equal(new[] { 7 }, mot);
    }

    // Lỗi cũ: AnswerMatcher.Normalize bỏ hẳn ký hiệu ⇒ các cặp dưới đây "trùng nhau".
    [Theory]
    [InlineData("C", "C++")]
    [InlineData("C++", "C#")]
    [InlineData("x > 0", "x < 0")]
    [InlineData("i++", "++i")]
    [InlineData("10.5", "105")]
    [InlineData("-5", "5")]
    [InlineData(".NET", "NET")]
    [InlineData("?", "!")]
    [InlineData("Chương 1.1", "Chương 11")]
    [InlineData("x ≠ 0", "x = 0")]     // "≠" tách FormD ra "=" + gạch tổ hợp: gạch trên KÝ HIỆU phải được giữ
    [InlineData("a ∉ S", "a ∈ S")]
    public void KhoaPhanBiet_KyHieuLamNenKhacBiet(string a, string b)
        => Assert.NotEqual(BankRules.DistinctKey(a), BankRules.DistinctKey(b));

    [Theory]
    [InlineData("TCP", "tcp")]
    [InlineData("TCP.", "TCP")]
    [InlineData("Định tuyến", "  dinh   TUYEN ")]
    [InlineData("TCP là gì?", "  tcp la gi  ")]
    [InlineData("ĐÚNG", "dung")]
    public void KhoaPhanBiet_BoDau_HoaThuong_KhoangTrang_DauCauCuoi(string a, string b)
        => Assert.Equal(BankRules.DistinctKey(a), BankRules.DistinctKey(b));

    [Fact]
    public void PhuongAnChiKhacDauCauCuoi_VanHopLe_NhungChuDeVaCauTrungThiVanGop()
    {
        var kq = BankRules.Validate(new BankRules.Draft(QuestionType.MultipleChoice, "Kiểu nào trong C# nhận được giá trị null?", new[] { "int", "int?", "bool", "char" }, "int?", "C#", 1, null, false));
        Assert.True(kq.IsValid);
        Assert.Equal("int?", kq.Value!.CorrectAnswer);

        Assert.NotEqual(BankRules.DistinctKey("5", false), BankRules.DistinctKey("5!", false));
        Assert.Equal(BankRules.DistinctKey("TCP là gì?"), BankRules.DistinctKey("TCP là gì"));
    }

    [Fact]
    public void CauHoiLapTrinh_PhuongAnChiKhacKyHieu_VanHopLe()
    {
        var kq = BankRules.Validate(new BankRules.Draft(QuestionType.MultipleChoice, "Ngôn ngữ nào có con trỏ và lớp nhưng không có bộ gom rác?", new[] { "C", "C++", "C#", "Java" }, "C++", "Ngôn ngữ", 1, null, false));
        Assert.True(kq.IsValid);
        Assert.Equal("C++", kq.Value!.CorrectAnswer);

        Assert.NotEqual(BankRules.TopicKey("C"), BankRules.TopicKey("C++"));
        Assert.NotEqual(BankRules.DuplicateKey(QuestionType.MultipleChoice, "5 + 3 = ?"), BankRules.DuplicateKey(QuestionType.MultipleChoice, "5 - 3 = ?"));
    }

    [Fact]
    public void NhapTuQuiz_CauDungSaiCoNhan_VanNhanRaDapAn()
    {
        var q = new Question { Type = QuestionType.TrueFalse, Content = "TCP là giao thức hướng kết nối.", OptionsJson = "[\"A. Đúng\",\"B. Sai\"]", CorrectAnswer = "A. Đúng", DifficultyLevel = 1 };
        var kq = BankRules.Validate(BankRules.FromQuizQuestion(q));
        Assert.True(kq.IsValid);
        Assert.Equal(BankRules.TrueText, kq.Value!.CorrectAnswer);
    }

    private static readonly Guid A = Guid.NewGuid(), B = Guid.NewGuid(), C = Guid.NewGuid();

    private static readonly List<ExamGrading.KeyItem> Khoa = new()
    {
        new(A, QuestionType.MultipleChoice, new[] { "TCP", "UDP", "ICMP", "ARP" }, "TCP", 1),
        new(B, QuestionType.TrueFalse, new[] { BankRules.TrueText, BankRules.FalseText }, BankRules.FalseText, 1),
        new(C, QuestionType.FillInBlank, Array.Empty<string>(), "TCP", 1)
    };

    // Mã đề này in phương án của câu A theo thứ tự gốc 2,0,3,1 ⇒ ô A trên màn hình là phương án gốc số 2.
    private static readonly Dictionary<Guid, int[]> ThuTu = new() { [A] = new[] { 2, 0, 3, 1 }, [B] = new[] { 0, 1 } };

    [Fact]
    public void ViTriHienThi_DoiVeChiSoGoc()
    {
        var kq = ExamGrading.FromDisplayed(new Dictionary<Guid, string> { [A] = "1", [B] = "1", [C] = " tcp " }, Khoa, ThuTu);
        Assert.Equal("0", kq[A]);        // vị trí 1 (ô B) = phương án gốc 0 = "TCP" = đáp án
        Assert.Equal("1", kq[B]);
        Assert.Equal(" tcp ", kq[C]);    // điền khuyết đi nguyên; Sanitize mới là chỗ cắt gọn
        Assert.Equal(10.0, ExamGrading.Grade(Khoa, ExamGrading.Sanitize(kq, Khoa)).Score, 2);
    }

    // Lỗi cũ: giá trị hỏng gửi lên ĐÈ câu đã lưu rồi bị Sanitize xoá ⇒ mất câu trả lời hợp lệ.
    [Theory]
    [InlineData("9")]
    [InlineData("2.0")]
    [InlineData(" 2")]
    [InlineData("-1")]
    [InlineData("abc")]
    public void GiaTriHong_BiBo_KhongDeMatCauDaLuu(string hong)
    {
        var guiLen = ExamGrading.FromDisplayed(new Dictionary<Guid, string> { [A] = hong }, Khoa, ThuTu);
        Assert.Empty(guiLen);
        var gop = ExamGrading.Merge(new Dictionary<Guid, string> { [A] = "0" }, guiLen);
        Assert.Equal("0", gop[A]);
    }

    [Fact]
    public void GiaTriRong_DuocGiu_DeXoaCauTraLoi_VaCauLaBiBo()
    {
        var guiLen = ExamGrading.FromDisplayed(new Dictionary<Guid, string> { [C] = "  ", [Guid.NewGuid()] = "0" }, Khoa, ThuTu);
        Assert.Single(guiLen);
        Assert.Equal(string.Empty, guiLen[C]);
        Assert.DoesNotContain(C, ExamGrading.Merge(new Dictionary<Guid, string> { [C] = "cu" }, guiLen).Keys);
        Assert.Empty(ExamGrading.FromDisplayed(null, Khoa, ThuTu));
    }

    [Fact]
    public void KhuHoi_ChonPhuongAnGocO_BatKyMaDeNao_ThiLuuDungPhuongAnDo()
    {
        var hinh = De(8);
        var khoa = hinh.Select(h => new ExamGrading.KeyItem(h.Id, QuestionType.MultipleChoice, new[] { "a", "b", "c", "d" }, "a", 1)).ToList();
        foreach (var maDe in ExamShuffler.BuildAll(hinh, 20261008, 6, true, true))
        {
            var thuTu = ExamPaperMap.OptionOrders(maDe);
            foreach (var cau in maDe.Items)
                for (var goc = 0; goc < 4; goc++)
                {
                    var viTri = ExamShuffler.PositionOf(cau, goc).ToString();
                    var kq = ExamGrading.FromDisplayed(new Dictionary<Guid, string> { [cau.ItemId] = viTri }, khoa, thuTu);
                    Assert.Equal(goc.ToString(), kq[cau.ItemId]);
                }
        }
    }

    [Theory]
    [InlineData(2.5, 2.5)]
    [InlineData(0, 1)]
    [InlineData(-3, 1)]
    [InlineData(double.NaN, 1)]
    [InlineData(double.PositiveInfinity, 1)]
    public void DiemMoiCau_MotHamChoChamVaIn(double diem, double mongDoi)
        => Assert.Equal(mongDoi, ExamGrading.EffectivePoints(diem));

    [Fact]
    public void PhoDiem_BoQuaDiemKhongHuuHan()
    {
        var cot = ItemAnalysis.Histogram(new[] { double.NaN, 5.0, double.PositiveInfinity, 10.0 });
        Assert.Equal(2, cot.Sum());
        Assert.Equal(1, cot[5]);
        Assert.Equal(1, cot[9]);
    }
}
