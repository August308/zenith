using System.Collections.Concurrent;
using Zenith.Application.Features.Quizzes;
using Zenith.Application.Features.WordShooter;

namespace Zenith.Infrastructure.Services.Notification;

/// <summary>
/// 🆕 (2026-09-29, đợt 20) Kho PHÒNG ĐẤU game Bắn Chữ, trong bộ nhớ tiến trình.
///
/// ━━ VÌ SAO KHÔNG DÙNG LẠI DuelRoomStore ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
/// Hai loại phòng có hình dạng khác nhau ở chỗ cốt lõi: trận quiz đi theo LƯỢT (máy chủ chờ cả
/// hai trả lời rồi mới sang câu), còn Bắn Chữ chạy LIÊN TỤC (vật thể rơi theo lịch, hai người bắn
/// độc lập, không ai chờ ai). Nhồi cả hai vào một lớp thì mỗi trường lại phải kèm một câu "chỉ
/// dùng cho chế độ X", và bước sang-câu của quiz sẽ vướng vào phòng Bắn Chữ.
///
/// Dùng lại được thì dùng: mã phòng vẫn là <see cref="DuelRules.NewCode"/> — cùng bộ chữ đã bỏ
/// các ký tự dễ đọc lẫn (O/0, I/1), cùng phép chuẩn hoá.
///
/// ━━ MÁY CHỦ CHẤM ĐIỂM ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
/// Khác ván SOLO, nơi trình duyệt tự chấm (xem WordShooterPlayDto để biết vì sao buộc phải vậy).
/// Ở chế độ đấu có đối thủ thật nên điểm do máy chủ giữ: người chơi gõ xong gửi chuỗi lên, máy chủ
/// so bằng WordShooterRules.Matches và tính điểm bằng WordShooterRules.PointsFor, thời gian lấy từ
/// ĐỒNG HỒ MÁY CHỦ.
///
/// ⚠️ 🔧 (lượt soi độc lập) Chú thích ở đây TỪNG khẳng định "đáp án không rời máy chủ" và "mở F12
/// chỉ thấy gợi nhắc". SAI: đáp án của thẻ THƯỜNG vẫn được gửi xuống trình duyệt, chỉ thẻ VÀNG là
/// giữ lại. Lý do đầy đủ nằm ở phần "NÓI RÕ GIỚI HẠN" trong WordShooterHub — đọc đoạn đó trước khi
/// tin rằng chế độ đấu kín hoàn toàn.
///
/// ⚠️ Cùng hạn chế với DuelRoomStore: mất phòng khi khởi động lại máy chủ, và không chạy đúng
/// nếu scale-out nhiều tiến trình. Muốn chạy nhiều máy thì thay lớp này bằng Redis — chỗ duy
/// nhất phải sửa, vì Hub chỉ nói chuyện qua nó.
/// </summary>
public sealed class WordShooterRoomStore
{
    /// <summary>
    /// Một thẻ trong ván đấu.
    ///
    /// ⚠️ <c>Answer</c> ĐƯỢC gửi cho trình duyệt với thẻ THƯỜNG, và chỉ giữ lại ở máy chủ với thẻ
    /// VÀNG — xem WordShooterHub.BatDau và phần "NÓI RÕ GIỚI HẠN" ở đầu lớp đó. Chú thích cũ ở đây
    /// ghi "KHÔNG BAO GIỜ được gửi cho trình duyệt": sai, và sai nguy hiểm, vì người sửa sau sẽ tin
    /// Answer là bí mật rồi bỏ mất phép lọc ở BatDau.
    /// </summary>
    public sealed class DuelCard
    {
        public Guid ItemId { get; init; }
        public string Prompt { get; init; } = string.Empty;
        public string Answer { get; init; } = string.Empty;
        public string? Hint { get; init; }

        /// <summary>Thứ tự sinh, đếm từ 0. Quyết định thẻ này có phải thuyền vàng.</summary>
        public int SpawnIndex { get; init; }

        /// <summary>Số mili-giây từ lúc bắt đầu ván tới lúc thẻ này xuất hiện.</summary>
        public int AppearAtMs { get; init; }

        /// <summary>Thẻ rơi trong bao nhiêu giây.</summary>
        public double FallSeconds { get; init; }

        public bool Golden => WordShooterRules.IsGolden(SpawnIndex);
    }

    public sealed class ShooterPlayer
    {
        public Guid UserId { get; init; }
        public string Name { get; init; } = string.Empty;
        public int Score;
        public int Hits;
        public int Misses;

        /// <summary>Chuỗi bắn trúng liên tiếp hiện tại — vào điểm thưởng.</summary>
        public int Streak;

        /// <summary>Đã xử lý xong (trúng hoặc trượt) những thẻ nào. Chống bắn một thẻ hai lần.</summary>
        public HashSet<int> DaXuLy { get; } = new();

        public bool Finished;
    }

    public sealed class ShooterRoom
    {
        public string Code { get; init; } = string.Empty;
        public Guid PackId { get; init; }
        public string PackName { get; init; } = string.Empty;

