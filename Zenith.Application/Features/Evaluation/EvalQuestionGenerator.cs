using System.Text;
using System.Text.Json;
using Zenith.Application.Features.Documents;

namespace Zenith.Application.Features.Evaluation;

/// <summary>
/// 🆕 (2026-10-07, đợt 23) Sinh BỘ CÂU HỎI ĐÁNH GIÁ từ chính tài liệu — phần thuần (chọn đoạn,
/// dựng prompt, đọc JSON trả về). Phần gọi mô hình nằm ở RagEvalJob.
///
/// ━━ CÁCH LÀM ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
/// Chọn N đoạn rải ĐỀU khắp tài liệu, với mỗi đoạn nhờ mô hình đặt một câu hỏi mà đoạn đó trả
/// lời được. Đoạn nguồn chính là NHÃN: truy hồi đúng khi nó tìm lại được đoạn đó. Đây là cách
/// dựng tập đánh giá tổng hợp phổ biến khi không có người gán nhãn.
///
/// ━━ GIỚI HẠN PHẢI GHI RÕ TRONG BÁO CÁO ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
/// Câu hỏi do mô hình đặt TỪ đoạn văn có xu hướng dùng lại từ ngữ của đoạn đó, nên nhánh từ
/// khoá được lợi hơn so với câu hỏi của người thật (người hỏi hay diễn đạt bằng lời của mình).
/// Prompt đã yêu cầu diễn đạt lại, nhưng không triệt tiêu được. Vì vậy trang quản trị cho
/// THÊM câu hỏi viết tay và đánh dấu riêng câu nào là tổng hợp — con số đáng tin nhất là con
/// số đo trên các câu viết tay.
/// </summary>
public static class EvalQuestionGenerator
{
    public const int MinCount = 5;
    public const int MaxCount = 50;
    public const int DefaultCount = 30;

    /// <summary>Số đoạn gửi trong một lượt gọi mô hình. 4 đoạn × ~1 500 ký tự vừa một prompt gọn.</summary>
    public const int BatchSize = 4;

    /// <summary>Đoạn ngắn hơn mốc này thường là tiêu đề, mục lục, chân trang — không đủ ý để hỏi.</summary>
    public const int MinChunkChars = 200;

    public const int MaxChunkCharsInPrompt = 1500;
    public const int MaxQuestionChars = 500;
    public const int MaxAnswerChars = 1000;

    public static int ClampCount(int requested) => Math.Clamp(requested, MinCount, MaxCount);

    /// <summary>Đoạn có dùng được làm nguồn đặt câu hỏi không.</summary>
    public static bool IsEligible(string? content)
    {
        if (string.IsNullOrWhiteSpace(content)) return false;
        if (content.Trim().Length < MinChunkChars) return false;
        // Đoạn mô tả hình do AI viết (đợt 4): hỏi trên đó là đánh giá chính mô hình mô tả hình,
        // không phải đánh giá truy hồi trên nội dung tài liệu.
        if (content.StartsWith(DocumentImageRules.ChunkPrefix, StringComparison.Ordinal)) return false;
        return true;
    }

    /// <summary>
    /// Chọn <paramref name="count"/> đoạn rải đều trong danh sách đoạn dùng được.
    /// Rải đều (không ngẫu nhiên) có chủ ý: bộ câu hỏi TÁI LẬP được — sinh lại trên cùng tài
    /// liệu cho cùng tập đoạn — và phủ cả đầu, giữa, cuối tài liệu thay vì dồn vào một chương.
    /// </summary>
    /// <param name="exclude">Các đoạn đã có câu hỏi — bấm "sinh thêm" không hỏi trùng đoạn cũ.</param>
    public static List<int> PickChunks(IReadOnlyList<int> eligibleIndexes, int count, IReadOnlyCollection<int>? exclude = null)
    {
        var ungVien = eligibleIndexes
            .Where(i => exclude == null || !exclude.Contains(i))
            .Distinct().OrderBy(i => i).ToList();
        if (ungVien.Count == 0 || count <= 0) return new List<int>();
        if (count >= ungVien.Count) return ungVien;

        // Lấy điểm GIỮA của từng khoảng đều nhau: với 100 đoạn, chọn 4 thì ra 12, 37, 62, 87 —
        // không dính đoạn 0 (thường là bìa) lẫn đoạn cuối (thường là tài liệu tham khảo).
        var chon = new List<int>(count);
        var buoc = (double)ungVien.Count / count;
        for (var i = 0; i < count; i++)
            chon.Add(ungVien[Math.Min(ungVien.Count - 1, (int)Math.Floor((i + 0.5) * buoc))]);
        return chon.Distinct().ToList();
    }

    public const string SystemPrompt =
        "Bạn là giảng viên soạn câu hỏi kiểm tra đọc hiểu. Chỉ trả về JSON hợp lệ, không thêm lời dẫn, không dùng khối ```.";

