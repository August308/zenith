namespace Zenith.Application.Features.WordShooter;

/// <summary>
/// 🆕 (2026-09-29, đợt 20) LỌC đầu ra của AI thành bộ thẻ chơi được.
///
/// ━━ VÌ SAO LỌC LÀ MỘT LỚP RIÊNG, KHÔNG NHÉT TRONG HANDLER ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
/// Vì đây là chỗ DUY NHẤT quyết định "thẻ nào chơi được", và nó phải test được mà không cần cơ
/// sở dữ liệu lẫn lời gọi AI. Nhét trong handler thì muốn kiểm một ca như "AI trả về hai thẻ
/// cùng đáp án khác hoa/thường" là phải dựng cả một AI giả.
///
/// Cùng vai trò với QuestionQualityValidator bên quiz — và cùng lý do tồn tại: đầu ra của mô
/// hình ngôn ngữ KHÔNG BAO GIỜ được tin trực tiếp. Không lọc thì bộ thẻ có những thẻ mà người
/// chơi không thể bắn dù biết đáp án, và triệu chứng nhìn thấy là "game bị lỗi", không phải
/// "AI sinh thẻ kém" — người học sẽ kết luận sai về chỗ hỏng.
///
/// Lớp THUẦN: không DB, không đọc đồng hồ.
/// </summary>
public static class WordPackExtraction
{
    /// <summary>Một thẻ đã qua lọc.</summary>
    /// <param name="Prompt">Gợi nhắc hiện ở đỉnh màn hình.</param>
    /// <param name="Answer">Chữ người chơi phải gõ.</param>
    /// <param name="Hint">Gợi ý phụ cho thuyền vàng; null nếu AI không cho gợi ý dùng được.</param>
    public sealed record Card(string Prompt, string Answer, string? Hint);

    /// <summary>Lý do một thẻ bị loại — để nói thật với người dùng thay vì im lặng bỏ đi.</summary>
    public enum LyDoLoai
    {
        /// <summary>Thiếu prompt hoặc answer, hoặc prompt quá ngắn.</summary>
        ThieuNoiDung,

        /// <summary>
        /// 🆕 (lượt soi thứ tư) Gợi nhắc dài hơn <see cref="WordShooterRules.MaxPromptChars"/>.
        ///
        /// Lý do riêng chứ không gộp vào ThieuNoiDung: hai ca này đòi người dùng làm hai việc khác
        /// nhau — thiếu nội dung thì đổi tài liệu, còn gợi nhắc quá dài thì ghi rõ yêu cầu cho AI
        /// ("mô tả ngắn trong một dòng").
        /// </summary>
        GoiNhacQuaDai,

        /// <summary>Đáp án dài hơn <see cref="WordShooterRules.MaxAnswerChars"/> ký tự.</summary>
        DapAnQuaDai,

        /// <summary>
        /// Gợi nhắc CHỨA SẴN đáp án ⇒ thẻ cho không: đọc gợi nhắc là biết phải gõ gì.
        ///
        /// AI mắc ca này rất thường xuyên với tài liệu định nghĩa thuật ngữ, vì cách tự nhiên
        /// nhất để mô tả một thuật ngữ là nhắc lại chính nó ("giao thức TCP là…" → đáp án "TCP").
        /// </summary>
        GoiNhacChuaDapAn,

        /// <summary>Đã có thẻ khác cùng đáp án.</summary>
        TrungDapAn
    }

    /// <param name="Cards">Các thẻ chơi được, giữ nguyên thứ tự AI sinh ra.</param>
    /// <param name="RawCount">Số thẻ AI trả về TRƯỚC khi lọc.</param>
    /// <param name="Rejected">
    /// Số thẻ bị loại theo từng lý do. Chỉ chứa lý do có ít nhất 1 thẻ.
    ///
    /// ⚠️ Đếm trên TOÀN BỘ danh sách thô, kể cả phần nằm sau khi đã đủ trần — vì nó mô tả CHẤT LƯỢNG
    /// ĐẦU RA CỦA AI, không mô tả bộ thẻ đã lưu. Kéo theo: <c>Cards.Count + Σ Rejected ≠ RawCount</c>,
    /// phần chênh là những thẻ hợp lệ bị bỏ vì vượt trần — hợp lệ, chỉ là không cần.
    /// </param>
    public sealed record Result(
        IReadOnlyList<Card> Cards,
        int RawCount,
        IReadOnlyDictionary<LyDoLoai, int> Rejected);

