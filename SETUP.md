# 🚀 Hướng dẫn Setup Zenith từ Zero

## Yêu cầu

- Visual Studio 2022 (hoặc VS Code + .NET CLI)
- .NET 8 SDK
- SQL Server Express (hoặc LocalDB)
- Docker Desktop (để chạy Qdrant)
- Git

---

## Bước 1: Cài Docker & Chạy Qdrant

```bash
# Pull và chạy Qdrant
docker run -d --name qdrant -p 6333:6333 -p 6334:6334 qdrant/qdrant

# Kiểm tra
# Mở http://localhost:6333/dashboard → thấy Qdrant UI là OK
```

---

## Bước 2: Lấy API Keys

### Gemini API (miễn phí)
1. Vào https://aistudio.google.com
2. Click **Get API key** → **Create API key**
3. Copy key

### Cloudinary (miễn phí 25GB)
1. Đăng ký tại https://cloudinary.com
2. Vào Dashboard → copy **Cloud name**, **API Key**, **API Secret**

---

## Bước 3: Cấu hình appsettings.json

> ⚠️ **(2026-08-29) Quy tắc bảo mật — NF-S-06.**
> `appsettings.json` **đã được đưa vào `.gitignore`** vì nó chứa khoá thật (OpenRouter có tính
> tiền, Cohere, Cloudinary secret, JWT secret, Qdrant). Khi clone repo về, file này sẽ **không
> tồn tại** — đó là chủ ý.
>
> Cách làm đúng:
> ```bash
> cp Zenith.Web/appsettings.Example.json Zenith.Web/appsettings.json
> # rồi mở appsettings.json, thay mọi chỗ ghi DIEN_KHOA_CUA_BAN_VAO_DAY
> ```
>
> `appsettings.Example.json` là bản mẫu có đủ cấu trúc nhưng **không có khoá thật**, an toàn để
> commit — nó cũng đóng vai trò tài liệu cho biết dự án cần những khoá nào.
>
> 🔴 **Nếu repo đã từng được push lên GitHub trước ngày này:** thêm vào `.gitignore` là *chưa
> đủ* — lịch sử commit vẫn còn giữ nguyên khoá cũ và ai clone cũng đọc được. Bắt buộc phải vào
> từng nhà cung cấp (OpenRouter, Cohere, Cloudinary, Qdrant) **tạo khoá mới và thu hồi khoá cũ**.

Mở `Zenith.Web/appsettings.json` và điền:

```json
{
  "ConnectionStrings": {
    "DefaultConnection": "Server=.\\SQLEXPRESS;Database=ZenithDB;Trusted_Connection=True;TrustServerCertificate=True"
  },
  "Jwt": {
    "Secret": "your-32-char-random-secret-here!!!"
  },
  "Gemini": {
    "ApiKey": "AIza..."
  },
  "Cloudinary": {
    "CloudName": "...",
    "ApiKey": "...",
    "ApiSecret": "..."
  }
}
```

**Tạo Jwt:Secret ngẫu nhiên:**
```bash
# PowerShell
[System.Convert]::ToBase64String([System.Security.Cryptography.RandomNumberGenerator]::GetBytes(32))
```

### 🆕 (2026-09-01) Hai khoá cấu hình mới cho RAG — đều KHÔNG bắt buộc

```json
"Cohere": {
  "ApiKey": "…khoá Cohere bạn đã có sẵn cho embedding…",
  "EmbedModel": "embed-v4.0",
  "OutputDimension": 1024,

  "RerankModel": "rerank-v3.5",
  "EnableRerank": true
}
```

* **Không cần khoá mới.** Xếp hạng lại (rerank) dùng **chính khoá Cohere đang dùng cho
  embedding** — cùng nhà cung cấp, cùng tên miền, cùng hạn mức dùng thử. Nâng cấp này không
  thêm nhà cung cấp nào, không phát sinh khoản phí mới.
* **`EnableRerank: false`** tắt hẳn bước xếp hạng lại. Dùng khi hạn mức dùng thử đã cạn, hoặc
  khi muốn đo xem rerank thực sự đóng góp bao nhiêu (bật/tắt rồi so câu trả lời).
* **Thiếu `Cohere:ApiKey` cũng không sao.** `CohereRerankService.IsEnabled` tự trả về `false`
  và chat vẫn chạy bình thường, chỉ bỏ bước xếp hạng lại — đúng yêu cầu rủi ro **R-11** trong
  SRS (không để hệ thống chết vì một dịch vụ AI bên ngoài).

