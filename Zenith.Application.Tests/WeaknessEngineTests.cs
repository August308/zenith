using Xunit;
using Zenith.Application.Features.Analysis.Queries;
using Zenith.Domain.Enums;

namespace Zenith.Application.Tests;

/// <summary>
/// 🆕 (2026-08-29) Test cho WeaknessEngine — phần kỹ thuật SRS gọi là "nổi bật nhất được kế
/// thừa từ EduRAG" (mục 5.2).
///
/// Test được trực tiếp vì <c>BuildReport</c> là hàm STATIC THUẦN: nhận vào danh sách QuizAttempt,
/// trả ra báo cáo, không chạm DB/mạng/thời gian hệ thống ngoài DateTime.UtcNow. Không cần mock,
/// không cần database in-memory.
/// </summary>
public class WeaknessEngineTests
{
    // ── Trường hợp biên ────────────────────────────────────────────────────

    [Fact]
    public void ChuaLamBaiNao_TraVeBaoCaoRong_KhongNemLoi()
    {
        var report = GetWeaknessReportQueryHandler.BuildReport(new List<Zenith.Domain.Entities.QuizAttempt>());

        Assert.Empty(report.TopicStats);
        Assert.Empty(report.Suggestions);
        Assert.Empty(report.PatternsDetected);
        Assert.Equal(0, report.RiskScore);
        Assert.Equal(RiskLevel.Safe, report.RiskLevel);
    }

    // ── Phân tích theo N chủ đề (nâng cấp chính so với EduRAG) ─────────────

    [Fact]
    public void GomNhomTheoChuDe_TinhDungPhanTramTungChuDe()
    {
        var attempts = TestData.Descending(
            TestData.Attempt(0, new[] { ("Mạng", 1, 4), ("Bảo mật", 3, 4) }));

        var report = GetWeaknessReportQueryHandler.BuildReport(attempts);

        Assert.Equal(2, report.TopicStats.Count);

        var mang = report.TopicStats.Single(t => t.Topic == "Mạng");
        Assert.Equal(4, mang.TotalQuestions);
        Assert.Equal(1, mang.CorrectCount);
        Assert.Equal(25d, mang.AccuracyPercent);

        var baoMat = report.TopicStats.Single(t => t.Topic == "Bảo mật");
        Assert.Equal(75d, baoMat.AccuracyPercent);
    }

    [Fact]
    public void NhieuChuDe_TaoDuSoTrucChoRadarChart()
    {
        // Điểm nâng cấp so với EduRAG: bao nhiêu chủ đề thì bấy nhiêu trục, không cố định 2
        var attempts = TestData.Descending(
            TestData.Attempt(0, new[] { ("A", 1, 2), ("B", 1, 2), ("C", 1, 2), ("D", 1, 2), ("E", 1, 2) }));

        var report = GetWeaknessReportQueryHandler.BuildReport(attempts);

        Assert.Equal(5, report.TopicStats.Count);
    }

    // ── Từng pattern ───────────────────────────────────────────────────────

    [Fact]
    public void IsSuspectedGuessing_HaiBaiGanNhatNhanhVaDiemThap_ThiBat()
    {
        // 🔧 (2026-11-30, đợt 46) CỐ Ý đổi 20 s/30 s → 10 s/12 s cho bài 10 câu.
        // Luật cũ đo "cả bài dưới 45 giây"; luật mới đo từng câu so với THỜI GIAN ĐỌC ĐỀ (tối thiểu 1,5 s/câu — xem
        // LearningEvidence.ReadSecondsOf) rồi kiểm định nhị thức tỉ lệ đúng so với mức chọn ngẫu nhiên. 2–3 giây cho một
        // câu ngắn là ĐỦ thời gian đọc, nên không còn là bằng chứng đoán bừa — đúng là điều đợt 46 muốn: tốc độ một mình
        // không bao giờ đủ để gắn nhãn. 1–1,2 giây/câu và đúng 3/20 (câu hai phương án, may rủi 50%) mới là chữ ký đoán bừa.
        var attempts = TestData.Descending(
            TestData.Attempt(0, "Mạng", 1, 10, timeTakenSeconds: 10),
            TestData.Attempt(1, "Mạng", 2, 10, timeTakenSeconds: 12));

        var report = GetWeaknessReportQueryHandler.BuildReport(attempts);

        Assert.Contains("IsSuspectedGuessing", report.PatternsDetected);
    }

