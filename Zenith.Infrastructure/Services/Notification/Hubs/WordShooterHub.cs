using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;
using Zenith.Application.Features.WordShooter;
using Zenith.Domain.Interfaces;

namespace Zenith.Infrastructure.Services.Notification.Hubs;

/// <summary>
/// 🆕 (2026-09-29, đợt 20) ĐẤU TAY ĐÔI game Bắn Chữ, thời gian thực.
///
/// ━━ LUỒNG MỘT VÁN ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
/// Tạo phòng từ một bộ thẻ → nhận mã 5 ký tự → đọc mã cho bạn → bạn vào → chủ phòng bấm Bắt đầu
/// → máy chủ gửi LỊCH SINH (gợi nhắc + thời điểm xuất hiện + thời gian rơi, KHÔNG có đáp án) →
/// hai người bắn độc lập, mỗi phát gửi lên máy chủ chấm → hết thẻ hoặc hết mạng thì xong.
///
/// ━━ KHÁC VÁN SOLO Ở CHỖ AI CHẤM — VÀ CHỈ Ở ĐÓ ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
/// Ván solo chấm ngay trên trình duyệt, vì game chạy 60 khung hình/giây và chờ một vòng mạng cho
/// mỗi phát bắn thì không chơi được (xem WordShooterPlayDto). Ở đây có đối thủ thật, nên ĐIỂM do
/// máy chủ giữ và tính: mỗi phát bắn gửi chuỗi đã gõ lên, máy chủ so bằng WordShooterRules.Matches
/// và tính điểm bằng WordShooterRules.PointsFor, thời gian lấy từ ĐỒNG HỒ MÁY CHỦ.
///
/// Chi phí mạng chấp nhận được vì một phát bắn là hành động CÓ Ý của người chơi (gõ xong nhấn
/// Enter), không phải mỗi khung hình. Một ván 20 thẻ là ~20 lượt gửi, bằng một trận quiz.
///
/// ━━ NÓI RÕ GIỚI HẠN: ĐÁP ÁN THẺ THƯỜNG VẪN ĐI XUỐNG TRÌNH DUYỆT ━━━━━━━━━━━━━━━━━━━━━━━━━
/// Bản đầu của đợt này KHÔNG gửi đáp án xuống, tưởng như vậy là kín. Nhưng nó phá chính game:
/// không có đáp án trên vật thể thì MỌI thẻ thành thuyền vàng — người chơi phải tự nhớ hết — và
/// chế độ đấu bỗng khó hơn hẳn chế độ solo, khác luật, không so được. Người chơi cũng mất khả
/// năng CHỌN bắn thẻ nào, vì trình duyệt không biết chuỗi họ gõ ứng với vật thể nào.
///
/// Nên: thẻ THƯỜNG gửi kèm đáp án (y như solo), thẻ VÀNG thì không — chỉ gửi số ký tự. Điều này
/// chặn được:
///   • sửa biến điểm trong trình duyệt (điểm không nằm ở trình duyệt),
///   • ăn điểm thưởng tốc độ bằng cách bắn thẻ chưa xuất hiện,
///   • bắn muộn rồi báo là bắn sớm (thời gian lấy từ đồng hồ máy chủ),
///   • gian lận ở thuyền vàng — phần duy nhất đo được chuyện người chơi có NHỚ hay không.
///
/// Điều này KHÔNG chặn được một trình duyệt bị sửa có công cụ tự gõ hộ đáp án thẻ thường. Đó là
/// giới hạn thật, ghi ra đây thay vì để người sau tưởng chế độ đấu là kín hoàn toàn. Chặn được nó
/// đòi máy chủ mô phỏng cả ván (một vòng lặp nền cho mỗi phòng), và cái giá đó không tương xứng
/// với một ván đấu giữa hai người bạn.
///
/// ━━ VÌ SAO TIN BÁO CÁO "ĐỂ RƠI" CỦA TRÌNH DUYỆT ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
/// Máy chủ KHÔNG tự phát hiện thẻ rơi tới đáy — làm vậy cần một vòng lặp nền cho mỗi phòng, tức
/// một luồng phải dọn đúng lúc, và quên dọn là rò rỉ (cùng lý do DuelHub không có Timer).
///
/// An toàn vì báo "tôi để rơi" chỉ LÀM HẠI người báo: mất mạng, đứt chuỗi thưởng. Không có động
/// cơ gian lận theo chiều đó. Chiều ngược lại — im lặng không báo để khỏi mất mạng — cũng không
/// lợi gì, vì thẻ chưa xử lý thì không ghi điểm.
///
/// 🔧 (lượt soi độc lập) Bản đầu của chú thích này viết "máy chủ vẫn kết thúc ván khi hết lịch
/// sinh" — KHÔNG có cơ chế nào làm việc đó, và đó là chú thích sai ở đúng chỗ dùng để biện minh
/// cho việc tin trình duyệt. Hậu quả thật: người chơi chuyển sang tab khác là requestAnimationFrame
/// bị trình duyệt tạm dừng, không còn lời gọi DeRoi nào tới, và ván KHÔNG BAO GIỜ kết thúc — đối
/// thủ ngồi chờ tới khi phòng hết hạn 20 phút.
///
/// Nay có HAI đường chốt:
///   • <see cref="Chot"/> — trình duyệt đặt setTimeout tại lúc lịch kết thúc rồi gọi lên. Đây là
///     đường chốt ĐÚNG LÚC, và nó sống cả khi người chơi chuyển tab (setTimeout chỉ bị giảm nhịp
///     ở tab ẩn, khác requestAnimationFrame vốn bị tạm dừng hẳn).
///   • <see cref="ChotNguoiHetLich"/> — lưới đỡ theo ĐỒNG HỒ MÁY CHỦ, gọi kèm Ban, DeRoi và
///     RoiPhong. Một mình nó KHÔNG đủ: lượt soi thứ ba chỉ ra rằng sự kiện cuối cùng của người chơi
///     xảy ra ngay TRƯỚC mốc chốt, nên nếu không có ai gửi thêm gì thì mốc không bao giờ được xét
///     lại. Xem chú thích của Chot để biết kịch bản đầy đủ.
/// Cả hai bên im lặng hoàn toàn thì phòng hết hạn theo tuổi — chấp nhận, vì lúc đó không còn ai chờ.
///
/// ━━ VÌ SAO KHÔNG CÓ HẸN GIỜ Ở MÁY CHỦ ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
/// ♻️ Cùng quyết định với DuelHub. Phòng bị bỏ giữa chừng do WordShooterRoomStore dọn theo tuổi.
/// </summary>
[Authorize]
public class WordShooterHub : Hub
{
    private readonly IUnitOfWork _uow;
    private readonly WordShooterRoomStore _store;