    /// <summary>
    /// Lọc danh sách thô thành bộ chơi được.
    /// </summary>
    /// <param name="raw">
    /// Cặp (prompt, answer, hint) đọc thẳng từ JSON của AI, chưa cắt khoảng trắng, có thể null.
    /// </param>
    /// <param name="maxCards">
    /// Trần số thẻ giữ lại. Mặc định <see cref="WordShooterRules.MaxCardsPerPack"/>.
    /// Thẻ vượt trần bị bỏ mà KHÔNG tính là "bị loại" — chúng hợp lệ, chỉ là không cần.
    /// </param>
    public static Result Filter(
        IEnumerable<(string? Prompt, string? Answer, string? Hint)> raw,
        int maxCards = WordShooterRules.MaxCardsPerPack)
    {
        if (maxCards < 1) maxCards = 1;

        var ketQua = new List<Card>();
        var loai = new Dictionary<LyDoLoai, int>();
        var daCo = new HashSet<string>(StringComparer.Ordinal);
        var tongTho = 0;

        void GhiLoai(LyDoLoai ly) => loai[ly] = loai.GetValueOrDefault(ly) + 1;

        foreach (var (promptTho, answerTho, hintTho) in raw)
        {
            tongTho++;

            var prompt = (promptTho ?? string.Empty).Trim();
            var answer = (answerTho ?? string.Empty).Trim();

            if (prompt.Length < WordShooterRules.MinPromptChars || answer.Length == 0)
            {
                GhiLoai(LyDoLoai.ThieuNoiDung);
                continue;
            }

            // Gợi nhắc quá dài: LOẠI. Không cắt bớt như với gợi ý, vì cắt một lời mô tả giữa câu
            // thường làm nó mất nghĩa ("giao thức dùng để…") và người chơi không nhận ra thẻ nào.
            if (prompt.Length > WordShooterRules.MaxPromptChars)
            {
                GhiLoai(LyDoLoai.GoiNhacQuaDai);
                continue;
            }

            // Kiểm ĐỘ DÀI trước kiểm "chứa sẵn đáp án": nếu một thẻ vướng cả hai thì lý do đáng
            // báo là độ dài — đó là cái người dùng sửa được bằng cách đổi yêu cầu cho AI.
            if (answer.Length > WordShooterRules.MaxAnswerChars)
            {
                GhiLoai(LyDoLoai.DapAnQuaDai);
                continue;
            }

            if (GoiNhacChuaDapAn(prompt, answer))
            {
                GhiLoai(LyDoLoai.GoiNhacChuaDapAn);
                continue;
            }

            // So trùng theo dạng ĐÃ CHUẨN HOÁ, cùng phép chuẩn hoá mà lúc chơi dùng để chấm.
            // Nếu chỗ này so nguyên văn thì "TCP" và "tcp" thành hai thẻ khác nhau, và trong ván
            // chơi người gõ "tcp" sẽ bắn vỡ cả hai — triệu chứng nhìn thấy: hai vật thể nổ cùng lúc.
            var khoa = WordShooterRules.Normalize(answer);
            if (!daCo.Add(khoa))
            {
                GhiLoai(LyDoLoai.TrungDapAn);
                continue;
            }

            // Phép kiểm cuối cùng phải là CHÍNH luật chơi, không phải một bản sao của nó. Nếu
            // WordShooterRules siết thêm điều kiện mà lớp này không gọi nó thì thẻ hỏng vẫn lọt
            // vào bộ rồi bị chặn lúc dựng ván — lúc đó ván thiếu thẻ mà không ai biết vì sao.
            if (!WordShooterRules.IsPlayable(prompt, answer))
            {
                GhiLoai(LyDoLoai.ThieuNoiDung);
                daCo.Remove(khoa);   // không giữ chỗ cho một thẻ đã bị loại
                continue;
            }

            // 🔧 (2026-09-29, đợt 20 — lượt soi độc lập) ĐỦ TRẦN thì thôi THÊM, nhưng vẫn duyệt
            // hết để RawCount đúng nghĩa "số thẻ AI trả về".
            //
            // Bản đầu `break` ngay tại đây. Hậu quả: AI trả 100 thẻ hợp lệ thì RawCount = 60 =
            // số thẻ giữ lại, và câu nói với người dùng thành "60 thẻ" thay vì nói thật tỉ lệ lọc.
            // Con số đó là toàn bộ lý do RawCount tồn tại.
            if (ketQua.Count >= maxCards) continue;

            // Gợi ý thì CẮT, không loại thẻ — xem WordShooterRules.MaxHintChars. Cắt ở đây chứ
            // không để cột nvarchar(200) tự chặn: cột tự chặn nghĩa là SaveChangesAsync ném.
            var hint = (hintTho ?? string.Empty).Trim();
            if (hint.Length > WordShooterRules.MaxHintChars)
                hint = hint[..WordShooterRules.MaxHintChars];

            ketQua.Add(new Card(prompt, answer, hint.Length == 0 ? null : hint));
        }

        return new Result(ketQua, tongTho, loai);
    }

    /// <summary>
    /// Gợi nhắc có chứa sẵn đáp án hay không.
    /// </summary>
    /// <remarks>
    /// So trên dạng đã chuẩn hoá (hạ chữ thường, gom khoảng trắng) vì "Giao thức TCP" phải bị
    /// bắt khi đáp án là "tcp".
    ///
    /// ⚠️ Đáp án NGẮN (dưới 3 ký tự) thì KHÔNG áp phép kiểm này. Lý do: chuỗi 1–2 ký tự nằm lọt
    /// trong chữ khác quá dễ — đáp án "n" sẽ bị coi là "chứa trong" hầu hết mọi gợi nhắc tiếng
    /// Việt, và toàn bộ thẻ có đáp án một ký tự (ký hiệu toán, biến số) bị loại oan.
    /// Với đáp án ngắn thì chỉ phép so BẰNG NHAU trong WordShooterRules.IsPlayable còn hiệu lực.
    /// </remarks>
    public static bool GoiNhacChuaDapAn(string? prompt, string? answer)
    {
        var p = WordShooterRules.Normalize(prompt);
        var a = WordShooterRules.Normalize(answer);

        if (a.Length < 3) return false;
        return p.Contains(a, StringComparison.Ordinal);
    }
}
