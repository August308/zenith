using Zenith.Domain.Common;
using Zenith.Domain.Enums;

namespace Zenith.Domain.Entities;

/// <summary>
/// Snapshot phân tích điểm yếu học tập tại một thời điểm.
/// ♻️ EduRAG: StudentWeaknessSnapshot → WeaknessSnapshot.
///            Giữ: WeakTopicsJson, TopicScoresJson, RiskScore, RiskLevel.
/// 🆕 Zenith: SuggestionsJson (top 2 suggestions text với emoji).
///            PatternsDetectedJson (list các pattern đã fire).
/// Dùng bởi WeaknessAnalysisService sau khi chạy 8 detection patterns.
/// </summary>
public class WeaknessSnapshot : BaseEntity
{
    public Guid UserId { get; set; }
    public DateTime SnapshotDate { get; set; } = DateTime.UtcNow;

    // ♻️ EduRAG fields
    public string? WeakTopicsJson { get; set; }                      // [{"topic":"...","accuracyPct":35},...]
    public string? TopicScoresJson { get; set; }                     // {"Mạng máy tính":72,"OOP":45,...}
    public double RiskScore { get; set; }                            // 0–100 ♻️ EduRAG RiskScore
    public RiskLevel RiskLevel { get; set; }                        // ♻️ EduRAG RiskLevel

    // 🆕 Zenith fields
    public string? SuggestionsJson { get; set; }                    // Top 2 suggestions với emoji + action text
    public string? PatternsDetectedJson { get; set; }               // ["IsSuspectedGuessing","IsPlateauing",...]

    /// <summary>
    /// 🆕 (2026-09-20, đợt 17) THANG ĐO của các con số trong TopicScoresJson/WeakTopicsJson.
    ///
    /// Vì sao cần một cột riêng thay vì cứ tin mọi ảnh chụp đều cùng thang: trước đợt 16 ảnh
    /// chụp ghi TỈ LỆ ĐÚNG THÔ; từ đợt 16 ghi tỉ lệ ĐÃ TRỪ MAY RỦI. Hai loại số này nằm lẫn
    /// trong cùng một bảng và không có cách nào nhìn vào JSON mà biết nó thuộc loại nào.
    ///
    /// Triệu chứng nếu bỏ qua: trên trang Phân tích, cùng một chủ đề hiện 45% ở biểu đồ xu
    /// hướng (điểm cũ, thang thô) và 62% ở danh sách chi tiết (thang hiệu chỉnh) — người xem
    /// kết luận phần mềm tính sai. Nặng hơn: đường biểu đồ TỤT DỐC thẳng đứng đúng vào ngày
    /// đổi thang, trông y như người học sa sút thật.
    ///
    /// Đã loại phương án "chờ vài ngày cho ảnh cũ trôi hết": nó chỉ đúng khi dữ liệu chạy
    /// liên tục. Gieo lại dữ liệu trình diễn, hoặc khôi phục một bản sao lưu cũ, là lệch lại
    /// từ đầu — và đúng lúc đang trình bày thì không ai kịp chờ vài ngày.
    ///
    /// 0 = ảnh chụp trước đợt 16 (tỉ lệ thô, KHÔNG so sánh được).
    /// 2 = tỉ lệ đã trừ may rủi + trọng số thời gian (xem MasteryEstimate).
    /// Mặc định 0 để mọi hàng CŨ trong cơ sở dữ liệu tự nhận đúng nhãn mà không cần chạy
    /// lệnh cập nhật nào — chính là điều ta biết chắc về chúng.
    /// </summary>
    public int ScaleVersion { get; set; }

    // Navigation
    public User User { get; set; } = null!;
}