    public WordShooterHub(IUnitOfWork uow, WordShooterRoomStore store) { _uow = uow; _store = store; }

    private Guid? MyId()
    {
        var raw = Context.User?.FindFirst(ClaimTypes.NameIdentifier)?.Value;
        return Guid.TryParse(raw, out var id) ? id : null;
    }

    private static string Nhom(string code) => "banchu-" + code;

    /// <summary>
    /// Dung sai mạng, giây. Phát bắn tới muộn hơn thời gian rơi cộng khoảng này thì không tính
    /// điểm nữa — không thể chặt hơn vì độ trễ mạng là thật, không thể lỏng hơn vì một trình duyệt
    /// bị sửa sẽ ngồi tra đáp án rồi bắn muộn.
    /// </summary>
    public const double DungSaiGiay = 1.5;

    /// <summary>
    /// Khoảng đệm trước khi máy chủ tự chốt ván theo đồng hồ, mili-giây.
    ///
    /// 🔧 (lượt soi thứ ba) 5 giây, KHÔNG dùng DungSaiGiay = 1,5 giây như bản đầu. Lý do: mốc
    /// StartedUtc được ghi ở BatDau (máy chủ), còn trình duyệt lấy mốc bắt đầu lúc NHẬN được gói
    /// BanChuBatDau — chênh nhau bằng độ trễ mạng cộng thời gian dựng sân. Trên 3G, chênh 2 giây là
    /// bình thường, và với đệm 1,5 giây thì máy chủ CHỐT VÁN khi trình duyệt còn một hai thẻ đang
    /// rơi: lớp phủ kết quả hiện lên, người chơi mất điểm thẻ cuối mà không hiểu vì sao.
    ///
    /// Đệm rộng không làm ván treo, vì đường chốt ĐÚNG LÚC là <see cref="Chot"/> do trình duyệt gọi
    /// bằng đồng hồ của chính nó; hàm theo đồng hồ máy chủ chỉ là lưới đỡ cuối.
    /// </summary>
    public const double GraceChotMs = 5000;

