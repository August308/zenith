using System.Buffers.Binary;
using System.Text.Json;

namespace Zenith.Application.Features.Chat.Intent;

/// <summary>
/// 🆕 (2026-12-24, đợt 64 — bộ lọc bản 1.6) Nhánh VÉC-TƠ TỪ của bộ phân loại tin nhắn: trung bình có trọng số các véc-tơ từ trong câu → một lớp ẩn ReLU → điểm 4 nhãn.
///
/// Véc-tơ học bằng Python (tools/ml/phan-loai-tin-nhan/hoc_vec_to.py) từ báo, bản dịch và bình luận tiếng Việt không nhãn, lượng tử về số nguyên 8 bit: 20.000 từ và
/// cụm từ × 64 chiều chỉ tốn 1,3 MB bộ nhớ, không cần thư viện ngoài.
///
/// Vì sao TRỘN ĐIỂM chứ không nối véc-tơ vào đầu vào của nhánh n-gram: nối vào thì lúc học mạng gần như bỏ qua véc-tơ (n-gram đã đủ thuộc bài), câu từ nguồn lạ không khá hơn.
/// Tỉ trọng của nhánh này tỉ lệ với ĐỘ PHỦ (phần âm tiết có véc-tơ): câu tiếng Trung hay tiếng Thái phủ 0% thì kết quả đúng bằng nhánh n-gram.
/// </summary>
internal sealed class WordVectorBranch
{
    private readonly Dictionary<string, int> _tu;
    private readonly sbyte[] _q;        // [từ, chiều]
    private readonly float[] _heSo;     // bước lượng tử × trọng số tần suất của từng từ
    private readonly int _chieu, _an, _soNhan;
    private readonly double _phong, _tiLe;
    private readonly float[] _w1;       // [chiều, nơ-ron ẩn]
    private readonly double[] _b1, _w2, _b2;

    public int Count => _tu.Count;

    public WordVectorBranch(JsonElement g, int soNhan)
    {
        _soNhan = soNhan;
        _chieu = g.GetProperty("chieu").GetInt32();
        _an = g.GetProperty("an").GetInt32();
        _phong = g.GetProperty("phong").GetDouble();
        _tiLe = g.GetProperty("ti_le").GetDouble();
        var tu = g.GetProperty("tu");
        _tu = new Dictionary<string, int>(tu.GetArrayLength(), StringComparer.Ordinal);
        foreach (var t in tu.EnumerateArray())
            if (!_tu.TryAdd(t.GetString()!, _tu.Count)) throw new InvalidDataException($"Bảng véc-tơ có từ trùng: '{t.GetString()}'");

        var q = g.GetProperty("q").GetBytesFromBase64();
        var heSo = g.GetProperty("he_so").GetBytesFromBase64();
        var w1 = g.GetProperty("w1").GetBytesFromBase64();
        _b1 = g.GetProperty("b1").EnumerateArray().Select(x => x.GetDouble()).ToArray();
        _b2 = g.GetProperty("b2").EnumerateArray().Select(x => x.GetDouble()).ToArray();
        _w2 = g.GetProperty("w2").EnumerateArray().SelectMany(h => h.EnumerateArray().Select(x => x.GetDouble())).ToArray();
        if (q.Length != _tu.Count * _chieu || heSo.Length != _tu.Count * 4 || w1.Length != _chieu * _an * 2 || _b1.Length != _an || _w2.Length != _an * soNhan || _b2.Length != soNhan)
            throw new InvalidDataException("Kích thước nhánh véc-tơ từ không khớp");

        _q = new sbyte[q.Length];
        Buffer.BlockCopy(q, 0, _q, 0, q.Length);
        _heSo = new float[_tu.Count];
        for (var i = 0; i < _heSo.Length; i++) _heSo[i] = BinaryPrimitives.ReadSingleLittleEndian(heSo.AsSpan(i * 4, 4));
        _w1 = new float[_chieu * _an];
        for (var i = 0; i < _w1.Length; i++) _w1[i] = (float)BinaryPrimitives.ReadHalfLittleEndian(w1.AsSpan(i * 2, 2));
    }

    /// <summary>Trộn vào <paramref name="diem"/> (điểm của nhánh n-gram, trước softmax): (1 − w)·n-gram + w·véc-tơ, w = tỉ lệ × độ phủ. Khớp tron() trong huan_luyen.py.</summary>
    public void Blend(IReadOnlyList<string> amTiet, double[] diem)
    {
        var v = new double[_chieu];
        var don = 0;
        var coTu = false;
        foreach (var t in amTiet)
            if (_tu.TryGetValue(t, out var j)) { Cong(v, j); don++; coTu = true; }
        for (var i = 0; i + 1 < amTiet.Count; i++)
            if (_tu.TryGetValue(amTiet[i] + "_" + amTiet[i + 1], out var j)) { Cong(v, j); coTu = true; }
        if (!coTu) return;                       // độ phủ 0 ⇒ giữ nguyên điểm n-gram

        var dai = Math.Sqrt(v.Sum(x => x * x));
        var an = (double[])_b1.Clone();
        for (var i = 0; i < _chieu; i++)
        {
            var x = (dai > 0 ? v[i] / dai : v[i]) * _phong;
            for (var h = 0; h < _an; h++) an[h] += x * _w1[i * _an + h];
        }

        var w = _tiLe * don / amTiet.Count;
        for (var k = 0; k < _soNhan; k++)
        {
            var d = _b2[k];
            for (var h = 0; h < _an; h++)
                if (an[h] > 0) d += an[h] * _w2[h * _soNhan + k];
            diem[k] = (1 - w) * diem[k] + w * d;
        }
    }

    private void Cong(double[] v, int j)
    {
        double heSo = _heSo[j];
        for (var i = 0; i < _chieu; i++) v[i] += _q[j * _chieu + i] * heSo;
    }
}
