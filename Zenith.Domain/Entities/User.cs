using Zenith.Domain.Common;

namespace Zenith.Domain.Entities;

/// <summary>
/// Entity người dùng chính.
/// ♻️ EduRAG: Giữ PasswordResetToken, LastLogin, BCrypt hash pattern.
/// 🆕 Zenith: RefreshToken (JWT), AvatarUrl (Cloudinary), XpPoints, Level.
/// Bỏ: RoleId (Zenith không có admin role).
/// </summary>
public class User : BaseEntity
{
    public string FullName { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
    public string PasswordHash { get; set; } = string.Empty;          // BCrypt work factor 12 ♻️

    // JWT Auth 🆕 — thay Session của EduRAG
    /// <summary>🔧 (2026-11-25, đợt 45) BẢN BĂM SHA-256 của refresh token (Application.Common.TokenHash), không phải token gốc.</summary>
    public string? RefreshToken { get; set; }
    public DateTime? RefreshTokenExpiry { get; set; }

    /// <summary>
    /// 🆕 (2026-09-18, đợt 15) Dấu phiên bản dòng, cho EF Core phát hiện ghi đè đồng thời.
    ///
    /// Cần vì XP được cộng theo kiểu ĐỌC – SỬA – GHI (user.XpPoints += earned). Hai yêu cầu
    /// nộp bài cùng lúc — chỉ cần bấm đúp nút Nộp trên mạng chậm — đều đọc ra cùng một giá trị
    /// cũ và cùng ghi đè, nên một phần XP biến mất; tệ hơn, cả hai cùng thấy "đây là lượt đầu"
    /// nên phần thưởng nhân đôi XP được trao hai lần. Bảng xếp hạng là tính năng trung tâm của
    /// phần động lực học, nên chỗ này phải chắc.
    ///
    /// SQL Server tự tăng giá trị mỗi lần UPDATE; EF so khớp nó trong mệnh đề WHERE và ném
    /// DbUpdateConcurrencyException nếu dòng đã đổi — xem SubmitQuizCommand.
    /// </summary>
    public byte[]? RowVersion { get; set; }

    // Password Reset ♻️ EduRAG
    /// <summary>🔧 (2026-11-25, đợt 45) BẢN BĂM của token trong link đặt lại mật khẩu — token gốc chỉ nằm trong email.</summary>
    public string? PasswordResetToken { get; set; }
    public DateTime? PasswordResetTokenExpiry { get; set; }

    // Profile 🆕
    public string? AvatarUrl { get; set; }                            // Cloudinary URL
    public int XpPoints { get; set; } = 0;
    public int Level { get; set; } = 1;

    // 🆕 (2026-09-02, đợt 4) THAM SỐ FSRS RIÊNG CỦA NGƯỜI HỌC NÀY.
    //
    // 19 tham số mặc định của FSRS là trung bình của cộng đồng; trí nhớ mỗi người một khác,
    // nên sau khi có đủ lịch sử ôn tập, một job nền hằng tuần học lại bộ số riêng và ghi vào
    // đây dưới dạng mảng JSON. NULL = chưa học được (chưa đủ dữ liệu, hoặc đã học nhưng
    // không tốt hơn bộ mặc định) ⇒ hệ thống dùng bộ mặc định. Xem FsrsOptimizer.
    //
    // Lưu dạng JSON thay vì 19 cột: không bao giờ cần truy vấn hay lọc theo từng tham số
    // riêng lẻ — chúng luôn được đọc và ghi trọn bộ. 19 cột chỉ làm bảng Users phình ra.
    public string? FsrsParametersJson { get; set; }
    public DateTime? FsrsParametersUpdatedAt { get; set; }

    // Audit ♻️ EduRAG
    public DateTime? LastLogin { get; set; }
    public bool IsActive { get; set; } = true;

    /// <summary>
    /// 🆕 (2026-09-11, đợt 10) Vai trò — xem <see cref="Enums.UserRole"/>. Mặc định Sinh viên:
    /// đăng ký công khai KHÔNG BAO GIỜ được tự ra Admin; quyền Admin chỉ đến từ AdminSeeder lúc
    /// khởi động hoặc do một Admin khác cấp.
    /// </summary>
    public Enums.UserRole Role { get; set; } = Enums.UserRole.Student;

    // Navigation
    public ICollection<Document> Documents { get; set; } = new List<Document>();
    public ICollection<ChatSession> ChatSessions { get; set; } = new List<ChatSession>();
    public ICollection<Quiz> Quizzes { get; set; } = new List<Quiz>();
    public ICollection<QuizAttempt> QuizAttempts { get; set; } = new List<QuizAttempt>();
    public ICollection<Flashcard> Flashcards { get; set; } = new List<Flashcard>();
    public ICollection<WeaknessSnapshot> WeaknessSnapshots { get; set; } = new List<WeaknessSnapshot>();
    public ICollection<UserActivityLog> ActivityLogs { get; set; } = new List<UserActivityLog>();
}
