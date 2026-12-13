using Zenith.Domain.Entities;

namespace Zenith.Application.Features.Quizzes;

/// <summary>
/// 🆕 (2026-08-29) F-LH-13 — quy ước chung của "Thử thách hằng ngày".
///
/// ⚠️ VÌ SAO ĐÁNH DẤU QUA UserActivityLog CHỨ KHÔNG THÊM CỘT/BẢNG MỚI:
/// thêm cột <c>IsDailyChallenge</c> vào Quizzes là cách "sạch" nhất về mặt mô hình, nhưng nó
/// kéo theo một migration mà người dùng bắt buộc phải chạy tay trước khi app khởi động lại
/// được. UserActivityLog vốn đã có sẵn cặp (Action, MetadataJson) và SRS mô tả đúng bảng này
/// là "nơi ghi mọi thao tác + JSON extra data" — dùng nó vừa đúng mục đích thiết kế ban đầu,
/// vừa không đụng schema. Đổi lại phải có quy ước chuỗi rõ ràng, nên gom hết vào đây thay vì
/// rải chuỗi "DailyChallenge:" khắp nơi.
///
/// Toàn bộ hàm ở đây là hàm thuần (không I/O) nên unit test được trực tiếp.
/// </summary>
public static class DailyChallengeRules
{
    /// <summary>Số câu hỏi mỗi thử thách — theo SRS F-LH-13.</summary>
    public const int QuestionCount = 5;

    /// <summary>Giờ (local) mà trước đó hoàn thành thì được nhân đôi XP — theo SRS F-LH-13.</summary>
    public const int BonusBeforeHour = 12;

    /// <summary>
    /// Tiền tố của Action trong UserActivityLog. Để public vì truy vấn EF ở
    /// GenerateDailyChallengeCommandHandler cần dùng đúng chuỗi này — có một nguồn duy nhất
    /// thì đổi quy ước sau này không sợ sót chỗ nào.
    /// </summary>
    public const string ActionPrefix = "DailyChallenge:";

    public static string BuildAction(Guid quizId) => ActionPrefix + quizId;

    /// <summary>Đọc ngược quizId từ chuỗi Action. Trả null nếu không phải log thử thách.</summary>
    public static Guid? TryParseQuizId(string? action)
    {
        if (string.IsNullOrEmpty(action) || !action.StartsWith(ActionPrefix, StringComparison.Ordinal)) return null;
        return Guid.TryParse(action.AsSpan(ActionPrefix.Length), out var id) ? id : null;
    }

    /// <summary>
    /// Thử thách còn hiệu lực trong 24 giờ kể từ lúc job sinh ra (job chạy 8h sáng ⇒ hết hạn
    /// 8h sáng hôm sau). Dùng khoảng trượt 24h thay vì "cùng ngày dương lịch" để không phải xử
    /// lý lệch múi giờ giữa Timestamp lưu bằng UTC và ngày địa phương của người dùng.
    /// </summary>
    public static bool IsStillValid(DateTime logTimestampUtc, DateTime nowUtc)
        => (nowUtc - logTimestampUtc).TotalHours < 24;

    /// <summary>
    /// Có được nhân đôi XP không: phải là bài thử thách VÀ hoàn thành trước 12h trưa giờ máy chủ.
    /// Nhận DateTime local (không phải UTC) để so với mốc 12h theo cảm nhận của người dùng —
    /// Program.cs đã đặt TZ = Asia/Ho_Chi_Minh cho môi trường Linux, còn trên Windows thì
    /// bên gọi phải truyền VÀO giờ Việt Nam (xem Common/VietnamTime) —
    /// KHÔNG được dùng DateTime.Now, trên Linux nó là giờ UTC.
    /// </summary>
    public static bool QualifiesForDoubleXp(bool isDailyChallenge, DateTime completedAtLocal)
        => isDailyChallenge && completedAtLocal.Hour < BonusBeforeHour;

    /// <summary>Tiêu đề quiz — hiển thị cho người dùng, không dùng để nhận diện.</summary>
    public static string BuildTitle(DateTime dateLocal) => $"{TitlePrefix} {dateLocal:dd/MM}";

    /// <summary>
    /// 🆕 (2026-11-30, đợt 46) Phần đầu cố định của tiêu đề. Chỉ dùng để nhận ra bài thử thách CŨ (tạo trước khi câu sao chép
    /// mang SourceQuestionId) trong LearningEvidence — câu của thử thách là bản sao câu người học đã gặp, nên lần làm đó là
    /// lần gặp lại chứ không phải bằng chứng mới. Việc nhận diện "đây có phải thử thách HÔM NAY" vẫn đi qua nhật ký như cũ.
    /// </summary>
    public const string TitlePrefix = "🎯 Thử thách ngày";

