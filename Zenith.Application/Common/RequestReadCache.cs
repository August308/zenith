namespace Zenith.Application.Common;

/// <summary>
/// 🆕 (2026-11-16, đợt 41) Bộ nhớ đệm ĐỌC trong phạm vi MỘT request (một UnitOfWork).
///
/// VÌ SAO CẦN: trên Render, mỗi câu SQL là một vòng mạng tới Somee — đo trên bản thật khoảng 0,15–0,2 giây,
/// và gần như toàn bộ thời gian chờ của một trang nằm ở đó (CPU dựng trang chỉ vài chục mili giây). Nhiều trang gọi
/// cùng MỘT truy vấn nặng nhiều lần vì mỗi handler tự lấy dữ liệu của nó: trang Điểm yếu nạp toàn bộ lượt làm bài
/// ba lần (báo cáo, kế hoạch ôn, hồ sơ 6 yếu tố — mỗi lần hai câu SQL), trang Hồ sơ nạp tài liệu/quiz/thẻ hai lần.
/// Ghép các handler lại để truyền dữ liệu cho nhau thì phá vỡ ranh giới "mỗi handler tự đủ" mà cả dự án dựa vào; giữ
/// nguyên handler và nhớ kết quả ở tầng repository thì không handler nào phải đổi.
///
/// VÌ SAO AN TOÀN:
///   • Sống đúng bằng UnitOfWork — mà UnitOfWork là Scoped, tức một request (hoặc một lần chạy việc nền). Không có
///     chuyện người này thấy dữ liệu của người kia, hay thấy dữ liệu của request trước.
///   • Mỗi mục ghi lại nó PHỤ THUỘC vào bảng (kiểu thực thể) nào. Khi DbContext sắp lưu, UnitOfWork xoá mọi mục phụ
///     thuộc vào một kiểu có thay đổi — nên đọc lại sau khi ghi luôn ra dữ liệu mới. Lưu ảnh điểm yếu không làm mất
///     bản nhớ của lượt làm bài, nhưng nộp bài thì có.
///   • Dự án không dùng ExecuteUpdate/ExecuteDelete/SQL ghi tay (đã rà đợt 41) — mọi đường ghi đều qua SaveChanges.
///   • Giới hạn <see cref="SoMucToiDa"/> mục: việc nền như WeaknessSnapshotJob lặp qua MỌI người dùng trên cùng một
///     UnitOfWork; không chặn thì bộ nhớ đệm giữ lượt làm bài của cả trường trong 512 MB của Render.
///
/// Không thread-safe — cũng như chính DbContext; một request chạy tuần tự.
///
/// Đặt ở Application/Common (không ở Infrastructure dù chỉ repository dùng): lớp này THUẦN — không biết gì về EF hay
/// SQL — nên theo quy ước của dự án nó nằm cạnh các lớp thuần khác và có test riêng (RequestReadCacheTests).
/// </summary>
public sealed class RequestReadCache
{
    /// <summary>Đủ cho mọi trang (trang nhiều nhất dùng 6 mục); việc nền vượt ngưỡng thì xoá sạch rồi đếm lại.</summary>
    public const int SoMucToiDa = 32;

    private sealed record Muc(object? GiaTri, Type[] PhuThuoc);

    private readonly Dictionary<string, Muc> _muc = new(StringComparer.Ordinal);

    /// <summary>Số mục đang giữ — chỉ để test và nhật ký.</summary>
    public int Count => _muc.Count;

    /// <summary>
    /// Trả bản đã nhớ nếu có; nếu không thì gọi <paramref name="nap"/>, nhớ lại, rồi trả.
    /// <paramref name="phuThuoc"/>: các kiểu thực thể mà kết quả đọc từ đó — thay đổi kiểu nào thì mục này bị xoá.
    /// </summary>
    public async Task<T> GetOrLoadAsync<T>(string khoa, Type[] phuThuoc, Func<Task<T>> nap)
    {
        if (_muc.TryGetValue(khoa, out var co)) return (T)co.GiaTri!;
        var giaTri = await nap();
        if (_muc.Count >= SoMucToiDa) _muc.Clear();
        _muc[khoa] = new Muc(giaTri, phuThuoc);
        return giaTri;
    }

    /// <summary>Đặt sẵn một giá trị đã biết (vd. số thẻ đến hạn vừa đếm chung trong truy vấn khung trang).</summary>
    public void Set<T>(string khoa, Type[] phuThuoc, T giaTri)
    {
        if (_muc.Count >= SoMucToiDa) _muc.Clear();
        _muc[khoa] = new Muc(giaTri, phuThuoc);
    }

    /// <summary>Xoá mọi mục phụ thuộc vào ít nhất một kiểu trong <paramref name="kieuDaDoi"/>.</summary>
    public void Invalidate(IReadOnlyCollection<Type> kieuDaDoi)
    {
        if (_muc.Count == 0 || kieuDaDoi.Count == 0) return;
        foreach (var khoa in _muc.Where(m => m.Value.PhuThuoc.Any(kieuDaDoi.Contains)).Select(m => m.Key).ToList())
            _muc.Remove(khoa);
    }

    public void Clear() => _muc.Clear();

    // ── Khoá dùng chung giữa các repository ─────────────────────────────────────────────────────────────────────
    // Đặt ở một chỗ để UserRepository (truy vấn khung trang) đặt sẵn đúng khoá mà FlashcardRepository sẽ đọc.
    public static string KhoaTheDenHan(Guid userId) => "the-den-han:" + userId.ToString("N");
}
