using System.Text.RegularExpressions;
using Zenith.Application.Features.Chat;

namespace Zenith.Application.Features.Documents;

/// <summary>
/// 🆕 (2026-09-04, đợt 6) DỰNG CÂY MỤC LỤC CỦA TÀI LIỆU VÀ GẮN MỨC THÀNH THẠO VÀO TỪNG MỤC.
///
/// ━━ VẤN ĐỀ ĐANG GIẢI ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
/// Toàn bộ phần phân tích của Zenith nói bằng ngôn ngữ "chủ đề" (<c>Question.Topic</c>) — một
/// danh sách PHẲNG do mô hình AI tự đặt tên, mỗi lần sinh quiz lại đặt một kiểu. Với người
/// học, danh sách phẳng ấy có hai chỗ hụt rất rõ:
///   ① KHÔNG có thứ tự học. "Định tuyến", "Tầng vận chuyển", "Mô hình OSI" bày ra ngang hàng
///      nhau, trong khi giáo trình có thứ tự chương mục rõ ràng và thứ tự đó có lý do sư phạm.
///   ② KHÔNG chỉ được chỗ nào trong TÀI LIỆU cần đọc lại. Người học biết mình yếu "Định tuyến"
///      rồi phải tự lật tìm phần đó nằm ở đâu.
///
/// Trong khi đó <see cref="SemanticChunker"/> ĐÃ nhận diện và gắn nhãn tiêu đề vào đầu mỗi
/// đoạn từ đợt trước (dạng <c>"[2.1 Mô hình OSI]\n..."</c>) — nhưng nhãn ấy tới nay chỉ được
/// dùng để tăng chất lượng tìm kiếm, rồi bỏ đi. Lớp này thu lại đúng thông tin đã có sẵn đó
/// và biến nó thành lộ trình học có cấu trúc. KHÔNG thêm cột nào vào cơ sở dữ liệu, KHÔNG gọi
/// AI thêm lần nào: chỉ là đọc lại thứ đã nằm trong <c>DocumentChunk.Content</c>.
///
/// ━━ VÌ SAO SUY CẤP TỪ SỐ THỨ TỰ, KHÔNG PHẢI TỪ DẤU '#' ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
/// <c>SemanticChunker.Compose</c> cắt bỏ dấu '#' khi ghép nhãn (<c>heading.TrimStart('#',' ')</c>),
/// nên cấp của tiêu đề Markdown KHÔNG còn trong dữ liệu. Thứ còn lại là chuỗi đánh số kiểu
/// "2.1.3" — mà đó lại chính là dạng phổ biến áp đảo trong giáo trình và slide tiếng Việt.
/// Nên cấp được suy từ SỐ DẤU CHẤM, và tiêu đề không đánh số nằm ở cấp gốc.
///
/// ⚠️ GIỚI HẠN CÓ Ý THỨC: tiêu đề không đánh số ("Kết luận", "TỔNG QUAN") luôn ở cấp gốc, kể
/// cả khi trong sách nó thực sự là mục con. Không có cách nào biết được điều đó từ dữ liệu
/// hiện có, và ĐOÁN sai cấp thì tệ hơn để phẳng: người học sẽ thấy một mục nằm nhầm chương và
/// mất tin vào cả cái cây. Thà nói ít mà đúng.
///
/// ━━ GẮN CÂU HỎI VÀO MỤC: KHỚP TỪ, KHÔNG KHỚP CHUỖI ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
/// <c>Question.Topic</c> do AI đặt nên gần như không bao giờ TRÙNG KHÍT tiêu đề mục ("Mô hình
/// OSI" vs "2.1 Mô hình OSI 7 tầng"). So sánh chuỗi bằng nhau sẽ khớp được gần như không gì.
/// Nên dùng độ phủ TỪ: tỉ lệ từ có nghĩa của chủ đề xuất hiện trong tiêu đề mục. Dùng
/// <see cref="VietnameseText.Tokenize"/> để chuẩn hoá: chuyển thường, bỏ dấu câu, tách từ.
///
/// ⚠️ NÓ GIỮ NGUYÊN DẤU TIẾNG VIỆT, và đó là chủ ý của lớp kia chứ không phải thiếu sót — bỏ
/// dấu sẽ làm "má" = "mà" = "ma" và sinh ra khớp nhầm hàng loạt. Hệ quả PHẢI BIẾT ở đây: chủ
/// đề viết KHÔNG DẤU ("mo hinh osi") sẽ KHÔNG khớp mục "Mô hình OSI". Chấp nhận được vì
/// Question.Topic do mô hình AI sinh ra từ chính nội dung tài liệu, nên nó gần như luôn có dấu
/// giống tài liệu; rủi ro thật chỉ nằm ở tài liệu tiếng Việt viết không dấu, và khi đó cả hai
/// phía đều không dấu nên vẫn khớp.
/// (Chú thích đầu tiên ở đây ghi là "bỏ dấu" — sai, và cái sai đó khiến người đọc tin vào một
/// tính chất không có. Giữ ghi chú này để không ai kết luận nhầm lần nữa.)
///
/// Một câu hỏi CÓ THỂ khớp nhiều mục. Đó là chấp nhận được vì đây là BÁO CÁO chứ không phải
/// phép chia: mục "2 Tầng mạng" và mục con "2.1 Định tuyến" cùng tính một câu về định tuyến là
/// đúng — chương thật sự có chứa câu đó.
///
/// ━━ LỚP THUẦN ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
/// Không I/O, không DateTime ngầm, không trạng thái. Handler lo phần đọc cơ sở dữ liệu.
/// </summary>
public static class DocumentOutline
{
    /// <summary>
    /// Tỉ lệ từ của chủ đề phải xuất hiện trong tiêu đề mục thì mới coi là khớp.
    ///
    /// 0.5 nghĩa là quá bán. Chọn quá bán chứ không phải "có một từ chung là khớp": từ chung
    /// duy nhất rất hay là một từ chuyên ngành xuất hiện khắp tài liệu ("mạng", "giao thức"),
    /// và khi đó MỌI chủ đề sẽ khớp MỌI mục — cây thành ra vô nghĩa mà nhìn vẫn có vẻ hoạt
    /// động. Ngưỡng 1.0 (khớp hết) thì ngược lại, gần như không bao giờ đạt vì tiêu đề mục
    /// thường có thêm chữ mà chủ đề không có.
    /// </summary>
    public const double MinTopicOverlap = 0.5;

