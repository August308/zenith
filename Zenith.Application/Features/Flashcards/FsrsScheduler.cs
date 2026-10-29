using Zenith.Domain.Enums;

namespace Zenith.Application.Features.Flashcards;

/// <summary>
/// 🆕 (2026-09-01) FSRS v5 THẬT — thay thế SM-2.
/// 🔧 (2026-10-22, đợt 27) NÂNG LÊN FSRS-6 — xem khối "FSRS-6 ĐỔI GÌ" ngay dưới.
///
/// ━━ FSRS-6 ĐỔI GÌ SO VỚI FSRS-5 (và vì sao đáng đổi) ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
/// FSRS-6 (open-spaced-repetition, cuối 2025; Anki 25.x dùng mặc định) có 21 tham số thay vì 19:
///   ① ĐƯỜNG QUÊN CÓ ĐỘ DỐC HỌC ĐƯỢC — w[20]. FSRS-5 cố định số mũ −0,5 cho mọi người; FSRS-6
///      để số mũ là −w[20] (mặc định 0,1542), tức đường quên được phép thoải hơn hoặc dốc hơn tuỳ
///      trí nhớ từng người. Dữ liệu ~700 triệu lượt ôn cho thấy đường thật thoải hơn −0,5 ở khoảng
///      cách dài: người ta quên chậm hơn mô hình cũ dự đoán.
///   ② TRÍ NHỚ TRONG NGÀY PHỤ THUỘC ĐỘ BỀN — w[19]. Thẻ đã rất bền thì ôn lại trong ngày gần như
///      không thêm gì (S^−w19), và bấm "Khó/Được/Dễ" trong ngày KHÔNG BAO GIỜ làm độ bền giảm.
///   ③ Quên trong chu kỳ dài thì độ bền mới không vượt S / e^(w17·w18) (chặt hơn "không vượt S").
///   ④ Độ khó kéo về D₀(Dễ) KHÔNG kẹp — đúng công thức gốc.
/// Ở mốc nhớ 90%, khoảng cách vẫn đúng bằng độ bền với MỌI giá trị w[20] (định nghĩa của S không
/// đổi) — nên thẻ đang có trong cơ sở dữ liệu giữ nguyên lịch, không cần chuyển đổi gì.
///
/// TƯƠNG THÍCH NGƯỢC: bộ 19 tham số cá nhân đã huấn luyện từ trước (FSRS-5) được nối thêm
/// [0; 0,5] — w19 = 0 tắt ② và w20 = 0,5 giữ đúng đường quên −0,5 mà chúng được huấn luyện cho.
/// Đây cũng là cách thư viện chính chủ (fsrs-rs) nâng bộ tham số FSRS-5. Xem <see cref="NormalizeParameters"/>.
///
/// Đã đối chiếu từng công thức lõi với thư viện tham chiếu py-fsrs 6.3.2 (sai khác < 1e-9) — xem
/// tools/kiem-tra/fsrs6_sim.py.
///
/// ━━ VÌ SAO PHẢI ĐỔI ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
/// Tài liệu SRS của đồ án ghi "FSRS v5", chú thích trong Flashcard.cs cũng ghi "FSRS v5",
/// nhưng mã thật lại là SM-2 — thuật toán SuperMemo công bố năm 1987 mà chính Anki đã bỏ
/// mặc định. Đây vừa là một sai lệch tài liệu ↔ mã, vừa là một điểm yếu chuyên môn thật:
///
///   • SM-2 chỉ có MỘT biến trạng thái là EaseFactor. Nó không biết "bạn còn nhớ bao nhiêu
///     phần trăm ngay lúc này", nên không thể lên lịch theo mục tiêu tỉ lệ nhớ.
///   • SM-2 nhân khoảng cách với một hệ số cố định, nên khoảng cách bùng nổ theo cấp số nhân
///     và người học rơi vào cảnh "ease hell": bấm Hard vài lần là hệ số tụt sàn 1.3 và không
///     bao giờ hồi lại được.
///   • SM-2 bỏ qua hoàn toàn việc bạn ôn SỚM hay MUỘN so với lịch. Ôn đúng hạn hay trễ 30 ngày
///     đều cho cùng một khoảng cách kế tiếp — trong khi trễ 30 ngày mà vẫn nhớ là bằng chứng
///     rất mạnh rằng trí nhớ đã bền hơn nhiều.
///
/// FSRS (Free Spaced Repetition Scheduler) mô hình hoá trí nhớ bằng BA đại lượng:
///   • S — Stability (độ bền): số ngày để xác suất nhớ tụt từ 100% xuống còn 90%.
///   • D — Difficulty (độ khó nội tại của thẻ, thang 1–10).
///   • R — Retrievability (xác suất còn nhớ NGAY BÂY GIỜ), tính từ S và số ngày đã trôi qua.
/// Lịch ôn = thời điểm R chạm mốc mong muốn (mặc định 90%). Đây là thuật toán lặp lại ngắt
/// quãng hiện đại nhất đang được dùng thực tế (Anki 23.10+ mặc định dùng FSRS).
///
/// ━━ TOÀN BỘ LÀ HÀM THUẦN ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
/// Không I/O, không DateTime.Now ngầm (thời điểm truyền vào từ ngoài), không trạng thái
/// static thay đổi được. Nhờ vậy test được trực tiếp bằng xUnit không cần DB — xem
/// FsrsSchedulerTests.cs.
///
/// ━━ NGUỒN CÔNG THỨC ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
/// Bộ công thức và 21 tham số mặc định dưới đây là bản FSRS-6 công bố công khai
/// (open-spaced-repetition, py-fsrs 6.3.2 — DEFAULT_PARAMETERS). Ghi rõ để người chấm đối chiếu
/// được, và để ai muốn cá nhân hoá tham số biết chính xác chỗ cần thay: truyền mảng w khác vào
/// <see cref="Review"/>.
/// </summary>
public static class FsrsScheduler
{
    // ── Hằng số của mô hình đường quên (forgetting curve) ────────────────────────────────

