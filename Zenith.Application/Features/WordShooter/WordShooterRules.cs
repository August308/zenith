using System.Text;

namespace Zenith.Application.Features.WordShooter;

/// <summary>
/// 🆕 (2026-09-29, đợt 20) LUẬT của game "Bắn Chữ" — thể loại typing shooter: vật thể mang chữ
/// trôi xuống, người chơi gõ đúng chữ thì đạn phá vỡ nó.
///
/// ━━ VÌ SAO KHÔNG GỌI LÀ "TỪ VỰNG" ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
/// Cơ chế thật của game là CẶP GỢI NHẮC → ĐÁP ÁN NGẮN, và từ vựng chỉ là một hình dạng của nó.
/// Thuật ngữ → định nghĩa, sự kiện → năm, ký hiệu → tên đại lượng đều rơi vào đúng khuôn đó.
/// Nếu đặt tên miền khái niệm là "từ vựng" thì mỗi loại tài liệu mới sẽ đòi một chế độ chơi
/// riêng (GameMode.Terminology, GameMode.Dates…) và một đường mã riêng. Đặt tên là "cặp gợi
/// nhắc" thì tài liệu nào cũng dùng chung một đường.
///
/// ━━ GAME NÀY LUYỆN GÌ — NÓI RÕ ĐỂ KHÔNG NHẦM ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
/// Vật thể rơi xuống MANG SẴN đáp án, nên người chơi gõ lại chữ họ đang NHÌN THẤY. Nghĩa là
/// phần lớn thời gian game luyện NHẬN DIỆN (nhìn thấy và biết nó ứng với gợi nhắc nào), KHÔNG
/// luyện TRUY XUẤT (tự nhớ ra). Đây là lựa chọn có chủ đích, không phải sơ suất: khi có 3–5 vật
/// thể cùng rơi thì nhận diện là kỹ năng duy nhất khả thi.
///
/// Hệ quả phải chấp nhận: game này KHÔNG thay thế được flashcard. Flashcard lo phần nhớ ra,
/// game lo phần nhận ra nhanh.
///
/// Phần truy xuất thật nằm ở THUYỀN VÀNG (xem <see cref="IsGolden"/>): vật thể đó chỉ hiện gợi
/// nhắc, người chơi phải TỰ GÕ đáp án. Và chỉ những lần bắn thuyền vàng mới đáng ghi vào FSRS
/// như một lần ôn, vì chỉ lần đó mới thật sự đo được người học có nhớ hay không.
///
/// ━━ QUY ƯỚC CHUNG CỦA DỰ ÁN ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
/// Lớp THUẦN: không chạm cơ sở dữ liệu, không gọi DateTime.UtcNow bên trong. Thời gian và số
/// ngẫu nhiên đều là tham số truyền vào, nhờ vậy test trực tiếp không cần mock.
/// </summary>
public static class WordShooterRules
{
    // ── Giới hạn của một thẻ chơi được ──────────────────────────────────────────────────

    /// <summary>
    /// ⚠️ LUẬT CỨNG: đáp án dài hơn ngần này thì KHÔNG chơi được, phải loại từ lúc AI trích.
    ///
    /// Không phải con số cho đẹp. Tài liệu học thuật sinh ra cả hai loại: "độ phức tạp trung
    /// bình của quicksort → n log n" (chơi được) lẫn "điều kiện để cây AVL cân bằng → hiệu
    /// chiều cao hai cây con không vượt quá 1" (gõ trong lúc vật thể đang rơi là hình phạt,
    /// không phải game). Thà nói thẳng với người dùng "tài liệu này chỉ trích được 12 thẻ chơi
    /// được" còn hơn sinh 40 thẻ mà 28 thẻ không ai gõ nổi.
    /// </summary>
    public const int MaxAnswerChars = 20;

    /// <summary>Gợi nhắc quá ngắn thì không đủ thông tin để nhận ra thẻ nào.</summary>
    public const int MinPromptChars = 2;

