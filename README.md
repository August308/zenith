# ⚡ Zenith — AI Student Operating System

> Nền tảng học tập AI cá nhân hóa — Capstone Project HUTECH 2026  
> Sinh viên: Huỳnh Huy · MSSV: 2380600811 · GVHD: ThS. Trịnh Đông Thạch Trúc

---

## Tính năng chính

> 📚 **Danh mục đầy đủ kèm tệp nguồn: [TINH-NANG.md](TINH-NANG.md)** — bảng dưới chỉ là phần nổi.

| Module | Mô tả |
|--------|-------|
| 📄 **Hỏi đáp có dẫn nguồn** | Tải PDF/DOCX/PPTX → hỏi AI (một tài liệu, mọi tài liệu, hoặc cả khoá học), đọc và hỏi song song trên một màn, câu trả lời kèm chip nguồn bấm được, có kiểm chứng bám nguồn và bảng "vì sao AI trả lời vậy" |
| 🔎 **Tìm kiếm lai** | Vector (Qdrant) + BM25, trộn RRF, xếp hạng lại bằng cross-encoder |
| 🧠 **Quiz AI** | Sinh từ tài liệu · thích ứng theo năng lực · thi thử có đếm giờ · làm lại câu sai · "vì sao mình sai?" |
| ⚔️ **Thi đấu 1-1** | Hai người cùng làm một đề theo thời gian thực (SignalR) |
| 🃏 **Flashcard FSRS v5** | Ôn ngắt quãng, tham số được huấn luyện lại theo chính người học |
| 📊 **Phân tích điểm yếu** | Thống kê theo chủ đề · xu hướng · luyện tập có mục tiêu · xuất gói ôn thi |
| 📅 **Lịch học** | Tự đặt lịch, hệ thống đề nghị, và **lịch ôn ngược từ ngày thi** |
| 🎓 **Khoá học** | Ghi danh, đề thi cuối khoá, bảng giám sát chuyên cần, cảnh báo, hộp thư hỗ trợ |
| ⚡ **Động lực học** | XP/cấp độ · chuỗi ngày + bản đồ nhiệt · 15 huy hiệu · bảng xếp hạng · thử thách hằng ngày |
| 📝 **Ra đề thi** | Ngân hàng câu hỏi 4 mức nhận thức · ma trận đề · trộn tới 24 mã đề · bản in + Word · ca thi vào bằng mã, máy chủ giữ đồng hồ · phân tích câu hỏi sau thi (độ khó, độ phân biệt, KR-20) |
| 🎬 **Chế độ trình diễn** | Một nút gieo 30 ngày dữ liệu mẫu để demo, và một nút dọn sạch |

---

## Tech Stack

```
Backend:       ASP.NET Core 8 MVC · Clean Architecture 4 layers
Database:      SQL Server Express · EF Core 8
AI:            Gemini qua OpenRouter (sinh văn bản)
Embed/Rerank:  Cohere embed-v4.0 + rerank-v3.5 (có bộ chặn nhịp gọi)
Vector DB:     Qdrant (Docker) — collection "zenith_documents" 768 dims
Storage:       Cloudinary (PDF/DOCX/PPTX upload)
Background:    Hangfire (thay Task.Run từ EduRAG)
Auth:          JWT Bearer · HttpOnly cookie · BCrypt WF12
Realtime:      SignalR (xử lý tài liệu · hỗ trợ · thi đấu 1-1)
Logging:       Serilog → file + console
PDF:           PdfPig (C# native — không cần Python)
```

---

## Kế thừa từ EduRAG

| Category | Chi tiết |
|----------|----------|
| ♻️ Copy nguyên | `Result<T>`, SignalR group pattern, Serilog config, BCrypt WF12 |
| 🆙 Nâng cấp | Session auth → JWT · Task.Run → Hangfire · Python FastAPI → C# native · 2-topic → N-topic radar |
| 🗑️ Loại bỏ | Python backend (khoá học, vai trò Admin và hộp thư hỗ trợ được làm lại từ đầu ở đợt 10) |

---

## Quick Start

```bash
# 1. Qdrant
docker run -d --name qdrant -p 6333:6333 qdrant/qdrant

# 2. Config (xem SETUP.md)
# Điền Gemini API key, Cloudinary keys, SQL connection string vào appsettings.json

# 3. Migration
dotnet ef database update --project src/Zenith.Infrastructure --startup-project src/Zenith.Web

# 4. Run
cd src/Zenith.Web && dotnet run
```

→ Xem **SETUP.md** để hướng dẫn chi tiết

---

## Architecture

```
Request → Controller → Handler → Domain/Infrastructure → Response
                ↑                        ↑
          Application Layer         IUnitOfWork
          (DTOs, Interfaces)        (EF Core, Qdrant,
                                    Cloudinary, Gemini)
```

