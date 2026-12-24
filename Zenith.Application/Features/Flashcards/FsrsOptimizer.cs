using Zenith.Domain.Enums;

namespace Zenith.Application.Features.Flashcards;

/// <summary>
/// 🆕 (2026-09-02, đợt 4) HUẤN LUYỆN 19 THAM SỐ FSRS RIÊNG CHO TỪNG NGƯỜI HỌC.
/// 🔧 (2026-10-22, đợt 27) Nay là 21 tham số FSRS-6. Hai tham số mới đều HỌC ĐƯỢC ở đây, và
///    w[20] (độ dốc đường quên) là tham số đáng học nhất: nó trả lời trực tiếp câu "người này quên
///    nhanh hay chậm so với cộng đồng". Mọi chỗ dưới đây nói "19" xin đọc là "21" — giữ nguyên lời
///    giải thích vì lập luận không đổi.
///
/// ━━ VẤN ĐỀ ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
/// <see cref="FsrsScheduler.DefaultParameters"/> là bộ số huấn luyện trên log ôn tập của
/// CỘNG ĐỒNG — tức trung bình của hàng triệu người. Nhưng trí nhớ mỗi người một khác: có
/// người quên nhanh gấp đôi trung bình, có người bấm "Khó" cho mọi thẻ vì tính cẩn thận.
/// Dùng chung một bộ số cho tất cả nghĩa là lịch ôn của gần như mọi người đều lệch — người
/// thì bị hỏi lại quá sớm (phí thời gian), người thì quá muộn (quên mất rồi mới hỏi).
///
/// Lớp này đọc chính lịch sử ôn tập của một người và đi tìm bộ 19 tham số mô tả trí nhớ của
/// riêng họ tốt nhất.
///
/// ━━ ĐO BẰNG GÌ: LOG-LOSS, KHÔNG PHẢI "ĐỘ CHÍNH XÁC" ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
/// Ở mỗi lần ôn, mô hình dự đoán một XÁC SUẤT còn nhớ R (ví dụ 0,85), còn thực tế chỉ có hai
/// khả năng: nhớ (bấm Hard/Good/Easy) hoặc quên (bấm Again). Log-loss chấm điểm chất lượng
/// của xác suất đó:  −[y·ln(p) + (1−y)·ln(1−p)].
///
/// Vì sao không dùng "độ chính xác": một mô hình luôn đoán "chắc chắn nhớ" sẽ đạt độ chính
/// xác ~90% (vì người học thật sự nhớ được phần lớn số thẻ) trong khi hoàn toàn vô dụng —
/// nó không phân biệt được thẻ nào sắp quên. Log-loss phạt rất nặng những dự đoán vừa TỰ TIN
/// vừa SAI, nên nó đo đúng thứ ta cần: xác suất có hiệu chỉnh tốt hay không.
///
/// ━━ TÌM CỰC TIỂU BẰNG GÌ: HẠ THEO TOẠ ĐỘ + LÁT CẮT VÀNG ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
/// Bản FSRS chính chủ dùng gradient descent với PyTorch (có đạo hàm tự động). Ở đây không có
/// PyTorch, và ba lựa chọn còn lại đều có vấn đề:
///   • Gradient số học: mỗi bước tốn thêm 19 lần tính hàm mục tiêu chỉ để ước lượng đạo hàm,
///     và bước nhảy rất nhạy với cách chọn learning rate — dễ phân kỳ mà không ai biết.
///   • Nelder-Mead trong 19 chiều từ một điểm xuất phát: nổi tiếng mong manh, hay kẹt ở một
///     góc của đơn hình và trả về kết quả tệ hơn điểm bắt đầu.
///   • Thuật toán di truyền: cần rất nhiều lần tính, khó tái lập, và không giải thích được.
///
/// Hạ theo toạ độ (coordinate descent) tối ưu LẦN LƯỢT từng tham số, mỗi lần dùng lát cắt
/// vàng trên đoạn bị chặn của tham số đó. Ba điểm mạnh, đúng thứ dự án này cần:
///   ① Mỗi bước KHÔNG BAO GIỜ làm hàm mục tiêu xấu đi — không có nguy cơ phân kỳ.
///   ② Hoàn toàn tất định: cùng dữ liệu vào ⇒ cùng bộ tham số ra, nên test được bằng xUnit.
///   ③ Giải thích được bằng một câu trước hội đồng: "giữ nguyên 18 tham số, dò tham số còn
///      lại trên khoảng cho phép của nó, lặp lại vài vòng".
///
/// ━━ CHỐNG HỌC VẸT (overfitting) ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
/// Với 19 tham số và vài trăm lần ôn, việc "học thuộc" dữ liệu quá khứ là rủi ro có thật.
/// Bốn lớp phòng vệ:
///   • Chia theo THỜI GIAN, không chia ngẫu nhiên: 80% đầu để huấn luyện, 20% cuối để kiểm
///     chứng. Chia ngẫu nhiên sẽ rò rỉ tương lai vào quá khứ (biết trước lần ôn sau của cùng
///     một thẻ), và con số đẹp thu được là con số giả.
///   • CHỈ CHẤP NHẬN bộ tham số mới khi nó tốt hơn bộ mặc định TRÊN PHẦN KIỂM CHỨNG. Tốt hơn
///     trên phần huấn luyện là chuyện đương nhiên, không chứng minh được gì.
///   • Đòi tối thiểu <see cref="MinPredictionsToTrain"/> lần dự đoán mới cho phép huấn luyện.
///   • 🆕 (2026-12-24, đợt 60) Kéo tham số về giá trị thường gặp ở 3.852 người dùng Anki khác (<see cref="FsrsPrior"/>): lịch
///     sử ngắn thì bộ học được gần người thường, lịch sử dài thì thật sự là của riêng người đó. Đo trên 11 người thật không
///     dùng để chọn cấu hình: log-loss ở các lần ôn TƯƠNG LAI giảm 0,0089 (bản trước 0,0014), và số lần nhận nhầm một bộ
///     làm dự đoán xấu đi giảm từ 21% còn 6%.
/// </summary>
public static class FsrsOptimizer
{
    /// <summary>
    /// Số lần dự đoán tối thiểu để dám huấn luyện. Lưu ý đây là số lần ÔN LẠI có ý nghĩa
    /// (cách lần trước ≥ 1 ngày), không phải tổng số lần bấm nút — thẻ mới và các lần ôn lại
    /// trong ngày không tạo ra dự đoán nào để chấm điểm.
    /// </summary>
    public const int MinPredictionsToTrain = 120;

