using System.Collections.Concurrent;
using System.Diagnostics;
using Zenith.Domain.Enums;

namespace Zenith.Application.Features.Flashcards;

/// <summary>
/// 🆕 (2026-12-11, đợt 53) PHÒNG THỬ NGHIỆM cá nhân hoá FSRS trên NGƯỜI HỌC MÔ PHỎNG.
///
/// ━━ VÌ SAO CẦN ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
/// <see cref="FsrsOptimizer"/> học 21 tham số trí nhớ riêng cho từng người, nhưng chỉ khi người đó có ≥ 120 lần ôn lại
/// cách nhau từ 1 ngày — tức nhiều tuần dùng thật. Ngày 11/12/2026 trên CSDL thật chưa ai vượt quá 2 lần ôn, nên không có
/// cách nào cho thấy cơ chế này chạy bằng dữ liệu thật trước buổi chấm.
///
/// Cách TRUNG THỰC để chứng minh một bộ huấn luyện: cho nó dữ liệu sinh từ một mô hình trí nhớ ĐÃ BIẾT ĐÁP ÁN, rồi xem
/// nó có (1) học ra lịch ôn gần với đáp án khi người học khác trung bình, và (2) TỪ CHỐI khi người học đúng bằng trung
/// bình — không thì nó đang học vẹt. Đây cũng là cách test FsrsOptimizerTests đã làm; lớp này đưa đúng thí nghiệm đó lên
/// trang quản trị để trình bày được.
///
/// ⚠️ KHÔNG ghi gì vào CSDL. Không nạp lịch sử ôn giả cho tài khoản thật nào: số liệu giả lẫn vào dữ liệu người dùng thì
/// mọi thống kê khác (điểm yếu, chuỗi ngày học, giờ học hiệu quả) đều sai theo, và trình bày nó như dữ liệu thật là không
/// trung thực. Trang hiện chữ "mô phỏng" ở mọi chỗ có số liệu của phòng thử nghiệm.
/// </summary>
public static class FsrsLab
{
    public enum LearnerProfile { QuenNhanh = 0, TrungBinh = 1, NhoLau = 2 }

    // Mặc định 60 thẻ × 12 lần (720 lần ôn): thí nghiệm ngày 11/12 cho thấy với 30 × 8 (240 lần — sát ngưỡng 150 của job)
    // gần như không bao giờ đủ chứng cứ để nhận bộ riêng một cách chắc chắn. Vẫn cho chọn 30 × 8 để thấy điều đó.
    public const int MinCards = 10, MaxCards = 60, DefaultCards = 60;
    public const int MinReviewsPerCard = 4, MaxReviewsPerCard = 12, DefaultReviewsPerCard = 12;
    /// <summary>Số lần bấm "Tốt" liên tiếp khi so lịch ôn của một thẻ mới.</summary>
    public const int ScheduleSteps = 5;
    /// <summary>Hạt giống cho các lần mô phỏng khác nhau — cố định để trang, test và báo cáo ra cùng con số.</summary>
    public static readonly ulong[] Seeds = { 12345, 2026, 777, 31337, 99 };
    /// <summary>
    /// 🆕 (đợt 60) Lần mô phỏng mở sẵn trên trang: #2, nơi cả ba hồ sơ cho kết quả THƯỜNG GẶP. Từ khi kéo tham số về người thường, lần #1
    /// (60 × 12) rơi đúng vào số ít lần nhận nhầm người trung bình; vẫn giữ trong danh sách và trang có giải thích khi gặp.
    /// </summary>
    public const int DefaultSeedIndex = 1;
    /// <summary>Mốc ngày để so "còn nhớ bao nhiêu" — một tuần sau lần học đầu.</summary>
    public const int RecallCheckDays = 7;

    public static string ProfileName(LearnerProfile p) => p switch
    {
        LearnerProfile.QuenNhanh => "Quên nhanh",
        LearnerProfile.NhoLau => "Nhớ lâu",
        _ => "Trung bình"
    };

    public static string ProfileDescription(LearnerProfile p) => p switch
    {
        LearnerProfile.QuenNhanh => "Độ bền trí nhớ ban đầu thấp và tăng chậm sau mỗi lần nhớ — quên nhanh hơn hẳn cộng đồng.",
        LearnerProfile.NhoLau => "Độ bền ban đầu cao và tăng nhanh — nhớ lâu hơn hẳn cộng đồng.",
        _ => "Trí nhớ đúng bằng bộ tham số cộng đồng. Bộ huấn luyện đúng phải TỪ CHỐI, không có gì riêng để học."
    };

