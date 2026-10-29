using System.Security.Claims;
using System.Text.Json;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;
using Zenith.Application.Features.Courses;
using Zenith.Application.Features.Quizzes;
using Zenith.Domain.Enums;
using Zenith.Domain.Interfaces;

namespace Zenith.Infrastructure.Services.Notification.Hubs;

/// <summary>
/// 🆕 (2026-09-13, đợt 12) THI ĐẤU 1-1 thời gian thực.
///
/// ━━ LUỒNG MỘT TRẬN ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
/// Tạo phòng → nhận mã 5 ký tự → đọc mã cho bạn → bạn vào phòng → chủ phòng bấm Bắt đầu →
/// mỗi câu 20 giây, ai cũng trả lời xong (hoặc hết giờ) thì sang câu kế → hết câu, hiện kết quả.
///
/// ━━ MỌI PHÉP CHẤM ĐIỀU DIỄN RA Ở ĐÂY ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
/// Trình duyệt chỉ gửi lên "tôi chọn phương án nào". Đáp án đúng, thời gian còn lại và điểm đều
/// do máy chủ giữ và tính — trình duyệt là thứ người chơi sửa được, mà đây là trò đối kháng.
/// Thời gian tính từ mốc máy chủ phát câu hỏi, không tin con số trình duyệt gửi lên.
///
/// ━━ VÌ SAO KHÔNG CÓ HẸN GIỜ Ở MÁY CHỦ ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
/// Mỗi phòng một Timer là một luồng nền phải dọn đúng lúc, và quên dọn là rò rỉ. Thay vào đó
/// trình duyệt hết 20 giây thì tự gửi câu trả lời rỗng; máy chủ kẹp lại thời gian nên gửi muộn
/// cũng không lợi gì. Phòng bị bỏ giữa chừng sẽ được DuelRoomStore dọn theo tuổi.
/// </summary>
[Authorize]
public class DuelHub : Hub
{
    private readonly IUnitOfWork _uow;
    private readonly DuelRoomStore _store;

    // 🔧 Dùng IUnitOfWork chứ không phải AppDbContext: nhờ vậy quyền dùng quiz hỏi được đúng
    // CourseRules — cùng một luật với mọi màn hình khác, thay vì một điều kiện chép tay ở đây
    // rồi lệch đi khi luật thay đổi.
    public DuelHub(IUnitOfWork uow, DuelRoomStore store) { _uow = uow; _store = store; }

    private Guid? MyId()
    {
        var raw = Context.User?.FindFirst(ClaimTypes.NameIdentifier)?.Value;
        return Guid.TryParse(raw, out var id) ? id : null;
    }

    private static string Nhom(string code) => "duel-" + code;

    /// <summary>Tạo phòng từ một quiz mà người chơi có quyền làm (của mình, hoặc quiz khoá học đã phát hành).</summary>
    public async Task Tao(Guid quizId)
    {
        if (MyId() is not Guid me) { await Clients.Caller.SendAsync("DuelLoi", "Bạn cần đăng nhập lại."); return; }

        var quiz = await _uow.Quizzes.GetWithQuestionsAsync(quizId);
        if (quiz == null || !quiz.IsActive) { await Clients.Caller.SendAsync("DuelLoi", "Không tìm thấy quiz."); return; }

        // Quyền dùng quiz hỏi ĐÚNG CourseRules: chủ sở hữu, Admin, hoặc sinh viên ĐANG ghi danh
        // khoá và quiz đã phát hành. Điều kiện chép tay "CourseId != null && IsPublished" của bản
        // đầu cho phép bất kỳ ai kéo câu hỏi của một khoá họ không học vào phòng đấu của mình.
        if (!await CourseRules.CanReadQuizAsync(_uow, quiz, me))
        { await Clients.Caller.SendAsync("DuelLoi", "Bạn không có quyền dùng quiz này."); return; }

        var soCau = DuelRules.QuestionCountFor(quiz.Questions.Count);
        if (soCau == 0) { await Clients.Caller.SendAsync("DuelLoi", "Quiz này chưa có câu hỏi nào."); return; }

        var chon = quiz.Questions.OrderBy(_ => Random.Shared.Next()).Take(soCau).Select(q => new DuelRoomStore.DuelQuestion
        {
            Content = q.Content,
            Options = DocLuaChon(q.OptionsJson),
            CorrectAnswer = q.CorrectAnswer,
            Type = q.Type,
            Topic = q.Topic
        }).ToList();

        var ten = await TenNguoiChoi(me);
        var phong = _store.Create(me, ten, quiz.Id, quiz.Title, chon);

        await Groups.AddToGroupAsync(Context.ConnectionId, Nhom(phong.Code));
        await RoiPhongCu(_store.GhiKetNoi(Context.ConnectionId, phong.Code, me));
        await Clients.Caller.SendAsync("DuelTaoXong", new { code = phong.Code, quizTitle = phong.QuizTitle, total = chon.Count });
        await GuiDanhSach(phong);
    }