    /// <summary>Tỉ lệ phần cuối (theo thời gian) giữ lại để kiểm chứng.</summary>
    public const double ValidationFraction = 0.2;

    /// <summary>Số vòng quét qua toàn bộ 19 tham số.</summary>
    public const int MaxSweeps = 6;

    /// <summary>
    /// 🆕 (đợt 60) Số vòng quét khi học LẠI trên toàn bộ lịch sử, sau khi bộ học từ 80% đầu đã qua kiểm định. Xuất phát từ
    /// chính bộ vừa được nhận nên chỉ cần vài vòng để chỉnh theo 20% lần ôn mới nhất.
    /// </summary>
    public const int RefitSweeps = 3;

    /// <summary>Số lần chia đoạn của lát cắt vàng cho mỗi tham số.</summary>
    public const int GoldenSectionIterations = 24;

    /// <summary>
    /// Mức cải thiện log-loss tối thiểu (trên phần kiểm chứng) để chấp nhận bộ tham số mới.
    /// Đặt ngưỡng thay vì "tốt hơn một chút cũng lấy": chênh lệch 0,0001 nằm trong nhiễu, mà
    /// đổi tham số thì lịch ôn của người học thay đổi thật — không đáng đánh đổi.
    /// </summary>
    public const double MinValidationGain = 0.005;

    /// <summary>
    /// 🆕 (2026-12-11, đợt 53) Ngưỡng z một phía (≈ độ tin cậy 95%) cho phần cải thiện trên dữ liệu kiểm chứng.
    ///
    /// Vì sao cần: phòng thử nghiệm FSRS (<see cref="FsrsLab"/>) chạy người học mô phỏng ĐÚNG BẰNG trung bình cộng đồng
    /// với 720 lần ôn và 5 hạt giống — 2/5 lần bộ huấn luyện vẫn NHẬN một bộ tham số "riêng", có lần đẩy khoảng ôn đầu
    /// từ 2 lên 18 ngày. Chỉ đòi log-loss giảm ≥ 0,005 là quá lỏng: với vài trăm dự đoán, mức chênh đó xảy ra do may rủi.
    /// Nay đòi thêm: phần cải thiện phải lớn hơn 1,645 lần sai số chuẩn của chính nó (kiểm định một phía), sai số tính
    /// theo TỪNG THẺ (cluster) vì các lần ôn của cùng một thẻ phụ thuộc nhau — tính theo từng lần ôn sẽ đánh giá quá cao
    /// độ chắc chắn.
    /// </summary>
    public const double SignificanceZ = 1.645;

