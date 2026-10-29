namespace Zenith.Application.Features.Dashboard;

/// <summary>
/// 🆕 (2026-09-07, đợt 7) BẢN ĐỒ NHIỆT HOẠT ĐỘNG HỌC VÀ CHUỖI NGÀY LIÊN TIẾP.
///
/// ━━ VÌ SAO ĐÁNG LÀM ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
/// Toàn bộ nền tảng sư phạm của Zenith là ÔN NGẮT QUÃNG (FSRS): kiến thức được giữ lại nhờ
/// gặp lại đúng lúc sắp quên, chứ không nhờ học dồn. Nhưng cho tới nay giao diện KHÔNG hề đo
/// điều quan trọng nhất của cách học đó — tính ĐỀU ĐẶN. Bảng điều khiển hiện XP, cấp độ,
/// điểm bài gần nhất; cả ba đều đo THÀNH TÍCH, không đo THÓI QUEN. Một người học dồn 6 tiếng
/// mỗi chủ nhật và một người học 25 phút mỗi ngày sẽ hiện ra giống hệt nhau, trong khi FSRS
/// nói rằng người thứ hai nhớ được nhiều hơn hẳn.
///
/// Dữ liệu để đo điều đó ĐÃ CÓ SẴN từ đầu dự án: mỗi lượt chat, mỗi lần ôn thẻ, mỗi bài nộp
/// đều ghi một dòng vào <c>UserActivityLog</c>. Tới nay bảng ấy chỉ được dùng để tìm "khung
/// giờ học tốt nhất" và đếm hoạt động 7 ngày cho WeaknessEngine. Lớp này biến nó thành thứ
/// người học nhìn thấy.
///
/// ━━ MỘT "NGÀY" LÀ NGÀY VIỆT NAM, KHÔNG PHẢI NGÀY UTC ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
/// Đây KHÔNG phải chi tiết vụn vặt — nó quyết định con số chuỗi ngày có đúng hay không. Một
/// sinh viên học lúc 23h30 giờ Việt Nam để lại dấu thời gian UTC là 16h30 CÙNG ngày, nên
/// nhóm theo ngày UTC vẫn ra đúng. Nhưng người học lúc 6h sáng giờ Việt Nam để lại dấu UTC
/// 23h00 của NGÀY HÔM TRƯỚC. Nhóm theo UTC thì buổi học sáng thứ Ba bị tính vào thứ Hai —
/// và với người quen dậy sớm ôn bài, MỌI ngày đều bị đẩy lùi một ô, chuỗi ngày vẫn liền nên
/// không ai nghi ngờ, nhưng bản đồ nhiệt thì lệch hẳn một cột so với thực tế họ nhớ.
///
/// Vì vậy hàm này nhận ngày ĐÃ QUY ĐỔI (xem <see cref="Common.VietnamTime"/>) và không tự
/// đụng tới múi giờ. Việc quy đổi nằm ở tầng đọc dữ liệu, nơi biết mình đang nói chuyện với
/// cơ sở dữ liệu nào.
///
/// ━━ ĐỊNH NGHĨA CHUỖI: HÔM NAY CHƯA HỌC KHÔNG PHẢI LÀ ĐỨT ━━━━━━━━━━━━━━━━━━━━━━━━━━
/// Nếu tính chuỗi bắt buộc kết thúc ở HÔM NAY thì mỗi sáng thức dậy mọi người đều thấy chuỗi
/// về 0 cho tới khi học buổi đầu tiên. Điều đó vừa sai (ngày chưa kết thúc) vừa phản tác
/// dụng: thứ đáng lẽ tạo động lực lại thành thứ nhắc người ta rằng họ vừa mất tất cả.
///
/// Nên: chuỗi được tính từ HÔM NAY nếu hôm nay đã có hoạt động, ngược lại tính từ HÔM QUA và
/// gắn cờ <see cref="StreakSnapshot.AtRisk"/>. Cờ đó là thứ giao diện dùng để nói "học hôm
/// nay để giữ chuỗi" — một lời nhắc đúng lúc, thay vì một con số 0 gây hoang mang.
///
/// ━━ LỚP THUẦN ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
/// Không I/O, không DateTime.UtcNow ngầm — "hôm nay" truyền vào từ ngoài, đúng quy ước chung
/// của mọi hàm thuần trong dự án, để test tái lập được 100%.
/// </summary>
public static class StudyStreak
{
    /// <summary>
    /// Số tuần hiển thị trên bản đồ nhiệt.
    ///
    /// 18 tuần ≈ một học kỳ. Chọn theo đơn vị thời gian mà sinh viên thực sự sống trong đó,
    /// chứ không phải "một năm" như bản đồ nhiệt của GitHub: một năm với 53 cột thì mỗi ô
    /// chỉ còn vài điểm ảnh trên màn hình điện thoại, và quãng thời gian đó cũng dài hơn
    /// một môn học nên không nói lên điều gì về môn đang học.
    /// </summary>
    public const int Weeks = 18;