    /// <summary>Mô hình trí nhớ "thật" của người học mô phỏng — đáp án mà bộ huấn luyện không được nhìn thấy.</summary>
    public static double[] ParametersFor(LearnerProfile p)
    {
        var w = (double[])FsrsScheduler.DefaultParameters.Clone();
        switch (p)
        {
            case LearnerProfile.QuenNhanh:
                // Trùng ThamSoQuenNhanh() trong FsrsOptimizerTests — cùng một người học giả ở test và trên trang.
                w[0] = 0.2; w[1] = 0.6; w[2] = 1.4; w[3] = 6.0;   // độ bền ban đầu thấp
                w[8] = 0.9;                                        // độ bền tăng chậm khi nhớ
                w[9] = 0.35;
                break;
            case LearnerProfile.NhoLau:
                w[0] = 0.5; w[1] = 2.0; w[2] = 4.5; w[3] = 15.0;  // độ bền ban đầu cao (vẫn trong khoảng chặn)
                w[8] = 2.3;                                        // độ bền tăng nhanh khi nhớ
                break;
        }
        return w;
    }

    /// <summary>Kết quả một lần thí nghiệm. Mọi con số đều trên dữ liệu MÔ PHỎNG.</summary>
    public sealed record LabResult(
        LearnerProfile Profile, int Cards, int ReviewsPerCard, ulong Seed, int Reviews,
        FsrsOptimizer.OptimizationResult Result,
        // Log-loss kiểm chứng khi dùng chính đáp án — mức tốt nhất có thể đạt, để thấy bộ học được tới đâu.
        double TrueValidationLoss,
        // Lịch của bộ ỨNG VIÊN bộ tối ưu tìm ra (kể cả khi bị từ chối — để thấy vì sao từ chối là đúng); null khi chưa
        // tới bước huấn luyện. Bộ thực sự được dùng là Result.Parameters (= bộ chung khi từ chối).
        int[] CommunitySchedule, int[]? CandidateSchedule, int[] TrueSchedule,
        // Xác suất còn nhớ một thẻ sau 7 ngày kể từ lần học đầu (bấm "Tốt") — con số dễ hiểu hơn log-loss.
        double CommunityRecall, double? CandidateRecall, double TrueRecall,
        double ElapsedMs);

    private static readonly ConcurrentDictionary<(LearnerProfile, int, int, ulong), LabResult> DaTinh = new();

    /// <summary>
    /// Chạy thí nghiệm. Hàm THUẦN và tất định (cùng đầu vào ⇒ cùng kết quả) nên kết quả được nhớ lại theo tham số: máy
    /// Render gói miễn phí chậm, bấm lần đầu đợi vài giây, các lần sau (kể cả lúc trình bày) trả ngay. Số tổ hợp có hạn
    /// vì đầu vào bị chặn trong khoảng nhỏ, nên bộ nhớ đệm không phình vô hạn.
    /// </summary>
    public static LabResult Run(LearnerProfile profile, int cards = DefaultCards, int reviewsPerCard = DefaultReviewsPerCard, int seedIndex = 0)
    {
        cards = Math.Clamp(cards, MinCards, MaxCards);
        reviewsPerCard = Math.Clamp(reviewsPerCard, MinReviewsPerCard, MaxReviewsPerCard);
        if (!Enum.IsDefined(profile)) profile = LearnerProfile.TrungBinh;
        // Chỉ nhận hạt giống trong danh sách cố định: vừa chặn bộ nhớ đệm phình theo giá trị tuỳ ý trên thanh địa chỉ,
        // vừa để ai mở trang cũng thấy đúng con số trong báo cáo.
        var seed = Seeds[Math.Clamp(seedIndex, 0, Seeds.Length - 1)];
        return DaTinh.GetOrAdd((profile, cards, reviewsPerCard, seed), k => Compute(k.Item1, k.Item2, k.Item3, k.Item4));
    }

    private static LabResult Compute(LearnerProfile profile, int cards, int reviewsPerCard, ulong seed)
    {
        var dongHo = Stopwatch.StartNew();
        var dapAn = ParametersFor(profile);
        var logs = Simulate(dapAn, cards, reviewsPerCard, seed);
        var ketQua = FsrsOptimizer.Optimize(logs);
        var lossDapAn = FsrsOptimizer.Evaluate(logs, dapAn, FsrsOptimizer.SplitPoint(logs)).ValidationLoss;
        dongHo.Stop();
        // 🔧 (đợt 60) Bảng lịch ghi "đang dùng" khi được nhận ⇒ phải là lịch của bộ ĐEM DÙNG (đã học lại trên toàn bộ lịch sử), không
        // phải của bộ ứng viên học từ 80%. Bị từ chối thì vẫn cho xem bộ ứng viên.
        var boHienRa = ketQua.Accepted ? ketQua.Parameters : ketQua.CandidateParameters;
        return new LabResult(profile, cards, reviewsPerCard, seed, logs.Count, ketQua, lossDapAn,
            Schedule(FsrsScheduler.DefaultParameters),
            boHienRa is null ? null : Schedule(boHienRa),
            Schedule(dapAn),
            RecallAfterFirstGood(FsrsScheduler.DefaultParameters),
            boHienRa is null ? null : RecallAfterFirstGood(boHienRa),
            RecallAfterFirstGood(dapAn), dongHo.Elapsed.TotalMilliseconds);
    }

