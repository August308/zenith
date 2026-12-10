namespace Zenith.Application.Common.DTOs.Analysis;

/// <summary>
/// 🆕 (2026-09-02, đợt 3) KẾ HOẠCH ÔN TẬP — mảnh còn thiếu để khép vòng lặp học tập.
///
/// ━━ VÌ SAO CẦN CÁI NÀY ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
/// Trước đợt này, sáu tính năng của Zenith chạy song song mà KHÔNG nói chuyện với nhau.
/// Trang Phân tích kết luận rất chính xác rằng "bạn yếu chủ đề Giao thức TCP (32%)" — rồi
/// dừng lại ở đó. Người học muốn làm gì với kết luận đó thì phải: tự nhớ tên chủ đề, tự sang
/// tab Quiz, tự chọn tài liệu, tự bấm tạo, và cầu mong mô hình tình cờ sinh ra câu hỏi về
/// đúng chủ đề ấy. Gần như không ai làm chuỗi năm bước đó.
///
/// Hệ quả sâu hơn: vì quiz mới sinh ra mang chủ đề NGẪU NHIÊN, WeaknessEngine không bao giờ
/// đo lại được đúng chủ đề cũ, và biểu đồ xu hướng không thể hiện ra được rằng người học đã
/// khá lên ở chỗ họ từng yếu. Vòng lặp đo → tác động → đo lại bị đứt ngay ở mắt xích giữa.
///
/// Kế hoạch ôn tập nối lại mắt xích đó: từ báo cáo điểm yếu sinh thẳng ra việc phải làm, và
/// việc đó tạo ra nội dung mang ĐÚNG nhãn chủ đề cũ để lần đo sau so sánh được.
/// </summary>
public class StudyPlanDto
{
    /// <summary>Các việc nên làm, đã sắp theo độ ưu tiên giảm dần.</summary>
    public List<StudyPlanItemDto> Items { get; set; } = new();

    /// <summary>
    /// Không có việc nào đáng làm — mọi chủ đề đều vững và mới ôn gần đây. Khác với "chưa đủ
    /// dữ liệu": ở đây hệ thống đã nhìn và kết luận là ổn.
    /// </summary>
    public bool AllTopicsHealthy { get; set; }

    /// <summary>
    /// Số chủ đề đã được xét nhưng bị loại vì dữ liệu quá mỏng (dưới ngưỡng tin cậy). Hiện
    /// ra cho người học biết vì sao chủ đề họ vừa làm sai lại không xuất hiện trong kế hoạch.
    /// </summary>
    public int SkippedThinDataTopics { get; set; }
}

/// <summary>Một việc cụ thể trong kế hoạch ôn tập.</summary>
public class StudyPlanItemDto
{
    public string Topic { get; set; } = string.Empty;
    /// <summary>Tỉ lệ đúng THÔ của các lần đầu gặp câu (đếm tay được: đúng/tổng).</summary>
    public double AccuracyPercent { get; set; }
    /// <summary>
    /// 🆕 (2026-12-10, đợt 51) Mức nắm ƯỚC LƯỢNG (đã trừ phần đoán trúng) — CÙNG con số với radar, "Yếu nhất" và hồ sơ
    /// điểm yếu trên cùng trang. Đợt 19 cho thẻ việc hiện tỉ lệ thô để khớp radar khi radar còn vẽ tỉ lệ thô; đợt 46 đổi
    /// radar sang ước lượng nhưng thẻ việc vẫn hiện số thô ⇒ ảnh web thật: hồ sơ ghi "~0%", thẻ việc ghi "25%" cho cùng
    /// "Truy vấn SQL". Thẻ việc nay hiện con số này, còn số câu đúng/sai đếm tay vẫn ở dòng phụ.
    /// </summary>
    public double EstimatePercent { get; set; }
    public int TotalQuestions { get; set; }
    public int WrongCount { get; set; }

    /// <summary>Điểm ưu tiên 0–100, do StudyPlanBuilder tính. Càng cao càng nên làm trước.</summary>
    public int Priority { get; set; }

    /// <summary>Hành động được đề xuất — quyết định nút bấm nào hiện ra trên giao diện.</summary>
    public StudyActionKind Action { get; set; }

    /// <summary>Câu giải thích VÌ SAO chủ đề này nằm ở đây, viết cho người học đọc.</summary>
    public string Reason { get; set; } = string.Empty;

    /// <summary>
    /// Tài liệu được đoán là nguồn gốc của chủ đề này (tài liệu xuất hiện nhiều nhất trong
    /// các câu hỏi thuộc chủ đề). Null khi không truy được — lúc đó vẫn ôn được, chỉ là phải
    /// tìm trên toàn bộ tài liệu của người dùng.
    /// </summary>
    public Guid? DocumentId { get; set; }
    public string? DocumentTitle { get; set; }

    /// <summary>Chênh lệch % so với lần chụp trước. Null nếu chưa có mốc so sánh.</summary>
    public double? DeltaVsPrevious { get; set; }

    /// <summary>Số ngày kể từ lần cuối làm câu hỏi thuộc chủ đề này. -1 nếu không rõ.</summary>
    public int DaysSinceLastPractice { get; set; } = -1;
}

/// <summary>
/// Bốn hành động, xếp theo THANG ĐỘ SÂU của vấn đề chứ không phải theo sở thích.
/// Xem StudyPlanBuilder.ChooseAction để biết ngưỡng và lý do của từng bậc.
/// </summary>
public enum StudyActionKind
{
    /// <summary>Dưới 40%: chưa có nền, phải quay lại nguồn — đọc lại đoạn tài liệu gốc.</summary>
    DocLaiTaiLieu = 0,

    /// <summary>40–69%: đã hiểu sơ nhưng chưa nhớ chắc — ôn flashcard để găm vào trí nhớ.</summary>
    OnFlashcard = 1,

    /// <summary>70–89%: đã nhớ, cần kiểm chứng và đẩy lên vững — làm một quiz ngắn.</summary>
    LamQuizNgan = 2,

    /// <summary>Từ 90% nhưng lâu chưa đụng tới — ôn nhẹ để chống quên theo thời gian.</summary>
    ChongQuen = 3
}
