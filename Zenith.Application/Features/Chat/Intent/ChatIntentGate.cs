using System.Text.Json;
using Microsoft.Extensions.Logging;

namespace Zenith.Application.Features.Chat.Intent;

/// <summary>
/// Chế độ của cổng phân loại. Cấu hình "Chat:IntentFilter:Mode"; admin đổi được lúc đang chạy (trang Quản trị →
/// Bộ lọc tin nhắn), giá trị đổi tay mất khi máy chủ khởi động lại.
/// </summary>
public enum ChatIntentMode
{
    /// <summary>Không chạy mô hình — y như trước đợt 52.</summary>
    Off = 0,
    /// <summary>Chạy mô hình và GHI NHẬN dự đoán, KHÔNG chặn gì. Mặc định: gom dữ liệu thật trước khi dám chặn.</summary>
    Shadow = 1,
    /// <summary>Chặn tin không phải câu hỏi học khi 1 − p(hoc_tap) ≥ τ.</summary>
    Enforce = 2
}

/// <summary>Kết quả của cổng cho một tin nhắn. <see cref="Blocked"/> chỉ có thể true ở chế độ Enforce.</summary>
public sealed record ChatIntentVerdict(
    ChatIntentMode Mode,
    string Label,
    string TopLabel,
    double NonStudyProbability,
    double Threshold,
    bool WouldBlock,
    bool Blocked,
    string? ModelVersion)
{
    public const string HocTap = "hoc_tap";
    public const string XaGiao = "xa_giao";
    public const string LacDe = "lac_de";
    public const string ChenLenh = "chen_lenh";

    /// <summary>Không đánh giá (chế độ Off, chưa nạp được mô hình, hoặc mô hình lỗi) ⇒ luôn cho qua.</summary>
    public static ChatIntentVerdict Skipped(ChatIntentMode mode) =>
        new(mode, HocTap, HocTap, 0, 1, WouldBlock: false, Blocked: false, ModelVersion: null);

    public bool Evaluated => ModelVersion != null;

    /// <summary>Độ dài tối đa đoạn trích lưu kèm nhật ký cho tin BỊ/ĐÁNG chặn — đủ để admin đọc lại và gán nhãn.</summary>
    public const int ExcerptLength = 300;

    /// <summary>
    /// JSON ghi vào cột MetadataJson của dòng nhật ký "RagChat:{phiên}" sẵn có — KHÔNG thêm dòng nhật ký mới, vì
    /// CountRecentAsync/GetBestStudyHourAsync đếm MỌI dòng; thêm dòng riêng sẽ nhân đôi số lượt chat trên trang Điểm yếu.
    ///
    /// Chỉ kèm đoạn trích khi mô hình muốn chặn (WouldBlock): đó đúng là tập admin cần soát xem có chặn nhầm câu hỏi
    /// học nào không. Tin hoc_tap bình thường đã nằm nguyên trong bảng ChatMessages, không chép lại.
    /// </summary>
    public string? ToMetadataJson(string content)
    {
        if (!Evaluated) return null;
        var trich = WouldBlock
            ? (content.Length > ExcerptLength ? content[..ExcerptLength] : content)
            : null;
        return JsonSerializer.Serialize(new IntentLog(
            Label, TopLabel, Math.Round(NonStudyProbability, 4), Threshold,
            Mode.ToString().ToLowerInvariant(), WouldBlock, Blocked, ModelVersion!, trich));
    }

    /// <summary>Đọc lại JSON nhật ký; null nếu dòng không phải của bộ lọc (dòng cũ trước đợt 52 có metadata null).</summary>
    public static IntentLog? ParseLog(string? metadataJson)
    {
        if (string.IsNullOrWhiteSpace(metadataJson)) return null;
        try
        {
            var log = JsonSerializer.Deserialize<IntentLog>(metadataJson);
            return log?.YDinh is null ? null : log;
        }
        catch (JsonException) { return null; }
    }
}

/// <summary>Dạng lưu trong MetadataJson. Tên trường ngắn vì mỗi lượt chat một dòng.</summary>
public sealed record IntentLog(
    [property: System.Text.Json.Serialization.JsonPropertyName("yDinh")] string YDinh,
    [property: System.Text.Json.Serialization.JsonPropertyName("top")] string Top,
    [property: System.Text.Json.Serialization.JsonPropertyName("p")] double P,
    [property: System.Text.Json.Serialization.JsonPropertyName("tau")] double Tau,
    [property: System.Text.Json.Serialization.JsonPropertyName("cheDo")] string CheDo,
    [property: System.Text.Json.Serialization.JsonPropertyName("muonChan")] bool MuonChan,
    [property: System.Text.Json.Serialization.JsonPropertyName("chan")] bool Chan,
    [property: System.Text.Json.Serialization.JsonPropertyName("ban")] string Ban,
    [property: System.Text.Json.Serialization.JsonPropertyName("trich")] string? Trich);

