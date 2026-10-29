using System.Text;
using System.Text.Json;

namespace Zenith.Application.Features.Documents;

/// <summary>
/// 🆕 (2026-10-07, đợt 23) "BẢN TÓM LƯỢC ĐỂ HỌC" của một tài liệu: các ý chính, thuật ngữ cần
/// nhớ, và vài câu hỏi để bắt đầu. Phần thuần — dựng prompt, đọc JSON trả về, lưu/đọc lại.
///
/// ━━ VÌ SAO CẦN, KHI ĐÃ CÓ Document.Summary ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
/// Document.Summary là MỘT ĐOẠN VĂN 150–200 chữ sinh lúc xử lý tài liệu. Nó trả lời "tài liệu
/// này nói về gì", nhưng không trả lời câu người học thật sự cần ngay sau khi tải lên: "tôi
/// nên bắt đầu từ đâu". Đọc xong đoạn văn, họ vẫn đứng trước một ô chat trống và phải tự nghĩ
/// ra câu hỏi đầu tiên — bước khó nhất với một tài liệu mình chưa đọc.
///
/// Bản tóm lược có CẤU TRÚC để mỗi phần dẫn tới một việc làm được ngay: ý chính để đọc lướt,
/// thuật ngữ để biết phải thuộc gì, câu hỏi gợi ý để bấm một cái là hỏi luôn.
///
/// ━━ SINH MỘT LẦN, KHI CÓ NGƯỜI CẦN ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
/// Không sinh lúc xử lý tài liệu: đó là thêm một lượt gọi mô hình cho MỌI tài liệu, kể cả
/// những tài liệu không ai mở trang chi tiết. Sinh khi người học bấm nút, rồi lưu vào
/// Document.StudyBriefJson — lần sau mở là có ngay, không tốn gì.
/// </summary>
public static class StudyBrief
{
    public const int KeyPointCount = 5;
    public const int MaxTerms = 8;
    public const int QuestionCount = 5;

    /// <summary>Dưới ngần này ý chính thì coi như mô hình trả lời hỏng — không lưu, để người học bấm lại.</summary>
    public const int MinUsableKeyPoints = 3;

    public const int MaxPointChars = 400;
    public const int MaxTermChars = 80;
    public const int MaxDefinitionChars = 300;
    public const int MaxQuestionChars = 220;

    public sealed record Term(string Name, string Meaning);

    public sealed record Brief(IReadOnlyList<string> KeyPoints, IReadOnlyList<Term> Terms, IReadOnlyList<string> Questions)
    {
        // Kiểm null: bản đọc lại từ JSON thiếu trường (ví dụ "{}") có KeyPoints = null — bộ đọc JSON
        // gọi hàm dựng với giá trị mặc định cho tham số không có trong chuỗi.
        public bool IsUsable => KeyPoints != null && KeyPoints.Count >= MinUsableKeyPoints;
    }

    public const string SystemPrompt =
        "Bạn là trợ giảng soạn bản tóm lược giúp sinh viên bắt đầu học một tài liệu. Chỉ dùng thông tin CÓ TRONG nội dung được cung cấp. " +
        "Chỉ trả về JSON hợp lệ, không thêm lời dẫn, không dùng khối ```.";

    public static string BuildPrompt(string title, string sampledContent)
    {
        var sb = new StringBuilder();
        sb.Append("Tài liệu: \"").Append((title ?? "").Trim()).AppendLine("\"");
        sb.AppendLine();
        sb.AppendLine("Dựa CHỈ trên nội dung bên dưới, hãy soạn bản tóm lược gồm ba phần:");
        sb.Append("1. \"y_chinh\": đúng ").Append(KeyPointCount).AppendLine(" ý quan trọng nhất, mỗi ý một câu hoàn chỉnh, cụ thể (có khái niệm, con số, quan hệ nhân quả) — không viết kiểu \"tài liệu nói về…\".");
        sb.Append("2. \"thuat_ngu\": tối đa ").Append(MaxTerms).AppendLine(" thuật ngữ sinh viên phải nắm, mỗi mục gồm \"ten\" và \"nghia\" (giải thích một câu, theo cách tài liệu dùng).");
        sb.Append("3. \"cau_hoi\": đúng ").Append(QuestionCount).AppendLine(" câu hỏi mà sinh viên nên tự hỏi để hiểu sâu tài liệu; câu trả lời phải tìm được trong tài liệu; đi từ dễ tới khó.");
        sb.AppendLine("Viết cùng ngôn ngữ với tài liệu. Không bịa thông tin ngoài nội dung.");
        sb.AppendLine();
        sb.AppendLine("Trả về đúng một đối tượng JSON: {\"y_chinh\": [\"…\"], \"thuat_ngu\": [{\"ten\": \"…\", \"nghia\": \"…\"}], \"cau_hoi\": [\"…\"]}");
        sb.AppendLine();
        sb.AppendLine("=== NỘI DUNG ===");
        sb.AppendLine(sampledContent ?? "");
        return sb.ToString();
    }

