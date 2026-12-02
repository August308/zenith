# Zenith — Bàn giao cuối cùng (cập nhật 30/11/2026, đợt 46 — phân tích điểm yếu bản hoàn thiện)

> Đây là bản **tóm tắt một trang** cho người tiếp quản: Zenith đang ở đâu, chạy thế nào, sửa rồi đưa lên ra sao, còn gì
> phải làm. Chi tiết kỹ thuật từng đợt (vì sao chọn cách này, đã kiểm gì) nằm trong **`BAN-GIAO.md`**, các mục 6n–6zb.
> Tệp này **không chứa khoá hay mật khẩu nào**. Mọi bí mật nằm ở `appsettings.json` / `appsettings.Admin.json` trên máy
> August và trong trang *Environment* của Render.

---

## 1. Trạng thái hiện tại

| Hạng mục | Tình trạng |
|---|---|
| Web công khai | **https://zenith-fnon.onrender.com**: Live từ 29/10/2026. Đợt 41 + 42 đã push 17/11 (commit `61d13da`, `sw.js` v36) — chưa kiểm lại Render đã deploy bản đó chưa. Đợt 43 + 44 lên web khi push (`sw.js` v37) |
| Build | Debug + Release 0 lỗi, 0 cảnh báo C# (30/11, sau đợt 46) |
| Test | **1.943 + 43 đạt** (30/11, sau đợt 46 + soát lỗi trước build — thêm `WeaknessEvidenceTests` 34 ca). `check_all.sh` sạch toàn bộ. Trước đó: 1.896 + 23 (24/11, sau đợt 44). 23 là project mới **`Zenith.Web.Tests`**: chạy cả ứng dụng trong bộ nhớ (SQLite, dịch vụ ngoài giả) để kiểm phân quyền, CSRF mọi POST, IDOR mọi action, mọi trang < 500, view không nhận entity, 11 ca hồi quy — BAN-GIAO 6za.3. `check_all.sh` sạch. Build thật `dotnet build Zenith.sln`: 0 lỗi, 0 cảnh báo C# (chỉ NU1603 do chạy bằng nguồn gói cục bộ). Mô hình EF so với snapshot: 19 migration, **không còn thay đổi chờ** |
| CI GitHub | Xanh cả `build` lẫn `docker` (job dựng image, chạy 19 migration trên SQL Server trống, mở thử ~30 trang) — bằng chứng: Render đã tự deploy đợt 37, mà Render chỉ deploy khi CI xanh |
| Qdrant | **Cluster mới 06/11** (cluster cũ bị Qdrant xoá vì không dùng quá lâu): GCP `australia-southeast1`. Phải khai Host + ApiKey mới ở Render và máy, rồi xử lý lại tài liệu — xem mục 7 |
| Migration | 21 migration, mới nhất `20261130055143_Dot46BangChungHoc` (3 cột NULL được: `Questions.SourceQuestionId` + chỉ mục, `Questions.DistractorNotesJson`, `QuizAttempts.ConfidenceJson`). Mô hình khớp snapshot |
| Kho mã | GitHub **riêng tư** `August308/zenith`, nhánh `main`. Đã kiểm: không có `appsettings` thật nào trong kho |

**Chưa kiểm trên web thật** (cần làm theo bảng ở mục 6): tải PDF, hỏi đáp có nguồn, `/health` báo Qdrant đạt (sau khi đổi sang cluster mới).

---

## 2. Hệ thống đang chạy ở đâu

```
Trình duyệt ──https──► Render  (dịch vụ "zenith", gói Free, Singapore, chạy bằng Docker)
                         ├── Somee      MS SQL 2022 Express, CSDL "zenithh"   ← dữ liệu + Hangfire + khoá Data Protection
                         ├── Qdrant Cloud   collection "zenith_documents"     ← vector tài liệu (dùng chung với máy August;
                         │                  cluster GCP Sydney tạo 06/11)
                         ├── Cloudinary                                       ← tệp PDF/DOCX gốc
                         └── OpenRouter (google/gemini-3.5-flash-lite) + Cohere (embed-v4.0, rerank-v3.5)
```

