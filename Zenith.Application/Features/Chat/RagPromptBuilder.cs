namespace Zenith.Application.Features.Chat;

/// <summary>
/// 🆕 (2026-08-27) Gom phần "luật RAG" dùng chung giữa 2 đường gửi tin nhắn:
/// SendMessageCommandHandler (trả 1 cục, giữ lại làm phương án dự phòng) và
/// SendMessageStreamCommandHandler (streaming từng chữ).
///
/// Vì sao tách ra: 2 handler PHẢI dùng cùng ngưỡng điểm, cùng system prompt và cùng cách dựng
/// ngữ cảnh — nếu copy-paste 2 bản, chỉ cần sửa 1 bên là câu trả lời streaming và không
/// streaming khác nhau một cách khó hiểu. Toàn bộ hàm ở đây là hàm thuần (không I/O, không
/// trạng thái) nên an toàn để cả 2 nơi cùng gọi.
/// </summary>
public static class RagPromptBuilder
{
    /// <summary>
    /// 🔧 Ngưỡng cosine similarity tối thiểu để coi 1 đoạn là "đủ liên quan".
    /// SRS gốc ghi 0.6 nhưng đó là ngưỡng SAI với Cohere embed-v4.0 — tài liệu chính thức của
    /// Cohere cho thấy 1 kết quả ĐÚNG chỉ đạt ~0.35. Để 0.6 thì chat gần như luôn rơi vào
    /// nhánh fallback dù Qdrant tìm đúng đoạn. Giữ 0.2 (an toàn dưới 0.35).
    /// </summary>
    public const double ScoreThreshold = 0.2;

    /// <summary>
    /// System prompt bắt AI chỉ bám vào ngữ cảnh, không bịa. Viết không dấu có chủ đích —
    /// giảm rủi ro lỗi mã hoá khi đi qua nhiều lớp HTTP/JSON của OpenRouter.
    /// </summary>
    public const string SystemPrompt =
        "Ban la tro ly hoc tap AI cua Zenith. Chi tra loi dua tren NGU CANH duoc cung cap. " +
        "Neu ngu canh khong du de tra loi cau hoi, hay noi ro la tai lieu khong de cap, KHONG duoc bia dat thong tin. " +
        "Tra loi bang tieng Viet, ngan gon, ro rang, co the trich dan lai y chinh tu ngu canh. " +
        // 🆕 (2026-09-02, đợt 4) TRÍCH DẪN NỘI TUYẾN.
        //
        // Ngữ cảnh gửi lên đã được đánh số sẵn thành [Đoạn 1], [Đoạn 2]... (xem BuildContext),
        // nhưng trước đợt này không ai yêu cầu mô hình DÙNG những con số đó. Kết quả: người
        // học nhận một đoạn văn liền mạch và mấy cái chip nguồn ở cuối, không có cách nào biết
        // câu NÀO trong câu trả lời đến từ đoạn nào. Muốn kiểm chứng một ý cụ thể thì phải mở
        // cả ba đoạn ra dò — nên hầu như không ai kiểm chứng, và chống bịa đặt chính là lý do
        // tồn tại của RAG.
        //
        // Yêu cầu đánh dấu [1], [2] ngay sau mỗi ý giúp giao diện biến chúng thành nút bấm mở
        // đúng đoạn nguồn của riêng ý đó.
        "QUAN TRONG: sau MOI y lay tu tai lieu, ghi ngay so hieu doan nguon trong ngoac vuong, " +
        "vi du: \"TCP la giao thuc huong ket noi [1].\" Neu mot y dua tren nhieu doan thi ghi [1][2]. " +
        "Chi dung dung so hieu doan da duoc cung cap trong NGU CANH, KHONG duoc bia so. " +
        // 🔧 (2026-12-02, đợt 47) Hai điều thấy khi chạy thử trên web thật:
        //  ① Mô hình chép nhãn của ngữ cảnh thành "[Đoạn 1]" thay vì "[1]" — giao diện chỉ biến "[1]" thành nút bấm (giờ
        //    nhận cả hai, xem linkifyCitations), nhưng ghi đúng dạng ngắn thì câu trả lời gọn hơn.
        //  ② Mở đầu bằng "Chào bạn, tôi là trợ lý học tập AI của Zenith…" — câu thừa, và bộ kiểm bám nguồn đếm nó là một
        //    "ý không có trong tài liệu" ⇒ hiện cảnh báo "2/4 ý có trong tài liệu" cho một câu trả lời đúng hoàn toàn.
        "Ghi so trong ngoac vuong dang ngan [1], KHONG ghi chu \"Doan\". " +
        "KHONG chao hoi, KHONG tu gioi thieu, KHONG mo dau kieu \"Duoi day la cau tra loi\" — vao thang noi dung.";

