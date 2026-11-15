using Microsoft.EntityFrameworkCore;
using Zenith.Application.Features.Chat;
using Zenith.Domain.Entities;
using Zenith.Domain.Enums;
using Zenith.Domain.Interfaces.Repositories;
using Zenith.Infrastructure.Data;

namespace Zenith.Infrastructure.Repositories;

public class ChatRepository : BaseRepository<ChatSession>, IChatRepository
{
    public ChatRepository(AppDbContext db) : base(db) { }
    // 🔧 (2026-08-25) Thêm .Include(Document): project KHÔNG bật lazy-loading proxies, nên nếu
    // không Include, session.Document luôn null → ChatSessionDto.DocumentTitle luôn null dù
    // session có gắn DocumentId, sai UI (mất dòng "📄 {tên tài liệu}" trong sidebar).
    public async Task<IReadOnlyList<ChatSession>> GetSessionsByUserAsync(Guid userId, CancellationToken ct = default)
        // 🔧 (2026-09-03) Sắp theo LastActiveAt ?? CreatedAt.
        //
        // Trước bản sửa, một phiên chưa có tin nhắn nào (LastActiveAt = NULL) bị SQL Server
        // đẩy xuống CUỐI danh sách khi sắp giảm dần. Người học vừa bấm "Học kiểu Socratic" thì
        // phiên mới tinh nằm dưới cả những phiên từ tuần trước — trông như nút không ăn.
        // CreatedAt luôn có giá trị nên phiên mới luôn lên đầu, đúng điều người dùng mong đợi.
        => await _set.Include(s => s.Document).AsNoTracking()
            .Where(s => s.UserId == userId)
            .OrderByDescending(s => s.LastActiveAt ?? s.CreatedAt)
            .ToListAsync(ct);
    public async Task<ChatSession> GetOrCreateSessionAsync(Guid userId, Guid? documentId, CancellationToken ct = default)
    {
        // 🔧 (2026-09-03) Thêm ĐIỀU KIỆN !IsSocratic và THỨ TỰ XÁC ĐỊNH.
        //
        // Hai lỗi cùng lúc, cả hai đều do đợt 5 phá vỡ một giả định ngầm có từ trước:
        //
        // ① THIẾU THỨ TỰ. Trước đợt 5, cặp (UserId, DocumentId) gần như là duy nhất nên
        //    FirstOrDefault không có OrderBy vẫn "đúng". Nay ToggleSocratic tạo thêm phiên
        //    cùng cặp đó, và FirstOrDefault không kèm ORDER BY thì SQL Server được tự do trả
        //    về hàng nào tuỳ kế hoạch truy vấn — kết quả BẤT ĐỊNH giữa hai lần chạy.
        //
        // ② LẤY NHẦM PHIÊN SOCRATIC. Đây là đường dự phòng cho chat THƯỜNG (khi sessionId
        //    không hợp lệ). Không loại phiên Socratic ra thì người dùng có thể bị ném vào một
        //    phiên hỏi ngược mà họ không hề chọn — trợ lý bỗng nhiên không chịu trả lời thẳng,
        //    và không có gì trên màn hình giải thích vì sao.
        //
        // 🔧 (2026-10-07, đợt 23) Thêm CourseId == null — lỗi thứ ba cùng họ với hai lỗi trên.
        // Phiên hỏi cả khoá học có DocumentId = null, GIỐNG HỆT phiên "mọi tài liệu của tôi". Không
        // loại ra thì mở /chat trần có thể rơi vào một phiên khoá học, và câu hỏi về tài liệu cá
        // nhân được trả lời bằng tài liệu của khoá — hoặc "chưa tìm thấy nội dung".
        var session = await _set
            .Where(s => s.UserId == userId && s.DocumentId == documentId && s.CourseId == null && !s.IsSocratic)
            .OrderByDescending(s => s.LastActiveAt ?? s.CreatedAt)
            .FirstOrDefaultAsync(ct);

        if (session != null) return session;
        session = new ChatSession { UserId = userId, DocumentId = documentId, Title = ChatTitle.Default, LastActiveAt = DateTime.UtcNow };
        await _set.AddAsync(session, ct);
        return session;
    }