    /// <summary>
    /// 🆕 (2026-09-29, đợt 20 — lượt soi thứ tư) Trần độ dài gợi nhắc.
    ///
    /// ━━ VÌ SAO CẦN ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
    /// KHỚP ĐÚNG với cột nvarchar(500) của WordPackItems.Prompt. Trước khi có hằng số này, gợi
    /// nhắc lấy nguyên văn từ AI và không ai chặn độ dài — AI trả về một prompt dạng đoạn văn là
    /// SaveChangesAsync ném "String or binary data would be truncated", cả lượt sinh vỡ SAU KHI
    /// đã tốn một lần gọi AI có tiền. Người dùng thấy "không tạo được bộ thẻ" mà không hiểu vì sao.
    ///
    /// Cũng là trần HIỂN THỊ hợp lý: ô gợi nhắc ở đỉnh màn hình chỉ một dòng, dài hơn thì bị cắt
    /// bằng dấu ba chấm và người chơi không đọc được đủ để nhận ra thẻ.
    /// </summary>
    public const int MaxPromptChars = 500;

    /// <summary>
    /// Trần độ dài gợi ý. Khớp cột nvarchar(200) của WordPackItems.Hint.
    ///
    /// Khác MaxPromptChars ở cách xử lý khi vượt: gợi ý dài thì CẮT chứ không loại thẻ — gợi ý chỉ
    /// là phần phụ của thuyền vàng, mất nó không làm thẻ hỏng, còn loại cả thẻ vì một gợi ý dài là
    /// bỏ một thẻ hoàn toàn chơi được.
    /// </summary>
    public const int MaxHintChars = 200;

    /// <summary>Số thẻ tối thiểu để một bộ chơi được. Dưới mức này ván đấu chỉ lặp lại vài thẻ.</summary>
    public const int MinCardsToPlay = 4;

    /// <summary>Trần số thẻ một bộ. Bộ quá lớn làm ván không bao giờ kết thúc và tốn token vô ích.</summary>
    public const int MaxCardsPerPack = 60;

    // ── Luật ván đấu ────────────────────────────────────────────────────────────────────

    /// <summary>Số mạng. Ba lần để rơi là hết ván.</summary>
    public const int Lives = 3;

    /// <summary>Trần cấp độ. Trên mức này game không khó thêm được nữa mà chỉ còn bất khả thi.</summary>
    public const int MaxLevel = 8;

    /// <summary>
    /// Số thẻ phá được để lên một cấp.
    ///
    /// 🔧 (2026-09-29, đợt 20) 6 → 3. Mô phỏng nhịp sinh làm lộ ra rằng với 6, một ván
    /// <see cref="CardsPerRound"/> = 20 thẻ chỉ đạt tới CẤP 4 — nghĩa là cấp 5 đến 8 là CẤP CHẾT,
    /// không người chơi nào từng thấy. Cả đường tăng khó (số vật thể cùng lúc 2→5, thời gian rơi
    /// giảm 4,2 giây) được hiệu chỉnh cho một vùng mà game chưa bao giờ bước vào; thực tế người
    /// chơi chỉ gặp 2→3 vật thể và ván gần như không khó thêm từ đầu đến cuối.
    ///
    /// Với 3 thì ván 20 thẻ đạt cấp 7 — dùng gần hết thang, và <see cref="MaxLevel"/> trở lại là
    /// một cái trần thật chứ không phải con số trang trí. Cấp 8 vẫn còn chỗ cho ván dài hơn nếu về
    /// sau CardsPerRound được nâng.
    ///
    /// Đã loại phương án nâng CardsPerRound lên 40 để với tới cấp 8: lý do giữ 20 vẫn đúng (xem
    /// CardsPerRound) — ván dài hơn làm người học mệt và bắt đầu gõ bừa, và lúc đó dữ liệu "bắn
    /// trượt" cuối ván không còn phản ánh chuyện họ nhớ hay không nhớ.
    /// </summary>
    public const int DestroyedPerLevel = 3;

    /// <summary>Trần số vật thể cùng lúc trên màn hình.</summary>
    public const int MaxOnScreenCap = 5;

    /// <summary>Cứ đến lượt sinh thứ N thì ra một thuyền vàng (chế độ truy xuất).</summary>
    public const int GoldenEveryNth = 5;

    // ── Chấm điểm ───────────────────────────────────────────────────────────────────────

    public const int BasePoints = 100;
    public const int MaxTimeBonus = 50;
    public const int GoldenMultiplier = 2;
    public const int StreakBonusPerHit = 10;
    public const int MaxStreakCounted = 5;

