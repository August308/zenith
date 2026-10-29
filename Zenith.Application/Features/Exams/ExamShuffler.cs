namespace Zenith.Application.Features.Exams;

/// <summary>
/// 🆕 (2026-10-08, đợt 24) Bộ sinh số giả ngẫu nhiên TỰ VIẾT (SplitMix64) cho mọi phép "ngẫu nhiên" của
/// hệ thống ra đề: rút câu theo ma trận và hoán vị mã đề.
///
/// ━━ VÌ SAO KHÔNG DÙNG System.Random ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
/// Mã đề không được lưu — nó được TÍNH LẠI từ hạt giống mỗi lần in đề, mỗi lần chấm, mỗi lần phân
/// tích (xem ExamPaper). Vì thế dãy số phải GIỐNG HỆT NHAU mãi mãi: trên máy khác, trên phiên bản
/// .NET khác. System.Random(seed) không cam kết điều đó giữa các phiên bản runtime; một thuật toán
/// 6 dòng nằm ngay trong mã nguồn thì có. Nó cũng cho phép tools/kiem-tra/de_sim.py chép lại từng
/// bit để đối chiếu.
///
/// ⚠️ KHÔNG SỬA các hằng số hay thứ tự phép toán dưới đây khi đã có đề được in hoặc ca thi đã diễn
/// ra: mọi bảng đáp án cũ sẽ trỏ sai câu. Cần thuật toán khác thì thêm lớp MỚI và một cột phiên bản.
/// </summary>
public sealed class SeededRandom
{
    private ulong _s;

    public SeededRandom(ulong seed) { _s = seed; }

    public ulong Next()
    {
        unchecked
        {
            _s += 0x9E3779B97F4A7C15UL;
            var z = _s;
            z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
            z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
            return z ^ (z >> 31);
        }
    }

    /// <summary>Số nguyên trong [0, n). Độ lệch của phép chia dư với n ≤ vài trăm là cỡ 10⁻¹⁷ — bỏ qua được.</summary>
    public int NextInt(int n) => n <= 1 ? 0 : (int)(Next() % (ulong)n);

    /// <summary>Trộn hạt giống với hai số nhỏ (số mã đề, số lần thử lại, số dòng ma trận…) thành một hạt giống con độc lập.</summary>
    public static ulong Mix(long seed, int a, int b)
    {
        unchecked
        {
            var tron = (ulong)seed ^ ((ulong)(uint)a * 0x9E3779B97F4A7C15UL) ^ ((ulong)(uint)b << 32);
            return new SeededRandom(tron).Next();
        }
    }

    /// <summary>Fisher–Yates, đi từ cuối về đầu.</summary>
    public void Shuffle<T>(IList<T> list)
    {
        for (var i = list.Count - 1; i > 0; i--)
        {
            var j = NextInt(i + 1);
            (list[i], list[j]) = (list[j], list[i]);
        }
    }
}

/// <summary>
/// 🆕 (2026-10-08, đợt 24) TRỘN MÃ ĐỀ — từ đề gốc sinh ra các mã 101, 102… bằng cách hoán vị thứ tự câu
/// và thứ tự phương án. Thuần và tất định: cùng (đề gốc, hạt giống, số mã) ⇒ cùng kết quả.
///
/// ━━ BA LUẬT ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
/// ① Câu khoá thứ tự phương án (Đúng/Sai, "Cả A và B"…) và câu điền khuyết KHÔNG bị đảo phương án.
/// ② Hai mã đề khác nhau không được trùng thứ tự câu (khi đề đủ dài để có đủ hoán vị) — nếu trộn ra
///    trùng thì trộn lại với hạt giống con kế tiếp. Không có luật này, đề 3 câu trộn 6 mã gần như
///    chắc chắn có hai mã giống hệt, và hai người ngồi cạnh nhau cầm cùng một đề.
/// ③ Mã thứ k chỉ phụ thuộc các mã 0…k-1, không phụ thuộc TỔNG số mã: tăng số mã từ 4 lên 8 thì bốn
///    mã đầu (có thể đã in) giữ nguyên.
/// </summary>
public static class ExamShuffler
{
    public const int FirstCode = 101;
    public const int MinVersions = 1;
    public const int MaxVersions = 24;

    /// <summary>Số lần trộn lại tối đa cho một mã khi trùng thứ tự với mã trước.</summary>
    public const int MaxRetries = 30;

    public static int ClampVersions(int count) => Math.Clamp(count, MinVersions, MaxVersions);

    /// <summary>Mã đề in trên giấy: 101, 102, …</summary>
    public static string CodeOf(int versionNo) => (FirstCode + Math.Max(0, versionNo)).ToString(System.Globalization.CultureInfo.InvariantCulture);

    public static char Letter(int position) => (char)('A' + Math.Clamp(position, 0, 25));

    /// <summary>Hình dạng một câu, đủ để hoán vị mà không cần nội dung.</summary>
    public sealed record ItemShape(Guid Id, int OptionCount, bool CanShuffleOptions);

    /// <summary><see cref="OptionOrder"/>[k] = chỉ số (trong đề gốc) của phương án được in ở vị trí k.</summary>
    public sealed record VersionItem(Guid ItemId, int[] OptionOrder);

    public sealed record PaperVersion(int No, string Code, List<VersionItem> Items);

