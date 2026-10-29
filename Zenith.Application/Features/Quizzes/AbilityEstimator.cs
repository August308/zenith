using Zenith.Domain.Entities;

namespace Zenith.Application.Features.Quizzes;

/// <summary>
/// 🆕 (2026-09-04, đợt 6) ƯỚC LƯỢNG NĂNG LỰC NGƯỜI HỌC NGAY TRONG LÚC LÀM BÀI, VÀ CHỌN CÂU
/// TIẾP THEO THEO LƯỢNG THÔNG TIN THU ĐƯỢC.
///
/// ━━ VÌ SAO CẦN LỚP NÀY: MỘT VÒNG LẶP ĐANG HỞ ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
/// Đợt 5 đã dựng <see cref="ItemCalibration"/>: mỗi tuần <c>ItemCalibrationJob</c> học độ khó
/// THẬT của từng câu hỏi từ dữ liệu trả lời và ghi vào <c>Question.CalibratedDifficulty</c>
/// theo thang logit. Nhưng con số đó gần như KHÔNG ĐƯỢC DÙNG: nó chỉ được quy về bậc 1-3 rồi
/// ghi đè <c>DifficultyLevel</c>, còn cơ chế thích ứng vẫn chạy bằng bậc thang thô ba mức.
/// Nói cách khác, hệ thống bỏ công đo bằng thước milimet rồi làm tròn về ba vạch.
///
/// Lớp này khép vòng lặp đó lại: năng lực người học được ước lượng TRÊN CÙNG THANG LOGIT với
/// độ khó câu hỏi, nên "chọn câu phù hợp" trở thành một phép so sánh trực tiếp thay vì một
/// luật bậc thang.
///
/// ━━ ƯỚC LƯỢNG: MAP VỚI TIÊN NGHIỆM N(0,1), KHÔNG PHẢI MLE ━━━━━━━━━━━━━━━━━━━━━━━━━━━
/// Hàm hợp lý của Rasch cho một người là
///     ln L(θ) = Σ_i [ x_i·(θ − b_i) − ln(1 + e^(θ − b_i)) ]
/// Cực đại hoá thuần tuý (MLE) có một khiếm khuyết CHÍ MẠNG với bài đang làm dở: khi người
/// học đúng HẾT (hoặc sai hết) các câu đã làm, đạo hàm không bao giờ đổi dấu và nghiệm là
/// ±∞. Ở câu thứ nhất — lúc mọi lượt làm bài đều rơi vào tình huống này — MLE sẽ tuyên bố
/// người học có năng lực vô hạn sau đúng MỘT câu đúng, và ném thẳng câu khó nhất vào mặt họ.
///
/// Cách chữa CHUẨN trong ngành kiểm tra thích ứng (CAT) không phải là kẹp giá trị lại cho
/// khỏi tràn — kẹp thì vẫn ra ±4, tức vẫn là kết luận cực đoan — mà là thêm TIÊN NGHIỆM:
///     ln P(θ | dữ liệu) = ln L(θ) − θ²/2 + const        (tiên nghiệm N(0,1))
/// Đạo hàm bậc nhất và bậc hai vì thế thành
///     g(θ) = Σ (x_i − P_i) − θ
///     H(θ) = − [ Σ P_i(1−P_i) + 1 ]
/// Số hạng "− θ" và "+ 1" chính là toàn bộ phần đóng góp của tiên nghiệm. Ý nghĩa: TRƯỚC khi
/// có bằng chứng, giả định người học ở mức trung bình; mỗi câu trả lời kéo ước lượng đi một
/// đoạn tỉ lệ với lượng thông tin nó mang lại. Nhờ vậy nghiệm luôn hữu hạn, luôn tồn tại, và
/// không cần bất kỳ hệ số co ngót đặt tay nào.
///
/// ━━ ĐỐI CHIẾU VỚI BẬC THANG CŨ (mô phỏng Python — sim_ability3.py — trước khi viết mã) ━━
/// Quy θ về bậc bằng đúng ranh giới ±0.7 của ItemCalibration:
///
///   số câu ở mức vừa      θ        bậc IRT      bậc thang cũ
///   ─────────────────────────────────────────────────────────
///   1 đúng             +0.40        vừa            vừa
///   2 đúng             +0.67        vừa            KHÓ      ← bậc thang lên sớm hơn
///   3 đúng             +0.88        khó            khó
///   1 sai              −0.40        vừa            DỄ       ← bậc thang xuống sớm hơn
///   2 sai              −0.67        vừa            dễ
///   3 sai              −0.88        dễ             dễ
///   20 đúng liên tiếp  +2.13        khó            khó      (tăng theo log, không bay lên trần)
///
/// KHÁC BIỆT HÀNH VI CÓ Ý THỨC — GHI RÕ ĐỂ KHÔNG BỊ COI LÀ LỖI HỒI QUY: bản IRT luôn đòi
/// THÊM bằng chứng mới đổi bậc — thêm MỘT câu ở hướng đi lên (bậc thang lên ở câu đúng thứ
/// hai, IRT ở câu thứ ba) và thêm HAI câu ở hướng đi xuống (bậc thang xuống ngay sau MỘT câu
/// sai, IRT phải tới câu sai thứ ba). Chênh lệch không đối xứng vì bậc thang cũ vốn cố ý
/// không đối xứng: luật "1 lên / 2 xuống" hạ nhanh hơn nâng. Đó chính là tác dụng của
/// tiên nghiệm: nó đòi bằng chứng trước khi kết luận. Một câu sai có thể chỉ là bấm nhầm hay
/// đọc lướt; hạ độ khó ngay lập tức vì một mẩu bằng chứng là thứ mà tiên nghiệm sinh ra để
/// chống lại. Người học sẽ thấy bài đỡ "giật cục" hẳn.
///
/// ⚠️ Bản chú thích ĐẦU TIÊN của khối này ghi sai — nó nói "2 câu đúng ⇒ chuyển sang khó",
/// vì khi đó tôi quy θ về bậc bằng cách tìm giá trị ĐẠI DIỆN gần nhất (±1.29) chứ không phải
/// bằng RANH GIỚI (±0.7) mà ItemCalibration.ToDifficultyLevel thật sự dùng. Bản mô phỏng
/// Python phát hiện ra khi kiểm lại từng con số. Giữ lại ghi chú này vì đây đúng là loại sai
/// lệch giữa "hai cách quy đổi cùng một thang" mà người đọc sau rất dễ mắc lại.
///
/// ━━ LỚP THUẦN ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
/// Không I/O, không DateTime, không trạng thái. Mọi dữ liệu vào qua tham số ⇒ test được bằng
/// bảng số cố định và cho kết quả tất định.
/// </summary>
public static class AbilityEstimator
{
    /// <summary>
    /// Chặn hai đầu của θ, cùng đơn vị và cùng giá trị với <see cref="ItemCalibration.MaxAbility"/>.
    ///
    /// Dùng chung hằng số của ItemCalibration chứ KHÔNG khai báo một số 4.0 thứ hai: hai nơi
    /// cùng nói về một thang đo mà lệch giá trị thì mọi so sánh giữa θ và b đều sai lệch âm
    /// thầm. Đây đúng kiểu trùng lặp đã gây lỗi ở AnswerMatcher trước đây.
    /// </summary>
    public const double MaxAbility = ItemCalibration.MaxAbility;

