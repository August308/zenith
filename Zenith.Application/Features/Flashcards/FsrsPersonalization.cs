using System.Text.Json;

namespace Zenith.Application.Features.Flashcards;

/// <summary>
/// 🆕 (2026-09-02, đợt 4) Đọc/ghi bộ tham số FSRS riêng của một người học, và quy đổi từ
/// UserActivityLog thành lịch sử ôn tập để huấn luyện.
///
/// ━━ VÌ SAO LÀ MỘT LỚP RIÊNG ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
/// Bộ tham số được đọc ở BA nơi (lúc chấm một thẻ, lúc dựng số xem trước cho 4 nút, lúc job
/// hằng tuần chạy lại) và được ghi ở một nơi. Nếu mỗi nơi tự gọi JsonSerializer thì chỉ cần
/// một chỗ quên kiểm độ dài mảng là <see cref="FsrsScheduler.Review"/> lặng lẽ rơi về bộ mặc
/// định — tính năng "vẫn chạy" nhưng không bao giờ thật sự dùng tham số đã học, và không có
/// một thông báo lỗi nào để lần ra. Đúng loại bẫy đã gặp với vòng đời DI của bộ nhớ đệm.
/// </summary>
public static class FsrsPersonalization
{
    /// <summary>Tiền tố của Action trong UserActivityLog cho mỗi lần ôn thẻ.</summary>
    public const string ReviewActionPrefix = "ReviewFlashcard:";

    /// <summary>Action ghi lại kết quả mỗi lượt huấn luyện — để xem lại lịch sử cá nhân hoá.</summary>
    public const string TrainingActionPrefix = "FsrsTraining:";

    /// <summary>
    /// Đọc bộ tham số đã lưu. Trả <c>null</c> nếu chưa có, hỏng, sai độ dài, hoặc chứa giá
    /// trị không hữu hạn — người gọi truyền null vào Review là dùng bộ mặc định, đúng hành vi
    /// mong muốn.
    ///
    /// KHÔNG ném lỗi trong mọi trường hợp: đây là dữ liệu do một job nền ghi ra, và một bản
    /// ghi hỏng không được phép làm chết màn hình ôn tập của người học.
    ///
    /// 🔧 (2026-10-22, đợt 27) Nhận cả bộ 19 tham số FSRS-5 đã lưu từ trước và trả về dạng 21 tham
    /// số FSRS-6 (<see cref="FsrsScheduler.NormalizeParameters"/>). Nếu cứ đòi đúng 21 thì sau khi
    /// nâng cấp, MỌI người đã được cá nhân hoá sẽ lặng lẽ rơi về bộ mặc định — mất công huấn luyện
    /// của nhiều tuần mà không ai hay. Cột trong DB giữ nguyên chuỗi cũ cho tới lần huấn luyện
    /// được chấp nhận kế tiếp (job ghi lại bằng 21 số) — không cần migration dữ liệu.
    /// </summary>
    public static double[]? Parse(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return null;

        try
        {
            var w = JsonSerializer.Deserialize<double[]>(json);
            if (w == null) return null;
            if (w.Length != FsrsScheduler.ParameterCount && w.Length != FsrsScheduler.LegacyParameterCount) return null;
            foreach (var x in w) if (!double.IsFinite(x)) return null;
            return FsrsScheduler.NormalizeParameters(w);
        }
        catch { return null; }
    }

    /// <summary>Ghi bộ tham số thành chuỗi để lưu xuống DB. Làm tròn 6 chữ số cho gọn.</summary>
    public static string Serialize(double[] parameters)
        => JsonSerializer.Serialize(parameters.Select(x => Math.Round(x, 6)).ToArray());

