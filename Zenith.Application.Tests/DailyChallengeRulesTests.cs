using Xunit;
using Zenith.Application.Features.Quizzes;
using Zenith.Domain.Entities;

namespace Zenith.Application.Tests;

/// <summary>
/// 🆕 (2026-08-29) Test cho luật "Thử thách hằng ngày" (F-LH-13).
/// Toàn bộ luật nằm trong hàm thuần nên test được trực tiếp, không cần DB.
/// </summary>
public class DailyChallengeRulesTests
{
    // ── Đánh dấu qua UserActivityLog ───────────────────────────────────────

    [Fact]
    public void BuildAction_RoiTryParse_TraLaiDungQuizId()
    {
        var quizId = Guid.NewGuid();

        var action = DailyChallengeRules.BuildAction(quizId);
        var parsed = DailyChallengeRules.TryParseQuizId(action);

        Assert.Equal(quizId, parsed);
    }

    [Theory]
    [InlineData("SubmitQuiz:abc")]
    [InlineData("RagChat:123")]
    [InlineData("DailyChallenge:khong-phai-guid")]
    [InlineData("")]
    [InlineData(null)]
    public void TryParseQuizId_ChuoiKhongHopLe_TraNull(string? action)
    {
        Assert.Null(DailyChallengeRules.TryParseQuizId(action));
    }

    // ── Hiệu lực 24 giờ ────────────────────────────────────────────────────

    [Fact]
    public void ThuThachVuaTao_ConHieuLuc()
    {
        var now = DateTime.UtcNow;
        Assert.True(DailyChallengeRules.IsStillValid(now.AddHours(-2), now));
    }

    [Fact]
    public void ThuThachQua24Gio_HetHieuLuc()
    {
        var now = DateTime.UtcNow;
        Assert.False(DailyChallengeRules.IsStillValid(now.AddHours(-25), now));
    }

    // ── Nhân đôi XP ────────────────────────────────────────────────────────

    [Fact]
    public void ThuThachHoanThanhTruoc12h_DuocNhanDoi()
    {
        var sang9h = new DateTime(2026, 8, 29, 9, 30, 0);
        Assert.True(DailyChallengeRules.QualifiesForDoubleXp(true, sang9h));
    }

    [Fact]
    public void ThuThachHoanThanhSau12h_KHONGNhanDoi()
    {
        var chieu2h = new DateTime(2026, 8, 29, 14, 0, 0);
        Assert.False(DailyChallengeRules.QualifiesForDoubleXp(true, chieu2h));
    }

    [Fact]
    public void QuizThuong_KhongBaoGioNhanDoiDuDangSangSom()
    {
        var sang9h = new DateTime(2026, 8, 29, 9, 30, 0);
        Assert.False(DailyChallengeRules.QualifiesForDoubleXp(false, sang9h));
    }

    [Fact]
    public void DungMoc12hTron_KHONGNhanDoi()
    {
        // Biên: "trước 12h" nghĩa là 11:59 được, 12:00 thì không
        Assert.True(DailyChallengeRules.QualifiesForDoubleXp(true, new DateTime(2026, 8, 29, 11, 59, 0)));
        Assert.False(DailyChallengeRules.QualifiesForDoubleXp(true, new DateTime(2026, 8, 29, 12, 0, 0)));
    }

    // ── Chọn câu hỏi ───────────────────────────────────────────────────────

    private static Question Q(string topic, int index) => new()
    {
        Content       = $"{topic} câu {index}",
        Topic         = topic,
        OptionsJson   = "[\"A\",\"B\"]",
        CorrectAnswer = "A"
    };

    [Fact]
    public void PickQuestions_KhoRong_TraDanhSachRong()
    {
        var picked = DailyChallengeRules.PickQuestions(
            new List<Question>(), new Dictionary<string, double>(), new Random(1));

        Assert.Empty(picked);
    }

    [Fact]
    public void PickQuestions_LayDungSoCauTheoSRS()
    {
        var pool = Enumerable.Range(1, 30).Select(i => Q("Mạng", i)).ToList();

        var picked = DailyChallengeRules.PickQuestions(
            pool, new Dictionary<string, double>(), new Random(1));

        Assert.Equal(DailyChallengeRules.QuestionCount, picked.Count);
    }

    [Fact]
    public void PickQuestions_KhoItHonSoCanThiLayHet_KhongNemLoi()
    {
        var pool = new List<Question> { Q("Mạng", 1), Q("Mạng", 2) };

        var picked = DailyChallengeRules.PickQuestions(
            pool, new Dictionary<string, double>(), new Random(1));

        Assert.Equal(2, picked.Count);
    }

