using System.Text;
using System.Text.RegularExpressions;

namespace Zenith.Application.Features.Documents;

/// <summary>
/// 🆕 (2026-09-01, đợt 2) CHUNKING THEO NGỮ NGHĨA — thay cách cắt cứng 500 từ / chồng lấn 50.
///
/// ━━ VÌ SAO PHẢI ĐỔI ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
/// Cách cũ đếm đủ 500 từ rồi cắt, KHÔNG quan tâm chỗ cắt rơi vào đâu. Hệ quả là một định
/// nghĩa quan trọng có thể bị chặt đôi:
///
///     …chunk 7 kết thúc: "Giao thức TCP là giao thức hướng kết nối, bảo đảm"
///     chunk 8 bắt đầu:   "dữ liệu đến đúng thứ tự và không bị mất."
///
/// Khi đó KHÔNG đoạn nào chứa đủ câu trả lời — nhưng cả hai vẫn đạt điểm tương đồng khá cao
/// nên vẫn được lấy lên. Đây là loại lỗi nguy hiểm nhất: hệ thống trả lời SAI một cách rất
/// tự tin, không có thông báo lỗi nào, và chỉ lộ ra khi có người đọc kỹ câu trả lời.
///
/// ━━ CÁCH GIẢI: CẮT THEO THỨ BẬC ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
/// Luôn ưu tiên ranh giới TỰ NHIÊN, chỉ hạ cấp khi buộc phải:
///   ① Gom văn bản thành các KHỐI theo dòng trống và dòng tiêu đề.
///   ② Xếp các khối liền nhau vào một chunk cho tới khi chạm hạn mức token.
///   ③ Khối nào TỰ NÓ đã quá hạn mức thì tách thành CÂU rồi xếp tiếp.
///   ④ Câu nào tự nó cũng quá hạn mức (bảng biểu, danh sách dài dính liền) thì mới cắt cứng
///      theo từ — đúng hành vi cũ, nhưng giờ chỉ áp dụng cho phần thiểu số thực sự cần.
/// Nhờ vậy trong đại đa số trường hợp, chỗ cắt luôn rơi đúng vào hết câu hoặc hết đoạn.
///
/// ━━ THÊM: GẮN TIÊU ĐỀ VÀO ĐẦU MỖI CHUNK ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
/// Một đoạn viết "Nó gồm bảy tầng, tầng thấp nhất là tầng vật lý" thì tự nó vô nghĩa với máy
/// tìm kiếm — "nó" là cái gì? Nhưng trong tài liệu, ngay phía trên có tiêu đề "2.1 Mô hình
/// OSI". Chunker gắn tiêu đề gần nhất vào đầu chunk:
///
///     [2.1 Mô hình OSI]
///     Nó gồm bảy tầng, tầng thấp nhất là tầng vật lý…
///
/// Vector của chunk nhờ đó mang đúng chủ đề, và câu hỏi "Mô hình OSI có mấy tầng?" tìm ra
/// ngay. Đây là kỹ thuật rẻ nhất trong toàn bộ chuỗi RAG mà cho cải thiện thấy rõ nhất.
///
/// ━━ TOÀN BỘ LÀ HÀM THUẦN ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
/// Đặt ở tầng Application (không phải Infrastructure như ChunkingService cũ) vì đây là luật
/// nghiệp vụ chứ không phải hạ tầng, và vì như vậy mới test được bằng xUnit không cần dựng
/// gì cả. ChunkingService bên Infrastructure nay chỉ còn là lớp vỏ gọi vào đây.
/// </summary>
public static class SemanticChunker
{
    /// <summary>
    /// Chunk ngắn hơn ngần này token thì coi là mẩu vụn và được gộp vào chunk liền trước.
    /// Mẩu 20 từ gần như chắc chắn là rác (một dòng tiêu đề lạc, một chú thích chân trang) —
    /// embed nó chỉ tạo nhiễu cho việc tìm kiếm.
    ///
    /// ⚠️ Đây là TRẦN, không phải giá trị dùng thẳng: ngưỡng thật luôn được kẹp xuống 1/3 hạn
    /// mức chunk (xem <see cref="MinTokensFor"/>). Nếu dùng thẳng 40 mà ai đó gọi với hạn mức
    /// 30 token thì MỌI chunk đều "vụn", việc gộp diễn ra liên tục và chunk cuối phình vượt xa
    /// hạn mức — đúng lỗi mà bản mô phỏng đã bắt được trước khi giao mã.
    /// </summary>
    public const int MinChunkTokens = 40;

