namespace Zenith.Application.Features.Quizzes;

/// <summary>
/// 🆕 (2026-09-03, đợt 5) HIỆU CHUẨN ĐỘ KHÓ CÂU HỎI TỪ DỮ LIỆU TRẢ LỜI THẬT.
///
/// ━━ VẤN ĐỀ ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
/// Question.DifficultyLevel do MÔ HÌNH AI tự nhận định lúc sinh câu hỏi, và chưa bao giờ được
/// kiểm chứng. Nhưng AdaptiveQuizEngine tin tuyệt đối vào nó: đúng hai câu liên tiếp thì nâng
/// bậc, sai một câu thì hạ bậc. Nếu nhãn độ khó sai thì toàn bộ cơ chế thích ứng chạy trên nền
/// sai — và không có gì báo cho ai biết, vì hệ thống vẫn hoạt động "bình thường".
///
/// Mà AI gán sai là chuyện thường: nó phán đoán từ hình thức câu chữ, trong khi độ khó thật
/// phụ thuộc vào việc NGƯỜI HỌC CÓ LÀM ĐƯỢC KHÔNG. Một câu nhìn dài dòng có thể rất dễ; một
/// câu ngắn gọn có thể đánh trúng chỗ ai cũng nhầm.
///
/// ━━ VÌ SAO KHÔNG CHỈ LẤY TỈ LỆ TRẢ LỜI ĐÚNG ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
/// Cách đơn giản nhất là "tỉ lệ đúng thấp ⇒ câu khó". Nhưng nó LẪN LỘN hai thứ khác hẳn nhau:
/// độ khó của CÂU HỎI và trình độ của NHỮNG NGƯỜI đã làm câu đó. Một câu dễ mà toàn người mới
/// làm sẽ bị chấm là khó; một câu khó mà chỉ người giỏi đụng tới sẽ bị chấm là dễ. Với Zenith
/// điều này càng nghiêm trọng, vì quiz thích ứng CỐ Ý đưa câu khó cho người đang làm tốt —
/// nghĩa là dữ liệu bị lệch một cách có hệ thống, đúng theo hướng làm hỏng ước lượng.
///
/// ━━ GIẢI PHÁP: MÔ HÌNH RASCH (IRT 1 THAM SỐ) ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
/// Rasch tách riêng hai đại lượng trên cùng một thang đo (logit):
///
///     P(người j trả lời đúng câu i) = 1 / (1 + e^-(θ_j - b_i))
///
/// θ_j là NĂNG LỰC của người học, b_i là ĐỘ KHÓ của câu hỏi. Cùng một thang nên đọc được rất
/// tự nhiên: θ = b nghĩa là người đó có đúng 50% cơ hội làm được câu đó.
///
/// Ước lượng đầy đủ (JMLE) đòi hỏi lặp đồng thời cả θ lẫn b. Ở đây dùng bản HAI BƯỚC:
///   ① Ước lượng năng lực từng người từ tỉ lệ đúng TỔNG THỂ của họ trên mọi câu đã làm.
///   ② Coi θ đã biết, giải b cho từng câu bằng Newton-Raphson.
///
/// Vì sao chấp nhận bản rút gọn: sai số của nó chỉ đáng kể khi ma trận trả lời quá thưa, mà
/// hệ quả duy nhất ở đây là một câu bị xếp nhầm một bậc trong ba bậc — không phải một quyết
/// định y khoa. Đổi lại, nó chạy trong vài mili-giây, không cần thư viện ngoài, và quan trọng
/// nhất là ĐỌC ĐƯỢC: người bảo vệ đồ án giải thích được từng dòng.
///
/// ━━ CO NGÓT BAYES: VÌ SAO KHÔNG TIN 3 LƯỢT TRẢ LỜI ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
/// Một câu có 3 lượt trả lời, sai cả 3, cho ước lượng "cực kỳ khó". Nhưng 3 lượt thì hoàn toàn
/// có thể là ngẫu nhiên. Nhân ước lượng với n/(n+k) kéo nó về phía 0 (trung bình) khi mẫu nhỏ,
/// và gần như không đụng tới khi mẫu lớn. Đây là co ngót Bayes kinh điển, cùng tinh thần với
/// ngưỡng MinPredictionsToTrain của FsrsOptimizer: THÀ GIỮ NGUYÊN CÒN HƠN ĐỔI THEO NHIỄU.
///
/// ━━ LỚP THUẦN ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
/// Không I/O, không DateTime.UtcNow ngầm, không trạng thái. Toàn bộ dữ liệu vào qua tham số ⇒
/// test được bằng bảng số cố định, và kết quả tất định giữa hai lần chạy.
/// </summary>
public static class ItemCalibration
{
    /// <summary>
    /// Số lượt trả lời tối thiểu để một câu được hiệu chuẩn.
    ///
    /// Dưới ngưỡng này thì ước lượng nhiễu hơn là thông tin, và ghi đè một nhãn AI (dù không
    /// hoàn hảo) bằng nhiễu thuần tuý là làm hệ thống TỆ ĐI. 8 là điểm cân bằng: đủ để một
    /// câu thực sự khó lộ ra, mà vẫn đạt được sau vài buổi dùng thật.
    /// </summary>
    public const int MinSampleSize = 8;