    // ══ TẠO / VÀO / BẮT ĐẦU ═════════════════════════════════════════════════════════════════

    /// <summary>Tạo phòng từ một bộ thẻ của CHÍNH người tạo.</summary>
    public async Task Tao(Guid packId)
    {
        if (MyId() is not Guid me) return;

        var pack = await _uow.WordPacks.GetWithItemsAsync(packId);
        // Bộ thẻ là dữ liệu riêng của từng người (không có khái niệm "bộ của khoá học"), nên phép
        // kiểm quyền ở đây đơn giản hơn DuelHub: chỉ chủ sở hữu mới mở phòng bằng bộ của mình.
        if (pack == null || pack.UserId != me || !pack.IsActive)
        {
            await Clients.Caller.SendAsync("BanChuLoi", "Bộ thẻ không tồn tại.");
            return;
        }

        var choiDuoc = pack.Items
            .Where(i => WordShooterRules.IsPlayable(i.Prompt, i.Answer))
            .OrderBy(i => i.OrderIndex)
            .ToList();

        if (choiDuoc.Count < WordShooterRules.MinCardsToPlay)
        {
            await Clients.Caller.SendAsync("BanChuLoi",
                $"Bộ này chỉ còn {choiDuoc.Count} thẻ chơi được, cần ít nhất {WordShooterRules.MinCardsToPlay}.");
            return;
        }

        // Hạt giống do MÁY CHỦ phát. Cả hai người nhận cùng một lịch sinh vì lịch được dựng MỘT
        // lần ở đây rồi phát cho cả nhóm — không phải mỗi máy tự trộn. Nếu để mỗi máy tự trộn thì
        // hai người chơi hai đề khác nhau mà vẫn so điểm với nhau: không lỗi nào nổ ra, chỉ là
        // kết quả vô nghĩa.
        var rnd = new Random(Random.Shared.Next());
        var tron = choiDuoc
            .OrderBy(_ => rnd.Next())
            .Take(WordShooterRules.CardsPerRound(choiDuoc.Count))
            .Select(i => (i.Id, i.Prompt, i.Answer, i.Hint))
            .ToList();

        var lich = WordShooterRoomStore.BuildSchedule(tron);
        var ten = await TenNguoiChoi(me);

        WordShooterRoomStore.ShooterRoom phong;
        try { phong = _store.Create(me, ten, pack.Id, pack.Name, lich); }
        catch (InvalidOperationException ex)
        {
            await Clients.Caller.SendAsync("BanChuLoi", ex.Message);
            return;
        }

        // Kết nối này có thể đang ở một phòng khác (mở phòng A rồi mở phòng B trên cùng tab).
        // Không rút khỏi phòng cũ thì đối thủ ở A chờ một người không bao giờ bắn nữa.
        await RoiPhongCu(_store.GhiKetNoi(Context.ConnectionId, phong.Code, me));
        await Groups.AddToGroupAsync(Context.ConnectionId, Nhom(phong.Code));

        // meId: trình duyệt cần biết userId của CHÍNH NÓ để suy ra mình có phải chủ phòng hay không
        // từ hostId trong BanChuNguoiChoi. Không gửi thì client phải giữ một biến đặt một lần, và
        // lúc máy chủ CHUYỂN quyền chủ phòng (RoiPhong) người được chuyển không hề biết ⇒ phòng khoá
        // cứng, đúng thứ mà RoiPhong cố tránh.
        await Clients.Caller.SendAsync("BanChuTaoXong",
            new { code = phong.Code, packName = phong.PackName, meId = me });
        await GuiDanhSach(phong);
    }

