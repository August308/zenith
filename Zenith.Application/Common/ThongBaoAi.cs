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

    /// <summary>
    /// 🆕 (2026-12-09, đợt 50) Câu báo khi việc xử lý tài liệu chạy nền hỏng, chọn theo BƯỚC đang chạy lúc hỏng
    /// (số bước giống thanh tiến độ của DocumentProcessingJob: 1 tải tệp về · 2 đọc chữ · 3–8 chia đoạn, AI, lưu).
    ///
    /// ━━ VÌ SAO ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
    /// Đợt 43 thêm lớp này để học sinh không phải đọc <c>ex.Message</c>, nhưng sót DocumentProcessingJob: tài liệu hỏng
    /// vẫn hiện "Cohere embed API failed after 3 attempts" hay "Document is encrypted" ngay trên trang Tài liệu và trong
    /// thông báo — tiếng Anh, lộ tên nhà cung cấp, và không nói phải làm gì. Ba nhóm nguyên nhân cần ba lời khuyên khác
    /// nhau: tệp gốc không tải về được thì thử lại sau; tệp không đọc được thì có thử lại bao nhiêu lần cũng vậy, phải
    /// lưu lại tệp; còn lại (AI, CSDL) là trục trặc tạm thời. Chi tiết kỹ thuật vẫn nằm trong nhật ký.
    /// </summary>
    public static string XuLyTaiLieuHong(int buoc) => buoc switch
    {
        1 => "Chưa tải được tệp gốc từ kho lưu trữ. Bấm \"Xử lý lại\" sau ít phút; nếu vẫn lỗi, hãy xoá và tải tệp lên lại.",
        2 => "Không đọc được nội dung tệp — tệp có thể bị hỏng hoặc đặt mật khẩu. Hãy mở tệp trên máy, lưu lại thành bản thường rồi tải lên lại.",
        _ => "Chưa xử lý xong tài liệu — dịch vụ AI hoặc cơ sở dữ liệu tạm thời không phản hồi. Bấm \"Xử lý lại\" sau ít phút."
    };
}