    /// <summary>
    /// Số mục tối đa trả về. Giáo trình 300 trang có thể có hàng trăm mục; đổ hết ra một trang
    /// thì vừa chậm vừa không ai đọc. Cắt ở đây thay vì để view tự lo, để mọi nơi gọi đều được
    /// bảo vệ như nhau.
    /// </summary>
    public const int MaxNodes = 200;

    /// <summary>Số câu hỏi tối thiểu để dám công bố mức thành thạo của một mục.
    /// Giữ đúng ngưỡng của <see cref="Analysis.StudyPlanBuilder.MinQuestionsForConfidence"/> —
    /// hai màn hình nói về cùng một người học mà dùng hai ngưỡng khác nhau thì sẽ có lúc mâu
    /// thuẫn nhau ngay trên màn hình.</summary>
    public const int MinQuestionsForMastery = Analysis.StudyPlanBuilder.MinQuestionsForConfidence;

    /// <summary>Chuỗi đánh số ở đầu tiêu đề: "2", "2.1", "2.1.3", có thể có dấu chấm cuối.</summary>
    private static readonly Regex NumberPrefix = new(@"^(\d+(?:\.\d+)*)\.?\s+(.*)$", RegexOptions.Compiled);

    /// <summary>Một mục trong cây.</summary>
    /// <param name="Number">Chuỗi đánh số ("2.1"), rỗng nếu tiêu đề không đánh số.</param>
    /// <param name="Label">Tiêu đề đầy đủ, giữ nguyên như trong tài liệu (kể cả phần số).</param>
    /// <param name="Depth">Cấp, bắt đầu từ 0.</param>
    /// <param name="FirstChunkIndex">Đoạn đầu tiên thuộc mục — để bấm vào là nhảy tới đúng chỗ đọc.</param>
    /// <param name="ChunkCount">Số đoạn thuộc riêng mục này (không tính mục con).</param>
    /// <param name="TotalQuestions">Số câu hỏi khớp mục này HOẶC bất kỳ mục con nào.</param>
    /// <param name="CorrectCount">Trong đó số câu trả lời đúng.</param>
    public sealed record OutlineNode(
        string Number,
        string Label,
        int Depth,
        int FirstChunkIndex,
        int ChunkCount,
        int TotalQuestions,
        int CorrectCount)
    {
        /// <summary>Tỉ lệ đúng, null khi dữ liệu quá mỏng để kết luận.</summary>
        public double? MasteryPercent => TotalQuestions >= MinQuestionsForMastery
            ? CorrectCount * 100.0 / TotalQuestions
            : null;

        /// <summary>Nhãn tiếng Việt của mức thành thạo, dùng chung cho view và cho câu tóm tắt.</summary>
        public string MasteryLabel => MasteryPercent switch
        {
            null                                                        => "Chưa có dữ liệu",
            >= Analysis.StudyPlanBuilder.MasteredThreshold              => "Đã vững",
            >= Analysis.StudyPlanBuilder.ConfidentThreshold             => "Gần vững",
            >= Analysis.StudyPlanBuilder.NoFoundationThreshold          => "Chưa nhớ chắc",
            _                                                            => "Chưa có nền"
        };
    }

