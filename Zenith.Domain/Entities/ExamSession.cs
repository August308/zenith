using Zenith.Domain.Common;

namespace Zenith.Domain.Entities;

/// <summary>
/// 🆕 (2026-10-08, đợt 24) CA THI — một lần tổ chức thi trên một đề gốc, có giờ mở, giờ đóng và mã vào thi.
///
/// Trạng thái (chưa mở · đang mở · đã đóng · đã huỷ) KHÔNG lưu thành cột: nó là hàm của đồng hồ và
/// ba cột dưới đây (ExamSessionRules.StateOf). Lưu thành cột thì phải có một việc nền lật trạng thái
/// đúng giờ, và mỗi lần việc nền chậm là màn hình nói sai.
/// </summary>
public class ExamSession : BaseEntity
{
    public Guid ExamPaperId { get; set; }
    public ExamPaper? ExamPaper { get; set; }

    /// <summary>Ca thi của khoá học nào — sinh viên đã ghi danh thấy nó trong danh sách. NULL = chỉ vào được bằng mã.</summary>
    public Guid? CourseId { get; set; }

    public string Title { get; set; } = string.Empty;

    /// <summary>Mã vào thi, 6 ký tự không gây nhầm (không có 0/O, 1/I/L). Giám thị đọc tại phòng.</summary>
    public string AccessCode { get; set; } = string.Empty;

    public DateTime OpensAt { get; set; }    // UTC
    public DateTime ClosesAt { get; set; }   // UTC

    /// <summary>Thời gian làm bài của MỖI người, tính từ lúc người đó bấm bắt đầu. Không vượt quá giờ đóng ca.</summary>
    public int DurationMinutes { get; set; }

    /// <summary>true: nộp xong thấy điểm và đáp án ngay. false: chỉ thấy sau khi ca đóng (tránh lộ đáp án cho người thi sau).</summary>
    public bool ShowResultImmediately { get; set; }

    public bool IsCancelled { get; set; }
    public Guid CreatedByUserId { get; set; }

    public ICollection<ExamSubmission> Submissions { get; set; } = new List<ExamSubmission>();
}

/// <summary>
/// 🆕 (2026-10-08, đợt 24) BÀI LÀM của một người trong một ca thi. Mỗi người đúng một dòng mỗi ca
/// (chỉ mục duy nhất ExamSessionId + UserId) — "mỗi người một lượt" do CSDL bảo đảm, không do mã.
///
/// <see cref="AnswersJson"/> lưu CHỈ SỐ PHƯƠNG ÁN CỦA ĐỀ GỐC (không phải chữ cái A/B/C/D mà người đó
/// nhìn thấy): chấm điểm và phân tích vì thế không phụ thuộc mã đề, và hai người làm hai mã khác
/// nhau được so trên cùng một hệ quy chiếu.
/// </summary>
public class ExamSubmission : BaseEntity
{
    public Guid ExamSessionId { get; set; }
    public ExamSession? ExamSession { get; set; }

    public Guid UserId { get; set; }

    /// <summary>Số thứ tự mã đề (0 = mã 101). Gán lúc bắt đầu, theo thứ tự vào thi để người ngồi cạnh nhau khác mã.</summary>
    public int VersionNo { get; set; }

    public DateTime StartedAt { get; set; }      // giờ MÁY CHỦ
    public DateTime? SubmittedAt { get; set; }   // NULL = đang làm

    /// <summary>JSON { mã câu : "chỉ số phương án gốc" | "chữ điền vào" }. Được lưu tự động trong lúc làm.</summary>
    public string AnswersJson { get; set; } = "{}";

    public double Score { get; set; }            // thang 10
    public int CorrectCount { get; set; }
    public int TotalCount { get; set; }

    /// <summary>true: máy chủ tự chốt bài từ bản lưu tự động (hết giờ mà không bấm nộp, hoặc nộp trễ quá dung sai).</summary>
    public bool AutoSubmitted { get; set; }

    /// <summary>
    /// 🆕 (2026-10-08, đợt 24 — soát lỗi) Dấu phiên bản dòng (cùng cách với User.RowVersion). Trang làm
    /// bài gửi LƯU TỰ ĐỘNG và NỘP BÀI gần như cùng lúc là chuyện thường (bấm Nộp ngay sau khi chọn câu
    /// cuối). Không có dấu này thì lượt lưu đang bay có thể ghi SAU lượt nộp và đè AnswersJson bằng một
    /// bản cũ hơn — điểm đã chốt một đằng, bài xem lại và trang phân tích (chấm lại từ AnswersJson) một
    /// nẻo. Có dấu này thì lượt ghi đến sau bị SQL Server từ chối; xem ExamController.Save / Submit.
    /// </summary>
    public byte[]? RowVersion { get; set; }
}
