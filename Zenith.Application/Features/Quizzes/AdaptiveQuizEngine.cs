using Zenith.Domain.Entities;

namespace Zenith.Application.Features.Quizzes;

/// <summary>
/// 🆕 (2026-09-01) QUIZ THÍCH ỨNG — độ khó tự điều chỉnh NGAY TRONG lúc làm bài.
///
/// ━━ VẤN ĐỀ CỦA BÀI KIỂM TRA CỐ ĐỊNH ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
/// Trước nâng cấp, người học chọn một mức khó lúc tạo quiz rồi làm hết 10 câu cùng mức đó.
/// Cả hai đầu đều lãng phí:
///   • Chọn quá dễ  → 10 câu đúng hết. Không học được gì, cũng không đo được gì: biết bạn
///     vượt mức đó, nhưng không biết vượt bao xa.
///   • Chọn quá khó → sai gần hết. Vẫn không biết bạn đang ở đâu, và mất động lực.
/// Cùng một số câu hỏi, thông tin thu được nhiều nhất khi câu hỏi bám sát ngưỡng năng lực
/// hiện tại của người học — đó là ý tưởng của Kiểm tra Thích ứng trên Máy tính (CAT), thứ mà
/// GMAT, GRE và phần nghe/đọc của một số kỳ thi IELTS trên máy đang dùng.
///
/// ━━ LUẬT ĐIỀU CHỈNH: BẬC THANG 1-LÊN / 2-XUỐNG ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
///   • Đúng HAI câu liên tiếp  → tăng một bậc khó.
///   • Sai MỘT câu             → giảm một bậc khó ngay.
/// Đây không phải luật nghĩ ra cho có. Quy tắc bậc thang biến đổi này có tính chất đã được
/// chứng minh trong tâm vật lý học: nó hội tụ về đúng mức khó mà người làm trả lời đúng
/// khoảng 70,7% số câu (nghiệm của p² = 0,5). Mà 70% chính là vùng "khó khăn vừa đủ" mà
/// nghiên cứu về học tập cho là tối ưu — đủ thách thức để phải nghĩ, đủ khả thi để không bỏ cuộc.
/// Chọn luật này thay vì "thấy sai thì giảm, thấy đúng thì tăng" (hội tụ về 50%, tức là đoán
/// mò một nửa — vừa nản vừa nhiễu) là một quyết định có căn cứ, không phải cảm tính.
///
/// ━━ KHO CÂU HỎI PHẢI LỚN HƠN ĐỘ DÀI BÀI ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
/// Thích ứng chỉ có nghĩa khi CÒN CÂU ĐỂ CHỌN. Nếu kho đúng bằng số câu phải làm thì cuối
/// cùng ai cũng làm hết mọi câu, "thích ứng" chỉ còn là đổi thứ tự. Vì vậy quiz thích ứng
/// sinh nhiều hơn 50% số câu (xem <see cref="PoolSizeFor"/>) và chỉ phục vụ đúng số câu người
/// học yêu cầu. Phần dư còn có lợi thứ hai: làm lại lần sau sẽ ra bài khác.
///
/// Toàn bộ là hàm thuần ⇒ test được trực tiếp (xem AdaptiveQuizEngineTests.cs).
/// </summary>
public static class AdaptiveQuizEngine
{
    public const int EasyLevel   = 1;
    public const int MediumLevel = 2;
    public const int HardLevel   = 3;

    /// <summary>Bắt đầu ở mức trung bình — không giả định gì về người học.</summary>
    public const int StartLevel = MediumLevel;

    /// <summary>Số câu đúng liên tiếp cần có để tăng một bậc.</summary>
    public const int CorrectStreakToPromote = 2;

    /// <summary>Một câu đã trả lời: mức khó của câu và kết quả.</summary>
    public readonly record struct AnswerRecord(int DifficultyLevel, bool IsCorrect);