    [Fact]
    public void IsSuspectedGuessing_LamKyNhungDiemThap_ThiKHONGBat()
    {
        // Điểm thấp nhưng dành 10 phút mỗi bài — là học yếu, KHÔNG phải đoán mò.
        // Phân biệt được hai chuyện này chính là giá trị của pattern.
        var attempts = TestData.Descending(
            TestData.Attempt(0, "Mạng", 1, 10, timeTakenSeconds: 600),
            TestData.Attempt(1, "Mạng", 2, 10, timeTakenSeconds: 600));

        var report = GetWeaknessReportQueryHandler.BuildReport(attempts);

        Assert.DoesNotContain("IsSuspectedGuessing", report.PatternsDetected);
    }

    [Fact]
    public void FailStreak_BaBaiLienTiepDuoi50Diem_ThiBat()
    {
        var attempts = TestData.Descending(
            TestData.Attempt(0, "Mạng", 4, 10),
            TestData.Attempt(1, "Mạng", 3, 10),
            TestData.Attempt(2, "Mạng", 4, 10));

        var report = GetWeaknessReportQueryHandler.BuildReport(attempts);

        Assert.Contains("FailStreak", report.PatternsDetected);
    }

    [Fact]
    public void FailStreak_ChiHaiBaiTruot_ThiKHONGBat()
    {
        var attempts = TestData.Descending(
            TestData.Attempt(0, "Mạng", 4, 10),
            TestData.Attempt(1, "Mạng", 3, 10),
            TestData.Attempt(2, "Mạng", 9, 10));   // bài thứ 3 đạt điểm cao

        var report = GetWeaknessReportQueryHandler.BuildReport(attempts);

        Assert.DoesNotContain("FailStreak", report.PatternsDetected);
    }

    [Fact]
    public void VeryWeakTopic_ChuDeDuoi40PhanTram_ThiBat()
    {
        var attempts = TestData.Descending(
            TestData.Attempt(0, new[] { ("Mạng", 1, 10), ("Bảo mật", 9, 10) }));

        var report = GetWeaknessReportQueryHandler.BuildReport(attempts);

        Assert.Contains("VeryWeakTopic", report.PatternsDetected);
    }

    [Fact]
    public void WeakTopic_ChuDeTrongKhoang40Den70_ThiBatMucNheHon()
    {
        var attempts = TestData.Descending(
            TestData.Attempt(0, new[] { ("Mạng", 5, 10), ("Bảo mật", 6, 10) }));

        var report = GetWeaknessReportQueryHandler.BuildReport(attempts);

        Assert.Contains("WeakTopic", report.PatternsDetected);
        Assert.DoesNotContain("VeryWeakTopic", report.PatternsDetected);
    }

    [Fact]
    public void DetectScoreTrend_DiemGiamDan_ThiBat()
    {
        // Cần ít nhất 6 bài: 3 gần nhất so với 3 bài liền trước
        var attempts = TestData.Descending(
            TestData.Attempt(0, "Mạng", 4, 10),
            TestData.Attempt(1, "Mạng", 4, 10),
            TestData.Attempt(2, "Mạng", 5, 10),
            TestData.Attempt(3, "Mạng", 9, 10),
            TestData.Attempt(4, "Mạng", 9, 10),
            TestData.Attempt(5, "Mạng", 10, 10));

        var report = GetWeaknessReportQueryHandler.BuildReport(attempts);

        Assert.Contains("DetectScoreTrend", report.PatternsDetected);
    }

