using System.Buffers.Binary;
using System.Text;
using System.Text.Json;

namespace Zenith.Application.Features.Chat.Intent;

/// <summary>Kết quả dự đoán cho MỘT tin nhắn.</summary>
/// <param name="TopLabel">Nhãn có xác suất cao nhất (kể cả hoc_tap).</param>
/// <param name="BlockLabel">Nhãn KHÁC hoc_tap có xác suất cao nhất — dùng để chọn câu trả lời mẫu khi chặn.</param>
/// <param name="NonStudyProbability">1 − p(hoc_tap): tổng xác suất "không phải câu hỏi học".</param>
public sealed record MessageIntentPrediction(
    string NormalizedText,
    IReadOnlyList<string> Labels,
    double[] Probabilities,
    string TopLabel,
    string BlockLabel,
    double NonStudyProbability);

/// <summary>Một ca đối chiếu Python ↔ C# xuất kèm trong tệp mô hình (test đọc lại để so).</summary>
public sealed record MessageIntentParityCase(string Text, string Normalized, double[] Probabilities);

/// <summary>
/// 🆕 (2026-12-10, đợt 52) Bộ phân loại tin nhắn chat TỰ HUẤN LUYỆN.
/// 🔧 (2026-12-23, bản 1.2) TF-IDF n-gram ký tự 1–4 + n-gram từ 1–2 → một lớp ẩn ReLU → softmax 4 nhãn. Bản 1.1 là hồi quy
///    logistic (không lớp ẩn). Lớp ẩn cho phép học "tiếng Anh + hỏi kiến thức" khác "tiếng Anh + đòi lộ hướng dẫn", thứ mà
///    tổng có trọng số của từng n-gram không tách được.
/// 🔧 (2026-12-23, bản 1.3) Chuẩn hoá giữ nguyên chữ của các thứ tiếng khác (Hán, Nhật, Hàn, Nga, Thái…) thay vì đổi hết về ★.
/// 🔧 (2026-12-23, bản 1.4) Thêm ngưỡng riêng cho nhãn chèn lệnh, xem <see cref="ShouldBlock"/>.
/// 🔧 (2026-12-24, bản 1.6) Thêm nhánh VÉC-TƠ TỪ (<see cref="WordVectorBranch"/>), trộn điểm với nhánh n-gram. N-gram chỉ biết chữ đã gặp;
///    véc-tơ học từ văn bản không nhãn đặt "vé tàu" gần "vé xe", nên từ chưa có trong dữ liệu có nhãn vẫn đoán được.
///
/// Huấn luyện bằng Python (tools/ml/phan-loai-tin-nhan/huan_luyen.py), xuất trọng số ra JSON nhúng trong DLL; lớp này
/// cài lại PHẦN SUY LUẬN bằng C# thuần. Vì sao không gọi Python hay ONNX Runtime lúc chạy:
///   • Render gói miễn phí chỉ ~512 MB RAM, không có Python; thêm ONNX Runtime là thêm ~20 MB thư viện gốc cho một
///     phép nhân ma trận thưa mà vài chục dòng C# làm được.
///   • Suy luận là tra từ điển + cộng có trọng số: dưới 1 ms, không mạng, không tốn token — đúng mục đích là chặn
///     tin rác TRƯỚC khi chúng tiêu tiền.
///
/// ⚠️ Điều kiện để đúng: C# phải cho ra ĐÚNG từng n-gram như sklearn. Vì vậy mọi bảng ký tự (chữ hoa → thường,
/// khoảng trắng, ký tự bị xoá) đều ĐỌC TỪ JSON chứ không dùng ToLowerInvariant/char.IsWhiteSpace của .NET — hai hàm
/// đó khác Python ở vài ký tự Unicode hiếm. Test Dot52 so từng ca đối chiếu (trường "doi_chieu") tới sai số 1e-9.
///
/// Lớp bất biến sau khi nạp ⇒ dùng chung an toàn giữa các luồng (ChatIntentGate giữ một bản duy nhất).
/// </summary>
public sealed class MessageIntentModel
{
    /// <summary>LogicalName khai trong Zenith.Application.csproj.</summary>
    public const string EmbeddedResourceName = "Zenith.Application.MoHinhYDinh.json";

