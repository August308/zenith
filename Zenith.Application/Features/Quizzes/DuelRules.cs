namespace Zenith.Application.Features.Quizzes;

/// <summary>
/// 🆕 (2026-09-13, đợt 12) LUẬT THI ĐẤU 1-1.
///
/// ━━ VÌ SAO TRẬN ĐẤU KHÔNG LƯU VÀO CƠ SỞ DỮ LIỆU ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
/// Một trận sống vài phút rồi hết ý nghĩa. Lưu nó nghĩa là thêm hai bảng, một migration, và
/// một đống bản ghi rác của những phòng mở ra rồi bỏ. Trận đấu giữ trong bộ nhớ máy chủ
/// (DuelRoomStore) là đủ, và mất khi khởi động lại — chấp nhận được, vì đây là trò chơi phụ
/// chứ không phải điểm số chính thức.
///
/// ⚠️ HỆ QUẢ PHẢI NÓI RÕ: điểm thi đấu KHÔNG cộng XP và KHÔNG vào phân tích điểm yếu. Nếu cộng
/// thì hai người bạn có thể cày điểm cho nhau, và mọi con số học tập của hệ thống mất giá trị.
///
/// ━━ VÌ SAO ĐÁP ÁN KHÔNG GỬI XUỐNG TRÌNH DUYỆT ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
/// Máy chủ gửi câu hỏi + các phương án, GIỮ LẠI đáp án đúng và tự chấm khi nhận lựa chọn. Gửi
/// kèm đáp án thì mở Công cụ dành cho nhà phát triển là thắng mọi trận — mà đây là tính năng
/// đối kháng, tức là có động cơ gian lận thật sự.
/// </summary>
public static class DuelRules
{
    public const int CodeLength = 5;
    public const int MaxPlayers = 2;
    public const int QuestionSeconds = 20;
    public const int MaxQuestions = 10;

    /// <summary>Phòng không có ai hoạt động quá lâu thì bị dọn — xem DuelRoomStore.</summary>
    public static readonly TimeSpan RoomLifetime = TimeSpan.FromMinutes(30);

    /// <summary>
    /// Bảng chữ dùng cho mã phòng: BỎ các ký tự dễ đọc nhầm khi người này đọc cho người kia
    /// (0/O, 1/I/L). Mã phòng luôn được đọc qua miệng hoặc chép tay, nên đây không phải tiểu tiết.
    /// </summary>
    public const string CodeAlphabet = "ABCDEFGHJKMNPQRSTUVWXYZ23456789";

    public static string NewCode(Random random)
        => new(Enumerable.Range(0, CodeLength).Select(_ => CodeAlphabet[random.Next(CodeAlphabet.Length)]).ToArray());

    public static bool IsValidCode(string? code)
        => !string.IsNullOrWhiteSpace(code)
           && code.Trim().Length == CodeLength
           && code.Trim().ToUpperInvariant().All(c => CodeAlphabet.Contains(c));

    public static string Normalize(string? code) => (code ?? string.Empty).Trim().ToUpperInvariant();

    /// <summary>
    /// Điểm cho một câu: 100 nếu đúng, cộng tối đa 50 điểm thưởng theo thời gian còn lại.
    ///
    /// Vì sao có thưởng tốc độ: không có nó thì hai người cùng đúng hết sẽ hoà mọi trận, và
    /// trận đấu chẳng còn là trận đấu. Vì sao thưởng chỉ bằng một nửa điểm câu: để nhanh mà sai
    /// không bao giờ thắng được chậm mà đúng — nếu ngược lại thì trò chơi dạy sai điều cần dạy.
    /// </summary>
    public static int PointsFor(bool correct, int secondsLeft)
    {
        if (!correct) return 0;
        var conLai = Math.Clamp(secondsLeft, 0, QuestionSeconds);
        return 100 + (int)Math.Round(50.0 * conLai / QuestionSeconds);
    }

    /// <summary>Số câu của một trận: không quá kho câu hỏi, không quá trần, và ít nhất 1.</summary>
    public static int QuestionCountFor(int poolSize) => Math.Clamp(Math.Min(poolSize, MaxQuestions), 0, MaxQuestions);

    public enum Outcome { Win, Lose, Draw }

    public static Outcome ResultFor(int myScore, int otherScore)
        => myScore > otherScore ? Outcome.Win : myScore < otherScore ? Outcome.Lose : Outcome.Draw;

    public static string OutcomeLabel(Outcome o) => o switch
    {
        Outcome.Win => "Thắng",
        Outcome.Lose => "Thua",
        _ => "Hoà"
    };
}
