namespace Zenith.Application.Common.DTOs.WordShooter;

/// <summary>🆕 (2026-09-29, đợt 20) Một bộ thẻ trong danh sách.</summary>
public class WordPackDto
{
    public Guid Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public string? Request { get; set; }
    public Guid? DocumentId { get; set; }
    public string? DocumentTitle { get; set; }
    /// <summary>
    /// Số thẻ CHƠI ĐƯỢC (đã qua WordShooterRules.IsPlayable), không phải tổng số thẻ trong bộ.
    ///
    /// 🔧 (lượt soi thứ tư) Trước đây là tổng số thẻ, trong khi lúc dựng ván thì lọc lại bằng
    /// IsPlayable. Hai nơi nói hai con số: danh sách ghi "12 thẻ chơi được" và nút Chơi vẫn hiện,
    /// bấm vào thì báo "Bộ này chỉ còn 8 thẻ chơi được". Lệch chỉ xuất hiện khi luật siết sau khi
    /// bộ đã lưu — nhưng đó đúng là ca mà IsPlayable được gọi lại lúc dựng ván để phòng.
    /// </summary>
    public int ItemCount { get; set; }

    /// <summary>Số khái niệm AI xét trước khi lọc — xem <see cref="LoaiBoText"/>.</summary>
    public int RawCount { get; set; }

    public DateTime CreatedAt { get; set; }

    /// <summary>Điểm cao nhất người học từng đạt với bộ này. Null = chưa chơi lần nào.</summary>
    public int? BestScore { get; set; }

    public int PlayCount { get; set; }

    /// <summary>Bộ có đủ thẻ để chơi hay không.</summary>
    public bool Playable => ItemCount >= Features.WordShooter.WordShooterRules.MinCardsToPlay;

    /// <summary>
    /// Câu nói thật về chuyện lọc, hiện dưới tên bộ.
    ///
    /// Vì sao cần: bộ 12 thẻ từ tài liệu 40 khái niệm trông như AI làm việc kém. Không nói ra
    /// thì người học sẽ bấm sinh lại nhiều lần và lần nào cũng nhận kết quả tương tự — tốn tiền
    /// gọi AI cho một chuyện vốn không phải lỗi.
    /// </summary>
    public string LoaiBoText
    {
        get
        {
            // ItemCount đã là số thẻ CHƠI ĐƯỢC (xem trường đó), nên chữ "chơi được" dưới đây khớp
            // với con số mà màn hình chơi dùng — không còn ca "danh sách nói 12, vào chơi báo 8".
            if (RawCount <= ItemCount) return $"{ItemCount} thẻ";
            return $"{ItemCount} thẻ chơi được trên {RawCount} khái niệm AI xét";
        }
    }
}

/// <summary>Một thẻ, gửi xuống trình duyệt để chơi.</summary>
public class WordCardDto
{
    public Guid Id { get; set; }
    public string Prompt { get; set; } = string.Empty;
    public string Answer { get; set; } = string.Empty;
    public string? Hint { get; set; }

    /// <summary>
    /// Người học đã nắm chắc thẻ này chưa, suy từ lịch FSRS của flashcard cùng đáp án.
    /// Dùng để thẻ đã vững rơi nhanh hơn — xem WordShooterRules.FallSeconds.
    /// </summary>
    public bool Known { get; set; }
}

/// <summary>
/// Dữ liệu một ván solo, gửi thẳng cho trình duyệt.
///
/// ⚠️ CHỨA ĐÁP ÁN. Đúng thiết kế, không phải sơ suất: ván solo chấm điểm NGAY TRÊN TRÌNH DUYỆT
/// vì game chạy 60 khung hình/giây — gửi từng lần gõ về máy chủ để chấm thì mỗi phát bắn phải
/// chờ một vòng mạng, và với mạng 3G thì game không chơi được.
///
/// Hệ quả phải chấp nhận: người chơi mở F12 xem được đáp án và tự sửa điểm. Với ván SOLO thì
/// không sao — gian lận ở đây chỉ tự lừa chính mình, giống như tự xem đáp án flashcard. Nên
/// điểm solo KHÔNG cộng XP và KHÔNG vào bảng xếp hạng (cùng nguyên tắc với DuelRules).
///
/// Ván ĐẤU TAY ĐÔI khác ở chỗ ĐIỂM do máy chủ tính, và đáp án THUYỀN VÀNG thì không rời máy chủ.
/// ⚠️ Nhưng đáp án thẻ THƯỜNG vẫn đi xuống trình duyệt cả ở chế độ đấu — xem phần "NÓI RÕ GIỚI HẠN"
/// trong WordShooterHub để biết vì sao, và biết chế độ đấu chặn được gì / không chặn được gì.
/// </summary>
public class WordShooterPlayDto
{
    public Guid PackId { get; set; }
    public string PackName { get; set; } = string.Empty;
    public List<WordCardDto> Cards { get; set; } = new();
}

/// <summary>Người chơi gửi lên khi ván kết thúc.</summary>
public class SaveWordShooterRunDto
{
    public Guid PackId { get; set; }
    public int Score { get; set; }
    public int Hits { get; set; }
    public int Misses { get; set; }
    public int MaxLevel { get; set; }
    public int DurationSeconds { get; set; }

    /// <summary>Id các thẻ bắn trượt. Máy chủ tự tra lại nội dung, không tin nội dung client gửi.</summary>
    public List<Guid> MissedItemIds { get; set; } = new();
}

/// <summary>Một thẻ bắn trượt, hiện ở màn hình kết thúc ván để người học chọn ôn lại.</summary>
public class MissedCardDto
{
    public Guid ItemId { get; set; }
    public string Prompt { get; set; } = string.Empty;
    public string Answer { get; set; } = string.Empty;
}

/// <summary>Kết quả một ván, trả về sau khi lưu.</summary>
public class WordShooterRunDto
{
    public Guid Id { get; set; }
    public int Score { get; set; }
    public int Hits { get; set; }
    public int Misses { get; set; }
    public int MaxLevel { get; set; }

    /// <summary>Điểm cao nhất TRƯỚC ván này — để nói "phá kỷ lục" mà không cần truy vấn thêm.</summary>
    public int PreviousBest { get; set; }

    public bool IsNewRecord => Score > PreviousBest;

    public List<MissedCardDto> Missed { get; set; } = new();
}

/// <summary>Yêu cầu sinh một bộ thẻ mới từ tài liệu.</summary>
public class GenerateWordPackDto
{
    public Guid DocumentId { get; set; }

    /// <summary>Tên bộ. Rỗng ⇒ lấy tên tài liệu.</summary>
    public string? Name { get; set; }

    /// <summary>Yêu cầu thêm cho AI, ví dụ "chỉ thuật ngữ mạng máy tính".</summary>
    public string? Request { get; set; }

    /// <summary>Số thẻ mong muốn. Handler tự kẹp vào khoảng cho phép.</summary>
    public int Count { get; set; } = 20;
}

/// <summary>Người học chọn những thẻ trượt nào để đưa vào lịch ôn FSRS.</summary>
public class ReviewMissedDto
{
    public Guid RunId { get; set; }
    public List<Guid> ItemIds { get; set; } = new();
}
