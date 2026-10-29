using Xunit;
using Zenith.Application.Common;
using Zenith.Application.Features.Chat;
using Zenith.Application.Features.Evaluation;

namespace Zenith.Application.Tests;

/// <summary>
/// 🆕 (2026-10-07, đợt 23) Test cho BỘ ĐÁNH GIÁ RAG: độ đo, luật loại trừ khi dựng báo cáo,
/// chọn đoạn và đọc JSON khi sinh câu hỏi, và bảng số hiệu năng.
///
/// Những con số do các lớp này tính ra sẽ đi thẳng vào báo cáo đồ án — sai một phép chia ở đây
/// là sai một bảng trong chương thực nghiệm mà không lỗi biên dịch nào báo.
/// </summary>
public class RagEvalMetricsTests
{
    [Theory]
    [InlineData(new[] { 7, 3, 9 }, 7, 1)]
    [InlineData(new[] { 7, 3, 9 }, 9, 3)]
    [InlineData(new[] { 7, 3, 9 }, 4, 0)]     // 4 kề 3 nhưng khớp CHẶT thì không tính
    [InlineData(new int[0], 4, 0)]
    public void HangCuaDoanDung_KhopChat(int[] ranked, int expected, int hang)
        => Assert.Equal(hang, RagEvalMetrics.RankOf(ranked, expected));

    [Fact]
    public void HangCuaDoanDung_NoiLong_TinhDoanKe()
    {
        // Đoạn chồng nhau 50 token: tìm ra đoạn 12 khi nhãn là 11 không phải là tìm sai.
        Assert.Equal(2, RagEvalMetrics.RankOf(new[] { 30, 12, 11 }, 11, lenient: true));
        Assert.Equal(3, RagEvalMetrics.RankOf(new[] { 30, 12, 11 }, 11, lenient: false));
        // Lệch HAI đoạn thì nới lỏng cũng không tính.
        Assert.Equal(0, RagEvalMetrics.RankOf(new[] { 13 }, 11, lenient: true));
    }

    [Fact]
    public void HangCuaDoanDung_DanhSachNull_KhongNem()
        => Assert.Equal(0, RagEvalMetrics.RankOf(null, 3));

    [Theory]
    [InlineData(1, 1.0)]
    [InlineData(2, 0.5)]
    [InlineData(5, 0.2)]
    [InlineData(0, 0.0)]      // trượt
    [InlineData(6, 0.0)]      // nằm ngoài k = 5
    public void NghichDaoHang(int hang, double mongDoi)
        => Assert.Equal(mongDoi, RagEvalMetrics.ReciprocalRank(hang), 6);

    [Fact]
    public void TongHop_BonCauTinhTay()
    {
        // Hạng: 1, 3, trượt, 5  ⇒ R@1 = 1/4, R@3 = 2/4, R@5 = 3/4, MRR = (1 + 1/3 + 0 + 1/5)/4
        var ds = new[]
        {
            new RagEvalMetrics.Outcome(10, new[] { 10, 2, 3 }, 100),
            new RagEvalMetrics.Outcome(20, new[] { 1, 2, 20 }, 200),
            new RagEvalMetrics.Outcome(30, new[] { 1, 2, 3, 4, 5 }, 300),
            new RagEvalMetrics.Outcome(40, new[] { 1, 2, 3, 4, 40 }, 400)
        };

        var s = RagEvalMetrics.Summarize(ds);

        Assert.Equal(4, s.Count);
        Assert.Equal(0.25, s.RecallAt1, 4);
        Assert.Equal(0.50, s.RecallAt3, 4);
        Assert.Equal(0.75, s.RecallAt5, 4);
        Assert.Equal((1 + 1.0 / 3 + 0 + 0.2) / 4, s.Mrr, 4);
        Assert.Equal(200, s.LatencyP50Ms);
        Assert.Equal(400, s.LatencyP95Ms);
        Assert.Equal(250, s.LatencyMeanMs, 1);
    }

    [Fact]
    public void TongHop_NoiLong_KhongBaoGioThapHonKhopChat()
    {
        var ds = new[]
        {
            new RagEvalMetrics.Outcome(10, new[] { 11, 2, 3 }, 1),   // chặt: trượt · nới lỏng: hạng 1
            new RagEvalMetrics.Outcome(20, new[] { 20 }, 1)
        };
        var s = RagEvalMetrics.Summarize(ds);

        Assert.Equal(0.5, s.RecallAt5, 4);
        Assert.Equal(1.0, s.LenientRecallAt5, 4);
        Assert.True(s.LenientMrr >= s.Mrr);
    }

    [Fact]
    public void TongHop_Rong_TraToanKhong_KhongChiaChoKhong()
    {
        var s = RagEvalMetrics.Summarize(Array.Empty<RagEvalMetrics.Outcome>());
        Assert.Equal(0, s.Count);
        Assert.Equal(0, s.RecallAt5);
        Assert.Equal(0, s.Mrr);
    }