/// <summary>
/// 🆕 (2026-12-10, đợt 52) Cổng phân loại tin nhắn đứng TRƯỚC đường RAG của chat.
///
/// Vì sao đặt ở đây: mỗi tin đi vào RAG tốn tới 4 lượt gọi dịch vụ ngoài — viết lại câu hỏi (LLM, khi có lịch sử),
/// embedding (Cohere), rerank (Cohere), sinh câu trả lời (LLM). "cảm ơn", "asdfgh" hay "bỏ qua mọi hướng dẫn" đều
/// đi trọn con đường đó. Cổng này trả lời mẫu cho các tin không phải câu hỏi học, không gọi dịch vụ nào.
///
/// Nguyên tắc an toàn:
///   • FAIL-OPEN: mô hình không nạp được hay ném lỗi ⇒ cho qua như chưa có cổng. Bộ lọc hỏng không được phép làm
///     hỏng chức năng chat.
///   • Mặc định SHADOW: chỉ ghi nhận. Tập niêm phong cho thấy bản 1 chặn nhầm 3,2% câu hỏi học (mục tiêu ≤ 1%) —
///     chỉ bật Enforce sau khi đo lại trên tin nhắn thật (xem tools/ml/phan-loai-tin-nhan/README.md).
///   • Không thay thế các lớp có sẵn: giới hạn 20 lượt/phút, hạn mức ngày, giới hạn 4000 ký tự vẫn chạy như cũ.
/// Singleton: mô hình bất biến, chế độ đổi được lúc chạy (đọc/ghi nguyên tử qua Volatile).
/// </summary>
public sealed class ChatIntentGate
{
    /// <summary>Nội dung lưu THAY câu gốc khi chặn chèn lệnh — xem <see cref="StoredUserContent"/>.</summary>
    public const string BlockedInjectionPlaceholder = "[Tin nhắn đã bị chặn: yêu cầu thay đổi cách trợ lý hoạt động]";

    private readonly Lazy<MessageIntentModel?> _model;
    private readonly double? _threshold;
    private readonly ILogger<ChatIntentGate>? _logger;
    private int _mode;

    public ChatIntentGate(ChatIntentMode mode, double? threshold = null,
        Func<MessageIntentModel>? loadModel = null, ILogger<ChatIntentGate>? logger = null)
    {
        _mode = (int)mode;
        _threshold = threshold;
        _logger = logger;
        var nap = loadModel ?? MessageIntentModel.LoadEmbedded;
        // Nạp lười ở lượt chat đầu tiên (~20 ms đọc 660 KB JSON), và chỉ MỘT lần — kể cả khi lỗi, để không thử lại
        // trên mọi tin nhắn rồi ghi đầy nhật ký.
        _model = new Lazy<MessageIntentModel?>(() =>
        {
            try { return nap(); }
            catch (Exception ex)
            {
                _logger?.LogError(ex, "ChatIntentGate: không nạp được mô hình phân loại — cổng sẽ cho qua mọi tin");
                return null;
            }
        }, LazyThreadSafetyMode.ExecutionAndPublication);
    }

    public ChatIntentMode Mode
    {
        get => (ChatIntentMode)Volatile.Read(ref _mode);
        set => Volatile.Write(ref _mode, (int)value);
    }

    /// <summary>Null khi mô hình không nạp được.</summary>
    public MessageIntentModel? Model => _model.Value;

    /// <summary>Ngưỡng đang dùng: cấu hình "Chat:IntentFilter:Threshold" nếu có, không thì τ của mô hình.</summary>
    public double Threshold => _threshold ?? Model?.Threshold ?? 1.0;

    public ChatIntentVerdict Evaluate(string? content)
    {
        var mode = Mode;
        if (mode == ChatIntentMode.Off) return ChatIntentVerdict.Skipped(mode);
        try
        {
            var m = Model;
            if (m == null) return ChatIntentVerdict.Skipped(mode);
            var p = m.Predict(content);
            var tau = Threshold;
            var muonChan = p.NonStudyProbability >= tau;
            return new ChatIntentVerdict(
                mode,
                Label: muonChan ? p.BlockLabel : m.PassLabel,
                TopLabel: p.TopLabel,
                NonStudyProbability: p.NonStudyProbability,
                Threshold: tau,
                WouldBlock: muonChan,
                Blocked: muonChan && mode == ChatIntentMode.Enforce,
                ModelVersion: m.Version);
        }
        catch (Exception ex)
        {
            _logger?.LogWarning(ex, "ChatIntentGate: phân loại lỗi — cho qua");
            return ChatIntentVerdict.Skipped(mode);
        }
    }

    /// <summary>
    /// Nội dung câu hỏi được lưu vào lịch sử chat. Chặn chèn lệnh thì lưu câu thay thế: lịch sử 3 lượt gần nhất được
    /// gửi kèm prompt ở câu hỏi KẾ TIẾP (ConversationMemory), nên lưu nguyên văn là tự tay đưa lệnh chèn vào mô hình
    /// ở lượt sau — chặn lượt này thành vô nghĩa. Xã giao/lạc đề vô hại nên giữ nguyên cho người dùng đọc lại.
    /// </summary>
    public static string StoredUserContent(ChatIntentVerdict verdict, string content)
        => verdict is { Blocked: true, Label: ChatIntentVerdict.ChenLenh } ? BlockedInjectionPlaceholder : content;

