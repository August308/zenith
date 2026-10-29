using Zenith.Domain.Common;

namespace Zenith.Domain.Entities;

/// <summary>
/// 🆕 (2026-09-29, đợt 20) Một VÁN chơi đã kết thúc.
///
/// ━━ VÌ SAO LƯU VÁN CHƠI VÀO DB, KHÔNG ĐỂ TRONG RAM NHƯ DUEL ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
/// DuelRoomStore giữ trận đấu trong RAM và mất sạch khi khởi động lại máy chủ — chấp nhận được
/// với thi đấu, vì trận đấu sống có 30 phút. Ván chơi ở đây thì khác: nó là DỮ LIỆU HỌC TẬP.
/// Không lưu thì mất luôn hai thứ không dựng lại được:
///   • Danh sách thẻ bắn trượt để cuối ván người học chọn đưa vào lịch ôn — mất là mất phần
///     duy nhất nối game với việc học.
///   • Đường tiến bộ theo thời gian. Mỗi ván một bộ thẻ khác nhau thì không đo được gì, nên bộ
///     thẻ phải ổn định VÀ ván chơi phải lưu lại mới so sánh được.
///
/// ━━ VÌ SAO MissedJson LÀ JSON, KHÔNG PHẢI BẢNG CON ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
/// Danh sách thẻ trượt chỉ được đọc NGUYÊN KHỐI đúng một lần, ở màn hình kết thúc ván, và không
/// bao giờ bị truy vấn theo điều kiện ("tìm mọi ván có trượt thẻ X"). Dựng thêm một bảng con cho
/// nó là thêm một bảng, một repository, một migration — để phục vụ một phép đọc duy nhất.
/// Cùng lý do mà QuizAttempt.AnswersJson là JSON chứ không phải bảng con.
///
/// ⚠️ Kéo theo: muốn thống kê "thẻ nào bị trượt nhiều nhất toàn hệ thống" thì phải đọc hết rồi
/// gom ở C#, không SQL được. Đổi lại đúng một lần nếu nhu cầu đó xuất hiện thật.
/// </summary>
public class WordShooterRun : BaseEntity
{
    public Guid UserId { get; set; }
    public Guid WordPackId { get; set; }
    public WordPack? WordPack { get; set; }

    public int Score { get; set; }

    /// <summary>Số thẻ bắn vỡ.</summary>
    public int Hits { get; set; }

    /// <summary>Số thẻ để rơi tới đáy (mất mạng).</summary>
    public int Misses { get; set; }

    /// <summary>Cấp độ cao nhất đạt được — thước đo tiến bộ dễ hiểu hơn điểm số.</summary>
    public int MaxLevel { get; set; }

    public int DurationSeconds { get; set; }

    /// <summary>
    /// Có phải ván đấu tay đôi.
    ///
    /// ⚠️ (2026-09-29, đợt 20) HIỆN LUÔN LÀ false: đợt này CHƯA lưu ván đấu — WordShooterHub giữ
    /// trận trong RAM và không ghi xuống cơ sở dữ liệu. Cột chuẩn bị cho về sau, ghi rõ ra đây thay
    /// vì để người đọc tưởng bảng đang chứa cả hai loại.
    ///
    /// Khi nào lưu ván đấu thì PHẢI sửa cùng lúc ba chỗ đang gom mọi ván lại:
    /// <c>GetWordPacksQuery</c> (điểm cao nhất, số ván) và <c>SaveWordShooterRunCommand</c> (kỷ lục
    /// cũ) phải lọc <c>IsDuel == false</c>. Lý do: hai chế độ không cùng thang điểm — ván đấu dùng
    /// lịch sinh do máy chủ điều và không áp cờ "đã vững" theo từng người, nên so điểm chung là so
    /// hai thứ khác nhau.
    /// </summary>
    public bool IsDuel { get; set; }

    /// <summary>
    /// Các thẻ bắn trượt, dạng <c>[{"ItemId":"…","Prompt":"…","Answer":"…"}]</c>.
    ///
    /// ⚠️ PascalCase, không camelCase — 🔧 (lượt soi thứ tư) chú thích cũ ghi camelCase và ghi SAI.
    /// Lý do: cả hai đầu dùng <c>JsonSerializer</c> KHÔNG truyền options, nên ghi ra PascalCase và
    /// đọc vào cũng đợi PascalCase — vòng ghi/đọc khớp nhau. Đừng thêm options camelCase cho MỘT
    /// bên: làm vậy là vỡ vòng, và triệu chứng là danh sách thẻ trượt cuối ván bỗng rỗng.
    /// (Khác với dữ liệu đi qua dây tới trình duyệt: chỗ đó ASP.NET Core tự chuyển sang camelCase.)
    /// Chép cả prompt/answer chứ không chỉ Id: nếu người học xoá bộ thẻ sau đó, màn hình kết
    /// thúc ván cũ vẫn phải hiện ra được nội dung thay vì mấy dòng trống.
    /// </summary>
    public string? MissedJson { get; set; }
}