    [Fact]
    public void IsBursting_BonBaiTrongTamGio_ThiBat()
    {
        // 4 bài trong vòng 8 giờ gần nhất (tính theo ngày: 8h ≈ 0.33 ngày)
        var attempts = TestData.Descending(
            TestData.Attempt(0.01, "Mạng", 7, 10),
            TestData.Attempt(0.05, "Mạng", 7, 10),
            TestData.Attempt(0.10, "Mạng", 7, 10),
            TestData.Attempt(0.15, "Mạng", 7, 10));

        var report = GetWeaknessReportQueryHandler.BuildReport(attempts);

        Assert.Contains("IsBursting", report.PatternsDetected);
    }

    [Fact]
    public void ForgottenKnowledge_TungLamTotNhungQuaBayNgay_ThiBat()
    {
        var attempts = TestData.Descending(
            TestData.Attempt(20, "Mạng", 9, 10));   // 20 ngày trước, đạt 90%

        var report = GetWeaknessReportQueryHandler.BuildReport(attempts);

        Assert.Contains("ForgottenKnowledge", report.PatternsDetected);
    }

    [Fact]
    public void TopicImbalance_ChenhLechGiuaChuDeQua30_ThiBat()
    {
        // 🆕 pattern thứ 8, trước 2026-08-29 chưa từng được cài
        var attempts = TestData.Descending(
            TestData.Attempt(0, new[] { ("Mạng", 10, 10), ("Bảo mật", 3, 10) }));

        var report = GetWeaknessReportQueryHandler.BuildReport(attempts);

        Assert.Contains("TopicImbalance", report.PatternsDetected);
    }

    [Fact]
    public void TopicImbalance_CacChuDeDongDeu_ThiKHONGBat()
    {
        var attempts = TestData.Descending(
            TestData.Attempt(0, new[] { ("Mạng", 8, 10), ("Bảo mật", 8, 10) }));

        var report = GetWeaknessReportQueryHandler.BuildReport(attempts);

        Assert.DoesNotContain("TopicImbalance", report.PatternsDetected);
    }

    // ── Điểm rủi ro và gợi ý ───────────────────────────────────────────────

    [Fact]
    public void RiskScore_LuonNamTrongKhoang0Den100()
    {
        // Dựng tình huống xấu nhất có thể để thử xem có tràn quá 100 không
        var attempts = TestData.Descending(
            TestData.Attempt(0.01, new[] { ("Mạng", 0, 10), ("Bảo mật", 10, 10) }, timeTakenSeconds: 10),
            TestData.Attempt(0.05, new[] { ("Mạng", 0, 10) }, timeTakenSeconds: 10),
            TestData.Attempt(0.10, new[] { ("Mạng", 1, 10) }, timeTakenSeconds: 10),
            TestData.Attempt(0.15, new[] { ("Mạng", 1, 10) }, timeTakenSeconds: 10),
            TestData.Attempt(5, new[] { ("Mạng", 10, 10) }),
            TestData.Attempt(6, new[] { ("Mạng", 10, 10) }));

        var report = GetWeaknessReportQueryHandler.BuildReport(attempts);

        Assert.InRange(report.RiskScore, 0, 100);
    }