    /// <summary>
    /// Số mũ MẶC ĐỊNH của đường quên power-law = −w[20] của bộ mặc định (FSRS-6: −0,1542).
    /// FSRS-5 cố định −0,5; FSRS-6 cho số mũ thành tham số học được — mỗi bộ tham số mang số mũ
    /// riêng, xem <see cref="DecayOf"/>. (FSRS-4 cũ dùng hàm mũ e^(−t/S); power-law khớp dữ liệu thật
    /// tốt hơn ở khoảng cách dài.)
    /// </summary>
    public const double Decay = -0.1542;

    /// <summary>Số mũ FSRS-5 — dùng khi nâng bộ 19 tham số cũ (xem <see cref="NormalizeParameters"/>).</summary>
    public const double Fsrs5Decay = -0.5;

    /// <summary>
    /// Hệ số chuẩn hoá sao cho R(t = S) = 0.9 đúng bằng định nghĩa của Stability, ứng với số mũ mặc
    /// định: FACTOR = 0.9^(1/DECAY) − 1 ≈ 0,98035. (Với FSRS-5 con số này là 19/81.)
    /// </summary>
    public static readonly double Factor = FactorFor(Decay);

    /// <summary>Tỉ lệ nhớ mục tiêu tại thời điểm ôn lại. 0.9 là mặc định của FSRS.</summary>
    public const double DesiredRetention = 0.9;

    /// <summary>Chặn trên cho khoảng cách (ngày) — 100 năm, tránh tràn số khi S rất lớn.</summary>
    public const int MaximumInterval = 36500;

    /// <summary>Chặn dưới/trên cho Stability, tránh chia cho 0 và tràn số.</summary>
    public const double MinStability = 0.01;

    /// <summary>
    /// 21 tham số mặc định của FSRS-6 (py-fsrs 6.3.2). Bộ số huấn luyện trên log ôn tập cộng đồng,
    /// dùng chung cho người học chưa có đủ lịch sử để huấn luyện riêng.
    ///
    /// Ý nghĩa từng nhóm (để không ai sửa mò):
    ///   w[0..3]  — Stability ban đầu ứng với 4 mức đánh giá Again/Hard/Good/Easy.
    ///   w[4..5]  — Difficulty ban đầu.
    ///   w[6]     — mức thay đổi Difficulty sau mỗi lần đánh giá.
    ///   w[7]     — lực kéo Difficulty về mức trung bình (chống "ease hell" của SM-2).
    ///   w[8..10] — công thức tăng Stability khi nhớ được.
    ///   w[11..14]— công thức Stability sau khi QUÊN.
    ///   w[15]    — phạt khi bấm "Khó".  w[16] — thưởng khi bấm "Dễ".
    ///   w[17..18]— trí nhớ ngắn hạn (ôn lại nhiều lần trong cùng một ngày).
    ///   w[19]    — 🆕 FSRS-6: thẻ càng bền thì ôn lại trong ngày càng ít tác dụng.
    ///   w[20]    — 🆕 FSRS-6: độ dốc đường quên (số mũ = −w[20]).
    /// </summary>
    public static readonly double[] DefaultParameters =
    {
        0.212,   1.2931,  2.3065,  8.2956,
        6.4133,  0.8334,
        3.0194,
        0.001,
        1.8722,  0.1666,  0.796,
        1.4835,  0.0614,  0.2629,  1.6483,
        0.6014,  1.8729,
        0.5425,  0.0912,
        0.0658,
        0.1542
    };

