namespace Zenith.Domain.Enums;

/// <summary>
/// Mức độ rủi ro học tập — kết quả của WeaknessEngine.
/// ♻️ EduRAG: AiPrediction.RiskLevel string → Zenith: enum.
/// Ngưỡng: An toàn < 35, Trung bình 35–64, Cao ≥ 65 (giữ nguyên từ EduRAG).
/// </summary>
public enum RiskLevel
{
    Safe    = 0,   // RiskScore < 35
    Medium  = 1,   // RiskScore 35–64
    High    = 2    // RiskScore ≥ 65
}