    public async Task Vao(string code)
    {
        if (MyId() is not Guid me) return;

        var phong = _store.Get(code);
        if (phong == null)
        {
            await Clients.Caller.SendAsync("BanChuLoi", "Mã phòng không đúng hoặc phòng đã đóng.");
            return;
        }
        if (phong.Started && !phong.Players.ContainsKey(me))
        {
            // Đã vào rồi thì cho nối lại (SignalR tự nối lại sau khi mất mạng); người MỚI thì không,
            // vì lịch sinh đã chạy và họ sẽ vào giữa ván với 0 điểm.
            await Clients.Caller.SendAsync("BanChuLoi", "Ván đã bắt đầu rồi.");
            return;
        }

        // Lấy tên TRƯỚC khi vào khoá: gọi cơ sở dữ liệu trong lock là giữ khoá suốt một vòng I/O,
        // và mọi phát bắn của phòng phải chờ. Bài học từ DuelHub.
        var ten = await TenNguoiChoi(me);

        bool datDuoc;
        lock (phong.Lock)
        {
            if (phong.Players.ContainsKey(me)) datDuoc = true;      // nối lại
            else if (phong.Players.Count >= WordShooterRoomStore.MaxPlayers) datDuoc = false;
            else datDuoc = phong.Players.TryAdd(me,
                new WordShooterRoomStore.ShooterPlayer { UserId = me, Name = ten });
        }

        if (!datDuoc)
        {
            await Clients.Caller.SendAsync("BanChuLoi", "Phòng đã đủ người.");
            return;
        }

        await RoiPhongCu(_store.GhiKetNoi(Context.ConnectionId, phong.Code, me));
        await Groups.AddToGroupAsync(Context.ConnectionId, Nhom(phong.Code));

        await Clients.Caller.SendAsync("BanChuVaoXong",
            new { code = phong.Code, packName = phong.PackName, meId = me });
        await GuiDanhSach(phong);
    }

    public async Task BatDau(string code)
    {
        if (MyId() is not Guid me) return;
        var phong = _store.Get(code);
        if (phong == null) return;

        List<object>? lich = null;
        lock (phong.Lock)
        {
            if (phong.HostId != me || phong.Started) return;
            if (phong.Players.Count < 2) return;

            phong.Started = true;
            phong.StartedUtc = DateTime.UtcNow;

            // Dựng gói gửi TRONG khoá, gửi NGOÀI khoá: SendAsync là I/O, giữ khoá qua nó thì mọi
            // phát bắn phải chờ xong mới được chấm.
            lich = phong.Cards.Select(c => (object)new
            {
                spawnIndex = c.SpawnIndex,
                prompt = c.Prompt,
                hint = c.Golden ? c.Hint : null,   // gợi ý chỉ có nghĩa ở thuyền vàng
                appearAtMs = c.AppearAtMs,
                fallSeconds = Math.Round(c.FallSeconds, 2),
                golden = c.Golden,

                // Đáp án CHỈ cho thẻ thường — thuyền vàng giữ lại ở máy chủ. Xem phần "nói rõ
                // giới hạn" ở đầu lớp: không gửi gì cả thì mọi thẻ thành thuyền vàng và chế độ
                // đấu khác luật hẳn với chế độ solo.
                answer = c.Golden ? null : c.Answer,

                // Số ký tự — để vẽ đúng số ô trống cho thuyền vàng. Không gửi thì thuyền vàng
                // thành đoán mò thuần túy vì người chơi không biết phải gõ chuỗi dài bao nhiêu.
                answerLength = c.Answer.Length
            }).ToList();
        }

        await Clients.Group(Nhom(phong.Code)).SendAsync("BanChuBatDau", new
        {
            packName = phong.PackName,
            lives = WordShooterRules.Lives,
            cards = lich
        });
        await GuiDanhSach(phong);
    }

    // ══ CHẤM ĐIỂM ═══════════════════════════════════════════════════════════════════════════