    /// <summary>
    /// Cường độ co ngót k trong hệ số n/(n+k). k = 5 nghĩa là ở đúng ngưỡng 8 lượt, ước lượng
    /// mới chỉ được tin 8/13 ≈ 62%; tới 50 lượt là 91%.
    /// </summary>
    public const double ShrinkageStrength = 5.0;

    /// <summary>
    /// Chặn trên/dưới cho năng lực và độ khó, theo đơn vị logit.
    ///
    /// BẮT BUỘC phải có: người trả lời đúng 100% cho logit = +∞, và Newton-Raphson trên một
    /// câu mà mọi người đều làm đúng sẽ chạy về -∞ không bao giờ dừng. Kẹp ở ±4 tương ứng với
    /// xác suất khoảng 1.8% và 98.2% — đủ rộng để phân biệt mọi mức có ý nghĩa thực tế.
    /// </summary>
    public const double MaxAbility = 4.0;
    public const double MaxDifficulty = 4.0;

    /// <summary>Số vòng lặp Newton-Raphson. Hàm hợp lý của Rasch lõm chặt nên hội tụ trong
    /// khoảng 5-10 vòng; 30 là biên an toàn rộng rãi, vẫn chạy tức thì.</summary>
    public const int NewtonIterations = 30;

    /// <summary>Ngưỡng dừng: đạo hàm nhỏ hơn mức này thì coi như đã hội tụ.</summary>
    public const double Tolerance = 1e-7;

    /// <summary>
    /// Ranh giới quy đổi từ thang logit về ba bậc mà giao diện và AdaptiveQuizEngine dùng.
    ///
    /// b &lt; -0.7  ⇒ bậc 1 (dễ)   — khoảng 67% trở lên làm được
    /// -0.7..0.7   ⇒ bậc 2 (vừa)
    /// b &gt; 0.7   ⇒ bậc 3 (khó)  — dưới khoảng 33% làm được
    ///
    /// Chọn ±0.7 vì nó chia thang thành ba khoảng có ý nghĩa sư phạm rõ ràng, và vì nó gần
    /// đúng với cách người dạy thường phân loại "phần lớn làm được / một nửa / ít người làm
    /// được". Đây là quy ước, không phải hằng số toán học — ghi rõ ở đây để sau này ai muốn
    /// chỉnh thì biết mình đang chỉnh cái gì.
    /// </summary>
    public const double EasyBoundary = -0.7;
    public const double HardBoundary = 0.7;

    /// <summary>Một lượt trả lời: ai, câu nào, đúng hay sai.</summary>
    public readonly record struct ItemResponse(Guid QuestionId, Guid UserId, bool IsCorrect);