- **Vì sao Somee chứ không phải Azure SQL:** August đổi ngày 29/10. Lý do: không cần mở tường lửa cho dải IP của Render,
  không giới hạn giờ chạy mỗi tháng. `HUONG-DAN-DEPLOY-RENDER.md` vẫn viết theo Azure. Phần Render, GitHub và CI trong đó
  vẫn đúng y nguyên; phần CSDL thì làm theo mục 2a dưới đây.
- **Máy cá nhân của August** vẫn chạy như cũ: SQL Server `localhost\SQLEXPRESS01`, CSDL `ZenithDB`, `https://localhost:7107`.
  Hai CSDL **độc lập**: dữ liệu trên máy không tự lên web và ngược lại.

### 2a. CSDL Somee
- Tạo trong bảng điều khiển somee.com → **MS SQL → Databases**. Login `August308_SQLLogin_1`.
- Chuỗi kết nối lấy ở trang CSDL, **thêm vào cuối** `;TrustServerCertificate=True;Connection Timeout=60`. Thiếu
  `TrustServerCertificate=True` thì .NET 8 từ chối kết nối, vì chứng chỉ của Somee không qua được bước kiểm tra mặc định.
- Bảng **không** tạo bằng tay: Zenith tự chạy migration lúc khởi động (`Database__AutoMigrate=true`). Lần đầu mất khoảng
  45 giây.

---

## 3. Biến môi trường trên Render (dịch vụ zenith → Environment)

Khai trong `render.yaml`. Đổi giá trị: sửa trên Render → **Save**, Render tự khởi động lại, không cần build lại.

| Nhóm | Biến | Nguồn giá trị |
|---|---|---|
| CSDL | `ConnectionStrings__DefaultConnection` | Chuỗi Somee (mục 2a) |
| | `Database__AutoMigrate` = `true` · `DataProtection__PersistToDatabase` = `true` · `Proxy__TrustCloudflareHeaders` = `true` | Cố định |
| Đăng nhập | `Jwt__Secret` | Render tự sinh, **khác** khoá trên máy |
| | `Auth__AllowRegistration` | `true` / **`false` sau khi tạo xong tài khoản cho hội đồng** |
| Admin | `Admin__Email`, `Admin__Password` | Mật khẩu web **khác** mật khẩu ở máy |
| AI | `Gemini__ApiKey`, `Cohere__ApiKey` | `appsettings.json` |
| | `Ai__DailyQuotaPerUser` = `200` · `Ai__GlobalDailyQuota` = `1000` | Trần chung bảo vệ tiền nạp OpenRouter |
| Lưu trữ | `Cloudinary__CloudName/ApiKey/ApiSecret`, `Qdrant__Host/ApiKey` | `appsettings.json` |
| Email | `Email__Username`, `Email__Password` = `placeholder` | Tắt có chủ ý, xem mục 7 |
| Việc nền | `Hangfire__WorkerCount` = `2` · `Hangfire__QueuePollSeconds` = `10` | Chỉnh cho máy 0,1 CPU |

---

## 4. Sửa mã rồi đưa lên web

1. Sửa trên máy → bấm đúp **`KIEM-TRA-THAT.cmd`** (build + test) → phải xanh.
2. Mở `cmd` (hoặc PowerShell) trong `ZenithFinal`:
   ```
   git add -A
   git commit -m "mô tả thay đổi"
   git push
   ```
3. GitHub chạy CI khoảng 10 phút. **Xanh** thì Render tự deploy (`autoDeployTrigger: checksPass`); **đỏ** thì Render giữ
   nguyên bản đang chạy. Xem lỗi: Actions → lần chạy → job đỏ → ⚙ → *View raw logs*.
4. Có migration mới thì **không** cần làm gì thêm: lần khởi động sau tự áp dụng.

