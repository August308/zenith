using System.Text.Json;
using Zenith.Application.Common;
using Zenith.Application.Common.DTOs.Analysis;
using Zenith.Domain.Entities;
using Zenith.Domain.Interfaces;

namespace Zenith.Application.Features.Analysis.Queries;

public class GetWeaknessTrendQuery
{
    public Guid UserId { get; set; }

    /// <summary>Số ngày nhìn lại. 30 ngày là khoảng đủ thấy xu hướng mà chưa quá loãng.</summary>
    public int Days { get; set; } = 30;
}

/// <summary>
/// 🆕 (2026-09-01) Đọc lịch sử WeaknessSnapshot và dựng dữ liệu cho biểu đồ tiến bộ.
///
/// Xem WeaknessTrendDto để biết vì sao tính năng này cần thiết (tóm tắt: bảng snapshot đã
/// được ghi hằng đêm suốt từ đầu nhưng chưa từng có ai đọc ra).
///
/// Phần lắp ráp số liệu tách thành hàm tĩnh <see cref="BuildTrend"/> — thuần, không I/O, nên
/// test được trực tiếp bằng xUnit, giống cách BuildReport đã làm.
/// </summary>
public class GetWeaknessTrendQueryHandler
{
    private readonly IUnitOfWork _uow;
    public GetWeaknessTrendQueryHandler(IUnitOfWork uow) { _uow = uow; }

    public async Task<Result<WeaknessTrendDto>> HandleAsync(GetWeaknessTrendQuery query, CancellationToken ct = default)
    {
        var snapshots = await _uow.WeaknessSnapshots.GetHistoryAsync(query.UserId, query.Days, ct);
        return Result<WeaknessTrendDto>.Success(BuildTrend(snapshots));
    }

    /// <summary>
    /// Dựng DTO xu hướng từ danh sách snapshot đã sắp TĂNG dần theo thời gian.
    /// </summary>
    public static WeaknessTrendDto BuildTrend(IReadOnlyList<WeaknessSnapshot> snapshotsAsc)
    {
        var trend = new WeaknessTrendDto();
        if (snapshotsAsc.Count == 0) return trend;

        // ── Bỏ ảnh chụp KHÁC THANG ĐO ────────────────────────────────────────────────────
        // 🆕 (2026-09-20, đợt 17) Xem WeaknessSnapshotScale để biết đầy đủ lý do. Tóm tắt:
        // ảnh chụp trước đợt 16 ghi tỉ lệ THÔ, ảnh sau ghi tỉ lệ ĐÃ TRỪ MAY RỦI. Vẽ chung một
        // trục thì đúng ngày đổi thang sẽ có một cú rơi thẳng đứng 25–50 điểm, trông hệt như
        // người học sa sút đột ngột — và con số trên biểu đồ lệch hẳn với danh sách chi tiết
        // ngay bên dưới nó, là thứ người xem nhận ra ngay.
        //
        // Đã loại phương án quy đổi ngược ảnh cũ về thang mới: muốn trừ may rủi phải biết mỗi
        // chủ đề gồm những CÂU nào và mỗi câu có mấy phương án, mà ảnh chụp chỉ lưu đúng một
        // con số phần trăm mỗi chủ đề. Mọi phép quy đổi đều phải bịa ra số phương án trung
        // bình, tức là bịa ra dữ liệu — tệ hơn hẳn so với việc thành thật bỏ mốc đó đi.
        var comparable = snapshotsAsc.Where(s => WeaknessSnapshotScale.Comparable(s.ScaleVersion)).ToList();

        // 🔧 (2026-09-28, đợt 18) Đếm MỐC (ngày), không đếm BẢN GHI.
        //
        // Bản đợt 17 lấy hiệu số lượng bản ghi, nhưng biểu đồ gộp mỗi ngày MỘT điểm — và mỗi
        // ngày có thể có 4–5 bản ghi (job 2 giờ sáng cộng với mỗi lần mở trang Phân tích cách
        // nhau hơn 6 giờ). Hệ quả: 8 ngày dữ liệu cũ hiện thành "40 mốc cũ không hiện", trong
        // khi biểu đồ chỉ thiếu 8 điểm.
        //
        // Đúng dòng chữ dựng ra để trấn an người dùng lại thành con số vô lý mà họ bắt lỗi được
        // ngay. Đếm theo ngày thì con số khớp với chính xác những gì họ thấy thiếu trên biểu đồ.
        var ngayBiBo = snapshotsAsc.Where(s => !WeaknessSnapshotScale.Comparable(s.ScaleVersion))
            .Select(s => s.SnapshotDate.Date)
            .Distinct()
            .ToList();

        // Một ngày vừa có ảnh thang cũ vừa có ảnh thang mới thì ngày đó VẪN hiện trên biểu đồ,
        // nên không được tính là mốc bị bỏ — nếu không, con số lại thừa đúng vào ngày chuyển giao.
        var ngayConHien = comparable.Select(s => s.SnapshotDate.Date).ToHashSet();
        trend.SkippedLegacyPoints = ngayBiBo.Count(d => !ngayConHien.Contains(d));

        if (comparable.Count == 0) return trend;

        // ── Gộp về MỖI NGÀY MỘT ĐIỂM ─────────────────────────────────────────────────────
        // Bắt buộc phải gộp: ngoài job chạy 2 giờ sáng, GetWeaknessReportQueryHandler cũng ghi
        // một snapshot mỗi lần người dùng mở trang Phân tích. Ai mở trang 10 lần trong một
        // buổi chiều sẽ tạo 10 điểm sát nhau — biểu đồ dồn cục ở một ngày rồi trống trơn ở
        // những ngày khác, đọc không ra gì. Lấy bản MỚI NHẤT trong ngày làm đại diện.
        var daily = comparable
            .GroupBy(s => s.SnapshotDate.Date)
            .OrderBy(g => g.Key)
            .Select(g => g.OrderByDescending(s => s.SnapshotDate).First())
            .ToList();

        foreach (var snapshot in daily)
        {
            trend.Points.Add(new WeaknessTrendPointDto
            {
                Date        = snapshot.SnapshotDate.Date,
                RiskScore   = snapshot.RiskScore,
                RiskLevel   = snapshot.RiskLevel,
                TopicScores = DeserializeTopicScores(snapshot.TopicScoresJson),
                Patterns    = DeserializePatterns(snapshot.PatternsDetectedJson)
            });
        }

        // 🔧 (2026-12-10, đợt 51) Gom khoá chủ đề GIỮA các ảnh chụp bằng cùng bộ gom với trang Phân tích. Ảnh chụp trước đợt
        // 51 có thể lưu một chủ đề thành hai mảnh ("Truy van SQL" 100 · "Truy vấn SQL" 0); ảnh sau lưu số đã gộp. Không gom
        // thì biểu đồ vẽ hai đường cho một chủ đề và đường có dấu "nhảy" từ 0 lên — một tiến bộ không có thật. Ảnh nào còn
        // hai mảnh cho cùng một chủ đề thì bỏ điểm của chủ đề đó ở ảnh ấy: không có cách trung thực để gộp hai con số mà
        // không biết mỗi mảnh bao nhiêu câu.
        var bangChuDe = TopicCanonicalizer.BuildMap(trend.Points.SelectMany(p => p.TopicScores.Keys));
        foreach (var point in trend.Points)
        {
            var gop = new Dictionary<string, double>(StringComparer.Ordinal);
            foreach (var nhom in point.TopicScores.GroupBy(kv => TopicCanonicalizer.Canonical(bangChuDe, kv.Key), StringComparer.Ordinal))
                if (nhom.Count() == 1) gop[nhom.Key] = nhom.First().Value;
            point.TopicScores = gop;
        }

        // ── Chủ đề nào vẽ được đường ──────────────────────────────────────────────────────
        // Chỉ giữ chủ đề có mặt ở ít nhất 2 mốc; một điểm đơn lẻ không thành xu hướng, mà vẽ
        // ra thì Chart.js nối bừa qua các khoảng trống và tạo ra một đường hoàn toàn bịa.
        var topicCounts = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var point in trend.Points)
            foreach (var topic in point.TopicScores.Keys)
                topicCounts[topic] = topicCounts.TryGetValue(topic, out var c) ? c + 1 : 1;

