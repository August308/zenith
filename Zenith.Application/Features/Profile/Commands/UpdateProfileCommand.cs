using Microsoft.Extensions.Logging;
using Zenith.Application.Common;
using Zenith.Application.Common.DTOs.Profile;
using Zenith.Application.Common.Interfaces;
using Zenith.Domain.Interfaces;

namespace Zenith.Application.Features.Profile.Commands;

public class UpdateProfileCommand
{
    public Guid UserId { get; set; }
    public string FullName { get; set; } = string.Empty;

    /// <summary>
    /// Ảnh đại diện mới — null nghĩa là người dùng không đổi ảnh lần này.
    /// Dùng Stream chứ KHÔNG dùng IFormFile: IFormFile là kiểu của ASP.NET Core, nếu để nó ở
    /// đây thì tầng Application phải tham chiếu tới tầng Web — ngược chiều phụ thuộc của Clean
    /// Architecture. Controller có nhiệm vụ mở stream rồi truyền vào (♻️ đúng cách
    /// UploadDocumentCommand đang làm).
    /// </summary>
    public Stream? AvatarStream { get; set; }
    public string? AvatarFileName { get; set; }
    public long AvatarSize { get; set; }
}

/// <summary>
/// 🆕 (2026-08-29) F-AU-06 — sửa tên hiển thị và đổi ảnh đại diện.
/// Ảnh lên Cloudinary vào thư mục "zenith/avatars/{userId}" — đúng quy ước đã ghi sẵn trong
/// chú thích của IStorageService từ đầu nhưng chưa có ai dùng tới.
/// </summary>
public class UpdateProfileCommandHandler
{
    private const long MaxAvatarBytes = 5 * 1024 * 1024;   // 5MB — ảnh đại diện không cần lớn hơn
    private static readonly string[] AllowedExtensions = { ".jpg", ".jpeg", ".png", ".webp", ".gif" };

    private readonly IUnitOfWork _uow;
    private readonly IStorageService _storage;

    // 🔧 (2026-11-23, đợt 43) Ghi lỗi tải ảnh vào nhật ký thay vì dán ex.Message lên màn hình (xem ThongBaoAi).
    private readonly ILogger<UpdateProfileCommandHandler>? _logger;

    public UpdateProfileCommandHandler(IUnitOfWork uow, IStorageService storage, ILogger<UpdateProfileCommandHandler>? logger = null)
    {
        _uow = uow; _storage = storage; _logger = logger;
    }

    public async Task<Result<ProfileDto>> HandleAsync(UpdateProfileCommand command, CancellationToken ct = default)
    {
        var name = (command.FullName ?? string.Empty).Trim();
        if (name.Length < 2)
            return Result<ProfileDto>.ValidationError(new List<string> { "Họ và tên phải có ít nhất 2 ký tự" });
        if (name.Length > 128)
            return Result<ProfileDto>.ValidationError(new List<string> { "Họ và tên không được quá 128 ký tự" });

        var user = await _uow.Users.GetByIdAsync(command.UserId, ct);
        if (user == null) return Result<ProfileDto>.NotFound("Không tìm thấy tài khoản");

        user.FullName = name;

        // Chỉ xử lý ảnh khi người dùng thực sự chọn file mới
        if (command.AvatarStream != null && command.AvatarSize > 0)
        {
            var ext = Path.GetExtension(command.AvatarFileName ?? string.Empty).ToLowerInvariant();
            if (!AllowedExtensions.Contains(ext))
                return Result<ProfileDto>.ValidationError(new List<string> { "Ảnh đại diện phải là JPG, PNG, WEBP hoặc GIF" });
            if (command.AvatarSize > MaxAvatarBytes)
                return Result<ProfileDto>.ValidationError(new List<string> { "Ảnh đại diện không được vượt quá 5MB" });

            try
            {
                user.AvatarUrl = await _storage.UploadAsync(
                    command.AvatarStream,
                    command.AvatarFileName ?? "avatar" + ext,
                    "zenith/avatars/" + command.UserId,
                    ct);
            }
            catch (Exception ex)
            {
                _logger?.LogWarning(ex, "Tải ảnh đại diện thất bại");
                // Tên vẫn nên được lưu dù ảnh hỏng — không bắt người dùng nhập lại từ đầu
                await _uow.Users.UpdateAsync(user, ct);
                await _uow.SaveChangesAsync(ct);
                return Result<ProfileDto>.Failure("Đã lưu tên, nhưng chưa tải được ảnh lên — thử lại sau ít phút.");
            }
        }

        await _uow.Users.UpdateAsync(user, ct);
        await _uow.SaveChangesAsync(ct);

        await _uow.ActivityLogs.LogAsync(command.UserId, "UpdateProfile", null, ct);
        await _uow.SaveChangesAsync(ct);

        return Result<ProfileDto>.Success(new ProfileDto
        {
            Id        = user.Id,
            FullName  = user.FullName,
            Email     = user.Email,
            AvatarUrl = user.AvatarUrl
        }, "Đã lưu hồ sơ");
    }
}