    public static string BuildPrompt(IReadOnlyList<(int Index, string Content)> batch)
    {
        var sb = new StringBuilder();
        sb.AppendLine("Dưới đây là các đoạn trích từ một tài liệu học tập. Với MỖI đoạn, hãy viết đúng MỘT câu hỏi mà một sinh viên có thể hỏi, sao cho:");
        sb.AppendLine("- Câu trả lời nằm trọn trong đoạn đó (không cần kiến thức ngoài).");
        sb.AppendLine("- Câu hỏi tự đứng được một mình: KHÔNG viết \"theo đoạn trên\", \"trong đoạn này\", \"tác giả\".");
        sb.AppendLine("- Diễn đạt bằng lời khác với đoạn văn: tránh chép nguyên cụm từ dài, dùng từ đồng nghĩa khi có thể.");
        sb.AppendLine("- Hỏi về nội dung kiến thức, không hỏi về số trang, tiêu đề hay cách trình bày.");
        sb.AppendLine("- Cùng ngôn ngữ với đoạn văn.");
        sb.AppendLine("Nếu một đoạn không đủ nội dung để hỏi (mục lục, danh sách tài liệu tham khảo…), BỎ QUA đoạn đó.");
        sb.AppendLine();
        sb.AppendLine("Trả về một mảng JSON, mỗi phần tử: {\"doan\": <số của đoạn>, \"cau_hoi\": \"…\", \"dap_an\": \"câu trả lời ngắn 1–2 câu lấy từ đoạn\"}");
        sb.AppendLine();
        foreach (var (index, content) in batch)
        {
            var noiDung = content.Length > MaxChunkCharsInPrompt ? content[..MaxChunkCharsInPrompt] : content;
            sb.Append("=== ĐOẠN ").Append(index).AppendLine(" ===");
            sb.AppendLine(noiDung.Trim());
            sb.AppendLine();
        }
        return sb.ToString();
    }

    public sealed record Generated(int ChunkIndex, string Question, string Answer);

    /// <summary>
    /// Đọc phản hồi của mô hình. Khoan dung với lớp vỏ (khối ```json, lời dẫn trước mảng) nhưng
    /// CHẶT với nội dung: chỉ nhận đoạn nằm trong lô đã gửi, mỗi đoạn một câu, câu hỏi đủ dài.
    /// Không bao giờ ném — phản hồi hỏng thì trả danh sách rỗng, job bỏ qua lô đó và đi tiếp.
    /// </summary>
    public static List<Generated> Parse(string? raw, IReadOnlyCollection<int> allowedIndexes)
    {
        var ketQua = new List<Generated>();
        if (string.IsNullOrWhiteSpace(raw)) return ketQua;

        var dau = raw.IndexOf('[');
        var cuoi = raw.LastIndexOf(']');
        if (dau < 0 || cuoi <= dau) return ketQua;

        try
        {
            using var doc = JsonDocument.Parse(raw.Substring(dau, cuoi - dau + 1));
            if (doc.RootElement.ValueKind != JsonValueKind.Array) return ketQua;

            var daCo = new HashSet<int>();
            foreach (var item in doc.RootElement.EnumerateArray())
            {
                if (item.ValueKind != JsonValueKind.Object) continue;
                if (!item.TryGetProperty("doan", out var d)) continue;

                // Mô hình đôi khi trả số dưới dạng chuỗi ("12") — nhận cả hai.
                int index;
                if (d.ValueKind == JsonValueKind.Number && d.TryGetInt32(out var so)) index = so;
                else if (d.ValueKind == JsonValueKind.String && int.TryParse(d.GetString(), out var soChu)) index = soChu;
                else continue;

                if (!allowedIndexes.Contains(index) || !daCo.Add(index)) continue;

                var cauHoi = Text(item, "cau_hoi");
                var dapAn  = Text(item, "dap_an");
                if (cauHoi.Length < 10) { daCo.Remove(index); continue; }

                ketQua.Add(new Generated(index, Cut(cauHoi, MaxQuestionChars), Cut(dapAn, MaxAnswerChars)));
            }
        }
        catch (JsonException)
        {
            return new List<Generated>();
        }
        return ketQua;
    }

    /// <summary>Kiểm một câu hỏi nhập tay. null = hợp lệ; ngược lại là câu báo lỗi cho người dùng.</summary>
    public static string? ValidateManual(string? question, int expectedChunk, int totalChunks)
    {
        if (string.IsNullOrWhiteSpace(question) || question.Trim().Length < 10)
            return "Câu hỏi cần ít nhất 10 ký tự.";
        if (question.Trim().Length > MaxQuestionChars)
            return $"Câu hỏi dài tối đa {MaxQuestionChars} ký tự.";
        if (totalChunks <= 0)
            return "Tài liệu chưa có đoạn nào được đánh chỉ mục.";
        if (expectedChunk < 0 || expectedChunk >= totalChunks)
            return $"Số đoạn phải nằm trong khoảng 0 đến {totalChunks - 1} (xem số đoạn trong trình đọc tài liệu).";
        return null;
    }

    private static string Text(JsonElement item, string name)
        => item.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? (v.GetString() ?? "").Trim() : "";

    private static string Cut(string s, int max) => s.Length <= max ? s : s[..max];
}