        trend.TrackedTopics = topicCounts.Where(kv => kv.Value >= 2)
            .OrderByDescending(kv => kv.Value)
            // 🔧 (2026-09-03) Tie-break TẤT ĐỊNH — bẫy #18, đã sụp đúng ở chỗ này một lần.
            // Hai chủ đề cùng số mốc thì OrderByDescending giữ nguyên thứ tự duyệt Dictionary,
            // mà thứ tự đó KHÔNG được đặc tả và thay đổi khi có chèn/xoá. Hệ quả: thứ tự các
            // đường trên biểu đồ — và do đó cả MÀU Chart.js gán cho từng chủ đề — nhảy loạn
            // giữa hai lần tải cùng một trang. StudyPlanBuilder đã chốt quy tắc này rồi.
            .ThenBy(kv => kv.Key, StringComparer.Ordinal)
            .Select(kv => kv.Key)
            .ToList();

        // ── Chủ đề tiến bộ / tụt nhiều nhất ───────────────────────────────────────────────
        // So sánh lần XUẤT HIỆN ĐẦU và lần XUẤT HIỆN CUỐI của từng chủ đề, chứ không phải mốc
        // đầu và mốc cuối của cả biểu đồ: một chủ đề mới học tuần này không có mặt ở mốc đầu,
        // nếu lấy 0 làm điểm khởi đầu thì nó luôn "tiến bộ vượt bậc" một cách giả tạo.
        double bestDelta = 0, worstDelta = 0;

        foreach (var topic in trend.TrackedTopics)
        {
            var withTopic = trend.Points.Where(p => p.TopicScores.ContainsKey(topic)).ToList();
            if (withTopic.Count < 2) continue;

            var delta = withTopic[^1].TopicScores[topic] - withTopic[0].TopicScores[topic];

            if (delta > bestDelta)  { bestDelta = delta;  trend.MostImprovedTopic = topic; }
            if (delta < worstDelta) { worstDelta = delta; trend.MostDeclinedTopic = topic; }
        }

        trend.MostImprovedDelta = Math.Round(bestDelta, 1);
        trend.MostDeclinedDelta = Math.Round(worstDelta, 1);

        return trend;
    }

    // ── Đọc JSON đã lưu ──────────────────────────────────────────────────────────────────
    // Hai hàm dưới đây cố tình nuốt lỗi JSON: dữ liệu này do các phiên bản mã TRƯỚC ĐÓ ghi ra
    // và sẽ còn nằm trong DB rất lâu. Một bản ghi cũ sai định dạng không được phép làm hỏng cả
    // biểu đồ — mất một điểm còn hơn mất cả trang.

    private static Dictionary<string, double> DeserializeTopicScores(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return new Dictionary<string, double>();
        try
        {
            return JsonSerializer.Deserialize<Dictionary<string, double>>(json)
                   ?? new Dictionary<string, double>();
        }
        catch (JsonException) { return new Dictionary<string, double>(); }
    }

    private static List<string> DeserializePatterns(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return new List<string>();
        try
        {
            return JsonSerializer.Deserialize<List<string>>(json) ?? new List<string>();
        }
        catch (JsonException) { return new List<string>(); }
    }
}