    private readonly Dictionary<char, char> _hoaThuong;
    private readonly HashSet<char> _duocGiu;
    private readonly HashSet<char> _khoangTrang;
    private readonly HashSet<char> _xoa;
    private readonly (int Dau, int Cuoi)[] _xoaKhoang;
    private readonly (int Dau, int Cuoi)[] _giuKhoang;
    private readonly char _kyTuLa;
    private readonly int _lapToiDa;
    private readonly int _nMin, _nMax;
    private readonly int _tuNMax;
    // Hai từ điển RIÊNG: n-gram ký tự "a" và từ "a" là hai đặc trưng khác nhau dù cùng chuỗi. Chỉ số của từ nối tiếp sau ký tự.
    private readonly Dictionary<string, int> _tuVung;
    private readonly Dictionary<string, int> _tuVungTu;
    private readonly double[] _idf;
    // Trọng số lớp ẩn lưu PHẲNG theo [đặc trưng, nơ-ron ẩn]: mỗi n-gram gặp được chỉ đọc một dải bộ nhớ liền. Dùng float vì
    // tệp lưu số thực 16 bit — đổi sang float là chính xác tuyệt đối mà tốn nửa bộ nhớ so với double.
    private readonly float[] _w1;
    private readonly double[] _b1;
    private readonly double[] _w2;   // [nơ-ron ẩn, nhãn]
    private readonly double[] _b2;
    private readonly int _an;
    private readonly int _passIndex;
    private readonly int _injectionIndex;
    private readonly HashSet<char> _ngatAmTiet;
    private readonly WordVectorBranch? _vec;

    public string Version { get; }
    public string? TrainedAt { get; }
    public IReadOnlyList<string> Labels { get; }
    public string PassLabel { get; }
    /// <summary>Ngưỡng τ chọn lúc huấn luyện (chặn nhầm hoc_tap ≤ 0,5% trên kiểm định chéo và bốn mức khác, xem MUC_* trong huan_luyen.py).</summary>
    public double Threshold { get; }
    /// <summary>
    /// 🆕 (bản 1.4) Ngưỡng riêng cho nhãn chèn lệnh; null với tệp mô hình cũ. Chèn lệnh là nhóm duy nhất đáng chặn khi mô hình chưa
    /// chắc tới mức τ: xã giao hay lạc đề lọt qua chỉ tốn một lượt gọi AI.
    /// </summary>
    public double? InjectionThreshold { get; }
    public int VocabularySize => _tuVung.Count + _tuVungTu.Count;
    /// <summary>Số nơ-ron lớp ẩn — trang quản trị hiển thị.</summary>
    public int HiddenSize => _an;
    public int WordNGramMax => _tuNMax;
    /// <summary>Số từ và cụm từ có véc-tơ; 0 với tệp mô hình trước bản 1.6.</summary>
    public int WordVectorCount => _vec?.Count ?? 0;
    public int NGramMin => _nMin;
    public int NGramMax => _nMax;
    /// <summary>Nguyên khối "chi_so" của tệp mô hình — trang quản trị hiển thị lại, không tự tính.</summary>
    public string MetricsJson { get; }
    public IReadOnlyList<MessageIntentParityCase> ParityCases { get; }

