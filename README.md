# Zenith — Nền tảng học tập cá nhân hoá bằng AI

> Đồ án chuyên ngành — Trường Đại học Công nghệ TP.HCM (HUTECH), 2026
> Sinh viên thực hiện: **Huỳnh Huy** · MSSV 2380600811 · Lớp 23DTHJA1
> Giảng viên hướng dẫn: **ThS. Trịnh Đông Thạch Trúc**

| | |
|---|---|
| **Bản chạy online** | https://zenith-fnon.onrender.com |
| **Mã nguồn** | https://github.com/August308/zenith |
| **Kiểm tra máy chủ** | https://zenith-fnon.onrender.com/healthz (trả `Healthy` khi tiến trình web đang chạy) |

---

## 1. Giới thiệu đề tài

Sinh viên ôn thi thường gặp ba vấn đề: tài liệu nhiều nhưng không biết hỏi ai khi đọc không hiểu, tự làm đề nhưng không biết mình
yếu ở đâu, và ôn dồn sát ngày thi rồi quên nhanh. **Zenith** gom việc học quanh chính tài liệu của người học:

1. Tải tài liệu (PDF, DOCX, PPTX) lên → hệ thống tự đọc, chia đoạn, đánh chỉ mục.
2. **Hỏi đáp có dẫn nguồn (RAG)**: mỗi câu trả lời kèm đoạn trích bấm được để kiểm lại trong tài liệu gốc.
3. **Sinh quiz, thẻ ghi nhớ, sơ đồ tư duy** từ tài liệu; quiz thích ứng theo năng lực (IRT), thẻ ôn theo lịch ngắt quãng FSRS —
   tham số FSRS được huấn luyện lại theo từng người học và chỉ được dùng khi kiểm định thống kê cho thấy tốt hơn lịch chung.
4. **Phân tích điểm yếu** theo từng chủ đề từ chính lịch sử làm bài: mức nắm có khoảng tin cậy, phân biệt "đoán bừa" với
   "làm nhanh vì giỏi", phát hiện quên, hiểu nhầm, học thuộc đáp án — rồi đề xuất việc nên làm ngay và lộ trình chữa.
5. **Khoá học và ra đề thi** cho vai trò quản trị: giao tài liệu/quiz cho lớp, theo dõi chuyên cần, ma trận đề, nhiều mã đề, ca thi có
   đồng hồ phía máy chủ, phân tích câu hỏi sau thi.