    /// <summary>Kết quả hiệu chuẩn cho một câu hỏi.</summary>
    /// <param name="Difficulty">Độ khó thang logit, đã co ngót và đã kẹp.</param>
    /// <param name="SampleSize">Số lượt trả lời đã dùng.</param>
    /// <param name="Level">Bậc 1-3 tương ứng, để ghi thẳng vào Question.DifficultyLevel.</param>
    /// <param name="AccuracyPercent">Tỉ lệ đúng thô — chỉ để hiển thị và đối chiếu, KHÔNG dùng
    /// để xếp bậc (xem chú thích đầu lớp về việc vì sao tỉ lệ thô gây hiểu nhầm).</param>
    public readonly record struct CalibratedItem(
        Guid QuestionId,
        double Difficulty,
        int SampleSize,
        int Level,
        double AccuracyPercent);

    /// <summary>Xác suất trả lời đúng theo mô hình Rasch.</summary>
    public static double Probability(double ability, double difficulty)
        => 1.0 / (1.0 + Math.Exp(-(ability - difficulty)));

    /// <summary>
    /// Quy đổi tỉ lệ sang thang logit, có kẹp hai đầu.
    ///
    /// Kẹp là BẮT BUỘC chứ không phải phòng xa: p = 0 hoặc p = 1 cho ra vô cực, và mọi phép
    /// tính sau đó thành NaN — mà NaN lan âm thầm qua mọi so sánh (mọi so sánh với NaN đều
    /// false) nên sẽ không có ngoại lệ nào được ném, chỉ có kết quả sai.
    /// </summary>
    public static double Logit(double p)
    {
        var kep = Math.Clamp(p, 1e-6, 1 - 1e-6);
        return Math.Log(kep / (1 - kep));
    }

    /// <summary>Quy đổi độ khó logit về bậc 1-3.</summary>
    public static int ToDifficultyLevel(double difficulty)
        => difficulty < EasyBoundary ? 1
         : difficulty > HardBoundary ? 3
         : 2;

