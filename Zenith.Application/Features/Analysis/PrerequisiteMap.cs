using System.Text.Json;
using System.Text.Json.Serialization;

namespace Zenith.Application.Features.Analysis;

/// <summary>
/// 🆕 (2026-09-19, đợt 16) BẢN ĐỒ KHÁI NIỆM TIÊN QUYẾT — truy về GỐC RỄ của một chỗ yếu.
///
/// ━━ VẤN ĐỀ ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
/// Mọi phần phân tích hiện có đều coi các chủ đề là ĐỘC LẬP: liệt kê ra chủ đề nào yếu rồi
/// bảo người học ôn lại đúng chủ đề đó. Nhưng kiến thức không nằm rời rạc như vậy. Sai ở
/// "chuẩn hoá 3NF" rất thường là vì chưa chắc "phụ thuộc hàm" — ôn 3NF thêm mười lần cũng
/// không sửa được, vì chỗ gãy nằm ở tầng dưới.
///
/// Lớp này nhận một đồ thị "A cần biết trước B" rồi TRUY NGƯỢC từ chủ đề yếu xuống dưới, tìm
/// tiên quyết SÂU NHẤT mà người học cũng đang yếu. Đó mới là chỗ nên học trước.
///
/// ━━ RANH GIỚI ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
/// Lớp này KHÔNG gọi AI. Nó chỉ đọc đồ thị (do nơi gọi lấy về từ mô hình, một lần cho cả bộ
/// chủ đề) rồi duyệt. Toàn bộ là hàm thuần ⇒ test được, và phần dễ sai nhất — chu trình, độ
/// sâu, chủ đề không có trong đồ thị — được kiểm bằng test chứ không bằng niềm tin.
///
/// ━━ VÌ SAO PHẢI CHỐNG CHU TRÌNH ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
/// Đồ thị do một mô hình ngôn ngữ sinh ra. Không có gì bảo đảm nó không nói "A cần B" và
/// "B cần A" trong cùng một câu trả lời. Duyệt đệ quy một đồ thị như thế mà không đánh dấu
/// là treo cả tiến trình máy chủ — một kiểu hỏng không lộ ra lúc thử với dữ liệu sạch.
/// </summary>
public static class PrerequisiteMap
{
    /// <summary>Số chủ đề tối đa đưa vào một lời nhắc. Quá nhiều thì mô hình trả lời hời hợt.</summary>
    public const int MaxTopicsInPrompt = 25;

    /// <summary>Số cạnh tối đa chấp nhận từ mô hình — chặn một câu trả lời loạn làm phình bộ nhớ.</summary>
    public const int MaxEdges = 120;

    /// <summary>Độ sâu truy ngược tối đa. Sâu hơn thì lời khuyên trở nên xa vời với bài đang học.</summary>
    public const int MaxDepth = 4;

    /// <summary>Một cạnh: <paramref name="From"/> là kiến thức cần có TRƯỚC <paramref name="To"/>.</summary>
    public sealed record Edge(
        [property: JsonPropertyName("from")] string From,
        [property: JsonPropertyName("to")] string To);

