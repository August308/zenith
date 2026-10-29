namespace Zenith.Application.Features.Analysis;

/// <summary>
/// 🆕 (2026-09-20, đợt 17) Phiên bản THANG ĐO của các con số lưu trong WeaknessSnapshot.
///
/// Vì sao là một lớp riêng chứ không phải hằng số viết thẳng vào chỗ ghi ảnh chụp: có BA nơi
/// cần cùng một con số — nơi GHI (BuildSnapshot), nơi VẼ biểu đồ xu hướng (BuildTrend), và nơi
/// so "kỳ trước" trong kế hoạch ôn tập (GetStudyPlanQuery). Chép tay ba lần thì lần đổi thang
/// tiếp theo chắc chắn sót một chỗ, và chỗ sót đó lại đúng là chỗ âm thầm vẽ sai chứ không nổ
/// lỗi — loại hỏng khó phát hiện nhất.
///
/// Khi nào tăng số: mỗi lần CÁCH TÍNH con số phần trăm trong TopicScoresJson thay đổi tới mức
/// không so sánh được với bản cũ. Đổi cách làm tròn thì không cần; trừ may rủi, đổi trọng số
/// thời gian, hay đổi sang thang IRT thì cần.
/// </summary>
public static class WeaknessSnapshotScale
{
    /// <summary>Ảnh chụp trước đợt 16: tỉ lệ đúng THÔ, gộp toàn bộ lịch sử, không trừ may rủi.</summary>
    public const int Raw = 0;

    /// <summary>
    /// Đợt 16 trở đi: tỉ lệ đã trừ may rủi theo số phương án thật + trọng số suy giảm theo
    /// thời gian (nửa đời 14 ngày). Xem MasteryEstimate.
    /// </summary>
    public const int ChanceAdjusted = 2;

    /// <summary>Thang đo mà mã hiện tại đang ghi ra.</summary>
    public const int Current = ChanceAdjusted;

    /// <summary>
    /// Ảnh chụp này có so sánh được với số đang hiển thị trên màn hình không?
    ///
    /// Cố tình so "bằng đúng" chứ không phải ">= Current": một ảnh chụp mang thang đo TƯƠNG LAI
    /// (do bản mã mới hơn ghi ra, gặp khi hạ cấp phiên bản hoặc khi hai máy cùng trỏ vào một cơ
    /// sở dữ liệu) cũng không so được với thang hiện tại. Thà bỏ điểm đó còn hơn vẽ một đường
    /// trộn hai thang.
    /// </summary>
    public static bool Comparable(int scaleVersion) => scaleVersion == Current;
}