    [Fact]
    public void RiskLevel_KhopVoiNguongTrongSRS()
    {
        // 🔧 (2026-09-04) VIẾT LẠI — bản cũ là một TAUTOLOGY.
        //
        // Nó tự tính `expected` bằng ĐÚNG biểu thức của BuildReport rồi so với kết quả của
        // BuildReport. Không bao giờ đỏ, kể cả khi ai đó đổi ngưỡng SRS từ 65 xuống 50 — tức
        // là nó không khoá được chính thứ mà tên nó tuyên bố ("khớp ngưỡng trong SRS").
        // Bộ dữ liệu cũ (2 bài 10/10) cũng chỉ chạm được đúng một nhánh: Safe.
        //
        // Nay so với HẰNG SỐ CỨNG lấy từ tài liệu SRS, và dựng dữ liệu cho cả ba mức.

        // ① AN TOÀN — làm đúng hết, không có dấu hiệu bất thường nào.
        var gioi = GetWeaknessReportQueryHandler.BuildReport(TestData.Descending(
            TestData.Attempt(0, "Mạng", 10, 10),
            TestData.Attempt(1, "Mạng", 10, 10)));

        Assert.Equal(RiskLevel.Safe, gioi.RiskLevel);
        Assert.True(gioi.RiskScore < 35, $"điểm rủi ro phải dưới 35, thực tế {gioi.RiskScore}");

        // ② CAO — sai gần hết, làm bài rất nhanh (dấu hiệu làm bừa), VÀ điểm đang tụt dốc.
        //
        // Dựng đủ 6 bài để bật được BỐN dấu hiệu cùng lúc, thay vì chỉ ba:
        //   IsSuspectedGuessing 20 + FailStreak 25 + VeryWeakTopic 20 + DetectScoreTrend 15 = 80.
        //
        // Vì sao không dùng 3 bài như bản nháp: khi đó tổng đúng bằng 65 — CHẠM ĐÚNG BIÊN của
        // ngưỡng High. Chỉ cần một dấu hiệu không bật (ai đó chỉnh ngưỡng thời gian của
        // IsSuspectedGuessing từ 45 xuống 30 chẳng hạn) là test đỏ vì lý do không liên quan
        // tới thứ nó muốn kiểm. Test biên phải là test CỐ Ý, không phải tình cờ.
        var yeu = GetWeaknessReportQueryHandler.BuildReport(TestData.Descending(
            // Ba bài GẦN ĐÂY: gần như sai hết, làm trong 10 giây.
            TestData.Attempt(0, new[] { ("Mạng", 0, 10), ("Bảo mật", 1, 10) }, timeTakenSeconds: 10),
            TestData.Attempt(1, new[] { ("Mạng", 1, 10), ("Bảo mật", 0, 10) }, timeTakenSeconds: 10),
            TestData.Attempt(2, new[] { ("Mạng", 0, 10), ("Bảo mật", 1, 10) }, timeTakenSeconds: 10),
            // Ba bài TRƯỚC ĐÓ: khá hơn hẳn ⇒ tạo ra xu hướng đi xuống rõ rệt.
            TestData.Attempt(10, new[] { ("Mạng", 5, 10), ("Bảo mật", 5, 10) }, timeTakenSeconds: 300),
            TestData.Attempt(11, new[] { ("Mạng", 5, 10), ("Bảo mật", 5, 10) }, timeTakenSeconds: 300),
            TestData.Attempt(12, new[] { ("Mạng", 5, 10), ("Bảo mật", 5, 10) }, timeTakenSeconds: 300)));

        Assert.Equal(RiskLevel.High, yeu.RiskLevel);
        Assert.True(yeu.RiskScore >= 65, $"điểm rủi ro phải từ 65 trở lên, thực tế {yeu.RiskScore}");

        // Khoá luôn BỐN dấu hiệu phải bật — nếu sau này một cái ngừng bật, test chỉ ra ngay
        // cái nào, thay vì chỉ báo "điểm rủi ro thấp hơn mong đợi".
        Assert.Contains("IsSuspectedGuessing", yeu.PatternsDetected);
        Assert.Contains("FailStreak", yeu.PatternsDetected);
        Assert.Contains("VeryWeakTopic", yeu.PatternsDetected);
        Assert.Contains("DetectScoreTrend", yeu.PatternsDetected);

        // ③ Quan hệ THỨ TỰ — người làm tốt phải luôn rủi ro thấp hơn người làm kém. Tính chất
        // này vẫn đúng kể cả khi ai đó chỉnh lại công thức tính điểm, nên nó là lưới an toàn
        // bền hơn hai khẳng định về ngưỡng ở trên.
        Assert.True(gioi.RiskScore < yeu.RiskScore);
    }