    /// <summary>
    /// Kích thước kho câu hỏi cần sinh cho một bài thích ứng dài
    /// <paramref name="testLength"/> câu. Dư 50%, chặn trên 30 câu.
    ///
    /// ⚠️ Trần 30 là để không thổi chi phí và thời gian gọi AI (mốc NF-P-03 là 15 giây cho một
    /// lần sinh quiz). Hệ quả cần biết: bài dài đúng 30 câu — mức tối đa giao diện cho chọn —
    /// sẽ có kho bằng đúng độ dài bài, nên lúc đó thích ứng chỉ còn tác dụng SẮP THỨ TỰ chứ
    /// không chọn lọc được nữa. Đây là đánh đổi có ý thức, không phải lỗi: bài 30 câu vốn đã
    /// hiếm ai làm, còn ở 5–20 câu (khoảng dùng thực tế) thì kho luôn dư ít nhất 50%.
    /// </summary>
    public static int PoolSizeFor(int testLength)
    {
        // 🔧 (2026-09-03) PHẢI kẹp testLength TRƯỚC.
        //
        // Math.Clamp NÉM ArgumentException khi min > max — đúng cái bẫy mà
        // FsrsOptimizer.SplitPoint đã ghi chú và phòng thủ, nhưng ở đây bị bỏ sót. Giao diện
        // giới hạn bằng <input type="range" max="30"> nên trông có vẻ an toàn, nhưng đó là
        // ràng buộc PHÍA CLIENT: một POST tự dựng với QuestionCount = 31 sẽ cho
        // Clamp(47, 31, 30) → min > max → 500 Internal Server Error.
        //
        // Kẹp độ dài bài vào [1, 30] trước rồi mới tính kho, nên bất kỳ số nguyên nào —
        // kể cả 0 hay số âm — cũng cho ra một kích thước kho hợp lệ thay vì ném.
        var len = Math.Clamp(testLength, 1, 30);
        return Math.Clamp((int)Math.Ceiling(len * 1.5), len, 30);
    }

    /// <summary>
    /// Mức khó nên dùng cho câu TIẾP THEO, tính từ toàn bộ lịch sử trả lời trong lượt này.
    ///
    /// Tính lại từ đầu chứ không lưu trạng thái đang chạy: hàm vì thế không phụ thuộc thứ tự
    /// gọi, không có trạng thái ẩn nào có thể lệch giữa hai lần tải trang — quan trọng vì mỗi
    /// câu hỏi là một lần tải trang riêng (xem QuizController.Next).
    /// </summary>
    public static int NextDifficulty(IReadOnlyList<AnswerRecord> answers)
    {
        var level = StartLevel;
        var streak = 0;

        foreach (var answer in answers)
        {
            if (answer.IsCorrect)
            {
                streak++;
                if (streak >= CorrectStreakToPromote)
                {
                    level = Math.Min(HardLevel, level + 1);
                    streak = 0;              // đặt lại: phải đúng 2 câu NỮA mới lên tiếp
                }
            }
            else
            {
                level = Math.Max(EasyLevel, level - 1);
                streak = 0;
            }
        }

        return level;
    }

    /// <summary>
    /// Chọn câu hỏi tiếp theo từ kho, ưu tiên câu có mức khó GẦN NHẤT với
    /// <paramref name="targetLevel"/>.
    ///
    /// Vì sao "gần nhất" chứ không "đúng bằng": kho do AI sinh nên không bảo đảm có đủ câu ở
    /// cả ba mức. Nếu đòi khớp tuyệt đối thì hết câu mức đó là bài dừng giữa chừng — một lỗi
    /// mà người dùng sẽ gặp thật, còn "gần nhất" thì luôn chọn được câu nào đó.
    /// Hoà nhau thì lấy câu có OrderIndex nhỏ hơn ⇒ kết quả tất định, test lặp lại được.
    /// </summary>
    public static Question? PickNext(
        IReadOnlyList<Question> pool,
        IReadOnlyCollection<Guid> answeredIds,
        int targetLevel)
    {
        var answered = answeredIds as ISet<Guid> ?? new HashSet<Guid>(answeredIds);

        return pool
            .Where(q => !answered.Contains(q.Id))
            .OrderBy(q => Math.Abs(q.DifficultyLevel - targetLevel))
            .ThenBy(q => q.OrderIndex)
            .FirstOrDefault();
    }

