# Đưa Zenith lên mạng: Render + Azure SQL

> 🆕 Đợt 33 (29/10/2026). Làm lần lượt từ trên xuống; mỗi bước có dòng **Xong khi** để biết đã làm đúng chưa.
> Tốn khoảng 45–60 phút cho lần đầu. Không có bước nào cần mở hay chép `appsettings.json` lên mạng.

## 0. Bức tranh chung

```
Trình duyệt ──https──► Render (web Zenith, chạy bằng Docker, vùng Singapore)
                          │
                          ├── Azure SQL Database (miễn phí, Southeast Asia)  ← CSDL + Hangfire + khoá Data Protection
                          ├── Qdrant Cloud   (như trên máy bạn)              ← vector tài liệu
                          ├── Cloudinary     (như trên máy bạn)              ← tệp PDF/DOCX gốc
                          └── OpenRouter + Cohere (như trên máy bạn)         ← AI
```

Render không có SQL Server nên CSDL nằm ở Azure; mọi dịch vụ còn lại dùng **đúng khoá đang có trong `appsettings.json`
trên máy bạn**.

**Giới hạn của gói miễn phí (nên biết trước buổi bảo vệ):**

| Gói miễn phí | Hệ quả | Cách xử lý |
|---|---|---|
| Render ngủ sau 15 phút không ai vào | Lần mở đầu tiên chờ khoảng 1 phút | Mở trang trước giờ demo 5 phút |
| Render chặn cổng SMTP | Không gửi được email quên mật khẩu hay thư chào mừng | Để trống `Email__Username/Password`; muốn có email thì chuyển gói Starter (7 USD/tháng) |
| Render: 512 MB RAM, 0,1 CPU | Xử lý PDF lớn chậm hơn máy bạn nhiều | Demo bằng tài liệu đã xử lý sẵn |
| Azure SQL: 100.000 giây vCore/tháng (khoảng 55 giờ chạy), tự ngủ sau 15 phút | Hết hạn mức thì CSDL dừng tới đầu tháng sau | **Không** dùng dịch vụ "ping giữ thức" nào; đặt cảnh báo (bước 1.5) |
| Qdrant Cloud miễn phí tự tạm dừng khi lâu không dùng | Hỏi đáp chỉ còn tìm theo từ khoá | Vào cloud.qdrant.io bấm Resume trước buổi demo |

---

## 1. Tạo Azure SQL Database miễn phí

1. Đăng nhập <https://portal.azure.com> (tài khoản sinh viên "Azure for Students" dùng được; gói "Azure for Students
   **Starter**" thì không).
2. Tìm **SQL databases** → **Create**. Ở đầu trang, bấm **Apply offer** ("Want to try Azure SQL Database for free?").
3. Điền:
   - **Database name**: `zenith`
   - **Server** → *Create new*: tên máy chủ tuỳ ý (ví dụ `zenith-august`), **Location: (Asia Pacific) Southeast
     Asia**, **Authentication method: Use SQL authentication**, đặt *Server admin login* và mật khẩu mạnh. **Ghi lại cả
     hai.**
   - **Behavior when free limit reached**: chọn **Auto-pause the database until next month**. Chọn cách này thì hết hạn
     mức là CSDL dừng chứ không trừ tiền.
4. Thẻ **Networking**: *Connectivity method* = **Public endpoint**. Tạm thời **bật "Add current client IP address"**
   (để bạn xem dữ liệu bằng SSMS nếu cần). Dải IP của Render sẽ được thêm ở bước 4.
5. **Review + create** → **Create**. Chờ khoảng 3–5 phút.
6. (Nên làm) Mở CSDL → **Monitoring → Alerts → Create alert rule** → tín hiệu *Free amount remaining* nhỏ hơn 10000
   → gửi email cho bạn.
7. Mở CSDL → **Settings → Connection strings** → thẻ **ADO.NET (SQL authentication)** → chép chuỗi, thay
   `{your_password}` bằng mật khẩu ở bước 3. Chuỗi có dạng:

   ```
   Server=tcp:zenith-august.database.windows.net,1433;Initial Catalog=zenith;Persist Security Info=False;User ID=<login>;Password=<mật-khẩu>;MultipleActiveResultSets=False;Encrypt=True;TrustServerCertificate=False;Connection Timeout=60;
   ```

   Sửa `Connection Timeout=30` thành **60**: CSDL đang ngủ cần khoảng một phút để thức dậy.

**Xong khi** bạn có một chuỗi kết nối như trên. **Không cần** chạy migration bằng tay: Zenith tự chạy lúc khởi động
(`Database__AutoMigrate=true`).

