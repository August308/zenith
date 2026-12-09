using Zenith.Application.Common;
using Zenith.Application.Common.DTOs.Chat;
using Zenith.Application.Features.Courses;
using Zenith.Domain.Entities;
using Zenith.Domain.Enums;
using Zenith.Domain.Interfaces;

namespace Zenith.Application.Features.Chat.Queries;

/// <summary>
/// 🆕 (2026-11-23, đợt 43) Toàn bộ dữ liệu trang /chat — trước đây nằm trong ChatController.Index và DungPhamViAsync.
///
/// Chuyển xuống đây để: (1) mọi luật chọn phiên + kiểm quyền phạm vi nằm ở tầng Application cùng chỗ với các luật
/// chat khác (ChatRules), test được mà không cần HTTP; (2) controller chỉ còn chọn view hoặc chuyển hướng.
/// Hành vi giữ nguyên từng nhánh, trừ một chỗ sửa lỗi: documentId nay được kiểm tồn tại + quyền đọc (xem ChatRules).
/// </summary>
public class GetChatPageQuery
{
    public Guid UserId { get; set; }
    public bool IsAdmin { get; set; }
    public Guid? SessionId { get; set; }
    public Guid? DocumentId { get; set; }
    public Guid? CourseId { get; set; }
}

public sealed record ChatScopeOption(string Value, string Label, string Group);

public sealed class ChatPageDto
{
    public List<ChatSessionDto> Sessions { get; init; } = new();
    public ChatSessionDto Current { get; init; } = null!;
    public List<ChatMessageDto> Messages { get; init; } = new();
    public List<ChatScopeOption> Scopes { get; } = new();
    public string CurrentScope { get; set; } = "all";
    public string ScopeDescription { get; set; } = string.Empty;
    /// <summary>Tên tài liệu cho chip nguồn ("Tên · #3").</summary>
    public Dictionary<Guid, string> DocTitles { get; } = new();
    public bool ShowDocumentNames { get; set; }
    /// <summary>null = giữ lời chào mặc định của khung chat.</summary>
    public string? Greeting { get; set; }
    /// <summary>null = giữ gợi ý mặc định của ô nhập.</summary>
    public string? InputPlaceholder { get; set; }
}

public class GetChatPageQueryHandler
{
    private const string NhomChung = "";
    private const string NhomTaiLieu = "Một tài liệu";
    private const string NhomKhoa = "Cả khoá học";

    private readonly IUnitOfWork _uow;
    private readonly GetChatSessionsQueryHandler _sessions;
    private readonly GetOrCreateChatSessionQueryHandler _getOrCreate;
    private readonly GetChatHistoryQueryHandler _history;

    public GetChatPageQueryHandler(IUnitOfWork uow, GetChatSessionsQueryHandler sessions,
        GetOrCreateChatSessionQueryHandler getOrCreate, GetChatHistoryQueryHandler history)
    {
        _uow = uow; _sessions = sessions; _getOrCreate = getOrCreate; _history = history;
    }

