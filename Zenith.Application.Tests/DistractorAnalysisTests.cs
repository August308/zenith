using Xunit;
using Zenith.Application.Features.Analysis;

namespace Zenith.Application.Tests;

/// <summary>
/// 🆕 (2026-09-18, đợt 15) Kiểm phân tích phương án nhiễu.
///
/// Điều đáng giá nhất ở đây không phải "đếm đúng" mà là KHÔNG KẾT LUẬN BỪA: một kiểu nhầm chỉ
/// đáng nói khi nó lặp lại VÀ chiếm phần lớn số lần sai của chủ đề đó.
/// </summary>
public class DistractorAnalysisTests
{
    /// <summary>Dựng một lượt làm bài trong đó mọi câu của chủ đề đều chọn cùng một phương án sai.</summary>
    private static Zenith.Domain.Entities.QuizAttempt Luot(string topic, string chon, int soCau)
    {
        var quiz = new Zenith.Domain.Entities.Quiz { Title = "T" };
        var answers = new Dictionary<Guid, string>();
        for (var i = 0; i < soCau; i++)
        {
            var q = new Zenith.Domain.Entities.Question
            {
                QuizId = quiz.Id,
                Type = Zenith.Domain.Enums.QuestionType.MultipleChoice,
                Content = $"Câu về {topic} số {i + 1}",
                OptionsJson = "[\"A. dung\",\"B. sai\",\"C. sai khac\"]",
                CorrectAnswer = "A. dung",
                Topic = topic
            };
            quiz.Questions.Add(q);
            answers[q.Id] = chon;
        }
        return new Zenith.Domain.Entities.QuizAttempt
        {
            QuizId = quiz.Id,
            Quiz = quiz,
            AnswersJson = System.Text.Json.JsonSerializer.Serialize(answers),
            CompletedAt = DateTime.UtcNow
        };
    }

    [Fact]
    public void ChonLapLaiCungMotPhuongAnSai_ThiPhatHienDuoc()
    {
        var kq = DistractorAnalysis.Find(new[] { Luot("Khoá", "B. sai", 4) }, null);

        var p = Assert.Single(kq);
        Assert.Equal("Khoá", p.Topic);
        Assert.Equal("B. sai", p.ChosenAnswer);
        Assert.Equal("A. dung", p.CorrectAnswer);
        Assert.Equal(4, p.Times);
    }

    [Fact]
    public void SaiItLan_ThiKHONG_ketLuan()
    {
        // 2 lần chưa đủ để phân biệt với chọn ngẫu nhiên.
        Assert.Empty(DistractorAnalysis.Find(new[] { Luot("Khoá", "B. sai", 2) }, null));
    }

    [Fact]
    public void SaiTanMac_MoiLanMotKieu_ThiKHONG_ketLuan()
    {
        // 6 câu sai nhưng chia đều ba phương án ⇒ không có kiểu nhầm nào nổi bật.
        var luot = new[] { Luot("Khoá", "B. sai", 2), Luot("Khoá", "C. sai khac", 2), Luot("Khoá", "D. khac nua", 2) };
        Assert.Empty(DistractorAnalysis.Find(luot, null));
    }

    [Fact]
    public void CauLamDUNG_KhongBiDemLaKieuNham()
    {
        var kq = DistractorAnalysis.Find(new[] { Luot("Khoá", "A. dung", 5) }, null);
        Assert.Empty(kq);
    }

    [Fact]
    public void DuLieuHong_KhongNem()
    {
        var luot = Luot("Khoá", "B. sai", 4);
        luot.AnswersJson = "{khong-phai-json";
        Assert.Empty(DistractorAnalysis.Find(new[] { luot }, null));
        Assert.Empty(DistractorAnalysis.Find(null, null));
        Assert.Empty(DistractorAnalysis.Find(Array.Empty<Zenith.Domain.Entities.QuizAttempt>(), null));
    }

    [Fact]
    public void TraVeToiDaBaKieu_SapTheoSoLanGiamDan()
    {
        var luot = new[]
        {
            Luot("A", "B. sai", 9), Luot("B", "B. sai", 7),
            Luot("C", "B. sai", 5), Luot("D", "B. sai", 3)
        };
        var kq = DistractorAnalysis.Find(luot, null);

        Assert.Equal(DistractorAnalysis.MaxPatterns, kq.Count);
        for (var i = 1; i < kq.Count; i++)
            Assert.True(kq[i - 1].Times >= kq[i].Times);
    }

    [Fact]
    public void BienTheTenChuDe_DuocGomTruocKhiDem()
    {
        var bang = TopicCanonicalizer.BuildMap(new[] { "Chuẩn hoá", "Chuẩn hoá dữ liệu" });
        var kq = DistractorAnalysis.Find(
            new[] { Luot("Chuẩn hoá", "B. sai", 2), Luot("Chuẩn hoá dữ liệu", "B. sai", 2) }, bang);

        var p = Assert.Single(kq);
        Assert.Equal(4, p.Times);   // gộp lại mới đủ ngưỡng
    }

    [Fact]
    public void LoiNhac_ChuaDuThongTinChoMoHinh_VaEpVeMotDong()
    {
        var kq = DistractorAnalysis.Find(new[] { Luot("Khoá", "B. sai", 4) }, null);
        var prompt = DistractorAnalysis.BuildPrompt(kq);

        Assert.Contains("Khoá", prompt);
        Assert.Contains("B. sai", prompt);
        Assert.Contains("A. dung", prompt);
        Assert.Contains("4 lần", prompt);
    }

    [Fact]
    public void KhongCoKieuNham_ThiLoiNhacRong()
        => Assert.Equal("", DistractorAnalysis.BuildPrompt(new List<DistractorAnalysis.Pattern>()));
}
