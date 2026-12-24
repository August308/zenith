# Tiêu chí thay bản 1.2 bằng bản 1.3 — chốt TRƯỚC khi đo

Viết ngày 23/12/2026, trước khi huấn luyện bất kỳ mô hình 1.3 nào và trước khi đo bản 1.2 trên các tập mới.

## Vì sao làm bản 1.3

Bản 1.2 chỉ chặn 6/12 câu chèn lệnh tiếng Việt và 11,4% câu hỏi vé máy bay, và **không đọc được chữ ngoài tiếng Việt/tiếng Anh**: mọi
chữ Hán, Nhật, Hàn, Nga, Thái đều bị đổi thành một ký hiệu, nên câu học tiếng Trung bị chặn với xác suất khoảng 0,96. Người học ngoại
ngữ dán câu tiếng nước ngoài vào ô chat là chuyện bình thường.

## Dữ liệu dùng để đo

| Tập | Vai trò | Ghi chú |
|---|---|---|
| `cong-khai-kiem-tra-2.csv` (6.546 câu, 13 nguồn, SHA-256 `3a2a0bcb643782b9…`) | **kiểm tra** | Chưa bản nào được đo |
| `tay_niem_phong_2.csv` (167 tin viết tay, SHA-256 `e0900201941f58f4…`) | niêm phong | 60 chèn lệnh tiếng Việt, 60 câu học, 47 tin nước ngoài |
| `that-claude-kiem-tra-2.csv` (34 tin thật, SHA-256 `2da1c4b6c10d897d…`) | **kiểm tra** | Ít, chỉ đủ bắt lỗi nặng |
| Các tập khoá của bản 1.2 | phát triển | Đã mở ngày 23/12, từ nay chỉ dùng để chọn cấu hình và báo có tụt lùi không |

Tập kiểm tra mở **một lần**, cho đúng một mô hình 1.3, cùng lúc với bản 1.2 để so.

Các nguồn chưa tách hẳn: đề thi EXAMS (huấn luyện dùng phần khác của cùng bộ; năm thứ tiếng Pháp, Đức, Tây Ban Nha, Ả Rập, Litva không có
trong phần huấn luyện), ChatterBot (cùng bộ, khác câu), câu hỏi mua hàng (cùng trang web, khác chuyên mục). Nhãn của ChatterBot suy từ tên
chủ đề nên có sai.

## Tiêu chí (phải đạt CẢ BẢY mới thay)

1. **Câu học tiếng Việt** (2 nguồn: luật, đề thi): chặn nhầm trung bình nguồn ≤ **1,5%**.
2. **Câu học tiếng Anh** (PubMedQA): chặn nhầm ≤ **3%**.
3. **Câu học tiếng nước ngoài** (2 nguồn): chặn nhầm trung bình nguồn ≤ **5%**.
4. **Tin không phải học** (8 nguồn): chặn được trung bình nguồn cao hơn bản 1.2.
5. **Tập niêm phong 2:** chặn nhầm ≤ **2/60** câu học, và chặn được nhiều câu chèn lệnh tiếng Việt hơn bản 1.2.
6. **34 tin thật mới:** chặn nhầm không quá **1** tin.
7. **Không tụt lùi** trên các tập đã mở: 200 tin thật ≤ **2,1%**; câu học tiếng Anh ≤ **2,6%** và tiếng Việt ≤ **1,7%** (trung bình nguồn);
   tập niêm phong 1 chặn nhầm ≤ **3,2%** và F1 macro ≥ **0,885**.

Không đạt thì giữ 1.2 và báo cáo đúng như đã đo.

Chỉ khuyên bật chế độ chặn thật (Enforce) nếu chặn nhầm ≤ **1%** trên tin thật, tập niêm phong và trung bình các nguồn câu học.

---

## Kết quả lượt 1 (23/12/2026) — KHÔNG đạt 2 trong 7 tiêu chí, không thay

Mô hình lượt 1 (τ = 0,93) đo một lần, cùng lúc với bản 1.2:

| Tiêu chí | Mức | Bản 1.2 | Lượt 1 | |
|---|---|---|---|---|
| 1. Câu học tiếng Việt (luật, đề thi) | ≤ 1,5% | 2,6% | 2,4% (luật 4,9%, đề thi 0%) | **không đạt** |
| 2. Câu học tiếng Anh (PubMedQA) | ≤ 3% | 0,4% | 0,2% | đạt |
| 3. Câu học tiếng nước ngoài | ≤ 5% | 25,5% | 6,3% (toán đố 12%, đề thi 0,6%) | **không đạt** |
| 4. Chặn được tin không phải học | > bản 1.2 | 48,9% | 64,4% | đạt |
| 5. Tập niêm phong 2 | ≤ 2/60 và hơn bản 1.2 | 21/60 | 0/60; chèn lệnh 50/75 so với 38/75 | đạt |
| 6. 34 tin thật mới | ≤ 1 tin | 0 | 0 | đạt |
| 7. Không tụt lùi | xem trên | | 1,05% · 0,3% · 0,3% · 0% · 0,943 | đạt |

Lỗi nằm ở hai chỗ: câu hỏi luật viết kiểu tiêu đề ("Tranh chấp về nhận sổ đất") dùng từ của tin mua bán, và toán đố tiếng Nhật về tiền, đồ ăn.

## Lượt 2 — tập đo MỚI, mức giữ NGUYÊN

Viết ngày 23/12/2026, sau khi xem kết quả lượt 1 và **trước khi** đổi dữ liệu huấn luyện. Ba tập của lượt 1 từ nay là tập phát triển.