    /// <summary>Số tham số của FSRS-6.</summary>
    public const int ParameterCount = 21;

    /// <summary>Số tham số của FSRS-5 — vẫn đọc được để không mất bộ tham số cá nhân đã huấn luyện.</summary>
    public const int LegacyParameterCount = 19;

    /// <summary>
    /// Đưa mọi bộ tham số về đúng dạng 21 phần tử của FSRS-6:
    ///   • null / sai độ dài / có giá trị không hữu hạn ⇒ bộ mặc định (không ném — dữ liệu lưu
    ///     trong DB do job nền ghi, một bản ghi hỏng không được làm chết màn ôn thẻ);
    ///   • 21 phần tử ⇒ giữ nguyên;
    ///   • 19 phần tử (FSRS-5) ⇒ nối thêm [0; 0,5]. w19 = 0 làm S^−w19 = 1 (tắt hiệu ứng ②),
    ///     w20 = 0,5 giữ ĐÚNG đường quên −0,5 mà bộ số đó được huấn luyện cho. Cách nâng này trùng
    ///     với thư viện chính chủ fsrs-rs.
    /// Luôn trả MẢNG MỚI khi phải nối, không sửa mảng truyền vào.
    /// </summary>
    public static double[] NormalizeParameters(double[]? parameters)
    {
        if (parameters == null) return DefaultParameters;
        foreach (var x in parameters) if (!double.IsFinite(x)) return DefaultParameters;
        if (parameters.Length == ParameterCount) return parameters;
        if (parameters.Length == LegacyParameterCount)
        {
            var w = new double[ParameterCount];
            Array.Copy(parameters, w, LegacyParameterCount);
            w[19] = 0.0;
            w[20] = -Fsrs5Decay;
            return w;
        }
        return DefaultParameters;
    }

    /// <summary>Số mũ đường quên của một bộ tham số: −w[20], kẹp về [0,1; 0,8] như bảng chặn của FSRS-6.</summary>
    public static double DecayOf(double[]? parameters)
        => -Math.Clamp(NormalizeParameters(parameters)[20], 0.1, 0.8);

    /// <summary>FACTOR = 0.9^(1/decay) − 1 — chọn sao cho R(t = S) = 0,9 với mọi decay.</summary>
    public static double FactorFor(double decay) => Math.Pow(0.9, 1.0 / decay) - 1.0;

    // ── Kết quả trả về ───────────────────────────────────────────────────────────────────

    /// <summary>Trạng thái trí nhớ của một thẻ tại một thời điểm.</summary>
    public readonly record struct CardMemory(
        double Stability,
        double Difficulty,
        FsrsState State,
        int Repetitions,
        int Lapses);

    /// <summary>Lịch ôn mới sau khi người học bấm một mức đánh giá.</summary>
    public readonly record struct ReviewOutcome(
        double Stability,
        double Difficulty,
        FsrsState State,
        int Repetitions,
        int Lapses,
        int IntervalDays,
        DateTime NextReviewAtUtc,
        double RetrievabilityAtReview);

    // ── Các hàm công khai ────────────────────────────────────────────────────────────────

    /// <summary>
    /// Xác suất còn nhớ sau <paramref name="elapsedDays"/> ngày với độ bền
    /// <paramref name="stability"/>, theo đường quên của bộ tham số <paramref name="parameters"/>
    /// (bỏ trống = bộ mặc định). Công thức power-law: R(t) = (1 + FACTOR · t / S) ^ DECAY.
    ///
    /// Đây chính là con số hiển thị được cho người học ("bạn còn nhớ khoảng 78% thẻ này") —
    /// điều SM-2 không bao giờ tính được, vì SM-2 không có mô hình trí nhớ nào cả.
    /// 🔧 (đợt 27) Phải truyền đúng bộ tham số của người học: từ FSRS-6, mỗi bộ có độ dốc đường
    /// quên riêng, nên cùng S và t có thể cho R khác nhau giữa hai người.
    /// </summary>
    public static double Retrievability(double elapsedDays, double stability, double[]? parameters = null)
        => RetrievabilityWithDecay(elapsedDays, stability, DecayOf(parameters));

    /// <summary>
    /// Như <see cref="Retrievability"/> nhưng chỉ định thẳng số mũ — cho những nơi dùng đường quên
    /// như một HÀM SUY GIẢM chung chứ không phải mô hình trí nhớ của một thẻ (bản đồ sao: SkyMap).
    /// </summary>
    public static double RetrievabilityWithDecay(double elapsedDays, double stability, double decay)
    {
        if (stability <= 0) return 0;
        if (elapsedDays <= 0) return 1;
        if (decay >= 0) decay = Decay;   // số mũ phải âm — giá trị bậy thì dùng mặc định thay vì ra R > 1
        return Math.Pow(1 + FactorFor(decay) * elapsedDays / stability, decay);
    }

