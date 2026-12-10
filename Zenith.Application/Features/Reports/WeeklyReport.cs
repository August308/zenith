using System.Globalization;
using System.Text.Json;
using Zenith.Application.Features.Dashboard;

namespace Zenith.Application.Features.Reports;

/// <summary>
/// 🆕 (2026-10-21, đợt 26) BÁO CÁO TIẾN BỘ TUẦN — phần TÍNH TOÁN, thuần (không I/O).
///
/// ━━ VÌ SAO ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
/// Các trang hiện có trả lời "bây giờ tôi thế nào" (Tổng quan, Điểm yếu). Không trang nào trả lời
/// "tuần này tôi đã làm được gì và có khá lên không" — câu mà sinh viên tự hỏi, và cũng là câu giảng
/// viên hỏi khi theo dõi lớp. Báo cáo tuần gom đúng câu đó vào một trang in/lưu PDF được.
///
/// ━━ NGUỒN SỐ LIỆU — TẤT CẢ ĐỀU LÀ DỮ LIỆU THẬT ĐÃ CÓ ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
///   • Ngày học, thẻ đã ôn, câu hỏi AI, tài liệu tải lên: nhật ký UserActivityLog (cùng danh sách
///     trắng StudyStreak.StudyActionPrefixes mà chuỗi ngày dùng — hai nơi đếm "ngày học" phải khớp).
///   • Quiz: bảng QuizAttempt.
///   • Chủ đề tiến/lùi: hai mốc điểm chủ đề (ảnh chụp WeaknessSnapshot trước tuần, và cuối tuần /
///     báo cáo điểm yếu hiện tại) — handler lo việc lấy đúng hai mốc cùng thang đo.
/// Không có con số nào do AI đoán; mọi câu "điểm sáng" và "việc nên làm" sinh bằng luật cố định bên
/// dưới, nên cùng dữ liệu luôn ra cùng câu và kiểm được bằng test.
///
/// ━━ TUẦN ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
/// Thứ Hai 00:00 → Chủ nhật 23:59 theo GIỜ VIỆT NAM (cách lịch học ở Việt Nam đếm tuần). Mọi mốc
/// UTC trong dữ liệu được đổi sang giờ Việt Nam trước khi xếp vào ngày — dùng UTC thì việc học lúc
/// 6 giờ sáng thứ Hai sẽ rơi sang Chủ nhật tuần trước.
/// </summary>
public static class WeeklyReport
{
    public const int MaxWeeksBack = 12;          // xem lại tối đa 12 tuần — đủ một học kỳ
    public const int SecondsPerReview = 10;      // thời gian ước tính cho MỘT lượt ôn thẻ
    public const int SecondsPerChat = 45;        // … cho MỘT câu hỏi AI (gõ câu + đọc trả lời)
    public const int MaxSecondsPerAttempt = 2 * 3600;   // một bài để quên mở cả đêm không được tính thành 9 giờ học
    public const double TopicMoveThreshold = 3;  // đổi dưới 3 điểm % coi là đứng yên (nhiễu)
    public const double WeakTopicThreshold = 60;
    public const int MaxTopicRows = 3;
    public const int MaxHighlights = 4;
    public const int MaxNextSteps = 4;

    // ── Đầu vào ───────────────────────────────────────────────────────────────────────────────

    /// <summary>Một dòng nhật ký hoạt động (mốc UTC như lưu trong cơ sở dữ liệu).</summary>
    public sealed record Event(DateTime TimestampUtc, string Action, string? MetadataJson);

    /// <summary>Một lượt làm quiz.</summary>
    public sealed record Attempt(DateTime CompletedAtUtc, Guid QuizId, string QuizTitle, int Score, int Correct, int Total, int Seconds);