        /// <summary>🔧 Không init-only: chủ phòng rời trước khi bắt đầu thì phải chuyển quyền cho
        /// người còn lại — bài học từ DuelRoomStore, ở đó bản đầu để phòng treo vì không ai bấm
        /// Bắt đầu được nữa.</summary>
        public Guid HostId { get; set; }

        public List<DuelCard> Cards { get; init; } = new();
        public ConcurrentDictionary<Guid, ShooterPlayer> Players { get; } = new();

        public bool Started;
        public DateTime? StartedUtc;
        public DateTime LastActiveUtc = DateTime.UtcNow;

        /// <summary>Khoá riêng mỗi phòng: hai người bắn gần như cùng lúc, và bước "cả hai xong
        /// chưa ⇒ kết thúc ván" phải chạy đúng một lần.</summary>
        public readonly object Lock = new();
    }

    private readonly ConcurrentDictionary<string, ShooterRoom> _phong = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// connectionId → (mã phòng, người chơi). Cần cho lúc NGẮT KẾT NỐI: SignalR chỉ đưa
    /// connectionId, mà lúc đó Context.User có thể đã không dùng được nữa.
    /// ♻️ Cùng cơ chế và cùng lý do với DuelRoomStore.
    /// </summary>
    private readonly ConcurrentDictionary<string, (string Code, Guid UserId)> _ketNoi = new();

    /// <summary>
    /// Thời gian sống của một phòng. Ngắn hơn phòng quiz (30 phút) vì một ván Bắn Chữ chỉ 3–4
    /// phút; giữ lâu hơn chỉ làm mã phòng cũ còn hiệu lực khi không ai còn ngồi đó.
    /// </summary>
    public static readonly TimeSpan RoomLifetime = TimeSpan.FromMinutes(20);

    /// <summary>Số người tối đa một phòng. Hai người — cùng lý do với thi đấu quiz.</summary>
    public const int MaxPlayers = 2;

    /// <summary>
    /// Khoảng cách TỐI THIỂU giữa hai lượt sinh, mili-giây — sàn để hai vật thể không xuất hiện
    /// chồng lên nhau ngay cả khi phép tính nhịp cho ra số nhỏ hơn.
    ///
    /// 🔧 (2026-09-29, đợt 20 — lượt soi độc lập) Trước đây đây là khoảng cách CỐ ĐỊNH, và như vậy
    /// là sai hẳn. Xem <see cref="BuildSchedule"/> để biết vì sao.
    /// </summary>
    public const int MinSpawnGapMs = 900;

    public (string Code, Guid UserId)? GhiKetNoi(string connectionId, string code, Guid userId)
    {
        _ketNoi.TryGetValue(connectionId, out var cu);
        _ketNoi[connectionId] = (code, userId);
        return cu.Code != null && !string.Equals(cu.Code, code, StringComparison.OrdinalIgnoreCase) ? cu : null;
    }

    /// <summary>
    /// Người này còn kết nối SỐNG nào khác vào phòng này không.
    ///
    /// SignalR tự kết nối lại sau vài giây với connectionId MỚI, còn kết nối chết chỉ bị phát hiện
    /// sau ~30 giây keep-alive. Không hỏi câu này thì sự kiện ngắt đến muộn sẽ đá văng đúng người
    /// vừa vào lại — ván đang chạy bỗng báo "Đối thủ đã rời".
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