    /// <summary>Một câu hỏi đã làm, rút gọn về đúng thứ lớp này cần.</summary>
    public readonly record struct TopicResult(string Topic, int Total, int Correct);

    /// <summary>Một đoạn của tài liệu, rút gọn về đúng thứ lớp này cần.</summary>
    public readonly record struct ChunkRef(int ChunkIndex, string Content);

    /// <summary>
    /// Nhãn tiêu đề mà <see cref="SemanticChunker"/> gắn ở đầu đoạn, hoặc null nếu đoạn không
    /// có nhãn.
    ///
    /// Nhân đôi luật đọc nhãn từ SemanticChunker.HeadingOf (vốn là private) là CÓ CHỦ Ý và
    /// được giới hạn ở đúng một chỗ này: mở rộng phạm vi hàm private của lớp kia chỉ để phục
    /// vụ một người gọi sẽ biến chi tiết nội bộ của nó thành hợp đồng công khai. Ràng buộc
    /// giữa hai lớp là ĐỊNH DẠNG "[...]\n", và định dạng đó được khoá lại bằng test ở cả hai
    /// phía (xem DocumentOutlineTests.NhanTieuDe_KhopVoiDinhDangCuaSemanticChunker).
    /// </summary>
    public static string? HeadingOf(string? chunkContent)
    {
        if (string.IsNullOrEmpty(chunkContent)) return null;

        var newline = chunkContent.IndexOf('\n');
        if (newline <= 0 || chunkContent[0] != '[') return null;

        var firstLine = chunkContent[..newline].TrimEnd('\r');
        if (!firstLine.EndsWith(']')) return null;

        var inner = firstLine[1..^1].Trim();
        return inner.Length == 0 ? null : inner;
    }

    /// <summary>
    /// Tách tiêu đề thành (số thứ tự, phần chữ). Không đánh số ⇒ số rỗng.
    /// </summary>
    public static (string Number, string Text) SplitNumber(string heading)
    {
        var m = NumberPrefix.Match(heading.Trim());
        if (!m.Success) return (string.Empty, heading.Trim());

        var text = m.Groups[2].Value.Trim();

        // Một dòng chỉ có số ("2.1") mà không có chữ thì không phải mục — rất hay gặp khi rút
        // chữ từ PDF (số trang, số hình lạc dòng). Trả về như tiêu đề không đánh số để nó
        // không tạo ra một nhánh rỗng trong cây.
        return text.Length == 0 ? (string.Empty, heading.Trim()) : (m.Groups[1].Value, text);
    }