    /// <summary>
    /// 🆕 (2026-09-04, đợt 6) Kho này đã có câu nào được HIỆU CHUẨN từ dữ liệu thật chưa.
    ///
    /// Là công tắc quyết định dùng đường IRT hay đường bậc thang. KHÔNG đòi mọi câu đều đã
    /// hiệu chuẩn — chỉ cần MỘT câu có độ khó đo được là thang logit đã mang thông tin thật,
    /// và những câu chưa hiệu chuẩn vẫn có giá trị đại diện hợp lý (xem
    /// <see cref="AbilityEstimator.DifficultyOf(Question)"/>). Đòi hiệu chuẩn toàn bộ thì với
    /// quiz vừa sinh xong sẽ không bao giờ đạt, và tính năng thành ra chết yểu.
    /// </summary>
    public static bool HasCalibratedItems(IReadOnlyList<Question> pool)
        => pool.Any(AbilityEstimator.IsCalibrated);

    /// <summary>
    /// 🆕 (2026-09-04, đợt 6) Chọn câu tiếp theo theo LƯỢNG THÔNG TIN, thay cho việc so bậc 1-3.
    ///
    /// ━━ KHÁC GÌ <see cref="PickNext"/> ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
    /// PickNext so <c>|DifficultyLevel − targetLevel|</c>: một phép so trên thang ba giá trị,
    /// nên hàng chục câu cùng bậc là HOÀ NHAU hết và câu được chọn thực chất do OrderIndex
    /// quyết định — tức là gần như không thích ứng gì trong nội bộ một bậc. Hàm này so trên
    /// thang liên tục nên phân biệt được câu "khó vừa phải" với câu "khó kinh khủng", đúng
    /// thứ mà ItemCalibrationJob đã bỏ công đo.
    ///
    /// Sắp giảm dần theo I(θ) = P(1−P), phá hoà bằng OrderIndex để kết quả TẤT ĐỊNH (bẫy #18).
    ///
    /// ⚠️ PHẢI BIẾT: I(θ) ĐỐI XỨNG quanh θ, nên một câu ở θ−δ và một câu ở θ+δ mang ĐÚNG bằng
    /// nhau lượng thông tin, và hàm này hoàn toàn thờ ơ giữa "dễ hơn một chút" với "khó hơn
    /// một chút" — chỉ còn OrderIndex quyết định. Về mặt đo lường thì đúng (cùng thông tin),
    /// nhưng về mặt sư phạm hai lựa chọn đó không giống nhau chút nào. Muốn ưu tiên một hướng
    /// thì phải thêm một số hạng có dấu vào tiêu chí chọn; ở phạm vi đồ án thì không, và ghi
    /// ra đây để người sau biết đó là một quyết định chứ không phải một chỗ bị bỏ quên.
    ///
    /// ⚠️ GIỚI HẠN CÓ Ý THỨC — LỘ ĐỀ (item exposure): chọn thuần theo cực đại thông tin thì
    /// với hai người cùng năng lực, cùng kho, hệ thống sẽ ra CÙNG một dãy câu. Trong kiểm tra
    /// thật đó là lỗ hổng bảo mật đề (nên GRE/GMAT dùng các luật kiểu Sympson-Hetter để rải
    /// ngẫu nhiên có kiểm soát). Ở Zenith thì kho câu hỏi là của RIÊNG từng người dùng, sinh
    /// từ tài liệu họ tự tải lên, nên không có "đề" để lộ cho ai — bỏ qua là hợp lý, không
    /// phải bỏ sót. Ghi ra đây để người bảo trì sau biết ranh giới đó ở đâu.
    /// </summary>
    public static Question? PickNextByInformation(
        IReadOnlyList<Question> pool,
        IReadOnlyCollection<Guid> answeredIds,
        double ability)
    {
        var answered = answeredIds as ISet<Guid> ?? new HashSet<Guid>(answeredIds);

        return pool
            .Where(q => !answered.Contains(q.Id))
            .OrderByDescending(q => AbilityEstimator.Information(ability, AbilityEstimator.DifficultyOf(q)))
            .ThenBy(q => q.OrderIndex)
            .FirstOrDefault();
    }