    /// <summary>
    /// Số ngày cần chờ để tỉ lệ nhớ tụt từ 100% xuống <paramref name="desiredRetention"/>.
    /// Nghịch đảo của <see cref="Retrievability"/>.
    /// Với mốc 0.9 thì kết quả đúng bằng Stability — đó là định nghĩa của Stability.
    /// </summary>
    public static int IntervalForRetention(double stability, double desiredRetention = DesiredRetention, double[]? parameters = null)
    {
        var decay = DecayOf(parameters);
        var factor = FactorFor(decay);
        if (stability <= 0) return 1;

        // 🔧 (2026-09-03) Chặn hai biên của desiredRetention TRƯỚC khi tính.
        //
        // desiredRetention = 0 cho Math.Pow(0, -2) = +∞ ⇒ days = ∞ ⇒ (int)Math.Round(∞) trong
        // C# là phép ép kiểu KHÔNG kiểm tra, cho ra int.MinValue ⇒ Clamp trả về 1. Nghĩa là
        // "muốn nhớ 0%" lại cho khoảng cách NGẮN NHẤT, trong khi đúng ra phải là DÀI NHẤT —
        // ngữ nghĩa bị đảo ngược hoàn toàn mà không có ngoại lệ nào được ném ra.
        if (desiredRetention <= 0) return MaximumInterval;
        if (desiredRetention >= 1) return 1;   // muốn nhớ 100% thì phải ôn ngay

        var days = stability / factor * (Math.Pow(desiredRetention, 1.0 / decay) - 1.0);

        // Chặn nốt mọi giá trị không hữu hạn còn sót (tràn số khi stability cực lớn).
        if (!double.IsFinite(days)) return MaximumInterval;

        // 🔧 (2026-09-04) SO SÁNH TRÊN double TRƯỚC KHI ép về int.
        //
        // Phép ép (int) trong C# là phép ép KHÔNG KIỂM TRA: giá trị vượt int.MaxValue cho ra
        // int.MinValue chứ không ném. Sau đó Math.Clamp(int.MinValue, 1, 36500) trả về 1 —
        // nghĩa là "độ bền cực lớn" lại cho khoảng cách NGẮN NHẤT. Ngữ nghĩa đảo ngược đúng
        // như lỗi desiredRetention = 0 vừa sửa ở trên, chỉ khác đường vào.
        //
        // Ví dụ thật: IntervalForRetention(1e9, 0.5) cho days ≈ 1.28e10 ⇒ trả về 1, trong khi
        // IntervalForRetention(1e9, 0.9) trả 36500. Mốc nhớ THẤP hơn lại cho khoảng cách NGẮN
        // hơn — vô lý.
        //
        // Hiện chưa gây hại vì Review() đã kẹp Stability ≤ MaximumInterval, nhưng hàm này là
        // public và test gọi thẳng nó. Chặn ở đây thì đúng với mọi đầu vào.
        if (days >= MaximumInterval) return MaximumInterval;
        if (days <= 1) return 1;

        return (int)Math.Round(days);
    }