    /// <summary>Xác suất còn nhớ sau <see cref="RecallCheckDays"/> ngày với một thẻ mới học, bấm "Tốt".</summary>
    public static double RecallAfterFirstGood(double[] parameters)
    {
        var goc = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        var o = FsrsScheduler.Review(new FsrsScheduler.CardMemory(0, 0, FsrsState.New, 0, 0), FlashcardRating.Good, null, goc, parameters);
        return FsrsScheduler.Retrievability(RecallCheckDays, o.Stability, parameters);
    }

    /// <summary>
    /// Lịch ôn của MỘT thẻ mới khi người học bấm "Tốt" mọi lần, ôn đúng hẹn: khoảng cách (ngày) sau từng lần ôn.
    /// Đây là chỗ cá nhân hoá chạm tới người học — cùng một thẻ, người quên nhanh được hẹn sớm hơn.
    /// </summary>
    public static int[] Schedule(double[] parameters)
    {
        var goc = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        var nho = new FsrsScheduler.CardMemory(0, 0, FsrsState.New, 0, 0);
        DateTime? truoc = null;
        var luc = goc;
        var ra = new int[ScheduleSteps];
        for (var i = 0; i < ScheduleSteps; i++)
        {
            var o = FsrsScheduler.Review(nho, FlashcardRating.Good, truoc, luc, parameters);
            ra[i] = o.IntervalDays;
            nho = new FsrsScheduler.CardMemory(o.Stability, o.Difficulty, o.State, o.Repetitions, o.Lapses);
            truoc = luc;
            luc = luc.AddDays(Math.Max(1, o.IntervalDays));
        }
        return ra;
    }

    /// <summary>
    /// Sinh lịch sử ôn của một người học có trí nhớ theo đúng <paramref name="trueParams"/>. Người này ôn quanh lịch
    /// hệ thống hẹn (sớm muộn ngẫu nhiên 75%–145% khoảng hẹn, như người thật), nhớ hay quên được rút thăm theo đúng xác
    /// suất mô hình trí nhớ của họ quy định. Cùng thuật toán với SinhLichSu trong FsrsOptimizerTests.
    /// </summary>
    public static List<FsrsOptimizer.ReviewLog> Simulate(double[] trueParams, int cards, int reviewsPerCard, ulong seed)
    {
        var rnd = new Lcg(seed);
        var goc = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        var logs = new List<FsrsOptimizer.ReviewLog>(cards * reviewsPerCard);
        for (var c = 0; c < cards; c++)
        {
            var cardId = new Guid(c + 1, 0, 0, new byte[8]);
            var nho = new FsrsScheduler.CardMemory(0, 0, FsrsState.New, 0, 0);
            DateTime? truoc = null;
            var t = rnd.NextDouble() * 5.0;
            for (var r = 0; r < reviewsPerCard; r++)
            {
                var luc = goc.AddDays(t);
                int diem;
                if (truoc == null) diem = rnd.Pick(new[] { 3, 3, 3, 4, 2 });
                else
                {
                    var p = FsrsScheduler.Retrievability((luc - truoc.Value).TotalDays, nho.Stability, trueParams);
                    diem = rnd.NextDouble() < p ? rnd.Pick(new[] { 2, 3, 3, 4 }) : 1;
                }
                logs.Add(new FsrsOptimizer.ReviewLog(cardId, luc, diem));
                var o = FsrsScheduler.Review(nho, (FlashcardRating)diem, truoc, luc, trueParams);
                nho = new FsrsScheduler.CardMemory(o.Stability, o.Difficulty, o.State, o.Repetitions, o.Lapses);
                truoc = luc;
                t += Math.Max(1.0, o.IntervalDays * (0.75 + rnd.NextDouble() * 0.7));
            }
        }
        return logs.OrderBy(l => l.ReviewedAtUtc).ToList();
    }

    /// <summary>
    /// Bộ sinh số tự viết (không dùng System.Random): .NET từng đổi thuật toán bên trong Random, cùng hạt giống vẫn ra
    /// dãy khác giữa các phiên bản — kết quả trên trang và trong báo cáo sẽ lệch nhau mà không ai biết vì sao.
    /// </summary>
    private sealed class Lcg
    {
        private ulong _s;
        public Lcg(ulong seed) => _s = seed;
        public double NextDouble()
        {
            _s = unchecked(_s * 6364136223846793005UL + 1442695040888963407UL);
            return (_s >> 11) / (double)(1UL << 53);
        }
        public int Pick(int[] choices) => choices[(int)(NextDouble() * choices.Length) % choices.Length];
    }
}