    /// <summary>Ngưỡng "chunk vụn" thật, luôn nhỏ hơn hoặc bằng 1/3 hạn mức chunk.</summary>
    public static int MinTokensFor(int chunkSizeTokens)
        => Math.Max(1, Math.Min(MinChunkTokens, chunkSizeTokens / 3));

    /// <summary>Giới hạn độ dài tiêu đề được gắn kèm, tránh nuốt mất chỗ của nội dung thật.</summary>
    public const int MaxHeadingChars = 120;

    // ── Nhận diện dòng tiêu đề ───────────────────────────────────────────────────────────
    // Bốn dạng hay gặp trong tài liệu học tập tiếng Việt sau khi rút chữ từ PDF/DOCX.

    /// <summary>Tiêu đề Markdown: "## Mô hình OSI".</summary>
    private static readonly Regex MarkdownHeading = new(@"^#{1,6}\s+\S", RegexOptions.Compiled);

    /// <summary>Tiêu đề đánh số: "2.1 Mô hình OSI", "3. Kết luận".</summary>
    private static readonly Regex NumberedHeading = new(@"^\d+(\.\d+)*\.?\s+\S", RegexOptions.Compiled);

    /// <summary>Tiêu đề có từ khoá: "Chương 2 — Tầng mạng", "Bài 5: Định tuyến".</summary>
    private static readonly Regex KeywordHeading = new(
        @"^(chương|phần|bài|mục|chuyên đề|chapter|section|part|lesson|unit)\s+[\dIVXLCivxlc]+",
        RegexOptions.Compiled | RegexOptions.IgnoreCase);

    /// <summary>
    /// Viết tắt thường kết thúc bằng dấu chấm nhưng KHÔNG kết thúc câu. Thiếu danh sách này thì
    /// "TP. Hồ Chí Minh" bị tách thành hai câu, và "v.v." tách thành ba.
    /// </summary>
    /// ⚠️ CỐ Ý KHÔNG có "v.v", "vv", "etc" trong danh sách này, dù chúng đúng là viết tắt.
    /// Lý do: đó là những từ KẾT THÚC DANH SÁCH, và trong văn bản thật chúng thường đứng ngay
    /// cuối câu ("gồm router, switch, v.v. Đó là thiết bị mạng."). Coi chúng là viết tắt thì
    /// hai câu bị dính làm một. Với việc chia đoạn, tách hơi nhiều một chút vô hại, còn dính
    /// câu lại thì làm hỏng ranh giới — nên chọn phía tách.
    private static readonly HashSet<string> Abbreviations = new(StringComparer.OrdinalIgnoreCase)
    {
        "tp", "ts", "ths", "gs", "pgs", "ks", "bs", "vd", "tr", "hn",
        "st", "no", "vs", "eg", "ie", "dr", "mr", "mrs", "ms", "prof", "fig", "ch", "sec"
    };

    // ── 🔧 (2026-10-25, đợt 29) GIỮ CẤU TRÚC KHI GHÉP CHUNK ─────────────────────────────────
    // Bản cũ ghép MỌI câu của chunk bằng dấu cách: đoạn văn, dòng danh sách, hàng của bảng và từng dòng
    // của sơ đồ vẽ bằng ký tự (┌─┐│▼) đều bị ép thành một khối liền. Trình đọc chỉ tách được theo dòng
    // trống nên hiện nguyên một bức tường chữ, sơ đồ thì gãy nát (ảnh August gửi 25/10). Nay mỗi mẩu
    // nhớ nó thuộc KHỐI nào và DÒNG nào; khi ghép: câu cùng dòng nối bằng dấu cách, dòng nối bằng "\n",
    // khối nối bằng dòng trống. RAG không mất gì: số từ (token) và thứ tự chữ y như cũ, chỉ khác khoảng trắng.

