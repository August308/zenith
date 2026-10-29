using Zenith.Domain.Entities;

namespace Zenith.Domain.Interfaces.Repositories;

/// <summary>
/// 🆕 (2026-08-25) Trước đây WeaknessSnapshot có entity + migration + DbSet nhưng KHÔNG có
/// repository nào — không có đường nào lưu/đọc nó qua IUnitOfWork. Cần cho
/// GetWeaknessReportQueryHandler (lưu snapshot mỗi lần phân tích) và WeaknessSnapshotJob
/// (batch job hàng ngày, ♻️ pattern AIRefreshService từ EduRAG).
/// </summary>
public interface IWeaknessSnapshotRepository : IRepository<WeaknessSnapshot>
{
    /// <summary>Snapshot gần nhất của user — dùng để so sánh xu hướng theo thời gian sau này.</summary>
    Task<WeaknessSnapshot?> GetLatestAsync(Guid userId, CancellationToken ct = default);

    /// <summary>
    /// 🆕 (2026-09-01) Lịch sử snapshot trong <paramref name="days"/> ngày gần đây, sắp theo
    /// thời gian TĂNG dần (cũ → mới) để vẽ biểu đồ xu hướng.
    ///
    /// Đây là hàm đọc ĐẦU TIÊN của bảng WeaknessSnapshots ngoài GetLatestAsync — trước nay
    /// bảng này chỉ được ghi vào chứ chưa ai đọc ra để hiển thị (xem WeaknessTrendDto).
    /// </summary>
    Task<IReadOnlyList<WeaknessSnapshot>> GetHistoryAsync(Guid userId, int days, CancellationToken ct = default);

    /// <summary>
    /// 🆕 (2026-09-28, đợt 18) Ảnh chụp mới nhất được ghi TRƯỚC mốc <paramref name="truocUtc"/>.
    ///
    /// ━━ VÌ SAO PHẢI CÓ HÀM RIÊNG, KHÔNG DÙNG GetLatestAsync ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
    /// Kế hoạch ôn tập lấy "kỳ trước" rồi trừ đi tỉ lệ hiện tại để biết người học đang tiến bộ
    /// hay đang tụt. Nhưng trên trang Phân tích, AnalysisController gọi báo cáo điểm yếu TRƯỚC
    /// kế hoạch ôn tập, và báo cáo đó GHI một ảnh chụp mới nếu đã quá 6 giờ. Nên ảnh "mới nhất"
    /// mà kế hoạch đọc được chính là ảnh vừa ghi xong trong cùng lần tải trang — dựng từ đúng
    /// tập dữ liệu hôm nay, đúng những con số hôm nay.
    ///
    /// Hệ quả: hiệu số luôn bằng 0. Thành phần cộng/trừ 20 điểm ưu tiên theo tiến bộ chết hẳn,
    /// và kế hoạch KHÔNG BAO GIỜ hiện được chữ "đang tụt" hay "đang tiến bộ". Nghịch lý: tính
    /// năng chỉ chạy đúng trong vòng 6 giờ sau lần mở trang trước (lúc đó handler bỏ ghi) — càng
    /// dùng đều càng không thấy.
    ///
    /// Không lỗi nào nổ ra. Đây là lý do nó sống sót qua ba đợt soi.
    /// </summary>
    Task<WeaknessSnapshot?> GetLatestBeforeAsync(Guid userId, DateTime truocUtc, CancellationToken ct = default);
}