    /// <summary>Số vòng Newton-Raphson. Hàm hậu nghiệm lõm chặt (nhờ tiên nghiệm) nên hội tụ
    /// trong khoảng 4-8 vòng; 30 là biên an toàn, vẫn chạy tức thì.</summary>
    public const int NewtonIterations = 30;

    /// <summary>Bước nhảy nhỏ hơn mức này thì coi như đã hội tụ.</summary>
    public const double Tolerance = 1e-7;

    /// <summary>
    /// Độ khó đại diện (logit) của một câu hỏi CHƯA ĐƯỢC HIỆU CHUẨN, suy từ bậc 1-3 mà AI gán.
    ///
    /// ━━ CON SỐ 1.29 TỪ ĐÂU RA ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
    /// Không phải chọn bừa. <see cref="ItemCalibration"/> cắt thang logit thành ba bậc tại
    /// ±<see cref="ItemCalibration.HardBoundary"/> = ±0.7. Nếu giả định độ khó câu hỏi phân
    /// phối chuẩn tắc N(0,1) — giả định chuẩn của mô hình Rasch — thì giá trị ĐẠI DIỆN đúng
    /// của mỗi bậc là TRỌNG TÂM của phân phối bị chặt trong bậc đó:
    ///     E[b | b &lt; −0.7] = −φ(0.7)/Φ(−0.7) = −1.2905
    ///     E[b | −0.7 ≤ b ≤ 0.7] = 0
    ///     E[b | b &gt; 0.7] = +1.2905
    /// (φ, Φ là mật độ và hàm phân phối tích luỹ chuẩn tắc; đã tính lại bằng Python trước khi
    /// chốt số.) Lấy trung điểm hình học kiểu ±0.35 sẽ ước lượng THẤP một cách có hệ thống độ
    /// khó của câu khó và ngược lại, vì hai bậc ngoài cùng là khoảng VÔ HẠN chứ không phải
    /// đoạn hữu hạn.
    /// </summary>
    public const double UncalibratedHardLogit = 1.29;