    /// <summary>
    /// Ngưỡng quy số lượt hoạt động trong ngày thành 4 mức đậm nhạt.
    ///
    /// ━━ VÌ SAO NGƯỠNG CỐ ĐỊNH, KHÔNG PHẢI TỨ PHÂN VỊ ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
    /// GitHub chia mức theo tứ phân vị của chính người dùng, tức thang tự co giãn. Cách đó
    /// hỏng ở đúng nhóm người dùng của Zenith: một sinh viên mới dùng có ba ngày hoạt động,
    /// mỗi ngày một lượt, sẽ thấy ô ĐẬM NHẤT ở cả ba ngày — bản đồ nói "bạn học rất nhiều"
    /// trong khi họ mới chỉ chạm vào ứng dụng. Thang tự co giãn cũng khiến hai tuần không so
    /// sánh được với nhau, vì mức đậm hôm nay phụ thuộc vào những gì xảy ra tháng sau.
    ///
    /// Ngưỡng cố định thì một ô đậm hôm nay và một ô đậm tháng trước nói cùng một điều. Các
    /// mốc 2/5/10 chọn theo nhịp dùng thật: một lượt là "có ghé qua", 3-5 là một buổi ôn thẻ
    /// tử tế, trên 10 là một buổi học nghiêm túc (một bài quiz 10 câu đã ghi hơn 10 dòng).
    /// </summary>
    public static readonly int[] LevelThresholds = { 2, 5, 10 };

    /// <summary>
    /// 🔧 (2026-09-07) Những hành động ĐƯỢC TÍNH là "học".
    ///
    /// ━━ VÌ SAO PHẢI LỌC ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
    /// Bảng UserActivityLog ghi cả "Login", "Register" và "UpdateProfile". Nếu đếm hết thì
    /// MỞ ỨNG DỤNG RA LÀ ĐỦ GIỮ CHUỖI — người dùng đăng nhập xem điểm rồi tắt máy vẫn được
    /// tính một ngày học. Con số khi đó không còn đo điều nó nói là đang đo, và tệ hơn: nó
    /// không thể mất được, nên cũng không tạo ra động lực nào.
    ///
    /// Dùng DANH SÁCH TRẮNG chứ không phải danh sách đen: mọi loại nhật ký thêm vào sau này
    /// sẽ mặc định KHÔNG được tính, và người thêm phải chủ động quyết định. Danh sách đen thì
    /// mặc định ngược lại — mọi thứ mới đều lọt vào và không ai nhận ra.
    ///
    /// Đây là hằng số của tầng Ứng dụng chứ không nằm trong repository, để nó ở cạnh phần
    /// giải thích ý nghĩa; repository chỉ nhận danh sách và dịch thành mệnh đề WHERE.
    /// </summary>
    public static readonly IReadOnlyList<string> StudyActionPrefixes = new[]
    {
        "RagChat",              // hỏi bài với tài liệu
        "SubmitQuiz",           // nộp bài
        "MockExam",             // làm đề thi thử
        "ReviewFlashcard",      // ôn thẻ — hành vi cốt lõi của ôn ngắt quãng
        "GenerateQuiz",
        "GenerateFlashcards",
        "TargetedQuiz",
        "TargetedFlashcards",
        "RetryQuiz",            // làm lại các câu đã sai
        "MistakeFlashcards",    // biến câu sai thành thẻ
        "SelectionFlashcards",  // tạo thẻ từ đoạn bôi đen trong trình đọc
        "UploadDoc",            // tải tài liệu lên cũng là một bước học thật
        "TutorLesson"           // 🆕 (2026-10-21, đợt 26) nghe gia sư AI giảng một chủ đề
    };