    /// <summary>Loại khối: văn xuôi, tiêu đề, bảng (dòng "| ô | ô |"), hay đoạn giữ nguyên định dạng (sơ đồ chữ).</summary>
    public enum BlockKind { Prose, Heading, Table, Pre }

    private readonly record struct Piece(string Text, int Block, int Line, BlockKind Kind);

    /// <summary>
    /// Cắt văn bản thành các chunk ~<paramref name="chunkSizeTokens"/> token, có chồng lấn theo câu trọn vẹn.
    /// Xem phần mô tả lớp cho thứ bậc ranh giới ①–④.
    /// </summary>
    public static List<string> Chunk(string? text, int chunkSizeTokens = 500, int overlapTokens = 50)
    {
        var chunks = new List<string>();
        if (string.IsNullOrWhiteSpace(text)) return chunks;

        if (chunkSizeTokens <= 0) chunkSizeTokens = 500;
        if (overlapTokens < 0 || overlapTokens >= chunkSizeTokens)
            overlapTokens = Math.Min(50, chunkSizeTokens / 4);

        // ── ① Gom thành khối, kèm tiêu đề đang có hiệu lực ────────────────────────────────
        var blocks = SplitIntoBlocks(text);
        if (blocks.Count == 0) return chunks;

        var minTokens = MinTokensFor(chunkSizeTokens);

        var current = new List<Piece>();       // các mẩu đang nằm trong chunk hiện tại
        var currentTokens = 0;
        string? currentHeading = null;         // tiêu đề gắn cho chunk đang dựng

        void Flush()
        {
            if (current.Count == 0) return;
            chunks.Add(Compose(currentHeading, current));
            current.Clear();
            currentTokens = 0;
        }

        void Add(Piece piece, string? tableHeader)
        {
            var tokens = CountTokens(piece.Text);

            // ④ Mẩu đơn lẻ dài hơn cả hạn mức — trường hợp duy nhất còn phải cắt cứng theo từ.
            if (tokens > chunkSizeTokens)
            {
                Flush();
                foreach (var manh in HardSplit(piece.Text, chunkSizeTokens, overlapTokens))
                    chunks.Add(Compose(currentHeading, new List<Piece> { piece with { Text = manh } }));
                return;
            }

            if (currentTokens + tokens > chunkSizeTokens && current.Count > 0)
            {
                var carryOver = TakeOverlapSentences(current, overlapTokens);
                Flush();
                current.AddRange(carryOver);
                currentTokens = carryOver.Sum(c => CountTokens(c.Text));
            }

            // Bảng bị cắt ngang sang chunk mới: chép lại hàng tiêu đề lên đầu, nếu không thì phần sau
            // của bảng là những hàng số không biết cột nào là cột nào — với người đọc lẫn với AI.
            if (tableHeader is not null && piece.Line > 0
                && !current.Any(c => c.Block == piece.Block))
            {
                var hdr = new Piece(tableHeader, piece.Block, 0, BlockKind.Table);
                current.Add(hdr);
                currentTokens += CountTokens(tableHeader);
            }

            current.Add(piece);
            currentTokens += tokens;
        }

        for (var b = 0; b < blocks.Count; b++)
        {
            var block = blocks[b];
            if (block.IsHeading)
            {
                // LUÔN chốt chunk đang dựng trước khi đổi nhãn, kể cả khi nó còn ngắn — nội dung của mục
                // CŨ mà mang nhãn của mục MỚI là gắn sai chủ đề.
                Flush();
                currentHeading = Shorten(block.Text, MaxHeadingChars);
                continue;
            }

            var dong = block.Text.Split('\n');
            if (block.Kind == BlockKind.Prose)
            {
                for (var li = 0; li < dong.Length; li++)
                    foreach (var cau in SplitIntoSentences(dong[li]))
                        Add(new Piece(cau, b, li, BlockKind.Prose), null);
            }
            else
            {
                var hdr = block.Kind == BlockKind.Table && dong.Length > 1 ? dong[0] : null;
                for (var li = 0; li < dong.Length; li++)
                    if (dong[li].Trim().Length > 0)
                        Add(new Piece(dong[li], b, li, block.Kind), hdr);
            }
        }

        Flush();

        // Chunk cuối quá vụn thì gộp ngược vào chunk trước — mẩu 15 từ đứng riêng chỉ tạo nhiễu.
        // Ba điều kiện: ngưỡng đã kẹp theo hạn mức; CÙNG tiêu đề; gộp xong KHÔNG vượt hạn mức.
        if (chunks.Count >= 2 && CountTokens(chunks[^1]) < minTokens)
        {
            var merged = chunks[^2] + "\n\n" + StripHeading(chunks[^1]);
            if (SameHeading(chunks[^2], chunks[^1]) && CountTokens(merged) <= chunkSizeTokens)
            {
                chunks[^2] = merged;
                chunks.RemoveAt(chunks.Count - 1);
            }
        }

        return chunks;
    }

