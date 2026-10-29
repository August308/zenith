using System.Globalization;

namespace Zenith.Application.Features.Reminders;

/// <summary>
/// 🆕 (2026-09-15, đợt 14) LỊCH ÔN NGƯỢC TỪ NGÀY THI.
///
/// ━━ KHÁC GÌ PlanSuggester ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
/// PlanSuggester nhìn từ HÔM NAY tiến về phía trước và đề nghị vài việc nên làm. Lớp này đi
/// NGƯỢC: có một cái mốc cố định (ngày thi) và phải xếp ngần ấy việc vào đúng số ngày còn
/// lại. Hai bài toán khác nhau về bản chất — cái sau phải biết cắt bớt khi không đủ ngày, và
/// phải để dành hai ngày cuối cho việc tổng ôn thay vì nhồi kiến thức mới.
///
/// ━━ THUẬT TOÁN, VÀ VÌ SAO KHÔNG PHỨC TẠP HƠN ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
/// Chia quãng thời gian thành ba chặng:
///   ① Chặng học (khoảng 60% số ngày): mỗi ngày một chủ đề yếu, yếu nhất học trước — học sớm
///      thì còn kịp lặp lại, mà lặp lại mới là thứ làm kiến thức trụ được tới ngày thi.
///   ② Chặng lặp (khoảng 25%): học lại CHÍNH những chủ đề ở chặng ①, theo đúng thứ tự cũ.
///      Đây là giãn cách lặp lại ở quy mô ngày, cùng nguyên lý với FSRS của phần thẻ ghi nhớ.
///   ③ Chặng chốt (hai ngày cuối, hoặc một ngày nếu quá gấp): luyện đề tổng hợp + quét thẻ
///      đến hạn. Không đưa chủ đề mới vào đây: học thứ mới sát ngày thi chủ yếu tạo lo lắng.
/// Không dùng mô hình quên hay tối ưu hoá gì cầu kỳ hơn vì dữ liệu đầu vào chỉ có % đúng theo
/// chủ đề — một thuật toán tinh vi xây trên dữ liệu thô như vậy sẽ chỉ là vẻ ngoài khoa học.
///
/// Toàn bộ là hàm THUẦN, giờ được truyền vào chứ không đọc đồng hồ, nên test được trực tiếp.
/// </summary>
public static class ExamCountdown
{
    /// <summary>Giờ học mặc định khi chưa biết khung giờ hiệu quả của người học.</summary>
    public const int DefaultHour = 20;

    /// <summary>Số buổi tối đa một lịch ôn được sinh ra. Chặn cả hai phía: kỳ thi 3 tháng nữa
    /// mà sinh 90 lời nhắc thì hộp thư nhắc việc thành rác, và người học sẽ tắt hết thông báo.</summary>
    public const int MaxSessions = 14;

    /// <summary>Xa hơn mốc này thì lịch không còn nghĩa lý — nhắc từ 4 tháng trước không ai theo.</summary>
    public const int MaxDaysAhead = 60;

    /// <summary>Dưới ngưỡng % đúng này thì coi là chủ đề yếu (giống PlanSuggester để hai nơi nói cùng một ngôn ngữ).</summary>
    public const int WeakThreshold = 70;

    /// <summary>Một buổi ôn đã xếp được. <paramref name="Phase"/> chỉ để hiển thị nhãn chặng.</summary>
    public sealed record Session(
        DateTime WhenLocal,
        string Title,
        string Kind,
        string Url,
        string Reason,
        string Phase);

    /// <summary>Kết quả xếp lịch: các buổi + lời giải thích ngắn để hiện trên đầu trang.</summary>
    public sealed record Plan(
        List<Session> Sessions,
        int DaysLeft,
        string Summary,
        List<string> Problems);

