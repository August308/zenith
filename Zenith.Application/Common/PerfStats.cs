using System.Collections.Concurrent;

namespace Zenith.Application.Common;

/// <summary>
/// 🆕 (2026-10-07, đợt 23) Gom SỐ ĐO HIỆU NĂNG trong bộ nhớ để trang quản trị đọc được.
///
/// ━━ VÌ SAO CẦN ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
/// PerfTimer (đợt 29/08) chỉ GHI LOG. Muốn điền cột "kết quả đo" của NF-P-01…06 thì phải mở
/// tệp log, lọc "[PERF]" rồi tự tính trung vị bằng tay — và vì thế suốt hai mươi đợt không ai
/// điền. Đặc tả mục 6.3 ghi thẳng "chưa có số đo hiệu năng". Lớp này giữ lại các lần đo gần
/// nhất của từng thao tác, để /admin/eval hiện p50 / p95 / số lần vượt mốc và xuất CSV.
///
/// ━━ GIỚI HẠN, NÓI THẲNG ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
/// Số nằm trong RAM: khởi động lại ứng dụng là mất, và chỉ giữ <see cref="MaxSamples"/> lần đo
/// gần nhất cho mỗi thao tác. Đủ cho việc "chạy thử một buổi rồi chép số vào báo cáo"; không
/// thay được hệ giám sát thật. Trang quản trị ghi rõ điều này ngay cạnh bảng số.
///
/// static: PerfTimer là struct tạo ở khắp nơi (handler Scoped, job Hangfire, dịch vụ Qdrant)
/// nên không có chỗ nào tiện để tiêm một dịch vụ vào; và số đo là của cả tiến trình.
/// </summary>
public static class PerfStats
{
    /// <summary>Số lần đo giữ lại cho MỖI thao tác. Đủ để p95 có nghĩa, không đủ để phình RAM.</summary>
    public const int MaxSamples = 500;

    private sealed class Bucket
    {
        public readonly object Khoa = new();
        public readonly Queue<int> Mau = new();
        public int BudgetMs;
        public long TongSoLan;
        public long SoLanVuot;
        public DateTime LanCuoiUtc;
    }

    private static readonly ConcurrentDictionary<string, Bucket> _theoThaoTac = new(StringComparer.Ordinal);

    /// <summary>Một dòng của bảng số đo.</summary>
    public sealed record Row(
        string Operation, int BudgetMs, long Count, long OverBudget,
        int P50Ms, int P95Ms, int MaxMs, double MeanMs, int Samples, DateTime LastUtc);

    public static void Record(string operation, int elapsedMs, int budgetMs)
    {
        if (string.IsNullOrWhiteSpace(operation) || elapsedMs < 0) return;

        var b = _theoThaoTac.GetOrAdd(operation, _ => new Bucket());
        lock (b.Khoa)
        {
            b.BudgetMs = budgetMs;
            b.TongSoLan++;
            if (elapsedMs > budgetMs) b.SoLanVuot++;
            b.LanCuoiUtc = DateTime.UtcNow;
            b.Mau.Enqueue(elapsedMs);
            while (b.Mau.Count > MaxSamples) b.Mau.Dequeue();
        }
    }

    public static IReadOnlyList<Row> Snapshot()
    {
        var ketQua = new List<Row>();
        foreach (var (ten, b) in _theoThaoTac)
        {
            int[] mau; int budget; long tong, vuot; DateTime cuoi;
            lock (b.Khoa)
            {
                mau = b.Mau.ToArray(); budget = b.BudgetMs; tong = b.TongSoLan; vuot = b.SoLanVuot; cuoi = b.LanCuoiUtc;
            }
            if (mau.Length == 0) continue;
            ketQua.Add(new Row(ten, budget, tong, vuot,
                Percentile(mau, 50), Percentile(mau, 95), mau.Max(), Math.Round(mau.Average(), 1), mau.Length, cuoi));
        }
        return ketQua.OrderBy(r => r.Operation, StringComparer.Ordinal).ToList();
    }

    /// <summary>Xoá hết số đo — nút "Đo lại từ đầu" trên trang quản trị, và để test độc lập nhau.</summary>
    public static void Reset() => _theoThaoTac.Clear();

    /// <summary>
    /// Phân vị theo phương pháp HẠNG GẦN NHẤT (nearest-rank): phần tử đứng thứ ⌈p/100 × n⌉ sau
    /// khi sắp tăng dần. Chọn cách này thay vì nội suy vì kết quả luôn là một lần đo CÓ THẬT —
    /// "p95 = 4 210 ms" nghĩa là đã có một lượt mất đúng ngần ấy, không phải một con số trung gian
    /// mà không lượt nào chạm tới. Dùng chung cho cả bảng hiệu năng lẫn bộ đánh giá RAG.
    /// </summary>
    public static int Percentile(IReadOnlyCollection<int> values, double percent)
    {
        if (values == null || values.Count == 0) return 0;
        var sapXep = values.OrderBy(v => v).ToArray();
        var p = Math.Clamp(percent, 0, 100);
        // Nhân TRƯỚC, chia SAU. p × n là số nguyên nên phép chia cho 100 cho đúng thương cần
        // lấy trần. Viết p / 100 × n thì đi qua một số thập phân không biểu diễn chính xác được ở
        // hệ nhị phân: với p = 7, n = 100 nó ra 7,000000000000001 và ⌈·⌉ nhảy lên 8 — lệch một
        // hạng. (p = 50 và 95 mà trang quản trị dùng thì tình cờ không dính, nhưng hàm này công
        // khai và eval_sim.py quét cả p = 1…99 để giữ điều đó.)
        var hang = (int)Math.Ceiling(p * sapXep.Length / 100.0);
        return sapXep[Math.Clamp(hang, 1, sapXep.Length) - 1];
    }
}