    /// <param name="WeekStartVn">Thứ Hai 00:00 (giờ Việt Nam) của tuần cần báo cáo.</param>
    /// <param name="Events">Nhật ký của TUẦN NÀY và TUẦN TRƯỚC (để so sánh); ngoài khoảng đó bị bỏ qua.</param>
    /// <param name="Attempts">Lượt làm quiz, cùng quy ước khoảng thời gian.</param>
    /// <param name="TopicsBefore">Điểm chủ đề TRƯỚC tuần (null = chưa có mốc so được).</param>
    /// <param name="TopicsNow">Điểm chủ đề CUỐI tuần (null = chưa có).</param>
    /// <param name="DueNext7Days">Số thẻ đến hạn trong 7 ngày tới (chỉ có nghĩa với tuần hiện tại).</param>
    /// <param name="CurrentStreak">Chuỗi ngày học hiện tại (chỉ có nghĩa với tuần hiện tại).</param>
    /// <param name="NowVn">Bây giờ, giờ Việt Nam — để đánh dấu các ngày CHƯA tới của tuần hiện tại.</param>
    public sealed record Input(
        DateTime WeekStartVn,
        IReadOnlyList<Event> Events,
        IReadOnlyList<Attempt> Attempts,
        IReadOnlyDictionary<string, double>? TopicsBefore,
        IReadOnlyDictionary<string, double>? TopicsNow,
        int DueNext7Days,
        int CurrentStreak,
        DateTime NowVn);

    // ── Đầu ra ────────────────────────────────────────────────────────────────────────────────

    /// <summary>Một cột của biểu đồ 7 ngày. <see cref="Level"/> 0–4 cùng thang với bản đồ nhiệt Tổng quan.</summary>
    public sealed record Day(DateTime DateVn, string Label, int Count, int Level, bool IsFuture);

    /// <summary>Một con số tuần này so với tuần trước.</summary>
    public sealed record Compare(double Now, double Before)
    {
        public double Delta => Now - Before;
    }

    public sealed record TopicMove(string Topic, double Before, double Now)
    {
        public double Delta => Now - Before;
    }

    public sealed record WeakTopic(string Topic, double Percent);

    public enum StepKind { Topic, Flashcards, Schedule, Quiz }

    /// <summary>Một việc nên làm. <see cref="Topic"/> có giá trị khi <see cref="Kind"/> = Topic (để view gắn nút "Luyện ngay").</summary>
    public sealed record NextStep(StepKind Kind, string Text, string? Topic);

    public sealed record Report(
        DateTime WeekStartVn,
        DateTime WeekEndVn,
        bool IsCurrentWeek,
        IReadOnlyList<Day> Days,
        Compare ActiveDays,
        Compare Quizzes,
        double? AvgScoreNow,
        double? AvgScoreBefore,
        int QuestionsAnswered,
        int CorrectAnswers,
        Compare Reviews,
        double? RetentionPercent,
        Compare Chats,
        int Uploads,
        Compare Minutes,
        IReadOnlyList<Attempt> AttemptsThisWeek,
        bool HasTopicHistory,
        IReadOnlyList<TopicMove> Improved,
        IReadOnlyList<TopicMove> Declined,
        IReadOnlyList<WeakTopic> Weakest,
        IReadOnlyList<string> Highlights,
        IReadOnlyList<NextStep> NextSteps,
        int DueNext7Days,
        int CurrentStreak)
    {
        /// <summary>Tuần không có hoạt động học nào — trang hiện lời mời thay cho một loạt số 0.</summary>
        public bool IsEmpty => ActiveDays.Now == 0 && Quizzes.Now == 0;
    }

    // ── Mốc tuần ──────────────────────────────────────────────────────────────────────────────

    /// <summary>Thứ Hai 00:00 của tuần chứa <paramref name="vn"/>.</summary>
    public static DateTime StartOfWeek(DateTime vn)
    {
        var ngay = vn.Date;
        var luiVe = ((int)ngay.DayOfWeek + 6) % 7;      // Thứ Hai = 0 … Chủ nhật = 6
        return ngay.AddDays(-luiVe);
    }

    /// <summary>Thứ Hai của tuần lùi <paramref name="weeksBack"/> tuần so với tuần hiện tại (kẹp 0…MaxWeeksBack).</summary>
    public static DateTime WeekStartFor(DateTime nowVn, int weeksBack)
        => StartOfWeek(nowVn).AddDays(-7 * ClampWeeksBack(weeksBack));

    public static int ClampWeeksBack(int weeksBack) => Math.Clamp(weeksBack, 0, MaxWeeksBack);

    /// <summary>"13/10 – 19/10/2026"; khác năm thì ghi năm ở cả hai đầu.</summary>
    public static string RangeLabel(DateTime weekStartVn)
    {
        var cuoi = weekStartVn.AddDays(6);
        var vi = CultureInfo.InvariantCulture;
        return weekStartVn.Year == cuoi.Year
            ? $"{weekStartVn.ToString("dd/MM", vi)} – {cuoi.ToString("dd/MM/yyyy", vi)}"
            : $"{weekStartVn.ToString("dd/MM/yyyy", vi)} – {cuoi.ToString("dd/MM/yyyy", vi)}";
    }