    /// <summary>
    /// Failure với Message rỗng = phạm vi khoá học không vào được: controller lặng lẽ về /chat mặc định (không xác
    /// nhận khoá có tồn tại). Failure có Message = báo lỗi cho người dùng rồi về /chat.
    /// </summary>
    public async Task<Result<ChatPageDto>> HandleAsync(GetChatPageQuery query, CancellationToken ct = default)
    {
        // 🔧 (2026-12-09, đợt 50) Chuyển `ct` cho hai handler con (danh sách phiên, lịch sử tin nhắn) — trước đây chỉ các
        // truy vấn trực tiếp ở dưới nhận ct, nên người dùng rời trang giữa chừng thì hai truy vấn này vẫn chạy hết (CA2016).
        var sessions = (await _sessions.HandleAsync(new GetChatSessionsQuery { UserId = query.UserId }, ct)).Data ?? new List<ChatSessionDto>();

        // Chưa chọn phiên cụ thể: dùng phiên gần nhất trùng PHẠM VI (tài liệu + khoá), KHÔNG lấy phiên Socratic —
        // mở /chat trần mà nhặt lại phiên hỏi ngược của hôm qua là trái ý người học (lịch sử: đợt 5, đợt 23).
        // Muốn quay lại phiên Socratic thì bấm vào nó ở danh sách bên trái (đường có sessionId).
        var documentId = query.DocumentId;
        var courseId = query.CourseId;
        ChatSessionDto? current = query.SessionId.HasValue
            ? sessions.FirstOrDefault(s => s.Id == query.SessionId.Value)
            : sessions.FirstOrDefault(s => s.DocumentId == documentId
                                           && s.CourseId == (documentId.HasValue ? null : courseId)
                                           && !s.IsSocratic);

        if (current == null)
        {
            if (!documentId.HasValue && courseId is Guid maKhoa)
            {
                // courseId nằm lộ thiên trên URL ⇒ kiểm quyền vào khoá TRƯỚC khi tạo phiên.
                var khoa = await _uow.Courses.GetByIdAsync(maKhoa, ct);
                if (khoa == null || !await CourseRules.CanOpenCourseAsync(_uow, maKhoa, query.UserId, ct))
                    return Result<ChatPageDto>.Failure(string.Empty, 404);

                var phienKhoa = await _uow.Chats.GetOrCreateCourseSessionAsync(query.UserId, maKhoa, khoa.Title, ct);
                await _uow.SaveChangesAsync(ct);
                current = new ChatSessionDto
                {
                    Id = phienKhoa.Id, Title = phienKhoa.Title, CourseId = maKhoa, CourseTitle = khoa.Title,
                    TotalMessages = phienKhoa.TotalMessages, LastActiveAt = phienKhoa.LastActiveAt,
                    IsSocratic = phienKhoa.IsSocratic, CreatedAt = phienKhoa.CreatedAt
                };
            }
            else
            {
                var tao = await _getOrCreate.HandleAsync(new GetOrCreateChatSessionQuery { UserId = query.UserId, DocumentId = documentId }, ct);
                if (!tao.IsSuccess || tao.Data == null) return Result<ChatPageDto>.Failure(tao.Message, tao.StatusCode);
                current = tao.Data;
            }
            sessions.Insert(0, current);
        }

        var tinNhan = (await _history.HandleAsync(new GetChatHistoryQuery { SessionId = current.Id, UserId = query.UserId }, ct)).Data
                      ?? new List<ChatMessageDto>();
        var trang = new ChatPageDto { Sessions = sessions, Current = current, Messages = tinNhan };
        await DungPhamViAsync(trang, query, ct);
        return Result<ChatPageDto>.Success(trang);
    }

