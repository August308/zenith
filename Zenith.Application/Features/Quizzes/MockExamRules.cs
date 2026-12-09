using Zenith.Domain.Entities;

namespace Zenith.Application.Features.Quizzes;

/// <summary>
/// 🆕 (2026-09-03, đợt 5) LUẬT DỰNG ĐỀ THI THỬ TỔNG HỢP.
///
/// ━━ KHÁC GÌ "THỬ THÁCH HẰNG NGÀY" (DailyChallengeRules) ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
/// Hai thứ trông giống nhau — đều gom câu từ kho cũ — nhưng phục vụ hai mục đích ĐỐI LẬP:
///
///   • Thử thách hằng ngày ÔN ĐIỂM YẾU: cố tình dồn câu vào chủ đề người học đang kém, 5 câu,
///     không giới hạn giờ. Mục tiêu là VÁ LỖ HỔNG.
///   • Đề thi thử ĐO NĂNG LỰC: phải phủ ĐỀU các chủ đề và trải đủ ba mức khó, có đếm ngược.
///     Mục tiêu là ƯỚC LƯỢNG ĐIỂM THẬT nếu đi thi hôm nay.
///
/// Nếu đề thi thử cũng dồn vào chủ đề yếu thì điểm số nó đưa ra sẽ thấp một cách có hệ thống
/// và không nói lên điều gì — tệ hơn là làm người học nản. Đó là lý do hai bộ luật tách riêng
/// chứ không dùng chung một hàm với tham số.
///
/// ━━ LỚP THUẦN ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
/// Không I/O; Random truyền từ ngoài vào nên test gieo hạt cố định là tái lập được 100%.
/// </summary>
public static class MockExamRules
{
    /// <summary>Số câu tối thiểu để một đề thi thử có ý nghĩa thống kê tối thiểu.</summary>
    public const int MinQuestions = 10;

    /// <summary>Số câu mặc định — tương đương một bài kiểm tra giữa kỳ điển hình.</summary>
    public const int DefaultQuestions = 30;

    /// <summary>Trần số câu. Trùng với trần của quiz thường để giao diện dùng chung một thanh trượt.</summary>
    public const int MaxQuestions = 60;

    /// <summary>
    /// Số giây cho mỗi câu.
    ///
    /// 90 giây/câu là nhịp của đề trắc nghiệm đại học Việt Nam (đề 40 câu / 60 phút ≈ 90s).
    /// Chọn con số quen thuộc để cảm giác áp lực thời gian giống thật — đó là toàn bộ lý do
    /// tính năng này tồn tại; sai nhịp thì việc luyện tập không chuyển được sang phòng thi.
    /// </summary>
    public const int SecondsPerQuestion = 90;

    /// <summary>
    /// Tỉ lệ ba mức khó trong một đề: 30% dễ, 50% vừa, 20% khó.
    ///
    /// Đây là hình dạng của một đề kiểm tra được thiết kế tốt: phần dễ để mọi người có điểm
    /// và không bỏ cuộc, phần vừa để phân loại đa số, phần khó để tách nhóm giỏi. Đề toàn câu
    /// khó không phân loại được ai — mọi người cùng thấp; đề toàn câu dễ cũng vậy — mọi người
    /// cùng cao. Đây chính là điều mà ItemCalibration làm cho khả thi: trước khi có độ khó
    /// đáng tin thì tỉ lệ này chỉ là con số trên giấy.
    ///
    /// 🔧 (2026-11-11, đợt 39) Không có hằng cho mức vừa: số câu vừa = tổng − dễ − khó (xem
    /// PickQuestions, bước ②), để tổng luôn đúng số câu dù làm tròn hai mức kia. Hằng MediumRatio = 0.50
    /// cũ không chỗ nào đọc nên đã bỏ; 50% vẫn là phần còn lại của 30% + 20%.
    /// </summary>
    public const double EasyRatio   = 0.30;
    public const double HardRatio   = 0.20;

    /// <summary>Giới hạn thời gian cho một đề, tính bằng giây.</summary>
    public static int TimeLimitFor(int questionCount)
        => Math.Max(1, questionCount) * SecondsPerQuestion;

    /// <summary>Kẹp số câu người dùng yêu cầu về khoảng hợp lệ. Chặn ở PHÍA MÁY CHỦ, vì thanh
    /// trượt trên giao diện là ràng buộc phía client và không tin được.</summary>
    public static int ClampQuestionCount(int requested)
        => Math.Clamp(requested, MinQuestions, MaxQuestions);

