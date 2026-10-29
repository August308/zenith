using Zenith.Application.Features.Flashcards;

namespace Zenith.Application.Features.Dashboard;

/// <summary>
/// 🆕 (2026-09-11, đợt 9) BẢN ĐỒ SAO của Dashboard: mỗi CHỦ ĐỀ là một ngôi sao, mỗi TÀI LIỆU
/// là một chòm sao. Độ sáng = mức nắm vững × mức còn nhớ.
///
/// ━━ ĐỘ SÁNG TÍNH THẾ NÀO — VÀ NÓ KHÔNG PHẢI LÀ GÌ ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
///   độ sáng = (tỉ lệ đúng) × R(ngày từ lần cuối, S = <see cref="StabilityDays"/>)
/// R là ĐÚNG công thức đường cong quên của FSRS (<see cref="FsrsScheduler.Retrievability"/>),
/// nhưng S ở đây là HẰNG SỐ chọn tay, không phải độ bền học được của từng người: chủ đề là
/// nhóm câu hỏi quiz, không có lịch ôn FSRS riêng như thẻ. Nói với hội đồng: đây là MINH HOẠ
/// trực quan dựa trên đường cong FSRS, không phải dự đoán trí nhớ cá nhân hoá — dự đoán thật
/// nằm ở lịch ôn thẻ. S = 7 ngày: một tuần không đụng tới còn R = 0.90, một tháng ≈ 0.71, ba
/// tháng ≈ 0.50 — đủ để người học THẤY sự quên mà sao không tắt vì vài ngày nghỉ. Sao "đang mờ"
/// chủ yếu vì trả lời SAI nhiều; thời gian chỉ làm mờ thêm.
///
/// Chỉ nhận dữ liệu đã gom sẵn (không đọc JSON, không gọi cơ sở dữ liệu) — hàm thuần, test được.
///
/// 🔧 (2026-10-22, đợt 27) Khi bộ lập lịch lên FSRS-6, đường quên MẶC ĐỊNH thoải hẳn (số mũ −0,15
/// thay vì −0,5): ba tháng không đụng tới vẫn còn R ≈ 0,72, 200 ngày ≈ 0,59 — sao gần như không bao
/// giờ mờ vì thời gian nữa, mất đúng điều bản đồ muốn cho người học thấy. Vì đây là HÀM SUY GIẢM
/// minh hoạ chứ không phải dự đoán trí nhớ của một thẻ, ta giữ nguyên đường −0,5 đã chọn (hằng
/// <see cref="Decay"/>) — các mốc nói ở trên vẫn đúng y như cũ.
/// </summary>
public static class SkyMap
{
    public const double StabilityDays = 7.0;

    /// <summary>Số mũ đường suy giảm của bản đồ sao — cố định −0,5 (đường FSRS-5), xem ghi chú đợt 27 ở trên.</summary>
    public const double Decay = FsrsScheduler.Fsrs5Decay;

    /// <summary>Dưới ngưỡng này sao coi là "đang mờ" và được tô cảnh báo.</summary>
    public const double DimThreshold = 0.45;

    /// <summary>Chủ đề ít câu hơn thế chưa đủ tin để vẽ thành sao sáng/mờ — hiện mờ nhạt trung tính.</summary>
    public const int MinQuestions = 2;

    /// <summary>Trần số sao gửi xuống trang (chống truy vấn/HTML phình).</summary>
    /// <remarks>🔧 (2026-10-25, đợt 29) 18 → 60. Trần 18 trước đây là để MỘT khung không chồng chữ; nay bản đồ chia
    /// trang tối đa <see cref="SkyLayout.PerPage"/> chòm × <see cref="SkyLayout.MaxStarsPerConstellation"/> sao
    /// (xem SkyLayout), nên trần chung chỉ còn vai trò giới hạn kích thước — cắt ở 18 làm mất cả chòm.</remarks>
    public const int MaxStars = 60;

    public sealed record Response(string Topic, Guid? DocumentId, bool IsCorrect, DateTime AnsweredAtUtc);

    public sealed record Star(
        string Topic, string Constellation, Guid? DocumentId,
        int Correct, int Total, double MasteryPercent, int DaysSince, double Brightness, bool IsDim, bool Tentative);

    public static List<Star> Build(IReadOnlyList<Response>? responses, IReadOnlyDictionary<Guid, string>? docTitles, DateTime nowUtc)
    {
        if (responses is null || responses.Count == 0) return new List<Star>();

        return responses
            // Một chủ đề thuộc về tài liệu nó xuất hiện NHIỀU NHẤT: cùng tên chủ đề ở hai tài
            // liệu khác nhau vẫn gộp một sao — người học nghĩ theo chủ đề, không theo tệp.
            .GroupBy(r => string.IsNullOrWhiteSpace(r.Topic) ? "Chung" : r.Topic.Trim(), StringComparer.OrdinalIgnoreCase)
            .Select(g =>
            {
                var tong = g.Count();
                var dung = g.Count(x => x.IsCorrect);
                var cuoi = g.Max(x => x.AnsweredAtUtc);
                var ngay = Math.Max(0, (int)Math.Floor((nowUtc - cuoi).TotalDays));
                var nhoCon = FsrsScheduler.RetrievabilityWithDecay(ngay, StabilityDays, Decay);
                var vung = tong > 0 ? (double)dung / tong : 0;
                var sang = Math.Round(vung * nhoCon, 3);
                var docId = g.Where(x => x.DocumentId.HasValue).GroupBy(x => x.DocumentId!.Value)
                             .OrderByDescending(d => d.Count()).Select(d => (Guid?)d.Key).FirstOrDefault();
                var chom = docId is Guid id && docTitles != null && docTitles.TryGetValue(id, out var t) ? t : "Tự do";
                var tamThoi = tong < MinQuestions;
                return new Star(g.Key, chom, docId, dung, tong, Math.Round(vung * 100, 0), ngay, sang,
                    IsDim: !tamThoi && sang < DimThreshold, Tentative: tamThoi);
            })
            // Giữ những sao ĐÁNG XEM nhất khi phải cắt: nhiều câu hỏi trước (dữ liệu tin cậy hơn).
            .OrderByDescending(s => s.Total)
            .Take(MaxStars)
            .OrderBy(s => s.Constellation, StringComparer.Ordinal).ThenBy(s => s.Topic, StringComparer.Ordinal)
            .ToList();
    }
}
