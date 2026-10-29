using System.Text.Json;

namespace Zenith.Application.Features.Exams;

/// <summary>
/// 🆕 (2026-10-08, đợt 24) MA TRẬN ĐỀ (bảng đặc tả) — mỗi dòng nói "rút N câu thuộc CHỦ ĐỀ này ở MỨC ĐỘ
/// này, mỗi câu P điểm". Lớp này kiểm ma trận, đối chiếu với kho, và RÚT câu.
///
/// ━━ MÔ HÌNH ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
/// Theo cách làm phổ biến của các bộ quy định biên soạn ngân hàng câu hỏi: ngân hàng được chia thành
/// các KHO câu hỏi tương đương nhau (cùng chủ đề, cùng mức độ); ma trận quy định số câu rút từ mỗi
/// kho; rút trong một kho là ngẫu nhiên vì các câu trong kho coi như thay thế được cho nhau.
/// Ở đây "kho" = cặp (chủ đề, mức độ) — không cần bảng riêng.
///
/// ━━ RÚT TẤT ĐỊNH ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
/// Cùng (ma trận, kho, hạt giống) ⇒ cùng đề. "Rút lại" nghĩa là đổi hạt giống, không phải bấm lại.
/// Nhờ vậy test được, và giảng viên xem trước đúng cái sẽ được lưu.
/// </summary>
public static class ExamBlueprint
{
    public const int MaxRows = 40;
    public const int MaxQuestions = 100;
    public const int MinDurationMinutes = 5;
    public const int MaxDurationMinutes = 240;
    public const double MinPoints = 0.25;
    public const double MaxPoints = 10;

    public sealed record Row(string Topic, int Level, int Count, double Points = 1);

    /// <summary>Một câu ĐÃ DUYỆT trong kho, đủ thông tin để rút.</summary>
    public sealed record PoolItem(Guid Id, string Topic, int Level);

    public sealed record Shortage(string Topic, int Level, int Wanted, int Available);

    public sealed record DrawnItem(Guid Id, double Points);

    public sealed record DrawResult(List<DrawnItem> Picked, List<Shortage> Shortages)
    {
        public bool IsComplete => Shortages.Count == 0;
    }

    /// <summary>
    /// Gọn ma trận: chuẩn chủ đề, kẹp mức độ và điểm, bỏ dòng 0 câu, GỘP các dòng trùng ô (cùng chủ đề
    /// + mức độ). Phải gộp trước khi rút — hai dòng cùng ô mà rút riêng thì dòng sau có thể rút lại
    /// đúng những câu dòng trước đã lấy.
    /// </summary>
    public static List<Row> Normalize(IEnumerable<Row>? rows)
    {
        var theoO = new Dictionary<string, Row>(StringComparer.Ordinal);
        var thuTu = new List<string>();

        foreach (var r in rows ?? Enumerable.Empty<Row>())
        {
            if (r == null || r.Count <= 0) continue;
            var chuDe = BankRules.NormalizeTopic(r.Topic);
            var muc = BankRules.ClampLevel(r.Level);
            var diem = double.IsFinite(r.Points) ? Math.Clamp(r.Points, MinPoints, MaxPoints) : 1;
            var khoa = CellKey(chuDe, muc);

            if (theoO.TryGetValue(khoa, out var cu))
            {
                // Hai dòng cùng ô nhưng khác điểm: giữ điểm của dòng ĐẦU. Không lấy trung bình —
                // một con số không ai gõ vào sẽ xuất hiện trên đề.
                theoO[khoa] = cu with { Count = cu.Count + r.Count };
            }
            else
            {
                theoO[khoa] = new Row(chuDe, muc, r.Count, diem);
                thuTu.Add(khoa);
            }
        }

        return thuTu.Select(k => theoO[k]).ToList();
    }

    public static string CellKey(string? topic, int level) => BankRules.TopicKey(topic) + "#" + BankRules.ClampLevel(level);

    public static int TotalQuestions(IEnumerable<Row> rows) => rows.Sum(r => Math.Max(0, r.Count));

    public static double TotalPoints(IEnumerable<Row> rows) => rows.Sum(r => Math.Max(0, r.Count) * r.Points);