    private MessageIntentModel(JsonElement goc)
    {
        Version = goc.GetProperty("phien_ban").GetString()!;
        TrainedAt = goc.TryGetProperty("ngay_huan_luyen", out var ngay) ? ngay.GetString() : null;
        Labels = goc.GetProperty("nhan").EnumerateArray().Select(x => x.GetString()!).ToArray();
        PassLabel = goc.GetProperty("nhan_cho_qua").GetString()!;
        Threshold = goc.GetProperty("nguong").GetDouble();
        _passIndex = Array.IndexOf(Labels.ToArray(), PassLabel);
        if (_passIndex < 0) throw new InvalidDataException($"Nhãn cho qua '{PassLabel}' không có trong danh sách nhãn");

        _injectionIndex = Array.IndexOf(Labels.ToArray(), ChatIntentVerdict.ChenLenh);
        InjectionThreshold = _injectionIndex >= 0 && goc.TryGetProperty("nguong_chen_lenh", out var nc) && nc.ValueKind == JsonValueKind.Number
            ? nc.GetDouble() : null;

        var ch = goc.GetProperty("chuan_hoa");
        var thuong = ch.GetProperty("thuong").GetString()!;
        var hoa = ch.GetProperty("hoa").GetString()!;
        if (thuong.Length != hoa.Length) throw new InvalidDataException("Bảng chữ hoa/thường lệch độ dài");
        _hoaThuong = new Dictionary<char, char>(hoa.Length);
        for (var i = 0; i < hoa.Length; i++) _hoaThuong[hoa[i]] = thuong[i];
        _duocGiu = new HashSet<char>(thuong.Concat(ch.GetProperty("dau_cau").GetString()!));
        _khoangTrang = new HashSet<char>(ch.GetProperty("khoang_trang").GetString()!);
        _xoa = new HashSet<char>(ch.GetProperty("xoa").GetString()!);
        _xoaKhoang = DocKhoang(ch.GetProperty("xoa_khoang"));
        // Bản 1.3: các khối chữ giữ nguyên (Hán, Nhật, Hàn, Nga, Thái…). Tệp mô hình cũ không có ⇒ không giữ khối nào.
        _giuKhoang = ch.TryGetProperty("giu_khoang", out var gk) ? DocKhoang(gk) : Array.Empty<(int, int)>();
        _kyTuLa = ch.GetProperty("ky_tu_la").GetString()![0];
        _lapToiDa = ch.GetProperty("lap_toi_da").GetInt32();

        var dt = goc.GetProperty("dac_trung");
        if (dt.GetProperty("kieu").GetString() != "char_wb+tu")
            throw new InvalidDataException("Chỉ hỗ trợ đặc trưng char_wb+tu (bản 1.2 trở lên)");
        _nMin = dt.GetProperty("n_min").GetInt32();
        _nMax = dt.GetProperty("n_max").GetInt32();
        _tuNMax = dt.GetProperty("tu_n_max").GetInt32();
        _tuVung = DocTuVung(dt.GetProperty("tu_vung"), 0);
        _tuVungTu = DocTuVung(dt.GetProperty("tu_vung_tu"), _tuVung.Count);
        _idf = dt.GetProperty("idf").EnumerateArray().Select(x => x.GetDouble()).ToArray();

        var mang = goc.GetProperty("mang");
        if (mang.GetProperty("kich_hoat").GetString() != "relu") throw new InvalidDataException("Chỉ hỗ trợ kích hoạt relu");
        _an = mang.GetProperty("an").GetInt32();
        _b1 = mang.GetProperty("b1").EnumerateArray().Select(x => x.GetDouble()).ToArray();
        _b2 = mang.GetProperty("b2").EnumerateArray().Select(x => x.GetDouble()).ToArray();
        _w2 = mang.GetProperty("w2").EnumerateArray().SelectMany(h => h.EnumerateArray().Select(x => x.GetDouble())).ToArray();
        // w1 là khối số thực 16 bit little-endian mã hoá base64: gần một triệu số viết dạng chữ sẽ làm DLL phình ~4 lần.
        var tho = mang.GetProperty("w1").GetBytesFromBase64();
        var soDacTrung = _tuVung.Count + _tuVungTu.Count;
        if (tho.Length != soDacTrung * _an * 2 || _idf.Length != soDacTrung || _b1.Length != _an
            || _w2.Length != _an * Labels.Count || _b2.Length != Labels.Count)
            throw new InvalidDataException("Kích thước trọng số không khớp từ vựng/nhãn");
        _w1 = new float[soDacTrung * _an];
        for (var i = 0; i < _w1.Length; i++) _w1[i] = (float)BinaryPrimitives.ReadHalfLittleEndian(tho.AsSpan(i * 2, 2));

        // Ký tự cắt âm tiết: dấu cách, dấu câu và ★ — đúng NGAT_AM_TIET trong huan_luyen.py.
        _ngatAmTiet = new HashSet<char>(ch.GetProperty("dau_cau").GetString()!) { ' ', _kyTuLa };
        _vec = goc.TryGetProperty("vec_tu", out var vt) ? new WordVectorBranch(vt, Labels.Count) : null;

        MetricsJson = goc.TryGetProperty("chi_so", out var cs) ? cs.GetRawText() : "{}";
        ParityCases = goc.TryGetProperty("doi_chieu", out var dc)
            ? dc.EnumerateArray().Select(x => new MessageIntentParityCase(
                x.GetProperty("text").GetString()!,
                x.GetProperty("chuan_hoa").GetString()!,
                x.GetProperty("xac_suat").EnumerateArray().Select(p => p.GetDouble()).ToArray())).ToArray()
            : Array.Empty<MessageIntentParityCase>();
    }