    /// <summary>
    /// Hiệu chuẩn toàn bộ ngân hàng câu hỏi từ danh sách lượt trả lời.
    ///
    /// Chỉ trả về những câu ĐẠT ngưỡng <see cref="MinSampleSize"/>; câu chưa đủ dữ liệu bị bỏ
    /// qua hoàn toàn để bên gọi giữ nguyên nhãn AI, thay vì phải tự đoán ý nghĩa của một kết
    /// quả "không chắc chắn".
    ///
    /// Kết quả sắp theo QuestionId để TẤT ĐỊNH — bẫy #18 của dự án; nếu không sắp thì thứ tự
    /// phụ thuộc thứ tự duyệt Dictionary, vốn không được đặc tả.
    /// </summary>
    public static IReadOnlyList<CalibratedItem> Calibrate(IReadOnlyList<ItemResponse> responses)
    {
        if (responses.Count == 0) return Array.Empty<CalibratedItem>();

        // ── BƯỚC ①: năng lực từng người học ─────────────────────────────────────────────
        // Dùng tỉ lệ đúng tổng thể trên MỌI câu người đó đã làm. Đây chính là chỗ bản rút gọn
        // khác JMLE đầy đủ: JMLE sẽ lặp lại bước này sau khi có b, ở đây thì không.
        var nangLuc = new Dictionary<Guid, double>();
        foreach (var nhom in responses.GroupBy(r => r.UserId))
        {
            var tong = nhom.Count();
            var dung = nhom.Count(r => r.IsCorrect);

            // 🔧 (2026-09-03) CO NGÓT θ THEO CỠ MẪU, y như đã làm với b.
            //
            // Bản trước chỉ co ngót độ khó câu hỏi mà để năng lực người học lấy logit THÔ,
            // không ngưỡng, không co ngót. Người mới trả lời đúng 1/1 câu nhận θ = +4 — kịch
            // trần, y hệt người đúng 200/200.
            //
            // Với người có 11 lượt trả lời, hệ số tin là 11/16 ≈ 0.69 — ước lượng năng lực bị
            // kéo về giữa một cách vừa phải, đúng mức chắc chắn mà 11 lượt cho phép.
            //
            // ⚠️ GIỚI HẠN ĐÃ ĐO, KHÔNG PHẢI SUY ĐOÁN: bản mô phỏng Python cho thấy co ngót θ
            // KHÔNG thay đổi được các ca CỰC ĐOAN (mọi người cùng đúng hoặc cùng sai), vì khi
            // đó Newton chạy tới biên ±MaxDifficulty bất kể θ bằng bao nhiêu. Ví dụ 8 người
            // mới cùng làm đúng một câu vẫn cho b ≈ −2.46 (bậc "dễ") cả trước lẫn sau bản sửa.
            //
            // Và đó là kết luận ĐÚNG: tám người có năng lực trung bình cùng làm được một câu
            // thì câu đó dễ thật. Cái mà co ngót θ sửa là chuyện khác — nó ngăn hệ thống coi
            // một người "đúng 1/1 câu" là người GIỎI NGANG người "đúng 200/200". Ảnh hưởng thấy
            // rõ ở các ca không cực đoan: hai câu cùng 50% đúng nhưng nhóm làm khác trình độ
            // vẫn tách được ra, chỉ là với biên độ dè dặt hơn (±0.87 thay vì ±1.27).
            var theta = Math.Clamp(Logit((double)dung / tong), -MaxAbility, MaxAbility);
            nangLuc[nhom.Key] = theta * (tong / (tong + ShrinkageStrength));
        }

        // ── BƯỚC ②: độ khó từng câu ─────────────────────────────────────────────────────
        var ketQua = new List<CalibratedItem>();
        foreach (var nhom in responses.GroupBy(r => r.QuestionId))
        {
            var luot = nhom.ToList();
            if (luot.Count < MinSampleSize) continue;   // chưa đủ dữ liệu ⇒ giữ nguyên nhãn AI

            var soDung = luot.Count(r => r.IsCorrect);
            var thoTho = (double)soDung / luot.Count;

            var b = UocLuongDoKho(luot, nangLuc);

            // Co ngót về 0 theo cỡ mẫu — xem chú thích đầu lớp.
            //
            // ⚠️ THỨ TỰ Ở ĐÂY LÀ QUYẾT ĐỊNH, KHÔNG PHẢI NGẪU NHIÊN. Bản nháp đầu tiên để
            // Newton chạy tới ±8 rồi mới co ngót rồi mới kẹp về ±4 — bản mô phỏng Python cho
            // thấy làm vậy khiến CO NGÓT HOÀN TOÀN VÔ HIỆU với dữ liệu cực đoan: 8 lượt và
            // 200 lượt cùng cho ra đúng 4.0, vì 8 × (8/13) = 4.9 vẫn bị kẹp xuống 4. Nghĩa là
            // cơ chế bảo vệ mẫu nhỏ — lý do duy nhất nó tồn tại — không chạy ở đúng trường
            // hợp cần nó nhất.
            //
            // Kẹp NGAY TRONG Newton (xem UocLuongDoKho) rồi mới co ngót thì 8 lượt cho 2.46
            // còn 200 lượt cho 3.90 — đúng hành vi mong muốn. Co ngót chỉ làm |b| nhỏ đi nên
            // không cần kẹp lại lần nữa.
            var heSoTin = luot.Count / (luot.Count + ShrinkageStrength);
            b *= heSoTin;

            ketQua.Add(new CalibratedItem(
                QuestionId: nhom.Key,
                Difficulty: b,
                SampleSize: luot.Count,
                Level: ToDifficultyLevel(b),
                AccuracyPercent: Math.Round(thoTho * 100, 1)));
        }

        return ketQua.OrderBy(x => x.QuestionId).ToList();
    }