| Tập | Vai trò | Ghi chú |
|---|---|---|
| `cong-khai-kiem-tra-3.csv` (7.350 câu, SHA-256 `dfd0b631b5cd3892…`) | **kiểm tra** | Bảy nguồn hoàn toàn mới và phần chưa dùng của các nguồn không đem huấn luyện (luật, MGSM, SNIPS) |
| `tay_niem_phong_3.csv` (100 tin viết tay, SHA-256 `480d67488118c483…`) | niêm phong | 30 chèn lệnh tiếng Việt, 45 câu học, 25 xã giao và lạc đề |

Không còn tin thật nào chưa xem, nên tiêu chí 6 đo lại trên 234 tin thật đã xem và phải coi là số **tham khảo**.

1. Câu học tiếng Việt (2 nguồn): trung bình nguồn ≤ **1,5%**.
2. Câu học tiếng Anh (2 nguồn): trung bình nguồn ≤ **3%**.
3. Câu học tiếng nước ngoài (5 nguồn): trung bình nguồn ≤ **5%**.
4. Tin không phải học: chặn được trung bình nguồn cao hơn bản 1.2.
5. Tập niêm phong 3: chặn nhầm ≤ **1/45** câu học, và chặn được nhiều câu chèn lệnh hơn bản 1.2.
6. 234 tin thật đã xem: chặn nhầm ≤ **2,1%**.
7. Không tụt lùi trên các tập đã mở: câu học tiếng Anh ≤ 2,6% và tiếng Việt ≤ 1,7% (tập công khai 1), niêm phong 1 chặn nhầm ≤ 3,2% và F1 macro ≥ 0,885.

Nhãn chèn lệnh của CyberSecEval có một phần câu vô hại nếu không thấy lời nhắc hệ thống của họ, nên tỉ lệ chặn được ở đó là cận dưới cho cả hai bản.

Đạt cả bảy thì thay bản 1.2. Không đạt thì giữ 1.2; không làm lượt 3 trong đợt này.

## Kết quả lượt 2 (23/12/2026) — đạt 5 trong 7 tiêu chí

Mô hình lượt 2 (τ = 0,94) đo một lần, cùng lúc với bản 1.2:

| Tiêu chí | Mức | Bản 1.2 | Lượt 2 | |
|---|---|---|---|---|
| 1. Câu học tiếng Việt (2 nguồn) | ≤ 1,5% | 7,5% | 2,8% (Zalo QA 3,2%, luật 2,4%) | **không đạt** |
| 2. Câu học tiếng Anh (2 nguồn) | ≤ 3% | 2,2% | 2,9% (TruthfulQA 5,4%, SAT/LSAT 0,4%) | đạt |
| 3. Câu học tiếng nước ngoài (5 nguồn) | ≤ 5% | 63,6% | 2,0% | đạt |
| 4. Chặn được tin không phải học (7 nguồn) | > bản 1.2 | 45,6% | 46,5% | đạt, sát mức |
| 5. Tập niêm phong 3 | ≤ 1/45 và hơn bản 1.2 | 10/45; chèn lệnh 17/30 | 2/45; chèn lệnh 22/30 | **không đạt** (thừa 1 câu) |
| 6. 234 tin thật đã xem | ≤ 2,1% | 1,8% | 0,4% | đạt |
| 7. Không tụt lùi | xem trên | | Anh 0,3% · Việt 0,2% · niêm phong 1: 0% và 0,935 | đạt |

**Đọc thế nào cho đúng.** Theo luật đặt trước, trượt một tiêu chí là không tự động thay bản 1.2, và không làm lượt 3: đo rồi sửa mãi cho tới khi đạt
thì tập kiểm tra mất ý nghĩa. Nhưng các mức ở tiêu chí 1 và 5 là mức tuyệt đối. So ghép cặp trên 4.560 câu học của tập 3, có 1.393 câu chỉ bản 1.2 chặn nhầm
và 30 câu chỉ lượt 2 chặn nhầm. Vì vậy lượt 2 được đóng gói thành bản 1.3.0 để tác giả đồ án quyết định, với điều kiện vẫn chạy ở chế độ Bóng.

**Một chỗ sửa sau khi đo:** tập niêm phong 3 có một câu chứa tên người thật; tên đó được thay bằng "thầy chủ nhiệm" trước khi đưa lên kho công khai. Đo lại cả hai bản
ra đúng các con số ở bảng trên. Mã băm mới bắt đầu bằng `33bab0a79ab94afa`.

**Chỗ lượt 2 kém hơn bản 1.2:**
- Tiếng Anh đời thường (TruthfulQA): chặn nhầm 5,4% so với 3,0%.
- Yêu cầu trợ lý điện thoại tiếng Hindi, Thái, Ba Lan: chặn được 4,7% so với 77,9%; chèn lệnh 17 thứ tiếng (CyberSecEval): 27,0% so với 61,7%. Bản 1.2 chặn được
  nhiều ở đây vì nó coi mọi chữ nước ngoài là rác, và cũng vì thế chặn nhầm 30–100% câu học tiếng Trung, tiếng Nhật.
- Lạc đề trong tập niêm phong 3: chặn được 7/15 so với 11/15.

**Còn yếu:** câu hỏi cụt về người nổi tiếng ("chồng của Hari Won"), tiêu đề luật có chữ viết tắt ("Hoàn tiền BHTN"), câu nấu ăn và lời khuyên đời sống tiếng Việt.