> ⚠️ `.github/workflows/ci.yml` phải sửa **bằng tay**: công cụ ghi tệp từ xa của Claude không được ghi vào `.github/`.
> 🔧 (đợt 35) Đây là bản DUY NHẤT — bản sao `tools/ci/` đã bỏ (hai bản từng lệch nhau). Claude cần đổi CI thì gửi nội dung mới.

---

## 5. Đợt 30–46 đã làm gì (một dòng mỗi đợt)

| Đợt | Nội dung | Chi tiết |
|---|---|---|
| 30 | Một tệp giao diện `zenith-ui.css` thay 4 tệp CSS cũ; khung Linear, trang học 3 cột, chế độ tập trung | BAN-GIAO 6n |
| 31 | Hệ chuyển động `zenith-motion.js` cho mọi chức năng (tôn trọng "giảm chuyển động") | 6o |
| 32 | Giao diện **Aurora**; tối ưu: nền sao canvas → CSS, chỉ hoạt cảnh transform/opacity, nén Brotli/Gzip + cache dài hạn | 6p |
| 33 | Rà lỗi toàn bộ, **8 lỗi đã sửa**, đóng gói Docker, đưa lên Render | 6q |
| 34 | Giao diện **"điện ảnh"** cho mọi trang (`cinema.css`, Barlow Condensed, trình đơn MENU), trang chủ **Three.js + Lenis** | 6r |
| 35 | Dọn dẹp + debug: khách bị đá sang Đăng nhập ở Quyền riêng tư / 404 · bộ kiểm hết báo nhầm · xoá ~3 MB tệp chết | 6s |
| 36 | Hoàn thiện giao diện: câu hỏi trang chữa điểm yếu đọc được lại · văn xuôi chữ đọc ~70 ký tự/dòng · bỏ toàn bộ emoji (icon SVG) · bỏ bóng đổ sót · màn ôn thẻ / làm quiz / thi kiểu điện ảnh · trang đăng nhập hai cột | 6t |
| 37 | Dọn mã và tệp không ai dùng (lớp, hàm, ~50 quy tắc CSS, 3 tệp công cụ) · sửa 2 lỗi mất từ đợt 30: sơ đồ tư duy không hiện cạnh nối, Tổng quan âm thanh mất màu người dẫn | 6u |
| 38 | Kiểm tra lần cuối trước báo cáo: mã sạch, trang công khai không lỗi ở 1440/375px · 4 trang xác thực + màn học có `h1` (giao diện giữ nguyên) · `sw.js` v32 · đổi sang cluster Qdrant mới | 6v |
| 39 | Rà lại mã chết, chỉ xoá thứ không ai dùng kể cả test: 3 hằng/mảng C#, `IUnitOfWork.WordPackItems`, `ViewBag.AdminCount`, `.icon-tile*` + `@keyframes spin`, gói FluentValidation · `sw.js` v33 · không đụng CSDL | 6w |
| 40 | Rà giao diện web và sửa toàn bộ: ô chat/Đọc + hỏi không còn rơi dưới mép màn hình, nhiệt đồ "Nhịp học" hiện lại, bản tóm tắt dựng Markdown, chat điện thoại thu gọn danh sách, tiêu đề trang nhỏ lại, tên hội thoại theo câu hỏi đầu, "Gần đây" chỉ hoạt động học, mục lục lọc dòng rác, gỡ menu "Thêm", hiệu ứng chỉ lần đầu mỗi trang, thang cỡ chữ + 5 mốc co giãn, trang chủ ngắn hơn ~1/3 · `sw.js` v34 · không migration | 6x |
| 41 | Tối ưu hệ thống, chỉ thay đổi an toàn: mỗi trang bớt 2–7 câu SQL (30 trang 192 → 124 câu; mỗi câu ≈ 0,15–0,2 s trên Render ⇒ Tổng quan ước nhanh ~0,5 s, Điểm yếu ~1 s, Hồ sơ ~1,2 s), HTML ra giống hệt · tách đăng ký handler khỏi `Program.cs` · Hỏi tài liệu hết tràn ngang trên điện thoại, dòng dẫn Tổng quan đúng cho người mới, trang chủ mở nhanh hơn trên máy yếu · `sw.js` v35 · không migration | 6y |
| 42 | **Bản chốt** — tối ưu theo số đo thật trên Render: tự lưu SignalR + Chart.js (khi trình duyệt chưa có bản lưu, CDN tốn 138 ms / 481 ms), CSP chỉ còn `'self'` · màn đọc tài liệu dùng câu SQL nhẹ (dữ liệu kéo về 1.207 → 491 KB; 5.406 → 491 KB khi có sơ đồ + âm thanh) · HTML 37 trang giống hệt · `sw.js` v36 · không migration. Từ đây không thêm/bớt tính năng | 6z |
| 43 | **Sửa toàn bộ phát hiện review → 10/10**: Gia sư nộp trống hết 500, chat kiểm quyền `documentId`, /quiz hết N+1, chặn chat > 4.000 ký tự, chặn nộp quiz hai lần, lỗi AI nói tiếng Việt, Admin › Người dùng phân trang · logic 4 controller béo dời sang Application, view hết nhận entity · `Zenith.Web.Tests` · giao diện: hết nhảy bố cục (CLS ≤ 0,006), tương phản đạt cả chế độ sáng, 2 họ phông, 6 bậc cỡ chữ, cỡ chạm 44px trên điện thoại, đủ vòng tiêu điểm, axe 0 vi phạm · `sw.js` v37 | 6za |
| 44 | **Soát lại logic phần đợt 43**: 4 lỗi thật trong chính phần đợt 43 viết — nộp trắng ở Gia sư (ô điền khuyết rỗng vẫn bị chấm 0), phản hồi nộp quiz trùng thiếu nhận xét + ca nộp song song, `?page` khổng lồ tràn số, Back sau khi nộp kẹt nút. Mỗi lỗi có test đỏ trên mã cũ | 6zb |
| 45 | Sửa 13 phát hiện review (migration `Dot45ChongGianLan`; gộp `cinema.css` vào `zenith-ui.css`, màu biểu đồ theo token, gợi ý chat đổi sang POST) · `sw.js` v38 | — |
| 46 | **Phân tích điểm yếu bản hoàn thiện**: lớp bằng chứng (chỉ LẦN ĐẦU gặp câu mới vào mức nắm — làm lại/nộp lại không còn "xoá" điểm yếu) · một thước đo cho radar, hồ sơ, kế hoạch (thêm mức "Chưa chắc") · đoán bừa theo kiểm định nhị thức, người giỏi làm nhanh không bị gắn oan · nút tự báo "chắc / phân vân" · nhãn hiểu nhầm cho phương án sai · trí nhớ FSRS theo chủ đề · yếu tố thứ 7 "Thuộc đáp án" · "Việc nên làm ngay" + dự báo điểm · trang Admin › Mô hình điểm yếu (AUC/Brier/ECE + học sinh mô phỏng) · `sw.js` v39 · 1 migration | 6zc |