    private static readonly string[] NhanThu = { "T2", "T3", "T4", "T5", "T6", "T7", "CN" };

    // ── Dựng báo cáo ──────────────────────────────────────────────────────────────────────────

    public static Report Build(Input input)
    {
        var batDau = input.WeekStartVn.Date;
        var ketThuc = batDau.AddDays(7);
        var batDauTruoc = batDau.AddDays(-7);
        var homNay = input.NowVn.Date;
        var laTuanNay = homNay >= batDau && homNay < ketThuc;

        // Đổi sang giờ Việt Nam MỘT lần, rồi chia hai tuần.
        var suKien = (input.Events ?? Array.Empty<Event>())
            .Where(e => !string.IsNullOrEmpty(e.Action))
            .Select(e => (Vn: Zenith.Application.Common.VietnamTime.FromUtc(e.TimestampUtc), e.Action, e.MetadataJson))
            .ToList();
        var baiLam = (input.Attempts ?? Array.Empty<Attempt>())
            .Select(a => (Vn: Zenith.Application.Common.VietnamTime.FromUtc(a.CompletedAtUtc), A: a))
            .ToList();

        var tuanNay = Dem(suKien.Where(e => e.Vn >= batDau && e.Vn < ketThuc).Select(e => (e.Vn, e.Action, e.MetadataJson)),
                          baiLam.Where(b => b.Vn >= batDau && b.Vn < ketThuc).Select(b => b.A));
        var tuanTruoc = Dem(suKien.Where(e => e.Vn >= batDauTruoc && e.Vn < batDau).Select(e => (e.Vn, e.Action, e.MetadataJson)),
                            baiLam.Where(b => b.Vn >= batDauTruoc && b.Vn < batDau).Select(b => b.A));

        // Biểu đồ 7 ngày.
        var ngay = Enumerable.Range(0, 7).Select(i =>
        {
            var d = batDau.AddDays(i);
            var so = tuanNay.TheoNgay.TryGetValue(d, out var c) ? c : 0;
            return new Day(d, NhanThu[i], so, StudyStreak.LevelOf(so), laTuanNay && d > homNay);
        }).ToList();

        var cacBai = baiLam.Where(b => b.Vn >= batDau && b.Vn < ketThuc)
            .OrderByDescending(b => b.A.CompletedAtUtc).Select(b => b.A).ToList();

        // Chủ đề.
        var coLichSu = input.TopicsBefore != null && input.TopicsNow != null;
        // 🔧 (đợt 51) Ghép chủ đề hai ảnh chụp qua bộ gom (TopicCanonicalizer.TryPreviousScore), không so khoá nguyên văn:
        // ảnh cũ có thể tách "Truy van SQL" / "Truy vấn SQL" làm hai — so số đã gộp với một mảnh là báo "tiến bộ" bịa.
        var dichChuyen = coLichSu
            ? input.TopicsNow!
                .Select(kv => Zenith.Application.Features.Analysis.TopicCanonicalizer.TryPreviousScore(input.TopicsBefore, kv.Key, out var truoc)
                    ? new TopicMove(kv.Key, Lam1(truoc), Lam1(kv.Value)) : null)
                .Where(t => t is not null).Select(t => t!)
                .ToList()
            : new List<TopicMove>();
        var tienBo = dichChuyen.Where(t => t.Delta >= TopicMoveThreshold)
            .OrderByDescending(t => t.Delta).ThenBy(t => t.Topic, StringComparer.Ordinal).Take(MaxTopicRows).ToList();
        var giam = dichChuyen.Where(t => t.Delta <= -TopicMoveThreshold)
            .OrderBy(t => t.Delta).ThenBy(t => t.Topic, StringComparer.Ordinal).Take(MaxTopicRows).ToList();
        var yeuNhat = (input.TopicsNow ?? new Dictionary<string, double>())
            .Where(kv => kv.Value < WeakTopicThreshold)
            .OrderBy(kv => kv.Value).ThenBy(kv => kv.Key, StringComparer.Ordinal)
            .Take(MaxTopicRows)
            .Select(kv => new WeakTopic(kv.Key, Lam1(kv.Value)))
            .ToList();

        var ngayHoc = new Compare(tuanNay.TheoNgay.Count, tuanTruoc.TheoNgay.Count);
        var soQuiz = new Compare(tuanNay.SoBai, tuanTruoc.SoBai);
        var onThe = new Compare(tuanNay.LuotOn, tuanTruoc.LuotOn);
        var hoiAi = new Compare(tuanNay.CauHoi, tuanTruoc.CauHoi);
        var phut = new Compare(Math.Round(tuanNay.Giay / 60.0), Math.Round(tuanTruoc.Giay / 60.0));
        double? ghiNho = tuanNay.LuotCoDiem > 0 ? Lam1(100.0 * tuanNay.LuotNhoDuoc / tuanNay.LuotCoDiem) : null;
        var dueNext = laTuanNay ? Math.Max(0, input.DueNext7Days) : 0;
        var chuoi = laTuanNay ? Math.Max(0, input.CurrentStreak) : 0;

        var diemSang = DiemSang(ngayHoc, soQuiz, tuanNay.DiemTb, tuanTruoc.DiemTb, tienBo, onThe, ghiNho, chuoi);
        var viecNen = ViecNenLam(yeuNhat, giam, dueNext, ngayHoc, soQuiz, input.TopicsNow, laTuanNay);

        return new Report(
            batDau, batDau.AddDays(6), laTuanNay, ngay,
            ngayHoc, soQuiz, tuanNay.DiemTb, tuanTruoc.DiemTb,
            tuanNay.SoCau, tuanNay.SoDung,
            onThe, ghiNho, hoiAi, tuanNay.TaiLen, phut,
            cacBai, coLichSu, tienBo, giam, yeuNhat,
            diemSang, viecNen, dueNext, chuoi);
    }