    /// <summary>Vào phòng bằng mã. Phòng đủ hai người hoặc đã bắt đầu thì từ chối, kèm lý do đọc được.</summary>
    public async Task Vao(string code)
    {
        if (MyId() is not Guid me) { await Clients.Caller.SendAsync("DuelLoi", "Bạn cần đăng nhập lại."); return; }

        var phong = _store.Get(code);
        if (phong == null) { await Clients.Caller.SendAsync("DuelLoi", "Mã phòng không đúng hoặc phòng đã đóng."); return; }
        if (phong.Started && !phong.Players.ContainsKey(me)) { await Clients.Caller.SendAsync("DuelLoi", "Trận đã bắt đầu rồi."); return; }

        // 🔧 (2026-09-15) QUYỀN PHẢI HỎI LẠI Ở ĐÂY, không chỉ ở Tao.
        // Phòng giữ sẵn toàn bộ nội dung câu hỏi và GuiCauHoi phát cho cả nhóm. Chỉ chặn ở Tao thì
        // một sinh viên có học khoá A tạo phòng rồi dán mã 5 ký tự vào nhóm chat là bất kỳ ai cũng
        // đọc trọn bộ đề của khoá A — đúng lỗ hổng mà CanReadQuizAsync ở Tao sinh ra để bịt.
        var quizPhong = await _uow.Quizzes.GetByIdAsync(phong.QuizId);
        if (quizPhong == null || !await CourseRules.CanReadQuizAsync(_uow, quizPhong, me))
        { await Clients.Caller.SendAsync("DuelLoi", "Bạn không có quyền vào phòng của quiz này."); return; }

        // Lấy tên TRƯỚC khi vào khoá: không gọi cơ sở dữ liệu bên trong lock.
        var ten = await TenNguoiChoi(me);
        string? loi = null;
        lock (phong.Lock)
        {
            // Kiểm "đủ người chưa" và thêm người phải nằm TRONG CÙNG một khoá. Tách ra hai bước
            // thì hai người bấm Vào cùng lúc đều thấy phòng còn chỗ ⇒ phòng có 3 người, và trận
            // không bao giờ sang câu được vì máy chủ chờ cả ba trả lời.
            if (!phong.Players.ContainsKey(me) && phong.Players.Count >= DuelRules.MaxPlayers) loi = "Phòng đã đủ người.";
            else phong.Players.TryAdd(me, new DuelRoomStore.DuelPlayer { UserId = me, Name = ten });
        }
        if (loi != null) { await Clients.Caller.SendAsync("DuelLoi", loi); return; }

        await Groups.AddToGroupAsync(Context.ConnectionId, Nhom(phong.Code));
        await RoiPhongCu(_store.GhiKetNoi(Context.ConnectionId, phong.Code, me));
        await Clients.Caller.SendAsync("DuelVaoXong", new { code = phong.Code, quizTitle = phong.QuizTitle, total = phong.Questions.Count, isHost = phong.HostId == me });
        await GuiDanhSach(phong);
    }

    /// <summary>Chủ phòng bấm bắt đầu. Cần đủ hai người — thi đấu một mình thì không phải thi đấu.</summary>
    public async Task BatDau(string code)
    {
        if (MyId() is not Guid me) return;
        var phong = _store.Get(code);
        if (phong == null) { await Clients.Caller.SendAsync("DuelLoi", "Phòng không còn tồn tại."); return; }
        if (phong.HostId != me) { await Clients.Caller.SendAsync("DuelLoi", "Chỉ chủ phòng mới bắt đầu được."); return; }
        if (phong.Players.Count < 2) { await Clients.Caller.SendAsync("DuelLoi", "Cần đủ 2 người mới bắt đầu được."); return; }

        lock (phong.Lock)
        {
            if (phong.Started) return;
            phong.Started = true;
            phong.CurrentIndex = 0;
            phong.QuestionStartedUtc = DateTime.UtcNow;
        }
        await GuiCauHoi(phong);
    }