Tám lỗi đợt 33 (đều đã sửa, có test hoặc CI chứng minh):
1. Việc định kỳ Hangfire không đăng ký khi chạy Production.
2. Nút "Sinh lại kho câu" của vòng chữa không lưu được.
3. Kết quả kiểm để trong cookie quá cỡ, bị proxy chặn.
4. Giờ chat và giờ hồ sơ lệch 7 tiếng.
5. Trang Đăng ký không hiện lỗi.
6. Link đặt lại mật khẩu tin vào tiêu đề Host.
7. Gửi SMTP treo tới 2 phút.
8. Thiếu cấu hình Cloudinary làm 6 trang lỗi 500.

---

## 6. Giới hạn của gói miễn phí và việc cần làm trước buổi bảo vệ

| Giới hạn | Hệ quả | Cách xử lý |
|---|---|---|
| Render ngủ sau 15 phút không ai vào | Lần mở đầu chờ khoảng 1 phút | Mở web **trước giờ demo 5–10 phút** |
| Render 512 MB RAM, 0,1 CPU | Xử lý PDF chậm; PDF quá lớn có thể làm sập tiến trình (*Exited with status 137*) | Demo bằng tài liệu **đã xử lý sẵn**, PDF dưới khoảng 20 trang |
| Somee 30 MB dữ liệu | Đầy nếu tải nhiều giáo trình dày | 3–5 tài liệu vừa phải, xoá tài liệu thử |
| Somee xoá CSDL không hoạt động 30 ngày | Mất toàn bộ dữ liệu web | Đăng nhập somee.com và mở web **ít nhất 2 tuần/lần** |
| Qdrant Cloud miễn phí tự tạm dừng sau **1 tuần** không dùng, **bị xoá** sau 4 tuần (đã xảy ra 06/11) | Hỏi đáp mất phần tìm theo nghĩa, chỉ còn tìm từ khoá; bị xoá thì mất hết vector | Dùng hỏi đáp **ít nhất mỗi tuần một lần**; tạm dừng thì cloud.qdrant.io → **Resume** |
| Khoá Cohere Trial: 10 lượt/phút | Một câu hỏi có thể dùng hết hạn mức của phút đó | Hỏi chậm khi demo, không bấm liên tục |