> Muốn mang luôn dữ liệu trên máy lên (tài khoản, tài liệu, quiz…) thì trong SSMS bấm chuột phải CSDL `ZenithDB` →
> *Tasks → Deploy Database to Microsoft Azure SQL Database*. Tệp trên Cloudinary và vector trên Qdrant gắn theo mã GUID
> nên sẽ khớp lại. Không làm cũng được: web sẽ bắt đầu từ CSDL trống.

---

## 2. Đưa mã lên GitHub (kho **riêng tư**)

0. **Tệp CI.** 🔧 (đợt 35) Đã nằm sẵn trong kho ở `.github\workflows\ci.yml` (August chép tay ở đợt 33; bản sao
   `tools\ci\` đã bỏ). Clone từ GitHub là có. Chỉ khi dựng từ một bản zip KHÔNG có thư mục `.github` thì mới phải tạo lại
   tệp đó bằng tay — công cụ ghi tệp từ xa của Claude **không được phép** ghi vào `.github/`, vì quy trình CI có thể đọc bí
   mật của kho. Thiếu tệp này thì GitHub không chạy kiểm tra nào, mà `render.yaml` đặt `autoDeployTrigger: checksPass`,
   nên Render sẽ **không bao giờ tự deploy**. Nếu không muốn dùng CI, đổi dòng đó thành `autoDeployTrigger: commit`.
1. Kho Git đã có (GitHub `August308/zenith`). Dựng trên máy khác thì `git clone` rồi chép `appsettings.Example.json` thành
   `appsettings.json` và điền khoá — **không bao giờ** commit tệp đó (đã có trong `.gitignore`).
2. Tạo kho **Private** trên GitHub (ví dụ `August308/zenith`), **không** thêm README hay .gitignore.
3. Trong thư mục `ZenithFinal`:
   ```
   git remote add origin https://github.com/August308/zenith.git
   git add -A
   git commit -m "Đợt 33: sẵn sàng deploy Render"
   git push -u origin main
   ```
4. Mở tab **Actions** của kho. Workflow **build-va-test** có hai job:
   - **build**: biên dịch và chạy toàn bộ test.
   - **docker**: dựng image Docker y như Render sẽ dựng, chạy nó cạnh một SQL Server trống, rồi mở thử khoảng 30 trang.

**Xong khi** cả hai job đều **xanh**. Job nào đỏ thì bấm vào xem dòng lỗi rồi gửi cho Claude; Render sẽ **không**
deploy bản đỏ.

> Kiểm tra nhanh: trên trang GitHub của kho, mục *Go to file* gõ `appsettings`. Chỉ được thấy
> `appsettings.Example.json`.

---

## 3. Tạo dịch vụ trên Render bằng Blueprint

1. Đăng nhập <https://dashboard.render.com> bằng GitHub, cho Render quyền đọc kho `zenith`.
2. **New → Blueprint** → chọn kho → Render đọc `render.yaml` và hiện danh sách biến cần điền.
3. Điền các biến **bí mật**. Giá trị lấy từ `appsettings.json` trên máy bạn; tự mở tệp đó bằng Notepad và chép từng
   giá trị.

   | Biến trên Render | Lấy từ `appsettings.json` | Ghi chú |
   |---|---|---|
   | `ConnectionStrings__DefaultConnection` | — | Chuỗi Azure ở bước 1.7, **không phải** chuỗi SQLEXPRESS trên máy |
   | `Admin__Email` | `appsettings.Admin.json` → `Admin.Email` | |
   | `Admin__Password` | — | Đặt mật khẩu **mới, mạnh**: web công khai, ai cũng thử đăng nhập được |
   | `Gemini__ApiKey` | `Gemini.ApiKey` | Khoá OpenRouter `sk-or-v1-…` |
   | `Cohere__ApiKey` | `Cohere.ApiKey` | |
   | `Cloudinary__CloudName`, `__ApiKey`, `__ApiSecret` | `Cloudinary.*` | |
   | `Qdrant__Host`, `Qdrant__ApiKey` | `Qdrant.Host`, `Qdrant.ApiKey` | Host **không** kèm `https://` hay cổng |
   | `Email__Username`, `Email__Password` | — | **Để trống** khi dùng gói Free (Render chặn SMTP) |

   `Jwt__Secret` để Render **tự sinh**. Đừng dán khoá ở máy vào: tách khoá thì token đăng nhập trên máy không dùng được
   trên web và ngược lại.
4. Đối chiếu các biến **không bí mật** đã điền sẵn (`Gemini__TextModel`, `Cohere__EmbedModel`, …) với `appsettings.json`
   của bạn. Khác thì sửa ngay trong trang này, hoặc sửa `render.yaml` rồi đẩy lại.
5. **Apply**. Render bắt đầu dựng image (khoảng 5–8 phút lần đầu).

**Lần deploy đầu sẽ thất bại ở bước kết nối CSDL.** Đó là đúng như dự kiến: tường lửa Azure chưa cho Render vào. Trong
tab **Logs** sẽ thấy `Không áp dụng được migration — dừng khởi động` kèm lỗi `Cannot open server … Client with IP address
… is not allowed`. Làm tiếp bước 4.

---

## 4. Mở tường lửa Azure cho Render

1. Trên Render, mở dịch vụ **zenith** → nút **Connect** (góc phải trên) → thẻ **Outbound**. Chép các dải IP, dạng
   `a.b.c.0/24`.
2. Trên Azure, mở **SQL server** (máy chủ, không phải CSDL) → **Security → Networking** → **Firewall rules → Add a
   firewall rule**. Với mỗi dải `a.b.c.0/24`: *Start IP* `a.b.c.0`, *End IP* `a.b.c.255`. Bấm **Save**.
3. Quay lại Render → **Manual Deploy → Deploy latest commit**.

**Xong khi** tab Logs có các dòng sau và dịch vụ chuyển sang **Live**:
```
Đang áp dụng N migration: …
Cấu trúc CSDL đã mới nhất
✅ Hangfire recurring jobs registered
Now listening on: http://[::]:8080
```

---

## 5. Kiểm tra trên web thật

Mở `https://zenith-xxxx.onrender.com` (địa chỉ ở đầu trang dịch vụ).

| # | Làm | Đúng khi |
|---|---|---|
| 1 | Mở trang chủ, rồi `/auth/register` | Hiện trang chủ và biểu mẫu đăng ký |
| 2 | Đăng nhập bằng `Admin__Email` / `Admin__Password` | Vào Tổng quan, thanh trên có mục Quản trị |
| 3 | Tải lên một PDF nhỏ (2–5 trang) | Thanh tiến độ chạy, cuối cùng hiện "Sẵn sàng" (máy 0,1 CPU nên chậm hơn máy bạn) |
| 4 | Hỏi đáp trên tài liệu đó | Có câu trả lời kèm nguồn [1][2] |
| 5 | Mở `/healthz` | Chữ `Healthy` |
| 6 | Đăng nhập Admin rồi mở `/health` | JSON có `database` và `qdrant` đều `Healthy` |
| 7 | F12 → Network → tải lại → bấm `zenith-ui.css` | `content-encoding: br` hoặc `gzip` |
| 8 | Để trang mở 20 phút cho Render ngủ, rồi bấm nộp một biểu mẫu | Chờ khoảng 1 phút rồi nộp được, **không** lỗi 400 (khoá Data Protection nằm trong CSDL) |

Tạo xong tài khoản cho hội đồng hoặc bạn bè thì **đóng đăng ký**: Render → *Environment* → `Auth__AllowRegistration` =
`false` → *Save* (Render tự khởi động lại, không cần build lại).

---

## 6. Cập nhật về sau

Sửa mã trên máy, `git push`. GitHub chạy CI; **xanh** thì Render tự deploy (`autoDeployTrigger: checksPass`), đỏ thì
Render giữ nguyên bản đang chạy. Migration mới tự áp dụng lúc khởi động.

## 7. Khi có sự cố

| Thấy | Nguyên nhân thường gặp | Sửa |
|---|---|---|
| Logs: `Client with IP address … is not allowed` | Thiếu dải IP Render trong tường lửa Azure | Bước 4 |
| Logs: `Database … is not currently available` lặp mãi | Azure đã hết hạn mức tháng (tự dừng) | Azure → CSDL → *Overview* xem *Free amount remaining*; chờ đầu tháng hoặc đổi sang trả phí |
| Logs: `Jwt:Secret …` rồi tắt | Biến `Jwt__Secret` bị xoá | Environment → thêm lại, *Generate* |
| Trang trắng 502 khoảng 1 phút | Render đang thức dậy | Chờ; mở `/healthz` để đánh thức |
| Hỏi đáp chỉ trả lời chung chung, không có nguồn | Qdrant Cloud đang tạm dừng | cloud.qdrant.io → *Resume* cluster |
| Quên mật khẩu không gửi email | Gói Free chặn SMTP | Bình thường với gói Free; Admin đặt lại mật khẩu hộ |
| Render báo *Exited with status 137* | Hết 512 MB RAM (thường lúc xử lý PDF rất lớn) | Dùng PDF nhỏ hơn, hoặc gói Starter |

## 8. Tệp liên quan

`Dockerfile` · `.dockerignore` · `render.yaml` · `.github/workflows/ci.yml` (job `docker`) ·
`tools/kiem-tra/smoke_test.py` · `Zenith.Web/Program.cs` (các mục đánh dấu 🆕 đợt 33) · `BAN-GIAO.md` mục 6q.

---

## 9. 🆕 Chuẩn bị buổi chấm online (đợt 47, 30/11/2026)

Yêu cầu của giảng viên: kho GitHub đủ mã + README + script CSDL; web chạy online, có dữ liệu mẫu và **tài khoản thử nghiệm cho
từng vai trò**. Làm theo thứ tự:

1. **Đẩy mã**: bấm đúp `DAY-LEN-GITHUB.cmd`. Ngoài build + test, nó quét khoá API trong **mọi commit cũ** (kho sắp công khai).
   Báo `SACH` mới push; báo nghi vấn thì dừng — gửi `log-quet-khoa.txt` cho Claude (tệp chỉ có tên tệp, không có giá trị khoá).
2. **Thêm biến trên Render** (*Environment → Add Environment Variable*), mật khẩu tự đặt, tối thiểu 8 ký tự:

   | Biến | Giá trị |
   |---|---|
   | `DemoAccounts__Student__Email` | `sinhvien.demo@example.com` (đúng như README) |
   | `DemoAccounts__Student__Password` | đúng mật khẩu Sinh viên ghi trong README |
   | `DemoAccounts__Admin__Email` | `admin.demo@example.com` |
   | `DemoAccounts__Admin__Password` | mật khẩu riêng — chỉ ghi trong báo cáo nộp thầy, **không** đưa vào README |

   *Save* → Render tự khởi động lại. **Xong khi** tab Logs có `DemoAccountSeeder: đã tạo tài khoản thử nghiệm Student …`,
   `… Admin …` và `đã gieo dữ liệu mẫu (20 lượt làm bài, …)`.
3. **Đăng nhập thử cả hai tài khoản** trên web thật: Sinh viên thấy Tổng quan có chuỗi ngày học, Phân tích có biểu đồ, Khoá học có
   "Nhập môn Cơ sở dữ liệu (khoá học mẫu)"; Admin thấy khoá học đó trong Quản trị › Khoá học.
4. **Chuyển kho sang công khai** (chỉ sau khi bước 1 báo `SACH`): GitHub → kho `zenith` → *Settings* → cuối trang *Danger Zone* →
   *Change repository visibility* → *Public*.
5. **Sáng ngày chấm**: mở trang trước 5 phút để Render thức dậy; vào cloud.qdrant.io kiểm cụm đang chạy (không *Paused*).
   🆕 (02/12) Tài liệu tải lên lúc cụm Qdrant đang tắt sẽ "Sẵn sàng" nhưng chỉ tìm bằng từ khoá — trang tài liệu có dải vàng báo
   điều đó. Bật lại cụm xong thì bấm nút **Xử lý lại** trong dải vàng (hoặc "Xử lý lại tất cả" ở trang Tài liệu).

Hành vi của tài khoản thử nghiệm (để trả lời nếu thầy hỏi): mỗi lần khởi động, tài khoản được mở khoá và **đặt lại đúng mật khẩu
đã công bố** nếu người trước đổi; dữ liệu học mẫu được gieo lại khi đã cũ hơn 1 ngày (để chuỗi ngày học tính tới hôm nay); khoá học
mẫu chỉ tạo khi chưa có. Tài liệu mẫu không có tệp gốc nên nút "Xử lý lại" không áp dụng cho chúng. Mã: `DemoAccountSeeder.cs`.

🆕 (02/12) Tên hiển thị của hai tài khoản là **Nguyễn Minh An** (Sinh viên) và **Trần Thu Hà** (Admin) — tên cũ "… (thử nghiệm)"
được tự đổi ở lần khởi động đầu tiên sau khi deploy. Tài khoản Sinh viên trên Render đang mang bộ dữ liệu cũ (một quiz) nên cũng ở
lần khởi động đó sẽ được **gieo lại ngay** bộ mới 20 buổi luyện tập — tab Logs có dòng `đã gieo dữ liệu mẫu (20 lượt làm bài, …)`.
Người chấm có mở "Đọc + hỏi" hay "Tạo quiz" trên tài liệu mẫu cũng không chặn việc làm mới hằng ngày nữa.