    /// <summary>
    /// Người chơi bắn một thẻ. <paramref name="typed"/> là chuỗi họ đã gõ.
    /// </summary>
    public async Task Ban(string code, int spawnIndex, string? typed)
    {
        if (MyId() is not Guid me) return;
        var phong = _store.Get(code);
        if (phong == null || !phong.Started) return;
        if (!phong.Players.TryGetValue(me, out var toi)) return;

        bool dung, ketThuc;
        int diem;
        lock (phong.Lock)
        {
            if (spawnIndex < 0 || spawnIndex >= phong.Cards.Count) return;

            // Một thẻ chỉ được xử lý MỘT lần cho mỗi người: gói tin tới hai lần vì mạng chậm, hay
            // người chơi nhấn Enter hai cái liền, đều không được cộng điểm đôi.
            if (!toi.DaXuLy.Add(spawnIndex)) return;

            var the = phong.Cards[spawnIndex];
            var batDau = phong.StartedUtc ?? DateTime.UtcNow;

            // Thời gian tính từ đồng hồ MÁY CHỦ, không tin con số trình duyệt gửi.
            var troiMs = (DateTime.UtcNow - batDau).TotalMilliseconds;
            var songMs = troiMs - the.AppearAtMs;                       // thẻ đã rơi bao lâu
            var tongMs = the.FallSeconds * 1000.0;

            // Bắn một thẻ CHƯA XUẤT HIỆN thì không tính — trình duyệt bị sửa có thể gửi sớm cả
            // danh sách để ăn toàn bộ điểm thưởng tốc độ.
            if (songMs < 0)
            {
                toi.DaXuLy.Remove(spawnIndex);   // chưa xử lý thật, đừng chặn phát bắn hợp lệ sau này
                return;
            }

            var quaHan = songMs > tongMs + DungSaiGiay * 1000.0;
            dung = !quaHan && WordShooterRules.Matches(typed, the.Answer);

            if (dung)
            {
                // Phần thời gian còn lại, 0..1. Kẹp hai đầu vì độ trễ mạng có thể cho ra số âm.
                var conLai = tongMs <= 0 ? 0.0 : (tongMs - songMs) / tongMs;
                diem = WordShooterRules.PointsFor(the.Golden, conLai, toi.Streak);
                toi.Score += diem;
                toi.Hits++;
                toi.Streak++;
            }
            else
            {
                diem = 0;
                toi.Streak = 0;   // đứt chuỗi — cùng nguyên tắc "bắn chậm mà đúng hơn bắn nhanh mà sai"

                // 🔧 (2026-09-29, đợt 20 — lượt soi độc lập) GÕ SAI KHÔNG MẤT MẠNG, và KHÔNG
                // đánh dấu thẻ là đã xử lý.
                //
                // Bản đầu làm `toi.Misses++` ở đây, và Misses là điều kiện hết ván. Hai hậu quả,
                // cả hai đều nặng:
                //   ① Ba lần ĐOÁN SAI THUYỀN VÀNG là hết ván, dù chưa thẻ nào rơi tới đáy. Mà
                //      trình duyệt KHÔNG có đáp án thuyền vàng nên nó buộc phải gửi mọi phát gõ
                //      không khớp lên như một lần thử thuyền vàng — tức chính cơ chế thuyền vàng
                //      tự sát. Ván solo ghi rõ điều ngược lại và giải thích vì sao (xem
                //      word-shooter.js, hàm ban): "mất mạng vì gõ sai thì người chơi sẽ không dám
                //      thử thuyền vàng, và thuyền vàng là phần duy nhất luyện tự nhớ".
                //   ② Thẻ bị đánh dấu đã xử lý nên người chơi MẤT LUÔN cơ hội bắn lại nó, dù nó
                //      còn đang rơi trên màn hình.
                // Kèm theo, cột Misses được định nghĩa là "số thẻ để rơi tới đáy" (xem entity
                // WordShooterRun) — nhồi số lần gõ sai vào đó làm số liệu học tập sai nghĩa.
                //
                // Nên: chỉ DeRoi và nhánh quaHan bên dưới mới tính là mất mạng.
                toi.DaXuLy.Remove(spawnIndex);
            }

            // Phát bắn tới MUỘN — dù gõ đúng — vẫn tính là để rơi: thẻ đã chạm đáy trước khi nó tới.
            // (quaHan luôn kéo dung về false, nên nhánh else ở trên đã chạy và đã gỡ thẻ khỏi
            // DaXuLy; ở đây thêm lại vì thẻ này thì XONG thật.)
            if (quaHan)
            {
                toi.Misses++;
                toi.DaXuLy.Add(spawnIndex);   // thẻ này thì XONG thật, không bắn lại được
            }

            // Người này xong khi đã xử lý hết thẻ hoặc đã mất hết mạng.
            if (toi.DaXuLy.Count >= phong.Cards.Count || toi.Misses >= WordShooterRules.Lives)
                toi.Finished = true;

            ChotNguoiHetLich(phong);
            ketThuc = phong.Players.Values.All(p => p.Finished);
        }

        await Clients.Caller.SendAsync("BanChuKetQuaBan", new { spawnIndex, correct = dung, points = diem });
        await GuiDanhSach(phong);
        if (ketThuc) await GuiKetQua(phong);
    }