    // ── ① Tách khối ──────────────────────────────────────────────────────────────────────

    public readonly record struct Block(string Text, bool IsHeading, BlockKind Kind = BlockKind.Prose);

    /// <summary>Ký tự kẻ khung (U+2500–U+257F) và mũi tên/tam giác hay dùng trong sơ đồ chữ.</summary>
    private static bool LaKyTuKhung(char c) => c is >= '─' and <= '╿';

    /// <summary>
    /// 🆕 (đợt 29) Dòng thuộc một SƠ ĐỒ VẼ BẰNG KÝ TỰ: có ký tự kẻ khung (┌ ─ │ ┐ ├ …). Mũi tên đơn lẻ ("A → B")
    /// KHÔNG tính — văn xuôi tiếng Việt dùng "→" rất nhiều; chỉ ký tự kẻ khung mới chắc chắn là hình vẽ.
    /// </summary>
    public static bool IsDiagramLine(string? line)
        => !string.IsNullOrEmpty(line) && line.Any(LaKyTuKhung);

    /// <summary>🆕 (đợt 29) Hàng bảng theo quy ước của trình rút chữ: "| ô 1 | ô 2 |" (ít nhất hai ô).</summary>
    public static bool IsTableLine(string? line)
    {
        if (string.IsNullOrWhiteSpace(line)) return false;
        var t = line.Trim();
        return t.Length >= 5 && t[0] == '|' && t[^1] == '|' && t.Count(c => c == '|') >= 3;
    }

    private static readonly Regex DauDanhSach = new(@"^([•●▪◦‣\-–\*+]\s|\d{1,2}[\)\.]\s|[a-zđ]\)\s)", RegexOptions.Compiled);

    /// <summary>Dòng mở đầu một mục danh sách ("- ", "• ", "1) ", "a) ") — giữ xuống dòng trước nó.</summary>
    public static bool IsListItemLine(string? line)
        => !string.IsNullOrWhiteSpace(line) && DauDanhSach.IsMatch(line.TrimStart());

