namespace Zenith.Application.Features.Demo;

/// <summary>
/// 🆕 (2026-09-15, đợt 14) KỊCH BẢN DỮ LIỆU DEMO.
///
/// ━━ VÌ SAO CẦN ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
/// Mọi tính năng thú vị nhất của Zenith — bản đồ nhiệt chuỗi ngày, phân tích điểm yếu, xu
/// hướng theo tuần, huy hiệu, lịch ôn — đều cần MỘT LỊCH SỬ. Trên một tài khoản vừa tạo thì
/// tất cả hiện ra rỗng, và người xem (hội đồng chấm, hay bất kỳ ai thử sản phẩm) kết luận là
/// sản phẩm không có gì. Dựng tay ba mươi ngày lịch sử ngay trước buổi bảo vệ là chuyện không
/// thể làm được.
///
/// ━━ VÌ SAO TÁCH PHẦN NÀY RA KHỎI BỘ GIEO DỮ LIỆU ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
/// Lớp này KHÔNG chạm cơ sở dữ liệu: nó chỉ mô tả "ngày nào học, làm bài gì, được bao nhiêu
/// điểm". Nhờ vậy kịch bản kiểm chứng được bằng test — mà kịch bản mới là chỗ dễ sai: một
/// chuỗi ngày bị đứt, một chủ đề "yếu" lại có điểm cao, hay toàn bộ lịch sử rơi vào tương lai
/// đều là những lỗi chỉ lộ ra trên màn hình lúc đang demo, đúng lúc không sửa được.
///
/// ━━ TÍNH TÁI LẬP ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
/// Dùng Random CÓ HẠT GIỐNG cố định: hai lần gieo cho ra cùng một bộ số. Demo mà mỗi lần chạy
/// lại ra một hình khác thì không tập dượt trước được, và không so sánh được khi có lỗi.
/// </summary>
public static class DemoPlan
{
    /// <summary>Số ngày lịch sử dựng ngược từ hôm nay. 30 vừa đủ để bản đồ nhiệt có hình thù.</summary>
    public const int Days = 30;

    /// <summary>Hạt giống cố định — xem chú thích lớp về tính tái lập.</summary>
    public const int Seed = 20260915;

    /// <summary>Nhãn gắn vào MỌI thứ do bộ gieo tạo ra, để dọn lại được sạch sẽ sau khi demo xong.</summary>
    public const string Marker = "[DEMO]";

    /// <summary>Chủ đề của môn học mẫu, kèm mức thành thạo mong muốn (% đúng).</summary>
    /// <param name="Mastery">Càng thấp càng "yếu" — quyết định điểm của các lượt làm bài.</param>
    public sealed record Topic(string Name, int Mastery);

    /// <summary>
    /// Bộ chủ đề mẫu: cố ý có ba mức rõ rệt (yếu / trung bình / tốt) để trang Phân tích hiện
    /// ra đủ ba màu. Mọi chủ đề đều khá thì biểu đồ điểm yếu trông như bị hỏng.
    /// </summary>
    public static readonly IReadOnlyList<Topic> Topics = new[]
    {
        new Topic("Chuẩn hoá dữ liệu", 42),
        new Topic("Khoá chính và khoá ngoại", 58),
        new Topic("Truy vấn lồng nhau", 64),
        new Topic("Chỉ mục và hiệu năng", 78),
        new Topic("Giao dịch và khoá", 88)
    };

    /// <summary>Một ngày trong kịch bản.</summary>
    /// <param name="DayOffset">Số ngày TRƯỚC hôm nay (0 = hôm nay).</param>
    /// <param name="Studied">Ngày này có học không — ngày nghỉ tạo ra chỗ đứt cho chuỗi ngày.</param>
    /// <param name="Actions">Số hoạt động ghi vào nhật ký (quyết định độ đậm của ô trên bản đồ nhiệt).</param>
    public sealed record Day(int DayOffset, bool Studied, int Actions);

    /// <summary>Một lượt làm bài trong kịch bản.</summary>
    public sealed record Attempt(int DayOffset, string Topic, int Score, int TotalCount, int TimeTakenSeconds);

