using System.Xml.Linq;
using Microsoft.AspNetCore.DataProtection.Repositories;
using Microsoft.Data.SqlClient;

namespace Zenith.Infrastructure.Data;

/// <summary>
/// 🆕 (2026-10-29, đợt 33) Kho khoá Data Protection nằm trong SQL Server — dùng khi chạy trên Render.
///
/// ━━ VÌ SAO CẦN ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
/// ASP.NET Core ký token chống CSRF (mọi biểu mẫu) và mã hoá cookie TempData bằng một bộ khoá. Mặc định bộ khoá nằm
/// trong thư mục người dùng của máy. Trong container của Render thư mục đó là đĩa TẠM: deploy lại, Render khởi động lại,
/// hay gói miễn phí ngủ sau 15 phút rồi thức dậy — đều ra một bộ khoá MỚI. Người đang mở trang bấm "Nộp" là nhận lỗi 400
/// (token ký bằng khoá cũ), dải thông báo đang chờ thì mất. Ghi khoá vào chính CSDL của ứng dụng thì khoá sống qua mọi lần
/// khởi động.
///
/// ━━ VÌ SAO TỰ VIẾT, KHÔNG DÙNG PersistKeysToDbContext ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
/// Bản có sẵn cần thêm gói NuGet Microsoft.AspNetCore.DataProtection.EntityFrameworkCore, một DbSet trong AppDbContext và
/// một migration mới — ba thay đổi chạm vào mô hình dữ liệu của đồ án chỉ để chứa vài dòng XML. Lớp này ~80 dòng, tự tạo
/// bảng riêng (IF OBJECT_ID … IS NULL) nên không cần migration, và không nằm trong mô hình EF nên bước kiểm lệch mô hình
/// (`has-pending-model-changes` trong KIEM-TRA-THAT.cmd) không bị ảnh hưởng.
///
/// ━━ GIỚI HẠN PHẢI BIẾT ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
/// Khoá lưu KHÔNG mã hoá (ASP.NET ghi một cảnh báo lúc khởi động). Chấp nhận được vì ai đọc được bảng này thì đã đọc được
/// toàn bộ dữ liệu người dùng lẫn mật khẩu đã băm — khoá CSRF là thứ ít giá trị nhất trong đó.
/// Giao diện IXmlRepository là ĐỒNG BỘ (thư viện quy định), nên ở đây dùng lệnh ADO.NET đồng bộ; nó chỉ chạy lúc nạp bộ
/// khoá (lần đầu, rồi ~24 giờ một lần) và lúc tạo khoá mới (~90 ngày một lần), không nằm trên đường đi của request thường.
/// </summary>
public sealed class SqlDataProtectionKeyRepository : IXmlRepository
{
    private const string TaoBang = @"
IF OBJECT_ID(N'dbo.DataProtectionKeys', N'U') IS NULL
    CREATE TABLE dbo.DataProtectionKeys (
        Id           INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_DataProtectionKeys PRIMARY KEY,
        FriendlyName NVARCHAR(200) NULL,
        Xml          NVARCHAR(MAX) NOT NULL,
        CreatedAtUtc DATETIME2 NOT NULL CONSTRAINT DF_DataProtectionKeys_CreatedAtUtc DEFAULT SYSUTCDATETIME()
    );";

    private readonly string _chuoiKetNoi;
    private volatile bool _daCoBang;

    public SqlDataProtectionKeyRepository(string chuoiKetNoi)
    {
        _chuoiKetNoi = chuoiKetNoi;
    }

    public IReadOnlyCollection<XElement> GetAllElements()
        => ThuLai(ketNoi =>
        {
            using var lenh = new SqlCommand("SELECT Xml FROM dbo.DataProtectionKeys ORDER BY Id", ketNoi);
            using var doc = lenh.ExecuteReader();
            var ds = new List<XElement>();
            while (doc.Read())
            {
                // Một dòng hỏng (ai đó sửa tay) không được làm sập cả bộ khoá — bỏ qua dòng đó, các khoá khác vẫn dùng được.
                try { ds.Add(XElement.Parse(doc.GetString(0))); }
                catch (System.Xml.XmlException) { }
            }
            return (IReadOnlyCollection<XElement>)ds.AsReadOnly();
        });

    public void StoreElement(XElement element, string friendlyName)
        => ThuLai(ketNoi =>
        {
            using var lenh = new SqlCommand(
                "INSERT INTO dbo.DataProtectionKeys (FriendlyName, Xml) VALUES (@ten, @xml)", ketNoi);
            lenh.Parameters.Add(new SqlParameter("@ten", System.Data.SqlDbType.NVarChar, 200) { Value = (object?)friendlyName ?? DBNull.Value });
            lenh.Parameters.Add(new SqlParameter("@xml", System.Data.SqlDbType.NVarChar, -1) { Value = element.ToString(SaveOptions.DisableFormatting) });
            lenh.ExecuteNonQuery();
            return true;
        });

    /// <summary>
    /// Mở kết nối (tạo bảng lần đầu) rồi chạy <paramref name="viec"/>; lỗi thoáng qua thì thử lại.
    /// Azure SQL miễn phí đang ngủ trả lỗi 40613 trong lúc thức dậy (~30–60 giây) — 6 lần, chờ 5·10·15·20·25 giây.
    /// Lỗi không thoáng qua (sai mật khẩu, sai tên máy chủ) thì ném ngay, không chờ vô ích.
    /// </summary>
    private T ThuLai<T>(Func<SqlConnection, T> viec)
    {
        for (var lan = 1; ; lan++)
        {
            try
            {
                using var ketNoi = new SqlConnection(_chuoiKetNoi);
                ketNoi.Open();
                if (!_daCoBang)
                {
                    using (var tao = new SqlCommand(TaoBang, ketNoi)) tao.ExecuteNonQuery();
                    _daCoBang = true;
                }
                return viec(ketNoi);
            }
            catch (SqlException ex) when (lan < 6 && LaLoiThoangQua(ex))
            {
                Thread.Sleep(TimeSpan.FromSeconds(5 * lan));
            }
        }
    }

    /// <summary>Các mã lỗi Azure SQL coi là thoáng qua (cùng danh sách EF Core dùng cho EnableRetryOnFailure).</summary>
    private static bool LaLoiThoangQua(SqlException ex)
    {
        foreach (SqlError loi in ex.Errors)
        {
            switch (loi.Number)
            {
                case 40613:   // cơ sở dữ liệu chưa sẵn sàng (đang thức dậy sau khi tự tạm dừng)
                case 40197:   // dịch vụ đang xử lý yêu cầu — thử lại
                case 40501:   // dịch vụ đang bận
                case 49918: case 49919: case 49920:   // không đủ tài nguyên lúc này
                case 4060:    // không mở được cơ sở dữ liệu (thường do đang thức dậy)
                case 10928: case 10929:   // chạm giới hạn tài nguyên tạm thời
                case 10053: case 10054: case 10060:   // rớt kết nối mạng / hết giờ kết nối
                case 233: case 64: case -2:            // kết nối bị đóng giữa chừng / hết giờ lệnh
                    return true;
            }
        }
        return false;
    }
}