    public static List<Block> SplitIntoBlocks(string? text)
    {
        var blocks = new List<Block>();
        if (string.IsNullOrWhiteSpace(text)) return blocks;

        var normalized = text.Replace("\r\n", "\n").Replace('\r', '\n');
        var paragraphs = Regex.Split(normalized, @"\n[ \t]*\n+");

        foreach (var paragraph in paragraphs)
        {
            // TrimEnd chứ không Trim: khoảng trắng ĐẦU dòng là căn lề của sơ đồ chữ.
            var lines = paragraph.Split('\n').Select(l => l.TrimEnd()).Where(l => l.Trim().Length > 0).ToList();
            if (lines.Count == 0) continue;

            // Bảng: mọi dòng đều là hàng bảng ⇒ một khối bảng nguyên vẹn.
            if (lines.All(IsTableLine))
            {
                blocks.Add(new Block(string.Join("\n", lines.Select(l => l.Trim())), false, BlockKind.Table));
                continue;
            }

            // Sơ đồ chữ: từ dòng kẻ khung ĐẦU TIÊN tới dòng kẻ khung CUỐI CÙNG là một khối giữ nguyên định dạng
            // (gồm cả các dòng chữ nằm giữa, như nhãn bên trong khung). Phần trước/sau vẫn là văn xuôi.
            var dau = lines.FindIndex(IsDiagramLine);
            if (dau >= 0)
            {
                var cuoi = lines.FindLastIndex(IsDiagramLine);
                ThemVanXuoi(blocks, lines.Take(dau).Select(l => l.Trim()).ToList());
                blocks.Add(new Block(BoLeChung(lines.Skip(dau).Take(cuoi - dau + 1).ToList()), false, BlockKind.Pre));
                ThemVanXuoi(blocks, lines.Skip(cuoi + 1).Select(l => l.Trim()).ToList());
                continue;
            }

            ThemVanXuoi(blocks, lines.Select(l => l.Trim()).ToList());
        }

        return blocks;
    }

    /// <summary>
    /// Văn xuôi: dòng ĐẦU có thể là tiêu đề còn phần sau là nội dung (PDF hay dính tiêu đề với đoạn đầu).
    /// Các dòng nội dung nối bằng dấu cách (PDF ngắt dòng giữa câu), TRỪ dòng mở đầu mục danh sách — giữ
    /// xuống dòng trước nó để danh sách không dính thành một câu dài.
    /// </summary>
    private static void ThemVanXuoi(List<Block> blocks, List<string> lines)
    {
        var buffer = new StringBuilder();
        void Chot() { if (buffer.Length > 0) { blocks.Add(new Block(buffer.ToString(), false)); buffer.Clear(); } }
        foreach (var line in lines)
        {
            if (line.Length == 0) continue;
            if (IsHeadingLine(line)) { Chot(); blocks.Add(new Block(line, true, BlockKind.Heading)); continue; }
            if (buffer.Length > 0) buffer.Append(IsListItemLine(line) ? '\n' : ' ');
            buffer.Append(line);
        }
        Chot();
    }

    /// <summary>Bỏ phần thụt lề CHUNG của mọi dòng (sơ đồ dán từ Word hay thụt đều cả khối) nhưng giữ thụt lề tương đối.</summary>
    private static string BoLeChung(List<string> lines)
    {
        var le = lines.Where(l => l.Trim().Length > 0).Select(l => l.Length - l.TrimStart().Length).DefaultIfEmpty(0).Min();
        return string.Join("\n", lines.Select(l => l.Length >= le ? l[le..] : l.TrimStart()));
    }

    /// <summary>
    /// Dòng này có phải tiêu đề không.
    ///
    /// Đây là HEURISTIC, không phải phân tích cấu trúc thật — văn bản rút từ PDF đã mất hết
    /// thông tin định dạng (cỡ chữ, đậm nhạt), nên chỉ còn hình dạng của dòng để mà đoán.
    /// Đoán nhầm một dòng thành tiêu đề thì hậu quả nhẹ (chunk có thêm một nhãn thừa ở đầu),
    /// nên các luật dưới đây cố ý nghiêng về phía dễ dãi.
    /// </summary>
    public static bool IsHeadingLine(string? line)
    {
        if (string.IsNullOrWhiteSpace(line)) return false;
        var t = line.Trim();

        if (MarkdownHeading.IsMatch(t)) return true;

        // Tiêu đề gần như luôn NGẮN và KHÔNG kết thúc bằng dấu chấm câu.
        var looksShort = t.Length <= 100;
        var endsLikeSentence = t.EndsWith('.') || t.EndsWith(',') || t.EndsWith(';') || t.EndsWith(':');

        if (looksShort && KeywordHeading.IsMatch(t)) return true;

        if (looksShort && !endsLikeSentence && NumberedHeading.IsMatch(t)) return true;

        // TOÀN CHỮ HOA và ngắn — kiểu tiêu đề rất phổ biến trong slide bài giảng.
        if (looksShort && t.Length >= 3 && !endsLikeSentence)
        {
            var letters = t.Where(char.IsLetter).ToList();
            if (letters.Count >= 3 && letters.All(char.IsUpper)) return true;
        }

        return false;
    }

