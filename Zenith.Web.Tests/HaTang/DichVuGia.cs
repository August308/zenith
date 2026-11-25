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

    public static T Tao() => Create<T, DichVuGia<T>>();
}

/// <summary>Sổ ghi các lần gọi dịch vụ ngoài. Tĩnh vì DispatchProxy được tạo qua DI, không truyền tham số vào được.</summary>
public static class NhatKyDichVu
{
    private static readonly ConcurrentQueue<(string PhuongThuc, string ThamSo)> _ds = new();
    public static void Ghi(string phuongThuc, string thamSo) => _ds.Enqueue((phuongThuc, thamSo));
    public static int SoLan => _ds.Count;
    public static IReadOnlyList<(string PhuongThuc, string ThamSo)> TuLan(int batDau) => _ds.Skip(batDau).ToList();
}
