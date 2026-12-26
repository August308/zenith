using System.Reflection;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace Zenith.Web.Helpers;

/// <summary>
/// 🆕 (2026-12-24, đợt 63) Đọc bảng đáp án {mã câu → đáp án} từ biểu mẫu, BỎ QUA khoá không phải GUID.
///
/// Bộ đọc mặc định của MVC gọi thẳng new Guid(khoá) nên một khoá sai khuôn làm cả yêu cầu thành mã 500 — trong khi mọi kiểu sai khác
/// (số, ngày…) chỉ ghi vào ModelState. Dự án chỉ dùng Dictionary&lt;Guid, string&gt; cho đáp án (nộp quiz, lượt kiểm vòng chữa), và câu
/// không có trong bài vốn đã bị bỏ lúc chấm, nên bỏ khoá rác ngay lúc đọc là cùng một luật.
/// Nhận cả hai cách đặt tên đang dùng: a[mã] (vòng chữa) và Answers[0].Key / Answers[0].Value (trang làm quiz).
/// </summary>
public sealed class GuidAnswersBinder : IModelBinder
{
    public Task BindModelAsync(ModelBindingContext ctx)
    {
        var ketQua = new Dictionary<Guid, string>();
        var khoa = ctx.ValueProvider is IEnumerableValueProvider ds ? ds.GetKeysFromPrefix(ctx.ModelName) : new Dictionary<string, string>();
        foreach (var (khoaCon, tenDay) in khoa)
        {
            string? ma = khoaCon, giaTri = null;
            if (ctx.ValueProvider.GetValue(tenDay + ".Key") is { Length: > 0 } k)
            {
                ma = k.FirstValue;
                giaTri = ctx.ValueProvider.GetValue(tenDay + ".Value").FirstValue;
            }
            else if (ctx.ValueProvider.GetValue(tenDay) is { Length: > 0 } v) giaTri = v.FirstValue;
            if (Guid.TryParse(ma, out var id)) ketQua[id] = giaTri ?? "";
        }
        ctx.Result = ModelBindingResult.Success(ketQua);
        return Task.CompletedTask;
    }
}

public sealed class GuidAnswersBinderProvider : IModelBinderProvider
{
    private static readonly GuidAnswersBinder Binder = new();
    // Thân JSON đi qua BodyModelBinder (System.Text.Json) — chỉ thay cho biểu mẫu.
    public IModelBinder? GetBinder(ModelBinderProviderContext context)
        => context.Metadata.ModelType == typeof(Dictionary<Guid, string>) && context.BindingInfo.BindingSource != BindingSource.Body ? Binder : null;
}

/// <summary>
/// 🆕 (2026-12-24, đợt 63) Thân JSON bắt buộc mà gửi null / rỗng / sai cú pháp ⇒ 400 kèm lời báo, cho MỌI action.
///
/// MVC (không có [ApiController]) vẫn gọi action với tham số null; action nào quên kiểm là NullReferenceException ⇒ mã 500. Kiểm ở
/// một chỗ theo đúng khai báo của tham số: `Dto dto` nghĩa là bắt buộc, `Dto? body` nghĩa là action tự lo — không phải nhớ từng nơi.
/// </summary>
public sealed class RequiredBodyFilter : IActionFilter
{
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<ParameterInfo, bool> BatBuoc = new();

    public void OnActionExecuting(ActionExecutingContext context)
    {
        foreach (var p in context.ActionDescriptor.Parameters.OfType<ControllerParameterDescriptor>())
        {
            if (p.BindingInfo?.BindingSource != BindingSource.Body) continue;
            if (context.ActionArguments.TryGetValue(p.Name, out var v) && v is not null) continue;
            // NullabilityInfoContext không an toàn khi dùng chung nhiều luồng ⇒ tạo mới, chỉ một lần cho mỗi tham số.
            if (!BatBuoc.GetOrAdd(p.ParameterInfo, i => new NullabilityInfoContext().Create(i).WriteState == NullabilityState.NotNull)) continue;
            context.Result = new BadRequestObjectResult(new { success = false, message = "Dữ liệu gửi lên thiếu hoặc sai định dạng." });
            return;
        }
    }

    public void OnActionExecuted(ActionExecutedContext context) { }
}