    // ── ③ Tách câu ───────────────────────────────────────────────────────────────────────

    /// <summary>
    /// Tách một đoạn thành các câu.
    ///
    /// Không dùng <c>Split('.')</c> ngây thơ vì ba trường hợp sẽ hỏng ngay:
    ///   • số thập phân — "3.14" thành hai câu;
    ///   • viết tắt — "TP. Hồ Chí Minh", "v.v.";
    ///   • dấu chấm cuối cùng của đoạn — sinh ra một câu rỗng ở cuối.
    /// Công khai để test riêng.
    /// </summary>
    public static List<string> SplitIntoSentences(string? text)
    {
        var sentences = new List<string>();
        if (string.IsNullOrWhiteSpace(text)) return sentences;

        var t = text.Trim();
        var start = 0;

        for (var i = 0; i < t.Length; i++)
        {
            var c = t[i];
            if (c != '.' && c != '!' && c != '?' && c != '…') continue;

            // Số thập phân: chữ số ngay trước VÀ ngay sau dấu chấm.
            if (c == '.' && i > 0 && i + 1 < t.Length && char.IsDigit(t[i - 1]) && char.IsDigit(t[i + 1]))
                continue;

            // Viết tắt: từ ngay trước dấu chấm nằm trong danh sách.
            if (c == '.' && IsAbbreviationBefore(t, i)) continue;

            // Phải có khoảng trắng (hoặc hết chuỗi) ngay sau mới coi là hết câu — chặn
            // "example.com" và "3.5.2" bị tách.
            var next = i + 1;
            while (next < t.Length && (t[next] == '"' || t[next] == '\'' || t[next] == ')' || t[next] == ']')) next++;
            if (next < t.Length && !char.IsWhiteSpace(t[next])) continue;

            var sentence = t[start..next].Trim();
            if (sentence.Length > 0) sentences.Add(sentence);
            start = next;
        }

        var tail = start < t.Length ? t[start..].Trim() : string.Empty;
        if (tail.Length > 0) sentences.Add(tail);

        // Không tìm được ranh giới câu nào ⇒ trả nguyên đoạn, để bước sau tự xử lý.
        if (sentences.Count == 0) sentences.Add(t);

        return sentences;
    }

    private static bool IsAbbreviationBefore(string text, int dotIndex)
    {
        var end = dotIndex;
        var begin = end;
        while (begin > 0 && (char.IsLetter(text[begin - 1]) || text[begin - 1] == '.')) begin--;
        if (begin == end) return false;

        var word = text[begin..end].TrimEnd('.');
        if (word.Length == 0) return false;

        // Một chữ cái đơn viết hoa ("A. Nguyễn") gần như luôn là chữ viết tắt tên riêng.
        if (word.Length == 1 && char.IsUpper(word[0])) return true;

        return Abbreviations.Contains(word);
    }

    // ── ④ Cắt cứng: chỉ dùng cho câu dài quá hạn mức ─────────────────────────────────────

    private static List<string> HardSplit(string sentence, int chunkSizeTokens, int overlapTokens)
    {
        var pieces = new List<string>();
        var words = sentence.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        if (words.Length == 0) return pieces;

        var step = Math.Max(1, chunkSizeTokens - overlapTokens);

        for (var start = 0; start < words.Length; start += step)
        {
            var len = Math.Min(chunkSizeTokens, words.Length - start);
            pieces.Add(string.Join(' ', words.Skip(start).Take(len)));
            if (start + len >= words.Length) break;
        }

        return pieces;
    }

    // ── Chồng lấn theo câu trọn vẹn ──────────────────────────────────────────────────────