    /// <summary>
    /// Dựng LỊCH SINH tất định cho một ván đấu.
    /// </summary>
    /// <param name="cards">Thẻ đã trộn sẵn theo hạt giống dùng chung.</param>
    /// <remarks>
    /// ⚠️ <c>known: false</c> cho MỌI thẻ, cố ý. Ở ván solo, thẻ người học đã nắm chắc rơi nhanh
    /// hơn — đó là phần thích ứng theo từng người. Nhưng trong ván đấu, hai người có lịch FSRS
    /// khác nhau, nên áp mức đó sẽ cho hai người HAI ván khác nhau: người đã học kỹ bị thẻ rơi
    /// nhanh hơn, tức bị PHẠT vì đã ôn tập. Ván đấu phải cùng một đề, cùng một nhịp.
    ///
    /// Cấp độ trong lịch tính theo SỐ THẺ ĐÃ SINH, không theo số thẻ người chơi phá được — vì hai
    /// người phá được số lượng khác nhau mà lịch thì chỉ có một.
    ///
    /// ━━ 🔧 NHỊP SINH PHẢI SUY TỪ MaxOnScreen, KHÔNG ĐƯỢC LÀ HẰNG SỐ ━━━━━━━━━━━━━━━━━━━━━━━
    /// (2026-09-29, đợt 20 — lượt soi độc lập tìm ra.) Bản đầu dùng hằng số 2200 ms và điều đó làm
    /// ván đấu chạy NGƯỢC đường tăng khó của chính dự án:
    /// <code>
    ///   cấp 1, đáp án 20 ký tự: rơi 14,0 giây ⇒ 14000/2200 ≈ 6 vật thể cùng lúc
    ///   cấp 8, đáp án 20 ký tự: rơi  8,3 giây ⇒  8300/2200 ≈ 3 vật thể cùng lúc
    /// </code>
    /// Tức là: vượt cả trần MaxOnScreenCap = 5 NGAY ĐẦU VÁN (trong khi MaxOnScreen(1) chỉ cho 2),
    /// rồi càng lên cấp càng ÍT vật thể — dễ dần. Chú thích của MaxOnScreen gọi số vật thể cùng lúc
    /// là "đòn tăng khó chính"; ở chế độ đấu nó không chỉ mất tác dụng mà còn chạy ngược. Ván đấu và
    /// ván solo do đó không cùng một thang độ khó, nên điểm hai chế độ không so được với nhau.
    ///
    /// Cách tính đúng: mỗi thẻ cách thẻ trước đúng <c>thời gian rơi / số vật thể cho phép</c>. Với
    /// nhịp đó, số vật thể cùng lúc luôn xấp xỉ MaxOnScreen(cấp) — tăng dần theo cấp, đúng thiết kế.
    /// ⚠️ Sàn <see cref="MinSpawnGapMs"/> là LÁ CHẮN PHÒNG XA, KHÔNG phải phép chặn đang hoạt động —
    /// đo bằng shooter_sim.py: khoảng cách nhỏ nhất có thể xảy ra là 1010 ms, vẫn trên sàn 900 ms.
    /// (Con số này do mô phỏng quét toàn bộ cặp cấp × độ dài đáp án mà ra; bản đầu của chú thích tự
    /// tính tay ra 1110 ms và ghi sai — đừng tin số trong chú thích hơn số mô phỏng in ra.) Ghi rõ ra đây vì một lá chắn chết mà tưởng đang gác thì tệ hơn không có;
    /// mô phỏng có phép kiểm khoá chuyện đó, đổi hệ số là nó đỏ và nói luôn sàn đã bắt đầu có tác dụng.
    /// (Cùng tình huống với WordShooterRules.MinFallSeconds — xem chú thích ở đó.)
    /// </remarks>
    public static List<DuelCard> BuildSchedule(IReadOnlyList<(Guid ItemId, string Prompt, string Answer, string? Hint)> cards)
    {
        var ds = new List<DuelCard>(cards.Count);
        var mocMs = 0.0;

        for (var i = 0; i < cards.Count; i++)
        {
            var (itemId, prompt, answer, hint) = cards[i];
            var capDo = WordShooterRules.LevelFor(i);
            var giayRoi = WordShooterRules.FallSeconds(capDo, answer.Length, known: false);

            ds.Add(new DuelCard
            {
                ItemId = itemId,
                Prompt = prompt,
                Answer = answer,
                Hint = hint,
                SpawnIndex = i,
                AppearAtMs = (int)Math.Round(mocMs),
                FallSeconds = giayRoi
            });

            // Khoảng cách tới thẻ KẾ TIẾP, tính từ thời gian rơi của thẻ VỪA đặt: nếu thẻ này rơi
            // trong 14 giây và cấp này cho 2 vật thể cùng lúc thì thẻ sau xuất hiện sau 7 giây.
            var cach = giayRoi * 1000.0 / WordShooterRules.MaxOnScreen(capDo);
            mocMs += Math.Max(cach, MinSpawnGapMs);
        }

        return ds;
    }

    public ShooterRoom Create(Guid hostId, string hostName, Guid packId, string packName, List<DuelCard> cards)
    {
        DonPhongCu();

        // Thử vài lần phòng trường hợp trùng mã (xác suất rất nhỏ nhưng không phải không).
        for (var i = 0; i < 10; i++)
        {
            var ma = DuelRules.NewCode(Random.Shared);
            var phong = new ShooterRoom
            {
                Code = ma, PackId = packId, PackName = packName, HostId = hostId, Cards = cards
            };
            phong.Players[hostId] = new ShooterPlayer { UserId = hostId, Name = hostName };
            if (_phong.TryAdd(ma, phong)) return phong;
        }
        throw new InvalidOperationException("Không tạo được mã phòng — hãy thử lại.");
    }

    public ShooterRoom? Get(string? code)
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
        // Dọn luôn bản đồ kết nối trỏ về phòng đã đóng: giữ lại thì sự kiện ngắt kết nối muộn sẽ
        // đi tìm phòng không còn tồn tại, và _ketNoi phình dần theo số ván đã chơi.
        foreach (var kv in _ketNoi)
            if (string.Equals(kv.Value.Code, ma, StringComparison.OrdinalIgnoreCase)) _ketNoi.TryRemove(kv.Key, out _);
        DonPhongCu();
    }

    /// <summary>Dọn phòng bỏ hoang. Gọi mỗi lần tạo phòng mới — không cần một job nền cho việc này.</summary>
    private void DonPhongCu()
    {
        var han = DateTime.UtcNow - RoomLifetime;
        foreach (var kv in _phong)
            if (kv.Value.LastActiveUtc < han) _phong.TryRemove(kv.Key, out _);
    }
}
