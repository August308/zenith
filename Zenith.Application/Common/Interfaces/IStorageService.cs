namespace Zenith.Application.Common.Interfaces;

/// <summary>
/// Interface cho file storage service.
/// 🆕 Zenith: Cloudinary — EduRAG lưu file local vào wwwroot/uploads.
/// Tránh disk space vấn đề, có CDN, URL persistent.
/// </summary>
public interface IStorageService
{
    /// <summary>
    /// Upload file lên Cloudinary, trả về secure URL.
    /// Folder: "zenith/documents/{userId}" cho documents.
    /// Folder: "zenith/avatars/{userId}" cho avatars.
    /// </summary>
    Task<string> UploadAsync(Stream stream, string fileName, string folder, CancellationToken ct = default);

    /// <summary>Xóa file khỏi Cloudinary theo publicId.</summary>
    Task DeleteAsync(string publicId, CancellationToken ct = default);

    /// <summary>Lấy stream của file từ URL — dùng trong Hangfire job để download về process.</summary>
    Task<Stream> DownloadAsync(string url, CancellationToken ct = default);
}