    /// <summary>
    /// 🆕 (2026-10-07, đợt 23) Phiên hỏi đáp trên CẢ MỘT KHOÁ HỌC — bản theo khoá của hàm trên,
    /// cùng hai quy tắc (bỏ phiên Socratic, thứ tự xác định). KHÔNG kiểm quyền vào khoá: đó là
    /// việc của nơi gọi (ChatController), và RagRetrievalService kiểm lại lần nữa lúc truy hồi.
    /// </summary>
    public async Task<ChatSession> GetOrCreateCourseSessionAsync(Guid userId, Guid courseId, string courseTitle, CancellationToken ct = default)
    {
        var session = await _set
            .Where(s => s.UserId == userId && s.CourseId == courseId && !s.IsSocratic)
            .OrderByDescending(s => s.LastActiveAt ?? s.CreatedAt)
            .FirstOrDefaultAsync(ct);
        if (session != null) return session;

        var ten = "Khoá: " + courseTitle;
        session = new ChatSession
        {
            UserId = userId,
            CourseId = courseId,
            // Cột Title dài tối đa 256 (ChatSessionConfiguration); tên khoá tối đa 150 nên luôn
            // vừa, nhưng cắt phòng khi giới hạn tên khoá được nới về sau.
            Title = ten.Length > 250 ? ten[..250] : ten,
            LastActiveAt = DateTime.UtcNow
        };
        await _set.AddAsync(session, ct);
        return session;
    }
    public async Task<IReadOnlyList<ChatMessage>> GetMessagesAsync(Guid sessionId, CancellationToken ct = default)
        => await _db.ChatMessages.Where(m => m.SessionId == sessionId).OrderBy(m => m.CreatedAt).ToListAsync(ct);
    public async Task AddMessageAsync(ChatMessage message, CancellationToken ct = default)
    {
        await _db.ChatMessages.AddAsync(message, ct);
        var session = await _set.FindAsync(new object[] { message.SessionId }, ct);
        if (session != null)
        {
            session.TotalMessages++;
            session.LastActiveAt = DateTime.UtcNow;
            // 🆕 (2026-11-11, đợt 40) Phiên còn mang tên mặc định ⇒ đặt tên theo câu hỏi vừa gửi. Làm ở ĐÂY vì đây là
            // điểm chung duy nhất của cả hai đường gửi tin (SendMessageCommand và bản stream) — đặt ở từng handler thì
            // đường thứ hai sẽ quên. Cùng lượt SaveChanges với tin nhắn nên không có lệnh ghi riêng. Xem ChatTitle.
            if (message.Role == MessageRole.User && ChatTitle.ShouldRename(session.Title))
                session.Title = ChatTitle.FromQuestion(message.Content);
        }
    }

    /// <summary>
    /// 🆕 (2026-09-01) N tin nhắn gần nhất, đảo lại thành thứ tự thời gian tăng dần.
    ///
    /// Cách làm: sắp GIẢM dần rồi Take(N) — để SQL Server chỉ trả về đúng N dòng cuối
    /// (TOP N ... ORDER BY DESC), sau đó mới đảo lại trong bộ nhớ. Nếu sắp tăng dần rồi cắt ở
    /// phía C# thì toàn bộ lịch sử vẫn bị kéo qua mạng — đúng điều cần tránh.
    /// </summary>
    public async Task<IReadOnlyList<ChatMessage>> GetRecentMessagesAsync(Guid sessionId, int limit, CancellationToken ct = default)
    {
        var newestFirst = await _db.ChatMessages.AsNoTracking()
            .Where(m => m.SessionId == sessionId)
            .OrderByDescending(m => m.CreatedAt)
            .Take(Math.Max(1, limit))
            .ToListAsync(ct);

        newestFirst.Reverse();
        return newestFirst;
    }

    /// <summary>🆕 (2026-10-07, đợt 23) Xem IChatRepository.GetRecentGroundednessAsync.</summary>
    public async Task<IReadOnlyList<string>> GetRecentGroundednessAsync(DateTime sinceUtc, int max, CancellationToken ct = default)
        => await _db.ChatMessages.AsNoTracking()
            .Where(m => m.GroundednessJson != null && m.CreatedAt >= sinceUtc)
            .OrderByDescending(m => m.CreatedAt)
            .Take(Math.Max(1, max))
            .Select(m => m.GroundednessJson!)
            .ToListAsync(ct);
}