### 🆕 (2026-10-08, đợt 24) Hệ thống ra đề thi — thêm một migration

Đợt 24 thêm năm bảng (`BankQuestions`, `ExamPapers`, `ExamPaperItems`, `ExamSessions`,
`ExamSubmissions`). Không cần khoá cấu hình hay gói NuGet mới. Chạy:

```powershell
dotnet ef database update --project Zenith.Infrastructure --startup-project Zenith.Web
```

Chưa chạy thì phần còn lại của ứng dụng vẫn hoạt động; chỉ ba khu vực mới báo lỗi
(`/admin/bank`, `/admin/exams`, `/exam`).

Dùng thử nhanh (tài khoản Admin): **Quản trị → 🗃️ Ngân hàng** → "Nhập từ quiz" một bài quiz đã có →
chọn cả trang → **Duyệt** → tab **📝 Đề thi** → **Tạo đề** → điền ma trận → **Rút đề** → xem bản in /
tải Word → **Mở ca thi** → đọc mã 6 ký tự → đăng nhập tài khoản sinh viên → **Thêm → Ca thi** → gõ mã.

### 🆕 (2026-10-07, đợt 23) Một migration BẮT BUỘC và một khoá cấu hình tuỳ chọn

1. **Chạy migration trước khi mở ứng dụng** — đợt 23 thêm cột vào hai bảng dùng hằng ngày
   (`Documents`, `ChatSessions`) và ba bảng mới. Thiếu bước này thì trang Tài liệu, Chat và Tổng
   quan đều báo lỗi 500:

   ```powershell
   dotnet ef database update --project Zenith.Infrastructure --startup-project Zenith.Web
   ```

2. **Hạn mức lượt AI theo ngày** (không bắt buộc). Mặc định mỗi người 200 lượt/ngày, làm mới lúc
   0 giờ giờ Việt Nam; Admin không bị đếm. Muốn đổi thì thêm vào `appsettings.json`:

   ```json
   "Ai": { "DailyQuotaPerUser": 200 }
   ```

   Ghi `0` để tắt hẳn. Bộ đếm nằm trong bộ nhớ nên khởi động lại ứng dụng là về 0.

3. **Trang Đánh giá** (`/admin/eval`, chỉ Admin): sinh bộ câu hỏi từ một tài liệu rồi đo
   Recall@k / MRR / độ trễ của ba cấu hình truy hồi. Cột "lai + xếp hạng lại" cần `Cohere:ApiKey`
   và `Cohere:EnableRerank = true`; khoá dùng thử giới hạn 10 lượt xếp hạng lại mỗi phút nên 30 câu
   mất khoảng 4 phút.

### 🆕 (2026-09-01, đợt 2) Bốn nâng cấp KHÔNG cần cấu hình gì thêm

Bốn tính năng dưới đây chạy ngay sau khi build, không phải thêm khoá hay đổi `appsettings.json`:

| Nâng cấp | Chạm vào đâu | Cần biết |
|---|---|---|
| **Chip nguồn bấm được** | Chat → chip "Đoạn #3" dưới câu trả lời | Chỉ áp dụng cho tin nhắn **mới**. Tin nhắn cũ vẫn hiện chip nhưng không bấm được — do dạng lưu cũ không kèm mã tài liệu. Không cần migration. |
| **Chunking theo ngữ nghĩa** | Xử lý tài liệu | Chỉ áp dụng cho tài liệu **tải lên sau khi nâng cấp**. Muốn tài liệu cũ được hưởng thì xoá và tải lại. |
| **Kiểm định câu hỏi AI** | Sinh quiz | Câu hỏi hỏng bị loại tự động; nếu loại sạch thì báo lỗi và bạn sinh lại. Lý do loại được ghi vào log (`Kiểm định câu hỏi:`). |
| **Đệm câu trả lời theo ngữ nghĩa** | Chat | Hỏi lại câu tương tự trong 30 phút thì trả lời tức thì, không tốn hạn mức API. Log ghi `Dùng lại câu trả lời đã đệm`. Tự xoá khi tài liệu được xử lý lại. |

> 💡 **Muốn tài liệu cũ dùng được chunking mới?** Xoá tài liệu trên trang Tài liệu rồi tải lên
> lại. Không có lệnh "đánh chỉ mục lại" vì việc đó cần gọi lại toàn bộ embedding — tốn hạn mức
> Cohere đúng bằng lần đầu, nên để bạn tự quyết định làm với tài liệu nào.

---