    /// <summary>
    /// Cấp độ hiện tại theo số thẻ đã phá. Bắt đầu từ 1.
    /// </summary>
    public static int LevelFor(int destroyed)
    {
        if (destroyed < 0) destroyed = 0;
        var level = destroyed / DestroyedPerLevel + 1;
        return level > MaxLevel ? MaxLevel : level;
    }

    /// <summary>
    /// Số vật thể được phép cùng lúc trên màn hình.
    ///
    /// ⚠️ Đây là đòn TĂNG KHÓ CHÍNH, không phải tốc độ rơi. Bốn từ rơi chậm khó hơn một từ rơi
    /// nhanh, mà người chơi vẫn ĐỌC KỊP — cái bị thử thách là khả năng chọn giữa nhiều mục
    /// tiêu, không phải tốc độ mắt. Tăng khó bằng tốc độ thì đến một lúc chữ trôi nhanh hơn
    /// khả năng đọc của bất kỳ ai và game hết chỗ khó, chỉ còn bất khả thi.
    /// </summary>
    public static int MaxOnScreen(int level)
    {
        if (level < 1) level = 1;
        // Cấp 1–2 → 2 vật thể, cấp 3–4 → 3, cấp 5–6 → 4, cấp 7+ → 5.
        var n = 2 + (level - 1) / 2;
        return n > MaxOnScreenCap ? MaxOnScreenCap : n;
    }

    /// <summary>
    /// Sàn thời gian rơi — phụ thuộc ĐỘ DÀI ĐÁP ÁN, không phải một hằng số.
    ///
    /// Một hằng số sàn (ví dụ 4 giây) là bẫy: 4 giây đủ thoải mái cho "cat" nhưng với đáp án
    /// 20 ký tự thì đòi ~300 ký tự/phút — nhanh hơn phần lớn sinh viên gõ được, nên thẻ dài
    /// trở thành thẻ KHÔNG THỂ bắn dù người học biết đáp án. Sàn phải tỉ lệ với lượng việc gõ.
    ///
    /// Mốc 0,2 giây/ký tự ≈ 300 ký tự/phút là mức gõ khá nhanh; cộng 3 giây để đọc gợi nhắc
    /// và tìm mục tiêu. Với 20 ký tự ra 7 giây, với 5 ký tự ra 4 giây.
    ///
    /// ⚠️ (đợt 20, đo bằng shooter_sim.py) Với bộ hằng số HIỆN TẠI, sàn này là LÁ CHẮN PHÒNG XA
    /// chứ không phải phép chặn đang hoạt động — nó KHÔNG BAO GIỜ chạm tới:
    /// <code>
    ///   thời gian rơi thấp nhất = 9,0 + 0,25n − 0,6·(MaxLevel−1) − 1,5 = 3,3 + 0,25n
    ///   sàn                     = 3,0 + 0,20n
    ///   hiệu                    = 0,3 + 0,05n  &gt; 0  với mọi n ≥ 1
    /// </code>
    /// Ghi rõ ra đây vì một lá chắn chết mà tưởng là đang gác thì tệ hơn không có: người sửa sau
    /// này nâng <see cref="MaxLevel"/> lên 20 sẽ tin rằng sàn vẫn đỡ giúp mình. Mô phỏng có phép
    /// kiểm khoá chuyện đó — nâng MaxLevel là nó đỏ ngay và nói sàn đã bắt đầu có tác dụng.
    /// </summary>
    public static double MinFallSeconds(int answerLength)
    {
        if (answerLength < 1) answerLength = 1;
        return 3.0 + 0.2 * answerLength;
    }

    /// <summary>
    /// Số giây một vật thể rơi từ đỉnh tới đáy.
    /// </summary>
    /// <param name="level">Cấp độ hiện tại (1..<see cref="MaxLevel"/>).</param>
    /// <param name="answerLength">Số ký tự người chơi phải gõ.</param>
    /// <param name="known">
    /// Người học đã nắm chắc thẻ này chưa (lấy từ trạng thái FSRS ở tầng gọi). Thẻ đã vững thì
    /// rơi nhanh hơn, thẻ chưa chắc thì được thêm thời gian. Zenith đã có sẵn dữ liệu này nên
    /// không cần đoán — và đây là chỗ khiến game thích ứng theo từng người học thật, chứ không
    /// chỉ theo số ván đã chơi.
    /// </param>
    public static double FallSeconds(int level, int answerLength, bool known)
    {
        if (level < 1) level = 1;
        if (answerLength < 1) answerLength = 1;

        var giay = 9.0                          // nền: thoải mái cho người mới
                   + 0.25 * answerLength        // đáp án dài thì cho thêm thời gian gõ
                   - 0.6 * (level - 1)          // lên cấp thì nhanh dần
                   - (known ? 1.5 : 0.0);       // thẻ đã vững không cần nhiều thời gian

        var san = MinFallSeconds(answerLength);
        if (giay < san) giay = san;
        // Trần 20 giây: trên mức này vật thể đứng gần như bất động và game mất hết nhịp.
        return giay > 20.0 ? 20.0 : giay;
    }

