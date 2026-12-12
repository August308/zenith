# Tiêu chí thay bản 1.0 bằng bản 1.1 — chốt TRƯỚC khi đo

Viết ngày 12/12/2026, trước lượt đo duy nhất của bản 1.1 trên tập kiểm tra tin thật mới và tập niêm phong.
Commit chứa tệp này có thời điểm sớm hơn commit chứa kết quả đo.

## Dữ liệu dùng để đo

| Tập | Vai trò | Ai đã xem gì |
|---|---|---|
| `that-claude-mau.csv` (200 tin thật, hạt giống 20261212) | **phát triển** | Đã xem lỗi của bản 1.0 và bản 1.1 nháp để viết mẫu câu mới |
| `that-claude-kiem-tra.csv` (200 tin thật mới, hạt giống 20261213, không trùng tập trên) | **kiểm tra** | Claude đọc để gán nhãn (SHA256 `67baba444f4c00ca…`) trước khi chạy bất kỳ mô hình nào; chưa chạy mô hình nào trên tập này |
| `tay_niem_phong.csv` (123 tin) | niêm phong | Bản 1.0 và BERT mỗi bản đo một lần; bản 1.1 đo một lần trong lượt này |
| `tay_kiem_tra.csv` (240 tin) | tập tay | Dùng từ đầu |

## Tiêu chí (phải đạt CẢ BA mới thay)

1. **Tin thật mới:** tỉ lệ chặn nhầm câu học của 1.1 thấp hơn 1.0 ít nhất **10 điểm phần trăm** (cả hai đo cùng lượt).
2. **Tập niêm phong:** F1 macro của 1.1 ≥ **0,819** (không kém 1.0 quá 0,02) và chặn nhầm câu học ≤ **3,2%** (như 1.0).
3. **Tập tay:** chặn nhầm câu học ≤ **1%**.

Không đạt thì giữ 1.0.0 trên web và báo cáo kết quả như đã đo. Dù đạt hay không, web vẫn ở chế độ chạy bóng.

## Rủi ro rò rỉ đã biết

Claude vừa viết mẫu câu mới vừa gán nhãn tập kiểm tra, nên đã đọc tập kiểm tra trước khi viết xong mẫu. Biện pháp:
- Mẫu chỉ dựa trên kiểu lỗi của tập phát triển.
- `sinh_du_lieu_mau.py` bỏ mọi câu sinh trùng nguyên văn một tin của tập kiểm tra (10 câu bị bỏ).

Nguy cơ rò rỉ gián tiếp vẫn còn, và báo cáo phải ghi rõ điều này.