    [Fact]
    public void Suggestions_ChiTraToiDaHaiGoiY_TheoDungSRS()
    {
        // Tình huống bật rất nhiều pattern cùng lúc — SRS quy định chỉ hiện top 2
        var attempts = TestData.Descending(
            TestData.Attempt(0.01, new[] { ("Mạng", 0, 10), ("Bảo mật", 10, 10) }, timeTakenSeconds: 10),
            TestData.Attempt(0.05, new[] { ("Mạng", 0, 10) }, timeTakenSeconds: 10),
            TestData.Attempt(0.10, new[] { ("Mạng", 1, 10) }, timeTakenSeconds: 10),
            TestData.Attempt(0.15, new[] { ("Mạng", 1, 10) }, timeTakenSeconds: 10));

        var report = GetWeaknessReportQueryHandler.BuildReport(attempts);

        Assert.True(report.Suggestions.Count <= 2,
            $"Phải tối đa 2 gợi ý nhưng nhận được {report.Suggestions.Count}");
    }

    [Fact]
    public void Suggestions_SapXepTheoDoUuTienGiamDan()
    {
        var attempts = TestData.Descending(
            TestData.Attempt(0.01, new[] { ("Mạng", 0, 10), ("Bảo mật", 10, 10) }, timeTakenSeconds: 10),
            TestData.Attempt(0.05, new[] { ("Mạng", 0, 10) }, timeTakenSeconds: 10),
            TestData.Attempt(0.10, new[] { ("Mạng", 1, 10) }, timeTakenSeconds: 10));

        var report = GetWeaknessReportQueryHandler.BuildReport(attempts);

        for (int i = 1; i < report.Suggestions.Count; i++)
        {
            Assert.True(report.Suggestions[i - 1].Priority >= report.Suggestions[i].Priority,
                "Gợi ý phải được sắp theo Priority giảm dần");
        }
    }

    [Fact]
    public void MoiGoiYDeuCoDuEmojiTieuDeVaHanhDong()
    {
        // SRS: "Suggestions hiển thị emoji + action cụ thể"
        var attempts = TestData.Descending(
            TestData.Attempt(0, new[] { ("Mạng", 1, 10), ("Bảo mật", 9, 10) }));

        var report = GetWeaknessReportQueryHandler.BuildReport(attempts);

        Assert.NotEmpty(report.Suggestions);
        foreach (var s in report.Suggestions)
        {
            Assert.False(string.IsNullOrWhiteSpace(s.Emoji),  "Gợi ý thiếu emoji");
            Assert.False(string.IsNullOrWhiteSpace(s.Title),  "Gợi ý thiếu tiêu đề");
            Assert.False(string.IsNullOrWhiteSpace(s.Action), "Gợi ý thiếu hành động cụ thể");
            Assert.False(string.IsNullOrWhiteSpace(s.PatternName), "Gợi ý thiếu tên pattern");
        }
    }

    // ── Chống dữ liệu bẩn ──────────────────────────────────────────────────

    [Fact]
    public void AnswersJsonHong_KhongLamSapBaoCao()
    {
        // Dữ liệu hỏng ngoài đời là chuyện có thật (bản ghi cũ, lỗi ghi đĩa...).
        // Engine phải coi như không trả lời câu nào, chứ không được ném exception.
        var attempt = TestData.Attempt(0, "Mạng", 5, 10);
        attempt.AnswersJson = "{ đây không phải JSON hợp lệ";

        var report = GetWeaknessReportQueryHandler.BuildReport(new[] { attempt });

        Assert.Single(report.TopicStats);
        Assert.Equal(0, report.TopicStats[0].CorrectCount);   // không đọc được đáp án ⇒ coi như sai hết
    }

    [Fact]
    public void ChuDeDeTrong_DuocGomVaoNhomChung()
    {
        // SRS rủi ro R-10: Gemini có thể không sinh topic → mặc định "Chung", không được để null
        var attempt = TestData.Attempt(0, "", 3, 5);

        var report = GetWeaknessReportQueryHandler.BuildReport(new[] { attempt });

        Assert.Single(report.TopicStats);
        Assert.Equal("Chung", report.TopicStats[0].Topic);
    }
}
