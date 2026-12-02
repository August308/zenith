# Bộ kiểm tra nhanh

Chạy **trước mỗi lần bàn giao**:

```bash
bash tools/kiem-tra/check_all.sh
```

## Vì sao có thư mục này

Dự án thường được phát triển cùng trợ lý AI trong môi trường **không chạy được `dotnet build`**
(proxy chặn NuGet). Những script này bắt đúng các lớp lỗi mà mắt người bỏ sót khi đọc mã mà
không biên dịch — và cả ba lần lỗi biên dịch lọt tới tay người dùng đều thuộc đúng các lớp này:

| Script | Bắt lỗi gì | Lỗi thật đã từng bắt được |
|---|---|---|
| `resolve_check.py` | Dùng kiểu mà thiếu `using` | nhiều lần |
| `ctor_check_m.py` | Gọi hàm dựng sai số đối số | nhiều lần |
| `uow_check_m.py` | Gọi thành viên `IUnitOfWork` không tồn tại | `Uow.Enrolments` (sai chính tả) |
| `razor_js_check.py` | Lỗi cú pháp JS nhúng trong `.cshtml` | `@foreach` sai ngữ cảnh Razor |
| `xunit_check.py` | Tệp test có `[Fact]` mà thiếu `using Xunit;` | 76 lỗi biên dịch trong 2 tệp |
| `precedence_check.py` | `x % 3 switch {...}` bị hiểu thành `x % (3 switch {...})` | `DemoSeeder.ActionFor` |
| `csp_check.py` | Thuộc tính `on*` nội tuyến — từ đợt 17 bị CSP chặn, nút IM LẶNG không phản ứng | 3 thuộc tính kéo–thả còn sót ở khung tải tài liệu |
| `decl_order_check.py` | Dùng biến cục bộ TRƯỚC điểm khai báo (CS0841) | khối tính toán bị dời xuống dưới chỗ dùng (đợt 20) |
| `razor_expr_check.py` | Biểu thức Razor ngầm bắt đầu bằng `new`/`typeof`… (CS1526) | đợt 20 |
| `razor_ctx_check.py` | 🆕 (đợt 23) Khối `@{ }` lồng trong khối mã Razor (RZ1010). Có `--tu-thu` | — (viết để phòng; bản đầu của chính nó báo oan `@if`, đã thu hẹp) |
| `de_sim.py` | 🆕 (đợt 24) Mô phỏng hệ thống ra đề (trộn mã đề, rút theo ma trận, chấm, phân tích câu hỏi, luật ca thi) + 28 mối nối view ↔ controller. `--vecto` in vectơ thử cho `ExamSystemTests.cs` | "i++" và "++i" trùng khoá ở bản đầu của `DistinctKey`; 4 mối nối lệch sau khi đổi tên trường biểu mẫu |
| `fsrs6_sim.py` | 🆕 (đợt 27) Bộ lập lịch FSRS-6 chép 1:1 bằng Python: mọi tính chất trong `FsrsSchedulerTests.cs`, nâng bộ 19 tham số cũ; đã `pip install fsrs==6.3.2` thì đối chiếu từng công thức với thư viện gốc | Chính nó phát hiện bản đồ sao sẽ hết mờ dưới đường quên FSRS-6 (R 200 ngày = 0,59) — sửa trước khi test đỏ |
| `audio_sim.py` | 🆕 (đợt 27) Đọc kết quả AI của Tổng quan âm thanh (vá JSON bị cắt cụt, làm sạch lời để đọc thành tiếng, lấy mẫu rải đều) và của Contextual Retrieval (lập lô, bỏ số đoạn bịa) — cùng vectơ với hai tệp test C# | — |
| `dynamic_pattern_check.py` | 🆕 (đợt 23) Biến mẫu `is int x` nối `&&`/`||` với phép so sánh trên `ViewBag` (CS0165). Có `--tu-thu` | `Profile/Index.cshtml` đợt 23 |

### 🆕 (2026-11-30, đợt 47) `quet-khoa-lich-su.ps1` — quét khoá API trong TOÀN BỘ lịch sử git

Không nằm trong `check_all.sh` (chạy trên Windows, cần thư mục `.git` thật). `DAY-LEN-GITHUB.cmd` tự gọi nó sau `git add`,
trước `commit`; cũng chạy tay được: `powershell -ExecutionPolicy Bypass -File tools\kiem-tra\quet-khoa-lich-su.ps1`.

