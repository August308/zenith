namespace Zenith.Application.Common.Interfaces;

/// <summary>
/// 🆕 (2026-09-01) Xếp hạng lại (rerank) các đoạn ứng viên bằng mô hình cross-encoder.
///
/// ━━ VÌ SAO CẦN THÊM MỘT BƯỚC NỮA ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
/// Embedding (bi-encoder) mã hoá câu hỏi và đoạn văn RIÊNG RẼ thành hai vector rồi so cosine.
/// Cách này bắt buộc phải như vậy để tìm nhanh trong hàng triệu đoạn — nhưng cái giá là mô
/// hình không bao giờ được NHÌN câu hỏi và đoạn văn cùng lúc, nên không nắm được quan hệ tinh
/// tế giữa hai bên (phủ định, điều kiện, "A gây ra B" so với "B gây ra A").
///
/// Rerank dùng cross-encoder: nhét CẢ câu hỏi VÀ đoạn văn vào cùng một lượt suy luận rồi chấm
/// điểm liên quan. Chính xác hơn hẳn, nhưng đắt gấp nhiều lần — nên chỉ dùng được ở bước hai,
/// trên vài chục ứng viên mà bước một đã lọc ra. Đây đúng là kiến trúc "truy hồi rồi xếp lại"
/// (retrieve-then-rerank) tiêu chuẩn của các hệ RAG chất lượng cao.
///
/// Trong Zenith: lấy ~20 đoạn từ bước tìm kiếm lai → rerank → giữ 5 đoạn tốt nhất đưa vào
/// prompt. Nhờ vậy prompt ngắn hơn mà chất lượng ngữ cảnh cao hơn.
///
/// ━━ PHẢI SUY BIẾN ĐƯỢC KHI KHÔNG DÙNG ĐƯỢC ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
/// Rerank là dịch vụ mạng ngoài, có thể hết hạn mức, sập, hoặc chưa cấu hoá khoá. Hợp đồng ở
/// đây là: hỏng thì KHÔNG được ném lỗi ra ngoài, mà trả về thứ tự ĐANG CÓ. Chat vẫn chạy,
/// chỉ là kém tinh hơn một chút. Ràng buộc này đến thẳng từ rủi ro R-11 trong tài liệu SRS
/// (không được để hệ thống chết vì một dịch vụ AI bên ngoài).
/// </summary>
public interface IRerankService
{
    /// <summary>Có cấu hình khoá và đang bật không. False ⇒ người gọi bỏ qua bước rerank.</summary>
    bool IsEnabled { get; }

    /// <summary>
    /// Chấm lại độ liên quan của <paramref name="documents"/> so với <paramref name="query"/>.
    /// </summary>
    /// <returns>
    /// Danh sách đã sắp giảm dần theo độ liên quan, mỗi phần tử mang CHỈ SỐ trong mảng
    /// <paramref name="documents"/> gốc. Trả về danh sách rỗng nghĩa là "không rerank được" —
    /// người gọi phải giữ nguyên thứ tự cũ chứ không được coi là "không có kết quả nào".
    /// </returns>
    Task<IReadOnlyList<RerankHit>> RerankAsync(
        string query,
        IReadOnlyList<string> documents,
        int topN,
        CancellationToken ct = default);
}

/// <param name="Index">Vị trí trong mảng documents đã truyền vào.</param>
/// <param name="RelevanceScore">Độ liên quan 0–1 do mô hình chấm.</param>
public record RerankHit(int Index, double RelevanceScore);