    /// <summary>
    /// Nhận câu trả lời. <paramref name="index"/> phải khớp câu đang phát — trả lời câu cũ (mạng
    /// chậm, bấm hai lần) bị bỏ qua, nếu không một người có thể cộng điểm hai lần cho một câu.
    /// </summary>
    public async Task TraLoi(string code, int index, string? answer)
    {
        if (MyId() is not Guid me) return;
        var phong = _store.Get(code);
        if (phong == null || !phong.Started) return;
        if (!phong.Players.TryGetValue(me, out var toi)) return;

        bool sangCauMoi = false, ketThuc = false;
        lock (phong.Lock)
        {
            if (index != phong.CurrentIndex) return;
            if (toi.Answered > phong.CurrentIndex) return;   // người này đã trả lời câu này rồi

            var cau = phong.Questions[phong.CurrentIndex];
            var troi = (int)Math.Round((DateTime.UtcNow - (phong.QuestionStartedUtc ?? DateTime.UtcNow)).TotalSeconds);
            var conLai = DuelRules.QuestionSeconds - troi;

            // QUÁ HẠN thì không có điểm, kể cả trả lời đúng. Chỉ kẹp conLai về 0 là chưa đủ:
            // một trình duyệt bị sửa có thể ngồi tra đáp án rồi gửi ở giây thứ 60 và vẫn được
            // 100 điểm. Cho 2 giây dung sai vì độ trễ mạng là có thật.
            var quaHan = troi > DuelRules.QuestionSeconds + 2;
            var dung = !quaHan && AnswerMatcher.IsCorrect(cau.Type, answer, cau.CorrectAnswer);
            toi.Score += DuelRules.PointsFor(dung, conLai);
            toi.Answered = phong.CurrentIndex + 1;

            (sangCauMoi, ketThuc) = ThuSangCau(phong);
        }

        await GuiDanhSach(phong);
        if (sangCauMoi) await GuiCauHoi(phong);
        if (ketThuc) await GuiKetQua(phong);
    }

    private async Task GuiKetQua(DuelRoomStore.DuelRoom phong)
    {
        await Clients.Group(Nhom(phong.Code)).SendAsync("DuelKetThuc", phong.Players.Values
            .OrderByDescending(p => p.Score)
            .Select(p => new { userId = p.UserId, name = p.Name, score = p.Score }).ToList());
        _store.Remove(phong.Code);
    }

    public async Task Roi(string code)
    {
        var phong = _store.Get(code);
        if (phong == null) return;
        _store.BoKetNoi(Context.ConnectionId);
        await Groups.RemoveFromGroupAsync(Context.ConnectionId, Nhom(phong.Code));
        if (MyId() is Guid me) await RoiPhong(phong, me);
    }

    /// <summary>
    /// 🔧 Người chơi ĐÓNG TAB hoặc mất mạng. Không xử lý thì họ nằm lại trong danh sách với
    /// Answered cũ, điều kiện "cả hai đã trả lời" không bao giờ đúng nữa, và người còn lại ngồi
    /// nhìn một câu hỏi đứng im cho tới khi phòng bị dọn sau 30 phút — kiểu treo tệ nhất vì
    /// không có thông báo nào.
    /// </summary>
    public override async Task OnDisconnectedAsync(Exception? exception)
    {
        var ketNoi = _store.BoKetNoi(Context.ConnectionId);
        if (ketNoi is { } kn)
        {
            // 🔧 (2026-09-15) Chỉ gỡ khi người này KHÔNG còn kết nối nào khác vào phòng.
            // SignalR tự nối lại sau 0–5 giây với connectionId mới (xem duel.js), còn kết nối chết
            // chỉ lộ ra sau ~30 giây keep-alive. Gỡ vô điều kiện thì sự kiện ngắt đến muộn sẽ đá
            // văng chính người vừa vào lại: trận đang chạy bỗng hiện "Đối thủ đã rời trận".
            if (!_store.ConKetNoiKhac(kn.Code, kn.UserId, Context.ConnectionId))
            {
                var phong = _store.Get(kn.Code);
                if (phong != null) await RoiPhong(phong, kn.UserId);
            }
        }
        await base.OnDisconnectedAsync(exception);
    }