    /// <summary>
    /// Ô chọn PHẠM VI + bảng tên tài liệu cho chip nguồn (🆕 đợt 23). Ba nhóm: mọi tài liệu của tôi · từng tài liệu
    /// đã sẵn sàng · từng khoá vào được (Admin thấy mọi khoá; sinh viên thấy khoá đã ghi danh và đã phát hành).
    /// Tài liệu khoá học của người khác KHÔNG nằm trong nhóm "từng tài liệu" — chúng thuộc về phạm vi khoá.
    /// </summary>
    private async Task DungPhamViAsync(ChatPageDto trang, GetChatPageQuery query, CancellationToken ct)
    {
        var sanSang = DocumentStatus.Ready;
        var userId = query.UserId;
        var current = trang.Current;

        var cuaToi = (await _uow.Documents.FindAsync(d => d.UserId == userId && d.Status == sanSang, ct))
            .OrderByDescending(d => d.CreatedAt).ToList();

        List<Course> khoaVaoDuoc;
        if (query.IsAdmin)
        {
            khoaVaoDuoc = (await _uow.Courses.GetAllAsync(ct)).ToList();
        }
        else
        {
            var maGhiDanh = (await _uow.Enrollments.FindAsync(e => e.UserId == userId, ct)).Select(e => e.CourseId).Distinct().ToList();
            khoaVaoDuoc = maGhiDanh.Count == 0
                ? new List<Course>()
                : (await _uow.Courses.FindAsync(c => maGhiDanh.Contains(c.Id) && c.IsPublished, ct)).ToList();
        }
        var maKhoa = khoaVaoDuoc.Select(c => c.Id).ToList();
        var cuaKhoa = maKhoa.Count == 0
            ? new List<Document>()
            : (await _uow.Documents.FindAsync(d => d.CourseId != null && maKhoa.Contains(d.CourseId.Value) && d.Status == sanSang, ct)).ToList();
        var soTaiLieuTheoKhoa = cuaKhoa.GroupBy(d => d.CourseId!.Value).ToDictionary(g => g.Key, g => g.Count());

        trang.Scopes.Add(new("all", $"Mọi tài liệu của tôi ({cuaToi.Count})", NhomChung));
        foreach (var d in cuaToi)
            trang.Scopes.Add(new("doc:" + d.Id, d.Title, NhomTaiLieu));
        foreach (var c in khoaVaoDuoc.OrderBy(c => c.Title))
            trang.Scopes.Add(new("course:" + c.Id, $"{c.Title} ({soTaiLieuTheoKhoa.GetValueOrDefault(c.Id)} tài liệu)", NhomKhoa));

        // Gộp cả hai nguồn, tài liệu của tôi ghi sau để thắng khi trùng mã.
        foreach (var d in cuaKhoa) trang.DocTitles[d.Id] = d.Title;
        foreach (var d in cuaToi) trang.DocTitles[d.Id] = d.Title;

        if (current.DocumentId is Guid maTaiLieu)
        {
            trang.CurrentScope = "doc:" + maTaiLieu;
            // Tài liệu đang mở có thể KHÔNG nằm trong danh sách (tài liệu khoá học mở từ trang khoá, hoặc tài liệu
            // chưa xử lý xong) — thêm một mục để ô chọn không hiện sai giá trị.
            if (trang.Scopes.All(o => o.Value != trang.CurrentScope))
                trang.Scopes.Add(new(trang.CurrentScope, current.DocumentTitle ?? "Tài liệu đang mở", NhomTaiLieu));
            trang.ScopeDescription = "Đang hỏi trên một tài liệu: " + (current.DocumentTitle ?? "tài liệu đang mở");
            trang.ShowDocumentNames = false;
        }
        else if (current.CourseId is Guid maKhoaDangMo)
        {
            trang.CurrentScope = "course:" + maKhoaDangMo;
            if (trang.Scopes.All(o => o.Value != trang.CurrentScope))
                trang.Scopes.Add(new(trang.CurrentScope, current.CourseTitle ?? "Khoá học đang mở", NhomKhoa));
            var soTl = soTaiLieuTheoKhoa.GetValueOrDefault(maKhoaDangMo);
            trang.ScopeDescription = $"Đang hỏi trên cả khoá học: {current.CourseTitle} — {soTl} tài liệu đã sẵn sàng";
            trang.ShowDocumentNames = true;
            // 🔧 (2026-12-07, đợt 49) Lời chào không nhắc lại phạm vi — dòng ScopeDescription ngay trên đã ghi tên khoá và số
            // tài liệu. Bản cũ nói hai lần cùng một ý, và xưng "mình" trong khi trang khác không xưng.
            trang.Greeting = soTl == 0
                ? "Khoá học này chưa có tài liệu nào sẵn sàng để hỏi."
                : "Câu trả lời ghi rõ mỗi ý lấy từ tài liệu nào; bấm số nguồn để xem đoạn gốc.";
            trang.InputPlaceholder = "Hỏi về nội dung của cả khoá học...";
        }
        else
        {
            trang.CurrentScope = "all";
            trang.ScopeDescription = cuaToi.Count == 0
                ? "Chưa có tài liệu nào sẵn sàng"
                : $"Đang hỏi trên mọi tài liệu của bạn ({cuaToi.Count})";
            trang.ShowDocumentNames = true;
            if (cuaToi.Count > 1)
                trang.Greeting = "Câu trả lời ghi rõ mỗi ý lấy từ tài liệu nào. Muốn hỏi sâu một tài liệu, chọn nó ở ô Phạm vi.";
            else if (cuaToi.Count == 0)
                trang.Greeting = "Tải tài liệu lên ở trang Tài liệu để bắt đầu hỏi. Câu trả lời chỉ dựa trên tài liệu của bạn.";
        }
    }
}