    /// <summary>
    /// Đọc phản hồi của mô hình. Khoan dung với lớp vỏ (khối ```json, lời dẫn), chặt với nội dung
    /// (bỏ mục rỗng, bỏ trùng, cắt độ dài, giới hạn số lượng). Không bao giờ ném: hỏng thì trả
    /// một bản rỗng và <see cref="Brief.IsUsable"/> = false.
    /// </summary>
    public static Brief Parse(string? raw)
    {
        var rong = new Brief(Array.Empty<string>(), Array.Empty<Term>(), Array.Empty<string>());
        if (string.IsNullOrWhiteSpace(raw)) return rong;

        var dau = raw.IndexOf('{');
        var cuoi = raw.LastIndexOf('}');
        if (dau < 0 || cuoi <= dau) return rong;

        try
        {
            using var doc = JsonDocument.Parse(raw.Substring(dau, cuoi - dau + 1));
            var goc = doc.RootElement;
            if (goc.ValueKind != JsonValueKind.Object) return rong;

            var yChinh = DocDanhSachChu(goc, "y_chinh", MaxPointChars).Take(KeyPointCount).ToList();
            var cauHoi = DocDanhSachChu(goc, "cau_hoi", MaxQuestionChars).Take(QuestionCount).ToList();

            var thuatNgu = new List<Term>();
            if (goc.TryGetProperty("thuat_ngu", out var mang) && mang.ValueKind == JsonValueKind.Array)
            {
                var daCo = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (var muc in mang.EnumerateArray())
                {
                    if (muc.ValueKind != JsonValueKind.Object) continue;
                    var ten = Cat(Chu(muc, "ten"), MaxTermChars);
                    var nghia = Cat(Chu(muc, "nghia"), MaxDefinitionChars);
                    if (ten.Length == 0 || nghia.Length == 0 || !daCo.Add(ten)) continue;
                    thuatNgu.Add(new Term(ten, nghia));
                    if (thuatNgu.Count >= MaxTerms) break;
                }
            }

            return new Brief(yChinh, thuatNgu, cauHoi);
        }
        catch (JsonException)
        {
            return rong;
        }
    }

    private static readonly JsonSerializerOptions _json = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

    /// <summary>Dạng lưu vào Document.StudyBriefJson — định dạng riêng của mình, không phải JSON thô của mô hình.</summary>
    public static string Serialize(Brief brief) => JsonSerializer.Serialize(brief, _json);

    /// <summary>null khi cột trống, hỏng, hoặc bản lưu không dùng được.</summary>
    public static Brief? Deserialize(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return null;
        try
        {
            var b = JsonSerializer.Deserialize<Brief>(json, _json);
            if (b is not { IsUsable: true }) return null;
            // Hai danh sách phụ có thể thiếu trong bản lưu cũ/hỏng — trả danh sách rỗng chứ không
            // để null lọt ra view (view duyệt thẳng Terms và Questions).
            return new Brief(b.KeyPoints, b.Terms ?? Array.Empty<Term>(), b.Questions ?? Array.Empty<string>());
        }
        catch (JsonException) { return null; }
        catch (NotSupportedException) { return null; }
    }

    private static IEnumerable<string> DocDanhSachChu(JsonElement goc, string ten, int toiDaKyTu)
    {
        if (!goc.TryGetProperty(ten, out var mang) || mang.ValueKind != JsonValueKind.Array) yield break;

        var daCo = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var muc in mang.EnumerateArray())
        {
            if (muc.ValueKind != JsonValueKind.String) continue;
            var chu = Cat((muc.GetString() ?? "").Trim(), toiDaKyTu);
            // Dưới 8 ký tự không thể là một ý hay một câu hỏi — thường là mô hình trả "…" hoặc "N/A".
            if (chu.Length < 8 || !daCo.Add(chu)) continue;
            yield return chu;
        }
    }

    private static string Chu(JsonElement muc, string ten)
        => muc.TryGetProperty(ten, out var v) && v.ValueKind == JsonValueKind.String ? (v.GetString() ?? "").Trim() : "";

    private static string Cat(string s, int max) => s.Length <= max ? s : s[..max].TrimEnd() + "…";
}