    /// <summary>Tiêu đề đề thi. Nhận giờ VIỆT NAM (xem Common/VietnamTime), không phải UTC.</summary>
    public static string BuildTitle(DateTime nowVn)
        => $"Đề thi thử — {nowVn:dd/MM/yyyy HH:mm}";

    /// <summary>
    /// 🆕 (2026-12-09, đợt 50) Gộp kho câu hỏi theo CÂU GỐC: mỗi câu gốc chỉ còn một đại diện, ưu tiên chính câu gốc.
    ///
    /// ━━ VÌ SAO ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
    /// Bài "làm lại câu sai", thử thách hằng ngày và đề thi thử đều là BẢN SAO câu gốc (khác Id, cùng SourceQuestionId).
    /// Đợt 5 chỉ loại đề thi thử cũ ra khỏi kho, còn hai loại kia vẫn lọt vào — nên người vừa làm thử thách hôm nay rồi
    /// bấm Thi thử có thể gặp CÙNG MỘT CÂU hai lần trong một đề (PickQuestions chỉ chống trùng theo Id), và câu từng sai
    /// nhiều lần (nhiều bản làm lại) được bốc nhiều hơn câu khác. Giữ câu gốc làm đại diện vì độ khó đã hiệu chuẩn
    /// (ItemCalibration) và nhãn hiểu nhầm nằm trên câu gốc; chỉ khi quiz gốc đã bị xoá mới dùng một bản sao.
    /// Dùng chung cho đề thi thử và thử thách hằng ngày.
    /// </summary>
    public static List<Question> DistinctBySource(IEnumerable<Question> pool)
        => pool
            .GroupBy(q => q.SourceQuestionId ?? q.Id)
            .Select(g => g.FirstOrDefault(q => q.SourceQuestionId == null) ?? g.First())
            .ToList();

    /// <summary>
    /// Chọn câu hỏi cho đề thi thử.
    ///
    /// ━━ THUẬT TOÁN: PHỦ ĐỀU CHỦ ĐỀ TRƯỚC, RỒI MỚI CÂN ĐỘ KHÓ ━━━━━━━━━━━━━━━━━━━━━━━━
    /// ① Chia kho theo chủ đề, xáo trộn trong từng chủ đề.
    /// ② Lấy LUÂN PHIÊN mỗi chủ đề một câu (round-robin) cho tới khi đủ số lượng. Cách này bảo
    ///    đảm chủ đề ít câu vẫn có mặt, thay vì bị chủ đề nhiều câu lấn át — nếu chỉ bốc ngẫu
    ///    nhiên trên toàn kho thì một chủ đề chiếm 60% kho sẽ chiếm luôn 60% đề.
    /// ③ Trong mỗi chủ đề, ưu tiên theo khoảng cách tới HẠN NGẠCH độ khó còn thiếu, nên đề
    ///    tiệm cận tỉ lệ 30/50/20 mà không phá vỡ việc phủ chủ đề.
    ///
    /// Vì sao ưu tiên phủ chủ đề hơn cân độ khó: một đề bỏ sót nguyên một chương thì vô dụng
    /// cho việc ước lượng điểm, còn lệch vài phần trăm tỉ lệ độ khó thì vẫn dùng được.
    ///
    /// Trả về danh sách theo THỨ TỰ ĐÃ XÁO — bài thi không được nhóm các câu cùng chủ đề liền
    /// nhau, vì như vậy người làm đoán được mạch đề và câu trước gợi ý cho câu sau.
    /// </summary>
    public static IReadOnlyList<Question> PickQuestions(
        IReadOnlyList<Question> pool, int requestedCount, Random random)
    {
        if (pool.Count == 0) return Array.Empty<Question>();

        var soCau = Math.Min(ClampQuestionCount(requestedCount), pool.Count);

        // ① Nhóm theo chủ đề. Sắp tên chủ đề theo Ordinal để thứ tự duyệt TẤT ĐỊNH — không có
        // bước này thì cùng một hạt Random vẫn cho hai kết quả khác nhau giữa hai lần chạy,
        // và test tái lập được sẽ trở thành bất khả thi (bẫy #18).
        var theoChuDe = pool
            .GroupBy(q => q.Topic ?? "General", StringComparer.Ordinal)
            .OrderBy(g => g.Key, StringComparer.Ordinal)
            .Select(g => new Queue<Question>(XaoTron(g.ToList(), random)))
            .ToList();

        // ② Hạn ngạch độ khó.
        var hanNgach = new Dictionary<int, int>
        {
            [1] = (int)Math.Round(soCau * EasyRatio),
            [3] = (int)Math.Round(soCau * HardRatio),
        };
        hanNgach[2] = soCau - hanNgach[1] - hanNgach[3];   // phần còn lại, tránh lệch do làm tròn

        var chon = new List<Question>(soCau);
        var daChon = new HashSet<Guid>();

        // ③ Luân phiên qua các chủ đề.
        while (chon.Count < soCau && theoChuDe.Any(q => q.Count > 0))
        {
            foreach (var hangDoi in theoChuDe)
            {
                if (chon.Count >= soCau) break;

                var cau = LayCauHopHanNgach(hangDoi, hanNgach, daChon);
                if (cau == null) continue;

                chon.Add(cau);
                daChon.Add(cau.Id);

                var muc = Math.Clamp(cau.DifficultyLevel, 1, 3);
                if (hanNgach[muc] > 0) hanNgach[muc]--;
            }
        }

        // Xáo lần cuối để các câu cùng chủ đề không nằm liền nhau.
        return XaoTron(chon, random);
    }