    [Fact]
    public void K_KhopSoDoanDuaVaoPrompt()
    {
        // Recall@5 chỉ có nghĩa "đoạn đúng có vào prompt không" khi K đúng bằng số đoạn hệ thống
        // đưa vào prompt. Đổi một bên mà quên bên kia thì bảng số vẫn đẹp nhưng đo sai thứ.
        Assert.Equal(RagRetrievalService.FinalChunkCount, RagEvalMetrics.K);
    }
}

public class RagEvalReportTests
{
    private static RagEvalReport.QuestionRow Dong(int expected, int[] v, int[] h, int[] r, bool rerankRan = true, bool usable = true)
        => new()
        {
            Question = "q" + expected, Expected = expected,
            Vector = v.ToList(), Hybrid = h.ToList(), Rerank = r.ToList(),
            VectorMs = 100, HybridMs = 150, RerankMs = 400, RerankRan = rerankRan, Usable = usable
        };

    [Fact]
    public void CauKhongEmbedDuoc_BiLoaiKhoiCaBaCot()
    {
        var bc = RagEvalReport.Build(new[]
        {
            Dong(1, new[] { 1 }, new[] { 1 }, new[] { 1 }),
            Dong(2, new int[0], new[] { 2 }, new[] { 2 }, usable: false)
        }, rerankEnabled: true);

        // Nếu câu thứ hai vẫn được tính cho cột "lai" thì ba cột đo trên ba tập câu hỏi khác nhau.
        Assert.Equal(1, bc.Vector.Count);
        Assert.Equal(1, bc.Hybrid.Count);
        Assert.Equal(1, bc.Rerank.Count);
        Assert.Equal(1, bc.Skipped);
        Assert.Equal(2, bc.Questions.Count);   // vẫn hiện trong bảng từng câu, có ghi chú
    }

    [Fact]
    public void CauKhongXepHangLaiDuoc_ChiBiLoaiKhoiCotThuBa()
    {
        var bc = RagEvalReport.Build(new[]
        {
            Dong(1, new[] { 1 }, new[] { 1 }, new[] { 1 }),
            Dong(2, new[] { 2 }, new[] { 2 }, new[] { 2 }, rerankRan: false)
        }, rerankEnabled: true);

        Assert.Equal(2, bc.Vector.Count);
        Assert.Equal(2, bc.Hybrid.Count);
        Assert.Equal(1, bc.Rerank.Count);
        Assert.Equal(1, bc.RerankSkipped);
        Assert.Equal(0, bc.Skipped);
    }

    [Fact]
    public void GhiRoiDocLai_GiuNguyenSo()
    {
        var goc = RagEvalReport.Build(new[]
        {
            Dong(5, new[] { 9, 5 }, new[] { 5, 9 }, new[] { 5 }),
            Dong(8, new[] { 1 }, new[] { 8 }, new[] { 8 })
        }, rerankEnabled: true);

        var doc = RagEvalReport.Parse(RagEvalReport.Serialize(goc));

        Assert.NotNull(doc);
        Assert.Equal(goc.Hybrid.RecallAt5, doc!.Hybrid.RecallAt5, 4);
        Assert.Equal(goc.Vector.Mrr, doc.Vector.Mrr, 4);
        Assert.Equal(2, doc.Questions.Count);
        Assert.Equal(new[] { 9, 5 }, doc.Questions[0].Vector);
        Assert.True(doc.RerankEnabled);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("{ hỏng")]
    public void DocJsonHong_TraNull_KhongNem(string? json)
        => Assert.Null(RagEvalReport.Parse(json));

    [Fact]
    public void Csv_CoBangTongVaTungCau()
    {
        var bc = RagEvalReport.Build(new[] { Dong(3, new[] { 3 }, new[] { 3 }, new[] { 3 }) }, true);
        var csv = RagEvalReport.ToCsv(bc);

        Assert.Contains("Recall@5 (%)", csv);
        Assert.Contains("Chỉ vector", csv);
        Assert.Contains("100.0", csv);
        Assert.Contains("q3", csv);
    }
}

public class EvalQuestionGeneratorTests
{
    [Fact]
    public void ChonDoan_RaiDeu_KhongLayDauVaCuoi()
    {
        var ds = EvalQuestionGenerator.PickChunks(Enumerable.Range(0, 100).ToList(), 4);

        Assert.Equal(new[] { 12, 37, 62, 87 }, ds);
    }

    [Fact]
    public void ChonDoan_XinNhieuHonSoCo_TraHet_KhongTrung()
    {
        var ds = EvalQuestionGenerator.PickChunks(new[] { 4, 2, 2, 9 }, 10);
        Assert.Equal(new[] { 2, 4, 9 }, ds);
    }