    /// <summary>
    /// Lượt sinh thứ <paramref name="spawnIndex"/> (đếm từ 0) có phải thuyền vàng.
    ///
    /// KHÔNG bao giờ là lượt đầu tiên: người chơi cần thấy luật thường trước khi bị đòi tự nhớ
    /// đáp án, nếu không thì vật thể đầu ván đã là thứ họ chưa hiểu cách bắn.
    /// </summary>
    public static bool IsGolden(int spawnIndex)
        => spawnIndex > 0 && spawnIndex % GoldenEveryNth == 0;

    /// <summary>
    /// Điểm cho một lần bắn trúng.
    /// </summary>
    /// <param name="golden">Thuyền vàng (phải tự nhớ đáp án) thì điểm nhân đôi.</param>
    /// <param name="secondsLeftRatio">
    /// Phần thời gian còn lại khi bắn trúng, 0..1. Tầng gọi tự tính từ thời gian rơi — lớp này
    /// KHÔNG đọc đồng hồ (quy ước chung của dự án).
    /// </param>
    /// <param name="streak">Số lần bắn trúng liên tiếp TRƯỚC lần này.</param>
    /// <remarks>
    /// Bắn sai được 0 điểm, nên "bắn chậm mà đúng" luôn hơn "bắn nhanh mà sai" — cùng nguyên
    /// tắc với <c>DuelRules.PointsFor</c>. Nếu bắn nhanh-sai có thể thắng thì game thưởng cho
    /// việc gõ bừa, tức thưởng đúng thứ nó định dạy người ta tránh.
    /// </remarks>
    public static int PointsFor(bool golden, double secondsLeftRatio, int streak)
    {
        if (secondsLeftRatio < 0) secondsLeftRatio = 0;
        if (secondsLeftRatio > 1) secondsLeftRatio = 1;
        if (streak < 0) streak = 0;

        // MidpointRounding.AwayFromZero, KHÔNG để mặc định.
        //
        // Math.Round của .NET mặc định làm tròn VỀ SỐ CHẴN (banker's rounding): 22,5 → 22 nhưng
        // 23,5 → 24. Math.round của JavaScript thì luôn làm tròn NỬA LÊN: 22,5 → 23.
        // Bản chấm điểm trong word-shooter.js là bản sao của hàm này, nên để mặc định là hai bên
        // lệch 1 điểm ở đúng các mốc x,5 — và mô phỏng shooter_sim.py (dùng round() của Python, cũng
        // làm tròn về số chẵn) sẽ báo lệch với JS mà không ai biết bên nào mới là bên sai.
        // Chọn AwayFromZero vì đó là quy tắc mà cả JS lẫn trực giác người dùng đều theo.
        var thuong = (int)Math.Round(MaxTimeBonus * secondsLeftRatio, MidpointRounding.AwayFromZero);
        var chuoi = Math.Min(streak, MaxStreakCounted) * StreakBonusPerHit;
        var diem = BasePoints + thuong + chuoi;
        return golden ? diem * GoldenMultiplier : diem;
    }

