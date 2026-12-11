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
/// 🆕 (2026-12-10, đợt 52) Bộ phân loại tin nhắn chat TỰ HUẤN LUYỆN — TF-IDF n-gram ký tự + hồi quy logistic đa lớp.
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
    private readonly char _kyTuLa;
    private readonly int _lapToiDa;
    private readonly int _nMin, _nMax;
    private readonly Dictionary<string, int> _tuVung;
    private readonly double[] _idf;
    // Trọng số lưu PHẲNG theo [đặc trưng, nhãn]: mỗi n-gram gặp được cộng vào cả 4 điểm trên cùng một dải bộ nhớ liền.
    private readonly double[] _w;
    private readonly double[] _chan;
    private readonly int _passIndex;

    public string Version { get; }
    public string? TrainedAt { get; }
    public IReadOnlyList<string> Labels { get; }
    public string PassLabel { get; }
    /// <summary>Ngưỡng τ chọn lúc huấn luyện (tỉ lệ chặn nhầm hoc_tap ≤ 1% trên kiểm định chéo).</summary>
    public double Threshold { get; }
    public int VocabularySize => _tuVung.Count;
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

        var ch = goc.GetProperty("chuan_hoa");
        var thuong = ch.GetProperty("thuong").GetString()!;
        var hoa = ch.GetProperty("hoa").GetString()!;
        if (thuong.Length != hoa.Length) throw new InvalidDataException("Bảng chữ hoa/thường lệch độ dài");
        _hoaThuong = new Dictionary<char, char>(hoa.Length);
        for (var i = 0; i < hoa.Length; i++) _hoaThuong[hoa[i]] = thuong[i];
        _duocGiu = new HashSet<char>(thuong.Concat(ch.GetProperty("dau_cau").GetString()!));
        _khoangTrang = new HashSet<char>(ch.GetProperty("khoang_trang").GetString()!);
        _xoa = new HashSet<char>(ch.GetProperty("xoa").GetString()!);
        _xoaKhoang = ch.GetProperty("xoa_khoang").EnumerateArray()
            .Select(k => (k[0].GetInt32(), k[1].GetInt32())).ToArray();
        _kyTuLa = ch.GetProperty("ky_tu_la").GetString()![0];
        _lapToiDa = ch.GetProperty("lap_toi_da").GetInt32();

        var dt = goc.GetProperty("dac_trung");
        if (dt.GetProperty("kieu").GetString() != "char_wb")
            throw new InvalidDataException("Chỉ hỗ trợ đặc trưng char_wb");
        _nMin = dt.GetProperty("n_min").GetInt32();
        _nMax = dt.GetProperty("n_max").GetInt32();
        var tuVung = dt.GetProperty("tu_vung");
        _tuVung = new Dictionary<string, int>(tuVung.GetArrayLength(), StringComparer.Ordinal);
        var j = 0;
        foreach (var g in tuVung.EnumerateArray()) _tuVung[g.GetString()!] = j++;
        _idf = dt.GetProperty("idf").EnumerateArray().Select(x => x.GetDouble()).ToArray();

        var hq = goc.GetProperty("hoi_quy");
        var heSo = hq.GetProperty("he_so").EnumerateArray()
            .Select(hang => hang.EnumerateArray().Select(x => x.GetDouble()).ToArray()).ToArray();
        _chan = hq.GetProperty("chan").EnumerateArray().Select(x => x.GetDouble()).ToArray();
        var soNhan = Labels.Count;
        if (heSo.Length != soNhan || _chan.Length != soNhan || _idf.Length != _tuVung.Count
            || heSo.Any(h => h.Length != _tuVung.Count))
            throw new InvalidDataException("Kích thước trọng số không khớp từ vựng/nhãn");
        _w = new double[_tuVung.Count * soNhan];
        for (var f = 0; f < _tuVung.Count; f++)
            for (var k = 0; k < soNhan; k++)
                _w[f * soNhan + k] = heSo[k][f];

        MetricsJson = goc.TryGetProperty("chi_so", out var cs) ? cs.GetRawText() : "{}";
        ParityCases = goc.TryGetProperty("doi_chieu", out var dc)
            ? dc.EnumerateArray().Select(x => new MessageIntentParityCase(
                x.GetProperty("text").GetString()!,
                x.GetProperty("chuan_hoa").GetString()!,
                x.GetProperty("xac_suat").EnumerateArray().Select(p => p.GetDouble()).ToArray())).ToArray()
            : Array.Empty<MessageIntentParityCase>();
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
    /// chữ hoa → thường theo bảng; chữ/dấu câu trong bảng → giữ; chữ số ASCII → '0'; còn lại → ★.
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
                if (_xoa.Contains(c) || TrongKhoangXoa(cp)) continue;
                if (_hoaThuong.TryGetValue(c, out var t)) { anhXa.Append(t); continue; }
                if (_duocGiu.Contains(c)) { anhXa.Append(c); continue; }
                if (c is >= '0' and <= '9') { anhXa.Append('0'); continue; }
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

    private bool TrongKhoangXoa(int cp)
    {
        foreach (var (dau, cuoi) in _xoaKhoang)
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

    public MessageIntentPrediction Predict(string? text)
    {
        var s = Normalize(text);
        var soNhan = Labels.Count;

        // Đếm tần suất n-gram có trong từ vựng (n-gram lạ bị bỏ qua, như TfidfVectorizer.transform).
        var dem = new Dictionary<int, int>();
        foreach (var g in NGrams(s, _nMin, _nMax))
            if (_tuVung.TryGetValue(g, out var j))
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

        var diem = new double[soNhan];
        foreach (var (j, v0) in dacTrung)
        {
            var v = chuan > 0 ? v0 / chuan : v0;
            var goc = j * soNhan;
            for (var k = 0; k < soNhan; k++) diem[k] += v * _w[goc + k];
        }
        for (var k = 0; k < soNhan; k++) diem[k] += _chan[k];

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