    /// <summary>
    /// Những tiền tố CỐ Ý KHÔNG tính, ghi ra tường minh để lần sau không ai phải đoán xem
    /// chúng bị bỏ sót hay bị loại. <see cref="ActionPrefixCheck"/> ở bộ công cụ kiểm tra
    /// đối chiếu hai danh sách này với mọi lời gọi LogAsync trong mã nguồn.
    ///
    ///   • Login / Register / UpdateProfile — mở ứng dụng, không phải học.
    ///   • DailyChallenge — do DailyDigestJob sinh cho MỌI người dùng mỗi đêm. Tính nó thì
    ///     chuỗi ngày KHÔNG BAO GIỜ ĐỨT ĐƯỢC, kể cả với người không mở ứng dụng lần nào.
    ///     Đây là ca tệ hơn hẳn Login: máy tự ghi, người dùng không làm gì cả.
    ///   • FsrsTraining — FsrsTrainingJob ghi lại kết quả huấn luyện tham số, là hoạt động
    ///     của MÁY trên dữ liệu của người dùng, không phải của người dùng.
    /// </summary>
    public static readonly IReadOnlyList<string> NonStudyActionPrefixes = new[]
    {
        "Login", "Register", "UpdateProfile", "DailyChallenge", "FsrsTraining",
        // 🆕 (2026-10-21, đợt 26) Bấm "Xử lý lại" (đợt 25) là thao tác bảo trì tài liệu, không phải học.
        "ReprocessDoc"
    };

    /// <summary>Một ô trên bản đồ nhiệt.</summary>
    /// <param name="Date">Ngày (giờ Việt Nam), phần giờ luôn là 00:00.</param>
    /// <param name="Count">Số lượt hoạt động trong ngày đó.</param>
    /// <param name="Level">0 = không có gì, 1-4 = bốn mức đậm dần.</param>
    public readonly record struct HeatCell(DateTime Date, int Count, int Level);

    /// <summary>Toàn bộ kết quả tính toán cho phần hiển thị.</summary>
    /// <param name="Cells">Các ô theo thứ tự thời gian tăng dần, bắt đầu từ một ngày THỨ HAI.</param>
    /// <param name="CurrentStreak">Số ngày liên tiếp tính tới hôm nay (hoặc hôm qua — xem AtRisk).</param>
    /// <param name="LongestStreak">Chuỗi dài nhất trong khoảng dữ liệu đưa vào.</param>
    /// <param name="ActiveDays">Số ngày có ít nhất một hoạt động, trong khoảng hiển thị.</param>
    /// <param name="TotalActions">Tổng số lượt hoạt động trong khoảng hiển thị.</param>
    /// <param name="AtRisk">Chuỗi đang sống nhờ hôm qua — hôm nay chưa học gì.</param>
    public sealed record StreakSnapshot(
        IReadOnlyList<HeatCell> Cells,
        int CurrentStreak,
        int LongestStreak,
        int ActiveDays,
        int TotalActions,
        bool AtRisk)
    {
        /// <summary>Số cột (tuần) thực tế của lưới — view dùng để đặt grid-template-columns.</summary>
        public int Columns => Cells.Count == 0 ? 0 : (Cells.Count + 6) / 7;

        /// <summary>
        /// Câu nhắc ngắn hiện cạnh con số chuỗi. Viết bằng số liệu thật của người học chứ
        /// không phải câu động viên chung chung — cùng nguyên tắc với StudyPlanBuilder.Reason.
        /// </summary>
        public string Message => CurrentStreak switch
        {
            0 when ActiveDays == 0 => "Học buổi đầu tiên để bắt đầu chuỗi ngày của bạn.",
            0                      => "Chuỗi đã đứt. Học hôm nay là bắt đầu lại từ ngày 1.",
            _ when AtRisk          => $"Chuỗi {CurrentStreak} ngày đang treo — học hôm nay để giữ.",

            // 🔧 (2026-09-07) `when LongestStreak <= 1` là BẮT BUỘC, không phải trang trí.
            // Không có nó thì nhánh "1" nuốt luôn trường hợp người quay lại sau khi từng có
            // kỷ lục 15 ngày: họ được chào bằng "Ngày đầu tiên" và kỷ lục biến mất khỏi màn
            // hình — đúng khoảnh khắc con số đó có sức thúc đẩy lớn nhất.
            1 when LongestStreak <= 1
                                   => "Ngày đầu tiên. Ngày mai quyết định đây là thói quen hay một lần ghé qua.",
            _ when CurrentStreak >= LongestStreak
                                   => $"{CurrentStreak} ngày liên tiếp — dài nhất từ trước tới nay.",
            _                      => $"{CurrentStreak} ngày liên tiếp. Kỷ lục của bạn là {LongestStreak} ngày."
        };
    }

    /// <summary>Số lượt hoạt động của một ngày (giờ Việt Nam).</summary>
    public readonly record struct DailyCount(DateTime Date, int Count);

    /// <summary>Quy số lượt trong ngày về mức đậm 0-4.</summary>
    public static int LevelOf(int count)
    {
        if (count <= 0) return 0;
        for (var i = 0; i < LevelThresholds.Length; i++)
            if (count <= LevelThresholds[i]) return i + 1;
        return LevelThresholds.Length + 1;
    }