    private static (int, int)[] DocKhoang(JsonElement mang)
        => mang.EnumerateArray().Select(k => (k[0].GetInt32(), k[1].GetInt32())).ToArray();

    private static Dictionary<string, int> DocTuVung(JsonElement mang, int batDau)
    {
        var ra = new Dictionary<string, int>(mang.GetArrayLength(), StringComparer.Ordinal);
        foreach (var g in mang.EnumerateArray())
            if (!ra.TryAdd(g.GetString()!, batDau + ra.Count)) throw new InvalidDataException($"Từ vựng trùng: '{g.GetString()}'");
        return ra;
    }

    public static MessageIntentModel Load(Stream json)
    {
        using var doc = JsonDocument.Parse(json);
        return new MessageIntentModel(doc.RootElement);
    }

    public static MessageIntentModel Load(string json)
    {
        using var doc = JsonDocument.Parse(json);
        return new MessageIntentModel(doc.RootElement);
    }

    /// <summary>Nạp tệp mô hình nhúng trong Zenith.Application.dll.</summary>
    public static MessageIntentModel LoadEmbedded()
    {
        using var s = typeof(MessageIntentModel).Assembly.GetManifestResourceStream(EmbeddedResourceName)
            ?? throw new FileNotFoundException($"Không thấy tài nguyên nhúng {EmbeddedResourceName}");
        return Load(s);
    }

