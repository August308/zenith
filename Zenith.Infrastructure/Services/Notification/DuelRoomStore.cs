using System.Collections.Concurrent;
using Zenith.Application.Features.Quizzes;
using Zenith.Domain.Enums;

namespace Zenith.Infrastructure.Services.Notification;

/// <summary>
/// 🆕 (2026-09-13, đợt 12) Kho PHÒNG THI ĐẤU trong bộ nhớ tiến trình.
///
/// ━━ VÌ SAO TRONG BỘ NHỚ ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
/// Xem DuelRules: một trận sống vài phút. Đưa xuống cơ sở dữ liệu là thêm bảng, thêm migration
/// và thêm rác. Cái giá: khởi động lại máy chủ là mất mọi trận đang chơi — người chơi thấy
/// "phòng không còn tồn tại" và mở lại phòng mới. Đó là hỏng NHÌN THẤY ĐƯỢC và sửa được trong
/// mười giây, khác hẳn kiểu hỏng âm thầm mà dự án này luôn tránh.
///
/// ⚠️ Điều này cũng có nghĩa tính năng thi đấu KHÔNG chạy đúng nếu sau này chạy nhiều máy chủ
/// (scale-out): hai người có thể rơi vào hai tiến trình khác nhau. Muốn chạy nhiều máy thì
/// thay lớp này bằng Redis — chỗ duy nhất phải sửa, vì Hub chỉ nói chuyện qua nó.
///
/// ━━ VÌ SAO GIỮ ĐÁP ÁN Ở ĐÂY ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
/// Đáp án đúng KHÔNG BAO GIỜ rời máy chủ. Hub gửi cho trình duyệt đúng nội dung câu hỏi và các
/// phương án; chấm điểm diễn ra ở đây. Đây là tính năng đối kháng nên có động cơ gian lận thật.
/// </summary>
public sealed class DuelRoomStore
{
    public sealed class DuelQuestion
    {
        public string Content { get; init; } = string.Empty;
        public List<string> Options { get; init; } = new();
        public string CorrectAnswer { get; init; } = string.Empty;
        public QuestionType Type { get; init; }
        public string Topic { get; init; } = string.Empty;
    }

    public sealed class DuelPlayer
    {
        public Guid UserId { get; init; }
        public string Name { get; init; } = string.Empty;
        public int Score;
        /// <summary>Chỉ số câu người này đã trả lời xong (0 = chưa trả lời câu nào).</summary>
        public int Answered;
    }

    public sealed class DuelRoom
    {
        public string Code { get; init; } = string.Empty;
        public Guid QuizId { get; init; }
        public string QuizTitle { get; init; } = string.Empty;
        /// <summary>🔧 (2026-09-15) KHÔNG còn init-only: chủ phòng rời trước khi bắt đầu thì phải
        /// chuyển quyền cho người còn lại, nếu không phòng còn mã nhưng không ai bấm Bắt đầu được.</summary>
        public Guid HostId { get; set; }
        public List<DuelQuestion> Questions { get; init; } = new();
        public ConcurrentDictionary<Guid, DuelPlayer> Players { get; } = new();
        public bool Started;
        public int CurrentIndex = -1;
        public DateTime? QuestionStartedUtc;
        public DateTime LastActiveUtc = DateTime.UtcNow;

        /// <summary>Khoá riêng cho mỗi phòng: hai người chơi trả lời gần như cùng lúc, và bước
        /// "cả hai đã trả lời chưa ⇒ sang câu tiếp" phải chạy đúng một lần.</summary>
        public readonly object Lock = new();
    }

    private readonly ConcurrentDictionary<string, DuelRoom> _phong = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// connectionId → (mã phòng, người chơi). Cần cho lúc NGẮT KẾT NỐI: SignalR chỉ đưa
    /// connectionId, mà lúc đó Context.User có thể đã không còn dùng được. Không có bản đồ này
    /// thì người đóng tab vẫn nằm trong phòng mãi mãi, và trận đứng im vì máy chủ chờ họ trả lời.
    /// </summary>
    private readonly ConcurrentDictionary<string, (string Code, Guid UserId)> _ketNoi = new();