    /// <summary>
    /// 🆕 (2026-09-03, đợt 5) SYSTEM PROMPT CHO CHẾ ĐỘ SOCRATIC.
    ///
    /// ━━ VÌ SAO CÓ CHẾ ĐỘ NÀY ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
    /// Một trợ lý luôn đưa đáp án ngay là một trợ lý dạy người học PHỤ THUỘC vào nó. Sinh viên
    /// đọc câu trả lời, thấy hợp lý, tưởng mình đã hiểu — rồi vào phòng thi không gọi ra được.
    /// Đây là "ảo tưởng thông hiểu", một hiệu ứng đã được ghi nhận rõ trong nghiên cứu giáo dục
    /// và là rủi ro lớn nhất của mọi trợ lý học tập bằng AI, kể cả Zenith.
    ///
    /// Chế độ Socratic đảo ngược: mô hình hỏi ngược để người học TỰ gọi kiến thức ra. Việc phải
    /// tự truy xuất mới là thứ tạo ra trí nhớ bền — cùng nguyên lý với FSRS ở phần flashcard,
    /// chỉ khác là áp dụng cho hội thoại.
    ///
    /// ━━ HAI RÀNG BUỘC BẮT BUỘC TRONG PROMPT ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
    /// ① VẪN PHẢI BÁM NGỮ CẢNH. Không được vì "đang dẫn dắt" mà bịa ra dữ kiện để hỏi — như
    ///    vậy là đổi một vấn đề (đưa đáp án quá sẵn) lấy một vấn đề tệ hơn nhiều (bịa đặt).
    /// ② PHẢI CÓ ĐƯỜNG THOÁT. Người học hỏi lại ba lần mà vẫn bí thì phải được trả lời thẳng.
    ///    Một trợ lý cố chấp hỏi ngược mãi sẽ bị tắt đi, và khi đó nó chẳng dạy được ai cả.
    ///
    /// Viết không dấu, cùng lý do với SystemPrompt ở trên.
    /// </summary>
    public const string SocraticSystemPrompt =
        "Ban la gia su Socratic cua Zenith. Nhiem vu cua ban KHONG phai la dua ra dap an, " +
        "ma la dat cau hoi de nguoi hoc TU tim ra cau tra loi. " +
        "QUY TAC: " +
        "1) Bat dau bang MOT cau hoi dan dat ngan, xoay quanh dieu nguoi hoc da biet. " +
        "2) Moi luot chi hoi MOT cau, khong hoi don dap nhieu cau cung luc. " +
        "3) Khi nguoi hoc tra loi dung mot phan, hay cong nhan phan dung roi hoi tiep vao phan con thieu. " +
        "4) Khi nguoi hoc tra loi sai, KHONG noi thang la sai; hay hoi mot cau khac khien ho tu nhan ra. " +
        "5) CHI dua vao NGU CANH duoc cung cap. Neu tai lieu khong de cap, hay noi ro dieu do, TUYET DOI khong bia du kien de hoi. " +
        "6) Neu nguoi hoc noi ro la ho chiu thua, ho bi bi, hoac ho yeu cau dap an truc tiep, " +
        "thi HAY TRA LOI THANG va day du ngay lap tuc, kem giai thich. Dung co chap hoi tiep. " +
        "Tra loi bang tieng Viet, giong than thien, ngan gon, moi luot khong qua 4 cau. " +
        "Sau moi y lay tu tai lieu, ghi so hieu doan trong ngoac vuong, vi du [1].";

    /// <summary>Ghép các đoạn đã lọc thành khối ngữ cảnh đánh số cho prompt.</summary>
    public static string BuildContext(IEnumerable<string> chunkContents)
        => string.Join("\n\n---\n\n", chunkContents.Select((c, i) => $"[Đoạn {i + 1}]\n{c}"));

    /// <summary>Ghép ngữ cảnh + câu hỏi thành prompt cuối gửi cho model.</summary>
    public static string BuildPrompt(string context, string question)
        => $"NGU CANH TU TAI LIEU:\n{context}\n\nCAU HOI CUA SINH VIEN: {question}";

