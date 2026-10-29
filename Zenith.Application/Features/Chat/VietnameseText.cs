using System.Globalization;
using System.Text;

namespace Zenith.Application.Features.Chat;

/// <summary>
/// 🆕 (2026-09-01) Tách từ và lọc từ dừng cho tiếng Việt — phục vụ nhánh tìm kiếm theo TỪ KHOÁ
/// của RAG lai (hybrid search).
///
/// ━━ VÌ SAO CẦN NHÁNH TỪ KHOÁ ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
/// Trước nâng cấp, RAG của Zenith chỉ có MỘT đường tìm kiếm: embedding + cosine trong Qdrant.
/// Tìm theo ngữ nghĩa rất mạnh với câu hỏi diễn giải ("cách máy tính chia nhỏ dữ liệu để gửi
/// đi"), nhưng lại YẾU đúng ở chỗ sinh viên hay hỏi nhất: mã định danh và thuật ngữ hiếm.
/// Hỏi "RFC 793 nói gì?" hay "lỗi CS1503 là gì?" thì vector của "RFC 793" gần như không khác
/// vector của "RFC 791" — embedding nén ngữ nghĩa nên đánh mất chính xác con số. Tìm theo từ
/// khoá thì ngược lại: khớp chuỗi chính xác, nhưng mù ngữ nghĩa.
/// Ghép hai nhánh (xem HybridSearch.cs) lấy được điểm mạnh của cả hai — đây là kiến trúc
/// truy hồi tiêu chuẩn của các hệ RAG hiện đại.
///
/// ━━ VỀ TÁCH TỪ TIẾNG VIỆT ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
/// Tiếng Việt viết rời từng ÂM TIẾT ("máy tính" là 2 âm tiết, 1 từ), nên tách theo khoảng
/// trắng cho ra âm tiết chứ không phải từ. Ở đây chấp nhận điều đó một cách có ý thức: BM25
/// tính điểm theo tần suất, và "máy" + "tính" cùng xuất hiện vẫn đẩy đúng đoạn lên đầu.
/// Muốn chuẩn hơn thì cần thư viện tách từ (VnCoreNLP/underthesea) — chạy trên JVM/Python,
/// kéo theo một phụ thuộc nặng nằm ngoài phạm vi đồ án. Ghi rõ ở đây để không ai tưởng là
/// đã bỏ sót.
/// </summary>
public static class VietnameseText
{
    /// <summary>
    /// Từ dừng tiếng Việt + một ít tiếng Anh hay lẫn trong tài liệu kỹ thuật.
    /// Loại chúng đi vì chúng xuất hiện ở gần như MỌI đoạn, nên vừa không giúp phân biệt đoạn
    /// nào liên quan, vừa làm loãng điểm BM25.
    /// </summary>
    private static readonly HashSet<string> StopWords = new(StringComparer.OrdinalIgnoreCase)
    {
        // Giữ cả biến thể KHÔNG DẤU của vài từ hay gặp ("la", "cua", "khong"...) vì người dùng
        // thỉnh thoảng gõ không dấu; tách từ thì giữ nguyên dấu, nên hai dạng là hai token khác nhau.
        "là","la","và","va","của","cua","có","co","không","khong","được","duoc","cho","với","voi",
        "các","cac","những","nhung","này","đó","đã","sẽ",
        "một","hai","người","khi","thì","mà","ở","trong","ra","vào","đến","từ","về","như",
        "để","nếu","hoặc","cũng","rất","nhiều","ít","tôi","bạn","mình","chúng","họ","nó",
        "gì","nào","sao","vì","bởi","nên","phải","hơn","nữa","lại","vẫn","đang","bị","do",
        "trên","dưới","giữa","sau","trước","cùng","theo","tại","bằng","hay","chỉ","thêm",
        "hãy","xin","vui","lòng","ạ","nhé","ơi","đi","rồi","chưa","xem","biết","nói","cái",
        "the","a","an","of","and","or","to","in","is","are","for","on","at","it","that","this",
        "what","how","why","which","be","was","were","by","with","as","from"
    };

    /// <summary>
    /// Chuẩn hoá + tách thành danh sách token.
    /// Giữ NGUYÊN dấu tiếng Việt (bỏ dấu sẽ làm "má" = "mà" = "ma", gây khớp nhầm), chỉ
    /// chuyển thường và bỏ dấu câu. Giữ lại chữ số và dấu gạch dưới vì mã định danh kỹ thuật
    /// (RFC793, CS1503, TCP_NODELAY) chính là thứ nhánh từ khoá sinh ra để bắt.
    /// </summary>
    public static List<string> Tokenize(string? text)
    {
        var tokens = new List<string>();
        if (string.IsNullOrWhiteSpace(text)) return tokens;

        var normalized = text.Normalize(NormalizationForm.FormC).ToLowerInvariant();
        var buffer = new StringBuilder();

        foreach (var ch in normalized)
        {
            var category = CharUnicodeInfo.GetUnicodeCategory(ch);
            var isWordChar = char.IsLetterOrDigit(ch)
                             || category == UnicodeCategory.NonSpacingMark   // dấu tổ hợp
                             || ch == '_';

            if (isWordChar) buffer.Append(ch);
            else if (buffer.Length > 0) { tokens.Add(buffer.ToString()); buffer.Clear(); }
        }
        if (buffer.Length > 0) tokens.Add(buffer.ToString());

        return tokens;
    }

    /// <summary>Tách từ rồi bỏ từ dừng và token quá ngắn — dùng cho phía CÂU HỎI.</summary>
    public static List<string> ExtractKeywords(string? text, int maxKeywords = 12)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var keywords = new List<string>();

        foreach (var token in Tokenize(text))
        {
            if (token.Length < 2 && !char.IsDigit(token[0])) continue;   // "5" giữ, "à" bỏ
            if (StopWords.Contains(token)) continue;
            if (!seen.Add(token)) continue;
            keywords.Add(token);
            if (keywords.Count >= maxKeywords) break;
        }

        return keywords;
    }

    /// <summary>Có phải từ dừng không — để BM25 bỏ qua khi đếm tần suất.</summary>
    public static bool IsStopWord(string token) => StopWords.Contains(token);
}