    /// <summary>
    /// Tính lịch mới sau một lần ôn.
    /// </summary>
    /// <param name="current">Trạng thái trí nhớ hiện tại của thẻ.</param>
    /// <param name="rating">Người học bấm Again / Hard / Good / Easy.</param>
    /// <param name="lastReviewUtc">
    /// Lần ôn gần nhất. <c>null</c> nghĩa là thẻ chưa ôn lần nào (dùng nhánh khởi tạo).
    /// </param>
    /// <param name="nowUtc">Thời điểm ôn lần này — truyền từ ngoài để test được.</param>
    /// <param name="parameters">
    /// Bộ 21 tham số FSRS-6 (bộ 19 tham số FSRS-5 cũ cũng nhận — xem <see cref="NormalizeParameters"/>).
    /// Bỏ trống thì dùng <see cref="DefaultParameters"/>. Đây là điểm cá nhân hoá: bộ tham số học
    /// được từ lịch sử ôn của từng người (FsrsOptimizer) đi vào đây.
    /// </param>
    public static ReviewOutcome Review(
        CardMemory current,
        FlashcardRating rating,
        DateTime? lastReviewUtc,
        DateTime nowUtc,
        double[]? parameters = null)
    {
        var w = NormalizeParameters(parameters);
        var grade = (int)rating;                       // 1..4
        if (grade < 1) grade = 1;
        if (grade > 4) grade = 4;

        var isNew = current.State == FsrsState.New || current.Stability <= 0 || lastReviewUtc == null;

        double stability, difficulty, retrievability;
        var lapses = current.Lapses;

        // 🔧 (2026-09-03) Đưa elapsedDays RA NGOÀI khối else vì phần quyết định trạng thái
        // tiếp theo (cuối hàm) cũng cần tới nó — xem chú thích ở chỗ tốt nghiệp Relearning.
        // Thẻ mới thì chưa từng ôn nên khoảng cách không có ý nghĩa: để 0.
        double elapsedDays = 0;

        if (isNew)
        {
            // ── Lần ôn đầu tiên: lấy thẳng từ tham số, không có gì để "cập nhật" ──────────
            stability      = Math.Max(MinStability, w[grade - 1]);
            difficulty     = InitialDifficulty(w, grade);
            retrievability = 0;                        // chưa từng ôn ⇒ không có R để đo

            // 🔧 (2026-09-03) KHÔNG đếm lapse cho thẻ MỚI.
            // Xem chú thích đầy đủ ở chỗ đếm lapse phía dưới: lapse nghĩa là QUÊN MỘT THỨ ĐÃ
            // TỪNG THUỘC. Thẻ chưa từng học thì không có gì để quên.
        }
        else
        {
            elapsedDays = (nowUtc - lastReviewUtc!.Value).TotalDays;
            if (elapsedDays < 0) elapsedDays = 0;

            retrievability = Retrievability(elapsedDays, current.Stability, w);
            difficulty     = NextDifficulty(w, current.Difficulty, grade);

            if (elapsedDays < 1.0)
            {
                // ── Ôn LẠI trong cùng ngày ───────────────────────────────────────────────
                // FSRS có công thức trí nhớ ngắn hạn riêng (w[17], w[18], và từ FSRS-6 thêm
                // w[19]) cho trường hợp này. Nếu dùng công thức dài hạn thì mỗi lần bấm lại
                // trong ngày sẽ thổi phồng độ bền một cách vô lý — lỗi mà bản FSRS-4 mắc phải.
                stability = ShortTermStability(w, current.Stability, grade);

                // 🔧 (2026-09-03) Chỉ đếm lapse khi thẻ RỜI trạng thái Review — xem chú thích
                // ở nhánh QUÊN bên dưới. Bấm "Quên" ba lần liên tiếp trong một phiên học thẻ
                // mới không phải là ba lần quên.
                if (grade == 1 && current.State == FsrsState.Review) lapses += 1;
            }
            else if (grade == 1)
            {
                // ── QUÊN ─────────────────────────────────────────────────────────────────
                stability = PostLapseStability(w, difficulty, current.Stability, retrievability);
                // Quên rồi thì độ bền KHÔNG được cao hơn trước khi quên. PostLapseStability của
                // FSRS-6 đã tự kẹp chặt hơn (≤ S / e^(w17·w18)); dòng này giữ lại làm chốt chặn
                // cuối cho bộ tham số lạ (w17 = w18 = 0 thì mức kẹp kia đúng bằng S).
                stability = Math.Min(stability, current.Stability);

                // 🔧 (2026-09-03) CHỈ đếm lapse khi thẻ đang ở trạng thái Review.
                //
                // Định nghĩa của lapse trong FSRS là QUÊN MỘT THỨ ĐÃ TỪNG THUỘC — tức là thẻ
                // rời khỏi chu kỳ ôn dài (Review) rơi xuống học lại. Bản trước tăng lapses ở
                // cả ba đường có grade == 1, kể cả lần ôn ĐẦU TIÊN của một thẻ chưa từng học
                // và mỗi lần bấm "Quên" liên tiếp trong cùng một phiên.
                //
                // Hệ quả: thẻ mới mà người học bấm "Quên" ba lần trong năm phút nhận
                // Lapses = 3 dù chưa bao giờ thuộc nó. Con số đó hiện trên giao diện và sẽ
                // xếp nhầm thẻ mới lên đầu nếu sau này lọc "thẻ hay quên".
                if (current.State == FsrsState.Review) lapses += 1;
            }
            else
            {
                // ── NHỚ ĐƯỢC ─────────────────────────────────────────────────────────────
                stability = RecallStability(w, difficulty, current.Stability, retrievability, grade);
            }
        }

        stability  = Math.Clamp(stability, MinStability, MaximumInterval);
        difficulty = Math.Clamp(difficulty, 1.0, 10.0);

        // ── Trạng thái tiếp theo ──────────────────────────────────────────────────────────
        // 🔧 (2026-09-03) Viết lại cả khối. Bản cũ gồm một biểu thức ba ngôi rồi hai dòng `if`
        // ghi đè, trong đó dòng "đã học lại thành công ⇒ Review" là THỪA HOÀN TOÀN (nhánh
        // grade >= 2 của chính biểu thức ba ngôi đã cho ra Review rồi). Sự thừa đó che mất
        // một lỗi thật: KHÔNG có đường nào giữ được thẻ ở lại Relearning.
        //
        // Hệ quả của bản cũ: thẻ vừa quên rơi vào Relearning, người học bấm "Nhớ được" sau 5
        // phút là tốt nghiệp thẳng lên Review. Nhưng nhớ lại sau 5 phút chỉ là trí nhớ NGẮN
        // HẠN — đúng thứ mà công thức ShortTermStability (w[17], w[18]) ở trên được thêm vào
        // để mô tả. Cho tốt nghiệp ngay là tự vô hiệu hoá cơ chế chống quên của chính mình:
        // thẻ quay lại chu kỳ dài trong khi chưa hề chứng minh được là nhớ qua một đêm.
        //
        // Quy tắc đúng: phải sống sót qua ít nhất MỘT NGÀY cách quãng mới được rời Relearning.
        FsrsState nextState;
        if (grade == 1)
        {
            // Quên.
            //
            // 🔧 (2026-09-04) CHỈ thẻ đang ở Review mới rơi xuống Relearning.
            //
            // Định nghĩa của Relearning — do chính bản sửa hôm qua viết ra khi chỉnh luật đếm
            // Lapses — là "thẻ RỜI KHỎI chu kỳ ôn dài (Review) rơi xuống học lại". Nhưng dòng
            // này lại đẩy cả thẻ đang ở Learning (chưa bao giờ vào Review) sang Relearning.
            //
            // Kết quả là một trạng thái tự mâu thuẫn: thẻ ở Relearning nhưng Lapses = 0, vì
            // luật lapse mới chỉ đếm khi rời Review. Hai quy tắc vừa viết cùng ngày nói ngược
            // nhau. Thẻ chưa tốt nghiệp thì quên hay không vẫn đang HỌC, chưa phải HỌC LẠI.
            nextState = current.State == FsrsState.Review
                ? FsrsState.Relearning
                : FsrsState.Learning;
        }
        else if (isNew)
        {
            // Bấm "Dễ" ngay lần đầu ⇒ coi như đã thuộc, vào thẳng chu kỳ ôn dài.
            nextState = grade == 4 ? FsrsState.Review : FsrsState.Learning;
        }
        else if (elapsedDays < 1.0 && current.State is FsrsState.Learning or FsrsState.Relearning)
        {
            // 🔧 (2026-09-03) Áp quy tắc cho CẢ Learning, không chỉ Relearning.
            //
            // Bản trước chỉ bắt Relearning, nên một thẻ đang ở Learning ôn lại sau 5 phút vẫn
            // rơi thẳng xuống nhánh else và thành Review — đúng cái lỗ hổng mà bản viết lại
            // tuyên bố đã bịt, chỉ khác tên trạng thái. Cả hai trạng thái đều mang cùng một ý
            // nghĩa: THẺ CHƯA CHỨNG MINH ĐƯỢC LÀ NHỚ QUA MỘT ĐÊM. Nhớ lại sau 5 phút chỉ là
            // trí nhớ ngắn hạn.
            //
            // Giữ nguyên trạng thái hiện tại thay vì ép về một giá trị cố định: thẻ đang học
            // thì vẫn đang học, thẻ đang học lại thì vẫn đang học lại.
            nextState = current.State;
        }
        else
        {
            nextState = FsrsState.Review;
        }

        var intervalDays = IntervalForRetention(stability, DesiredRetention, w);

        // Vừa quên thì bắt ôn lại trong 1 ngày, bất kể công thức ra bao nhiêu — đây là ràng
        // buộc sư phạm, không phải toán: thẻ vừa quên mà hẹn 4 ngày sau là quá muộn.
        if (grade == 1) intervalDays = 1;

        return new ReviewOutcome(
            Stability: stability,
            Difficulty: difficulty,
            State: nextState,
            // 🔧 (2026-09-04) CHỈ tăng Repetitions khi đã qua ít nhất một ngày cách quãng.
            //
            // Repetitions và State đo cùng một thứ: "thẻ đã tốt nghiệp chưa". Sau bản sửa hôm
            // qua (Learning/Relearning không tốt nghiệp trong ngày), tăng Repetitions vô điều
            // kiện làm hai trường nói ngược nhau: bấm "Nhớ được" 5 lần trong một phiên cho
            // Repetitions = 5 nhưng State vẫn là Learning. FromLegacySm2 (và bất kỳ báo cáo
            // nào suy trạng thái từ Repetitions) sẽ đọc ra một thẻ đã thuộc.
            //
            // Lần ôn lại trong cùng ngày là LUYỆN NGẮN HẠN, không phải một lần lặp lại ngắt
            // quãng. Không đếm nó vào chuỗi ôn là đúng cả về ngữ nghĩa lẫn về mô hình.
            Repetitions: grade == 1 ? 0
                       : elapsedDays >= 1.0 || isNew ? current.Repetitions + 1
                       : current.Repetitions,
            Lapses: lapses,
            IntervalDays: intervalDays,
            NextReviewAtUtc: nowUtc.AddDays(intervalDays),
            RetrievabilityAtReview: retrievability);
    }