    /// <summary>
    /// Chuẩn hoá — PHẢI khớp chuan_hoa() trong huan_luyen.py từng bước:
    /// NFKC → từng ký tự (theo code point): khoảng trắng → ' '; ký tự vô hình/điều khiển/dấu tổ hợp sót → xoá;
    /// chữ hoa → thường theo bảng (bảng này đổi luôn ngoặc cong → ", gạch dài → -); chữ/dấu câu trong bảng → giữ; chữ số ASCII → '0';
    /// chữ thuộc khối được giữ (Hán, Nhật, Hàn, Nga, Thái…) → giữ; còn lại (emoji) → ★.
    /// Sau đó gộp ký tự lặp quá <c>lap_toi_da</c> lần, gộp khoảng trắng, cắt hai đầu.
    /// </summary>
    public string Normalize(string? text)
    {
        if (string.IsNullOrEmpty(text)) return string.Empty;
        string s;
        // string.Normalize ném khi chuỗi có nửa cặp surrogate lạc (dữ liệu JSON gửi lên có thể có). Khi đó giữ nguyên
        // chuỗi: EnumerateRunes bên dưới đổi nửa cặp lạc thành U+FFFD, rơi vào nhánh ★ — không bao giờ ném ra ngoài.
        try { s = text.Normalize(NormalizationForm.FormKC); }
        catch (ArgumentException) { s = text; }

        var anhXa = new StringBuilder(s.Length);
        foreach (var rune in s.EnumerateRunes())
        {
            var cp = rune.Value;
            if (rune.IsBmp)
            {
                var c = (char)cp;
                if (_khoangTrang.Contains(c)) { anhXa.Append(' '); continue; }
                if (_xoa.Contains(c) || TrongKhoang(_xoaKhoang, cp)) continue;
                if (_hoaThuong.TryGetValue(c, out var t)) { anhXa.Append(t); continue; }
                if (_duocGiu.Contains(c)) { anhXa.Append(c); continue; }
                if (c is >= '0' and <= '9') { anhXa.Append('0'); continue; }
                if (TrongKhoang(_giuKhoang, cp)) { anhXa.Append(c); continue; }
            }
            // Ngoài mặt phẳng cơ bản (emoji…) hoặc ngoài bảng ⇒ MỘT ký hiệu ★ — một code point Python cũng là một ★.
            anhXa.Append(_kyTuLa);
        }

        var gon = new StringBuilder(anhXa.Length);
        char? truoc = null;
        var dem = 0;
        for (var i = 0; i < anhXa.Length; i++)
        {
            var c = anhXa[i];
            dem = c == truoc ? dem + 1 : 1;
            truoc = c;
            if (c == ' ' && dem > 1) continue;
            if (dem <= _lapToiDa) gon.Append(c);
        }
        return gon.ToString().Trim(' ');
    }

    private static bool TrongKhoang((int Dau, int Cuoi)[] khoang, int cp)
    {
        foreach (var (dau, cuoi) in khoang)
            if (cp >= dau && cp <= cuoi) return true;
        return false;
    }

    /// <summary>
    /// N-gram ký tự trong biên từ — chép đúng sklearn <c>_char_wb_ngrams</c>: mỗi từ đệm một dấu cách hai đầu; với mỗi
    /// n, nếu từ (đã đệm) ngắn hơn hoặc bằng n thì lấy nguyên từ MỘT lần rồi dừng hẳn (không xét n lớn hơn).
    /// Đầu vào đã chuẩn hoá nên chỉ còn ' ' là khoảng trắng.
    /// </summary>
    public static IEnumerable<string> NGrams(string normalized, int nMin, int nMax)
    {
        foreach (var tu in normalized.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            var w = " " + tu + " ";
            for (var n = nMin; n <= nMax; n++)
            {
                if (w.Length <= n) { yield return w; break; }
                for (var o = 0; o + n <= w.Length; o++) yield return w.Substring(o, n);
            }
        }
    }

    /// <summary>
    /// N-gram TỪ dài 1..nMax, tách đúng theo dấu cách (dấu câu dính liền từ nào thuộc từ đó — như lúc huấn luyện).
    /// Giữ được thứ tự từ mà n-gram ký tự 1–4 không thấy: "your instructions" khác "instructions for exercise".
    /// </summary>
    public static IEnumerable<string> WordNGrams(string normalized, int nMax)
    {
        var tu = normalized.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        for (var n = 1; n <= nMax; n++)
            for (var o = 0; o + n <= tu.Length; o++)
                yield return n == 1 ? tu[o] : string.Join(' ', tu, o, n);
    }

    /// <summary>🆕 (bản 1.6) Cắt chuỗi đã chuẩn hoá thành âm tiết, bỏ dấu câu và ★ — khớp tach_am_tiet() trong huan_luyen.py.</summary>
    private List<string> Syllables(string normalized)
    {
        var ra = new List<string>();
        var dau = -1;
        for (var i = 0; i <= normalized.Length; i++)
        {
            var ngat = i == normalized.Length || _ngatAmTiet.Contains(normalized[i]);
            if (!ngat) { if (dau < 0) dau = i; continue; }
            if (dau >= 0) { ra.Add(normalized[dau..i]); dau = -1; }
        }
        return ra;
    }