    /// <summary>
    /// Giải độ khó b của một câu bằng Newton-Raphson, coi năng lực θ đã biết.
    ///
    /// Hàm log-hợp-lý theo b có đạo hàm bậc nhất và bậc hai dạng đóng:
    ///     L'(b)  = Σ (P_j − y_j)          (P_j là xác suất mô hình, y_j là kết quả thật)
    ///     L''(b) = − Σ P_j (1 − P_j)
    /// L'' luôn ÂM NGẶT khi có ít nhất một lượt trả lời, nên hàm lõm chặt: Newton hội tụ về
    /// nghiệm duy nhất, không có cực trị địa phương nào để mắc kẹt. Đây là lý do chọn Rasch
    /// thay vì mô hình 2-3 tham số — hai mô hình kia cần tối ưu nhiều chiều và có thể phân kỳ.
    ///
    /// Xuất phát từ b = 0 (mức trung bình) chứ không từ ước lượng thô, để kết quả không phụ
    /// thuộc điểm khởi đầu — với hàm lõm chặt thì mọi điểm khởi đầu đều về cùng một nghiệm,
    /// và 0 là điểm trung lập dễ giải thích nhất.
    /// </summary>
    private static double UocLuongDoKho(
        IReadOnlyList<ItemResponse> luot, IReadOnlyDictionary<Guid, double> nangLuc)
    {
        var b = 0.0;

        for (var vong = 0; vong < NewtonIterations; vong++)
        {
            double daoHam1 = 0, daoHam2 = 0;

            foreach (var r in luot)
            {
                var theta = nangLuc.TryGetValue(r.UserId, out var t) ? t : 0.0;
                var p = Probability(theta, b);

                daoHam1 += p - (r.IsCorrect ? 1.0 : 0.0);
                daoHam2 -= p * (1 - p);
            }

            // 🔧 (2026-09-03) Chuẩn hoá theo cỡ mẫu trước khi so ngưỡng.
            //
            // daoHam1 là một TỔNG, độ lớn của nó tỉ lệ với số lượt trả lời. Với 5.000 lượt,
            // sai số dấu phẩy động cộng dồn khiến |L'| không bao giờ xuống dưới 1e-7, nên vòng
            // lặp luôn chạy đủ 30 vòng. Không sai kết quả, nhưng lãng phí — và che mất việc
            // ngưỡng đang không có tác dụng gì.
            if (Math.Abs(daoHam1) / luot.Count < Tolerance) break;

            // |L''| có thể tiến sát 0 khi b chạy ra rất xa (mọi P_j dồn về 0 hoặc 1). Chia cho
            // số gần 0 sẽ bắn b ra vô cực rồi thành NaN — chặn lại và dừng, giá trị hiện tại
            // đã đủ xa để bước kẹp bên ngoài xử lý nốt.
            if (Math.Abs(daoHam2) < 1e-12) break;

            // Newton tìm nghiệm của L'(b) = 0 ⇒ b_mới = b − L'/L''.
            var buoc = daoHam1 / daoHam2;

            // Giới hạn độ dài mỗi bước: với dữ liệu cực đoan (mọi người cùng đúng hoặc cùng
            // sai), bước đầu tiên có thể nhảy rất xa và làm mất ổn định số học. Chặn ở 1.0
            // logit mỗi vòng thì vẫn tới được ±4 trong vài vòng, mà không bao giờ vọt lố.
            b -= Math.Clamp(buoc, -1.0, 1.0);

            // Kẹp NGAY TẠI ĐÂY chứ không để bước co ngót ở ngoài kẹp hộ — xem chú thích dài
            // ở Calibrate về việc thứ tự kẹp/co ngót từng làm co ngót mất tác dụng.
            b = Math.Clamp(b, -MaxDifficulty, MaxDifficulty);
        }

        return b;
    }

    /// <summary>
    /// Nhãn tiếng Việt cho mức độ tin cậy của một lần hiệu chuẩn, dùng trên giao diện.
    ///
    /// Trưng ra một con số độ khó mà không nói nó dựa trên bao nhiêu lượt trả lời là trưng ra
    /// một sự chắc chắn không có thật. Người học cần biết "ước lượng từ 9 lượt" khác hẳn
    /// "ước lượng từ 200 lượt".
    /// </summary>
    public static string ConfidenceLabel(int sampleSize)
        => sampleSize >= 100 ? "rất đáng tin"
         : sampleSize >= 30  ? "khá đáng tin"
         : "còn ít dữ liệu";
}