    /// <summary>Chặn xác suất để ln() không bao giờ nhận 0.</summary>
    private const double Epsilon = 1e-6;

    /// <summary>
    /// Một lần ôn trong lịch sử. Đây là TOÀN BỘ dữ liệu cần để huấn luyện — không cần lưu
    /// thêm cột nào: độ bền và độ khó tại từng thời điểm được TÁI DỰNG bằng cách chạy lại
    /// FsrsScheduler trên chuỗi này với bộ tham số đang thử.
    /// </summary>
    public readonly record struct ReviewLog(Guid CardId, DateTime ReviewedAtUtc, int Rating);

    /// <summary>Kết quả chấm điểm một bộ tham số trên hai phần dữ liệu.</summary>
    public readonly record struct EvaluationResult(
        double TrainLoss, int TrainCount,
        double ValidationLoss, int ValidationCount)
    {
        /// <summary>Không có dự đoán nào ⇒ mọi con số đều vô nghĩa, người gọi phải kiểm.</summary>
        public bool IsUsable => TrainCount > 0 && ValidationCount > 0;
    }

    /// <summary>Kết quả một lượt huấn luyện.</summary>
    public sealed record OptimizationResult(
        double[] Parameters,
        bool Accepted,
        string Reason,
        double BaselineValidationLoss,
        double TrainedValidationLoss,
        int TrainPredictions,
        int ValidationPredictions,
        int Sweeps)
    {
        /// <summary>Phần trăm cải thiện trên phần kiểm chứng — con số để đưa vào báo cáo.</summary>
        public double ImprovementPercent => BaselineValidationLoss > 0
            ? (BaselineValidationLoss - TrainedValidationLoss) / BaselineValidationLoss * 100.0
            : 0;

        /// <summary>🆕 (đợt 53) Sai số chuẩn của phần giảm log-loss trên kiểm chứng (theo thẻ). NaN khi không tính được.</summary>
        public double GainStandardError { get; init; } = double.NaN;

        /// <summary>
        /// 🆕 (đợt 53) Bộ tham số bộ tối ưu tìm ra, KỂ CẢ khi bị từ chối (Parameters lúc đó là bộ mặc định). Chỉ để minh bạch
        /// — phòng thử nghiệm FSRS cho xem "bộ bị từ chối trông thế nào"; không nơi nào được đem bộ này đi xếp lịch.
        /// Null khi chưa tới bước huấn luyện (thiếu dữ liệu).
        /// </summary>
        public double[]? CandidateParameters { get; init; }

        /// <summary>
        /// 🆕 (đợt 60) Log-loss trên phần kiểm chứng của bộ riêng ĐANG DÙNG (startFrom). NaN khi người học chưa có bộ riêng hoặc
        /// chưa đủ dữ liệu để chấm.
        /// </summary>
        public double StartingValidationLoss { get; init; } = double.NaN;

        /// <summary>
        /// 🆕 (đợt 60) Bộ riêng đang dùng kém lịch chung MỘT CÁCH RÕ RỆT trên phần kiểm chứng: cùng hai điều kiện như khi nhận bộ mới
        /// (chênh ≥ MinValidationGain và > SignificanceZ × sai số chuẩn), chỉ đảo chiều.
        /// Không gỡ chỉ vì "kém hơn một chút": phát lại 79 đoạn lịch sử của 12 người thật thì gỡ theo số đo thô làm dự đoán tương lai
        /// xấu đi ở 9 trong 13 đoạn có khác biệt — phần kiểm chứng ngắn nên con số đó chủ yếu là nhiễu.
        /// </summary>
        public bool StartingWorseThanDefault { get; init; }
    }