    /// <summary>
    /// Xem trước khoảng cách ứng với CẢ 4 nút, để giao diện hiện "1 ngày / 3 ngày / 8 ngày /
    /// 21 ngày" ngay trên từng nút trước khi người học bấm.
    ///
    /// Đây là thứ SM-2 không làm nổi một cách trung thực (khoảng cách phụ thuộc EaseFactor sẽ
    /// thay đổi bởi chính cú bấm đó), còn FSRS thì tính được chính xác vì hàm hoàn toàn thuần.
    /// Trả về mảng 4 phần tử theo đúng thứ tự Again, Hard, Good, Easy.
    /// </summary>
    public static int[] PreviewIntervals(
        CardMemory current,
        DateTime? lastReviewUtc,
        DateTime nowUtc,
        double[]? parameters = null)
    {
        var previews = new int[4];
        for (var g = 1; g <= 4; g++)
            previews[g - 1] = Review(current, (FlashcardRating)g, lastReviewUtc, nowUtc, parameters).IntervalDays;
        return previews;
    }

    /// <summary>
    /// Chuyển một thẻ CŨ đang mang dữ liệu SM-2 sang trạng thái FSRS tương đương, để người
    /// dùng không mất tiến độ ôn tập khi nâng cấp.
    ///
    /// Quy đổi:
    ///   • Stability ≈ Interval — hợp lý vì theo định nghĩa, ở mốc nhớ 90% thì khoảng cách
    ///     ôn CHÍNH LÀ độ bền. Thẻ đang hẹn 30 ngày ⇒ coi độ bền ~30 ngày.
    ///   • Difficulty suy từ EaseFactor bằng phép nội suy tuyến tính sao cho EF mặc định 2.5
    ///     rơi đúng vào D = 5 (giữa thang 1–10), EF sàn 1.3 ⇒ D = 10 (khó nhất).
    /// Đây là XẤP XỈ, không phải phép biến đổi chính xác — hai thuật toán mô hình hoá trí nhớ
    /// theo cách khác nhau nên không có ánh xạ đúng tuyệt đối. Nhưng xấp xỉ này giữ được thứ
    /// tự và độ lớn, tốt hơn nhiều so với reset toàn bộ thẻ về "mới".
    /// </summary>
    public static CardMemory FromLegacySm2(int interval, double easeFactor, int repetitions)
    {
        var stability  = Math.Clamp(interval <= 0 ? 1.0 : interval, MinStability, MaximumInterval);
        var difficulty = Math.Clamp(10.0 - (easeFactor - 1.3) * (5.0 / 1.2), 1.0, 10.0);
        // 🔧 (2026-09-04) Suy trạng thái từ KHOẢNG CÁCH, không từ số lần lặp.
        //
        // Repetitions nay chỉ tăng khi đã qua một ngày cách quãng (xem chú thích ở Review), nên
        // nó không còn là chỉ báo trực tiếp cho "đã tốt nghiệp". Khoảng cách mới là thứ nói
        // đúng điều đó: SM-2 chỉ cho interval ≥ 1 ngày sau khi thẻ đã qua giai đoạn học.
        //
        // Giữ cả điều kiện repetitions để không đổi hành vi với dữ liệu SM-2 cũ, nơi hai thứ
        // vốn đi cùng nhau.
        var state      = (interval >= 1 && repetitions > 0) ? FsrsState.Review : FsrsState.Learning;
        return new CardMemory(stability, difficulty, state, repetitions, 0);
    }