    /// <summary>Kết nối này vừa chuyển sang phòng khác ⇒ rút khỏi phòng cũ cho sạch.</summary>
    private async Task RoiPhongCu((string Code, Guid UserId)? cu)
    {
        if (cu is not { } kn) return;
        await Groups.RemoveFromGroupAsync(Context.ConnectionId, Nhom(kn.Code));
        var phongCu = _store.Get(kn.Code);
        if (phongCu != null && !_store.ConKetNoiKhac(kn.Code, kn.UserId, Context.ConnectionId))
            await RoiPhong(phongCu, kn.UserId);
    }

    /// <summary>Gỡ một người khỏi phòng rồi CHẠY LẠI bước xét "sang câu / kết thúc".</summary>
    private async Task RoiPhong(DuelRoomStore.DuelRoom phong, Guid userId)
    {
        bool sangCauMoi = false, ketThuc = false;
        // Gỡ người chơi và xét sang câu phải nằm TRONG CÙNG một khoá. Tách ra thì một người đang
        // chấm điểm trong TraLoi có thể cộng điểm vào một DuelPlayer vừa bị gỡ — điểm đó biến mất
        // khỏi bảng kết quả mà không ai biết vì sao.
        lock (phong.Lock)
        {
            if (!phong.Players.TryRemove(userId, out _)) return;   // không phải người trong phòng

            // Chuyển quyền chủ phòng cho người còn lại: HostId là điều kiện duy nhất để bấm Bắt
            // đầu, nên chủ phòng thoát lúc còn đang chờ sẽ khoá cứng phòng của người ở lại.
            if (phong.HostId == userId && !phong.Players.IsEmpty) phong.HostId = phong.Players.Keys.First();

            if (phong.Started && !phong.Players.IsEmpty) (sangCauMoi, ketThuc) = ThuSangCau(phong);
        }
        if (phong.Players.IsEmpty) { _store.Remove(phong.Code); return; }

        await Clients.Group(Nhom(phong.Code)).SendAsync("DuelDoiThuRoi", "Đối thủ đã rời trận.");
        await GuiDanhSach(phong);
        if (sangCauMoi) await GuiCauHoi(phong);
        if (ketThuc) await GuiKetQua(phong);
    }

    /// <summary>
    /// Xét xem đã đủ điều kiện sang câu kế / kết thúc chưa. GỌI TRONG KHOÁ của phòng.
    /// Tách thành một hàm vì có hai đường dẫn tới cùng câu hỏi này — người cuối cùng trả lời,
    /// và người cuối cùng RỜI ĐI. Viết hai lần thì đường thứ hai sẽ quên, đúng lỗi vừa mắc.
    /// </summary>
    private static (bool SangCauMoi, bool KetThuc) ThuSangCau(DuelRoomStore.DuelRoom phong)
    {
        if (!phong.Started || phong.Players.IsEmpty) return (false, false);
        if (!phong.Players.Values.All(p => p.Answered > phong.CurrentIndex)) return (false, false);

        if (phong.CurrentIndex + 1 >= phong.Questions.Count) return (false, true);
        phong.CurrentIndex++;
        phong.QuestionStartedUtc = DateTime.UtcNow;
        return (true, false);
    }

    // ── Trợ giúp ─────────────────────────────────────────────────────────────────────────

    private Task GuiDanhSach(DuelRoomStore.DuelRoom phong)
        => Clients.Group(Nhom(phong.Code)).SendAsync("DuelNguoiChoi", new
        {
            hostId = phong.HostId,
            started = phong.Started,
            players = phong.Players.Values.OrderByDescending(p => p.Score)
                .Select(p => new { userId = p.UserId, name = p.Name, score = p.Score, answered = p.Answered }).ToList()
        });

    /// <summary>Gửi câu hỏi hiện tại — KHÔNG kèm đáp án đúng (xem chú thích đầu lớp).</summary>
    private Task GuiCauHoi(DuelRoomStore.DuelRoom phong)
    {
        var cau = phong.Questions[phong.CurrentIndex];
        return Clients.Group(Nhom(phong.Code)).SendAsync("DuelCauHoi", new
        {
            index = phong.CurrentIndex,
            total = phong.Questions.Count,
            content = cau.Content,
            options = cau.Options,
            isFill = cau.Type == QuestionType.FillInBlank,
            seconds = DuelRules.QuestionSeconds
        });
    }

    private async Task<string> TenNguoiChoi(Guid id)
        => (await _uow.Users.GetByIdAsync(id))?.FullName ?? "Người chơi";

    private static List<string> DocLuaChon(string? json)
    {
        try { return JsonSerializer.Deserialize<List<string>>(json ?? "[]") ?? new List<string>(); }
        catch (JsonException) { return new List<string>(); }
    }
}