    /// <summary>Cấp của một mục, suy từ số dấu chấm trong chuỗi đánh số.</summary>
    public static int DepthOf(string number)
        => string.IsNullOrEmpty(number) ? 0 : number.Count(c => c == '.');

    /// <summary>
    /// Dựng cây mục lục kèm mức thành thạo.
    ///
    /// <paramref name="chunks"/> không cần sắp sẵn — hàm tự sắp theo ChunkIndex, vì thứ tự
    /// đọc là thứ tự trong tài liệu và không được phép phụ thuộc thứ tự dòng trả về từ EF.
    /// </summary>
    public static IReadOnlyList<OutlineNode> Build(
        IReadOnlyList<ChunkRef> chunks,
        IReadOnlyList<TopicResult> topicResults)
        => BuildDetailed(chunks, topicResults).Nodes;

    /// <summary>
    /// Kết quả dựng mục lục, kèm cờ cho biết đã CHẠM TRẦN <see cref="MaxNodes"/> hay chưa.
    /// </summary>
    /// <param name="Nodes">Cây mục lục.</param>
    /// <param name="Truncated">
    /// True khi tài liệu còn tiêu đề chưa được đưa vào vì đã đủ <see cref="MaxNodes"/> mục.
    /// </param>
    public sealed record Outline(IReadOnlyList<OutlineNode> Nodes, bool Truncated);