    /// <summary>
    /// Ghi kết nối và TRẢ VỀ phòng cũ nếu kết nối này đang ở một phòng khác. Cần trả về vì ghi
    /// đè lặng lẽ sẽ làm mất dấu phòng cũ: người tạo phòng A rồi nhập mã phòng B trên cùng một
    /// tab sẽ nằm mãi trong danh sách của A, và đối thủ ở A chờ một câu trả lời không bao giờ tới.
    /// </summary>
    public (string Code, Guid UserId)? GhiKetNoi(string connectionId, string code, Guid userId)
    {
        _ketNoi.TryGetValue(connectionId, out var cu);
        _ketNoi[connectionId] = (code, userId);
        return cu.Code != null && !string.Equals(cu.Code, code, StringComparison.OrdinalIgnoreCase) ? cu : null;
    }

    /// <summary>
    /// Người này còn kết nối SỐNG nào khác vào phòng này không (bỏ qua connectionId đang xét)?
    ///
    /// Dùng lúc ngắt kết nối. SignalR tự kết nối lại sau vài giây với connectionId MỚI, trong khi
    /// kết nối chết chỉ bị phát hiện sau ~30 giây keep-alive. Không hỏi câu này thì sự kiện ngắt
    /// đến muộn sẽ đá văng đúng người vừa vào lại — trận đang chạy bỗng báo "Đối thủ đã rời trận".
    /// </summary>
    public bool ConKetNoiKhac(string code, Guid userId, string truConnectionId)
    {
        foreach (var kv in _ketNoi)
            if (kv.Key != truConnectionId && kv.Value.UserId == userId
                && string.Equals(kv.Value.Code, code, StringComparison.OrdinalIgnoreCase)) return true;
        return false;
    }

    public (string Code, Guid UserId)? BoKetNoi(string connectionId)
        => _ketNoi.TryRemove(connectionId, out var v) ? v : null;

    public DuelRoom Create(Guid hostId, string hostName, Guid quizId, string quizTitle, List<DuelQuestion> questions)
    {
        DonPhongCu();

        // Thử vài lần phòng trường hợp trùng mã (xác suất rất nhỏ nhưng không phải không).
        for (var i = 0; i < 10; i++)
        {
            var ma = DuelRules.NewCode(Random.Shared);
            var phong = new DuelRoom { Code = ma, QuizId = quizId, QuizTitle = quizTitle, HostId = hostId, Questions = questions };
            phong.Players[hostId] = new DuelPlayer { UserId = hostId, Name = hostName };
            if (_phong.TryAdd(ma, phong)) return phong;
        }
        throw new InvalidOperationException("Không tạo được mã phòng — hãy thử lại.");
    }

    public DuelRoom? Get(string? code)
    {
        var ma = DuelRules.Normalize(code);
        if (!DuelRules.IsValidCode(ma)) return null;
        if (!_phong.TryGetValue(ma, out var p)) return null;
        p.LastActiveUtc = DateTime.UtcNow;
        return p;
    }

    public void Remove(string code)
    {
        var ma = DuelRules.Normalize(code);
        _phong.TryRemove(ma, out _);
        // Dọn luôn bản đồ kết nối trỏ về phòng đã đóng: giữ lại thì một sự kiện ngắt kết nối muộn
        // sẽ đi tìm phòng không còn tồn tại, và _ketNoi phình dần theo số trận đã chơi.
        foreach (var kv in _ketNoi)
            if (string.Equals(kv.Value.Code, ma, StringComparison.OrdinalIgnoreCase)) _ketNoi.TryRemove(kv.Key, out _);
        DonPhongCu();
    }

    /// <summary>Dọn phòng bỏ hoang. Gọi mỗi lần tạo phòng mới — không cần một job nền cho việc này.</summary>
    private void DonPhongCu()
    {
        var han = DateTime.UtcNow - DuelRules.RoomLifetime;
        foreach (var kv in _phong)
            if (kv.Value.LastActiveUtc < han) _phong.TryRemove(kv.Key, out _);
    }
}
