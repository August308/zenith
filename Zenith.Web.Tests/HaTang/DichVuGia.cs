using System.Collections.Concurrent;
using System.Reflection;

namespace Zenith.Web.Tests.HaTang;

/// <summary>
/// 🆕 (2026-11-23, đợt 43) Bản giả chung cho mọi dịch vụ ngoài (AI, vector, lưu trữ…), dựng bằng DispatchProxy
/// nên không phải viết tay từng interface — thêm phương thức mới vào IAiService cũng không phải sửa test.
///
/// Mỗi lần bị gọi: ghi lại tên phương thức + toàn bộ tham số dạng chuỗi vào <see cref="NhatKyDichVu"/>, rồi
/// trả về Task LỖI. Trả lỗi (thay vì giá trị rỗng) là cố ý: nó mô phỏng đúng ngày OpenRouter/Cohere sập, nên
/// test nhân tiện kiểm được ứng dụng báo lỗi cho người dùng thế nào khi dịch vụ ngoài hỏng.
/// </summary>
public class DichVuGia<T> : DispatchProxy where T : class
{
    public const string ThongDiepLoi = "LOI-DICH-VU-GIA-KHONG-DUOC-LO-RA-GIAO-DIEN";

    protected override object? Invoke(MethodInfo? phuongThuc, object?[]? thamSo)
    {
        var chuoi = string.Join(" ", (thamSo ?? Array.Empty<object?>()).Select(a => a switch
        {
            string s => s,
            IEnumerable<string> ds => string.Join(" ", ds),
            _ => a?.ToString() ?? ""
        }));
        NhatKyDichVu.Ghi($"{typeof(T).Name}.{phuongThuc!.Name}", chuoi);

        var kieuTra = phuongThuc.ReturnType;
        // 🆕 (2026-12-24, đợt 63) Có kịch bản khớp ⇒ trả đúng nội dung đã soạn (xem KichBanDichVu); không thì vẫn lỗi như cũ.
        if (KichBanDichVu.Tim(phuongThuc.Name, chuoi) is { } soan)
        {
            if (kieuTra == typeof(Task<string>)) return Task.FromResult(string.Concat(soan));
            if (kieuTra == typeof(IAsyncEnumerable<string>)) return DongSoan(soan);
        }
        var loi = new InvalidOperationException(ThongDiepLoi);
        if (kieuTra == typeof(Task)) return Task.FromException(loi);
        if (kieuTra.IsGenericType && kieuTra.GetGenericTypeDefinition() == typeof(Task<>))
            return typeof(Task).GetMethods().First(x => x.Name == nameof(Task.FromException) && x.IsGenericMethod)
                .MakeGenericMethod(kieuTra.GetGenericArguments()[0]).Invoke(null, new object[] { loi });
        if (kieuTra.IsGenericType && kieuTra.GetGenericTypeDefinition() == typeof(IAsyncEnumerable<>))
            return typeof(DichVuGia<T>).GetMethod(nameof(DongLoi), BindingFlags.NonPublic | BindingFlags.Static)!
                .MakeGenericMethod(kieuTra.GetGenericArguments()[0]).Invoke(null, null);
        if (kieuTra == typeof(void)) return null;
        return kieuTra.IsValueType ? Activator.CreateInstance(kieuTra) : null;
    }

    private static async IAsyncEnumerable<U> DongLoi<U>()
    {
        await Task.Yield();
        throw new InvalidOperationException(ThongDiepLoi);
#pragma warning disable CS0162 // yield break chỉ để trình biên dịch nhận đây là iterator.
        yield break;
#pragma warning restore CS0162
    }

    private static async IAsyncEnumerable<string> DongSoan(IReadOnlyList<string> manh)
    {
        foreach (var m in manh)
        {
            await Task.Yield();
            if (m == KichBanDichVu.Dut) throw new InvalidOperationException(ThongDiepLoi);   // luồng đứt đúng chỗ này
            yield return m;
        }
    }

    public static T Tao() => Create<T, DichVuGia<T>>();
}

/// <summary>
/// 🆕 (2026-12-24, đợt 63) Câu trả lời soạn sẵn cho dịch vụ văn bản (AI) — cần khi lỗi chỉ lộ ra lúc mô hình trả lời THÀNH CÔNG
/// (trả rỗng, trả JSON). Khớp theo một chuỗi có trong tham số: mỗi test dùng một chuỗi riêng (nhãn ngẫu nhiên trong chủ đề/tiêu
/// đề) nên kịch bản không lọt sang test khác. Trả IDisposable để gỡ khi xong.
/// </summary>
public static class KichBanDichVu
{
    /// <summary>Mẩu đặc biệt trong kịch bản streaming: luồng đứt tại đây, sau khi các mẩu đứng trước đã được gửi.</summary>
    public const string Dut = "\u0000DUT";

    private static readonly ConcurrentDictionary<Guid, (string PhuongThuc, string Chua, string[] TraVe)> _ds = new();

    public static IDisposable Dat(string phuongThuc, string thamSoChua, params string[] traVe)
    {
        var id = Guid.NewGuid();
        _ds[id] = (phuongThuc, thamSoChua, traVe);
        return new Go(id);
    }

    public static string[]? Tim(string phuongThuc, string thamSo)
        => _ds.Values.Where(k => k.PhuongThuc == phuongThuc && thamSo.Contains(k.Chua, StringComparison.Ordinal)).Select(k => k.TraVe).FirstOrDefault();

    private sealed class Go : IDisposable
    {
        private readonly Guid _id;
        public Go(Guid id) => _id = id;
        public void Dispose() => _ds.TryRemove(_id, out _);
    }
}

/// <summary>Sổ ghi các lần gọi dịch vụ ngoài. Tĩnh vì DispatchProxy được tạo qua DI, không truyền tham số vào được.</summary>
public static class NhatKyDichVu
{
    private static readonly ConcurrentQueue<(string PhuongThuc, string ThamSo)> _ds = new();
    public static void Ghi(string phuongThuc, string thamSo) => _ds.Enqueue((phuongThuc, thamSo));
    public static int SoLan => _ds.Count;
    public static IReadOnlyList<(string PhuongThuc, string ThamSo)> TuLan(int batDau) => _ds.Skip(batDau).ToList();
}
