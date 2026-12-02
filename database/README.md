# Cơ sở dữ liệu Zenith

Hệ quản trị: **SQL Server** (2019/2022, Express, LocalDB hoặc dịch vụ thuê ngoài). Lược đồ do Entity Framework Core 8 quản lý
bằng migration trong `Zenith.Infrastructure/Migrations/` — đó là nguồn gốc duy nhất; `schema.sql` ở đây được **sinh ra** từ chính
các migration đó.

## Tệp

| Tệp | Nội dung |
|---|---|
| `schema.sql` | Script **idempotent** tạo toàn bộ bảng, khoá, chỉ mục (gồm cả 21 migration). Chạy nhiều lần không lỗi: mỗi migration được bọc trong kiểm tra `__EFMigrationsHistory`, migration nào đã có thì bỏ qua. Chỉ mục toàn văn (Full-Text Search) chỉ được tạo khi máy chủ có cài tính năng này. |

## Tạo cơ sở dữ liệu

```bash
# Cách 1 — EF Core (khuyến nghị khi đã có mã nguồn)
dotnet ef database update --project Zenith.Infrastructure --startup-project Zenith.Web

# Cách 2 — script SQL (SSMS hoặc sqlcmd), trên một CSDL trống
sqlcmd -S .\SQLEXPRESS -Q "CREATE DATABASE Zenith"
sqlcmd -S .\SQLEXPRESS -d Zenith -i database/schema.sql

# Cách 3 — để web tự làm lúc khởi động (bản online dùng cách này)
#   appsettings.json:  "Database": { "AutoMigrate": "true" }
#   biến môi trường:   Database__AutoMigrate=true
```

Ba cách cho ra cùng một lược đồ và cùng ghi bảng `__EFMigrationsHistory`, nên có thể đổi cách giữa chừng mà không xung đột.

## Dữ liệu mẫu

Dữ liệu mẫu **không** nằm trong script SQL, vì hai lý do:

1. Mật khẩu phải được băm BCrypt bằng đúng mã của ứng dụng — một dòng `INSERT` mật khẩu viết sẵn hoặc không đăng nhập được, hoặc
   để lộ mật khẩu thật trong kho mã công khai.
2. Dữ liệu học mẫu (lượt làm bài, chuỗi ngày học, thẻ đến hạn) phải tính theo **ngày hôm nay**; ngày ghi cứng trong SQL sẽ cũ dần và
   các biểu đồ trống trơn sau vài tuần.

Thay vào đó, ứng dụng tự gieo lúc khởi động khi có cấu hình:

| Cấu hình (biến môi trường) | Tạo ra |
|---|---|
| `Admin__Email`, `Admin__Password` | Tài khoản Admin chính (`AdminSeeder`) |
| `DemoAccounts__Student__Email`, `DemoAccounts__Student__Password` | Tài khoản Sinh viên thử nghiệm + 30 ngày dữ liệu học mẫu (tài liệu, 20 lượt làm bài, thẻ ghi nhớ, nhật ký học) — làm mới khi đã cũ hơn 1 ngày |
| `DemoAccounts__Admin__Email`, `DemoAccounts__Admin__Password` | Tài khoản Admin thử nghiệm, chủ của khoá học mẫu (1 bài giảng + 1 quiz 10 câu), sinh viên thử nghiệm được ghi danh sẵn |

Mã nguồn: `Zenith.Infrastructure/Data/AdminSeeder.cs`, `DemoAccountSeeder.cs`, `DemoSeeder.cs`. Ngoài ra, Admin có thể gieo/dọn bộ dữ
liệu 30 ngày cho tài khoản của mình ở trang Trình diễn.

## Sinh lại `schema.sql` sau khi thêm migration

```bash
dotnet ef migrations script --idempotent --output database/schema.sql \
  --project Zenith.Infrastructure --startup-project Zenith.Web
```