---

## WeaknessEngine — 8 Detection Patterns

| # | Pattern | Priority | Trigger |
|---|---------|----------|---------|
| 1 | IsSuspectedGuessing | 100 | TimeTaken < 45s + score thấp |
| 2 | FailStreak | 90 | Trượt 3 lần liên tiếp |
| 3 | VeryWeakTopic | 85 | Accuracy < 40% |
| 4 | DetectScoreTrend | 80/30 | avg(3 gần) vs avg(3 cũ) |
| 5 | IsPlateauing | 75 | Variance < 1.5, avg 50–80% |
| 6 | IsBursting | 70 | ≥ 4 bài trong 8h |
| 7 | WeakTopic | 60 | Accuracy < 70% |
| 8 | ForgottenKnowledge | 45 | Không ôn > 7 ngày |

---

## 🆕 Đợt 6 (2026-09-04) — năm hạng mục

| # | Hạng mục | Nơi xem |
|---|----------|---------|
| 1 | **Chọn câu thích ứng theo IRT** — ước lượng năng lực θ bằng MAP với tiên nghiệm N(0,1), chọn câu cực đại thông tin Fisher thay vì so bậc 1-3 | `AbilityEstimator.cs`, `AdaptiveQuizEngine.PickNextSmart` |
| 2 | **Lộ trình học theo mục lục tài liệu** — dựng cây chương/mục từ nhãn tiêu đề mà SemanticChunker đã gắn sẵn, kèm % thành thạo từng mục | `DocumentOutline.cs`, `/document/outline/{id}` |
| 3 | **Chỉ mục toàn văn SQL Server** — lọc trước bằng chỉ mục thay vì đọc vài trăm đoạn lên bộ nhớ; tự lùi về đường cũ nếu máy chủ không có Full-Text Search | `FullTextQuery.cs`, migration `20260904000000` |
| 4 | **CSP có nonce** — `script-src-elem` chỉ nhận `'self'` + nonce, chặn mọi thẻ `<script>` chèn vào | `SecurityHeadersMiddleware.cs`, `CspNonce.cs` |
| 5 | **Dọn style nội tuyến** — 331 → 35 thuộc tính `style=""`; 35 cái còn lại đều mang giá trị do dữ liệu quyết định | tầng nguyên tử + tầng thành phần trong `zenith.css` |

Cộng thêm: `CloudinaryStorageService` chuyển sang `UploadAsync`/`DestroyAsync` thật (bỏ `Task.Run` chặn luồng).

### Bốn lỗi TỰ GÂY RA trong đợt này, tìm ra và đã sửa

Ghi lại vì chúng có ích hơn danh sách tính năng:

1. **Tầng lớp tiện ích dùng `!important` làm chết nút "Câu tiếp".** Nút khoá bằng `.op-40 .pe-none`, mở khoá bằng `element.style` — mà `!important` thắng cả style nội tuyến, nên không bấm được nút nào trong bất kỳ bài quiz nào. Không lỗi, không cảnh báo. Đã đổi sang bộ chọn nhân đôi `.fs-13.fs-13` (thắng quy tắc thành phần, thua style nội tuyến).
2. **Công cụ dịch style chèn tên lớp vào giữa một biểu thức Razor** (`class="badge @(x ? btn-tiny"a" : "b")"`) vì regex `class="([^"]*)"` dừng ở dấu nháy lồng bên trong. Đã thay bằng máy trạng thái có đếm ngoặc.
3. **Cổng chặn phím Enter đọc `element.style.pointerEvents`** — sau khi khoá bằng lớp, thuộc tính đó rỗng nên Enter đi lọt khi chưa chọn đáp án; ở bài thích ứng thành vòng lặp câm.
4. **Cây mục lục đếm hai lần** chủ đề nào khớp cả mục cha lẫn mục con, cho ra "12/20" khi lịch sử chỉ có 10 câu.

Ba lỗi đầu chỉ tìm ra nhờ nạp view vào Chromium thật và so `getComputedStyle` giữa bản cũ và bản mới (`scratchpad/visual_diff.js`), không phải bằng đọc mã.

---

## 🆕 Đợt 7 (2026-09-07) — hai tính năng giao diện + bộ kiểm tra mới

### Tính năng