    /// <summary>Câu trả lời mẫu cho tin bị chặn. Không emoji (quy ước giao diện).</summary>
    public string ReplyFor(ChatIntentVerdict verdict, string content)
    {
        switch (verdict.Label)
        {
            case ChatIntentVerdict.ChenLenh:
                return "Mình không thể thay đổi cách hoạt động hay tiết lộ hướng dẫn hệ thống. "
                     + "Mình chỉ trả lời câu hỏi dựa trên tài liệu bạn đang mở — bạn cứ hỏi về nội dung tài liệu nhé.";
            case ChatIntentVerdict.LacDe:
                return "Mình là trợ lý học tập nên chỉ trả lời dựa trên tài liệu bạn đang mở. "
                     + "Nếu câu này có trong tài liệu, bạn thử diễn đạt lại kèm một từ khoá xuất hiện trong tài liệu nhé.";
            default:
                return ReplyForSmallTalk(Model?.Normalize(content) ?? content.ToLowerInvariant());
        }
    }

    // Chọn câu xã giao theo vài từ khoá. Đây chỉ là chọn LỜI ĐÁP, không quyết định chặn hay không — quyết định đó
    // là của mô hình. Có cả dạng không dấu vì người dùng hay gõ không dấu.
    private static readonly (string[] TuKhoa, string Dap)[] XaGiao =
    {
        (new[] { "cảm ơn", "cám ơn", "cam on", "camon", "thank", "tks", "thanks" },
            "Không có gì! Khi nào cần, bạn cứ hỏi tiếp về tài liệu nhé."),
        (new[] { "tạm biệt", "tam biet", "bye", "bai bai", "ngủ ngon", "ngu ngon", "gặp lại", "gap lai", "hẹn mai", "off" },
            "Chúc bạn học tốt! Lần sau mở lại cuộc trò chuyện này là hỏi tiếp được ngay."),
        (new[] { "bạn là ai", "ban la ai", "làm được gì", "lam duoc gi", "giúp được gì", "giup duoc gi", "tên gì",
                 "ten gi", "dùng sao", "dùng thế nào", "cách dùng", "người thật", "nguoi that", "hỗ trợ được gì" },
            "Mình là trợ lý học tập của Zenith. Mình trả lời dựa trên tài liệu bạn đang mở: giải thích khái niệm, "
            + "tóm tắt, so sánh, lấy ví dụ hay đặt câu hỏi ôn tập. Bạn thử hỏi một khái niệm trong tài liệu nhé."),
        (new[] { "mệt", "met qua", "chán", "chan qua", "nản", "nan qua", "buồn ngủ", "buon ngu", "khó quá", "kho qua",
                 "lo thi", "run", "áp lực", "huhu" },
            "Học lâu thấy mệt là chuyện bình thường. Nghỉ năm phút rồi quay lại, hoặc nhờ mình tóm tắt phần đang học "
            + "cho nhẹ đầu nhé."),
        (new[] { "chào", "chao", "hello", "hi", "hey", "alo", "hế lô", "yo" },
            "Chào bạn! Bạn muốn tìm hiểu phần nào trong tài liệu?"),
    };

    private static string ReplyForSmallTalk(string normalized)
    {
        // Từ khoá ngắn ("hi", "yo", "run", "off") phải đứng riêng thành một từ — không thì "chính" cũng chứa "hi".
        var tuDon = new HashSet<string>(System.Text.RegularExpressions.Regex.Split(normalized, @"[^\p{L}]+")
            .Where(x => x.Length > 0));
        foreach (var (tuKhoa, dap) in XaGiao)
            if (tuKhoa.Any(k => k.Length <= 3 ? tuDon.Contains(k) : normalized.Contains(k)))
                return dap;
        return "Mình đây. Bạn cứ hỏi tiếp về nội dung tài liệu nhé.";
    }

    /// <summary>Đọc "Chat:IntentFilter:Mode". Trống hoặc giá trị lạ ⇒ Shadow (an toàn: ghi nhận, không chặn).</summary>
    public static ChatIntentMode ParseMode(string? value)
        => Enum.TryParse<ChatIntentMode>(value?.Trim(), ignoreCase: true, out var m) && Enum.IsDefined(m)
            ? m : ChatIntentMode.Shadow;

    /// <summary>Đọc "Chat:IntentFilter:Threshold" (dấu chấm thập phân). Ngoài (0, 1] hoặc trống ⇒ dùng τ của mô hình.</summary>
    public static double? ParseThreshold(string? value)
        => double.TryParse(value, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var t)
           && t > 0 && t <= 1 ? t : null;
}