**Danh sách kiểm tra web thật** (chưa làm, ghi kết quả vào đây):

| # | Làm | Đúng khi | Kết quả |
|---|---|---|---|
| 1 | Mở trang chủ (chưa đăng nhập) | Nền đen, quả cầu 3D; bấm "Quyền riêng tư" ở chân trang **không** bị đá sang Đăng nhập | ☐ |
| 2 | Đăng nhập Admin | Vào Tổng quan, có mục Quản trị | ☐ |
| 3 | Tải PDF 2–5 trang | Hiện "Sẵn sàng" sau 1–3 phút | ☐ |
| 4 | Hỏi đáp trên tài liệu đó | Có câu trả lời kèm nguồn [1][2] | ☐ |
| 5 | `/health` khi là Admin | `database` và `qdrant` đều `Healthy` | ☐ |
| 6 | `/tutor` `/document` `/quiz` `/flashcard` `/profile` | Không lỗi 500 | ☐ |
| 7 | Tạo tài khoản hội đồng rồi đặt `Auth__AllowRegistration=false` | `/auth/register` báo "đang tạm đóng" | ☐ |

**Ngày bảo vệ:** mở web trước 10 phút → Resume Qdrant nếu cần → đăng nhập sẵn một tab Admin và một tab sinh viên. Nếu web
không lên thì **chạy bản trên máy** (`https://localhost:7107`) — bản trên máy luôn là phương án dự phòng.

---

## 7. Việc còn lại

