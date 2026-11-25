using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Zenith.Infrastructure.Data;

namespace Zenith.Web.Tests.HaTang;

/// <summary>
/// 🆕 (2026-11-23, đợt 43) Ảnh chụp dữ liệu của A để biết một request của người khác có SỬA được gì của A không.
///
/// Đọc thẳng MỌI bảng bằng SQL thô (không qua EF query filter), lấy mọi dòng thuộc về A (UserId = A hoặc trỏ tới
/// một ID của A) rồi băm lại. Kèm theo: số dòng do kẻ tấn công tạo mà trỏ vào ID của A — bắt được kiểu lỗi
/// "B tạo phiên chat gắn vào tài liệu của A" dù dữ liệu của A không đổi chữ nào.
/// Bỏ qua cột thời điểm truy cập (LastActiveAt, UpdatedAt…): đọc trang hợp lệ cũng có thể chạm các cột này.
/// </summary>
public static class AnhChupDuLieu
{
    public static (string BamCuaA, int SoDongKeTroVaoA) Chup(IServiceProvider sp, Guid a, HashSet<Guid> idCuaA, IReadOnlySet<string> keTanCong)
    {
        using var scope = sp.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var kn = db.Database.GetDbConnection();
        if (kn.State != System.Data.ConnectionState.Open) kn.Open();
        var aStr = a.ToString().ToUpperInvariant();
        var idStr = idCuaA.Select(x => x.ToString().ToUpperInvariant()).ToHashSet();
        var sb = new StringBuilder();
        var soDongTro = 0;
        foreach (var bang in db.Model.GetEntityTypes().Select(e => e.GetTableName()).Where(t => t != null).Distinct())
        {
            using var lenh = kn.CreateCommand();
            lenh.CommandText = $"SELECT * FROM \"{bang}\"";
            using var r = lenh.ExecuteReader();
            while (r.Read())
            {
                var gt = new string[r.FieldCount];
                bool cuaA = false, cuaKe = false, troA = false;
                for (var i = 0; i < r.FieldCount; i++)
                {
                    var v = r.IsDBNull(i) ? "" : Convert.ToString(r.GetValue(i)) ?? "";
                    var vu = v.ToUpperInvariant();
                    var ten = r.GetName(i);
                    gt[i] = Regex.IsMatch(ten, "LastActive|LastSeen|UpdatedAt|LastLogin|RowVersion") ? "" : v;
                    if (ten != "Id" && vu == aStr) cuaA = true;
                    if (ten == "Id" && idStr.Contains(vu)) cuaA = true;
                    if ((ten == "UserId" || ten == "OwnerId") && keTanCong.Contains(vu)) cuaKe = true;
                    if (ten != "Id" && idStr.Contains(vu)) troA = true;
                }
                if (cuaA) sb.Append(bang).Append('|').AppendJoin('|', gt).Append('\n');
                if (cuaKe && troA) soDongTro++;
            }
        }
        return (Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(sb.ToString()))), soDongTro);
    }
}
