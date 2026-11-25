namespace Zenith.Application.Common;

/// <summary>
/// 🆕 (2026-11-23, đợt 43) Câu báo lỗi cho người dùng khi dịch vụ ngoài (AI, lưu trữ ảnh) hỏng.
///
/// Trước đây các handler ghép thẳng <c>ex.Message</c> vào thông báo: học sinh đọc được "Không gọi được AI để tạo
/// quiz: OpenRouter API failed after 3 attempts" hay nội dung một JsonException — tiếng Anh, kỹ thuật, có khi lộ
/// cả tên nhà cung cấp và đường dẫn nội bộ. Người dùng chỉ cần biết hai điều: việc gì chưa xong, và nên làm gì
/// tiếp. Chi tiết kỹ thuật vẫn được ghi vào nhật ký (GeminiAiService ghi lỗi gọi API; handler ghi lỗi đọc JSON).
/// </summary>
public static class ThongBaoAi
{
    /// <summary>Gọi AI thất bại (mạng, hết hạn mức, nhà cung cấp lỗi). <paramref name="viec"/>: "tạo quiz", "tạo thẻ"…</summary>
    public static string KhongGoiDuoc(string viec) => $"Chưa {viec} được — AI đang bận hoặc tạm thời không phản hồi. Thử lại sau ít phút.";

    /// <summary>AI trả lời nhưng sai định dạng. <paramref name="thu"/>: "câu hỏi", "thẻ"…</summary>
    public static string KhongDocDuoc(string thu) => $"AI trả về {thu} sai định dạng — bấm thử lại, lần sau thường sẽ được.";
}