    [Fact]
    public void PickQuestions_UuTienChuDeDangYeu()
    {
        var pool = new List<Question>
        {
            Q("Giỏi", 1), Q("Giỏi", 2), Q("Giỏi", 3), Q("Giỏi", 4),
            Q("Yếu",  1), Q("Yếu",  2), Q("Yếu",  3), Q("Yếu",  4)
        };
        var accuracy = new Dictionary<string, double> { ["Giỏi"] = 95d, ["Yếu"] = 20d };

        var picked = DailyChallengeRules.PickQuestions(pool, accuracy, new Random(1));

        // 🔧 (2026-09-01) SỬA KỲ VỌNG SAI CỦA CHÍNH TEST NÀY.
        //
        // Bản cũ viết Assert.Equal(2, …) và đỏ khi chạy thật — nhưng MÃ MỚI ĐÚNG, test sai.
        // PickQuestions chạy hai vòng có chủ ý (xem DailyChallengeRules): vòng 1 tôn trọng hạn
        // mức 2 câu/chủ đề, vòng 2 nới hạn mức để lấp cho đủ 5 câu khi người học chưa có đủ
        // nhiều chủ đề. Ở đây kho chỉ có 2 chủ đề nên vòng 1 chỉ ra 4 câu (2+2), vòng 2 phải
        // lấy thêm 1 câu nữa — và nó lấy từ chủ đề YẾU vì danh sách đã sắp theo độ chính xác
        // tăng dần. Kết quả 3 "Yếu" + 2 "Giỏi" chính là hành vi mong muốn, không phải lỗi.
        //
        // Kỳ vọng đúng phải nói lên ĐIỀU TEST NÀY MUỐN CHỨNG MINH — là chủ đề yếu được ưu tiên:
        var soYeu = picked.Count(q => q.Topic == "Yếu");
        var soGioi = picked.Count(q => q.Topic == "Giỏi");

        Assert.Equal(DailyChallengeRules.QuestionCount, picked.Count);
        Assert.True(soYeu >= 2, $"Chủ đề yếu phải được lấy ít nhất đủ hạn mức 2 câu, đang có {soYeu}");
        Assert.True(soYeu > soGioi,
            $"Chủ đề yếu phải được lấy NHIỀU HƠN chủ đề đã giỏi (yếu={soYeu}, giỏi={soGioi})");
    }

    [Fact]
    public void PickQuestions_ItChuDeQua_ThiNoiHanMucDeLapChoDuSoCau()
    {
        // Khoá lại vòng 2 của thuật toán. Không có nó, người học mới dùng — mới có 1–2 chủ đề —
        // sẽ nhận thử thách chỉ 2 hoặc 4 câu thay vì 5, mà không có lỗi nào báo ra.
        var pool = Enumerable.Range(1, 10).Select(i => Q("Mạng", i)).ToList();

        var picked = DailyChallengeRules.PickQuestions(
            pool, new Dictionary<string, double>(), new Random(1));

        Assert.Equal(DailyChallengeRules.QuestionCount, picked.Count);
        Assert.Equal(DailyChallengeRules.QuestionCount, picked.Count(q => q.Topic == "Mạng"));
    }

    [Fact]
    public void PickQuestions_KhongDonHetVaoMotChuDeKhiCoNhieuLuaChon()
    {
        var pool = new List<Question>
        {
            Q("A", 1), Q("A", 2), Q("A", 3), Q("A", 4), Q("A", 5),
            Q("B", 1), Q("B", 2), Q("B", 3),
            Q("C", 1), Q("C", 2), Q("C", 3)
        };

        var picked = DailyChallengeRules.PickQuestions(
            pool, new Dictionary<string, double>(), new Random(7));

        // Có đủ chủ đề khác để lấy thì mỗi chủ đề tối đa 2 câu
        foreach (var group in picked.GroupBy(q => q.Topic))
            Assert.True(group.Count() <= 2, $"Chủ đề {group.Key} bị lấy {group.Count()} câu, quá hạn mức 2");
    }

    [Fact]
    public void PickQuestions_KhongTraCauTrungNhau()
    {
        var pool = Enumerable.Range(1, 10).Select(i => Q("Mạng", i)).ToList();

        var picked = DailyChallengeRules.PickQuestions(
            pool, new Dictionary<string, double>(), new Random(3));

        Assert.Equal(picked.Count, picked.Select(q => q.Id).Distinct().Count());
    }

    [Fact]
    public void BuildTitle_ChuaNgayThang()
    {
        var title = DailyChallengeRules.BuildTitle(new DateTime(2026, 8, 29));

        Assert.Contains("29/08", title);
    }
}
