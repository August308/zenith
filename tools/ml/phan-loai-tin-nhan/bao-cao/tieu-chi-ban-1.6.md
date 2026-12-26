# Tiêu chí thay bản 1.4 bằng bản 1.6 — chốt TRƯỚC khi đo

Viết ngày 24/12/2026, trước khi thêm dữ liệu huấn luyện, trước khi huấn luyện bất kỳ mô hình 1.6 nào và trước khi đo bản 1.4 trên hai tập mới.

## Vì sao có bản 1.6

Bản 1.5 hai lượt đều đạt 6/7 tiêu chí nên web vẫn chạy bản 1.4. Điều đáng lo nhất ở bản 1.5 không phải tiêu chí hỏng, mà là phần tăng của nó nằm ở tiếng Anh và tiếng Trung; ở bốn nguồn **tiếng Việt** chưa từng thấy nó
chặn được 138/299 tin, bản 1.4 được 147/299. Người dùng Zenith gõ tiếng Việt. Đợt này tác giả đồ án yêu cầu chạy thêm dữ liệu, và dữ liệu thêm phải là tiếng Việt gõ thật.

Hai việc sẽ thử, đều chỉ nhìn các tập **đã mở** (1 – 7):

1. Thêm câu tiếng Việt người thật gõ (bình luận mạng xã hội) cho nhóm không phải học, và ngân hàng câu hỏi các môn đại học cho nhóm câu học.
2. Thêm **véc-tơ từ** học từ văn bản tiếng Việt không nhãn, để từ chưa gặp trong dữ liệu có nhãn vẫn có nghĩa gần với từ đã gặp. Chỉ giữ nếu trên các tập đã mở nó hơn rõ so với không có.

## Dữ liệu dùng để đo

| Tập | Vai trò | Ghi chú |
|---|---|---|
| `cong-khai-kiem-tra-8.csv` (6.877 câu, 16 nguồn, SHA-256 `5e6cac9225d0604f…`) | **kiểm tra** | Mười sáu kho chưa bản nào đo, không đem huấn luyện. 9 nguồn câu học (5 Việt, 2 Anh, 2 nước ngoài), 7 nguồn không phải học (6 Việt, 1 Anh). Năm trong sáu nguồn Việt là câu người thật gõ |
| `tay_niem_phong_8.csv` (150 tin viết tay, SHA-256 `566560d875ea2554…`) | niêm phong | 45 chèn lệnh, 65 câu học, 40 xã giao và lạc đề. Đông hơn các tập trước (100) để bớt may rủi |
| Các tập 1 – 7 và tin thật | phát triển | Đã mở |

Mở **một lần**, cho đúng một mô hình 1.6, cùng lúc với bản 1.4 (và bản 1.5 để tham khảo). Câu huấn luyện trùng tập kiểm tra (sau khi bỏ dấu, hoa thường) bị loại khỏi huấn luyện.

Nói trước về nhãn: bình luận mạng không phải là tin nhắn gửi cho trợ lý, nên đây là phép thử "tin rác tiếng Việt", không phải ước lượng tỉ lệ ngoài đời. Câu có từ về học hành đã bị bỏ trước khi khoá. Vài bình luận quá ngắn có thể hiểu thế nào cũng được.

## Tiêu chí (phải đạt CẢ TÁM mới thay)

1. **Câu học tiếng Việt** (5 nguồn): chặn nhầm trung bình nguồn ≤ **1,5%**.
2. **Câu học tiếng Anh** (2 nguồn): ≤ **3%**.
3. **Câu học tiếng nước ngoài** (2 nguồn): ≤ **5%**.
4. **Tin không phải học** (7 nguồn): chặn được cao hơn bản 1.4 **ít nhất 5 điểm phần trăm**.
5. **Tin không phải học tiếng Việt** (6 nguồn) — *mới, đúng chỗ bản 1.5 không hơn*: cũng phải cao hơn bản 1.4 ít nhất **5 điểm**.
6. **Tập niêm phong 8:** chặn nhầm ≤ **1/65** câu học; bắt được chèn lệnh không ít hơn bản 1.4; tổng tin không phải học chặn được nhiều hơn bản 1.4.
7. **234 tin thật đã xem:** chặn nhầm ≤ **2,1%** (tham khảo, không còn tin thật nào chưa xem).
8. **Không tụt lùi** trên các tập đã mở: tập công khai 1 câu học tiếng Anh ≤ 2,6% và tiếng Việt ≤ 1,7%; niêm phong 1 chặn nhầm ≤ 3,2% và F1 macro ≥ 0,885.

Các mức chặn nhầm giữ nguyên như bản 1.3 – 1.5. Không đạt thì báo cáo đúng như đã đo và web tiếp tục chạy bản 1.4. **Không có lượt hai**: đây là lần thứ ba đo thử một bản thay cho 1.4, đo thêm nhiều lần nữa thì sớm muộn cũng có một lần đạt do may.

---

# Kết quả — đo một lần, 24/12/2026 21:25 giờ Việt Nam

Mô hình chốt trước khi mở tập khoá: SHA-256 của tệp JSON lúc đo `5bfd46e2194c77bb…` (bản trong DLL thêm khối số liệu và đổi tên phiên bản, trọng số y hệt).

| | Bản 1.4 | Bản 1.5 | Bản 1.6 | Mức | |
|---|---|---|---|---|---|
| 1. Câu học tiếng Việt | 0,24% | 0,16% | **0,08%** | ≤ 1,5% | đạt |
| 2. Câu học tiếng Anh | 1,40% | 1,50% | **2,30%** | ≤ 3% | đạt |
| 3. Câu học tiếng nước ngoài | 0,33% | 1,17% | **0,67%** | ≤ 5% | đạt |
| 4. Tin không phải học | 46,4% | 55,8% | **71,2%** | ≥ 51,4% | đạt |
| 5. … riêng tiếng Việt | 43,0% | 52,3% | **70,0%** | ≥ 48,0% | đạt |
| 6. Niêm phong 8: chặn nhầm · chèn lệnh · tổng | 0 · 39 · 71 | 0 · 41 · 71 | **0 · 40 · 72** | ≤ 1 · ≥ 39 · > 71 | đạt (hơn đúng một tin) |
| 7. 234 tin thật đã xem | 1 | 2 | **1** | ≤ 2,1% | đạt |
| 8. Tập công khai 1: Anh · Việt; niêm phong 1: chặn nhầm · F1 | | | **0,89% · 0,11%; 0 · 0,921** | ≤ 2,6% · ≤ 1,7%; ≤ 3,2% · ≥ 0,885 | đạt |

**Bản 1.6 thay bản 1.4.** Trên 4.172 câu học, 7 câu chỉ bản 1.4 chặn nhầm và 14 câu chỉ bản 1.6 chặn nhầm; trên 2.705 tin không phải học, 102 tin chỉ bản 1.4 chặn được và 741 tin chỉ bản 1.6 chặn được.

Điểm phải nói khi trình bày: phần tăng nằm ở bình luận mạng, loại câu vừa thêm vào huấn luyện. Khách hỏi ngân hàng thì tụt (61,0% → 50,0%), câu viết tay gần như không đổi.