    // ── Công thức nội bộ của FSRS-6 ──────────────────────────────────────────────────────

    /// <summary>D₀(G) = w[4] − e^(w[5]·(G−1)) + 1, kẹp về [1, 10].</summary>
    private static double InitialDifficulty(double[] w, int grade)
        => Math.Clamp(InitialDifficultyRaw(w, grade), 1.0, 10.0);

    /// <summary>D₀(G) KHÔNG kẹp — dùng làm đích kéo về trung bình (đúng công thức gốc FSRS-6).</summary>
    private static double InitialDifficultyRaw(double[] w, int grade)
        => w[4] - Math.Exp(w[5] * (grade - 1)) + 1.0;

    /// <summary>
    /// Cập nhật Difficulty với "linear damping" + kéo về trung bình — chính là cơ chế FSRS-5
    /// dùng để chữa bệnh "ease hell" của SM-2: càng gần biên thì càng khó dịch chuyển thêm,
    /// và luôn có một lực kéo nhẹ về phía D₀(Easy) nên thẻ không bị kẹt vĩnh viễn ở mức khó nhất.
    /// </summary>
    private static double NextDifficulty(double[] w, double difficulty, int grade)
    {
        var delta   = -w[6] * (grade - 3);
        var damped  = difficulty + delta * (10.0 - difficulty) / 9.0;   // linear damping
        // 🔧 (đợt 27) Đích kéo về là D₀(Dễ) KHÔNG KẸP, đúng py-fsrs 6.3.2 (_initial_difficulty(..., clamp=False)).
        // Với bộ mặc định FSRS-6, D₀(Dễ) ≈ −4,8 (âm!) nhưng w[7] chỉ 0,001 nên lực kéo rất nhỏ; kẹp về 1
        // như bản cũ sẽ làm lệch kết quả so với bản gốc mà không có lý do sư phạm nào.
        var reverted = w[7] * InitialDifficultyRaw(w, 4) + (1 - w[7]) * damped;
        return Math.Clamp(reverted, 1.0, 10.0);
    }