    /// <summary>
    /// 🆕 (2026-09-01) Bản có kèm LỊCH SỬ HỘI THOẠI.
    ///
    /// Vì sao vẫn cần lịch sử ở đây dù câu hỏi ĐÃ được viết lại thành câu độc lập trước khi
    /// tìm kiếm: viết lại giải quyết bài toán TÌM ĐÚNG ĐOẠN, còn TRẢ LỜI thì vẫn cần biết đã
    /// nói gì. Ví dụ sinh viên hỏi tiếp "ngắn gọn hơn được không?" — câu viết lại giúp tìm lại
    /// đúng chủ đề, nhưng nếu mô hình không thấy câu trả lời dài vừa rồi thì nó không biết
    /// phải rút gọn CÁI GÌ. Hai việc khác nhau, cần cả hai.
    ///
    /// Thứ tự các khối là có chủ ý: lịch sử trước, ngữ cảnh tài liệu sau, câu hỏi cuối cùng.
    /// Đặt câu hỏi ở cuối vì các mô hình ngôn ngữ bám phần cuối prompt mạnh nhất — để câu hỏi
    /// lọt giữa hai khối văn bản dài là cách chắc chắn khiến nó bị lơ đi.
    /// </summary>
    public static string BuildPromptWithHistory(string context, string question, string historyBlock)
    {
        if (string.IsNullOrWhiteSpace(historyBlock))
            return BuildPrompt(context, question);

        return
            "LICH SU HOI THOAI TRUOC DO (chi de hieu ngu canh, KHONG phai nguon thong tin):\n" +
            historyBlock + "\n\n" +
            "NGU CANH TU TAI LIEU (nguon thong tin DUY NHAT de tra loi):\n" +
            context + "\n\n" +
            "CAU HOI CUA SINH VIEN: " + question;
    }

    /// <summary>
    /// Câu trả lời dự phòng khi KHÔNG có đoạn nào đủ liên quan — cố tình không gọi AI ở nhánh
    /// này để model không bịa nội dung ngoài tài liệu.
    /// </summary>
    public static string BuildNoContextAnswer(bool hasDocument)
        => BuildNoContextAnswer(hasDocument ? ScopeKind.Document : ScopeKind.AllMyDocuments);

    /// <summary>🆕 (2026-10-07, đợt 23) Ba phạm vi hỏi đáp — xem RagRetrievalService.Scope.</summary>
    public enum ScopeKind { AllMyDocuments, Document, Course }

    public static ScopeKind ScopeKindOf(Guid? documentId, Guid? courseId)
        => documentId.HasValue ? ScopeKind.Document
         : courseId.HasValue   ? ScopeKind.Course
         : ScopeKind.AllMyDocuments;

    /// <summary>
    /// 🔧 (2026-10-07, đợt 23) Câu dự phòng theo ĐÚNG phạm vi đang hỏi.
    ///
    /// Bản cũ, khi phiên không gắn tài liệu, bảo người học "hãy mở chat từ một tài liệu cụ thể" —
    /// tức là coi việc hỏi trên nhiều tài liệu như một thao tác sai. Nhưng truy hồi vốn đã quét mọi
    /// tài liệu của người hỏi từ đợt 01/09; câu trả lời đó chỉ hiện khi KHÔNG TÌM THẤY GÌ, và lúc ấy
    /// nó chỉ sai đường: người học có tài liệu, đã hỏi đúng chỗ, lại bị bảo đi chỗ khác.
    /// </summary>
    public static string BuildNoContextAnswer(ScopeKind kind) => kind switch
    {
        ScopeKind.Document =>
            "Mình chưa tìm thấy nội dung đủ liên quan trong tài liệu để trả lời chính xác câu hỏi này. Bạn thử hỏi cụ thể hơn về nội dung tài liệu, hoặc kiểm tra tài liệu đã xử lý xong (trạng thái \"Sẵn sàng\") chưa nhé.",
        ScopeKind.Course =>
            "Mình chưa tìm thấy nội dung đủ liên quan trong các tài liệu của khoá học này. Bạn thử diễn đạt cụ thể hơn, hoặc kiểm tra khoá đã có tài liệu ở trạng thái \"Sẵn sàng\" chưa nhé.",
        _ =>
            "Mình chưa tìm thấy nội dung đủ liên quan trong các tài liệu của bạn. Nếu bạn chưa tải tài liệu nào lên, hãy vào trang Tài liệu để tải; nếu đã có, thử hỏi cụ thể hơn hoặc chọn đúng một tài liệu ở ô \"Phạm vi\" phía trên khung chat."
    };
}
