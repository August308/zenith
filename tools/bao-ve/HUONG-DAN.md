# Chuẩn bị số đo và môi trường cho buổi bảo vệ

> 🆕 (2026-10-21, đợt 25). Mục tiêu: có **con số thật** cho ba câu thầy hay hỏi —
> "RAG tìm đúng không?", "chạy nhanh không?", "test được bao nhiêu?" — và một môi trường
> demo không phụ thuộc mạng.

## 1. Chạy demo với Qdrant trên máy

Cần Docker Desktop đang chạy. Đứng ở thư mục `ZenithFinal`:

```powershell
powershell -ExecutionPolicy Bypass -File tools\bao-ve\chay-demo.ps1
```

Lần đầu: đăng nhập → **Tài liệu** → **Xử lý lại tất cả** (kho vector cục bộ đang rỗng).
Làm cho cả tài khoản Admin (tài liệu của khoá học thuộc về Admin).

Muốn quay lại Qdrant Cloud: chạy `dotnet run --project Zenith.Web` như cũ — script không sửa tệp cấu hình nào.

## 2. Độ chính xác truy hồi RAG (Recall@k, MRR)

1. Đăng nhập Admin → `/admin/eval`.
2. Chọn một tài liệu đã xử lý xong → **Sinh câu hỏi tự động** (khoảng 30 câu). Rà lại: xoá câu hỏi vô nghĩa.
3. **Chạy đánh giá**. Trang so sánh ba cấu hình: chỉ vector · lai (vector + BM25) · lai + rerank.
4. Tải **CSV** của lượt chạy để đưa vào báo cáo.

Lưu ý: khoá Cohere bản dùng thử chỉ 10 lượt rerank/phút — lượt chạy tự chờ, mất vài phút là bình thường.
Ghi rõ trong báo cáo: số câu hỏi, tài liệu nào, ngày chạy.

## 3. Độ trễ p50 / p95

1. Bấm **Đo lại từ đầu** ở `/admin/eval` (mục hiệu năng) để bắt đầu sạch.
2. Dùng thật khoảng 20–30 lượt: hỏi đáp, tạo quiz, tải tài liệu.
3. Quay lại `/admin/eval` → bảng hiệu năng hiện p50/p95 theo từng thao tác, so với mốc trong SRS.
   Tải `perf.csv`.

Số đo nằm trong bộ nhớ — khởi động lại web là mất, nên tải CSV trước khi tắt.

## 4. Độ phủ test

```powershell
powershell -ExecutionPolicy Bypass -File tools\bao-ve\do-phu-test.ps1
```

Kết quả ở `TestResults\do-phu\Summary.txt` và `index.html`. Đây là độ phủ **tầng Application + Domain**
(nơi chứa thuật toán), không phải toàn hệ thống — nói đúng như vậy khi trình bày.

## 5. Kiểm tra trước giờ bảo vệ (5 phút)

- [ ] Docker Desktop chạy, `chay-demo.ps1` báo "Qdrant đã sẵn sàng".
- [ ] Mở `/health` khi đăng nhập Admin: database và qdrant đều `Healthy`.
- [ ] Hỏi một câu trong tài liệu mẫu → có trích nguồn.
- [ ] Tạo 1 quiz 5 câu → làm → xem trang Điểm yếu.
- [ ] Còn lượt AI trong ngày (hạn mức mỗi người 200 lượt/ngày).