    /// <summary>
    /// 🆕 (2026-12-13, đợt 54.1) Quiz này có phải bài "Thử thách ngày" do job sinh ra không — nhận theo tiêu đề.
    ///
    /// Vì sao theo tiêu đề mà không theo nhật ký "DailyChallenge:&lt;id&gt;": chỗ gọi là các DANH SÁCH (chuông, ô tìm kiếm,
    /// bộ chọn quiz, con số đếm) — tra nhật ký thì mỗi danh sách thêm một truy vấn, trong khi tiêu đề đã nằm sẵn trong
    /// dữ liệu đang có. <see cref="BuildTitle"/> là nơi DUY NHẤT tạo tiêu đề này, và thứ cần giấu chính là cái người
    /// dùng nhìn thấy. So <see cref="StringComparison.Ordinal"/>: tiền tố có emoji và chữ có dấu, không cần so mờ.
    /// </summary>
    public static bool IsChallengeTitle(string? title)
        => title is not null && title.StartsWith(TitlePrefix, StringComparison.Ordinal);

    /// <summary>
    /// 🆕 (2026-12-13, đợt 54.1) Luật chung của mọi danh sách quiz khi nhóm game tắt (FeatureFlags.Gamification = false):
    /// bài thử thách không hiện ở đâu cả — danh sách, chuông, ô tìm kiếm, bộ chọn, con số "N quiz". Bài và lượt làm vẫn
    /// còn nguyên, phân tích điểm yếu vẫn tính, nên bật lại nhóm là mọi thứ hiện lại như cũ.
    ///
    /// Gom thành MỘT hàm vì đợt 54 chỉ lọc ở trang /quiz và sót bảy chỗ khác (đợt 54.1 tìm ra) — có một luật thì
    /// chỗ mới chỉ việc gọi lại, không phải chép điều kiện.
    /// </summary>
    public static bool HiddenFromLists(bool gamificationOn, string? title)
        => !gamificationOn && IsChallengeTitle(title);

    /// <summary>
    /// Chọn <see cref="QuestionCount"/> câu từ kho câu hỏi của user, ƯU TIÊN chủ đề đang yếu.
    /// Hàm thuần: nhận sẵn danh sách câu hỏi + bảng độ chính xác theo chủ đề, không truy vấn gì.
    ///
    /// Cách chọn: sắp theo (độ chính xác của chủ đề tăng dần, rồi ngẫu nhiên) — chủ đề chưa
    /// từng làm coi như 100% để không lấn át chủ đề đã biết là yếu. Lấy tối đa 2 câu mỗi chủ đề
    /// để bộ 5 câu không dồn hết vào một chủ đề duy nhất.
    /// </summary>
    public static List<Question> PickQuestions(
        IReadOnlyList<Question> pool,
        IReadOnlyDictionary<string, double> topicAccuracy,
        Random random)
    {
        if (pool.Count == 0) return new List<Question>();

        const int maxPerTopic = 2;

        var ranked = pool
            .OrderBy(q => topicAccuracy.TryGetValue(NormalizeTopic(q.Topic), out var acc) ? acc : 100d)
            .ThenBy(_ => random.Next())
            .ToList();

        var picked = new List<Question>();
        var perTopic = new Dictionary<string, int>();

        // Vòng 1: tôn trọng hạn mức mỗi chủ đề
        foreach (var q in ranked)
        {
            if (picked.Count >= QuestionCount) break;
            var topic = NormalizeTopic(q.Topic);
            var used = perTopic.GetValueOrDefault(topic);
            if (used >= maxPerTopic) continue;
            perTopic[topic] = used + 1;
            picked.Add(q);
        }

        // Vòng 2: nếu user chỉ có 1–2 chủ đề thì vòng 1 không đủ 5 câu — lấp thêm, bỏ hạn mức
        if (picked.Count < QuestionCount)
        {
            foreach (var q in ranked)
            {
                if (picked.Count >= QuestionCount) break;
                if (picked.Contains(q)) continue;
                picked.Add(q);
            }
        }

        return picked;
    }

    private static string NormalizeTopic(string? topic)
        => string.IsNullOrWhiteSpace(topic) ? "Chung" : topic.Trim();
}
