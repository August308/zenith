using System.Text;
using System.Text.Json;

namespace Zenith.Application.Features.Chat.Intent;

/// <summary>
/// 🆕 (2026-12-10, đợt 52) Số liệu cho trang Quản trị → Bộ lọc tin nhắn. Hàm thuần (không I/O) để test được.
/// </summary>
public static class ChatIntentStats
{
    public sealed record LabelRow(string Label, int Count, int WouldBlock, int Blocked);

    /// <param name="FollowUpPasses">🆕 (đợt 53, rà soát) Số tin mô hình muốn chặn nhưng được cho qua vì là câu nối tiếp.</param>
    public sealed record Summary(
        int Evaluated, int WouldBlock, int Blocked,
        IReadOnlyList<LabelRow> ByLabel,
        IReadOnlyList<(DateTime At, IntentLog Log)> RecentFlagged,
        int FollowUpPasses = 0);

    /// <summary>Một dòng bảng đánh giá đọc từ khối "chi_so" của tệp mô hình.</summary>
    public sealed record EvalRow(string Set, int? Messages, double F1Macro, double FalseBlockStudy, double BlockedNonStudy);

    public static readonly string[] LabelOrder =
        { ChatIntentVerdict.HocTap, ChatIntentVerdict.XaGiao, ChatIntentVerdict.LacDe, ChatIntentVerdict.ChenLenh };

    public static string LabelName(string label) => label switch
    {
        ChatIntentVerdict.HocTap => "Câu hỏi học",
        ChatIntentVerdict.XaGiao => "Xã giao",
        ChatIntentVerdict.LacDe => "Lạc đề, rác",
        ChatIntentVerdict.ChenLenh => "Chèn lệnh",
        _ => label
    };

    /// <param name="logs">Mới nhất trước (đúng thứ tự repository trả).</param>
    public static Summary Build(IEnumerable<(DateTime Timestamp, string MetadataJson)> logs, int recentMax)
    {
        // Đủ 4 nhãn ngay từ đầu (kể cả số 0) để bảng luôn cùng hình dạng; nhãn lạ từ tệp mô hình đời sau vẫn được đếm.
        var dem = LabelOrder.ToDictionary(l => l, _ => new int[3]);   // [số tin, muốn chặn, đã chặn]
        var tong = 0; var muon = 0; var chan = 0; var noiTiep = 0;
        var ganDay = new List<(DateTime, IntentLog)>();
        foreach (var (luc, json) in logs)
        {
            var log = ChatIntentVerdict.ParseLog(json);
            if (log is null) continue;
            tong++;
            if (log.MuonChan) muon++;
            if (log.Chan) chan++;
            if (log.NoiTiep) noiTiep++;
            if (!dem.TryGetValue(log.YDinh, out var o)) dem[log.YDinh] = o = new int[3];
            o[0]++;
            if (log.MuonChan) o[1]++;
            if (log.Chan) o[2]++;
            if (log.MuonChan && ganDay.Count < recentMax) ganDay.Add((luc, log));
        }
        var hang = dem.Select(kv => new LabelRow(kv.Key, kv.Value[0], kv.Value[1], kv.Value[2]))
            .OrderBy(r => Array.IndexOf(LabelOrder, r.Label) is var i && i < 0 ? int.MaxValue : i)
            .ToList();
        return new Summary(tong, muon, chan, hang, ganDay, noiTiep);
    }

    /// <summary>
    /// Bảng đánh giá lưu kèm mô hình lúc huấn luyện. Thứ tự: kiểm định chéo → tập tay → tập niêm phong → dữ liệu thật
    /// (nếu có) → luật từ khoá để so. Khối nào thiếu thì bỏ qua — tệp mô hình cũ hơn không làm trang lỗi.
    /// </summary>
    public static IReadOnlyList<EvalRow> EvaluationRows(string metricsJson)
    {
        var ra = new List<EvalRow>();
        try
        {
            using var doc = JsonDocument.Parse(metricsJson);
            var goc = doc.RootElement;
            void Them(string khoa, string ten)
            {
                if (!goc.TryGetProperty(khoa, out var e) || e.ValueKind != JsonValueKind.Object) return;
                ra.Add(new EvalRow(ten,
                    e.TryGetProperty("so_tin", out var n) ? n.GetInt32() : null,
                    e.GetProperty("f1_macro").GetDouble(),
                    e.GetProperty("chan_nham_hoc_tap").GetDouble(),
                    e.GetProperty("chan_duoc_tin_khong_hoc").GetDouble()));
            }
            Them("cv_theo_mau", "Kiểm định chéo theo mẫu câu và nguồn");
            Them("tap_tay", "Tập viết tay (đã xem khi chỉnh bộ sinh dữ liệu)");
            Them("tap_niem_phong", "Tập niêm phong viết tay (đo một lần)");
            Them("tap_that", "Tin nhắn thật đã gán nhãn (đã xem, chỉ tham khảo)");
            Them("tap_cong_khai", "Câu do người khác viết, 16 nguồn, phần lớn tiếng Việt (đo một lần)");
            Them("luat_tu_khoa_niem_phong", "Đối chứng: luật từ khoá trên tập niêm phong");
        }
        catch (Exception ex) when (ex is JsonException or KeyNotFoundException or InvalidOperationException)
        {
            // Khối số liệu hỏng chỉ làm mất bảng này, không làm hỏng trang quản trị.
        }
        return ra;
    }

    /// <summary>
    /// CSV các tin mô hình MUỐN chặn — đúng định dạng huan_luyen.py --that đọc (cột text, nhan), để admin điền cột
    /// "nhan" thật rồi đưa vào lần huấn luyện sau. Cột nhan cố ý để trống: điền sẵn dự đoán thì người gán nhãn dễ
    /// gật đầu theo máy.
    /// </summary>
    public static string ExportCsv(IEnumerable<(DateTime At, IntentLog Log)> flagged)
    {
        var sb = new StringBuilder("text,nhan,du_doan,p,che_do,da_chan,thoi_gian_utc\n");
        foreach (var (luc, log) in flagged)
            sb.Append(Csv(log.Trich ?? "")).Append(",,")
              .Append(log.YDinh).Append(',')
              .Append(log.P.ToString("0.####", System.Globalization.CultureInfo.InvariantCulture)).Append(',')
              .Append(log.CheDo).Append(',')
              .Append(log.Chan ? "1" : "0").Append(',')
              .Append(luc.ToString("yyyy-MM-dd HH:mm:ss", System.Globalization.CultureInfo.InvariantCulture)).Append('\n');
        return sb.ToString();
    }

    private static string Csv(string s)
    {
        // Chống "CSV injection": ô bắt đầu bằng = + - @ bị Excel hiểu là công thức. Tin nhắn chèn lệnh hay mở đầu
        // bằng ký hiệu lạ, nên chặn ở đây chứ không trông vào việc người mở tệp cẩn thận.
        if (s.Length > 0 && "=+-@\t\r".Contains(s[0])) s = "'" + s;
        return "\"" + s.Replace("\"", "\"\"") + "\"";
    }
}
