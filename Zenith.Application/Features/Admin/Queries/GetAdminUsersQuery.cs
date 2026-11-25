using Zenith.Application.Common;
using Zenith.Domain.Interfaces;
using Zenith.Domain.Interfaces.Repositories;

namespace Zenith.Application.Features.Admin.Queries;

/// <summary>
/// 🆕 (2026-11-23, đợt 43) Trang quản trị người dùng: tìm + phân trang ở cơ sở dữ liệu, trả DTO không có cột bí mật.
/// Thay cho AdminController.Users cũ (kéo cả bảng Users về bộ nhớ, đưa thẳng entity User — kèm PasswordHash — vào view).
/// </summary>
public class GetAdminUsersQuery
{
    public string? Query { get; set; }
    public int Page { get; set; } = 1;
}

public sealed class AdminUsersPageDto
{
    /// <summary>50 dòng/trang: đủ cho một lớp, trang vẫn nhẹ khi hệ thống có vài nghìn tài khoản.</summary>
    public const int PageSize = 50;

    public IReadOnlyList<UserListItem> Rows { get; init; } = Array.Empty<UserListItem>();
    public string Query { get; init; } = string.Empty;
    public int Page { get; init; } = 1;
    public int Total { get; init; }
    public int TotalPages => Math.Max(1, (int)Math.Ceiling(Total / (double)PageSize));
}

public class GetAdminUsersQueryHandler
{
    private readonly IUnitOfWork _uow;
    public GetAdminUsersQueryHandler(IUnitOfWork uow) { _uow = uow; }

    /// <summary>Trang lớn nhất mà (trang - 1) * PageSize vẫn nằm trong int.</summary>
    private const int TrangToiDa = int.MaxValue / AdminUsersPageDto.PageSize;

    public async Task<Result<AdminUsersPageDto>> HandleAsync(GetAdminUsersQuery query, CancellationToken ct = default)
    {
        var tu = (query.Query ?? string.Empty).Trim();
        // Kẹp số trang: ?page=0 hay ?page=-5 trên URL không được thành OFFSET âm (SQL Server ném lỗi ⇒ 500).
        // 🔧 (2026-11-24, đợt 44) Kẹp cả CẬN TRÊN: (page - 1) * 50 tính bằng int, ?page=2147483647 tràn số thành OFFSET
        // âm ⇒ 500 y như trên. Trang vượt quá số trang thật (sửa URL, hoặc đổi bộ lọc khi đang ở trang 9) thì đưa về
        // trang cuối thay vì một bảng trống kèm "Trang 999 / 2".
        var trang = Math.Clamp(query.Page, 1, TrangToiDa);
        var kq = await _uow.Users.SearchAsync(tu, (trang - 1) * AdminUsersPageDto.PageSize, AdminUsersPageDto.PageSize, ct);
        var soTrang = Math.Max(1, (int)Math.Ceiling(kq.Total / (double)AdminUsersPageDto.PageSize));
        if (trang > soTrang)
        {
            trang = soTrang;
            kq = await _uow.Users.SearchAsync(tu, (trang - 1) * AdminUsersPageDto.PageSize, AdminUsersPageDto.PageSize, ct);
        }
        return Result<AdminUsersPageDto>.Success(new AdminUsersPageDto { Rows = kq.Rows, Query = tu, Page = trang, Total = kq.Total });
    }
}