    /// <summary>
    /// Lấy các câu CUỐI của chunk vừa chốt để mở đầu chunk kế, tổng cộng khoảng
    /// <paramref name="overlapTokens"/> token.
    ///
    /// Khác bản cũ ở chỗ chồng lấn là CÂU TRỌN VẸN, nên phần đầu mỗi chunk luôn đọc được chứ
    /// không bắt đầu bằng nửa câu cụt lủn. Điều này quan trọng vì chính đoạn văn bản này sẽ
    /// được đưa nguyên si vào prompt cho mô hình đọc.
    /// </summary>
    private static List<Piece> TakeOverlapSentences(List<Piece> pieces, int overlapTokens)
    {
        var carry = new List<Piece>();
        if (overlapTokens <= 0) return carry;

        var total = 0;
        for (var i = pieces.Count - 1; i >= 0; i--)
        {
            // 🔧 (đợt 29) Chỉ mang CÂU văn xuôi sang chunk sau. Lặp lại nửa cái sơ đồ hay vài hàng bảng ở đầu
            // chunk mới chỉ làm người đọc tưởng tài liệu bị in đúp.
            if (pieces[i].Kind != BlockKind.Prose) break;
            var tokens = CountTokens(pieces[i].Text);
            if (total + tokens > overlapTokens && carry.Count > 0) break;
            carry.Insert(0, pieces[i]);
            total += tokens;
            if (total >= overlapTokens) break;
        }

        // Không bao giờ mang theo TOÀN BỘ chunk cũ — làm vậy sẽ lặp vô hạn khi một câu dài
        // hơn hạn mức chồng lấn.
        if (carry.Count >= pieces.Count && pieces.Count > 1)
            carry.RemoveAt(0);

        return carry;
    }

    // ── Tiện ích ─────────────────────────────────────────────────────────────────────────

    /// <summary>Đếm "token" xấp xỉ bằng số từ — giữ nguyên quy ước của bản cũ.</summary>
    public static int CountTokens(string? text)
        => string.IsNullOrWhiteSpace(text)
            ? 0
            : text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Length;

    /// <summary>Ghép các mẩu: câu cùng dòng nối dấu cách, dòng nối "\n", khối nối dòng trống (xem đầu mục đợt 29).</summary>
    private static string Compose(string? heading, List<Piece> pieces)
    {
        var sb = new StringBuilder();
        for (var i = 0; i < pieces.Count; i++)
        {
            if (i > 0)
            {
                var truoc = pieces[i - 1];
                sb.Append(pieces[i].Block != truoc.Block ? "\n\n" : pieces[i].Line != truoc.Line ? "\n" : " ");
            }
            sb.Append(pieces[i].Kind == BlockKind.Prose ? pieces[i].Text.Trim() : pieces[i].Text);
        }
        // Chỉ cắt xuống dòng ở hai đầu và khoảng trắng CUỐI: dòng đầu của sơ đồ có thể thụt lề có chủ ý.
        var body = sb.ToString().TrimEnd().TrimStart('\n');
        if (string.IsNullOrWhiteSpace(heading)) return body;
        return "[" + heading.TrimStart('#', ' ').Trim() + "]\n" + body;
    }

    private static string StripHeading(string chunk)
        => HeadingOf(chunk) is { } h ? chunk[(h.Length + 1)..] : chunk;

    /// <summary>Nhãn tiêu đề ở đầu chunk (không kèm xuống dòng), hoặc null nếu chunk không có nhãn.</summary>
    private static string? HeadingOf(string chunk)
    {
        var newline = chunk.IndexOf('\n');
        if (newline > 0 && chunk.StartsWith('[') && chunk[..newline].EndsWith(']'))
            return chunk[..newline];
        return null;
    }

    /// <summary>Hai chunk có cùng nhãn tiêu đề không (kể cả cùng không có nhãn).</summary>
    private static bool SameHeading(string a, string b)
        => string.Equals(HeadingOf(a), HeadingOf(b), StringComparison.Ordinal);

    private static string Shorten(string text, int maxChars)
    {
        var t = text.Trim();
        return t.Length <= maxChars ? t : t[..maxChars].TrimEnd() + "…";
    }
}
