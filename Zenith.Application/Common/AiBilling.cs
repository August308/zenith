namespace Zenith.Application.Common;

/// <summary>🆕 (2026-12-17, đợt 55) Người trả token cho các lượt gọi AI đang diễn ra + chức năng đang dùng.</summary>
public sealed record AiPayer(Guid UserId, string Feature);

/// <summary>
/// 🆕 (2026-12-17, đợt 55) "AI đang chạy cho ai" — giá trị đi theo luồng async (AsyncLocal).
///
/// ━━ VÌ SAO KHÔNG TRUYỀN THAM SỐ ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
/// Có 20 handler gọi IAiService, nhiều cái gọi qua hai ba tầng (RagRetrievalService → viết lại câu hỏi). Thêm tham số
/// "userId" vào mọi phương thức của IAiService là sửa từng lời gọi — và handler thứ 21 viết sau sẽ quên, thành một
/// lối dùng AI miễn phí không ai thấy. AsyncLocal được đặt MỘT lần ở chỗ request đi vào (ZenithControllerBase) và ở
/// đầu job nền; mọi lời gọi AI bên dưới, kể cả Task.Run con, tự thấy nó.
///
/// ━━ PHẠM VI ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
/// <see cref="Begin"/> trả về một IDisposable; dispose là khôi phục giá trị trước đó. AsyncLocal tự cô lập theo luồng
/// async: request A đặt người trả A không bao giờ lọt sang request B đang chạy song song.
/// </summary>
public static class AiBilling
{
    private static readonly AsyncLocal<AiPayer?> Hien = new();

    public static AiPayer? Current => Hien.Value;

    public static IDisposable Begin(Guid userId, string feature)
    {
        var truoc = Hien.Value;
        Hien.Value = new AiPayer(userId, string.IsNullOrWhiteSpace(feature) ? "Khac" : feature);
        return new KhoiPhuc(truoc);
    }

    private sealed class KhoiPhuc : IDisposable
    {
        private readonly AiPayer? _truoc;
        private bool _xong;
        public KhoiPhuc(AiPayer? truoc) => _truoc = truoc;
        public void Dispose()
        {
            if (_xong) return;
            _xong = true;
            Hien.Value = _truoc;
        }
    }
}