    /// <summary>
    /// Dựng bản đồ nhiệt và các con số chuỗi ngày.
    /// </summary>
    /// <param name="daily">
    /// Số lượt theo từng ngày GIỜ VIỆT NAM. Không cần sắp sẵn, không cần đủ ngày — ngày thiếu
    /// hiểu là 0. Ngày trùng nhau được CỘNG DỒN chứ không ghi đè, vì tầng đọc dữ liệu có thể
    /// gom theo nhiều nguồn khác nhau.
    /// </param>
    /// <param name="todayVn">Hôm nay theo giờ Việt Nam. Phần giờ bị bỏ qua.</param>
    public static StreakSnapshot Build(IReadOnlyList<DailyCount>? daily, DateTime todayVn)
    {
        var today = todayVn.Date;

        var counts = new Dictionary<DateTime, int>();
        foreach (var d in daily ?? Array.Empty<DailyCount>())
        {
            if (d.Count <= 0) continue;
            var key = d.Date.Date;
            counts[key] = counts.TryGetValue(key, out var c) ? c + d.Count : d.Count;
        }

        // ── Lưới: luôn bắt đầu ở một ngày THỨ HAI ─────────────────────────────────────────
        //
        // Vì sao thứ Hai chứ không phải Chủ nhật như GitHub: lịch Việt Nam bắt đầu tuần bằng
        // thứ Hai, và người dùng đối chiếu bản đồ này với lịch trong đầu họ. Lệch một ngày là
        // đủ để mọi phép "tuần trước tôi học hôm nào" cho kết quả sai.
        //
        // ⚠️ DayOfWeek của .NET đánh Chủ nhật = 0, nên KHÔNG dùng thẳng được. Công thức
        // ((int)DayOfWeek + 6) % 7 đưa thứ Hai về 0 và Chủ nhật về 6 — đúng thứ tự Việt Nam.
        var moc = today.AddDays(-(Weeks - 1) * 7);
        var lui = ((int)moc.DayOfWeek + 6) % 7;
        var batDau = moc.AddDays(-lui);

        var cells = new List<HeatCell>((Weeks + 1) * 7);
        for (var d = batDau; d <= today; d = d.AddDays(1))
        {
            var c = counts.TryGetValue(d, out var v) ? v : 0;
            cells.Add(new HeatCell(d, c, LevelOf(c)));
        }

        // ── Chuỗi hiện tại ────────────────────────────────────────────────────────────────
        var coHomNay = counts.ContainsKey(today);
        var neo = coHomNay ? today : today.AddDays(-1);
        var chuoi = DemLui(counts, neo);
        var treo = !coHomNay && chuoi > 0;

        // ── Chuỗi dài nhất, tính trên TOÀN BỘ dữ liệu đưa vào ─────────────────────────────
        // Cố ý không giới hạn trong khoảng hiển thị: kỷ lục là kỷ lục, và cắt nó theo cửa sổ
        // 18 tuần sẽ khiến con số tự giảm dần theo thời gian mà không ai hiểu vì sao.
        var ngay = counts.Keys.OrderBy(x => x).ToList();
        var daiNhat = 0;
        var dangChay = 0;
        DateTime? truoc = null;
        foreach (var d in ngay)
        {
            dangChay = truoc.HasValue && (d - truoc.Value).TotalDays == 1 ? dangChay + 1 : 1;
            if (dangChay > daiNhat) daiNhat = dangChay;
            truoc = d;
        }

        return new StreakSnapshot(
            Cells:         cells,
            CurrentStreak: chuoi,
            LongestStreak: daiNhat,
            ActiveDays:    cells.Count(c => c.Count > 0),
            TotalActions:  cells.Sum(c => c.Count),
            AtRisk:        treo);
    }

    /// <summary>Số ngày liên tiếp có hoạt động, đếm lùi từ <paramref name="neo"/>.</summary>
    private static int DemLui(Dictionary<DateTime, int> counts, DateTime neo)
    {
        var n = 0;
        for (var d = neo; counts.ContainsKey(d); d = d.AddDays(-1)) n++;
        return n;
    }

    /// <summary>
    /// Nhãn tiếng Việt của một ô, hiện khi rê chuột. Gom vào đây thay vì ghép chuỗi trong
    /// view để chỉ có một nơi quyết định cách diễn đạt.
    /// </summary>
    public static string CellTitle(HeatCell cell)
        => cell.Count == 0
            ? $"{cell.Date:dd/MM/yyyy} — không có hoạt động"
            : $"{cell.Date:dd/MM/yyyy} — {cell.Count} lượt học";
}
