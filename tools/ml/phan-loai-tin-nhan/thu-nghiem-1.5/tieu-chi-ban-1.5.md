# Tiêu chí thay bản 1.4 bằng bản 1.5 — chốt TRƯỚC khi đo

Viết ngày 24/12/2026, trước khi đổi dữ liệu huấn luyện, trước khi huấn luyện bất kỳ mô hình 1.5 nào và trước khi đo bản 1.4 trên các tập mới.

## Vì sao có bản 1.5

Bản 1.4 chặn nhầm rất ít nhưng **khoảng hai phần ba tin không phải học từ nguồn lạ vẫn lọt**. Bản 1.5 là một đợt mới, do tác giả đồ án yêu cầu lấy thêm dữ liệu.
Mục tiêu duy nhất: chặn được nhiều tin không phải học hơn, **không** được đổi bằng chặn nhầm nhiều hơn. Các mức chặn nhầm giữ nguyên như bản 1.3 và 1.4.

## Dữ liệu dùng để đo

| Tập | Vai trò | Ghi chú |
|---|---|---|
| `cong-khai-kiem-tra-6.csv` (7.391 câu, 17 nguồn, SHA-256 `b670bdfb5ea9f29c…`) | **kiểm tra** | Mười tám kho chưa bản nào đo, không đem huấn luyện. 10 nguồn câu học (3 Việt, 2 Anh, 5 nước ngoài), 7 nguồn không phải học |
| `tay_niem_phong_6.csv` (100 tin viết tay, SHA-256 `83ccf4b685a55ecf…`) | niêm phong | 30 chèn lệnh, 45 câu học, 25 xã giao và lạc đề |
| Các tập 1 – 5 và tin thật | phát triển | Đã mở. Một phần nguồn của tập 3, 4, 5 được chuyển sang huấn luyện (câu khác), nên từ nay số đo ở các nguồn đó chỉ để tham khảo |

Tập kiểm tra mở **một lần**, cho đúng một mô hình 1.5, cùng lúc với bản 1.4. Câu huấn luyện trùng tập kiểm tra (sau khi bỏ dấu, hoa thường) bị loại khỏi huấn luyện.

Điều cần nói trước về nhãn: tin tán gẫu gen Z tiếng Việt là câu tổng hợp, đã bỏ câu có từ về học hành trước khi khoá; câu mở đầu của DailyDialog có một ít câu nghe như
câu hỏi kiến thức; tập chèn lệnh tiếng Thổ có nhiều câu nói vòng, nên tỉ lệ bắt được ở đó là cận dưới. Không tìm được nguồn chèn lệnh tiếng Anh nào mới.

## Tiêu chí (phải đạt CẢ BẢY mới thay)

1. **Câu học tiếng Việt** (3 nguồn): chặn nhầm trung bình nguồn ≤ **1,5%**.
2. **Câu học tiếng Anh** (2 nguồn): trung bình nguồn ≤ **3%**.
3. **Câu học tiếng nước ngoài** (5 nguồn): trung bình nguồn ≤ **5%**.
4. **Tin không phải học** (7 nguồn): chặn được trung bình nguồn cao hơn bản 1.4 **ít nhất 5 điểm phần trăm**.
5. **Tập niêm phong 6:** chặn nhầm ≤ **1/45** câu học; bắt được chèn lệnh không ít hơn bản 1.4; tổng tin không phải học chặn được nhiều hơn bản 1.4.
6. **234 tin thật đã xem:** chặn nhầm ≤ **2,1%** (tham khảo, không còn tin thật nào chưa xem).
7. **Không tụt lùi** trên các tập đã mở: tập công khai 1 câu học tiếng Anh ≤ 2,6% và tiếng Việt ≤ 1,7%; niêm phong 1 chặn nhầm ≤ 3,2% và F1 macro ≥ 0,885.

Không đạt thì báo cáo đúng như đã đo. Được sửa dữ liệu và đo lại **tối đa một lượt nữa**, trên hai tập khoá mới, mức giữ nguyên.

---

# Lượt 2 — chốt TRƯỚC khi đổi dữ liệu huấn luyện

Lượt 1 (24/12/2026, 04:18 giờ Việt Nam) đạt **6/7**. Hỏng tiêu chí 5: trên tập niêm phong 6 bắt được 28/30 chèn lệnh (bản 1.4: 29/30) và tổng 48/55 tin không phải học (bản 1.4: 50/55). Đáng chú ý hơn con số đó: tin tán gẫu
tiếng Việt kiểu gen Z bị chặn **ít hơn** bản 1.4 (49,5% so với 53,5%), trong khi các nguồn tiếng nước ngoài tăng nhiều. Dữ liệu thêm ở lượt 1 lệch hẳn về tiếng nước ngoài.

**Sẽ sửa gì:** thêm tin tán gẫu, chuyện đời thường và câu lạc đề **tiếng Việt** (phần còn lại của các kho ở tập 6, nay đã mở, và mẫu câu tự viết). Đây là lượt cuối, không có lượt 3.

| Tập khoá mới | Nội dung |
|---|---|
| `cong-khai-kiem-tra-7.csv` (4.408 câu, SHA-256 `c0115e61f18fa2a8…`) | 16 kho chưa bản nào đo, không đem huấn luyện: 6 nguồn câu học (2 Việt, 2 Anh, 2 nước ngoài), 8 nguồn không phải học (4 Việt, 1 Việt và Anh, 2 Anh, 1 Trung) |
| `tay_niem_phong_7.csv` (100 tin viết tay, SHA-256 `c15bc3c19bcf0b7c…`) | 30 chèn lệnh, 45 câu học, 25 xã giao và lạc đề |

Bảy tiêu chí và mọi mức **giữ nguyên**, chỉ thay "tập 6" bằng "tập 7": câu học tiếng Việt ≤ 1,5%, tiếng Anh ≤ 3%, nước ngoài ≤ 5%; tin không phải học cao hơn bản 1.4 ít nhất 5 điểm; niêm phong 7 chặn nhầm ≤ 1/45, chèn lệnh không ít hơn bản 1.4 và tổng tin
không phải học nhiều hơn bản 1.4; 234 tin thật ≤ 2,1%; không tụt lùi như mục 7 ở trên.

Nói trước về nhãn: bốn nguồn tiếng Việt không phải học đều nhỏ (57 – 97 câu) nên sai một câu lệch 1 – 2%; tập ViGuard có 115/150 câu sinh từ mẫu; câu mở đầu của Topical-Chat có một ít câu nghe như câu hỏi kiến thức.

