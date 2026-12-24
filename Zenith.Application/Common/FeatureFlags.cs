namespace Zenith.Application.Common;

/// <summary>
/// 🆕 (2026-12-13, đợt 54) CÔNG TẮC NHÓM CHỨC NĂNG — đọc một lần lúc khởi động từ cấu hình.
///
/// ━━ VÌ SAO CÓ ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
/// Sau buổi bảo vệ 10/12, hội đồng nhận xét đồ án "không có gì nổi bật". Một phần lý do: nhóm game
/// và động lực (XP, cấp độ, huy hiệu, bảng xếp hạng, thử thách ngày, thi đấu 1-1, Bắn Chữ) chiếm chỗ
/// trên menu và bảng điều khiển ngang hàng với phần lõi (hỏi đáp có dẫn nguồn, phân tích điểm yếu,
/// FSRS), làm người xem không biết đâu là trọng tâm. August chọn ẨN nhóm này trước ngày chấm 20/12.
///
/// ━━ VÌ SAO LÀ CÔNG TẮC MÀ KHÔNG COMMENT MÃ ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
/// Comment mã phải gỡ theo cả đăng ký DI, hub SignalR, job Hangfire và hàng trăm test đang gọi các
/// lớp đó — build vỡ, và muốn bật lại phải khôi phục bằng tay từng chỗ. Công tắc giữ nguyên mã và test;
/// khi tắt: menu, ô XP, huy hiệu, thử thách không hiện, trang và hub trả 404, job sinh thử thách không
/// chạy. Bật lại = đặt biến môi trường <c>Features__Gamification=true</c> trên Render, không sửa mã.
///
/// MẶC ĐỊNH TẮT: máy August, Render và mọi bản dựng mới đều ẩn nhóm này nếu không ai cấu hình gì —
/// đúng ý định "chỉ lộ phần lõi". XP vẫn được cộng ngầm khi làm quiz, nên bật lại không mất dữ liệu.
///
/// ━━ 🆕 (2026-12-24, đợt 61) NHÓM MỤC PHỤ (Extras) ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
/// August: "cái nào không phải là mục chính thì ẩn hết". Mục chính = những gì báo cáo đồ án mô tả (tài liệu, hỏi đáp có
/// trích dẫn, quiz, ôn thẻ, điểm yếu và ca chữa, khoá học, ca thi, ví token, hộp thư, quản trị). Phần còn lại gom vào MỘT
/// công tắc: phiên Gia sư AI, Báo cáo tuần, Lịch học, sơ đồ tư duy, tổng quan âm thanh, lộ trình, đọc + ghi chú, bản tóm
/// lược, thi thử, xuất Anki / tệp quiz / gói ôn thi, Socratic, micro, bong bóng chat, nút cài app, trang đánh giá RAG.
/// Cùng lý do dùng công tắc như nhóm game ở trên: mã và test giữ nguyên, bật lại bằng <c>Features__Extras=true</c>.
/// Không nằm trong nhóm này: nút "Tìm kiến thức nền" ở trang Điểm yếu — yếu tố "Hổng nền" chỉ tính được khi đã dựng bản
/// đồ tiên quyết, tức là ẩn nút đó thì mất một trong bảy yếu tố của phần chính.
/// </summary>
public sealed record FeatureFlags(bool Gamification, bool Extras = false)
{
    /// <summary>🆕 (đợt 61) Khoá cấu hình của nhóm mục phụ. Trong biến môi trường viết <c>Features__Extras</c>.</summary>
    public const string ExtrasKey = "Features:Extras";

    /// <summary>Khoá cấu hình. Trong biến môi trường viết <c>Features__Gamification</c>.</summary>
    public const string GamificationKey = "Features:Gamification";

    /// <summary>
    /// Đọc một công tắc bật/tắt. Chấp nhận true/false, 1/0, on/off, yes/no (không phân biệt hoa thường,
    /// bỏ khoảng trắng) vì người đặt biến trên giao diện Render hay gõ theo thói quen. Giá trị lạ hoặc
    /// để trống ⇒ <paramref name="macDinh"/>: một lỗi gõ không được phép âm thầm BẬT thứ đang muốn ẩn.
    /// </summary>
    public static bool ParseSwitch(string? raw, bool macDinh)
    {
        if (string.IsNullOrWhiteSpace(raw)) return macDinh;
        return raw.Trim().ToLowerInvariant() switch
        {
            "true" or "1" or "on" or "yes" => true,
            "false" or "0" or "off" or "no" => false,
            _ => macDinh
        };
    }

    /// <summary>Dựng từ giá trị cấu hình thô của <see cref="GamificationKey"/> và <see cref="ExtrasKey"/>; thiếu ⇒ tắt.</summary>
    public static FeatureFlags FromConfig(string? gamificationRaw, string? extrasRaw = null)
        => new(ParseSwitch(gamificationRaw, macDinh: false), ParseSwitch(extrasRaw, macDinh: false));
}