    // ── Đếm một tuần ──────────────────────────────────────────────────────────────────────────

    private sealed class Tuan
    {
        public Dictionary<DateTime, int> TheoNgay { get; } = new();   // chỉ ngày có ≥ 1 hoạt động HỌC
        public int SoBai, SoCau, SoDung, LuotOn, LuotCoDiem, LuotNhoDuoc, CauHoi, TaiLen;
        public double Giay;
        public double? DiemTb;
    }

    private static Tuan Dem(IEnumerable<(DateTime Vn, string Action, string? Meta)> suKien, IEnumerable<Attempt> baiLam)
    {
        var t = new Tuan();
        foreach (var (vn, action, meta) in suKien)
        {
            if (!LaHoatDongHoc(action)) continue;
            var d = vn.Date;
            t.TheoNgay[d] = t.TheoNgay.TryGetValue(d, out var c) ? c + 1 : 1;

            if (CoTienTo(action, "ReviewFlashcard"))
            {
                t.LuotOn++;
                // Mức đánh giá FSRS: 1 = Quên, 2 = Khó, 3 = Được, 4 = Dễ. "Khó" vẫn là NHỚ RA được —
                // đúng định nghĩa "nhớ lại thành công" của FSRS, nên tỉ lệ ghi nhớ đếm mức ≥ 2.
                var diem = ParseRating(meta);
                if (diem is >= 1 and <= 4)
                {
                    t.LuotCoDiem++;
                    if (diem >= 2) t.LuotNhoDuoc++;
                }
            }
            else if (CoTienTo(action, "RagChat")) t.CauHoi++;
            else if (CoTienTo(action, "UploadDoc")) t.TaiLen++;
        }

        var ds = baiLam.ToList();
        t.SoBai = ds.Count;
        t.SoCau = ds.Sum(a => Math.Max(0, a.Total));
        t.SoDung = ds.Sum(a => Math.Clamp(a.Correct, 0, Math.Max(0, a.Total)));
        t.DiemTb = ds.Count > 0 ? Lam1(ds.Average(a => Math.Clamp(a.Score, 0, 100))) : null;
        t.Giay = ds.Sum(a => Math.Clamp(a.Seconds, 0, MaxSecondsPerAttempt))
               + t.LuotOn * (double)SecondsPerReview
               + t.CauHoi * (double)SecondsPerChat;
        return t;
    }

    private static bool LaHoatDongHoc(string action)
        => StudyStreak.StudyActionPrefixes.Any(p => action.StartsWith(p, StringComparison.Ordinal));

    private static bool CoTienTo(string action, string tienTo) => action.StartsWith(tienTo, StringComparison.Ordinal);

