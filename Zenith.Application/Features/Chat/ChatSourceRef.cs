namespace Zenith.Application.Features.Chat;

/// <summary>
/// 🆕 (2026-09-01, đợt 2) Tham chiếu tới ĐOẠN TÀI LIỆU đã dùng để trả lời, ở dạng bấm được.
///
/// ━━ VẤN ĐỀ ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
/// Dưới mỗi câu trả lời của AI đang có mấy con chip "Đoạn #3, Đoạn #7". Bấm vào không ra gì
/// cả — chúng chỉ là chữ. Nghĩa là người học KHÔNG có cách nào kiểm chứng câu trả lời, trong
/// khi <b>chống bịa đặt chính là lý do tồn tại của RAG</b>. Một hệ thống bảo "tôi lấy từ đoạn
/// 3" mà không cho xem đoạn 3 thì không khác gì bảo "tin tôi đi".
///
/// ━━ VÌ SAO TRƯỚC ĐÂY KHÔNG BẤM ĐƯỢC ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
/// SourceChunksJson chỉ lưu SỐ THỨ TỰ đoạn ("3"), không lưu đoạn đó thuộc TÀI LIỆU nào. Với
/// một con số trần trụi thì máy chủ không tra ngược ra nội dung được. Từ nay lưu đủ cặp
/// <c>{documentId}:{chunkIndex}</c>.
///
/// ━━ TƯƠNG THÍCH NGƯỢC ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
/// Mọi tin nhắn đã lưu từ trước đều mang dạng cũ ("3") và sẽ còn nằm trong DB rất lâu.
/// <see cref="Parse"/> đọc được CẢ HAI dạng: dạng cũ vẫn hiện chip bình thường, chỉ là không
/// bấm được (<see cref="IsClickable"/> = false). Không cần migration, không mất dữ liệu, và
/// lịch sử chat cũ không bị vỡ.
///
/// Hàm thuần ⇒ test được trực tiếp.
/// </summary>
public readonly record struct ChatSourceRef(Guid? DocumentId, int ChunkIndex)
{
    /// <summary>Ký tự ngăn cách. Dùng ':' vì GUID không bao giờ chứa nó.</summary>
    public const char Separator = ':';

    /// <summary>Dựng chuỗi để lưu vào SourceChunksJson.</summary>
    public static string Format(Guid documentId, int chunkIndex)
        => documentId == Guid.Empty
            ? chunkIndex.ToString()
            : documentId.ToString() + Separator + chunkIndex;

    /// <summary>
    /// Đọc một mục trong SourceChunksJson. Nhận cả dạng mới "guid:3" lẫn dạng cũ "3".
    /// Chuỗi hỏng hoàn toàn thì trả về đoạn số 0 không bấm được — không bao giờ ném lỗi, vì
    /// dữ liệu này chỉ để hiển thị và không đáng làm vỡ cả trang lịch sử chat.
    /// </summary>
    public static ChatSourceRef Parse(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return new ChatSourceRef(null, 0);

        var text = raw.Trim();
        var sep = text.LastIndexOf(Separator);

        if (sep <= 0)
            return new ChatSourceRef(null, int.TryParse(text, out var legacy) ? legacy : 0);

        var docPart = text[..sep];
        var idxPart = text[(sep + 1)..];

        if (Guid.TryParse(docPart, out var docId) && int.TryParse(idxPart, out var index))
            return new ChatSourceRef(docId, index);

        return new ChatSourceRef(null, int.TryParse(idxPart, out var fallback) ? fallback : 0);
    }

    /// <summary>Nhãn hiển thị trên chip.</summary>
    public string Display => "Đoạn #" + ChunkIndex;

    /// <summary>Có đủ thông tin để tra ngược nội dung không (tin nhắn cũ thì không).</summary>
    public bool IsClickable => DocumentId.HasValue && DocumentId.Value != Guid.Empty;
}