    public static List<string> Validate(IReadOnlyList<Row> normalizedRows, int durationMinutes)
    {
        var loi = new List<string>();
        if (normalizedRows.Count == 0) loi.Add("Ma trận đề chưa có dòng nào — nhập số câu cho ít nhất một ô.");
        if (normalizedRows.Count > MaxRows) loi.Add($"Ma trận có tối đa {MaxRows} ô.");

        var tong = TotalQuestions(normalizedRows);
        if (tong > MaxQuestions) loi.Add($"Một đề có tối đa {MaxQuestions} câu (ma trận đang đòi {tong}).");

        if (durationMinutes < MinDurationMinutes || durationMinutes > MaxDurationMinutes)
            loi.Add($"Thời gian làm bài phải từ {MinDurationMinutes} đến {MaxDurationMinutes} phút.");
        return loi;
    }

    /// <summary>Số câu đã duyệt đang có ở mỗi ô — để giao diện hiện "còn 12 câu" cạnh ô nhập.</summary>
    public static Dictionary<string, int> Availability(IEnumerable<PoolItem> pool)
    {
        var dem = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var p in pool)
        {
            var k = CellKey(p.Topic, p.Level);
            dem[k] = dem.TryGetValue(k, out var c) ? c + 1 : 1;
        }
        return dem;
    }

    /// <summary>
    /// Rút câu theo ma trận. Ô nào kho không đủ thì rút HẾT những gì có và ghi vào Shortages — nơi gọi
    /// quyết định dừng hay cho giảng viên xem bản thiếu; hàm này không tự lấp bằng câu của ô khác (một
    /// đề "đủ số câu" nhưng sai ma trận là đề sai mà trông như đúng).
    /// </summary>
    public static DrawResult Draw(IReadOnlyList<Row> normalizedRows, IEnumerable<PoolItem> pool, long seed, IReadOnlyCollection<Guid>? exclude = null)
    {
        var theoO = new Dictionary<string, List<PoolItem>>(StringComparer.Ordinal);
        foreach (var p in pool)
        {
            if (exclude != null && exclude.Contains(p.Id)) continue;
            var k = CellKey(p.Topic, p.Level);
            if (!theoO.TryGetValue(k, out var ds)) theoO[k] = ds = new List<PoolItem>();
            ds.Add(p);
        }

        var rut = new List<DrawnItem>();
        var thieu = new List<Shortage>();

        for (var i = 0; i < normalizedRows.Count; i++)
        {
            var dong = normalizedRows[i];
            var ungVien = theoO.TryGetValue(CellKey(dong.Topic, dong.Level), out var ds2) ? ds2 : new List<PoolItem>();

            // Sắp theo mã TRƯỚC khi trộn: thứ tự kho đọc từ CSDL không được cam kết, mà kết quả rút
            // phải chỉ phụ thuộc (kho, hạt giống).
            var sapXep = ungVien.GroupBy(p => p.Id).Select(g => g.First()).OrderBy(p => p.Id.ToString("N"), StringComparer.Ordinal).ToList();
            new SeededRandom(SeededRandom.Mix(seed, i, dong.Level)).Shuffle(sapXep);

            var lay = Math.Min(dong.Count, sapXep.Count);
            for (var j = 0; j < lay; j++) rut.Add(new DrawnItem(sapXep[j].Id, dong.Points));
            if (lay < dong.Count) thieu.Add(new Shortage(dong.Topic, dong.Level, dong.Count, sapXep.Count));
        }

        return new DrawResult(rut, thieu);
    }

    /// <summary>Tỉ trọng số câu theo từng mức độ (%), để giảng viên thấy đề nghiêng về mức nào.</summary>
    public static Dictionary<int, double> LevelShare(IReadOnlyList<Row> rows)
    {
        double tong = TotalQuestions(rows);
        var ketQua = new Dictionary<int, double>();
        for (var muc = BankRules.MinLevel; muc <= BankRules.MaxLevel; muc++)
        {
            var soCau = rows.Where(r => r.Level == muc).Sum(r => r.Count);
            ketQua[muc] = tong <= 0 ? 0 : Math.Round(100.0 * soCau / tong, 1);
        }
        return ketQua;
    }

    private static readonly JsonSerializerOptions _json = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

    public static string Serialize(IEnumerable<Row> rows) => JsonSerializer.Serialize(rows.ToList(), _json);

    /// <summary>Đọc ma trận đã lưu; hỏng thì trả rỗng. Kết quả đã qua Normalize.</summary>
    public static List<Row> Parse(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return new List<Row>();
        try { return Normalize(JsonSerializer.Deserialize<List<Row>>(json, _json)); }
        catch (JsonException) { return new List<Row>(); }
    }
}