    /// <summary>
    /// 🆕 (2026-09-07, đợt 7) Bản trả về CỜ CẮT tường minh.
    ///
    /// ━━ VÌ SAO CẦN, TRONG KHI ĐẾM SỐ MỤC LÀ BIẾT ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
    /// Người gọi trước đây suy ra bằng <c>nodes.Count >= MaxNodes</c>. Phép suy đó SAI ở
    /// đúng một ca, và là ca không thể phân biệt từ bên ngoài: một tài liệu có ĐÚNG 200 mục
    /// cho ra danh sách y hệt một tài liệu 500 mục bị cắt. Ở tài liệu đủ 200 mục, mục cuối
    /// bị co lại chỉ còn số đoạn của riêng nó, nên mọi ghi chú ở phần đuôi tài liệu rơi
    /// xuống nhóm "chưa xếp được vào mục" kèm một lời giải thích sai — trong khi mục lục
    /// hoàn toàn đầy đủ.
    ///
    /// Chỉ NƠI DỰNG mới biết vòng lặp có dừng sớm hay không, nên thông tin đó phải đi ra
    /// theo giá trị trả về chứ không để người gọi đoán lại.
    ///
    /// <see cref="Build"/> giữ nguyên chữ ký cũ (trả thẳng danh sách) cho những nơi không
    /// quan tâm tới cờ này — phần lớn người gọi và toàn bộ test hiện có.
    /// </summary>
    public static Outline BuildDetailed(
        IReadOnlyList<ChunkRef> chunks,
        IReadOnlyList<TopicResult> topicResults)
    {
        if (chunks is null || chunks.Count == 0)
            return new Outline(Array.Empty<OutlineNode>(), false);

        var biCat = false;

        // ── ① Gom các đoạn liên tiếp có CÙNG tiêu đề thành một mục ────────────────────────
        var sections = new List<(string Number, string Label, int Depth, int First, int Count)>();

        foreach (var chunk in chunks.OrderBy(c => c.ChunkIndex))
        {
            var heading = HeadingOf(chunk.Content);
            if (heading is null) continue;   // đoạn không nằm dưới tiêu đề nào — không vào mục lục

            // Gộp với mục ngay trước nếu trùng nhãn. Chỉ so với mục CUỐI chứ không tra cả
            // danh sách: một tiêu đề xuất hiện lại ở cuối tài liệu (mục "Bài tập" của từng
            // chương) là hai mục khác nhau thật, gộp chúng lại sẽ cho một mục trải khắp tài
            // liệu và chỉ số đoạn đầu tiên trỏ sai chỗ.
            var trungMucTruoc = sections.Count > 0
                && string.Equals(sections[^1].Label, heading, StringComparison.Ordinal);

            // 🔧 (2026-09-04) Chạm trần thì DỪNG TẠO MỤC MỚI, nhưng vẫn gộp tiếp các đoạn của
            // mục cuối. Bản đầu `break` ngay sau khi thêm mục thứ 200, nên mục đó luôn báo
            // "1 đoạn" dù nó có trải năm mươi đoạn — một con số sai hiện thẳng trên giao diện,
            // và test đếm số mục không thể thấy được.
            if (!trungMucTruoc && sections.Count >= MaxNodes) { biCat = true; break; }

            if (trungMucTruoc)
            {
                // Dựng lại cả bộ giá trị: đây là ValueTuple chứ không phải record, nên không
                // dùng được cú pháp `with`.
                var last = sections[^1];
                sections[^1] = (last.Number, last.Label, last.Depth, last.First, last.Count + 1);
                continue;
            }

            var (number, _) = SplitNumber(heading);
            sections.Add((number, heading, DepthOf(number), chunk.ChunkIndex, 1));
        }

        if (sections.Count == 0) return new Outline(Array.Empty<OutlineNode>(), biCat);

        // ── ② Chuẩn hoá từ khoá của từng chủ đề MỘT LẦN ───────────────────────────────────
        // Tách từ lại cho mỗi cặp (mục × chủ đề) sẽ là O(mục × chủ đề) lần gọi Tokenize; với
        // 200 mục và 50 chủ đề là 10.000 lần trên một lần tải trang. Chuẩn hoá trước thì chỉ
        // còn phép so tập hợp.
        // Bảo vệ CÂN XỨNG với tham số chunks ở trên. Đây là API công khai của một lớp thuần;
        // để một tham số ném NullReferenceException còn tham số kia trả về danh sách rỗng là
        // một hợp đồng không nhất quán, và người gọi sẽ đoán sai.
        var topics = (topicResults ?? Array.Empty<TopicResult>())
            .Select(t => (Result: t, Tokens: MeaningfulTokens(t.Topic)))
            .Where(t => t.Tokens.Count > 0)
            .ToList();

        // ── ③ Gắn câu hỏi vào mục, rồi GỘP LÊN CHA ────────────────────────────────────────
        //
        // 🔧 (2026-09-04) GỘP TẬP CHỦ ĐỀ, KHÔNG CỘNG SỐ.
        //
        // Bản đầu cộng thẳng totals[con] vào totals[cha]. Sai, và sai ở ca RẤT HAY GẶP: một
        // chủ đề khớp cả mục cha lẫn mục con thì bị đếm HAI LẦN ở cha. Mà chuyện đó gần như
        // luôn xảy ra, vì Overlap chia cho số từ của CHỦ ĐỀ — chủ đề "Định tuyến" khớp cả
        // "1 Định tuyến" lẫn "1.1 Định tuyến tĩnh" (tập từ của mục con là tập cha mở rộng).
        // Kết quả: chương hiện "12/20" trong khi cả lịch sử làm bài chỉ có 10 câu về nó — một
        // con số KHÔNG THỂ CÓ THẬT, và người học nhìn thấy ngay.
        //
        // Gộp TẬP CHỈ SỐ chủ đề rồi mới cộng thì mỗi chủ đề chỉ được tính đúng một lần cho mỗi
        // mục, đúng nghĩa "khớp mục này HOẶC bất kỳ mục con nào" mà tài liệu của OutlineNode
        // đã hứa.
        var matched = new List<HashSet<int>>(sections.Count);

        for (var i = 0; i < sections.Count; i++)
        {
            var set = new HashSet<int>();
            var labelTokens = MeaningfulTokens(sections[i].Label);

            if (labelTokens.Count > 0)
                for (var t = 0; t < topics.Count; t++)
                    if (Overlap(topics[t].Tokens, labelTokens) >= MinTopicOverlap)
                        set.Add(t);

            matched.Add(set);
        }

        // Vì sao duyệt NGƯỢC: các mục nằm theo thứ tự tài liệu, nên mục con luôn đứng SAU cha
        // và trước mục cùng cấp tiếp theo. Duyệt từ cuối lên thì khi tới một mục, mọi mục con
        // của nó đã gộp xong phần con của chúng — tức là gộp cả cây con chỉ trong một lượt,
        // không cần dựng cấu trúc cha-con thật.
        for (var i = sections.Count - 1; i >= 1; i--)
        {
            var parent = ParentIndexOf(sections, i);
            if (parent < 0) continue;
            matched[parent].UnionWith(matched[i]);
        }

        var nodes = new List<OutlineNode>(sections.Count);
        for (var i = 0; i < sections.Count; i++)
        {
            var s = sections[i];
            var tong = 0;
            var dung = 0;
            foreach (var t in matched[i])
            {
                tong += topics[t].Result.Total;
                dung += topics[t].Result.Correct;
            }
            nodes.Add(new OutlineNode(s.Number, s.Label, s.Depth, s.First, s.Count, tong, dung));
        }

        return new Outline(nodes, biCat);
    }

