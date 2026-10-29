using Zenith.Domain.Enums;

namespace Zenith.Application.Common.DTOs.Analysis;

/// <summary>
/// 🆕 (2026-09-01) Xu hướng điểm yếu THEO THỜI GIAN.
///
/// ━━ TẠI SAO CÓ TÍNH NĂNG NÀY ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
/// Bảng WeaknessSnapshots đã tồn tại từ đầu, đã có entity, có migration, có repository, và
/// WeaknessSnapshotJob vẫn chạy đều mỗi 2 giờ sáng ghi dữ liệu vào đó. Nhưng KHÔNG CÓ MỘT
/// DÒNG MÃ NÀO đọc nó ra — dữ liệu tích luỹ hằng đêm rồi nằm chết trong DB. Trang Phân tích
/// chỉ cho xem đúng một ảnh chụp HIỆN TẠI.
///
/// Mất mát ở đây không nhỏ: câu hỏi mà người học thực sự quan tâm không phải "hôm nay tôi yếu
/// chỗ nào" mà là "tôi CÓ ĐANG KHÁ LÊN KHÔNG". Rủi ro 62 điểm tự nó vô nghĩa; 62 mà tuần
/// trước là 80 thì là tin tốt, còn 62 mà tuần trước là 40 thì phải cảnh báo. Toàn bộ thông
/// tin để trả lời câu đó đã nằm sẵn trong DB rồi.
/// </summary>
public class WeaknessTrendDto
{
    /// <summary>Các mốc thời gian, sắp TĂNG dần (cũ → mới) để vẽ thẳng lên trục hoành.</summary>
    public List<WeaknessTrendPointDto> Points { get; set; } = new();

    /// <summary>
    /// Các chủ đề xuất hiện ở ÍT NHẤT hai mốc — chỉ những chủ đề này mới vẽ được đường xu
    /// hướng. Chủ đề mới học hôm qua thì một điểm không thành đường.
    /// </summary>
    public List<string> TrackedTopics { get; set; } = new();

    /// <summary>Có đủ dữ liệu để vẽ không (cần tối thiểu 2 mốc).</summary>
    public bool HasEnoughData => Points.Count >= 2;

    /// <summary>
    /// Chênh lệch điểm rủi ro giữa mốc mới nhất và mốc cũ nhất trong khoảng đang xem.
    /// ÂM là tốt (rủi ro giảm) — đây là chỗ dễ đọc nhầm nên view phải diễn giải thành chữ.
    /// </summary>
    public double RiskDelta => HasEnoughData ? Points[^1].RiskScore - Points[0].RiskScore : 0;

    /// <summary>Chủ đề tiến bộ nhiều nhất trong khoảng (tăng % chính xác nhiều nhất).</summary>
    public string? MostImprovedTopic { get; set; }
    public double MostImprovedDelta { get; set; }

    /// <summary>Chủ đề tụt nhiều nhất — cái cần chú ý nhất, kể cả khi tổng thể đang tốt lên.</summary>
    public string? MostDeclinedTopic { get; set; }
    public double MostDeclinedDelta { get; set; }

    /// <summary>
    /// 🆕 (2026-09-20, đợt 17) Số ảnh chụp bị BỎ QUA vì ghi bằng thang đo cũ.
    ///
    /// Vì sao phải kể ra thay vì lặng lẽ bỏ: người dùng biết mình đã học suốt ba tuần, mở biểu
    /// đồ ra chỉ thấy bốn ngày thì kết luận phần mềm mất dữ liệu. Một dòng "6 mốc cũ không hiện
    /// vì được tính theo cách cũ" biến một lỗi có vẻ nghiêm trọng thành một ghi chú bình thường
    /// — và là câu trả lời sẵn cho câu hỏi của hội đồng.
    ///
    /// Bằng 0 trong trường hợp thông thường; chỉ khác 0 ở tài khoản có dữ liệu từ trước đợt 16.
    /// </summary>
    public int SkippedLegacyPoints { get; set; }

    /// <summary>Có mốc cũ bị bỏ không — để view quyết định có hiện dòng ghi chú hay không.</summary>
    public bool HasLegacyGap => SkippedLegacyPoints > 0;
}

public class WeaknessTrendPointDto
{
    public DateTime Date { get; set; }
    public double RiskScore { get; set; }
    public RiskLevel RiskLevel { get; set; }

    /// <summary>% chính xác theo từng chủ đề tại mốc này.</summary>
    public Dictionary<string, double> TopicScores { get; set; } = new();

    /// <summary>Các pattern đã kích hoạt tại mốc này — hiện thành chấm chú thích trên biểu đồ.</summary>
    public List<string> Patterns { get; set; } = new();
}