    /// <summary>
    /// Khoảng cho phép của từng tham số — lấy theo bảng chặn công bố của FSRS-5.
    ///
    /// Bắt buộc phải có: nhiều tham số nằm trong hàm mũ hoặc hàm luỹ thừa, thả tự do thì bộ
    /// tối ưu sẽ vui vẻ đẩy chúng ra vô cực để ép log-loss xuống, và kết quả là một mô hình
    /// khớp hoàn hảo quá khứ nhưng hẹn lịch ôn 40 000 ngày.
    /// </summary>
    private static readonly (double Lo, double Hi)[] Bounds =
    {
        (0.001, 100), (0.001, 100), (0.001, 100), (0.001, 100),   // w0–3  độ bền ban đầu
        (1.0,    10), (0.001,   4),                                // w4–5  độ khó ban đầu
        (0.001,   4),                                              // w6    mức đổi độ khó
        (0.001, 0.75),                                             // w7    lực kéo về trung bình
        (0.0,   4.5), (0.0,    0.8), (0.001, 3.5),                 // w8–10 tăng độ bền khi nhớ
        (0.001,   5), (0.001, 0.25), (0.001, 0.9), (0.0, 4.0),     // w11–14 độ bền sau khi quên
        (0.0,   1.0), (1.0,    6.0),                               // w15–16 phạt "Khó" / thưởng "Dễ"
        (0.0,   2.0), (0.0,    2.0),                               // w17–18 trí nhớ ngắn hạn
        // 🆕 (đợt 27) FSRS-6 — bảng chặn lấy đúng py-fsrs 6.3.2 (UPPER/LOWER_BOUNDS_PARAMETERS).
        (0.0,   0.8),                                              // w19  ôn trong ngày ít tác dụng với thẻ bền
        (0.1,   0.8)                                               // w20  độ dốc đường quên (số mũ = −w20).
                                                                   //      Chặn dưới 0,1: dốc hơn mức đó thì R gần
                                                                   //      như không giảm — mô hình vô nghĩa.
    };

    /// <summary>Số tham số của mô hình (21) — để nơi khác không phải viết con số rải rác.</summary>
    public static int ParameterCount => Bounds.Length;

    // ── Chấm điểm một bộ tham số ─────────────────────────────────────────────────────────

    /// <summary>
    /// Chạy lại toàn bộ lịch sử ôn tập với bộ tham số <paramref name="w"/> và đo log-loss.
    ///
    /// <paramref name="logsAsc"/> phải sắp TĂNG dần theo thời gian. Các lần ôn được nhóm theo
    /// thẻ và phát lại tuần tự: ở mỗi lần ôn, mô hình dự đoán xác suất còn nhớ TRƯỚC khi biết
    /// người học bấm gì, rồi mới cập nhật trạng thái bằng chính nút họ đã bấm.
    ///
    /// <paramref name="splitAtUtc"/> chia dự đoán thành phần huấn luyện (trước mốc) và phần
    /// kiểm chứng (từ mốc trở đi). Lưu ý chuỗi vẫn được phát lại LIÊN TỤC xuyên qua mốc chia —
    /// cắt đứt chuỗi ở đó sẽ khiến mọi thẻ đột nhiên thành "thẻ mới" ở đầu phần kiểm chứng.
    /// </summary>
    public static EvaluationResult Evaluate(
        IReadOnlyList<ReviewLog> logsAsc, double[] w, DateTime splitAtUtc)
        => EvaluateCore(GroupByCard(logsAsc), w, splitAtUtc, null);

    /// <summary>
    /// 🆕 (đợt 53) Tổng log-loss KIỂM CHỨNG theo từng thẻ — để tính sai số chuẩn của phần cải thiện. Dùng CHUNG vòng lặp
    /// với <see cref="Evaluate"/> (cùng một hàm lõi) để hai nơi không thể lệch nhau về lần ôn nào được chấm điểm.
    /// </summary>
    public static Dictionary<Guid, (double Sum, int Count)> ValidationLossByCard(
        IReadOnlyList<ReviewLog> logsAsc, double[] w, DateTime splitAtUtc)
    {
        var theoThe = new Dictionary<Guid, (double Sum, int Count)>();
        EvaluateCore(GroupByCard(logsAsc), w, splitAtUtc, theoThe);
        return theoThe;
    }

    /// <summary>
    /// 🔧 (đợt 60) Gom lịch sử theo thẻ MỘT lần cho cả lượt huấn luyện. Trước đây việc gom nằm trong hàm chấm điểm, tức làm lại
    /// vài nghìn lần cho cùng một lịch sử.
    /// KHÔNG sắp lại bên trong nhóm: GroupBy của LINQ giữ nguyên thứ tự gặp phải, mà đầu vào đã được yêu cầu sắp tăng dần theo
    /// thời gian (Optimize tự sắp trước khi gọi).
    /// </summary>
    private static ReviewLog[][] GroupByCard(IReadOnlyList<ReviewLog> logsAsc)
        => logsAsc.GroupBy(l => l.CardId).Select(g => g.ToArray()).ToArray();