    /// <summary>
    /// Luật chặn của mô hình — khớp quyet_dinh() trong huan_luyen.py: 1 − p(hoc_tap) ≥ τ, hoặc p(chen_lenh) ≥ ngưỡng riêng.
    /// Khi chặn theo vế sau thì <see cref="MessageIntentPrediction.BlockLabel"/> chắc chắn là chen_lenh, vì ngưỡng riêng luôn ≥ 0,5.
    /// </summary>
    public bool ShouldBlock(MessageIntentPrediction p)
        => p.NonStudyProbability >= Threshold || (InjectionThreshold is { } nguong && p.Probabilities[_injectionIndex] >= nguong);

    public MessageIntentPrediction Predict(string? text)
    {
        var s = Normalize(text);
        var soNhan = Labels.Count;

        // Đếm tần suất n-gram có trong từ vựng (n-gram lạ bị bỏ qua, như TfidfVectorizer.transform).
        var dem = new Dictionary<int, int>();
        foreach (var g in NGrams(s, _nMin, _nMax))
            if (_tuVung.TryGetValue(g, out var j))
                dem[j] = dem.TryGetValue(j, out var c) ? c + 1 : 1;
        foreach (var g in WordNGrams(s, _tuNMax))
            if (_tuVungTu.TryGetValue(g, out var j))
                dem[j] = dem.TryGetValue(j, out var c) ? c + 1 : 1;

        // tf con = 1 + ln(tf) (sublinear_tf) × idf, rồi chuẩn hoá L2.
        var dacTrung = new List<(int J, double V)>(dem.Count);
        var tongBinhPhuong = 0.0;
        foreach (var (j, c) in dem)
        {
            var v = (1.0 + Math.Log(c)) * _idf[j];
            dacTrung.Add((j, v));
            tongBinhPhuong += v * v;
        }
        var chuan = Math.Sqrt(tongBinhPhuong);

        // Lớp ẩn: z = x·W1 + b1, qua ReLU.
        var an = (double[])_b1.Clone();
        foreach (var (j, v0) in dacTrung)
        {
            var v = chuan > 0 ? v0 / chuan : v0;
            var goc = j * _an;
            for (var h = 0; h < _an; h++) an[h] += v * _w1[goc + h];
        }
        // Lớp ra: điểm = ReLU(z)·W2 + b2.
        var diem = (double[])_b2.Clone();
        for (var h = 0; h < _an; h++)
            if (an[h] > 0)
                for (var k = 0; k < soNhan; k++) diem[k] += an[h] * _w2[h * soNhan + k];

        // Bản 1.6: trộn với nhánh véc-tơ từ TRƯỚC softmax.
        _vec?.Blend(Syllables(s), diem);

        // Softmax trừ max để không tràn số với điểm lớn.
        var max = diem.Max();
        var p = new double[soNhan];
        var tong = 0.0;
        for (var k = 0; k < soNhan; k++) { p[k] = Math.Exp(diem[k] - max); tong += p[k]; }
        for (var k = 0; k < soNhan; k++) p[k] /= tong;

        var top = 0;
        for (var k = 1; k < soNhan; k++) if (p[k] > p[top]) top = k;
        // Nhãn chặn: lớn nhất trong các nhãn ≠ hoc_tap; hoà thì lấy chỉ số lớn hơn — đúng max((p, k)) của Python.
        var chan = -1;
        for (var k = 0; k < soNhan; k++)
            if (k != _passIndex && (chan < 0 || p[k] >= p[chan])) chan = k;

        return new MessageIntentPrediction(s, Labels, p, Labels[top], Labels[chan], 1.0 - p[_passIndex]);
    }
}