    /// <summary>
    /// Một chuỗi gốc rễ tìm được.
    ///
    /// Tên là "Chain" chứ không phải "RootCause": C# không cho một thành viên trùng tên với
    /// kiểu bao quanh nó, nên record tên RootCause thì thuộc tính Root sẽ phải đặt tên méo mó.
    /// </summary>
    /// <param name="WeakTopic">Chủ đề người học đang yếu (điểm khởi đầu).</param>
    /// <param name="Root">Tiên quyết sâu nhất mà người học CŨNG đang yếu.</param>
    /// <param name="Path">Đường đi từ gốc rễ lên tới chủ đề yếu, đã theo thứ tự nên học.</param>
    public sealed record Chain(string WeakTopic, string Root, List<string> Path)
    {
        /// <summary>Gốc rễ có KHÁC chính chủ đề đang xét không — chỉ khi khác mới đáng nói ra.</summary>
        public bool IsDeeper => !string.Equals(Root, WeakTopic, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Lời nhắc dựng đồ thị. Để ở đây cùng chỗ với hàm đọc kết quả, vì hai thứ phải khớp
    /// nhau từng chữ: đổi định dạng yêu cầu mà quên đổi hàm đọc là hỏng im lặng.
    /// </summary>
    /// <summary>Số ký tự tối đa của một tên chủ đề đưa vào lời nhắc.</summary>
    public const int MaxTopicLength = 120;

    /// <summary>
    /// Ép một tên chủ đề về MỘT DÒNG và cắt ngắn.
    ///
    /// Tên chủ đề do mô hình sinh ra từ tài liệu người dùng TỰ TẢI LÊN — tức là chữ người ngoài
    /// kiểm soát được. Để nguyên ký tự xuống dòng thì một "chủ đề" có thể tự bịa thêm mấy gạch
    /// đầu dòng và một chỉ thị mới trong danh sách, chiếm quyền điều khiển lời nhắc.
    /// Cùng cách làm với DistractorAnalysis.MotDong — hai nơi cùng một mối nguy.
    /// </summary>
    public static string CleanTopic(string? s)
    {
        var t = (s ?? string.Empty).Replace('\r', ' ').Replace('\n', ' ').Trim();
        while (t.Contains("  ")) t = t.Replace("  ", " ");
        return t.Length <= MaxTopicLength ? t : t[..MaxTopicLength].TrimEnd() + "…";
    }

    public static string BuildPrompt(IReadOnlyList<string> topics)
    {
        var ds = topics.Take(MaxTopicsInPrompt).Select(CleanTopic).Where(t => t.Length > 0).ToList();
        return
            "Dưới đây là danh sách các chủ đề trong một môn học, lấy từ bài kiểm tra của một sinh viên:\n" +
            string.Join("\n", ds.Select(t => "- " + t)) + "\n\n" +
            "Hãy xác định quan hệ TIÊN QUYẾT giữa chúng: chủ đề nào cần hiểu TRƯỚC thì mới học được chủ đề nào.\n" +
            "Quy tắc bắt buộc:\n" +
            "1. CHỈ dùng đúng các chuỗi trong danh sách trên, chép lại nguyên văn, không sửa chữ.\n" +
            "2. Không tạo quan hệ vòng (A trước B thì không được nói B trước A).\n" +
            "3. Chỉ nêu quan hệ rõ ràng về mặt kiến thức, không đoán bừa. Không chắc thì bỏ qua.\n" +
            "4. Trả về DUY NHẤT một mảng JSON, không kèm giải thích, không bọc trong khối mã:\n" +
            "[{\"from\":\"kiến thức nền\",\"to\":\"kiến thức xây trên nó\"}]";
    }

    /// <summary>
    /// Đọc câu trả lời của mô hình thành danh sách cạnh SẠCH.
    ///
    /// Lọc bỏ: cạnh tự trỏ, cạnh nhắc tới chủ đề không có thật, cạnh trùng, và phần vượt trần.
    /// Hỏng hoàn toàn ⇒ danh sách rỗng chứ không ném lỗi: đây là tính năng phụ, không được
    /// phép làm gãy cả trang phân tích.
    /// </summary>
    public static List<Edge> Parse(string? json, IReadOnlyCollection<string>? knownTopics = null)
    {
        var kq = new List<Edge>();
        if (string.IsNullOrWhiteSpace(json)) return kq;

        // Mô hình hay bọc JSON trong ```json … ``` dù đã dặn đừng. Cắt phần rào trước khi đọc.
        var s = json!.Trim();
        var mo = s.IndexOf('[');
        var dong = s.LastIndexOf(']');
        if (mo < 0 || dong <= mo) return kq;
        s = s[mo..(dong + 1)];

        List<Edge>? tho;
        try { tho = JsonSerializer.Deserialize<List<Edge>>(s); }
        catch (JsonException) { return kq; }
        if (tho == null) return kq;

        var biet = knownTopics == null
            ? null
            : new HashSet<string>(knownTopics, StringComparer.OrdinalIgnoreCase);
        var daCo = new HashSet<(string, string)>();

        foreach (var c in tho)
        {
            if (kq.Count >= MaxEdges) break;
            var from = (c?.From ?? string.Empty).Trim();
            var to = (c?.To ?? string.Empty).Trim();
            if (from.Length == 0 || to.Length == 0) continue;
            if (string.Equals(from, to, StringComparison.OrdinalIgnoreCase)) continue;
            if (biet != null && (!biet.Contains(from) || !biet.Contains(to))) continue;
            if (!daCo.Add((from.ToLowerInvariant(), to.ToLowerInvariant()))) continue;
            kq.Add(new Edge(from, to));
        }
        return kq;
    }

    public static string Serialize(IReadOnlyList<Edge> edges)
        => JsonSerializer.Serialize(edges);

    /// <summary>
    /// Truy ngược tìm gốc rễ cho MỘT chủ đề yếu.
    /// </summary>
    /// <param name="edges">Đồ thị tiên quyết.</param>
    /// <param name="weakTopic">Chủ đề đang yếu, điểm bắt đầu.</param>
    /// <param name="isWeak">Hàm trả lời "chủ đề này có yếu không" — nơi gọi quyết định ngưỡng.</param>
    /// <returns>
    /// Chuỗi gốc rễ. Nếu không tiên quyết nào yếu thì gốc rễ CHÍNH LÀ chủ đề đó
    /// (<see cref="Chain.IsDeeper"/> = false) — nghĩa là cứ ôn thẳng chủ đề ấy.
    /// </returns>
    public static Chain FindRootCause(
        IReadOnlyList<Edge>? edges,
        string weakTopic,
        Func<string, bool> isWeak)
    {
        var duong = new List<string> { weakTopic };
        if (edges == null || edges.Count == 0 || string.IsNullOrWhiteSpace(weakTopic))
            return new Chain(weakTopic, weakTopic, duong);

        // chủ đề → các tiên quyết của nó
        var truoc = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
        foreach (var c in edges)
        {
            if (!truoc.TryGetValue(c.To, out var ds)) truoc[c.To] = ds = new List<string>();
            ds.Add(c.From);
        }

        // ĐÃ THĂM: bắt buộc, vì đồ thị do mô hình sinh có thể có vòng (xem chú thích lớp).
        var daTham = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { weakTopic };
        var hienTai = weakTopic;

        for (var sau = 0; sau < MaxDepth; sau++)
        {
            if (!truoc.TryGetValue(hienTai, out var dsTruoc)) break;

            // 🔧 (2026-09-19) Chọn nhánh ĐI ĐƯỢC XA NHẤT, không phải nhánh đầu tiên gặp.
            //
            // Bản đầu lấy FirstOrDefault trong số các tiên quyết đang yếu — tức là phụ thuộc vào
            // thứ tự mô hình liệt kê. Với A ← {B, C} mà B là lá còn C còn ba tầng yếu bên dưới,
            // nó trả về B và khuyên người học bắt đầu từ giữa chừng, trong khi chính tài liệu
            // của lớp này hứa "tiên quyết SÂU NHẤT". Nay đo độ sâu của từng nhánh rồi mới chọn.
            //
            // Hoà độ sâu thì giữ thứ tự mô hình đưa ra: không có cơ sở nào để xếp hạng giữa hai
            // nhánh sâu bằng nhau, và xáo trộn sẽ làm kết quả khác nhau giữa hai lần mở trang.
            string? ke = null;
            var sauNhat = -1;
            foreach (var t in dsTruoc)
            {
                if (daTham.Contains(t) || !isWeak(t)) continue;
                // Ngân sách còn lại SAU KHI đã bước sang t: MaxDepth - sau - 1. Truyền dư một bậc thì
                // độ sâu đo được có thể lớn hơn độ sâu thật sự đi được, và khi hai nhánh chỉ hơn
                // kém nhau đúng bậc cuối thì chọn sai nhánh.
                var d = DoSauYeu(truoc, t, isWeak, daTham, MaxDepth - sau - 1);
                if (d > sauNhat) { sauNhat = d; ke = t; }
            }
            if (ke == null) break;

            daTham.Add(ke);
            duong.Insert(0, ke);   // xếp từ gốc lên ngọn: đọc từ trái sang phải là thứ tự nên học
            hienTai = ke;
        }

        return new Chain(weakTopic, duong[0], duong);
    }

    /// <summary>
    /// Độ sâu của chuỗi tiên quyết ĐANG YẾU tính từ <paramref name="tu"/> xuống dưới.
    ///
    /// Duyệt sâu có giới hạn, mang theo tập đã thăm của cả đường đi hiện tại nên vòng lặp trong
    /// đồ thị không làm nó chạy mãi. <paramref name="conLai"/> chặn độ sâu còn được phép đi để
    /// không đo xa hơn mức sẽ thật sự dùng.
    /// </summary>
    private static int DoSauYeu(
        Dictionary<string, List<string>> truoc,
        string tu,
        Func<string, bool> isWeak,
        HashSet<string> daTham,
        int conLai)
    {
        if (conLai <= 0 || !truoc.TryGetValue(tu, out var ds)) return 0;

        // Bản sao cục bộ: một đỉnh bị đánh dấu khi đang dò nhánh này không được cấm ở nhánh kia.
        var tamThoi = new HashSet<string>(daTham, StringComparer.OrdinalIgnoreCase) { tu };
        var sauNhat = 0;
        foreach (var t in ds)
        {
            if (tamThoi.Contains(t) || !isWeak(t)) continue;
            var d = 1 + DoSauYeu(truoc, t, isWeak, tamThoi, conLai - 1);
            if (d > sauNhat) sauNhat = d;
        }
        return sauNhat;
    }

    /// <summary>
    /// Truy gốc rễ cho NHIỀU chủ đề yếu, chỉ giữ những trường hợp gốc rễ thật sự sâu hơn.
    /// </summary>
    public static List<Chain> FindAll(
        IReadOnlyList<Edge>? edges,
        IReadOnlyList<string>? weakTopics,
        Func<string, bool> isWeak,
        int max = 3)
    {
        var kq = new List<Chain>();
        if (weakTopics == null) return kq;

        foreach (var t in weakTopics)
        {
            if (kq.Count >= max) break;
            var r = FindRootCause(edges, t, isWeak);
            // Gốc rễ trùng chính nó thì không nói ra: người học đã thấy chủ đề đó trong danh
            // sách yếu rồi, lặp lại chỉ làm loãng.
            if (r.IsDeeper) kq.Add(r);
        }
        return kq;
    }

    /// <summary>Câu mô tả đường đi, dùng thẳng trên giao diện.</summary>
    public static string Describe(Chain r)
        => r.IsDeeper
            ? $"Bạn sai ở \"{r.WeakTopic}\", nhưng gốc rễ là \"{r.Root}\" — nên học theo thứ tự: {string.Join(" → ", r.Path)}."
            : $"\"{r.WeakTopic}\" không phụ thuộc chủ đề nào khác đang yếu — ôn thẳng chủ đề này.";
}