    /// <summary>Dựng các mã 0…count-1.</summary>
    public static List<PaperVersion> BuildAll(IReadOnlyList<ItemShape> items, long seed, int count, bool shuffleQuestions, bool shuffleOptions)
    {
        var soMa = ClampVersions(count);
        var ketQua = new List<PaperVersion>(soMa);
        var thuTuDaCo = new List<string>(soMa);

        // Số hoán vị có thể có của n câu; chỉ cần biết nó có ≥ số mã hay không, nên dừng nhân sớm.
        long soHoanVi = 1;
        for (var i = 2; i <= items.Count && soHoanVi < MaxVersions; i++) soHoanVi *= i;

        for (var v = 0; v < soMa; v++)
        {
            List<int> thuTu = Enumerable.Range(0, items.Count).ToList();
            if (shuffleQuestions && items.Count > 1)
            {
                for (var lan = 0; lan <= MaxRetries; lan++)
                {
                    thuTu = Enumerable.Range(0, items.Count).ToList();
                    new SeededRandom(SeededRandom.Mix(seed, v, lan)).Shuffle(thuTu);

                    // ② chỉ đòi khác nhau khi CÓ THỂ khác nhau: mã thứ v cần ít nhất v+1 hoán vị.
                    var khoa = string.Join(",", thuTu);
                    if (!thuTuDaCo.Contains(khoa) || soHoanVi <= v) break;
                }

                // 🔧 (2026-10-08, đợt 24 — soát lỗi) LƯỚI CUỐI cho luật ②. Trộn lại MaxRetries lần mà
                // vẫn trùng là chuyện CÓ THẬT với đề ngắn: đề 4 câu có đúng 24 hoán vị, xin 24 mã thì mã
                // cuối phải bốc trúng 1 hoán vị còn lại trong 31 lần — đo trên 3000 hạt giống, 1/3 số
                // đề ra hai mã trùng nhau. Khi đó thôi bốc ngẫu nhiên: bước sang hoán vị KẾ TIẾP theo
                // thứ tự từ điển cho tới khi gặp cái chưa dùng. Còn chỗ (soHoanVi > v) thì chắc chắn
                // gặp, sau nhiều nhất v bước; vẫn tất định và vẫn giữ luật ③.
                if (soHoanVi > v)
                {
                    while (thuTuDaCo.Contains(string.Join(",", thuTu))) NextPermutation(thuTu);
                }
            }
            thuTuDaCo.Add(string.Join(",", thuTu));

            var cau = new List<VersionItem>(items.Count);
            foreach (var viTriGoc in thuTu)
            {
                var item = items[viTriGoc];
                var phuongAn = Enumerable.Range(0, Math.Max(0, item.OptionCount)).ToArray();
                if (shuffleOptions && item.CanShuffleOptions && phuongAn.Length > 1)
                {
                    // Hạt giống con của phương án lấy theo VỊ TRÍ GỐC của câu (không theo vị trí sau
                    // khi trộn) và dịch đi 1000 để không trùng dãy với phép trộn câu ở trên.
                    new SeededRandom(SeededRandom.Mix(seed, v, 1000 + viTriGoc)).Shuffle(phuongAn);
                }
                cau.Add(new VersionItem(item.Id, phuongAn));
            }

            ketQua.Add(new PaperVersion(v, CodeOf(v), cau));
        }

        return ketQua;
    }

    /// <summary>
    /// Đổi tại chỗ sang hoán vị kế tiếp theo thứ tự từ điển; đang ở hoán vị cuối (giảm dần) thì quay
    /// về hoán vị đầu (tăng dần). Thuật toán chuẩn: tìm đuôi giảm dài nhất, đổi phần tử ngay trước nó
    /// với phần tử nhỏ nhất lớn hơn nó trong đuôi, rồi lật đuôi.
    /// </summary>
    public static void NextPermutation(IList<int> a)
    {
        var i = a.Count - 2;
        while (i >= 0 && a[i] >= a[i + 1]) i--;
        if (i >= 0)
        {
            var j = a.Count - 1;
            while (a[j] <= a[i]) j--;
            (a[i], a[j]) = (a[j], a[i]);
        }
        for (int l = i + 1, r = a.Count - 1; l < r; l++, r--) (a[l], a[r]) = (a[r], a[l]);
    }

    /// <summary>Dựng đúng một mã. Tính lại các mã trước nó vì luật ② — rẻ (vài chục phép trộn).</summary>
    public static PaperVersion Build(IReadOnlyList<ItemShape> items, long seed, int versionNo, bool shuffleQuestions, bool shuffleOptions)
    {
        var v = Math.Clamp(versionNo, 0, MaxVersions - 1);
        return BuildAll(items, seed, v + 1, shuffleQuestions, shuffleOptions)[v];
    }

    /// <summary>
    /// Vị trí in (0 = A) của phương án có chỉ số gốc <paramref name="originalIndex"/> trong một câu
    /// của mã đề. -1 nếu không có. Dùng để dựng bảng đáp án: "câu 7 mã 103 đáp án C".
    /// </summary>
    public static int PositionOf(VersionItem item, int originalIndex) => Array.IndexOf(item.OptionOrder, originalIndex);

    /// <summary>Hạt giống mới cho một đề mới. Dương và nằm trong khoảng JavaScript đọc chính xác được, phòng khi nó được hiện ra giao diện.</summary>
    public static long NewSeed() => Random.Shared.NextInt64(1, 9_000_000_000_000_000L);
}