    /// <summary>
    /// 🆕 (2026-09-04, đợt 6) Cửa vào duy nhất cho việc chọn câu tiếp theo của bài thích ứng.
    ///
    /// Gom quyết định "dùng IRT hay bậc thang" vào MỘT chỗ, thay vì để bộ điều khiển tự chọn.
    /// Bài học từ AttemptScoring: mỗi nơi lặp lại một luật là thêm một nơi có thể lệch — và ở
    /// đây có hai nơi gọi (câu đầu ở Take, các câu sau ở Next), vốn là đúng kiểu cặp đôi đã
    /// từng lệch nhau.
    ///
    /// Trả về cả θ để bộ điều khiển hiển thị được cho người học biết hệ thống đang ước lượng
    /// năng lực họ ở đâu — minh bạch, thay vì một hộp đen đổi độ khó không giải thích.
    /// </summary>
    /// <param name="history">Các câu đã trả lời trong lượt này, theo đúng thứ tự đã làm.</param>
    public static (Question? Question, double Ability, bool UsedIrt) PickNextSmart(
        IReadOnlyList<Question> pool,
        IReadOnlyCollection<Guid> answeredIds,
        IReadOnlyList<AbilityEstimator.Response> history)
    {
        if (HasCalibratedItems(pool))
        {
            var ability = AbilityEstimator.Estimate(history);
            return (PickNextByInformation(pool, answeredIds, ability), ability, true);
        }

        // Chưa có dữ liệu hiệu chuẩn nào ⇒ giữ nguyên bậc thang cũ. Đây KHÔNG phải mã chết:
        // mọi kho câu hỏi vừa sinh ra đều rơi vào nhánh này cho tới khi ItemCalibrationJob
        // chạy lần đầu (chủ nhật hằng tuần) và câu hỏi đủ MinSampleSize lượt trả lời.
        // 🔧 (2026-09-04) KHÔNG quy đổi độ khó về bậc ở đây nữa.
        //
        // NextDifficulty chỉ đọc trường IsCorrect; AnswerRecord.DifficultyLevel không được nó
        // động tới lần nào. Gọi ToDifficultyLevel cho từng câu đã trả lời vì thế là phí công,
        // và tệ hơn: nó khiến người đọc tưởng bậc thang có xét tới độ khó của câu đã ra —
        // trong khi luật "đúng hai câu thì lên, sai một câu thì xuống" hoàn toàn không xét.
        // Truyền 0 kèm chú thích thẳng thắn hơn là truyền một giá trị tính công phu rồi bỏ.
        var levelHistory = history
            .Select(r => new AnswerRecord(DifficultyLevel: 0, r.IsCorrect))
            .ToList();

        var target = NextDifficulty(levelHistory);

        // θ trả về ở nhánh này là giá trị ĐẠI DIỆN của bậc đang nhắm tới, không phải một ước
        // lượng thật — nhánh bậc thang không hề tính năng lực. Quy về cùng thang logit để nơi
        // gọi chỉ phải xử lý MỘT kiểu dữ liệu; cờ UsedIrt = false là thứ nói cho người gọi
        // biết con số này đáng tin tới đâu (giao diện dựa vào đó để không trưng ra con số ước
        // lượng như thể nó đã được đo).
        return (PickNext(pool, answeredIds, target), AbilityEstimator.DifficultyOf(null, target), false);
    }

    /// <summary>Nhãn tiếng Việt của một mức khó — dùng chung cho view và log.</summary>
    public static string LevelLabel(int level) => level switch
    {
        <= EasyLevel => "Dễ",
        MediumLevel  => "Trung bình",
        _            => "Khó"
    };

    /// <summary>Biểu tượng cho mức khó, hiển thị cạnh câu hỏi.</summary>
    public static string LevelIcon(int level) => level switch
    {
        <= EasyLevel => "🟢",
        MediumLevel  => "🟡",
        _            => "🔴"
    };

    /// <summary>
    /// Quy đổi chuỗi mức khó do AI trả về thành số 1–3.
    /// Chấp nhận cả tiếng Việt lẫn tiếng Anh, có dấu hoặc không, vì mô hình không phải lúc nào
    /// cũng tuân thủ đúng bảng từ được yêu cầu. Không nhận ra thì trả về mức trung bình —
    /// một câu hỏi bị xếp sai mức làm bài kém tinh một chút, còn ném lỗi thì hỏng cả quiz.
    /// </summary>
    public static int ParseDifficulty(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return MediumLevel;

        var value = raw.Trim().ToLowerInvariant();

        if (value is "1" or "de" or "dễ" or "easy" or "basic") return EasyLevel;
        if (value is "3" or "kho" or "khó" or "hard" or "difficult" or "advanced") return HardLevel;
        return MediumLevel;
    }
}