    /// <summary>
    /// Chuẩn hoá chuỗi trước khi so: bỏ khoảng trắng đầu/cuối, gom khoảng trắng liên tiếp
    /// thành một, hạ chữ thường.
    /// </summary>
    /// <remarks>
    /// ⚠️ CỐ Ý KHÔNG bỏ dấu tiếng Việt. Bỏ dấu thì "hoc" khớp "học", "thang" khớp "tháng" —
    /// và với tài liệu tiếng Việt (thuật ngữ chuyên ngành, tên định lý) điều đó xoá sạch mục
    /// đích của game: người học gõ sai dấu vẫn được tính đúng nên không bao giờ học được dấu.
    ///
    /// Chỉ khoan dung với hai thứ KHÔNG mang nghĩa: chữ hoa/thường và khoảng trắng. Đáp án
    /// "n log n" phải khớp "N  Log  N" vì khoảng trắng gấp đôi là lỗi bàn phím, không phải lỗi
    /// kiến thức.
    ///
    /// Dùng ToLowerInvariant chứ không ToLower(): ToLower() theo văn hoá máy, và trên máy đặt
    /// vùng Thổ Nhĩ Kỳ thì "I" hạ thành "ı" (không dấu chấm) nên "IT" không còn khớp "it".
    /// Lỗi kiểu này chỉ lộ ra trên máy người khác — đúng loại lỗi không ai gỡ được từ xa.
    ///
    /// ⚠️ Bản JS (word-shooter.js) là bản sao của hàm này, và hai bản KHÔNG đồng nhất tuyệt đối:
    ///   • Tập ký tự trắng khác nhau — char.IsWhiteSpace coi U+0085 là trắng nhưng U+FEFF thì không,
    ///     còn \s của regex JS thì ngược lại.
    ///   • "İ" (U+0130): toLowerCase() của JS cho hai ký tự (i + dấu chấm tổ hợp), còn
    ///     ToLowerInvariant() giữ nguyên.
    /// Chỉ chạm tới đáp án chứa đúng ba ký tự đó, nên gần như không xảy ra với tài liệu tiếng Việt.
    /// Ghi ra đây để người sau không tin hai bản bằng nhau 100% rồi dùng một bản làm chuẩn cho bản kia.
    /// </remarks>
    public static string Normalize(string? s)
    {
        if (string.IsNullOrWhiteSpace(s)) return string.Empty;

        var sb = new StringBuilder(s.Length);
        var vuaGapTrang = false;
        foreach (var c in s.Trim())
        {
            if (char.IsWhiteSpace(c))
            {
                // Gom mọi loại khoảng trắng (space, tab, nbsp) thành MỘT dấu cách thường.
                if (!vuaGapTrang) sb.Append(' ');
                vuaGapTrang = true;
                continue;
            }
            vuaGapTrang = false;
            sb.Append(c);
        }

        return sb.ToString().ToLowerInvariant();
    }

    /// <summary>Người chơi gõ có khớp đáp án hay không.</summary>
    public static bool Matches(string? typed, string? answer)
    {
        var a = Normalize(answer);
        if (a.Length == 0) return false;   // thẻ hỏng thì không thể "đúng"
        return string.Equals(Normalize(typed), a, StringComparison.Ordinal);
    }

    /// <summary>
    /// Một cặp (gợi nhắc, đáp án) có chơi được không. Dùng ở CẢ HAI phía: lọc đầu ra của AI
    /// lúc trích bộ, và chặn thẻ hỏng lúc dựng ván — vì bộ có thể đã lưu từ trước khi luật siết.
    /// </summary>
    public static bool IsPlayable(string? prompt, string? answer)
    {
        var p = (prompt ?? string.Empty).Trim();
        var a = (answer ?? string.Empty).Trim();

        if (p.Length < MinPromptChars || p.Length > MaxPromptChars) return false;
        if (a.Length == 0 || a.Length > MaxAnswerChars) return false;

        // Gợi nhắc TRÙNG đáp án thì thẻ vô nghĩa: đọc gợi nhắc là biết phải gõ gì, không còn
        // gì để nhớ. AI sinh ra ca này khá thường xuyên với tài liệu định nghĩa thuật ngữ.
        if (Normalize(p) == Normalize(a)) return false;

        return true;
    }

    /// <summary>
    /// Số thẻ một ván sẽ dùng. Bộ lớn hơn số này thì bốc ngẫu nhiên ở tầng gọi.
    /// </summary>
    public static int CardsPerRound(int packSize)
    {
        if (packSize < 0) packSize = 0;
        // 20 thẻ ≈ 3–4 phút chơi. Dài hơn thì người học mệt và bắt đầu gõ bừa, tức dữ liệu
        // "bắn trượt" cuối ván không còn phản ánh chuyện họ nhớ hay không nhớ.
        return Math.Min(packSize, 20);
    }
}
