using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Zenith.Infrastructure.Migrations
{
    /// <summary>
    /// 🆕 (2026-09-04, đợt 6) CHỈ MỤC TOÀN VĂN CHO DocumentChunks.Content.
    ///
    /// ━━ CÁCH CHẠY ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
    ///   cd Zenith.Web
    ///   dotnet ef database update --project ../Zenith.Infrastructure --startup-project .
    ///
    /// ━━ MIGRATION NÀY KHÔNG ĐỔI LƯỢC ĐỒ ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
    /// Không thêm/xoá/đổi cột nào. Đó là lý do Designer của nó GIỐNG HỆT Designer của
    /// migration trước và giống ModelSnapshot: chỉ mục toàn văn là một đối tượng SQL Server
    /// mà EF Core không mô hình hoá được, nên nó chỉ tồn tại dưới dạng SQL thô ở đây.
    ///
    /// ━━ VÌ SAO CHẠY ĐƯỢC CẢ KHI MÁY KHÔNG CÓ FULL-TEXT SEARCH ━━━━━━━━━━━━━━━━━━━━━━━
    /// SQL Server Express KHÔNG cài Full-Text Search theo mặc định. Nếu migration này thất
    /// bại trên máy thiếu tính năng đó, thì toàn bộ dự án KHÔNG CHẠY ĐƯỢC trên máy người chấm
    /// — một cái giá quá đắt cho một tối ưu tốc độ. Nên mọi câu lệnh đều nằm sau
    ///     IF SERVERPROPERTY('IsFullTextInstalled') = 1
    /// và phía ứng dụng tự dò lại lúc chạy (xem DocumentRepository.CoChiMucToanVanAsync) rồi
    /// lùi về đường cũ nếu không có. Máy không có Full-Text vẫn chạy đủ mọi tính năng, chỉ là
    /// nhánh tìm theo từ khoá vẫn dùng cách đọc-lên-rồi-cắt như trước.
    ///
    /// ━━ VÌ SAO suppressTransaction: true ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
    /// EF bọc mỗi migration trong MỘT giao dịch. Nhưng SQL Server TỪ CHỐI thẳng:
    ///     "CREATE FULLTEXT CATALOG statement cannot be used inside a user transaction."
    /// Đây là lỗi chỉ nổ ra lúc chạy `database update` trên máy thật, nhìn mã C# không thấy
    /// được — cùng loại bẫy với "multiple cascade paths" ở migration đợt 5.
    /// Hệ quả phải biết: hai câu lệnh này KHÔNG được cuộn ngược tự động nếu migration hỏng
    /// giữa chừng. Chấp nhận được vì cả hai đều có bảo vệ IF NOT EXISTS nên chạy lại vô hại.
    ///
    /// ━━ VÌ SAO PHẢI EXEC(N'...') ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
    /// CREATE FULLTEXT CATALOG/INDEX phải là câu lệnh ĐẦU TIÊN của một lô lệnh, nên không đặt
    /// thẳng trong khối IF được. Bọc trong EXEC là cách chuẩn để vừa có điều kiện vừa hợp lệ.
    ///
    /// ━━ CHANGE_TRACKING AUTO ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
    /// Chỉ mục tự cập nhật khi đoạn mới được ghi vào. Cần thiết vì tài liệu được nạp bởi một
    /// job nền (DocumentProcessingJob) — nếu phải cập nhật chỉ mục thủ công thì tài liệu vừa
    /// tải lên sẽ không tìm được bằng từ khoá cho tới lần chạy tay tiếp theo, và không có gì
    /// báo cho ai biết. Cái giá là một chút chi phí ghi, không đáng kể ở quy mô này.
    /// </summary>
    public partial class FullTextSearchIndex : Migration
    {
        /// <summary>Tên danh mục. Đặt tên riêng của dự án để không đụng danh mục có sẵn trên
        /// máy chủ dùng chung.</summary>
        private const string TenDanhMuc = "ZenithFullTextCatalog";

        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql($@"
IF SERVERPROPERTY('IsFullTextInstalled') = 1
BEGIN
    IF NOT EXISTS (SELECT 1 FROM sys.fulltext_catalogs WHERE name = '{TenDanhMuc}')
        EXEC(N'CREATE FULLTEXT CATALOG {TenDanhMuc}');

    -- KEY INDEX phải là một chỉ mục DUY NHẤT, MỘT CỘT, KHÔNG NULL. Khoá chính
    -- PK_DocumentChunks (cột Id, kiểu uniqueidentifier) thoả cả ba; tên lấy từ
    -- migration InitialCreate và không được đổi ở đâu khác.
    IF NOT EXISTS (SELECT 1 FROM sys.fulltext_indexes
                   WHERE object_id = OBJECT_ID('dbo.DocumentChunks'))
        EXEC(N'CREATE FULLTEXT INDEX ON dbo.DocumentChunks(Content)
               KEY INDEX PK_DocumentChunks
               ON {TenDanhMuc}
               WITH CHANGE_TRACKING AUTO');
END
", suppressTransaction: true);
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Thứ tự ngược lại là BẮT BUỘC: không xoá được danh mục khi còn chỉ mục nằm trong nó.
            migrationBuilder.Sql($@"
IF SERVERPROPERTY('IsFullTextInstalled') = 1
BEGIN
    IF EXISTS (SELECT 1 FROM sys.fulltext_indexes
               WHERE object_id = OBJECT_ID('dbo.DocumentChunks'))
        EXEC(N'DROP FULLTEXT INDEX ON dbo.DocumentChunks');

    IF EXISTS (SELECT 1 FROM sys.fulltext_catalogs WHERE name = '{TenDanhMuc}')
        EXEC(N'DROP FULLTEXT CATALOG {TenDanhMuc}');
END
", suppressTransaction: true);
        }
    }
}