    [Fact]
    public void ChonDoan_BoQuaDoanDaCoCauHoi()
    {
        var ds = EvalQuestionGenerator.PickChunks(Enumerable.Range(0, 10).ToList(), 10, exclude: new HashSet<int> { 0, 1, 2 });
        Assert.DoesNotContain(1, ds);
        Assert.Equal(7, ds.Count);
    }

    [Fact]
    public void ChonDoan_TaiLap_HaiLanGoiRaCungKetQua()
    {
        var a = EvalQuestionGenerator.PickChunks(Enumerable.Range(0, 57).ToList(), 13);
        var b = EvalQuestionGenerator.PickChunks(Enumerable.Range(0, 57).ToList(), 13);
        Assert.Equal(a, b);
        Assert.Equal(13, a.Count);
    }

    [Fact]
    public void DoanNgan_VaDoanMoTaHinh_KhongDungDeHoi()
    {
        Assert.False(EvalQuestionGenerator.IsEligible("Chương 1"));
        Assert.False(EvalQuestionGenerator.IsEligible(null));
        Assert.False(EvalQuestionGenerator.IsEligible(
            Zenith.Application.Features.Documents.DocumentImageRules.BuildChunkContent(3, new string('a', 400))));
        Assert.True(EvalQuestionGenerator.IsEligible(new string('a', EvalQuestionGenerator.MinChunkChars)));
    }

    [Theory]
    [InlineData(0, EvalQuestionGenerator.MinCount)]
    [InlineData(30, 30)]
    [InlineData(9999, EvalQuestionGenerator.MaxCount)]
    public void SoCau_BiChanTrongKhoang(int xin, int duoc)
        => Assert.Equal(duoc, EvalQuestionGenerator.ClampCount(xin));

    [Fact]
    public void DocJson_BocVoKhoiMa_VaNhanSoDangChuoi()
    {
        var raw = "Đây là kết quả:\n```json\n[{\"doan\": 4, \"cau_hoi\": \"TCP bắt tay mấy bước?\", \"dap_an\": \"Ba bước.\"}," +
                  "{\"doan\": \"7\", \"cau_hoi\": \"UDP có đảm bảo thứ tự không?\", \"dap_an\": \"Không.\"}]\n```";

        var ds = EvalQuestionGenerator.Parse(raw, new HashSet<int> { 4, 7 });

        Assert.Equal(2, ds.Count);
        Assert.Equal(4, ds[0].ChunkIndex);
        Assert.Equal(7, ds[1].ChunkIndex);
        Assert.Equal("Ba bước.", ds[0].Answer);
    }

    [Fact]
    public void DocJson_BoDoanNgoaiLo_BoTrung_BoCauQuaNgan()
    {
        var raw = "[{\"doan\": 99, \"cau_hoi\": \"Câu hỏi về đoạn không gửi?\", \"dap_an\": \"x\"}," +
                  "{\"doan\": 4, \"cau_hoi\": \"Ngắn?\", \"dap_an\": \"x\"}," +
                  "{\"doan\": 4, \"cau_hoi\": \"Câu hỏi đủ dài cho đoạn bốn?\", \"dap_an\": \"x\"}," +
                  "{\"doan\": 4, \"cau_hoi\": \"Câu hỏi thứ hai cho cùng đoạn bốn?\", \"dap_an\": \"x\"}]";

        var ds = EvalQuestionGenerator.Parse(raw, new HashSet<int> { 4 });

        // Câu quá ngắn KHÔNG được chiếm chỗ của đoạn 4: câu hợp lệ đứng sau vẫn phải được nhận.
        Assert.Single(ds);
        Assert.Equal("Câu hỏi đủ dài cho đoạn bốn?", ds[0].Question);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("Xin lỗi, tôi không thể.")]
    [InlineData("[{\"doan\": 1, \"cau_hoi\": ")]
    [InlineData("{\"doan\": 1}")]
    public void DocJson_PhanHoiHong_TraRong_KhongNem(string? raw)
        => Assert.Empty(EvalQuestionGenerator.Parse(raw, new HashSet<int> { 1 }));

    [Fact]
    public void Prompt_CoSoDoan_VaCatDoanQuaDai()
    {
        var p = EvalQuestionGenerator.BuildPrompt(new[] { (12, new string('x', 5000)), (37, "nội dung ngắn") });

        Assert.Contains("=== ĐOẠN 12 ===", p);
        Assert.Contains("=== ĐOẠN 37 ===", p);
        Assert.True(p.Length < 5000, "Đoạn dài phải bị cắt trước khi vào prompt");
    }