    private static EvaluationResult EvaluateCore(
        ReviewLog[][] cards, double[] w, DateTime splitAtUtc,
        Dictionary<Guid, (double Sum, int Count)>? validationByCard)
    {
        double trainLoss = 0, validationLoss = 0;
        int trainCount = 0, validationCount = 0;

        foreach (var byCard in cards)
        {
            var memory = new FsrsScheduler.CardMemory(0, 0, FsrsState.New, 0, 0);
            DateTime? lastReview = null;

            foreach (var log in byCard)
            {
                var rating = Math.Clamp(log.Rating, 1, 4);

                // Chỉ chấm điểm những lần ôn THỰC SỰ kiểm tra trí nhớ dài hạn:
                //   • đã từng ôn trước đó (thẻ mới thì không có gì để dự đoán), và
                //   • cách lần trước ít nhất 1 ngày (ôn lại trong ngày đi theo nhánh trí nhớ
                //     ngắn hạn, xác suất luôn xấp xỉ 1 nên chấm điểm chỗ đó là tự thưởng).
                if (lastReview.HasValue && memory.Stability > 0)
                {
                    var elapsedDays = (log.ReviewedAtUtc - lastReview.Value).TotalDays;
                    if (elapsedDays >= 1.0)
                    {
                        var p = Math.Clamp(
                            // 🔧 (đợt 27) Truyền w: FSRS-6 cho mỗi bộ tham số một đường quên riêng (w[20]),
                            // nên dự đoán phải dùng đúng đường của bộ đang thử — không thì bộ tối ưu không
                            // bao giờ "thấy" tác dụng của w[20] và để nó đứng yên.
                            FsrsScheduler.Retrievability(elapsedDays, memory.Stability, w),
                            Epsilon, 1.0 - Epsilon);

                        // y = 1 nếu người học NHỚ được (bấm Hard/Good/Easy), 0 nếu bấm Again.
                        var y = rating > 1 ? 1.0 : 0.0;
                        var loss = -(y * Math.Log(p) + (1 - y) * Math.Log(1 - p));

                        if (log.ReviewedAtUtc < splitAtUtc) { trainLoss += loss; trainCount++; }
                        else
                        {
                            validationLoss += loss; validationCount++;
                            if (validationByCard != null)
                            {
                                var cu = validationByCard.TryGetValue(log.CardId, out var c) ? c : (0.0, 0);
                                validationByCard[log.CardId] = (cu.Item1 + loss, cu.Item2 + 1);
                            }
                        }
                    }
                }

                var outcome = FsrsScheduler.Review(memory, (FlashcardRating)rating, lastReview, log.ReviewedAtUtc, w);
                memory = new FsrsScheduler.CardMemory(
                    outcome.Stability, outcome.Difficulty, outcome.State, outcome.Repetitions, outcome.Lapses);
                lastReview = log.ReviewedAtUtc;
            }
        }

        return new EvaluationResult(
            trainCount > 0 ? trainLoss / trainCount : double.NaN, trainCount,
            validationCount > 0 ? validationLoss / validationCount : double.NaN, validationCount);
    }

    /// <summary>Log-loss trên TOÀN BỘ lịch sử (không chia) — tiện cho test và cho so sánh nhanh.</summary>
    public static double LogLoss(IReadOnlyList<ReviewLog> logsAsc, double[] w)
        => Evaluate(logsAsc, w, DateTime.MaxValue).TrainLoss;

    // ── Huấn luyện ───────────────────────────────────────────────────────────────────────