    /// <summary>
    /// Trình duyệt báo một thẻ đã rơi tới đáy. Xem chú thích đầu lớp về việc vì sao tin báo này.
    /// </summary>
    public async Task DeRoi(string code, int spawnIndex)
    {
        if (MyId() is not Guid me) return;
        var phong = _store.Get(code);
        if (phong == null || !phong.Started) return;
        if (!phong.Players.TryGetValue(me, out var toi)) return;

        bool ketThuc;
        lock (phong.Lock)
        {
            if (spawnIndex < 0 || spawnIndex >= phong.Cards.Count) return;
            if (!toi.DaXuLy.Add(spawnIndex)) return;

            toi.Misses++;
            toi.Streak = 0;

            if (toi.DaXuLy.Count >= phong.Cards.Count || toi.Misses >= WordShooterRules.Lives)
                toi.Finished = true;

            ChotNguoiHetLich(phong);
            ketThuc = phong.Players.Values.All(p => p.Finished);
        }

        await GuiDanhSach(phong);
        if (ketThuc) await GuiKetQua(phong);
    }

    /// <summary>
    /// 🆕 (2026-09-29, đợt 20 — lượt soi thứ ba) Trình duyệt báo "lịch đã chạy hết, chốt ván đi".
    ///
    /// ━━ VÌ SAO CẦN, KHI ĐÃ CÓ ChotNguoiHetLich ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
    /// <see cref="ChotNguoiHetLich"/> chạy THỤ ĐỘNG, kèm mỗi lời gọi Ban/DeRoi. Lượt soi thứ ba
    /// chỉ ra rằng như vậy VẪN treo, chỉ đổi điều kiện treo:
    ///   ① P1 chuyển tab ở giây 10 ⇒ requestAnimationFrame bị tạm dừng, P1 không gửi gì nữa.
    ///   ② P2 chơi tới hết lịch. Sự kiện CUỐI CÙNG của P2 xảy ra lúc troiMs ≈ xongMs — tức vẫn
    ///      NHỎ HƠN mốc chốt, nên ChotNguoiHetLich bỏ qua.
    ///   ③ Vòng vẽ của P2 dừng (hết lịch, không còn gì rơi) ⇒ không ai gửi gì nữa.
    ///   ④ Không lần nào mốc chốt được xét lại ⇒ ván treo tới khi phòng hết hạn 20 phút.
    ///
    /// Nên cần MỘT sự kiện được BẢO ĐẢM tới SAU mốc chốt. Trình duyệt đặt setTimeout tại thời điểm
    /// lịch kết thúc rồi gọi hàm này. setTimeout vẫn nổ ở tab ẩn (chỉ bị giảm nhịp), khác hẳn
    /// requestAnimationFrame — nên đường này sống cả khi người chơi chuyển tab.
    ///
    /// ━━ VÌ SAO KHÔNG PHẢI MỘT Timer Ở MÁY CHỦ ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
    /// ♻️ Cùng lý do DuelHub không có Timer: mỗi phòng một luồng nền phải dọn đúng lúc, quên dọn là
    /// rò rỉ. Ở đây lời gọi từ trình duyệt là đủ, vì máy chủ VẪN tự kiểm mốc thời gian bằng đồng hồ
    /// của nó — gọi sớm thì hàm không chốt gì, nên không tin được cũng không sao.
    /// </summary>
    public async Task Chot(string code)
    {
        if (MyId() is not Guid me) return;
        var phong = _store.Get(code);
        if (phong == null || !phong.Started) return;
        if (!phong.Players.ContainsKey(me)) return;

        bool ketThuc;
        lock (phong.Lock)
        {
            ChotNguoiHetLich(phong);
            ketThuc = phong.Players.Values.All(p => p.Finished);
        }

        await GuiDanhSach(phong);
        if (ketThuc) await GuiKetQua(phong);
    }