    /// <summary>
    /// Xếp lịch.
    /// </summary>
    /// <param name="examLocalDate">Ngày thi (giờ Việt Nam). Chỉ lấy phần NGÀY — giờ thi cụ thể
    /// không ảnh hưởng gì tới việc ôn, và nhận cả giờ sẽ làm phép đếm ngày sai một đơn vị.</param>
    /// <param name="nowVn">Thời điểm hiện tại (giờ Việt Nam).</param>
    /// <param name="weakTopics">Thống kê theo chủ đề; lọc yếu ngay bên trong.</param>
    /// <param name="dueCards">Số thẻ ghi nhớ đang đến hạn — quyết định có thêm buổi quét thẻ không.</param>
    /// <param name="quizUrl">Đường dẫn để luyện đề (quiz đã chọn). Null ⇒ buổi luyện đề trỏ về trang quiz chung.</param>
    /// <param name="bestStudyHourVn">Khung giờ người này thường học hiệu quả nhất.</param>
    /// <param name="activeReminders">Số lời nhắc đang chờ — trần của cả hệ thống là ReminderRules.MaxActivePerUser.</param>
    public static Plan Build(
        DateTime examLocalDate,
        DateTime nowVn,
        IReadOnlyList<PlanSuggester.WeakTopic>? weakTopics,
        int dueCards,
        string? quizUrl,
        int? bestStudyHourVn,
        int activeReminders)
    {
        var loi = new List<string>();
        var ngayThi = examLocalDate.Date;
        var homNay = nowVn.Date;
        var conLai = (int)(ngayThi - homNay).TotalDays;

        if (conLai < 0)
        {
            loi.Add("Ngày thi đã qua rồi — hãy chọn một ngày trong tương lai.");
            return new Plan(new List<Session>(), conLai, "", loi);
        }
        if (conLai == 0)
        {
            // Thi hôm nay thì việc duy nhất còn ý nghĩa là quét lại, và nó nên diễn ra NGAY
            // chứ không phải vào khung giờ học quen thuộc buổi tối.
            loi.Add("Thi ngay hôm nay — lịch ôn không còn tác dụng. Hãy quét nhanh phần tóm tắt và nghỉ ngơi.");
            return new Plan(new List<Session>(), 0, "", loi);
        }
        if (conLai > MaxDaysAhead)
            loi.Add($"Còn {conLai} ngày nữa mới thi — còn khá xa. Lịch chỉ xếp tối đa {MaxSessions} buổi ở quãng sát ngày thi; đặt nhắc từ quá sớm thì đến lúc cần bạn đã quen bỏ qua thông báo rồi.");

        var soCho = ReminderRules.MaxActivePerUser - activeReminders;
        if (soCho <= 0)
        {
            loi.Add($"Bạn đang có {activeReminders} lời nhắc chờ (tối đa {ReminderRules.MaxActivePerUser}). Hãy hoàn thành hoặc xoá bớt trước khi xếp lịch ôn.");
            return new Plan(new List<Session>(), conLai, "", loi);
        }

        var gio = bestStudyHourVn is >= 0 and <= 23 ? bestStudyHourVn.Value : DefaultHour;

        // Số ngày thật sự dùng được: không vượt trần, và không tính chính ngày thi.
        var soNgay = Math.Min(conLai, MaxDaysAhead);

        // Danh sách chủ đề yếu, yếu nhất trước. TotalQuestions >= 2 để một câu sai duy nhất
        // không tự biến thành cả một buổi ôn — tỉ lệ 0% trên đúng một câu chưa nói lên điều gì.
        // 🔧 (2026-09-28, đợt 18) Cận trên + IsConfident, cùng luật với PlanSuggester và với
        // trang Phân tích. Trước đây lịch ôn ngược xếp lên đầu những chủ đề mà trang Phân tích
        // đang nói "Chưa rõ" — hai màn hình khuyên hai chuyện khác nhau.
        var yeu = (weakTopics ?? Array.Empty<PlanSuggester.WeakTopic>())
            .Where(t => t.IsConfident && t.UpperBound < WeakThreshold && !string.IsNullOrWhiteSpace(t.Topic))
            .OrderBy(t => t.UpperBound)
            .ToList();

        var buoi = new List<Session>();
        var tran = Math.Min(MaxSessions, soCho);

        // Ngày chốt: hai ngày cuối nếu còn đủ dài, còn không thì một.
        var soNgayChot = soNgay >= 4 ? 2 : 1;
        var soNgayKienThuc = Math.Max(0, soNgay - soNgayChot);

        // ① + ② Chặng học và chặng lặp.
        // Mốc ngày đi NGƯỢC từ (ngày thi − số ngày chốt) lùi về hôm nay, rồi đảo lại ở cuối để
        // danh sách hiện ra theo thứ tự thời gian. Đi ngược là cách duy nhất bảo đảm chặng chốt
        // luôn dính sát ngày thi kể cả khi phải cắt bớt buổi vì hết chỗ.
        var ngayHoc = new List<DateTime>();
        for (var i = 0; i < soNgayKienThuc; i++)
        {
            var d = ngayThi.AddDays(-(soNgayChot + i + 1));
            if (d < homNay) break;
            ngayHoc.Add(d);
        }
        ngayHoc.Reverse();

        // ③ DỰNG CHẶNG CHỐT TRƯỚC — đây là chỗ dễ sai nhất.
        // Nếu xếp chặng học trước rồi mới thêm chặng chốt "nếu còn chỗ", thì với một kỳ thi xa
        // hoặc một hộp nhắc gần đầy, chặng học sẽ ăn hết chỗ và lịch KHÔNG CÒN buổi tổng ôn —
        // đúng buổi quan trọng nhất. Giữ chỗ trước, phần còn lại mới chia cho chặng học.
        var chot = new List<Session>();
        if (dueCards > 0 && soNgayChot == 2)
            chot.Add(new Session(
                At(ngayThi.AddDays(-2), gio), $"Quét {dueCards} thẻ ghi nhớ", "flashcards", "/flashcard/review",
                "Thẻ đến hạn theo đường quên — quét trước ngày thi để không mất những gì đã thuộc.", "Chốt"));
        chot.Add(new Session(
            At(ngayThi.AddDays(-1), gio), "Tổng ôn trước ngày thi", "quiz", quizUrl ?? "/quiz",
            "Buổi cuối chỉ nên làm lại đề và đọc ghi chú, đừng học thêm phần mới.", "Chốt"));

        // Chặng chốt cũng phải nằm trong trần. Không cắt ở đây thì người còn đúng 1 chỗ trống sẽ
        // được đề nghị 2 buổi, tạo được buổi quét thẻ rồi buổi TỔNG ÔN bị ReminderRules từ chối —
        // mất đúng buổi mà cả khối này sinh ra để giữ. Cắt từ ĐẦU danh sách vì buổi tổng ôn (sát
        // ngày thi nhất) đứng cuối và là buổi phải giữ lại sau cùng.
        if (chot.Count > tran) chot.RemoveRange(0, chot.Count - tran);

        var tranHoc = Math.Max(0, tran - chot.Count);

        // Khi không đủ chỗ cho mọi ngày học, giữ những ngày GẦN NGÀY THI NHẤT. Giữ ngày xa thì
        // lịch sẽ có một buổi lẻ loi từ rất sớm rồi im lặng suốt tới hôm thi — vô dụng.
        var ngayDung = ngayHoc.Skip(Math.Max(0, ngayHoc.Count - tranHoc)).ToList();

        if (yeu.Count == 0 && ngayDung.Count > 0)
        {
            // Chưa có dữ liệu điểm yếu (chưa làm quiz nào) thì đừng bịa ra chủ đề. Xếp vài buổi
            // luyện đề để CÓ dữ liệu — buổi đầu tiên của lịch chính là buổi tạo ra thông tin
            // mà những buổi sau cần.
            loi.Add("Chưa đủ dữ liệu để biết bạn yếu chủ đề nào, nên lịch tạm xếp các buổi luyện đề. Làm vài bài quiz rồi xếp lại sẽ ra lịch bám sát hơn.");
            foreach (var d in ngayDung)
                buoi.Add(new Session(
                    At(d, gio), "Luyện đề tổng hợp", "quiz", quizUrl ?? "/quiz",
                    "Chưa có thống kê điểm yếu — làm bài để hệ thống biết bạn cần ôn gì.", "Học"));
        }
        else
        {
            for (var i = 0; i < ngayDung.Count && yeu.Count > 0; i++)
            {
                var chuDe = yeu[i % yeu.Count];
                var lanHai = i >= yeu.Count;   // đã hết một vòng ⇒ đây là lượt LẶP LẠI
                buoi.Add(new Session(
                    At(ngayDung[i], gio),
                    (lanHai ? "Ôn lại: " : "Ôn: ") + chuDe.Topic,
                    "custom",
                    "/analysis",
                    lanHai
                        ? $"Gặp lại \"{chuDe.Topic}\" sau vài ngày — nhớ lại được lúc đã hơi quên mới là lúc trí nhớ bền lên."
                        : string.Format(CultureInfo.InvariantCulture,
                            "Chủ đề đang đúng {0:0}% trên {1} câu, thấp nhất trong các chủ đề còn lại.",
                            chuDe.AccuracyPercent, chuDe.TotalQuestions),
                    lanHai ? "Lặp lại" : "Học"));
            }
        }

        buoi.AddRange(chot);

        // Bỏ buổi đã rơi vào quá khứ (giờ học của hôm nay có thể đã trôi qua). Cộng 10 phút đệm
        // như PlanSuggester: một lời nhắc réo ngay lúc vừa bấm lưu là vô nghĩa.
        // KHÔNG cắt bớt ở bước này nữa — số lượng đã được chặn ngay lúc dựng, cắt ở đây (sau khi
        // sắp xếp tăng dần) sẽ cắt đúng vào chặng chốt nằm cuối danh sách.
        var han = nowVn.AddMinutes(10);
        buoi = buoi.Where(b => b.WhenLocal > han).OrderBy(b => b.WhenLocal).ToList();

        var tomTat = buoi.Count == 0
            ? "Không xếp được buổi nào — khoảng thời gian còn lại quá ngắn."
            : string.Format(CultureInfo.InvariantCulture,
                "Còn {0} ngày · {1} buổi ôn · bắt đầu {2:dd/MM} lúc {3}:00",
                conLai, buoi.Count, buoi[0].WhenLocal, gio);

        return new Plan(buoi, conLai, tomTat, loi);
    }

    /// <summary>Ghép ngày với giờ học. Tách riêng cho dễ đọc và để không lặp lại DateTime lồng nhau.</summary>
    private static DateTime At(DateTime day, int hour)
        => new(day.Year, day.Month, day.Day, hour, 0, 0);
}
