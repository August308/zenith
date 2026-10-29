using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Caching.Memory;
using Zenith.Application.Features.Analysis.Queries;

namespace Zenith.Application.Features.Analysis;

/// <summary>
/// 🆕 (2026-09-19, đợt 16) Kho đồ thị tiên quyết trong bộ nhớ tiến trình.
///
/// ━━ KHOÁ ĐỆM GỒM CẢ BỘ CHỦ ĐỀ, KHÔNG CHỈ userId ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
/// Nếu chỉ lấy userId làm khoá thì người học tải thêm một tài liệu mới — sinh ra chủ đề mới —
/// vẫn nhận lại đồ thị cũ không hề biết tới những chủ đề đó, và phần gốc rễ im lặng bỏ sót
/// đúng phần kiến thức vừa thêm. Băm danh sách chủ đề vào khoá làm việc đó tự sửa: bộ chủ đề
/// đổi ⇒ khoá đổi ⇒ dựng lại.
///
/// Danh sách được SẮP XẾP trước khi băm, vì thứ tự chủ đề phụ thuộc thứ tự truy vấn chứ không
/// mang ý nghĩa gì — không sắp thì cùng một bộ chủ đề vẫn ra hai khoá khác nhau và đồ thị bị
/// dựng lại vô ích (tốn tiền gọi mô hình).
///
/// ━━ VÌ SAO KHÔNG LƯU XUỐNG CƠ SỞ DỮ LIỆU ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
/// Đây là dữ liệu SUY RA ĐƯỢC: mất thì dựng lại bằng một lời gọi. Thêm bảng cho nó là thêm
/// migration, thêm chỗ để dữ liệu cũ mâu thuẫn với chủ đề mới. Cái giá phải trả: khởi động
/// lại máy chủ thì người mở trang đầu tiên chờ thêm vài giây. Đổi được.
/// </summary>
public class PrerequisiteMapCache : IPrerequisiteMapCache
{
    /// <summary>Giữ trong một ngày. Quan hệ tiên quyết là tính chất của môn học, không đổi nhanh.</summary>
    public static readonly TimeSpan Ttl = TimeSpan.FromHours(24);

    private readonly IMemoryCache _cache;

    public PrerequisiteMapCache(IMemoryCache cache) => _cache = cache;

    public IReadOnlyList<PrerequisiteMap.Edge>? TryGet(Guid userId, IReadOnlyList<string> topics)
        => _cache.TryGetValue(Khoa(userId, topics), out IReadOnlyList<PrerequisiteMap.Edge>? v) ? v : null;

    public void Set(Guid userId, IReadOnlyList<string> topics, IReadOnlyList<PrerequisiteMap.Edge> edges)
        => _cache.Set(Khoa(userId, topics), edges, new MemoryCacheEntryOptions
        {
            AbsoluteExpirationRelativeToNow = Ttl,
            // Khai báo Size dù hiện tại AddMemoryCache() chưa đặt SizeLimit: nếu sau này có
            // đặt trần, MỘT mục thiếu Size là IMemoryCache ném lỗi ngay lúc ghi. Khai sẵn thì
            // việc bật trần về sau chỉ là sửa một dòng ở Program.cs, không phải đi soát lại
            // từng chỗ dùng đệm.
            Size = 1
        });

    /// <summary>Khoá đệm: userId + vân tay của BỘ chủ đề (đã sắp xếp).</summary>
    private static string Khoa(Guid userId, IReadOnlyList<string> topics)
    {
        var noi = string.Join("\u001f", topics.OrderBy(t => t, StringComparer.Ordinal));
        var bam = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(noi)))[..16];
        return $"prereq:{userId:N}:{bam}";
    }
}
