using System.Reflection;
using System.Runtime.CompilerServices;
using Microsoft.AspNetCore.Mvc.Razor;

namespace Zenith.Web.Tests.KienTruc;

/// <summary>
/// 🆕 (2026-11-23, đợt 43) Luật kiến trúc kiểm bằng reflection — không cần chạy app.
/// </summary>
public class KienTrucTests
{
    private static readonly Assembly Web = typeof(Program).Assembly;

    /// <summary>
    /// View không được nhận entity domain, kể cả gián tiếp (thuộc tính của ViewModel, phần tử List, tuple…).
    ///
    /// Vì sao: entity mang theo MỌI cột — PasswordHash của User, CorrectAnswer của Question, khoá bí mật… View hôm
    /// nay không in chúng ra, nhưng chỉ cần một dòng @Json.Serialize(Model) viết sau là lộ hết. Entity còn kéo
    /// theo navigation property: view chạm vào là EF tải thêm (hoặc null nếu không Include) — lỗi chỉ lộ lúc chạy.
    /// DTO chỉ chứa đúng thứ view cần, nên "view được thấy gì" đọc ra ngay từ một lớp.
    /// </summary>
    [Fact]
    public void View_khong_nhan_entity_domain()
    {
        var viPham = new SortedSet<string>();
        foreach (var view in Web.GetTypes().Where(t => !t.IsAbstract))
        {
            var kieuModel = ModelCuaView(view);
            if (kieuModel == null) continue;
            var duong = new List<string>();
            if (ChuaEntity(kieuModel, new HashSet<Type>(), duong))
                viPham.Add($"{TenView(view)}: {string.Join(" → ", duong)}");
        }
        Assert.True(viPham.Count == 0, $"{viPham.Count} view nhận entity domain:\n  " + string.Join("\n  ", viPham));
    }

    private static Type? ModelCuaView(Type t)
    {
        for (var b = t.BaseType; b != null; b = b.BaseType)
            if (b.IsGenericType && b.GetGenericTypeDefinition() == typeof(RazorPage<>))
                return b.GetGenericArguments()[0];
        return null;
    }

    private static string TenView(Type view)
        => view.GetCustomAttribute<Microsoft.AspNetCore.Razor.Hosting.RazorCompiledItemMetadataAttribute>()?.Value ?? view.FullName ?? view.Name;

    private static bool ChuaEntity(Type kieu, HashSet<Type> daXet, List<string> duong)
    {
        kieu = Nullable.GetUnderlyingType(kieu) ?? kieu;
        if (kieu.Namespace == "Zenith.Domain.Entities") { duong.Add(kieu.Name); return true; }
        if (!daXet.Add(kieu) || kieu.IsPrimitive || kieu.IsEnum || kieu == typeof(string)) return false;

        foreach (var con in kieu.IsGenericType ? kieu.GetGenericArguments() : Array.Empty<Type>())
            if (ChuaEntity(con, daXet, duong)) { duong.Insert(0, TenGon(kieu)); return true; }
        if (kieu.IsArray && ChuaEntity(kieu.GetElementType()!, daXet, duong)) { duong.Insert(0, TenGon(kieu)); return true; }

        // Chỉ đi sâu vào kiểu của chính Zenith — kiểu của framework (IFormFile, DateTime…) không chứa entity.
        if (kieu.Namespace?.StartsWith("Zenith") != true) return false;
        foreach (var p in kieu.GetProperties(BindingFlags.Public | BindingFlags.Instance))
            if (p.GetIndexParameters().Length == 0 && ChuaEntity(p.PropertyType, daXet, duong))
            { duong.Insert(0, $"{TenGon(kieu)}.{p.Name}"); return true; }
        return false;
    }

    private static string TenGon(Type t) => t.IsGenericType ? t.Name[..t.Name.IndexOf('`')] : t.Name;
}
