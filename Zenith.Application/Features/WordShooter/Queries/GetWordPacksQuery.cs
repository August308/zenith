using Zenith.Application.Common;
using Zenith.Application.Common.DTOs.WordShooter;
using Zenith.Domain.Interfaces;

namespace Zenith.Application.Features.WordShooter.Queries;

public class GetWordPacksQuery { public Guid UserId { get; set; } }

/// <summary>
/// 🆕 (2026-09-29, đợt 20) Danh sách bộ thẻ của một người, kèm điểm cao nhất mỗi bộ.
/// </summary>
public class GetWordPacksQueryHandler
{
    private readonly IUnitOfWork _uow;
    public GetWordPacksQueryHandler(IUnitOfWork uow) { _uow = uow; }

    public async Task<Result<List<WordPackDto>>> HandleAsync(GetWordPacksQuery query, CancellationToken ct = default)
    {
        var packs = await _uow.WordPacks.GetByUserIdAsync(query.UserId, ct);

        // ── Điểm cao nhất: MỘT truy vấn cho TẤT CẢ bộ, rồi gom trong bộ nhớ ────────────────
        //
        // Đã loại phương án "với mỗi bộ, truy vấn MAX(Score)": đó đúng là bài toán N+1 — 15 bộ
        // thành 16 lượt đi cơ sở dữ liệu. Triệu chứng nhìn thấy: trang danh sách bộ thẻ chậm dần
        // theo số bộ người học tạo, và chậm ở chỗ không ai nghĩ tới nên rất khó lần ra.
        //
        // Lấy hết ván của người này là an toàn về kích thước: mỗi ván một dòng nhỏ, một người
        // học chơi vài trăm ván là nhiều. Nếu về sau con số đó lớn thật thì thêm một phép gom
        // theo nhóm ở tầng repository — nhưng đừng làm trước khi đo.
        var runs = await _uow.WordShooterRuns.FindAsync(r => r.UserId == query.UserId, ct);

        var caoNhat = new Dictionary<Guid, int>();
        var soLan = new Dictionary<Guid, int>();
        foreach (var r in runs)
        {
            soLan[r.WordPackId] = soLan.GetValueOrDefault(r.WordPackId) + 1;
            if (!caoNhat.TryGetValue(r.WordPackId, out var cu) || r.Score > cu)
                caoNhat[r.WordPackId] = r.Score;
        }

        // ── Tên tài liệu nguồn ─────────────────────────────────────────────────────────────
        //
        // 🔧 (2026-09-29, đợt 20 — lượt soi thứ tư) Tra theo ĐÚNG TẬP Id cần, không phải
        // Documents.GetByUserIdAsync.
        //
        // Bản đầu dùng GetByUserIdAsync, mà hàm đó lọc d.UserId == userId. Nhưng bộ thẻ được phép
        // tạo từ tài liệu của NGƯỜI KHÁC — tài liệu khoá học mình đang ghi danh, qua
        // CourseRules.CanReadDocumentAsync. Hậu quả nhìn thấy: tạo bộ từ tài liệu khoá học thì màn
        // hình báo "Đã tạo bộ …" rồi quay về danh sách, và ở đó tên tài liệu nguồn BIẾN MẤT.
        //
        // Cách này còn rẻ hơn bản cũ: chỉ lấy đúng vài tài liệu được trỏ tới, không lấy cả thư viện.
        var idTaiLieu = packs.Where(p => p.DocumentId.HasValue)
            .Select(p => p.DocumentId!.Value).Distinct().ToList();
        var tenTaiLieu = idTaiLieu.Count == 0
            ? new Dictionary<Guid, string>()
            : (await _uow.Documents.FindAsync(d => idTaiLieu.Contains(d.Id), ct))
                .ToDictionary(d => d.Id, d => d.Title);

        var ds = packs.Select(p => new WordPackDto
        {
            Id = p.Id,
            Name = p.Name,
            Request = p.Request,
            DocumentId = p.DocumentId,
            DocumentTitle = p.DocumentId.HasValue && tenTaiLieu.TryGetValue(p.DocumentId.Value, out var t) ? t : null,
            // Đếm thẻ CHƠI ĐƯỢC, không phải tổng thẻ — xem WordPackDto.ItemCount. Dùng chính
            // WordShooterRules.IsPlayable mà lúc dựng ván dùng, nên hai nơi không thể nói hai số.
            ItemCount = p.Items.Count(i => WordShooterRules.IsPlayable(i.Prompt, i.Answer)),
            RawCount = p.RawCount,
            CreatedAt = p.CreatedAt,
            BestScore = caoNhat.TryGetValue(p.Id, out var bs) ? bs : null,
            PlayCount = soLan.GetValueOrDefault(p.Id)
        }).ToList();

        return Result<List<WordPackDto>>.Success(ds);
    }
}