    /// <summary>Đọc "rating" từ metadata JSON của một lượt ôn thẻ. Hỏng / thiếu ⇒ null, không ném.</summary>
    public static int? ParseRating(string? metadataJson)
    {
        if (string.IsNullOrWhiteSpace(metadataJson)) return null;
        try
        {
            using var doc = JsonDocument.Parse(metadataJson);
            if (doc.RootElement.ValueKind != JsonValueKind.Object) return null;
            if (!doc.RootElement.TryGetProperty("rating", out var r)) return null;
            return r.ValueKind == JsonValueKind.Number && r.TryGetInt32(out var so) ? so : null;
        }
        catch (JsonException) { return null; }
    }

    private static double Lam1(double v) => Math.Round(v, 1, MidpointRounding.AwayFromZero);

    private static string So(double v) => Math.Round(v, MidpointRounding.AwayFromZero).ToString("0", CultureInfo.InvariantCulture);

    // ── Câu chữ ───────────────────────────────────────────────────────────────────────────────

    private static List<string> DiemSang(Compare ngayHoc, Compare soQuiz, double? diemNay, double? diemTruoc,
        IReadOnlyList<TopicMove> tienBo, Compare onThe, double? ghiNho, int chuoi)
    {
        var ds = new List<string>();

        if (ngayHoc.Now >= 5)
            ds.Add($"Học đều {So(ngayHoc.Now)}/7 ngày" + (ngayHoc.Delta > 0 ? $", nhiều hơn tuần trước {So(ngayHoc.Delta)} ngày." : "."));
        else if (ngayHoc.Delta >= 2)
            ds.Add($"Số ngày học tăng từ {So(ngayHoc.Before)} lên {So(ngayHoc.Now)}.");

        if (diemNay is { } nay && diemTruoc is { } truoc && nay - truoc >= 5)
            ds.Add($"Điểm quiz trung bình tăng {So(nay - truoc)} điểm ({So(truoc)} → {So(nay)}).");
        else if (diemNay is >= 80 && soQuiz.Now >= 2)
            ds.Add($"Điểm quiz trung bình {So(diemNay.Value)} qua {So(soQuiz.Now)} bài — rất vững.");

        if (tienBo.Count > 0)
            ds.Add($"Tiến bộ rõ nhất: “{tienBo[0].Topic}” ({So(tienBo[0].Before)}% → {So(tienBo[0].Now)}%).");

        if (onThe.Now >= 30)
            ds.Add($"Ôn {So(onThe.Now)} lượt thẻ ghi nhớ" + (ghiNho is { } r ? $", nhớ được {So(r)}%." : "."));

        if (chuoi >= 7)
            ds.Add($"Chuỗi {chuoi} ngày học liên tiếp — giữ nhịp nhé!");

        return ds.Take(MaxHighlights).ToList();
    }

    private static List<NextStep> ViecNenLam(IReadOnlyList<WeakTopic> yeuNhat, IReadOnlyList<TopicMove> giam,
        int dueNext, Compare ngayHoc, Compare soQuiz, IReadOnlyDictionary<string, double>? topicsNow, bool laTuanNay)
    {
        var ds = new List<NextStep>();
        var daNeu = new HashSet<string>(StringComparer.Ordinal);

        foreach (var y in yeuNhat.Take(2))
        {
            ds.Add(new NextStep(StepKind.Topic, $"Ôn lại “{y.Topic}” — hiện mới đạt {So(y.Percent)}%.", y.Topic));
            daNeu.Add(y.Topic);
        }

        var tut = giam.FirstOrDefault(g => !daNeu.Contains(g.Topic));
        if (tut != null)
            ds.Add(new NextStep(StepKind.Topic,
                $"“{tut.Topic}” giảm {So(-tut.Delta)} điểm so với đầu tuần — làm một quiz ngắn để kiểm tra lại.", tut.Topic));

        if (laTuanNay && dueNext > 0)
            ds.Add(new NextStep(StepKind.Flashcards,
                $"{dueNext} thẻ đến hạn trong 7 ngày tới — khoảng {(int)Math.Ceiling(dueNext / 7.0)} thẻ mỗi ngày là vừa.", null));

        if (ngayHoc.Now < 3)
            ds.Add(new NextStep(StepKind.Schedule, "Đặt lịch học ít nhất 3 buổi cho tuần tới — học rải đều nhớ lâu hơn dồn một buổi.", null));

        if (soQuiz.Now == 0 && (topicsNow == null || topicsNow.Count == 0))
            ds.Add(new NextStep(StepKind.Quiz, "Làm một quiz ngắn để Zenith đo được bạn đang vững chủ đề nào.", null));

        return ds.Take(MaxNextSteps).ToList();
    }
}