    /// <summary>
    /// Vị trí của mục CHA gần nhất của mục thứ <paramref name="index"/>, hoặc -1 nếu nó ở cấp gốc.
    ///
    /// Cha là mục gần nhất phía trước có cấp NHỎ HƠN. Không dựa vào chuỗi số ("2.1" là con của
    /// "2") vì tài liệu thật rất hay đánh số thiếu nhất quán — nhảy từ "2.1" sang "3.1" mà
    /// không có "3", hoặc trộn mục đánh số với mục không đánh số. Luật "cấp nhỏ hơn gần nhất"
    /// luôn cho một cây hợp lệ với MỌI dãy cấp, kể cả dãy hỏng.
    /// </summary>
    private static int ParentIndexOf(
        List<(string Number, string Label, int Depth, int First, int Count)> sections, int index)
    {
        for (var j = index - 1; j >= 0; j--)
            if (sections[j].Depth < sections[index].Depth) return j;
        return -1;
    }

    /// <summary>Từ có nghĩa của một chuỗi: đã bỏ dấu, bỏ từ dừng, bỏ token quá ngắn.</summary>
    private static HashSet<string> MeaningfulTokens(string? text)
    {
        var set = new HashSet<string>(StringComparer.Ordinal);
        foreach (var token in VietnameseText.Tokenize(text))
        {
            // Bỏ token thuần chữ số: phần đánh số "2.1" của tiêu đề tách ra thành "2" và "1",
            // và nếu giữ lại thì mục "2.1" sẽ khớp với mọi chủ đề nào tình cờ có số 2 hoặc 1.
            if (token.Length < 2 || VietnameseText.IsStopWord(token)) continue;
            if (token.All(char.IsDigit)) continue;
            set.Add(token);
        }
        return set;
    }

    /// <summary>
    /// Tỉ lệ từ của <paramref name="topicTokens"/> có mặt trong <paramref name="labelTokens"/>.
    ///
    /// Chia cho số từ của CHỦ ĐỀ chứ không phải của tiêu đề mục: chủ đề là thứ ngắn và cụ thể
    /// ("Định tuyến tĩnh"), tiêu đề mục thường dài hơn và có chữ thừa. Chia cho tiêu đề thì
    /// mục có tiêu đề dài sẽ gần như không bao giờ đạt ngưỡng, dù chủ đề nằm gọn trong nó.
    /// </summary>
    private static double Overlap(HashSet<string> topicTokens, HashSet<string> labelTokens)
    {
        if (topicTokens.Count == 0) return 0;
        var hits = topicTokens.Count(labelTokens.Contains);
        return (double)hits / topicTokens.Count;
    }
}