## Bước 4: Migration Database

```bash
cd Zenith.Web

# Apply toàn bộ migration (KHÔNG cần chạy `migrations add` — các file migration đã có sẵn
# trong Zenith.Infrastructure/Migrations/)
dotnet ef database update --project ../Zenith.Infrastructure --startup-project .
```

### ⚠️ NÂNG CẤP TỪ BẢN CŨ (2026-09-01) — BẮT BUỘC chạy lệnh trên

Đợt nâng cấp 01/09/2026 thêm **8 cột mới**, gói trong migration
`20260901000000_FsrsAndAdaptiveQuiz`. Nếu bỏ qua bước này, ứng dụng sẽ chạy lên bình thường
rồi **đổ lỗi `Invalid column name 'Stability'`** ngay lần đầu mở trang Flashcard — vì mã đã
đọc cột mới còn DB thì chưa có.

| Bảng | Cột thêm | Dùng cho |
|---|---|---|
| `Flashcards` | `Stability`, `Difficulty`, `State`, `LastReviewAt`, `Lapses` | FSRS v5 thay SM-2 |
| `Questions` | `DifficultyLevel` | Quiz thích ứng |
| `Quizzes` | `IsAdaptive`, `AdaptiveLength` | Quiz thích ứng |

**An toàn với dữ liệu cũ.** Không cột nào bị xoá hay đổi kiểu; mọi cột mới đều có giá trị mặc
định. Flashcard cũ giữ nguyên tiến độ: lần ôn kế tiếp, `FsrsScheduler.FromLegacySm2` tự quy
đổi từ `Interval` + `EaseFactor` cũ sang `Stability` + `Difficulty` — thẻ đang hẹn 60 ngày
KHÔNG bị kéo về 1 ngày. Muốn quay lui thì `dotnet ef database update 20260824040413_InitialCreate`
sẽ gỡ đúng 8 cột đó.

**Kiểm tra đã chạy đúng chưa:**

```sql
SELECT name FROM sys.columns WHERE object_id = OBJECT_ID('Flashcards') AND name = 'Stability';
-- Trả về 1 dòng ⇒ migration đã áp dụng.
```

---

### 🆕 (2026-09-04, đợt 6) Chỉ mục toàn văn — TUỲ CHỌN, không cài vẫn chạy đủ

Migration `20260904000000_FullTextSearchIndex` tạo một chỉ mục Full-Text Search trên cột
`DocumentChunks.Content`. Nó giúp nhánh tìm theo từ khoá của RAG lọc bằng chỉ mục thay vì
đọc vài trăm đoạn lên bộ nhớ, và nhờ vậy tìm được cả những tài liệu cũ trước đây bị cắt mất.

**Không cài Full-Text Search thì mọi thứ vẫn chạy bình thường.** Migration tự kiểm
`SERVERPROPERTY('IsFullTextInstalled')` nên nó không bao giờ làm hỏng `database update`, và
ứng dụng tự dò lại lúc chạy rồi lùi về cách tìm cũ. Bạn chỉ mất tốc độ, không mất tính năng.

Kiểm tra máy bạn có chưa:

```sql
SELECT SERVERPROPERTY('IsFullTextInstalled');   -- 1 = có, 0 hoặc NULL = chưa cài
```

⚠️ **NẾU BẠN CÀI FULL-TEXT SEARCH SAU KHI ĐÃ CHẠY MIGRATION** thì phải tạo chỉ mục bằng tay.
Lý do: lần chạy trước đã được ghi vào bảng `__EFMigrationsHistory` là "xong" (dù thân nó
không làm gì vì thiếu tính năng), nên `dotnet ef database update` sẽ không bao giờ chạy lại
nó nữa. Chạy đoạn dưới đây một lần trong SSMS là đủ:

```sql
IF NOT EXISTS (SELECT 1 FROM sys.fulltext_catalogs WHERE name = 'ZenithFullTextCatalog')
    CREATE FULLTEXT CATALOG ZenithFullTextCatalog;
GO
IF OBJECTPROPERTY(OBJECT_ID('dbo.DocumentChunks'), 'TableHasActiveFulltextIndex') = 0
    CREATE FULLTEXT INDEX ON dbo.DocumentChunks(Content)
        KEY INDEX PK_DocumentChunks
        ON ZenithFullTextCatalog
        WITH CHANGE_TRACKING AUTO;
GO
```