| Việc | Khi nào | Ghi chú |
|---|---|---|
| Hoàn thành danh sách kiểm tra mục 6 | Ngay | Lỗi thì chụp trang + tab Logs của Render |
| **Gửi email thật** | Sau này (August chốt) | Ưu tiên **Brevo API** (chạy được trên Render Free); hoặc Render Starter + Gmail App Password. Xem BAN-GIAO **6q.5** |
| **Đổi sang cluster Qdrant mới** | Ngay | Render → Environment: `Qdrant__Host` = `f4f874a2-08d7-4f0b-bad4-40763595727d.australia-southeast1-0.gcp.cloud.qdrant.io` (không `https://`, không cổng), `Qdrant__ApiKey` = khoá mới → Save. Máy: sửa mục `Qdrant` trong `appsettings.json` (Port 6334, Https true) |
| **Xử lý lại từng tài liệu** | Sau khi `/health` báo Qdrant `Healthy` | Cả web lẫn máy. Từng cái một — khoá Cohere Trial chỉ 10 lượt/phút |
| **Áp migration đợt 46 trên máy** | Ngay | `dotnet ef database update --project Zenith.Infrastructure --startup-project Zenith.Web` (hoặc chạy web — ứng dụng tự áp migration lúc khởi động). Ba cột mới đều NULL được, dữ liệu cũ không cần chuyển |
| **Bấm đúp `DAY-LEN-GITHUB.cmd` → push đợt 43–46** | Ngay | Đợt 41 + 42 đã lên GitHub (`61d13da`). Build + 1.896 + 23 test đã xanh 24/11 (lần đầu chạy, NuGet tải thêm 2 gói cho `Zenith.Web.Tests`); tệp `.cmd` chạy lại build + test trên máy, dừng nếu đỏ, rồi commit + push. Tệp: `BAN-GIAO.md` mục 6za.7 + 6zb. Sau khi Render deploy: đo lại bảng 6z.1 (số trước đợt 41: Tổng quan 3,66 s · Đọc + hỏi 2,04 s · Điểm yếu 2,57 s · Hỏi tài liệu 2,23 s · Hồ sơ 3,06 s), và thử chuông thông báo + biểu đồ Điểm yếu |
| Xoá 3 tệp `Zenith.Web/wwwroot/fonts/jetbrains-mono-*.woff2` | Trước khi push | Đợt 43 bỏ JetBrains Mono, không còn ai tham chiếu |
| Xem `/health` bằng tài khoản Admin | Sau khi đổi Qdrant | 06/11 trước khi đổi: `database` Healthy, `qdrant` Unhealthy (cluster cũ đã bị xoá) |
| **Đổi toàn bộ khoá API** | Trước khi nộp bài | OpenRouter, Cohere, Cloudinary, Qdrant — cập nhật cả `appsettings.json` lẫn Render |
| Cập nhật `HUONG-DAN-DEPLOY-RENDER.md` theo Somee | Khi rảnh | Hiện tại vẫn viết theo Azure SQL |
| Đặt CSDL cùng vùng với web (tuỳ chọn) | Sau buổi bảo vệ, nếu cần nhanh hơn nữa | Mỗi câu SQL đi-về Render ↔ Somee đo được ≈ 0,18–0,25 s (BAN-GIAO 6z.1) — xem 6y.7 |

---

## 8. Khi có sự cố trên web

| Thấy | Thường do | Sửa |
|---|---|---|
| Trang 502 hoặc quay khoảng 1 phút | Render đang thức dậy | Chờ; mở `/healthz` để đánh thức |
| Logs: `Login failed for user` | Sai mật khẩu trong chuỗi Somee | Environment → sửa `ConnectionStrings__DefaultConnection` → Save |
| Logs: `server was not found` / `network-related` | Somee bảo trì hoặc CSDL bị xoá vì không hoạt động | Đăng nhập somee.com kiểm tra CSDL |
| Logs: `Không áp dụng được migration — dừng khởi động` | CSDL không kết nối được, hoặc đầy 30 MB | Như trên; xoá bớt dữ liệu |
| Hỏi đáp không có nguồn | Qdrant tạm dừng, hoặc cluster đã bị xoá | cloud.qdrant.io → Resume. Không còn cluster nào thì tạo mới, khai lại Host + ApiKey, xử lý lại tài liệu |
| *Exited with status 137* | Hết 512 MB RAM | PDF nhỏ hơn, hoặc gói Starter |
| CI đỏ | Xem log job đỏ | Gửi log cho Claude |

---

## 9. Bản đồ tài liệu

| Tệp | Dùng khi |
|---|---|
| `BAN-GIAO-CUOI-CUNG.md` (tệp này) | Muốn biết hiện trạng và việc cần làm |
| `BAN-GIAO.md` | Cần lý do kỹ thuật của từng quyết định; mục 9b là danh sách kiểm tra tay (tới mục 157) |
| `HUONG-DAN-DEPLOY-RENDER.md` | Dựng lại từ đầu trên một tài khoản Render khác |
| `render.yaml` · `Dockerfile` · `.dockerignore` | Cấu hình triển khai |
| `tools/kiem-tra/check_all.sh` · `smoke_test.py` | Bộ kiểm tra tĩnh · bộ mở thử trang của CI |
| `KIEM-TRA-THAT.cmd` · `TAO-MIGRATION-THAT.cmd` · `DONG-GOI-NOP.ps1` | Build+test · tạo migration · đóng gói bản nộp (tháng 12) |