    /// <summary>
    /// Dựng lịch hoạt động 30 ngày.
    ///
    /// Hình dạng cố ý: một khoảng NGHỈ hai ngày ở gần (6–7 ngày trước), trước đó là một mạch
    /// học dài không đứt. Nhờ vậy "chuỗi hiện tại" (đúng 6) NGẮN HƠN HẲN "chuỗi dài nhất" (từ 13 trở lên) — nếu
    /// hai con số bằng nhau thì người xem không hiểu chúng khác gì nhau, mà đó lại đúng là thứ
    /// bản đồ nhiệt muốn kể: bạn từng làm được dài hơn thế này.
    /// </summary>
    public static List<Day> BuildDays()
    {
        var rnd = new Random(Seed);
        var ds = new List<Day>();
        for (var i = Days - 1; i >= 0; i--)
        {
            // Nghỉ 6–7 ngày trước ⇒ chuỗi hiện tại đúng 6 ngày. Mạch dài nằm ở quãng 8–20 ngày
            // trước và KHÔNG có ngày nghỉ ngẫu nhiên nào chen vào ⇒ chuỗi dài nhất ÍT NHẤT 13 ngày
            // (dài hơn nếu phần xa cũng liền mạch — càng tốt, miễn là không bao giờ ngắn hơn 6).
            // Ngẫu nhiên chỉ được phép ở phần xa hơn 20 ngày, nơi nó chỉ làm bản đồ nhiệt trông
            // tự nhiên hơn chứ không đụng tới hai con số mà người xem sẽ đọc.
            var nghi = (i >= 6 && i <= 7) || (i > 20 && rnd.Next(100) < 30);
            var soViec = nghi ? 0 : 1 + rnd.Next(4);
            ds.Add(new Day(i, !nghi, soViec));
        }
        return ds;
    }

    /// <summary>
    /// Dựng các lượt làm bài, mỗi ngày học nhiều nhất một lượt.
    ///
    /// Điểm bám quanh mức thành thạo của chủ đề và TĂNG DẦN theo thời gian (càng gần hôm nay
    /// càng khá hơn) — nhờ vậy biểu đồ xu hướng đi lên, thứ mà một dãy số ngẫu nhiên thuần
    /// không bao giờ cho được.
    /// </summary>
    public static List<Attempt> BuildAttempts(IReadOnlyList<Day> days)
    {
        var rnd = new Random(Seed + 1);
        var ra = new List<Attempt>();
        var soCau = 10;
        var idx = 0;

        foreach (var d in days.Where(x => x.Studied))
        {
            // Hai phần ba số ngày học có làm bài; số còn lại chỉ đọc tài liệu / ôn thẻ.
            if (rnd.Next(3) == 0) { idx++; continue; }

            var cd = Topics[idx % Topics.Count];
            // Tiến bộ: ngày càng gần hôm nay (DayOffset nhỏ) thì cộng thêm càng nhiều, tối đa +12.
            var tienBo = (int)Math.Round(12.0 * (Days - d.DayOffset) / Days);
            var diem = Math.Clamp(cd.Mastery + tienBo + rnd.Next(-8, 9), 10, 100);

            // Điểm phải chia hết cho (100 / số câu) thì số câu đúng mới là số nguyên — lệch chỗ
            // này sẽ ra những lượt kiểu "7.3/10 câu đúng" trên trang Kết quả.
            diem = diem / (100 / soCau) * (100 / soCau);

            ra.Add(new Attempt(d.DayOffset, cd.Name, diem, soCau, 180 + rnd.Next(240)));
            idx++;
        }
        return ra;
    }

    /// <summary>
    /// XP tích luỹ tương ứng với kịch bản. Giữ công thức đơn giản và ĐỘC LẬP với XpRules thật:
    /// đây là dữ liệu trình diễn, không phải một lần tính điểm thật — nối vào luật XP thật sẽ
    /// khiến mỗi lần chỉnh luật là một lần đổi dữ liệu demo mà không ai chủ ý.
    /// </summary>
    public static int XpFor(IReadOnlyList<Attempt> attempts, IReadOnlyList<Day> days)
        => attempts.Sum(a => 10 + a.Score / 10) + days.Count(d => d.Studied) * 5;
}
