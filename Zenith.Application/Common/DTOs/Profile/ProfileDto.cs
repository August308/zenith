namespace Zenith.Application.Common.DTOs.Profile;

/// <summary>
/// 🆕 (2026-08-29) F-AU-06 — Hồ sơ cá nhân. Yêu cầu duy nhất của Phase 1 chưa từng được làm:
/// entity User đã có sẵn AvatarUrl/XpPoints/LastLogin và CloudinaryStorageService đã chạy tốt
/// với tài liệu, nhưng không có màn hình nào để người dùng xem hay sửa thông tin của mình.
///
/// Gộp luôn vài con số thống kê để trang hồ sơ có nội dung thật, không chỉ là 2 ô nhập trống.
/// </summary>
public class ProfileDto
{
    public Guid Id { get; set; }
    public string FullName { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
    public string? AvatarUrl { get; set; }

    public int XpPoints { get; set; }
    public int Level { get; set; }
    public int XpIntoLevel { get; set; }
    public int XpForNextLevel { get; set; }

    public DateTime? LastLogin { get; set; }
    public DateTime CreatedAt { get; set; }

    // Thống kê nhanh — cho người dùng thấy công sức đã bỏ ra
    public int TotalDocuments { get; set; }
    public int TotalQuizzes { get; set; }
    public int TotalAttempts { get; set; }
    public int TotalFlashcards { get; set; }

    /// <summary>Chữ cái đầu của tên — dùng làm avatar dự phòng khi chưa tải ảnh lên.</summary>
    public string Initial => string.IsNullOrWhiteSpace(FullName) ? "U" : FullName.Trim()[..1].ToUpper();
}

/// <summary>Dữ liệu người dùng gửi lên khi lưu hồ sơ.</summary>
public class UpdateProfileDto
{
    public string FullName { get; set; } = string.Empty;
}