6. **Bộ lọc tin nhắn tự huấn luyện**: một mô hình phân loại hai nhánh (TF-IDF n-gram ký tự và từ, cộng véc-tơ từ tự học; mỗi nhánh một lớp ẩn, huấn luyện bằng Python trên câu tiếng Việt, tiếng Anh và hơn 20 thứ tiếng khác,
   suy luận bằng C# thuần, < 1 ms/tin) đọc từng tin chat trước khi tin tốn lượt gọi AI — xã giao, lạc đề và chèn lệnh nhận
   câu trả lời mẫu. Đánh giá trên tập niêm phong viết trước khi huấn luyện; xem
   [tools/ml/phan-loai-tin-nhan](tools/ml/phan-loai-tin-nhan/README.md).
7. **Ví token**: mỗi lượt gọi AI trừ đúng số token nhà cung cấp báo về. Mỗi người có hạn mức miễn phí theo phiên 4 giờ và theo
   tuần; hết thì chờ hồi hoặc nạp thêm qua VNPay (môi trường sandbox), có ô đếm token trên thanh trên.

Quá trình làm từng tính năng, quyết định kỹ thuật và số đo: [BAN-GIAO.md](BAN-GIAO.md).

---

## 2. Dùng thử bản online

**Lưu ý trước khi mở:** web chạy trên gói miễn phí của Render, máy chủ **ngủ sau 15 phút không có ai truy cập**. Lần mở đầu tiên có
thể hiện trang "Application loading" khoảng 30–60 giây trong lúc máy chủ khởi động — đợi rồi tải lại trang là vào được.

### Tài khoản thử nghiệm

| Vai trò | Email | Mật khẩu | Có sẵn |
|---|---|---|---|
| **Sinh viên** | `sinhvien.demo@example.com` | `ZenithDemo@2026` | 30 ngày dữ liệu học mẫu (tài liệu, 20 lượt làm bài, thẻ ghi nhớ, chuỗi ngày học), đã ghi danh khoá học mẫu |
| **Quản trị (Admin)** | `admin.demo@example.com` | *ghi trong báo cáo nộp kèm* | Chủ khoá học mẫu "Nhập môn Cơ sở dữ liệu (khoá học mẫu)" |

Mật khẩu Admin không ghi ở đây vì kho mã là công khai, còn vai trò Admin xem được dữ liệu của mọi người dùng trên web.

Các tài khoản này được **tự tạo lại mỗi lần máy chủ khởi động** (`DemoAccountSeeder`): nếu người dùng trước đổi mật khẩu hoặc khoá
tài khoản, lần khởi động sau sẽ trả về đúng thông tin trong bảng; dữ liệu học mẫu được làm mới khi đã cũ hơn một ngày để chuỗi
ngày học và biểu đồ luôn tính tới hôm nay. Muốn trải nghiệm từ đầu, có thể tự đăng ký tài khoản mới ở trang Đăng ký.

### Gợi ý một lượt xem nhanh (khoảng 10 phút)

| Bước | Vai trò | Vào đâu | Thấy gì |
|---|---|---|---|
| 1 | Sinh viên | Tổng quan | Việc nên làm ngay, bầu trời tri thức, chuỗi ngày học |
| 2 | Sinh viên | Phân tích | Mức nắm từng chủ đề (radar + khoảng tin cậy), nguyên nhân yếu, dự báo điểm, việc nên làm ngay |
| 3 | Sinh viên | Khoá học → khoá học mẫu | Đọc bài giảng, làm quiz 10 câu, xem kết quả kèm giải thích và chẩn đoán từng câu |
| 4 | Sinh viên | Thẻ ghi nhớ | Ôn các thẻ đến hạn theo lịch FSRS |
| 5 | Sinh viên | Tài liệu → Tải lên | Tải một tệp PDF/DOCX của bạn → hỏi đáp có dẫn nguồn, tạo quiz/thẻ |
| 6 | Admin | Quản trị | Người dùng, khoá học (giao tài liệu/quiz, theo dõi học viên), ra đề thi, hộp thư hỗ trợ, mô hình điểm yếu |

Mọi chức năng gọi AI đi qua hai lớp hạn mức: **ví token** (miễn phí 100.000 token mỗi phiên 4 giờ và 500.000 token mỗi tuần;
hết thì nạp qua VNPay sandbox — gói 10.000đ / 20.000đ / 50.000đ) và trần **200 lượt/người/ngày** chống lạm dụng. Admin không bị tính.

---

## 3. Chức năng chính

### Vai trò Sinh viên

| Nhóm | Chức năng |
|---|---|
| Tài liệu | Tải PDF/DOCX/PPTX, xử lý nền có thanh tiến độ thời gian thực, đọc và hỏi song song trên một màn hình kèm mục lục |
| Hỏi đáp có dẫn nguồn | Hỏi trên một tài liệu, mọi tài liệu hoặc cả khoá học; tìm kiếm lai vector + từ khoá, xếp hạng lại; câu trả lời kèm trích dẫn bấm được và kiểm tra bám nguồn |
| Quiz | Sinh từ tài liệu (trắc nghiệm, đúng/sai, điền khuyết), quiz thích ứng theo năng lực, làm lại câu sai, "vì sao mình sai?", tự báo độ chắc chắn |
| Thẻ ghi nhớ | Tạo từ tài liệu, ôn theo FSRS, tham số được huấn luyện lại theo chính người học, kéo về mức thường gặp khi lịch sử còn ngắn (chỉ dùng khi chắc chắn tốt hơn lịch chung — kiểm định thống kê); ô "Nhịp quên của bạn" cho người học thấy trạng thái mô hình riêng của mình |
| Phân tích điểm yếu | Mức nắm theo chủ đề, 7 nhóm nguyên nhân yếu, đoán bừa theo kiểm định nhị thức, quên theo FSRS, hiểu nhầm theo phương án sai, dự báo điểm thi, lộ trình chữa điểm yếu |
| Mục phụ *(ẩn mặc định)* | Gia sư theo phiên, báo cáo tuần, lịch học và kế hoạch ôn, sơ đồ tư duy, tổng quan dạng âm thanh, đề cương và ghi chú theo đoạn, thi thử có đếm giờ, xuất Word/Anki, bản đồ nhiệt, trang đo chất lượng hỏi đáp. Đặt `Features:Extras` = `true` (trên Render: biến `Features__Extras`) để hiện lại; khi tắt, menu và các nút liên quan biến mất, các trang trả 404 |
| Động lực *(ẩn mặc định)* | XP/cấp độ, huy hiệu, bảng xếp hạng, thử thách hằng ngày, thi đấu 1-1 thời gian thực, trò chơi luyện từ. Đặt `Features:Gamification` = `true` (trên Render: biến `Features__Gamification`) để bật lại; khi tắt, menu và các ô liên quan biến mất, các trang trả 404 |
| Khoá học | Ghi danh, học tài liệu và làm quiz được giao, đề thi cuối khoá, hộp thư hỗ trợ với quản trị |
| Ví token | Ô đếm token còn lại, lịch sử dùng theo chức năng, nạp token qua VNPay sandbox (hoặc thanh toán mô phỏng khi chưa cấu hình khoá) |

### Vai trò Quản trị (Admin)

| Nhóm | Chức năng |
|---|---|
| Người dùng | Danh sách có phân trang, khoá/mở khoá, cấp quyền |
| Khoá học | Tạo/ẩn/công khai khoá, giao tài liệu và quiz, bảng theo dõi chuyên cần, cảnh báo học viên |
| Ra đề thi | Ngân hàng câu hỏi 4 mức nhận thức, ma trận đề, trộn nhiều mã đề, bản in + Word, ca thi vào bằng mã, phân tích câu hỏi (độ khó, độ phân biệt, KR-20) |
| Hỗ trợ | Hộp thư trả lời sinh viên thời gian thực |
| Cá nhân hoá FSRS | Số người đang dùng lịch ôn riêng trên dữ liệu thật; phòng thử nghiệm chạy đúng bộ huấn luyện trên người học mô phỏng (quên nhanh / trung bình / nhớ lâu) và so với đáp án |
| Bộ lọc tin nhắn | Bật/tắt/chạy bóng bộ phân loại tin chat lúc đang chạy, thử một câu xem xác suất từng nhãn, số liệu và tin bị gắn cờ 30 ngày, xuất CSV để gán nhãn huấn luyện lại |
| Đánh giá mô hình | Đo mô hình điểm yếu trên dữ liệu thật và học sinh mô phỏng (AUC, LogLoss, Brier, ECE) |
| Ví token | Xem ví và đơn nạp của mọi người, tặng token, đặt nhanh trạng thái hạn mức miễn phí để trình diễn |
| Trình diễn | Gieo/dọn bộ dữ liệu mẫu 30 ngày cho một tài khoản |

---

## 4. Công nghệ sử dụng

| Tầng | Công nghệ |
|---|---|
| Backend | ASP.NET Core 8 MVC, Clean Architecture 4 tầng (Domain · Application · Infrastructure · Web) |
| Cơ sở dữ liệu | SQL Server, Entity Framework Core 8 (22 migration), Full-Text Search khi máy chủ hỗ trợ |
| Frontend | Razor Views, JavaScript thuần (không framework), CSS tự thiết kế bằng design token (sáng/tối), icon SVG, Chart.js tự host, PWA (service worker) |
| AI sinh văn bản | Gemini qua OpenRouter |
| Embedding + rerank | Cohere `embed-v4.0` (1024 chiều) + `rerank-v3.5` |
| Mô hình tự huấn luyện | scikit-learn + numpy (huấn luyện, Python) → trọng số JSON nhúng trong DLL → suy luận C# thuần (phân loại tin nhắn chat) |
| Vector DB | Qdrant (Qdrant Cloud khi chạy online, Docker khi chạy máy cá nhân) |
| Lưu tệp | Cloudinary |
| Việc nền | Hangfire (lưu trên SQL Server) |
| Thời gian thực | SignalR (tiến độ xử lý tài liệu, hỗ trợ, thi đấu 1-1, trò chơi) |
| Xác thực | JWT trong cookie HttpOnly, BCrypt, chống CSRF, CSP có nonce, giới hạn tần suất |
| Đọc tài liệu | PdfPig (PDF), DocumentFormat.OpenXml (DOCX/PPTX) |
| Nhật ký | Serilog |
| Kiểm thử | xUnit, WebApplicationFactory + SQLite trong bộ nhớ |
| Triển khai | Docker, Render (web), SQL Server hosting (CSDL), GitHub Actions (CI) |

---

## 5. Cấu trúc mã nguồn

```
ZenithFinal/
├── Zenith.Domain/              Thực thể, enum, giao diện repository — không phụ thuộc tầng nào
├── Zenith.Application/         Nghiệp vụ: Features/<nhóm>/(Commands|Queries) + các luật thuần có test
│   └── Features/               Analysis (điểm yếu), Quizzes, Chat (RAG), Documents, Courses, Exams, ...
├── Zenith.Infrastructure/      EF Core (AppDbContext, Configurations, Migrations), repository,
│                               dịch vụ AI/Qdrant/Cloudinary/email, việc nền Hangfire, bộ gieo dữ liệu
├── Zenith.Web/                 Controllers, Views (Razor), wwwroot (CSS/JS/phông/icon), SignalR hubs, Program.cs
├── Zenith.Application.Tests/   Kiểm thử đơn vị cho luật nghiệp vụ và thuật toán
├── Zenith.Web.Tests/           Kiểm thử tích hợp chạy cả ứng dụng: phân quyền, CSRF, IDOR, mọi trang, hồi quy
├── database/                   schema.sql (script tạo CSDL) + hướng dẫn
├── tools/kiem-tra/             Bộ kiểm tĩnh và mô phỏng thuật toán (check_all.sh), bộ quét khoá API
├── .github/workflows/ci.yml    CI: build, test, dựng image Docker, chạy thử trên SQL Server trống
├── Dockerfile                  Image dùng cho Render
├── render.yaml                 Cấu hình dịch vụ Render (Blueprint) — chỉ tên biến, không chứa khoá
└── docker-compose.yml          Qdrant chạy cục bộ
```

Luồng một yêu cầu: `Controller` (Web) → `Handler` (Application) → `IUnitOfWork` / dịch vụ (Infrastructure) → `Result<T>` → View.
Chiều phụ thuộc được khoá bằng tham chiếu dự án: Domain không phụ thuộc ai, Application chỉ tham chiếu Domain, Infrastructure cài
đặt các giao diện của Application. Test kiến trúc (`Zenith.Web.Tests/KienTruc`) kiểm thêm: View chỉ nhận DTO/ViewModel, không nhận
thực thể Domain.

---

## 6. Cài đặt và chạy trên máy cá nhân

### 6.1 Yêu cầu

- .NET 8 SDK
- SQL Server (Express, LocalDB hoặc Docker)
- Docker Desktop (để chạy Qdrant cục bộ) — hoặc một cụm Qdrant Cloud miễn phí
- Khoá API: OpenRouter (AI), Cohere (embedding), Cloudinary (lưu tệp). Thiếu khoá thì web vẫn chạy, chỉ các chức năng tương ứng báo lỗi.

### 6.2 Lấy mã và cấu hình

```bash
git clone https://github.com/August308/zenith.git
cd zenith
cp Zenith.Web/appsettings.Example.json Zenith.Web/appsettings.json      # Windows: copy ...
```

Mở `Zenith.Web/appsettings.json` và thay mọi chỗ `<DIEN-GIA-TRI-THAT-O-DAY>`:

| Mục | Giá trị |
|---|---|
| `ConnectionStrings:DefaultConnection` | ví dụ `Server=.\SQLEXPRESS;Database=Zenith;Trusted_Connection=True;TrustServerCertificate=True` |
| `Jwt:Secret` | chuỗi ngẫu nhiên ≥ 32 ký tự |
| `Gemini:ApiKey` | khoá OpenRouter (`sk-or-v1-...`) |
| `Cohere:ApiKey` | khoá Cohere |
| `Cloudinary:*` | Cloud name, API key, API secret |
| `Qdrant:*` | Qdrant cục bộ: `Host=localhost`, `Https=false`, `ApiKey` để trống |

`appsettings.json` đã nằm trong `.gitignore` — **không commit tệp này**. Mẫu đủ mọi khoá: [`Zenith.Web/appsettings.Example.json`](Zenith.Web/appsettings.Example.json).

### 6.3 Cơ sở dữ liệu

Chọn một trong hai cách:

```bash
# Cách 1 — EF Core migration (khuyến nghị)
dotnet tool install --global dotnet-ef --version 8.0.10
dotnet ef database update --project Zenith.Infrastructure --startup-project Zenith.Web

# Cách 2 — chạy script SQL trên một CSDL trống
sqlcmd -S .\SQLEXPRESS -Q "CREATE DATABASE Zenith"
sqlcmd -S .\SQLEXPRESS -d Zenith -i database/schema.sql
```

Hoặc đặt `"Database": { "AutoMigrate": "true" }` để web tự áp dụng migration lúc khởi động (cách bản online đang dùng).
Chi tiết: [database/README.md](database/README.md).

### 6.4 Qdrant

```bash
docker compose up -d qdrant        # bảng điều khiển: http://localhost:6333/dashboard
```

### 6.5 Tài khoản và dữ liệu mẫu

Thêm vào `appsettings.json` (hoặc đặt biến môi trường `Admin__Email`, `DemoAccounts__Student__Email`, ...):

```json
"Admin":        { "Email": "admin@ten-mien-cua-ban", "Password": "mat-khau-manh", "FullName": "Quản trị viên" },
"DemoAccounts": {
  "Student": { "Email": "sinhvien.demo@example.com", "Password": "mat-khau-it-nhat-8-ky-tu" },
  "Admin":   { "Email": "admin.demo@example.com",    "Password": "mat-khau-it-nhat-8-ky-tu" }
}
```

Lần khởi động sau, web tạo Admin chính, hai tài khoản thử nghiệm, 30 ngày dữ liệu học mẫu và khoá học mẫu. Bỏ trống mục nào thì
mục đó không được tạo.

### 6.6 Chạy

```bash
dotnet run --project Zenith.Web
# mở https://localhost:7107 (hoặc http://localhost:5221)
```

---

## 7. Triển khai online

Bản online chạy bằng `Dockerfile` trên Render (gói miễn phí, vùng Singapore), CSDL SQL Server thuê ngoài, Qdrant Cloud.

1. Đẩy mã lên GitHub (`DAY-LEN-GITHUB.cmd` trên Windows: build + test + chặn tệp khoá + quét khoá API toàn bộ lịch sử rồi mới push).
2. GitHub Actions chạy CI; Render chỉ deploy khi CI xanh (`autoDeployTrigger: checksPass`).
3. Lúc khởi động, web tự áp dụng migration (`Database__AutoMigrate=true`), tạo Admin và tài khoản thử nghiệm từ biến môi trường.

Mọi khoá được đặt trong mục Environment của Render, không nằm trong mã. Danh sách biến môi trường, biến nào bí mật: [render.yaml](render.yaml).

---

## 8. Kiểm thử

```bash
dotnet test                         # toàn bộ
bash tools/kiem-tra/check_all.sh    # bộ kiểm tĩnh + mô phỏng thuật toán (cần Python 3)
```

- **2.277** test đơn vị (`Zenith.Application.Tests`) cho luật nghiệp vụ và thuật toán (IRT, FSRS, phân tích điểm yếu, chấm điểm, ...).
- **284** test tích hợp (`Zenith.Web.Tests`) chạy cả ứng dụng: phân quyền mọi trang, CSRF mọi POST, IDOR mọi action, mọi POST của
  chủ dữ liệu khi AI sập, kiến trúc, hồi quy từng lỗi đã sửa, tài khoản thử nghiệm.
- CI (`.github/workflows/ci.yml`) build bản Release, chạy toàn bộ test, dựng image Docker và mở thử các trang trên một SQL Server 2022 trống.

---

## 9. Tài liệu khác

| Tệp | Nội dung |
|---|---|
| [database/README.md](database/README.md) | Script CSDL, cách tạo lại, dữ liệu mẫu |
| [BAN-GIAO.md](BAN-GIAO.md) | Nhật ký phát triển theo từng đợt, quyết định kỹ thuật, số đo |
| [tools/kiem-tra/README.md](tools/kiem-tra/README.md) | Bộ kiểm tra tĩnh và mô phỏng |
| [tools/ml/phan-loai-tin-nhan/README.md](tools/ml/phan-loai-tin-nhan/README.md) | Mô hình phân loại tin nhắn: dữ liệu, huấn luyện, đánh giá, gán nhãn tin thật |

### Nguồn kế thừa

Một số thành phần nền kế thừa từ dự án EduRAG trước đó: `Result<T>`, mẫu nhóm SignalR, cấu hình Serilog, BCrypt. Phần còn lại
(xác thực JWT, việc nền Hangfire, xử lý tài liệu bằng C#, khoá học, vai trò Admin, hộp thư hỗ trợ, phân tích điểm yếu, ra đề thi)
được làm mới trong đồ án này.
