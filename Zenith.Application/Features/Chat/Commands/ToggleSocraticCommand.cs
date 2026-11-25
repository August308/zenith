using Zenith.Application.Common;
using Zenith.Application.Features.Courses;
using Zenith.Domain.Entities;
using Zenith.Domain.Interfaces;

namespace Zenith.Application.Features.Chat.Commands;

/// <summary>
/// 🆕 (2026-11-23, đợt 43) Bật/tắt chế độ SOCRATIC — trước đây nằm trong ChatController.ToggleSocratic.
///
/// ━━ VÌ SAO ĐỔI CHẾ ĐỘ LẠI MỞ PHIÊN MỚI (đợt 5) ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
/// Bật/tắt GIỮA CHỪNG một cuộc hội thoại tạo ra thứ tệ nhất của cả hai kiểu: nửa đầu úp mở dẫn dắt, nửa sau đưa
/// thẳng đáp án, và ConversationMemory còn nạp lịch sử nửa trước làm ngữ cảnh cho nửa sau ⇒ mô hình nhận hai lời
/// dặn mâu thuẫn. Mở phiên mới thì mỗi cuộc hội thoại có đúng một tính cách; phiên cũ vẫn nằm nguyên bên trái.
/// </summary>
public class ToggleSocraticCommand
{
    public Guid UserId { get; set; }
    public bool Socratic { get; set; }
    public Guid? DocumentId { get; set; }
    public Guid? CourseId { get; set; }
}

public class ToggleSocraticCommandHandler
{
    private readonly IUnitOfWork _uow;
    public ToggleSocraticCommandHandler(IUnitOfWork uow) { _uow = uow; }

    /// <returns>Id phiên để mở.</returns>
    public async Task<Result<Guid>> HandleAsync(ToggleSocraticCommand cmd, CancellationToken ct = default)
    {
        // Giữ nguyên PHẠM VI khi đổi chế độ (đợt 23): đang hỏi cả khoá mà bật Socratic thì phiên mới vẫn là phiên
        // của khoá đó. Tài liệu ưu tiên hơn khoá. Cả hai đến từ trường ẩn trong form ⇒ kiểm quyền lại cả hai.
        var documentId = cmd.DocumentId;
        var courseId = documentId.HasValue ? null : cmd.CourseId;
        if (courseId is Guid khoaXin && !await CourseRules.CanOpenCourseAsync(_uow, khoaXin, cmd.UserId, ct))
            courseId = null;
        // 🔧 (2026-11-23, đợt 43) documentId trước đây KHÔNG được kiểm ở đây: tạo được phiên Socratic trỏ vào tài
        // liệu của người khác, hoặc vào một GUID không tồn tại (vỡ khoá ngoại ⇒ 500).
        if (!await ChatRules.CoTheHoiTaiLieuAsync(_uow, cmd.UserId, documentId, ct))
            return Result<Guid>.NotFound(ChatRules.TaiLieuKhongHopLe);

        // TÁI DÙNG phiên rỗng cùng (phạm vi, chế độ) thay vì luôn tạo mới: bấm qua bấm lại công tắc 10 lần không
        // được để lại 10 phiên rỗng ở thanh bên — đường ghi rẻ nhất ứng dụng, không hạn mức nào chặn.
        var daCo = (await _uow.Chats.FindAsync(s =>
                s.UserId == cmd.UserId
                && s.DocumentId == documentId
                && s.CourseId == courseId
                && s.IsSocratic == cmd.Socratic
                && s.TotalMessages == 0, ct))
            .OrderByDescending(s => s.LastActiveAt ?? s.CreatedAt)
            .FirstOrDefault();

        if (daCo != null)
        {
            // Tái dùng thì PHẢI làm mới LastActiveAt — không thì phiên rỗng từ tuần trước vẫn nằm dưới cả chục phiên
            // mới hơn và người dùng tưởng nút không ăn. FindAsync là AsNoTracking ⇒ nạp lại để EF theo dõi.
            var deTheoDoi = await _uow.Chats.GetByIdAsync(daCo.Id, ct);
            if (deTheoDoi != null)
            {
                deTheoDoi.LastActiveAt = DateTime.UtcNow;
                await _uow.SaveChangesAsync(ct);
            }
            return Result<Guid>.Success(daCo.Id);
        }

        var phien = new ChatSession
        {
            UserId = cmd.UserId,
            DocumentId = documentId,
            CourseId = courseId,
            Title = cmd.Socratic ? "Học kiểu Socratic" : ChatTitle.Default,
            IsSocratic = cmd.Socratic,
            // PHẢI đặt LastActiveAt: để null thì SQL Server đẩy phiên mới xuống CUỐI khi sắp giảm dần.
            LastActiveAt = DateTime.UtcNow
        };
        await _uow.Chats.AddAsync(phien, ct);
        await _uow.SaveChangesAsync(ct);
        return Result<Guid>.Success(phien.Id);
    }
}