    /// <summary>
    /// Lấy từ một chủ đề câu hợp hạn ngạch nhất.
    ///
    /// Duyệt hàng đợi tìm câu thuộc mức độ khó CÒN HẠN NGẠCH. Không có thì lấy câu đầu tiên
    /// còn lại — thà lệch tỉ lệ độ khó còn hơn bỏ trống một chủ đề (xem chú thích ở PickQuestions).
    /// </summary>
    private static Question? LayCauHopHanNgach(
        Queue<Question> hangDoi, IReadOnlyDictionary<int, int> hanNgach, HashSet<Guid> daChon)
    {
        var boQua = new List<Question>();
        Question? ketQua = null;

        while (hangDoi.Count > 0)
        {
            var cau = hangDoi.Dequeue();
            if (daChon.Contains(cau.Id)) continue;

            var muc = Math.Clamp(cau.DifficultyLevel, 1, 3);
            if (hanNgach[muc] > 0) { ketQua = cau; break; }

            boQua.Add(cau);
        }

        // Trả lại những câu đã bỏ qua để lượt sau còn dùng — nếu không thì mọi câu không hợp
        // hạn ngạch sẽ bị vứt vĩnh viễn và đề không bao giờ đủ số câu.
        foreach (var c in boQua) hangDoi.Enqueue(c);

        if (ketQua == null && hangDoi.Count > 0) ketQua = hangDoi.Dequeue();
        return ketQua;
    }

    /// <summary>
    /// Xáo Fisher-Yates trên một BẢN SAO.
    ///
    /// Bản sao là bắt buộc: xáo tại chỗ sẽ làm hỏng thứ tự của danh sách bên gọi truyền vào —
    /// mà đó có thể là chính ICollection Questions của một thực thể EF đang được theo dõi.
    /// </summary>
    private static List<Question> XaoTron(IReadOnlyList<Question> nguon, Random random)
    {
        var ds = nguon.ToList();
        for (var i = ds.Count - 1; i > 0; i--)
        {
            var j = random.Next(i + 1);
            (ds[i], ds[j]) = (ds[j], ds[i]);
        }
        return ds;
    }

    /// <summary>
    /// Nhận xét sau bài thi thử, dựa trên điểm và việc có kịp giờ hay không.
    ///
    /// Tách riêng "sai vì không biết" và "sai vì không kịp": hai nguyên nhân này cần hai cách
    /// khắc phục hoàn toàn khác nhau, mà nhìn con số điểm thì không phân biệt được. Đây chính
    /// là thứ một bài quiz thường không nói được, và là giá trị riêng của chế độ thi thử.
    /// </summary>
    public static string BuildVerdict(int scorePercent, int answeredCount, int totalCount, bool ranOutOfTime)
    {
        var boTrong = totalCount - answeredCount;

        if (ranOutOfTime && boTrong > 0)
            return $"Hết giờ khi còn {boTrong} câu chưa làm. Vấn đề của bạn lúc này là TỐC ĐỘ chứ chưa hẳn là kiến thức — "
                 + $"thử bấm giờ từng câu khi ôn, và bỏ qua câu khó để quay lại sau.";

        if (scorePercent >= 80)
            return "Kết quả tốt. Với phong độ này bạn đã sẵn sàng cho bài thi thật.";

        if (scorePercent >= 50)
            return "Qua được nhưng chưa chắc. Xem phần phân tích theo chủ đề bên dưới để biết nên ôn lại chỗ nào trước.";

        return "Còn hổng nhiều. Nên quay lại đọc tài liệu theo kế hoạch học tập thay vì luyện thêm đề ngay lúc này.";
    }
}