    [Theory]
    [InlineData("TCP là gì thế nhỉ?", 3, 10, true)]
    [InlineData("Ngắn?", 3, 10, false)]
    [InlineData("TCP là gì thế nhỉ?", 10, 10, false)]    // đoạn hợp lệ là 0..9
    [InlineData("TCP là gì thế nhỉ?", -1, 10, false)]
    [InlineData("TCP là gì thế nhỉ?", 0, 0, false)]      // tài liệu chưa có đoạn
    public void CauHoiVietTay_KiemDauVao(string cauHoi, int doan, int tongDoan, bool hopLe)
        => Assert.Equal(hopLe, EvalQuestionGenerator.ValidateManual(cauHoi, doan, tongDoan) == null);
}

public class PerfStatsTests
{
    [Theory]
    [InlineData(new[] { 10, 20, 30, 40 }, 50.0, 20)]     // ⌈0.5 × 4⌉ = 2 ⇒ phần tử thứ hai
    [InlineData(new[] { 10, 20, 30, 40 }, 95.0, 40)]
    [InlineData(new[] { 40, 10, 30, 20 }, 50.0, 20)]     // không phụ thuộc thứ tự đưa vào
    [InlineData(new[] { 7 }, 95.0, 7)]
    [InlineData(new[] { 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15, 16, 17, 18, 19, 20 }, 95.0, 19)]
    [InlineData(new int[0], 50.0, 0)]
    public void PhanVi_HangGanNhat(int[] mau, double p, int mongDoi)
        => Assert.Equal(mongDoi, PerfStats.Percentile(mau, p));

    [Fact]
    public void GhiRoiDoc_DemDungSoLanVaSoLanVuotMoc()
    {
        // Tên thao tác riêng cho test này: PerfStats là static, các test khác (và mã thật chạy
        // trong cùng tiến trình test) cũng ghi vào đó.
        var ten = "test-" + Guid.NewGuid();
        PerfStats.Record(ten, 100, 500);
        PerfStats.Record(ten, 900, 500);
        PerfStats.Record(ten, 300, 500);

        var dong = PerfStats.Snapshot().Single(r => r.Operation == ten);

        Assert.Equal(3, dong.Count);
        Assert.Equal(1, dong.OverBudget);
        Assert.Equal(300, dong.P50Ms);
        Assert.Equal(900, dong.MaxMs);
        Assert.Equal(500, dong.BudgetMs);
    }

    [Fact]
    public void ChiGiuSoMauGioiHan_NhungVanDemDuTongSoLan()
    {
        var ten = "test-" + Guid.NewGuid();
        for (var i = 0; i < PerfStats.MaxSamples + 50; i++) PerfStats.Record(ten, 10, 100);

        var dong = PerfStats.Snapshot().Single(r => r.Operation == ten);

        Assert.Equal(PerfStats.MaxSamples, dong.Samples);
        Assert.Equal(PerfStats.MaxSamples + 50, dong.Count);
    }

    [Fact]
    public void PerfTimer_TuGhiVaoBangSo_KeCaKhiKhongCoLogger()
    {
        var ten = "test-" + Guid.NewGuid();
        using (PerfTimer.Start(null, ten, 60000)) { }

        Assert.Contains(PerfStats.Snapshot(), r => r.Operation == ten && r.Count == 1);
    }
}

public class GroundednessStatsTests
{
    private static string BaoCao(params double[] diem)
        => GroundednessAnalyzer.Serialize(GroundednessAnalyzer.Build(
            diem.Select((d, i) => new GroundednessAnalyzer.ScoredClaim("Mệnh đề số " + i + " đủ dài để được tính.", d, 0)).ToList()));

    [Fact]
    public void TrungBinh_TinhTheoCauTraLoi()
    {
        // Câu 1: 2/2 mệnh đề có nguồn = 100%. Câu 2: 0/2 = 0%.
        var s = GroundednessStats.Summarize(new[] { BaoCao(0.9, 0.9), BaoCao(0.01, 0.01) });

        Assert.Equal(2, s.Answers);
        Assert.Equal(4, s.Claims);
        Assert.Equal(50.0, s.MeanPercent, 1);
        Assert.Equal(0.5, s.HighShare, 4);
        Assert.Equal(0.5, s.LowShare, 4);
    }

    [Fact]
    public void BoQuaChuoiNull_Hong_VaBaoCaoKhongCoMenhDe()
    {
        var s = GroundednessStats.Summarize(new[] { null, "", "{hỏng", "{\"percent\":0,\"claims\":[]}", BaoCao(0.9) });

        // Báo cáo rỗng mà tính là 0% sẽ kéo tụt trung bình bằng một câu chưa hề được kiểm.
        Assert.Equal(1, s.Answers);
        Assert.Equal(100.0, s.MeanPercent, 1);
    }

    [Fact]
    public void KhongCoGi_TraToanKhong()
    {
        var s = GroundednessStats.Summarize(Array.Empty<string?>());
        Assert.Equal(0, s.Answers);
        Assert.Equal(0, s.MeanPercent);
    }
}