    /// <summary>
    /// Tìm bộ tham số mô tả trí nhớ của người học này tốt nhất.
    ///
    /// Luôn trả về kết quả, KHÔNG bao giờ ném lỗi: dữ liệu chưa đủ hay huấn luyện không cải
    /// thiện được thì trả về bộ mặc định kèm <c>Accepted = false</c> và lý do bằng tiếng Việt.
    /// Đây là công việc chạy nền hằng tuần — nó không được phép làm hỏng gì cả.
    /// </summary>
    public static OptimizationResult Optimize(IReadOnlyList<ReviewLog> logsAsc, double[]? startFrom = null)
    {
        // 🔧 (2026-09-03) SAO CHÉP chứ không trả thẳng tham chiếu.
        // FsrsScheduler.DefaultParameters là `public static readonly double[]` — `readonly`
        // chỉ khoá được BIẾN, không khoá được NỘI DUNG mảng. Trả thẳng tham chiếu ra ngoài
        // nghĩa là bất kỳ ai vô ý ghi vào result.Parameters[i] sẽ sửa bộ tham số mặc định
        // của TOÀN HỆ THỐNG, cho mọi người dùng, cho tới khi khởi động lại tiến trình — một
        // lỗi gần như không thể lần ra từ triệu chứng ("lịch ôn của cả lớp tự nhiên sai").
        var baseline = (double[])FsrsScheduler.DefaultParameters.Clone();

        if (logsAsc.Count == 0)
            return Reject(baseline, "Chưa có lần ôn nào để học.", 0, 0);

        var sorted = logsAsc.OrderBy(l => l.ReviewedAtUtc).ToList();
        var splitAt = SplitPoint(sorted);

        var baseEval = Evaluate(sorted, baseline, splitAt);

        if (!baseEval.IsUsable)
            return Reject(baseline,
                "Chưa đủ lần ôn lại cách nhau từ 1 ngày trở lên để chia dữ liệu học và kiểm chứng.",
                baseEval.TrainCount, baseEval.ValidationCount);

        if (baseEval.TrainCount < MinPredictionsToTrain)
            return Reject(baseline,
                $"Mới có {baseEval.TrainCount} lần ôn dùng được, cần tối thiểu {MinPredictionsToTrain}.",
                baseEval.TrainCount, baseEval.ValidationCount);

        // ── Hạ theo toạ độ ────────────────────────────────────────────────────────────────
        // 🔧 (đợt 27) Điểm xuất phát đi qua NormalizeParameters: bộ 19 tham số cũ của người học được
        // nâng thành 21 (nối [0; 0,5]) thay vì bị bỏ đi — huấn luyện lại tiếp tục từ chỗ cũ, không về số 0.
        // Clone vì NormalizeParameters có thể trả chính mảng truyền vào, mà vòng lặp dưới ghi đè w[i].
        var w = startFrom == null
            ? (double[])baseline.Clone()
            : (double[])FsrsScheduler.NormalizeParameters(startFrom).Clone();
        var cards = GroupByCard(sorted);
        // 🆕 (đợt 60) Chấm bộ đang dùng TRƯỚC khi vòng dưới sửa w tại chỗ — để nơi gọi biết có nên giữ nó khi lượt này bị từ chối.
        var lossDangDung = double.NaN;
        var dangDungKem = false;
        if (startFrom != null)
        {
            lossDangDung = EvaluateCore(cards, w, splitAt, null).ValidationLoss;
            var kem = lossDangDung - baseEval.ValidationLoss;
            dangDungKem = kem >= MinValidationGain && kem > SignificanceZ * GainStandardError(sorted, w, baseline, splitAt, kem);
        }
        var sweepsDone = Descend(cards, w, splitAt, MaxSweeps);

        // ── Phán quyết trên phần KIỂM CHỨNG ──────────────────────────────────────────────
        var trainedEval = Evaluate(sorted, w, splitAt);
        var gain = baseEval.ValidationLoss - trainedEval.ValidationLoss;
        var se = GainStandardError(sorted, baseline, w, splitAt, gain);

        if (double.IsNaN(trainedEval.ValidationLoss) || gain < MinValidationGain)
            return new OptimizationResult(
                baseline, false,
                $"Bộ tham số học được không tốt hơn bộ mặc định trên dữ liệu kiểm chứng " +
                $"(chênh {gain:F4}, cần tối thiểu {MinValidationGain:F4}) — không nhận bộ mới.",
                baseEval.ValidationLoss, trainedEval.ValidationLoss,
                baseEval.TrainCount, baseEval.ValidationCount, sweepsDone)
                { GainStandardError = se, CandidateParameters = (double[])w.Clone(), StartingValidationLoss = lossDangDung, StartingWorseThanDefault = dangDungKem };

        // 🆕 (đợt 53) Tốt hơn nhưng chưa CHẮC tốt hơn ⇒ vẫn giữ bộ mặc định. Nhận nhầm đắt hơn từ chối nhầm: từ chối
        // nhầm thì người học dùng lịch chung (vẫn ổn) và tuần sau có thêm dữ liệu để thử lại; nhận nhầm thì lịch ôn
        // riêng của họ có thể lệch hẳn (khoảng ôn dài gấp mấy lần ⇒ quên trước khi được hỏi lại).
        if (!(gain - SignificanceZ * se > 0))
            return new OptimizationResult(
                baseline, false,
                $"Bộ tham số học được tốt hơn {gain:F4} nhưng chưa đủ chắc chắn (sai số chuẩn {se:F4}, cần chênh > " +
                $"{SignificanceZ:F3} × sai số) — có thể chỉ do may rủi của dữ liệu; chưa nhận bộ mới, " +
                "đợi thêm lần ôn.",
                baseEval.ValidationLoss, trainedEval.ValidationLoss,
                baseEval.TrainCount, baseEval.ValidationCount, sweepsDone)
                { GainStandardError = se, CandidateParameters = (double[])w.Clone(), StartingValidationLoss = lossDangDung, StartingWorseThanDefault = dangDungKem };

        // 🆕 (đợt 60) Đã qua kiểm định ⇒ học LẠI trên toàn bộ lịch sử rồi mới đem dùng. 20% cuối vừa được giữ lại chỉ để chấm; nó
        // cũng là phần MỚI NHẤT, tức phần nói đúng nhất về trí nhớ hiện tại của người học, bỏ phí thì tiếc.
        var ungVien = (double[])w.Clone();
        Descend(cards, w, DateTime.MaxValue, RefitSweeps);

        return new OptimizationResult(
            w, true,
            $"Đã học bộ tham số riêng: log-loss trên dữ liệu kiểm chứng giảm từ " +
            $"{baseEval.ValidationLoss:F4} xuống {trainedEval.ValidationLoss:F4} " +
            $"(chênh {gain:F4}, sai số chuẩn {se:F4}).",
            baseEval.ValidationLoss, trainedEval.ValidationLoss,
            baseEval.TrainCount, baseEval.ValidationCount, sweepsDone)
            { GainStandardError = se, CandidateParameters = ungVien, StartingValidationLoss = lossDangDung, StartingWorseThanDefault = dangDungKem };
    }

