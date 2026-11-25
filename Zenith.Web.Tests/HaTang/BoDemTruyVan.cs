using System.Data.Common;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace Zenith.Web.Tests.HaTang;

/// <summary>
/// 🆕 (2026-11-23, đợt 43) Đếm số lệnh SQL ứng dụng gửi xuống CSDL.
///
/// Trên bản chạy thật mỗi lệnh tốn ~0,2 s khứ hồi tới Somee, nên số truy vấn mỗi trang chính là thời gian tải
/// trang. Test dùng bộ đếm này để khẳng định số truy vấn KHÔNG tăng theo số bản ghi (tức là không có N+1) —
/// loại lỗi mà đọc code dễ bỏ sót vì vòng lặp gọi repository trông vô hại.
/// </summary>
public sealed class BoDemTruyVan : DbCommandInterceptor
{
    private int _dem;
    public int SoLenh => Volatile.Read(ref _dem);

    public override InterceptionResult<DbDataReader> ReaderExecuting(DbCommand c, CommandEventData e, InterceptionResult<DbDataReader> r)
    { Interlocked.Increment(ref _dem); return r; }

    public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(DbCommand c, CommandEventData e, InterceptionResult<DbDataReader> r, CancellationToken ct = default)
    { Interlocked.Increment(ref _dem); return ValueTask.FromResult(r); }

    public override InterceptionResult<int> NonQueryExecuting(DbCommand c, CommandEventData e, InterceptionResult<int> r)
    { Interlocked.Increment(ref _dem); return r; }

    public override ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(DbCommand c, CommandEventData e, InterceptionResult<int> r, CancellationToken ct = default)
    { Interlocked.Increment(ref _dem); return ValueTask.FromResult(r); }

    public override InterceptionResult<object> ScalarExecuting(DbCommand c, CommandEventData e, InterceptionResult<object> r)
    { Interlocked.Increment(ref _dem); return r; }

    public override ValueTask<InterceptionResult<object>> ScalarExecutingAsync(DbCommand c, CommandEventData e, InterceptionResult<object> r, CancellationToken ct = default)
    { Interlocked.Increment(ref _dem); return ValueTask.FromResult(r); }
}