    // ══ RỜI PHÒNG ═══════════════════════════════════════════════════════════════════════════

    public async Task Roi(string code)
    {
        var phong = _store.Get(code);
        if (phong == null) return;
        _store.BoKetNoi(Context.ConnectionId);
        await Groups.RemoveFromGroupAsync(Context.ConnectionId, Nhom(phong.Code));
        if (MyId() is Guid me) await RoiPhong(phong, me);
    }

    /// <summary>
    /// ♻️ Cùng cơ chế với DuelHub: chỉ gỡ khi người này KHÔNG còn kết nối nào khác vào phòng.
    /// Gỡ vô điều kiện thì sự kiện ngắt đến muộn (keep-alive ~30 giây) sẽ đá văng chính người vừa
    /// nối lại, và ván đang chạy bỗng hiện "Đối thủ đã rời".
    /// </summary>
    public override async Task OnDisconnectedAsync(Exception? exception)
    {
        var ketNoi = _store.BoKetNoi(Context.ConnectionId);
        if (ketNoi is { } kn && !_store.ConKetNoiKhac(kn.Code, kn.UserId, Context.ConnectionId))
        {
            var phong = _store.Get(kn.Code);
            if (phong != null) await RoiPhong(phong, kn.UserId);
        }
        await base.OnDisconnectedAsync(exception);
    }

    private async Task RoiPhongCu((string Code, Guid UserId)? cu)
    {
        if (cu is not { } kn) return;
        await Groups.RemoveFromGroupAsync(Context.ConnectionId, Nhom(kn.Code));
        var phongCu = _store.Get(kn.Code);
        if (phongCu != null && !_store.ConKetNoiKhac(kn.Code, kn.UserId, Context.ConnectionId))
            await RoiPhong(phongCu, kn.UserId);
    }

    private async Task RoiPhong(WordShooterRoomStore.ShooterRoom phong, Guid userId)
    {
        bool ketThuc;
        lock (phong.Lock)
        {
            if (!phong.Players.TryRemove(userId, out _)) return;

            // Chuyển quyền chủ phòng: HostId là điều kiện duy nhất để bấm Bắt đầu, nên chủ phòng
            // thoát lúc còn đang chờ sẽ khoá cứng phòng của người ở lại.
            if (phong.HostId == userId && !phong.Players.IsEmpty) phong.HostId = phong.Players.Keys.First();

            // Người còn lại không phải chờ người đã thoát: nếu họ cũng xong rồi thì kết thúc luôn.
            // Chốt theo đồng hồ trước đã — người ở lại có thể đã hết lịch mà chưa kịp báo.
            ChotNguoiHetLich(phong);
            ketThuc = phong.Started && !phong.Players.IsEmpty && phong.Players.Values.All(p => p.Finished);
        }

        if (phong.Players.IsEmpty) { _store.Remove(phong.Code); return; }

        await Clients.Group(Nhom(phong.Code)).SendAsync("BanChuDoiThuRoi", "Đối thủ đã rời ván.");
        await GuiDanhSach(phong);
        if (ketThuc) await GuiKetQua(phong);
    }

    // ── Trợ giúp ─────────────────────────────────────────────────────────────────────────────