Cách biết ứng dụng đang dùng đường nào: khi khởi động và có lượt chat đầu tiên, nếu chỉ mục
không sẵn sàng thì log ghi một dòng `Information` nói rõ điều đó cùng lý do. Không có dòng
đó nghĩa là đường nhanh đang hoạt động.

---

## Bước 5: Chạy ứng dụng

```bash
cd src/Zenith.Web
dotnet run
```

Mở trình duyệt: **https://localhost:7107**

---

## Thứ tự khởi động chuẩn

1. Docker Desktop (Qdrant) ✅
2. SQL Server Express ✅
3. `dotnet run` trong Zenith.Web ✅

---

## Troubleshooting

| Lỗi | Giải pháp |
|-----|-----------|
| Qdrant connection refused | Chạy `docker start qdrant` |
| SQL Server error | Kiểm tra connection string, đảm bảo SQL Server đang chạy |
| Gemini 429 rate limit | Free tier: 15 req/min — chờ 1 phút và thử lại |
| JWT invalid | Đảm bảo Jwt:Secret ≥ 32 ký tự |
| Cloudinary upload fail | Kiểm tra 3 keys CloudName/ApiKey/ApiSecret |

---

## Cấu trúc project

```
Zenith/
├── src/
│   ├── Zenith.Domain/          # Entities, Enums, Interfaces
│   ├── Zenith.Application/     # Use Cases, DTOs, Handlers
│   ├── Zenith.Infrastructure/  # EF Core, Gemini, Qdrant, Cloudinary
│   └── Zenith.Web/             # Controllers, Views, Middleware
├── Zenith.sln
├── README.md
└── SETUP.md  ← bạn đang đọc file này
```

---

## Notes quan trọng

- **TimeTakenSeconds**: Frontend gửi lên khi submit quiz — WeaknessEngine dùng để detect đoán mò
- **Topic field**: Gemini phải sinh topic ≤ 3 từ — GroupBy cho radar chart  
- **Hangfire Dashboard**: http://localhost:5221/hangfire (chỉ trong Development)
- **Middleware order**: JwtCookie → GlobalException → UseRouting → UseAuth → UseAuthorization

---

## Đo hiệu năng để điền vào báo cáo (NF-P-01…06)

🆕 (2026-08-29) SRS mục 2.2.1 đặt 6 mốc hiệu năng nhưng trước đây không có chỗ nào đo.
Giờ mỗi thao tác đó đều tự ghi thời gian vào log với tiền tố `[PERF]`.

**Bước 1** — chạy app và thao tác thật một lượt: upload 1 tài liệu, hỏi AI vài câu,
sinh 1 quiz 10 câu, mở trang Phân tích điểm yếu.

**Bước 2** — lọc số ra khỏi log:

```powershell
# Windows
findstr "[PERF]" Logs\zenith-*.log
```
```bash
# Linux / macOS
grep "\[PERF\]" Logs/zenith-*.log
```

Mỗi dòng có dạng:
```
[PERF] NF-P-03 QuizGeneration mất 8420ms (mốc 15000ms)
```
Vượt mốc thì dòng đó ghi ở mức `WRN` kèm chữ **VƯỢT**, rất dễ lọc riêng.

| Mã | Thao tác đo | Nhãn trong log | Mốc SRS |
|---|---|---|---|
| NF-P-01 | Mọi request HTTP | Serilog request logging (đã bật sẵn) | < 500ms |
| NF-P-02 | Một lượt AI trả lời chat | `NF-P-02 AiChat` | < 8s |
| NF-P-03 | Sinh quiz bằng AI | `NF-P-03 QuizGeneration` | < 15s |
| NF-P-04 | Xử lý tài liệu (job nền) | `NF-P-04 DocumentProcessing` | < 60s |
| NF-P-05 | Tìm kiếm vector Qdrant | `NF-P-05 QdrantSearch` | < 200ms |
| NF-P-06 | Phân tích điểm yếu | `NF-P-06 WeaknessAnalysis` | < 500ms |

---

## Chạy unit test (NF Maintainability)

🆕 (2026-08-29) Solution có thêm project `Zenith.Application.Tests` (xUnit).

```bash
dotnet restore          # lần đầu — tải xunit về
dotnet test
```

Xem độ bao phủ:
```bash
dotnet test --collect:"XPlat Code Coverage"
```

Test tập trung vào phần lõi thuần tính toán của tầng Application: 8 pattern của WeaknessEngine,
luật Thử thách hằng ngày, LevelCalculator và bộ dựng prompt RAG — đều là hàm không I/O nên chạy
nhanh và không cần database.
