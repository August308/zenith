using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace Zenith.Web.Tests.HaTang;

/// <summary>Một action MVC kèm phương thức HTTP sẽ dùng để gọi nó.</summary>
public sealed record EndpointThu(string PhuongThuc, ControllerActionDescriptor Action, RouteEndpoint Endpoint)
{
    public string Ten => $"{Action.ControllerName}.{Action.ActionName}";
    public override string ToString() => $"{PhuongThuc} {Ten}";

    /// <summary>Tham số Guid của action: trực tiếp, hoặc thuộc tính Guid của DTO một tầng (vd SendMessageDto.DocumentId).</summary>
    public IReadOnlyList<(string Ten, bool TuBody)> ThamSoGuid()
    {
        var ds = new List<(string, bool)>();
        foreach (var p in Action.Parameters)
        {
            var kieu = Nullable.GetUnderlyingType(p.ParameterType) ?? p.ParameterType;
            var tuBody = p.BindingInfo?.BindingSource == BindingSource.Body;
            if (kieu == typeof(Guid)) ds.Add((p.Name, tuBody));
            else if (kieu.IsClass && kieu != typeof(string) && kieu.Namespace?.StartsWith("Zenith") == true)
                foreach (var pp in kieu.GetProperties().Where(pp => (Nullable.GetUnderlyingType(pp.PropertyType) ?? pp.PropertyType) == typeof(Guid)))
                    ds.Add((pp.Name, tuBody));
        }
        return ds;
    }

    public bool NhanJson => Action.Parameters.Any(p => p.BindingInfo?.BindingSource == BindingSource.Body);
}

/// <summary>
/// 🆕 (2026-11-23, đợt 43) Liệt kê MỌI action thật của ứng dụng từ bảng định tuyến.
///
/// Test phân quyền/CSRF/IDOR duyệt danh sách này thay vì danh sách URL viết tay: controller hay action mới
/// thêm vào sau này tự động bị kiểm, không ai phải nhớ cập nhật test.
/// </summary>
public static class DanhSachEndpoint
{
    public static List<EndpointThu> Lay(IServiceProvider sp)
    {
        var ds = new List<EndpointThu>();
        foreach (var ep in sp.GetRequiredService<EndpointDataSource>().Endpoints.OfType<RouteEndpoint>())
        {
            var cad = ep.Metadata.GetMetadata<ControllerActionDescriptor>();
            if (cad == null) continue;
            var cacPhuongThuc = ep.Metadata.GetMetadata<HttpMethodMetadata>()?.HttpMethods ?? new[] { "GET" };
            var pt = cacPhuongThuc.Contains("POST") ? "POST" : cacPhuongThuc.Contains("GET") ? "GET" : cacPhuongThuc.First();
            ds.Add(new EndpointThu(pt, cad, ep));
        }
        // Một action có thể có hai route (vd /quiz và /Quiz/Index): giữ một, kiểm một lần là đủ.
        return ds.GroupBy(x => (x.PhuongThuc, x.Ten)).Select(g => g.First())
                 .OrderBy(x => x.Action.ControllerName).ThenBy(x => x.Action.ActionName).ToList();
    }

    /// <summary>
    /// Dựng đường dẫn cho action. Tham số Guid lấy từ <paramref name="guid"/>; tham số route kiểu khác lấy giá trị
    /// hợp lệ tối thiểu (0, "x"). Với GET, tham số Guid không nằm trên route được gắn vào query string.
    /// </summary>
    public static string? DuongDan(IServiceProvider sp, EndpointThu ep, Func<string, Guid> guid)
    {
        var links = sp.GetRequiredService<LinkGenerator>();
        var giaTri = new RouteValueDictionary();
        var thamSoRoute = ep.Endpoint.RoutePattern.Parameters.Select(p => p.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var p in ep.Action.Parameters)
        {
            var kieu = Nullable.GetUnderlyingType(p.ParameterType) ?? p.ParameterType;
            var trenRoute = thamSoRoute.Contains(p.Name);
            if (kieu == typeof(Guid) && (trenRoute || ep.PhuongThuc == "GET")) giaTri[p.Name] = guid(p.Name);
            else if (trenRoute && kieu == typeof(int)) giaTri[p.Name] = 0;
            else if (trenRoute && kieu == typeof(string)) giaTri[p.Name] = "x";
        }
        try
        {
            return links.GetPathByAction(ep.Action.ActionName, ep.Action.ControllerName, giaTri);
        }
        catch (InvalidOperationException)
        {
            return null;
        }
    }
}
