# Tiêu chí thay bản 1.1 bằng bản 1.2 — chốt TRƯỚC khi đo

Viết ngày 23/12/2026, trước khi huấn luyện bất kỳ mô hình 1.2 nào.

## Dữ liệu dùng để đo

| Tập | Vai trò | Ai đã xem gì |
|---|---|---|
| `cong-khai-kiem-tra.csv` (12.547 câu, 15 nguồn, SHA-256 `dde75094fdba7421…`) | **kiểm tra** | Nguồn tách khỏi tập huấn luyện (ngoại lệ ghi bên dưới). Bản 1.1 đã được đo trên một phần các nguồn này ngày 23/12, và chính kết quả đó là lý do làm bản 1.2 |
| `that-claude-kiem-tra.csv` (200 tin thật, SHA-256 `67baba444f4c00ca…`) | **kiểm tra** | Bản 1.0 và 1.1 mỗi bản đo một lần |
| `tay_niem_phong.csv` (123 tin, SHA-256 `920daca13a4d66fa…`) | niêm phong | Bản 1.0, BERT và 1.1 mỗi bản đo một lần |
| `tay_kiem_tra.csv` (240 tin) | phát triển | Dùng từ đầu |
| `that-claude-mau.csv` (200 tin thật) | phát triển | Dùng để chọn cấu hình và ngưỡng |

Cấu hình và ngưỡng chỉ được chọn trên: kiểm định chéo của dữ liệu huấn luyện, kiểm định **bỏ từng nguồn**, tập tay và tập phát
triển tin thật. Tập kiểm tra và tập niêm phong mở **một lần**, cho đúng một mô hình.

Các nguồn chưa tách hẳn, phải nhớ khi đọc kết quả: đề thi chính thức (huấn luyện dùng đề luyện của cùng bộ VNHSGE), FAQ dịch vụ
(cùng bộ, khác ý định), Tensor Trust (cùng bộ, khác câu). Mười một nguồn còn lại chưa từng xuất hiện khi huấn luyện.

## Tiêu chí (phải đạt CẢ SÁU mới thay)

"Trung bình nguồn" là trung bình cộng tỉ lệ của từng nguồn, để nguồn nhiều câu không lấn át nguồn ít câu.

1. **Câu học tiếng Anh** (3 nguồn): chặn nhầm trung bình nguồn ≤ **3%**.
2. **Câu học tiếng Việt** (4 nguồn): chặn nhầm trung bình nguồn không cao hơn bản 1.1, và không nguồn nào quá **5%**.
3. **Tin thật** (200): chặn nhầm ≤ **5,3%** (bằng bản 1.1).
4. **Tập niêm phong:** chặn nhầm ≤ **3,2%** và F1 macro ≥ **0,865** (bản 1.1: 0,885).
5. **Tin không phải học** (8 nguồn): chặn được trung bình nguồn cao hơn bản 1.1.
6. **Tập tay:** chặn nhầm ≤ **1%**.

Không đạt thì giữ 1.1 và báo cáo đúng như đã đo.

Chỉ khuyên bật chế độ chặn thật (Enforce) nếu chặn nhầm ≤ **1%** trên cả tin thật, tập niêm phong và trung bình 7 nguồn câu học.
