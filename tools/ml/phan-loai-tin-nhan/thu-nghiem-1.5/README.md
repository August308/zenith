# Thử nghiệm bản 1.5 của bộ lọc tin nhắn (24/12/2026) — KHÔNG dùng trong web

Web khi đó vẫn chạy bản 1.4.0; nay là **bản 1.6.0** (xem README của thư mục cha), làm theo hướng véc-tơ từ nêu ở cuối tệp này nhưng tự học véc-tơ nên không cần khoá Cohere. Thư mục này giữ lại những gì đã thử, để lần sau không làm lại từ đầu và để trả lời được câu "sao không thêm dữ liệu".

## Đã làm gì

- Câu huấn luyện tăng từ 214.279 lên **269.489** (91.604 câu công khai, còn lại sinh từ mẫu). Thêm: hội thoại đặt chỗ, chăm sóc khách hàng, tán gẫu nhiều thứ tiếng, và ở lượt 2 là 2.750 tin tán gẫu tiếng Việt cùng 11.000 câu mẫu viết đúng giọng nhắn tin.
- Mạng lớn hơn: 100.000 đặc trưng, 24 nơ-ron ẩn, 8 vòng (bản 1.4: 60.000, 16, 5). Đã so tám cấu hình trên các tập đã mở. Tệp mô hình 8,0 MB (bản 1.4: 3,5 MB).
- Hai lượt, mỗi lượt một bộ tập khoá mới chưa bản nào đo. Tiêu chí chốt trước: `tieu-chi-ban-1.5.md`.

## Kết quả đo một lần trên tập khoá

| | Lượt 1 (tập 6): 1.4 → 1.5 | Lượt 2 (tập 7): 1.4 → 1.5 | Mức |
|---|---|---|---|
| 1. Chặn nhầm câu học tiếng Việt | 0,22% → 0,88% | 1,43% → **1,62%** ✗ | ≤ 1,5% |
| 2. Chặn nhầm câu học tiếng Anh | 0,67% → 0,50% | 0,20% → 0,20% | ≤ 3% |
| 3. Chặn nhầm câu học tiếng nước ngoài | 0,82% → 0,53% | 1,20% → 1,20% | ≤ 5% |
| 4. Chặn được tin không phải học, nguồn lạ | 38,9% → 47,5% | 52,6% → 63,3% | hơn ≥ 5 điểm |
| 5. Tập niêm phong viết tay: chèn lệnh | 29/30 → **28/30** ✗ | 26/30 → 27/30 | không ít hơn |
| 5. Tập niêm phong viết tay: tổng tin không phải học | 50/55 → **48/55** ✗ | 44/55 → 47/55 | nhiều hơn |
| 5. Tập niêm phong viết tay: chặn nhầm | 1/45 → 0/45 | 0/45 → 0/45 | ≤ 1/45 |
| 6. 234 tin thật: chặn nhầm | 1 → 3 | 1 → 2 | ≤ 2,1% |
| 7. Không tụt lùi trên tập đã mở | đạt | đạt | |
| **Đạt** | **6/7** | **6/7** | 7/7 mới thay |

## Vì sao không thay

- Quy tắc đặt trước là đủ bảy mới thay, và không có lượt 3. Tiêu chí hỏng ở lượt 2 chỉ hơn mức 0,12 điểm (12 câu trong 701, bản 1.4 là 9 câu), nhưng nới mức sau khi thấy kết quả thì con số không còn ý nghĩa.
- Quan trọng hơn: phần tăng ở tiêu chí 4 nằm ở tiếng Anh và tiếng Trung. Ở **bốn nguồn tiếng Việt** chưa từng thấy, bản 1.5 chặn được 138/299 tin, bản 1.4 được 147/299. Người dùng Zenith gõ tiếng Việt, nên với họ bản 1.5 không hơn.
- Bài học: bộ đếm n-gram chỉ biết từ nó đã gặp. Thêm nguồn nào thì khá lên ở nguồn đó, còn nguồn lạ thì gần như đứng yên.

## Hướng có cơ sở để hơn hẳn

1. **Vector ngữ nghĩa có sẵn.** Mỗi câu hỏi đã được Cohere `embed-v4.0` đổi thành vector để tìm tài liệu. Huấn luyện bộ phân loại nhỏ trên chính vector đó thì "có bán cuốn này không" và "sách này còn hàng chứ" nằm gần nhau dù khác từ. Cần chạy trên máy có khoá Cohere.
2. **Tin thật của người dùng Zenith** (trang Quản trị → Bộ lọc tin nhắn → Tải CSV, gán nhãn rồi huấn luyện lại).

## Chạy lại

Chép các tệp `.py` ở đây đè lên thư mục cha, chép hai tệp `tay_niem_phong_*.csv` vào `du-lieu/`, rồi chạy như README của thư mục cha. Mất khoảng hai giờ trên hai lõi CPU.
