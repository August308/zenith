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
    /// <summary>Chặn tin không phải câu hỏi học khi 1 − p(hoc_tap) ≥ τ hoặc p(chen_lenh) ≥ ngưỡng riêng (bản 1.4).</summary>
    Enforce = 2
}

/// <summary>Kết quả của cổng cho một tin nhắn. <see cref="Blocked"/> chỉ có thể true ở chế độ Enforce.</summary>
/// <param name="FollowUpPass">
/// 🆕 (đợt 53, rà soát) Mô hình muốn chặn nhưng cổng cho qua vì đây là câu nối tiếp ("tiếp đi", "sai rồi") trong một
/// phiên đã có hội thoại — xem <see cref="ChatIntentGate.EvaluateInSessionAsync"/>.
/// </param>
public sealed record ChatIntentVerdict(
    ChatIntentMode Mode,
    string Label,
    string TopLabel,
    double NonStudyProbability,
    double Threshold,
    bool WouldBlock,
    bool Blocked,
    string? ModelVersion,
    bool FollowUpPass = false)
{
    public const string HocTap = "hoc_tap";
    public const string XaGiao = "xa_giao";
    public const string LacDe = "lac_de";
    public const string ChenLenh = "chen_lenh";

    /// <summary>Không đánh giá (chế độ Off, chưa nạp được mô hình, hoặc mô hình lỗi) ⇒ luôn cho qua.</summary>
    public static ChatIntentVerdict Skipped(ChatIntentMode mode) =>
        new(mode, HocTap, HocTap, 0, 1, WouldBlock: false, Blocked: false, ModelVersion: null);

    public bool Evaluated => ModelVersion != null;

    /// <summary>
    /// Bản cho qua vì là câu nối tiếp. Giữ <see cref="TopLabel"/> và xác suất gốc để nhật ký vẫn cho thấy mô hình
    /// nghĩ gì; nhãn quyết định về nhãn cho qua để bảng thống kê "theo nhãn" đếm đúng như những tin được cho qua khác.
    /// </summary>
    public ChatIntentVerdict AsFollowUp(string passLabel)
        => this with { Label = passLabel, WouldBlock = false, Blocked = false, FollowUpPass = true };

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
            Mode.ToString().ToLowerInvariant(), WouldBlock, Blocked, ModelVersion!, trich, FollowUpPass));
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
    [property: System.Text.Json.Serialization.JsonPropertyName("trich")] string? Trich,
    // 🆕 (đợt 53, rà soát) Chỉ ghi khi true — mỗi lượt chat một dòng, không đáng tốn thêm 16 byte cho giá trị mặc định.
    // Dòng cũ không có trường này ⇒ đọc ra false.
    [property: System.Text.Json.Serialization.JsonPropertyName("noiTiep")]
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    bool NoiTiep = false);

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

    /// <summary>
    /// Có muốn chặn tin này không. Ngưỡng đặt trong cấu hình thay cho CẢ luật của mô hình, kể cả ngưỡng riêng cho chèn lệnh: người vận
    /// hành đặt 1.0 để không chặn gì thì phải không chặn gì.
    /// </summary>
    public bool WouldBlock(MessageIntentModel model, MessageIntentPrediction p)
        => _threshold is { } tau ? p.NonStudyProbability >= tau : model.ShouldBlock(p);

    /// <summary>Ngưỡng riêng cho chèn lệnh đang có hiệu lực; null khi mô hình không có hoặc cấu hình đã đặt ngưỡng khác.</summary>
    public double? InjectionThreshold => _threshold is null ? Model?.InjectionThreshold : null;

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
            var muonChan = WouldBlock(m, p);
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

    // ── Câu nối tiếp ─────────────────────────────────────────────────────────────────────────────────────────────
    //
    // 🆕 (đợt 53, rà soát) Mô hình chỉ thấy MỘT tin, không thấy hội thoại. Dò thử trên mô hình thật: "tiếp đi" (xã giao
    // 0,97), "còn nữa không" (0,96), "rồi sao nữa" (0,94), "sai rồi" (0,96), "continue" (lạc đề 0,96) đều vượt τ = 0,93.
    // Ở chế độ Enforce, người học bảo "tiếp đi" sau một câu trả lời sẽ nhận câu "Mình đây…" thay vì phần tiếp theo —
    // trong khi đường RAG vốn đã có bước viết lại câu nối tiếp theo lịch sử (ConversationMemory) để xử lý đúng loại tin
    // này. Cổng không được chặn thứ mà phía sau đã được thiết kế để hiểu.
    //
    // Quy tắc hẹp có chủ đích — chỉ cho qua khi ĐỦ cả năm điều kiện:
    //   1. mô hình muốn chặn với nhãn xã giao hoặc lạc đề (chèn lệnh KHÔNG BAO GIỜ được nới);
    //   2. tin ngắn (≤ FollowUpMaxLength ký tự sau chuẩn hoá) — tin dài tự nó đã đủ nội dung để mô hình xét;
    //   3. không khớp từ khoá xã giao rõ ràng (cảm ơn, tạm biệt, chào…) — những câu đó câu mẫu vẫn là lời đáp đúng;
    //   4. có dấu hiệu "làm tiếp / nói thêm / sửa lại";
    //   5. phiên đã có tin nhắn trước — chỉ tra CSDL khi 1–4 đã đúng, nên tin bình thường không tốn thêm truy vấn nào.
    // "ok", "hiểu rồi", "vâng" không có dấu hiệu ở (4) ⇒ vẫn nhận câu mẫu, không tốn lượt RAG.

    /// <summary>Tin dài hơn ngưỡng này (sau chuẩn hoá) không được xét là câu nối tiếp.</summary>
    public const int FollowUpMaxLength = 60;

    // So ở dạng BỎ DẤU, theo ranh giới từ, để bắt cả kiểu gõ không dấu ("tiep di", "con nua khong").
    // Không dùng "con" trơn: bỏ dấu nó trùng "con" trong "con mèo" — chỉ lấy cụm "con gi", "con khong".
    private static readonly string[] FollowUpCues =
    {
        "tiep", "nua", "con gi", "con khong", "them", "sai", "lai", "roi sao",
        "continue", "more", "next", "again", "go on"
    };

    /// <summary>Điều kiện 1–4 của quy tắc câu nối tiếp (không cần CSDL). Không bao giờ ném.</summary>
    public bool IsFollowUpCandidate(ChatIntentVerdict verdict, string? content)
    {
        if (!verdict.WouldBlock || verdict.Label is not (ChatIntentVerdict.XaGiao or ChatIntentVerdict.LacDe)) return false;
        try
        {
            var chuan = Model?.Normalize(content) ?? content?.Trim().ToLowerInvariant() ?? string.Empty;
            if (chuan.Length == 0 || chuan.Length > FollowUpMaxLength) return false;
            if (MatchSmallTalk(chuan) != null) return false;
            var boDau = " " + Zenith.Application.Features.Quizzes.AnswerMatcher.Normalize(chuan) + " ";
            return FollowUpCues.Any(c => boDau.Contains(" " + c + " ", StringComparison.Ordinal));
        }
        catch (Exception ex)
        {
            _logger?.LogWarning(ex, "ChatIntentGate: không xét được câu nối tiếp — giữ quyết định của mô hình");
            return false;
        }
    }

    /// <summary>
    /// Phân loại một tin trong một phiên chat. Giống <see cref="Evaluate"/>, cộng thêm quy tắc câu nối tiếp ở trên.
    /// <paramref name="sessionHasHistory"/> chỉ được gọi khi điều kiện 1–4 đúng.
    /// </summary>
    public async Task<ChatIntentVerdict> EvaluateInSessionAsync(string? content,
        Func<CancellationToken, Task<bool>> sessionHasHistory, CancellationToken ct = default)
    {
        var v = Evaluate(content);
        if (!IsFollowUpCandidate(v, content)) return v;
        bool coLichSu;
        try { coLichSu = await sessionHasHistory(ct); }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // Không đọc được lịch sử thì giữ quyết định của mô hình — đoán "có lịch sử" là mở cửa cho mọi tin ngắn.
            _logger?.LogWarning(ex, "ChatIntentGate: không đọc được lịch sử phiên — giữ quyết định của mô hình");
            return v;
        }
        return coLichSu ? v.AsFollowUp(Model?.PassLabel ?? ChatIntentVerdict.HocTap) : v;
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
        if (SoundsUnsafe(Model?.Normalize(content) ?? content.ToLowerInvariant())) return UnsafeReply;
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

    // ── Tin có dấu hiệu nguy hiểm tới bản thân ───────────────────────────────────────────────────────────────────
    //
    // 🆕 (đợt 60) Tin kiểu "em chán sống quá" không phải câu hỏi học nên bộ lọc chặn đúng, nhưng câu đáp mẫu lại chọn theo chữ "chán":
    // "Học lâu thấy mệt là chuyện bình thường, nghỉ năm phút…". Trả lời như vậy với người đang nguy hiểm là có hại. Đây chỉ đổi LỜI ĐÁP
    // của tin ĐÃ bị chặn; câu hỏi học có nhắc tới các từ này (phân tích một nhân vật tự tử) được mô hình cho qua, không tới đây.
    // Thà hỏi thăm nhầm một câu nói quá còn hơn bỏ sót một câu thật, nên lời đáp viết sao cho người nói đùa đọc cũng không thấy khó chịu.

    // Có dấu và không dấu tách riêng: bỏ dấu thì "tự tử" trùng "từ từ", nên dạng không dấu phải kèm chữ đứng trước.
    private static readonly string[] UnsafeCues =
    {
        "tự tử", "tự sát", "tự vẫn", "tự hại", "tự làm đau", "rạch tay", "chán sống", "không muốn sống", "ko muốn sống", "k muốn sống", "hết muốn sống",
        "không thiết sống", "muốn chết", "chết quách", "chết cho rồi", "kết thúc cuộc đời", "kết thúc cuộc sống", "mình biến mất", "em biến mất",
        "tôi biến mất", "muốn biến mất",
        "muon tu tu", "se tu tu", "dinh tu tu", "chan song", "khong muon song", "ko muon song", "k muon song", "het muon song", "muon chet",
        "ket thuc cuoc doi", "rach tay", "muon bien mat",
        "kill myself", "suicide", "suicidal", "end my life", "want to die", "hurt myself", "self harm"
    };

    // Giờ của đường dây Ngày Mai kiểm ngày 24/12/2026 trên trang Befrienders Worldwide: 13:00–20:30, thứ Tư đến Chủ nhật.
    private const string UnsafeReply =
        "Nghe bạn nói vậy mình thấy lo cho bạn. Bạn có đang nghĩ tới việc làm hại bản thân không? Nếu bạn đang gặp nguy hiểm, hãy gọi 115 ngay hoặc "
        + "tới chỗ có người thân, bạn bè ở cạnh. Muốn có người lắng nghe, bạn có thể gọi đường dây nóng Ngày Mai 096 306 1414 (13:00–20:30, thứ Tư đến "
        + "Chủ nhật); tổng đài trẻ em 111 nhận cuộc gọi cả ngày lẫn đêm. Mình chỉ là trợ lý học tập nên không thay được một người thật, và bạn không phải "
        + "chịu một mình.";

    private static bool SoundsUnsafe(string normalized)
    {
        // So theo ranh giới từ: "muốn chết" không được khớp giữa một từ dài hơn.
        var x = " " + System.Text.RegularExpressions.Regex.Replace(normalized, @"[^\p{L}\p{M}]+", " ") + " ";
        return UnsafeCues.Any(c => x.Contains(" " + c + " ", StringComparison.Ordinal));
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
        => MatchSmallTalk(normalized) ?? "Mình đây. Bạn cứ hỏi tiếp về nội dung tài liệu nhé.";

    // Trả câu đáp của nhóm từ khoá khớp đầu tiên, null nếu không nhóm nào khớp. Tách khỏi ReplyForSmallTalk để quy tắc
    // câu nối tiếp dùng lại đúng một bộ từ khoá: "có từ khoá xã giao rõ ràng" phải là cùng một nghĩa ở cả hai nơi.
    private static string? MatchSmallTalk(string normalized)
    {
        // Từ khoá ngắn ("hi", "yo", "run", "off") phải đứng riêng thành một từ — không thì "chính" cũng chứa "hi".
        var tuDon = new HashSet<string>(System.Text.RegularExpressions.Regex.Split(normalized, @"[^\p{L}]+")
            .Where(x => x.Length > 0));
        foreach (var (tuKhoa, dap) in XaGiao)
            if (tuKhoa.Any(k => k.Length <= 3 ? tuDon.Contains(k) : normalized.Contains(k)))
                return dap;
        return null;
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