    /// <summary>
    /// Rút lịch sử ôn tập từ các bản ghi UserActivityLog.
    ///
    /// ━━ VÌ SAO KHÔNG CẦN THÊM BẢNG NÀO ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
    /// Huấn luyện FSRS chỉ cần đúng ba thứ cho mỗi lần ôn: THẺ NÀO, LÚC NÀO, BẤM NÚT GÌ. Độ
    /// bền và độ khó tại từng thời điểm KHÔNG cần lưu — chúng được tái dựng bằng cách chạy
    /// lại thuật toán trên chuỗi này với bộ tham số đang thử (và bắt buộc phải tái dựng như
    /// vậy, vì mỗi bộ tham số cho ra một chuỗi độ bền khác nhau; số đã lưu chỉ đúng với bộ
    /// tham số lúc ghi).
    ///
    /// Cả ba thứ đó đã nằm sẵn trong UserActivityLog từ trước: Action chứa mã thẻ, CreatedAt
    /// là thời điểm, MetadataJson chứa mức đánh giá. Chính vì vậy tính năng này không cần một
    /// cột hay bảng nào mới cho phần dữ liệu vào.
    /// </summary>
    /// <param name="logs">Bản ghi hoạt động, chỉ những dòng có Action bắt đầu bằng ReviewFlashcard:.</param>
    public static List<FsrsOptimizer.ReviewLog> ExtractReviewLogs(
        IEnumerable<(string Action, string? MetadataJson, DateTime CreatedAt)> logs)
    {
        var result = new List<FsrsOptimizer.ReviewLog>();

        foreach (var (action, metadata, createdAt) in logs)
        {
            if (action == null || !action.StartsWith(ReviewActionPrefix, StringComparison.Ordinal)) continue;

            var idPart = action[ReviewActionPrefix.Length..];
            if (!Guid.TryParse(idPart, out var cardId)) continue;

            var rating = ReadRating(metadata);
            if (rating is < 1 or > 4) continue;   // thiếu hoặc hỏng ⇒ bỏ dòng, không đoán bừa

            result.Add(new FsrsOptimizer.ReviewLog(cardId, createdAt, rating));
        }

        // Sắp tăng dần theo thời gian — đúng điều kiện tiên quyết của FsrsOptimizer.Evaluate.
        //
        // 🔧 (2026-09-03) Dùng OrderBy chứ KHÔNG dùng List.Sort.
        // List<T>.Sort là introsort — KHÔNG ổn định. Hai lần ôn trùng dấu thời gian là chuyện
        // rất dễ xảy ra (UserActivityLog.Timestamp ghi theo mili-giây, một phiên ôn nhanh
        // hoàn toàn có thể trùng), và khi đó Sort đảo thứ tự tuỳ ý giữa hai lần chạy.
        // FsrsOptimizer.Evaluate phát lại chuỗi ôn theo đúng thứ tự trong nhóm thẻ, nên thứ
        // tự lung lay ⇒ log-loss lung lay ⇒ phá vỡ đúng tính tất định mà
        // FsrsOptimizerTests.HuanLuyen_TATDINH_ChayHaiLanRaCungKetQua muốn bảo đảm.
        // OrderBy của LINQ ổn định, và ThenBy(CardId) khoá nốt phần còn lại.
        return result
            .OrderBy(x => x.ReviewedAtUtc)
            .ThenBy(x => x.CardId)
            .ToList();
    }

    /// <summary>Đọc trường rating trong metadata. Trả 0 nếu không đọc được.</summary>
    private static int ReadRating(string? metadataJson)
    {
        if (string.IsNullOrWhiteSpace(metadataJson)) return 0;
        try
        {
            using var doc = JsonDocument.Parse(metadataJson);
            if (!doc.RootElement.TryGetProperty("rating", out var el)) return 0;

            // Chấp nhận cả số lẫn chuỗi: bản ghi cũ hoặc do tay ai đó sửa có thể là "3".
            return el.ValueKind switch
            {
                JsonValueKind.Number => el.TryGetInt32(out var n) ? n : 0,
                JsonValueKind.String => int.TryParse(el.GetString(), out var s) ? s : 0,
                _ => 0
            };
        }
        catch { return 0; }
    }
}