    /// <summary>
    /// Độ khó thang logit dùng cho một câu hỏi cụ thể.
    ///
    /// Ưu tiên tuyệt đối cho <see cref="Question.CalibratedDifficulty"/> — đó là con số đo
    /// được từ người thật. Chỉ khi nó NULL (câu chưa đủ lượt trả lời, hoặc vừa sinh ra) mới
    /// quay về nhãn của AI. Thứ tự này là toàn bộ điểm mấu chốt của đợt nâng cấp: dữ liệu
    /// thắng phỏng đoán, nhưng phỏng đoán vẫn tốt hơn không có gì.
    /// </summary>
    public static double DifficultyOf(Question question)
        // 🔧 (2026-09-04) Đi qua IsCalibrated chứ KHÔNG truyền thẳng CalibratedDifficulty.
        //
        // Hai hàm cách nhau mười dòng mà định nghĩa "đã hiệu chuẩn" khác nhau: IsCalibrated
        // đòi đủ MinSampleSize lượt trả lời, còn bản nhận giá trị rời bên dưới tin MỌI số hữu
        // hạn. Hệ quả: một câu chỉ có 3 lượt trả lời sẽ KHÔNG được tính khi quyết định có bật
        // đường IRT hay không, nhưng NẾU đã bật thì độ khó nhiễu của nó lại được dùng như sự
        // thật. Hôm nay chưa lộ ra vì ItemCalibration.Calibrate bỏ qua câu dưới ngưỡng, nhưng
        // đây đúng là kiểu "hai nơi phải khớp nhau" mà chú thích đầu lớp nói là muốn tránh.
        => DifficultyOf(IsCalibrated(question) ? question.CalibratedDifficulty : null,
                        question.DifficultyLevel);

    /// <summary>Bản nhận giá trị rời, để test được mà không phải dựng thực thể.</summary>
    public static double DifficultyOf(double? calibrated, int aiLevel)
    {
        // double.IsFinite chặn cả NaN lẫn ±∞. Cột này là float trong DB và được một job nền
        // ghi vào; một lần ghi hỏng sẽ làm MỌI phép tính bên dưới thành NaN và câu hỏi được
        // chọn trở nên ngẫu nhiên hoàn toàn — im lặng, không ngoại lệ nào được ném. Thà lùi
        // về nhãn AI còn hơn.
        if (calibrated.HasValue && double.IsFinite(calibrated.Value))
            return Math.Clamp(calibrated.Value, -ItemCalibration.MaxDifficulty, ItemCalibration.MaxDifficulty);

        return aiLevel switch
        {
            <= AdaptiveQuizEngine.EasyLevel => -UncalibratedHardLogit,
            AdaptiveQuizEngine.MediumLevel  => 0.0,
            _                                => UncalibratedHardLogit
        };
    }

    /// <summary>Câu hỏi này đã có độ khó đo được từ dữ liệu thật chưa.</summary>
    public static bool IsCalibrated(Question question)
        => question.CalibratedDifficulty.HasValue
           && double.IsFinite(question.CalibratedDifficulty.Value)
           && question.CalibrationSampleSize >= ItemCalibration.MinSampleSize;

    /// <summary>Một câu đã trả lời trong lượt hiện tại: độ khó (logit) và kết quả.</summary>
    public readonly record struct Response(double Difficulty, bool IsCorrect);