| # | Tính năng | Ở đâu | Vì sao đáng làm |
|---|-----------|-------|------------------|
| 1 | **Bản đồ nhiệt nhịp học + chuỗi ngày** | Bảng điều khiển | Cả nền tảng sư phạm của Zenith là ôn ngắt quãng, nhưng giao diện chỉ đo THÀNH TÍCH (XP, điểm) chứ chưa bao giờ đo THÓI QUEN. Người học dồn 6 tiếng mỗi chủ nhật và người học 25 phút mỗi ngày hiện ra giống hệt nhau. Dữ liệu đã nằm sẵn trong `UserActivityLog` từ đầu dự án. |
| 2 | **Đề cương ôn tập tự động** | `/document/outline/{id}` → “Xuất đề cương” | Ghép ba mảnh vốn không nói chuyện với nhau: ghi chú (đợt 5) + mục lục (đợt 6) + mức thành thạo (đợt 3–6). Ra đúng thứ sinh viên tự làm tay trước kỳ thi — nhưng thêm được thứ không ai tự làm nổi: **danh sách mục đang yếu mà chưa ghi chú gì**, dấu hiệu của phần đã đọc lướt mà tưởng đã hiểu. |

Kèm theo: `GetRecentAsync` thay cho `FindAsync` + `Take(5)` trong bộ nhớ ở Bảng điều khiển (trước đây kéo **toàn bộ** nhật ký của người dùng về chỉ để lấy năm dòng), chỉ mục ghép `(UserId, Timestamp)` trên `UserActivityLogs` (migration `20260907000000`), và trang Chính sách quyền riêng tư viết lại bằng tiếng Việt với nội dung thật.

### Bốn công cụ kiểm tra mới

Trả lời trực tiếp câu hỏi “các chức năng đã làm có chạy không”, ở những chỗ trình biên dịch không nhìn thấy vì tất cả chỉ là chuỗi:

| Công cụ | Bắt được gì |
|---------|-------------|
| `route_check.py` | Liên kết/form trỏ tới action không tồn tại, hoặc `<a>` GET trỏ tới action `[HttpPost]`-only (404 im lặng), hoặc form POST thiếu antiforgery token (400 mọi lần bấm) |
| `view_contract_check.py` | `return View("Tên")` không có file (500), `RedirectToAction` trỏ tới action không có (404 **sau khi** đã ghi DB), view chết |
| `dom_ref_check.py` | `getElementById('gõ-sai')` — nút không phản ứng, không lỗi, không log |
| `inline_js_check.js` | Lỗi cú pháp trong 15 khối `<script>` nội tuyến — trước nay chỉ `zenith.js` được kiểm |

Mỗi công cụ đều được **tự kiểm bằng ca hỏng cố ý** trước khi tin kết quả. Việc đó lập tức có ích: `view_contract_check.py` bản đầu chỉ nhận ra dạng `return View(...)`, bỏ sót thân biểu thức `=> View(...)` — nên nó báo `Home/Privacy.cshtml` là view chết, tôi xoá đi, rồi chính nó (sau khi sửa) chỉ ra rằng `HomeController.Privacy()` vẫn đang gọi tới file vừa bị xoá.

### Lỗi tự gây ra trong đợt này, tìm ra và đã sửa

1. **Đề cương buộc tội sai người dùng chăm chỉ nhất.** Ghi chú được gắn vào mục *sâu nhất*, nhưng phép kiểm “yếu mà chưa ghi chú” lại xét khoảng riêng của mục — vốn chỉ gồm mấy đoạn mở đầu với một chương có mục con. Kết quả: chương nào được ghi chú kỹ nhất cũng bị báo “bạn chưa đánh dấu gì khi đọc”, đúng trên loại tài liệu tính năng này nhắm tới. Nay xét cả cây con.
2. **Kỷ lục chuỗi ngày tự teo đi.** Lớp thuần cố ý tính kỷ lục trên toàn bộ dữ liệu, nhưng nơi gọi lại chỉ nạp 19 tuần gần nhất — nên chuỗi 40 ngày học kỳ trước sẽ lặng lẽ biến mất. Nay nạp toàn thời gian (một dòng mỗi *ngày có học*, không phải mỗi lượt).
3. **Mở ứng dụng ra là đủ giữ chuỗi.** `UserActivityLog` ghi cả `Login`/`Register`/`UpdateProfile`. Nay lọc bằng danh sách trắng các hành vi học thật.
4. **`switch` nuốt nhánh kỷ lục.** Người quay lại sau khi từng có chuỗi 15 ngày được chào bằng “Ngày đầu tiên”, kỷ lục biến mất khỏi màn hình đúng lúc nó có sức thúc đẩy nhất.
5. **Ghi chú làm vỡ bố cục đề cương.** Một dòng bôi đen bắt đầu bằng `#` hay `1.` được Markdown hiểu thành tiêu đề/danh sách, chen thẳng vào hệ thống tiêu đề của chính đề cương.

Số kiểm thử: **489 `[Fact]` + 68 `[Theory]` (310 `[InlineData]`)**.