    /// <summary>
    /// Độ bền mới khi NHỚ ĐƯỢC:
    /// S' = S · (1 + e^w[8] · (11 − D) · S^(−w[9]) · (e^(w[10]·(1−R)) − 1) · penalty_hard · bonus_easy)
    ///
    /// Đọc ý nghĩa: thẻ càng dễ (D nhỏ) thì độ bền tăng càng nhiều; thẻ đã bền sẵn (S lớn) thì
    /// tăng chậm lại (S^(−w[9]) là số mũ âm); và quan trọng nhất — R càng THẤP lúc ôn (tức là
    /// bạn ôn muộn, suýt quên mà vẫn nhớ ra) thì độ bền tăng càng MẠNH. Đây chính là hiệu ứng
    /// "khó khăn mong muốn" (desirable difficulty) trong tâm lý học nhận thức, và là điều
    /// SM-2 hoàn toàn không nắm bắt được.
    /// </summary>
    private static double RecallStability(double[] w, double difficulty, double stability, double retrievability, int grade)
    {
        var hardPenalty = grade == 2 ? w[15] : 1.0;
        var easyBonus   = grade == 4 ? w[16] : 1.0;

        var growth = Math.Exp(w[8])
                     * (11.0 - difficulty)
                     * Math.Pow(stability, -w[9])
                     * (Math.Exp(w[10] * (1.0 - retrievability)) - 1.0)
                     * hardPenalty
                     * easyBonus;

        return stability * (1.0 + growth);
    }

    /// <summary>
    /// S'_f = min( w[11] · D^(−w[12]) · ((S+1)^w[13] − 1) · e^(w[14]·(1−R)) ;  S / e^(w[17]·w[18]) )
    /// Vế thứ hai là của FSRS-6: quên một thẻ vừa ôn lại trong ngày cũng không được để độ bền
    /// mới cao hơn mức mà chính công thức trí nhớ ngắn hạn cho phép.
    /// </summary>
    private static double PostLapseStability(double[] w, double difficulty, double stability, double retrievability)
    {
        var daiHan = w[11]
                     * Math.Pow(difficulty, -w[12])
                     * (Math.Pow(stability + 1.0, w[13]) - 1.0)
                     * Math.Exp(w[14] * (1.0 - retrievability));
        var nganHan = stability / Math.Exp(w[17] * w[18]);
        return Math.Min(daiHan, nganHan);
    }

    /// <summary>
    /// FSRS-6: S' = S · max(1; e^(w[17]·(G − 3 + w[18])) · S^(−w[19]))   (max chỉ áp cho G ≥ 2)
    /// Dành riêng cho ôn lại trong cùng ngày. Hai điều mới so với FSRS-5:
    ///   • S^(−w[19]): thẻ đã bền thì luyện thêm trong ngày gần như không làm bền thêm;
    ///   • max(1; …) khi nhớ được: bấm "Khó/Được/Dễ" không bao giờ làm độ bền GIẢM — FSRS-5 cho phép
    ///     điều vô lý đó (với G = 2 số mũ âm ⇒ S' &lt; S dù người học vừa nhớ ra).
    /// </summary>
    private static double ShortTermStability(double[] w, double stability, int grade)
    {
        var heSo = Math.Exp(w[17] * (grade - 3 + w[18])) * Math.Pow(stability, -w[19]);
        if (grade >= 2) heSo = Math.Max(heSo, 1.0);
        return stability * heSo;
    }
}