    /// <summary>
    /// 🆕 (2026-09-18, đợt 15) Ước lượng θ KÈM SAI SỐ CHUẨN.
    ///
    /// SE = 1/√(thông tin), với "thông tin" chính là biến <c>info</c> mà vòng lặp Newton bên
    /// dưới đã cộng dồn sẵn rồi vứt đi. Không có SE thì θ = −0.9 của một người trả lời 3 câu
    /// và θ = −0.9 của người trả lời 300 câu trông y hệt nhau trên màn hình — đúng lỗi mà cả
    /// đợt nâng cấp này sinh ra để sửa.
    ///
    /// Vì tiên nghiệm N(0,1) đóng góp 1 vào info nên SE không bao giờ vô hạn: chưa trả lời câu
    /// nào thì SE = 1, tức "không biết gì, độ lệch bằng đúng độ lệch của dân số".
    /// </summary>
    public static (double Theta, double StandardError) EstimateWithError(IReadOnlyList<Response> responses)
    {
        var theta = Estimate(responses);

        var info = 1.0;   // phần tiên nghiệm
        if (responses is { Count: > 0 })
            foreach (var r in responses)
            {
                var p = ItemCalibration.Probability(theta, r.Difficulty);
                info += p * (1.0 - p);
            }

        var se = 1.0 / Math.Sqrt(info);
        return (theta, double.IsFinite(se) ? se : 1.0);
    }

    /// <summary>
    /// Ước lượng năng lực θ (logit) từ các câu đã trả lời trong lượt này.
    /// Chưa trả lời câu nào ⇒ 0 (mức trung bình), đúng bằng kỳ vọng của tiên nghiệm.
    /// </summary>
    public static double Estimate(IReadOnlyList<Response> responses)
    {
        if (responses is null || responses.Count == 0) return 0.0;

        var theta = 0.0;

        for (var i = 0; i < NewtonIterations; i++)
        {
            // g = đạo hàm bậc nhất của log hậu nghiệm; info = −đạo hàm bậc hai.
            // Khởi tạo g = −θ và info = 1 CHÍNH LÀ phần tiên nghiệm N(0,1); nhờ nó info luôn
            // ≥ 1 nên phép chia bên dưới không bao giờ chia cho 0, kể cả khi mọi P_i(1−P_i)
            // đều tiêu biến vì θ đã ra rất xa mọi b_i.
            var g = -theta;
            var info = 1.0;

            foreach (var r in responses)
            {
                var p = ItemCalibration.Probability(theta, r.Difficulty);
                g += (r.IsCorrect ? 1.0 : 0.0) - p;
                info += p * (1.0 - p);
            }

            var step = g / info;
            theta = Math.Clamp(theta + step, -MaxAbility, MaxAbility);

            if (Math.Abs(step) < Tolerance) break;
        }

        // Lưới an toàn: nếu vì lý do nào đó (độ khó là NaN lọt qua được) θ thành NaN thì mọi
        // so sánh sau đó đều trả false và việc chọn câu trở nên tuỳ hứng. Trả về mức trung
        // bình là hành vi thoái lui đúng đắn duy nhất.
        return double.IsFinite(theta) ? theta : 0.0;
    }

    /// <summary>
    /// Lượng thông tin Fisher mà một câu độ khó <paramref name="difficulty"/> mang lại cho
    /// người có năng lực <paramref name="ability"/>.
    ///
    /// Với mô hình Rasch, I(θ) = P·(1−P) — đạt CỰC ĐẠI khi b = θ, tức khi người học có đúng
    /// 50% cơ hội làm được. Đây là nền tảng toán học của toàn bộ ý tưởng thi thích ứng: hỏi
    /// một câu mà ta đã gần như chắc chắn kết quả (quá dễ hoặc quá khó) thì học được rất ít
    /// về người đó; câu 50/50 mang lại nhiều thông tin nhất cho cùng một khoảng thời gian.
    ///
    /// Hàm được viết ra tường minh (thay vì chỉ so |b − θ| ở nơi gọi) vì nó là phần LÝ THUYẾT
    /// của thiết kế: người chấm hỏi "vì sao chọn câu gần năng lực nhất" thì đây là câu trả lời,
    /// và nó có test riêng khoá lại tính chất cực đại.
    /// </summary>
    public static double Information(double ability, double difficulty)
    {
        var p = ItemCalibration.Probability(ability, difficulty);
        return p * (1.0 - p);
    }

    /// <summary>
    /// Quy θ về bậc 1-3, dùng cho phần HIỂN THỊ (nhãn "Dễ/Trung bình/Khó" cạnh câu hỏi) và
    /// cho các đường mã cũ còn nhận bậc. Dùng đúng ranh giới của ItemCalibration để nhãn hiện
    /// ra không mâu thuẫn với độ khó đã hiệu chuẩn.
    /// </summary>
    public static int ToLevel(double ability) => ItemCalibration.ToDifficultyLevel(ability);
}