    /// <summary>
    /// 🆕 (2026-09-29, đợt 20 — lượt soi độc lập) Đánh dấu XONG cho người mà lịch sinh đã chạy hết
    /// theo ĐỒNG HỒ MÁY CHỦ, bất kể trình duyệt của họ có báo gì hay không.
    ///
    /// ━━ VÌ SAO CẦN ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
    /// Không có hàm này thì điều kiện kết thúc ván phụ thuộc HOÀN TOÀN vào việc trình duyệt gửi đủ
    /// lời gọi Ban/DeRoi cho từng thẻ. Chỉ cần người chơi chuyển sang tab khác là
    /// requestAnimationFrame bị tạm dừng, không còn DeRoi nào tới, và đối thủ ngồi chờ 20 phút tới
    /// khi phòng hết hạn — không thông báo, không lỗi, kiểu treo tệ nhất.
    ///
    /// ━━ VÌ SAO KHÔNG PHẢI MỘT HẸN GIỜ ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
    /// Mỗi phòng một Timer là một luồng nền phải dọn đúng lúc, và quên dọn là rò rỉ (cùng lý do
    /// DuelHub không có Timer). Hàm này chạy THỤ ĐỘNG: gọi kèm mỗi sự kiện đã có trong phòng. Nhờ
    /// vậy chỉ cần MỘT bên còn hoạt động là ván chốt được — và nếu cả hai im lặng thì không còn ai
    /// đang chờ, nên để phòng hết hạn theo tuổi là đủ.
    ///
    /// GỌI TRONG KHOÁ của phòng.
    /// </summary>
    private static void ChotNguoiHetLich(WordShooterRoomStore.ShooterRoom phong)
    {
        if (!phong.Started || phong.StartedUtc is not DateTime batDau) return;
        if (phong.Cards.Count == 0) return;

        // Thẻ cuối cùng của lịch rơi xong lúc nào. Cards đã sắp theo SpawnIndex nên thẻ cuối có
        // AppearAtMs lớn nhất, nhưng vẫn tính Max cho chắc: nếu sau này ai đổi cách dựng lịch mà
        // thứ tự không còn tăng dần thì phép lấy phần tử cuối sẽ chốt ván SỚM, cắt ngang ván đang
        // chơi — hỏng nặng hơn hẳn việc tính thêm một vòng lặp trên 20 phần tử.
        var xongMs = phong.Cards.Max(c => c.AppearAtMs + c.FallSeconds * 1000.0);
        var troiMs = (DateTime.UtcNow - batDau).TotalMilliseconds;

        if (troiMs < xongMs + GraceChotMs) return;

        // ⚠️ KHÔNG tăng Misses cho những thẻ đã rơi mà chưa ai báo. Cột Misses nghĩa là "số thẻ để
        // rơi tới đáy", và ở đây máy chủ KHÔNG biết người chơi đã bắn được thẻ nào — chỉ biết lịch
        // đã hết. Bịa thêm Misses thì số liệu học tập sai theo chiều nặng hơn (báo trượt thứ họ có
        // thể đã bắn vỡ); để hụt thì người chuyển tab ra kết quả 0 trượt, một con số hụt nhưng thật.
        foreach (var p in phong.Players.Values) p.Finished = true;
    }

    private Task GuiDanhSach(WordShooterRoomStore.ShooterRoom phong)
        => Clients.Group(Nhom(phong.Code)).SendAsync("BanChuNguoiChoi", new
        {
            hostId = phong.HostId,
            started = phong.Started,
            // 🔧 (lượt soi thứ ba) Gửi lives Ở ĐÂY chứ không chỉ trong BanChuBatDau: người NỐI LẠI
            // giữa ván không nhận lại BanChuBatDau, nên trình duyệt của họ giữ giá trị đỡ và hiện
            // sai số mạng. Hôm nay giá trị đỡ tình cờ trùng WordShooterRules.Lives = 3 nên lỗi bị
            // che; đổi Lives thành 4 là nó lộ ra ngay.
            lives = WordShooterRules.Lives,
            players = phong.Players.Values.OrderByDescending(p => p.Score)
                .Select(p => new
                {
                    userId = p.UserId, name = p.Name, score = p.Score,
                    hits = p.Hits, misses = p.Misses, finished = p.Finished
                }).ToList()
        });

    private async Task GuiKetQua(WordShooterRoomStore.ShooterRoom phong)
    {
        await Clients.Group(Nhom(phong.Code)).SendAsync("BanChuKetThuc", phong.Players.Values
            .OrderByDescending(p => p.Score)
            .Select(p => new { userId = p.UserId, name = p.Name, score = p.Score, hits = p.Hits, misses = p.Misses })
            .ToList());
        _store.Remove(phong.Code);
    }

    private async Task<string> TenNguoiChoi(Guid id)
        => (await _uow.Users.GetByIdAsync(id))?.FullName ?? "Người chơi";
}