    /// <summary>
    /// Hạ theo toạ độ: chỉnh <paramref name="w"/> TẠI CHỖ cho tới khi mục tiêu trên các lần ôn trước <paramref name="splitAt"/>
    /// không giảm thêm đáng kể, tối đa <paramref name="maxSweeps"/> vòng. Trả về số vòng đã chạy.
    ///
    /// 🆕 (đợt 60) Mục tiêu = log-loss trung bình + khoản phạt đi xa người thường (<see cref="FsrsPrior.Penalty"/>) chia cho số lần
    /// ôn dùng được. Bốn tham số độ bền ban đầu dò theo thang logarit: trên thang thường, 24 bước chia đoạn [0,001; 100] chỉ mịn
    /// tới 0,006 ngày và gần như không bao giờ thử các giá trị dưới 1 ngày.
    /// </summary>
    private static int Descend(ReviewLog[][] cards, double[] w, DateTime splitAt, int maxSweeps)
    {
        double MucTieu()
        {
            var e = EvaluateCore(cards, w, splitAt, null);
            var v = e.TrainLoss + FsrsPrior.Penalty(w) / e.TrainCount;
            return double.IsNaN(v) ? double.MaxValue : v;
        }

        var current = MucTieu();
        var sweepsDone = 0;
        for (var sweep = 0; sweep < maxSweeps; sweep++)
        {
            var before = current;
            for (var i = 0; i < ParameterCount; i++)
            {
                var savedValue = w[i];
                var best = GoldenSectionMinimize(x =>
                {
                    w[i] = FsrsPrior.FromScale(i, x);
                    return MucTieu();
                }, FsrsPrior.ToScale(i, Bounds[i].Lo), FsrsPrior.ToScale(i, Bounds[i].Hi));

                w[i] = FsrsPrior.FromScale(i, best);
                var after = MucTieu();

                // Chỉ giữ nếu THỰC SỰ tốt hơn. Lát cắt vàng giả định hàm một cực tiểu trên đoạn; hàm mục tiêu ở đây không đảm
                // bảo điều đó, nên phải kiểm lại chứ không tin tưởng mù quáng — nếu không, một bước dò tệ có thể làm hỏng cả vòng.
                if (after >= current) w[i] = savedValue;
                else current = after;
            }

            sweepsDone = sweep + 1;
            if (before - current < MinValidationGain / 10.0) break;   // không nhúc nhích nữa
        }
        return sweepsDone;
    }