Vì sao cần: kho sắp chuyển sang **công khai** để giảng viên chấm. `.gitignore` chỉ chặn từ lúc được thêm vào — một khoá từng nằm
trong commit cũ vẫn đọc được bằng `git log -p` dù bản mới nhất đã sạch. Bộ quét dò mọi commit (`git rev-list --all`) và phần vừa
`git add` theo mẫu khoá của OpenRouter, OpenAI, Google, Cloudinary, GitHub, khoá riêng PEM, JWT, và trường JSON
`ApiKey/Secret/Password/Token` có giá trị ≥ 20 ký tự liền. Chỉ in **loại khoá + commit + tệp**, không bao giờ in giá trị.
Thoát 0 = sạch, 1 = có nghi vấn. Đã tự kiểm: kho sạch → 0; khoá cài vào một commit rồi xoá ở commit sau + khoá chỉ mới
`git add` → bắt cả hai, thoát 1.

## ⚠️ BỘ KIỂM NÀY **KHÔNG** BẮT ĐƯỢC GÌ

Quan trọng không kém phần bắt được. Đọc trước khi tin một kết quả sạch:

| Không bắt được | Vì sao | Hệ quả |
|---|---|---|
| **Dùng một kiểu HOÀN TOÀN không tồn tại** (`KhongCoKieuNay.Check(x)`) | `resolve_check` cố tình bỏ qua mọi tên không có trong dự án — nếu không thì mọi kiểu .NET (`CancellationToken`, `SHA256`, `DayOfWeek`…) đều bị báo | Gõ sai tên lớp, hoặc gọi một lớp chưa kịp tạo, vẫn báo SẠCH |
| Sai kiểu dữ liệu, sai kiểu trả về, thiếu `await` | Không phải trình biên dịch, không suy luận kiểu | |
| Sai logic nghiệp vụ | Đó là việc của test và của mô phỏng Python | |
| Lỗi chỉ hiện trên trình duyệt thật | Không mở được trình duyệt | Xem bảng bấm thử tay ở BAN-GIAO.md mục 9b |

> Đã thử làm công cụ bắt "kiểu không tồn tại" ở đợt 17 và **bỏ**: đo thực tế cho 53 ứng viên mà
> gần như tất cả là cảnh báo giả (kiểu BCL, tên namespace, thuộc tính của chính lớp đang viết).
> Một công cụ ồn tới mức đó sẽ buộc người ta nhồi `grep -v`, và cái danh sách đó sẽ che luôn
> lỗi thật. Thà nói thẳng giới hạn còn hơn dựng một lớp bảo vệ giả.
>
> ⇒ **Vẫn phải `dotnet build` trên máy thật.** Bộ kiểm này thu hẹp khoảng cách, không thay thế
> trình biên dịch.

## Nguyên tắc dùng

1. **Thử công cụ trên một ca hỏng cố ý trước khi tin nó.** Đã có lần công cụ im lặng vì
   chính nó hỏng, không phải vì mã sạch.
2. Danh sách `grep -v` trong `check_all.sh` là những **cảnh báo giả đã xác minh từng cái**.
   Chỉ thêm vào đó khi đã tự tay kiểm tra là giả — không thêm cho "sạch màn hình".
3. Thuật toán mới thì **mô phỏng lại bằng Python** (`prereq_sim.py`, `exam_sim.py`,
   `demo_check.py`, `scale_sim.py`, `ability_sim.py`, `upload_sim.py`, `eval_sim.py`,
   `dongho_sim.py`, `hoc_sim.py`, `fsrs6_sim.py`, `audio_sim.py`) để đối chiếu từng kỳ vọng
   trong test trước khi tin vào test.
4. **Công cụ canh gác cũng phải bị soi.** Đợt 17: `csp_check.py` liệt kê tên sự kiện theo danh
   sách, và danh sách đó thiếu `dragover`/`dragleave`/`drop` — công cụ báo "không có" trong khi
   ba thuộc tính đó còn nguyên trong mã. Một canh gác im lặng làm mọi đợt kiểm sau tin nhầm, tệ
   hơn hẳn không có canh gác. Nay nó bắt theo HÌNH DẠNG (`on` + chữ cái + dấu bằng, cả ba kiểu
   nháy) chứ không theo danh sách tên.

## Kết quả sạch hiện tại

```
phân giải tên: TONG 35    hàm dựng: TONG 7    unit of work: UOW TONG 0
js: không lỗi             xunit: không thiếu
switch: chỉ 1 dòng — nằm trong CHÚ THÍCH ở DemoSeeder.cs:50
CSP nội tuyến: không có
biến trước khai báo: 0    Razor thiếu ngoặc: 0    @{ lồng: 0    biến mẫu + dynamic: 0
mô phỏng: shooter 117 · scale 11 · ability 16 · upload 37 · exam 20 · prereq 20 · phien 29
          · eval 25 · dongho 32 · hoc 26 — toàn ✓
```

(Con số "phân giải tên" từng là 49 → 51 → nay 35; lý do từng lần đổi ghi ở BAN-GIAO.md mục 7.
BAN-GIAO là nơi giữ con số chuẩn — tệp này trước đợt 22 vẫn ghi 49 trong khi thực tế đã là 51.)

Khác con số này nghĩa là có lỗi thật.