    /// <summary>
    /// 🆕 (đợt 53) Sai số chuẩn của phần giảm log-loss trung bình trên kiểm chứng, tính theo THẺ (cluster-robust):
    /// mỗi thẻ góp D_c = Σ(loss mặc định − loss học được) và m_c dự đoán; với ước lượng tỉ số ḡ = ΣD_c / Σm_c,
    /// SE = √( k/(k−1) · Σ(D_c − ḡ·m_c)² ) / Σm_c, k = số thẻ. Dưới 2 thẻ thì không ước lượng được ⇒ +∞ (không nhận).
    /// </summary>
    private static double GainStandardError(
        IReadOnlyList<ReviewLog> sorted, double[] baseline, double[] trained, DateTime splitAt, double gain)
    {
        var goc = ValidationLossByCard(sorted, baseline, splitAt);
        var moi = ValidationLossByCard(sorted, trained, splitAt);
        var k = goc.Count;
        if (k < 2) return double.PositiveInfinity;
        double tongBinhPhuong = 0; var tongM = 0;
        foreach (var (the, (tongGoc, m)) in goc)
        {
            var d = tongGoc - (moi.TryGetValue(the, out var x) ? x.Sum : 0);
            tongBinhPhuong += Math.Pow(d - gain * m, 2);
            tongM += m;
        }
        return tongM == 0 ? double.PositiveInfinity : Math.Sqrt(k / (k - 1.0) * tongBinhPhuong) / tongM;
    }

    /// <summary>
    /// Mốc chia huấn luyện / kiểm chứng: thời điểm của lần ôn ở vị trí 80%.
    ///
    /// Chia theo THỜI GIAN chứ không lấy ngẫu nhiên 20% số dòng. Lấy ngẫu nhiên sẽ đặt lần ôn
    /// thứ 5 của một thẻ vào phần huấn luyện còn lần thứ 3 vào phần kiểm chứng — tức mô hình
    /// được "nhìn trước tương lai" của chính thẻ đó, và điểm kiểm chứng thu được là điểm giả.
    /// </summary>
    public static DateTime SplitPoint(IReadOnlyList<ReviewLog> logsAsc)
    {
        // ⚠️ PHẢI chặn ở count < 2. Math.Clamp NÉM ArgumentException khi min > max, và với
        // count = 1 thì Math.Clamp(0, 1, 0) rơi đúng vào trường hợp đó — cả lượt huấn luyện
        // sẽ nổ thay vì trả về "chưa đủ dữ liệu". Lỗi này do bản mô phỏng Python phát hiện
        // khi thử ca biên, chứ đọc mã bằng mắt thì không thấy: Math.Clamp trông vô hại.
        // Trả DateTime.MaxValue ⇒ mọi dự đoán rơi vào phần huấn luyện, phần kiểm chứng rỗng
        // ⇒ EvaluationResult.IsUsable = false ⇒ Optimize từ chối một cách sạch sẽ.
        if (logsAsc.Count < 2) return DateTime.MaxValue;

        var index = (int)Math.Floor(logsAsc.Count * (1.0 - ValidationFraction));
        index = Math.Clamp(index, 1, logsAsc.Count - 1);
        return logsAsc[index].ReviewedAtUtc;
    }

    /// <summary>
    /// Lát cắt vàng: thu hẹp đoạn [lo, hi] về quanh cực tiểu mà mỗi vòng chỉ tốn MỘT lần tính
    /// hàm mục tiêu (điểm thử của vòng trước được dùng lại). Với 24 vòng, đoạn còn lại chỉ
    /// bằng 0,618²⁴ ≈ 1/17000 đoạn ban đầu — thừa chính xác cho mục đích ở đây.
    ///
    /// Không cần đạo hàm, đó là lý do chọn nó: hàm mục tiêu là kết quả của việc phát lại cả
    /// nghìn lần ôn qua một chuỗi công thức có nhánh rẽ và phép kẹp, không có biểu thức đạo
    /// hàm nào viết tay được.
    /// </summary>
    public static double GoldenSectionMinimize(Func<double, double> f, double lo, double hi)
    {
        const double invPhi = 0.6180339887498949;   // 1/φ

        var a = lo;
        var b = hi;
        var c = b - (b - a) * invPhi;
        var d = a + (b - a) * invPhi;
        var fc = f(c);
        var fd = f(d);

        for (var i = 0; i < GoldenSectionIterations; i++)
        {
            if (fc < fd)
            {
                b = d; d = c; fd = fc;
                c = b - (b - a) * invPhi;
                fc = f(c);
            }
            else
            {
                a = c; c = d; fc = fd;
                d = a + (b - a) * invPhi;
                fd = f(d);
            }
        }

        return (a + b) / 2.0;
    }

    private static OptimizationResult Reject(double[] baseline, string reason, int train, int validation)
        => new(baseline, false, reason, double.NaN, double.NaN, train, validation, 0);
}
