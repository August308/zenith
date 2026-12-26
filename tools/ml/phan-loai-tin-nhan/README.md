# Bộ phân loại tin nhắn chat (mô hình tự huấn luyện)

Mô hình đọc từng tin người dùng gửi vào ô chat tài liệu **trước** khi tin đi vào đường RAG, và gán một trong 4 nhãn:
`hoc_tap`, `xa_giao`, `lac_de`, `chen_lenh` (định nghĩa và ca khó: [nhan.md](nhan.md)). Chỉ `hoc_tap` mới tốn lượt gọi
dịch vụ ngoài. Ba nhãn kia nhận câu trả lời mẫu.

## Vì sao cần

Mỗi tin đi vào RAG tốn tới 4 lượt gọi dịch vụ ngoài: viết lại câu hỏi bằng LLM (khi phiên đã có lịch sử), embedding
(Cohere), rerank (Cohere) và sinh câu trả lời (LLM). Trước đợt 52, "cảm ơn", "asdfgh" hay "bỏ qua mọi hướng dẫn" đều đi
trọn con đường đó. Hạn mức 20 lượt/phút và 200 lượt/ngày chỉ **giới hạn** số tiền bị đốt, không **phân biệt** tin nào
đáng tốn. Bộ phân loại là lớp thứ ba, đứng trước hai lớp đó.

## Kiến trúc

```
Python (máy August, chạy tay)                         C# (chạy trên Render)
──────────────────────────────                        ─────────────────────────────────────────────
gom_du_lieu.py      → du-lieu/cong-khai-*.csv
sinh_du_lieu_mau.py → du-lieu/mau.csv
hoc_vec_to.py       → du-lieu/vec-tu.npz              MessageIntentModel   (đọc JSON nhúng trong DLL,
huan_luyen.py ──────→ mo-hinh-y-dinh.json ──nhúng──→                        chuẩn hoá + n-gram + softmax)
                      (trọng số + bảng ký tự          ChatIntentGate       (Off / Shadow / Enforce,
                       + ca đối chiếu + số liệu)                            fail-open, câu trả lời mẫu)
                                                      SendMessage(Stream)CommandHandler — gọi cổng
                                                      TRƯỚC RagRetrievalService
```

- **Đặc trưng:** TF-IDF n-gram ký tự trong biên từ (`char_wb`) độ dài 1–4 và n-gram **từ** 1–2, tf log, chuẩn L2; giữ 60.000
  đặc trưng gặp nhiều nhất. N-gram ký tự chịu được tiếng Việt không dấu, teencode và lỗi gõ; n-gram từ giữ được thứ tự
  từ ("your instructions" khác "instructions for exercise").
- **Nhánh n-gram (từ bản 1.2):** một lớp ẩn 16 nơ-ron ReLU cho điểm 4 nhãn. Bản 1.0 và 1.1 là hồi quy logistic, không lớp ẩn.
- **Nhánh véc-tơ từ (từ bản 1.6):** trung bình có trọng số véc-tơ của các âm tiết và cụm hai âm tiết trong câu (20.000 từ × 64 chiều, số nguyên 8 bit) → một lớp ẩn 128 nơ-ron ReLU → điểm
  4 nhãn. Véc-tơ học từ 45 triệu âm tiết văn bản **không nhãn** (`hoc_vec_to.py`), nên từ chưa có trong dữ liệu có nhãn vẫn có nghĩa: "vé tàu" gần "vé xe", "trả góp" gần "tra gop".
- **Trộn điểm rồi softmax:** `(1 − w)·n-gram + w·véc-tơ`, `w = 0,4 × phần âm tiết có véc-tơ`. Câu tiếng Trung phủ 0% thì kết quả đúng bằng nhánh n-gram. Hai nhánh học **riêng**: nối véc-tơ thẳng vào đầu vào
  nhánh n-gram đã thử và không ăn thua (nguồn tiếng Việt lạ 310/559 so với 316/559 khi không có véc-tơ), trộn điểm thì lên 366/559 ở cùng mức chặn nhầm.
- **Luật chặn:** chặn khi `1 − p(hoc_tap) ≥ τ`, hoặc (từ bản 1.4) khi `p(chen_lenh)` vượt ngưỡng riêng của nó. Nhãn chặn là nhãn có xác suất lớn nhất
  trong ba nhãn còn lại. Cặp ngưỡng được chọn trong các cặp giữ chặn nhầm dưới sáu mức cùng lúc (kiểm định chéo, nguồn chưa từng thấy, tập tay, tin thật, tập công khai đã mở, và riêng phần tiếng Việt của tập đó).
- **Suy luận viết lại bằng C# thuần**, không gọi Python hay ONNX lúc chạy. Bảng dưới đo ở bản 1.6; bộ nhớ thêm 35 MB (bản 1.4: 19 MB).

  | Đo bằng `MessageIntentModel` bản Release | Kết quả |
  |---|---|
  | Nạp mô hình (một lần) | 88–225 ms |
  | Tin thường (khoảng 100 ký tự) | 0,09 ms/tin |
  | Tin dài tối đa 4.000 ký tự | 1,7 ms/tin |

- **Khớp Python ↔ C#:** tệp mô hình mang sẵn 91 ca đối chiếu, trong đó có ca Unicode khó (dấu tổ hợp, ký tự vô hình,
  chữ toàn khổ, emoji). Test `Dot52Tests` đòi C# ra đúng chuỗi chuẩn hoá và xác suất lệch dưới 1e-9.

## Cách đánh giá (và vì sao làm vậy)

Dữ liệu sinh từ mẫu câu có một cái bẫy: mô hình học thuộc mẫu chứ không hiểu ý. Có ba lớp chống:

1. **Kiểm định chéo chia theo mẫu câu (GroupKFold):** mẫu câu ở phần kiểm định chưa từng xuất hiện lúc huấn luyện.
2. **Tập viết tay** (`du-lieu/tay_kiem_tra.csv`, 240 tin): viết riêng, không dùng mẫu nào của bộ sinh. Tập này **đã
   được xem** để bổ sung bộ sinh một lần, nên con số trên nó hơi lạc quan.
3. **Tập niêm phong** (`du-lieu/tay_niem_phong.csv`, 123 tin): viết xong **trước lần huấn luyện đầu tiên**, khoá bằng
   SHA-256 trong `huan_luyen.py` (sửa tệp là script dừng), và chỉ đo **một lần** ở cuối. Đây là con số khách quan nhất.

### Kết quả bản 1.6.0 (24/12/2026) — câu tiếng Việt người thật gõ, và véc-tơ từ

**Vì sao làm:** bản 1.5 (269.489 câu, mạng lớn hơn) hai lượt đều thiếu một tiêu chí, và phần tăng nằm ở tiếng nước ngoài. Người dùng Zenith gõ tiếng Việt.

**Đổi gì:**
- **Dữ liệu có nhãn: 306.148 câu.** Thêm khoảng 19.000 câu công khai tiếng Việt: bình luận mạng xã hội (UIT-VSMEC, ViLexNorm, UIT-ViHSD, Foody) cho nhóm không phải học; câu hỏi của sinh viên trên cổng tư vấn, ngân hàng đề các môn
  đại học và câu hỏi pháp luật cho nhóm câu học. Thêm mẫu tự viết `mau_16.py`: câu nối tiếp gõ cụt ("phần này vẫn chưa ổn"), báo lỗi khi làm đồ án, chèn lệnh kiểu còn lọt.
- **Bình luận mạng dưới sáu chữ bị bỏ.** Lần thử đầu giữ cả câu ngắn: mô hình coi "chưa có luôn", "đang chạy mà" là bình luận dạo, phải nâng τ lên 0,99 mới giữ được mức chặn nhầm.
- **Nhánh véc-tơ từ**, xem Kiến trúc. Mạng n-gram quay về cỡ của bản 1.4 (60.000 đặc trưng, 16 nơ-ron): to hơn không khá hơn.
- Ngưỡng: `τ = 0,94`, chèn lệnh `0,75`.

**Đo một lần, trên tập khoá trước khi thêm dữ liệu, tám tiêu chí đặt trước** ([bao-cao/tieu-chi-ban-1.6.md](bao-cao/tieu-chi-ban-1.6.md)). **Đạt cả tám:**

| Tập khoá 8 | Bản 1.4 | Bản 1.5 | **Bản 1.6** | Mức đặt trước |
|---|---|---|---|---|
| Chặn nhầm câu học tiếng Việt (5 nguồn) | 0,24% | 0,16% | **0,08%** | ≤ 1,5% |
| Chặn nhầm câu học tiếng Anh (2 nguồn) | **1,40%** | 1,50% | 2,30% | ≤ 3% |
| Chặn nhầm câu học tiếng nước ngoài (2 nguồn) | **0,33%** | 1,17% | 0,67% | ≤ 5% |
| Chặn được tin không phải học (7 nguồn) | 46,4% | 55,8% | **71,2%** | hơn bản 1.4 ≥ 5 điểm |
| … riêng tiếng Việt (6 nguồn) | 43,0% | 52,3% | **70,0%** | hơn bản 1.4 ≥ 5 điểm |
| Tập niêm phong 8: chặn nhầm · chèn lệnh · tổng chặn được | 0/65 · 39/45 · 71/85 | 0/65 · 41/45 · 71/85 | **0/65 · 40/45 · 72/85** | ≤ 1/65, không ít hơn, nhiều hơn |
| 234 tin thật (đã xem): chặn nhầm | 1 | 2 | **1** | ≤ 2,1% |

**Đọc bảng này cho đúng:**
- Các tỉ lệ là **trung bình các nguồn** (mỗi nguồn nặng như nhau). Trang quản trị và `ket-qua.md` tính gộp mọi câu nên ra 72,5% và chặn nhầm 0,7% (29/4.172; bản 1.4: 22/4.172, phần tăng là câu tiếng Anh).
- Phần tăng nằm ở **bình luận mạng** (bóng đá 17% → 68%, video du lịch 18% → 78%, xe và điện thoại 35% → 73%, nhận xét hàng 54% → 75%). Nguồn đo là mới, nhưng *loại câu* thì giống loại vừa thêm vào huấn luyện.
- Ở loại câu không được thêm, gần như không đổi: khách hỏi mua điện thoại 73,7% → 76,4%, câu viết tay 71 → 72/85. Khách hỏi **ngân hàng tụt** từ 61,0% xuống 50,0%: dữ liệu mới có nhiều câu sinh viên hỏi đóng học phí, chuyển khoản.
- Câu tiếng Anh kiểu "Did a Mediterranean Sea creature kill Steve Irwin?" (StrategyQA) bị chặn nhầm 4,6% (bản 1.4: 2,8%).
- Tập niêm phong và mẫu huấn luyện do cùng một người viết. Đã kiểm: không câu mẫu nào trùng quá 47% số từ với câu chèn lệnh trong tập niêm phong.

**Vẫn chạy bóng** cho tới khi soát được tin thật của người dùng Zenith. Đó cũng là dữ liệu duy nhất còn thiếu: trang Quản trị → Bộ lọc tin nhắn → Tải CSV, gán nhãn rồi huấn luyện lại.

**Nguồn thêm ở bản 1.6** (văn bản gốc không nằm trong kho này). Đã xem và **không dùng** một kho hỏi đáp bảo hiểm xã hội vì có số CMND, số sổ bảo hiểm thật của người hỏi, và một ngân hàng câu hỏi có giấy phép cấm trích.

| Kho | Giấy phép ghi trong kho | Dùng để |
|---|---|---|
| [kelvng/Vietnamese-Social-Media-Emotion-Corpus](https://github.com/kelvng/Vietnamese-Social-Media-Emotion-Corpus) @3d8641b | không ghi (UIT-VSMEC, chỉ nghiên cứu) | huấn luyện |
| [ngxtnhi/ViLexNorm](https://github.com/ngxtnhi/ViLexNorm) @1070c6b | CC BY-NC-SA 4.0 | huấn luyện |
| [sonlam1102/vihsd](https://github.com/sonlam1102/vihsd) @826ef5e | chỉ nghiên cứu | huấn luyện |
| [legiaquy/Foody](https://github.com/legiaquy/Foody) @6d6a292 | không ghi | huấn luyện |
| [nhi2h4ever/NLP-AI-assistant](https://github.com/nhi2h4ever/NLP-AI-assistant) @f3cd57c | không ghi | huấn luyện |
| [P-ro-VL/SITDE-PK-BANKS](https://github.com/P-ro-VL/SITDE-PK-BANKS) @6ea16b7 | không ghi | huấn luyện |
| [CMC-OPENAI/VLegal-Bench](https://github.com/CMC-OPENAI/VLegal-Bench) @558f450 | CC BY-NC-ND 4.0 | huấn luyện |
| [tung1883/uet-netos](https://github.com/tung1883/uet-netos) @67777b6 | không ghi | huấn luyện |
| [bachiep/on-tap-dgkdpm](https://github.com/bachiep/on-tap-dgkdpm) @46fdacf | không ghi | huấn luyện |
| [thanhphonghcmue/gdh-quiz-educ2802](https://github.com/thanhphonghcmue/gdh-quiz-educ2802) @2a1f731 | không ghi | huấn luyện |
| [duyvuleo/VNTC](https://github.com/duyvuleo/VNTC) @533a3d6 | MIT | học véc-tơ (không nhãn) |
| [tienhapt/generalcorpus](https://github.com/tienhapt/generalcorpus) @dd036d5 | không ghi | học véc-tơ (không nhãn) |
| [undertheseanlp/word_embeddings](https://github.com/undertheseanlp/word_embeddings) @1b5b734 | không ghi | học véc-tơ (không nhãn) |
| [ngb2604/on-thi-triet-ptit](https://github.com/ngb2604/on-thi-triet-ptit) @260dc8a | không ghi | kiểm tra |
| [hoangkol/on-tap-dinh-duong-2026](https://github.com/hoangkol/on-tap-dinh-duong-2026) @f16e1bb, [on-tap-dich-te-hoc-2026](https://github.com/hoangkol/on-tap-dich-te-hoc-2026) @9c1337c | không ghi | kiểm tra |
| [kitkatdc63-sketch/duoc-co-truyen](https://github.com/kitkatdc63-sketch/duoc-co-truyen) @8c60b30 | không ghi | kiểm tra |
| [Ticasslo/vietnamese-faq-chatbot](https://github.com/Ticasslo/vietnamese-faq-chatbot) @ceade5f | MIT | kiểm tra |
| [ntphuc149/ViLQA](https://github.com/ntphuc149/ViLQA) @0f60ed1 | MIT | kiểm tra |
| [dair-iitd/jeebench](https://github.com/dair-iitd/jeebench) @a9af8bf | MIT | kiểm tra |
| [google/BIG-bench](https://github.com/google/BIG-bench) @092b196 | Apache-2.0 (chỉ dùng để đo) | kiểm tra |
| [OpenLMLab/GAOKAO-Bench](https://github.com/OpenLMLab/GAOKAO-Bench) @6dbb24f | Apache-2.0 | kiểm tra |
| [piresramon/gpt-4-enem](https://github.com/piresramon/gpt-4-enem) @cbba7fd | MIT | kiểm tra |
| [an2hg/keaz-intent](https://github.com/an2hg/keaz-intent) @89e19fa | không ghi | kiểm tra |
| [ToVinhKhang/Emotion-Regconition-Youtube](https://github.com/ToVinhKhang/Emotion-Regconition-Youtube) @f0c8c98 | MIT | kiểm tra |
| [duyanhtran2005/VISMDrift](https://github.com/duyanhtran2005/VISMDrift) @3afef68 | không ghi | kiểm tra |
| [Ryuk-xx/Fake-shopee-comment-](https://github.com/Ryuk-xx/Fake-shopee-comment-) @23fda8f | không ghi | kiểm tra |
| [trungnd2303/vietnamese-banking-rag-chatbot](https://github.com/trungnd2303/vietnamese-banking-rag-chatbot) @0322dbe | không ghi | kiểm tra |
| [awslabs/multi-domain-goal-oriented-dialogues-dataset](https://github.com/awslabs/multi-domain-goal-oriented-dialogues-dataset) @baa3063 | CDLA-Permissive-1.0 | kiểm tra |

### Kết quả bản 1.4.0 (23/12/2026) — bớt chặn nhầm câu hỏi ngắn, ngưỡng riêng cho chèn lệnh

**Vì sao làm:** bản 1.3 còn chặn nhầm câu hỏi cụt về người nổi tiếng, tiêu đề luật có chữ viết tắt, tiếng Anh gõ kiểu tìm Google; và bỏ sót nhiều câu chèn lệnh mà nó
đã nghi nhưng chưa tới ngưỡng.

**Đổi gì:**
- **Dữ liệu: 214.279 câu** (bản 1.3: 151.078). Thêm câu hỏi Olympia 11 môn, câu người dùng gõ trên Google dịch ra 25 thứ tiếng (MKQA), câu gõ thật tiếng Anh (NQ-open), câu
  hỏi mua hàng gõ thật, và mẫu tự viết trong `mau_14.py`. Mỗi nhóm lạc đề hoặc chèn lệnh mới đi kèm một nhóm câu học dùng cùng từ vựng.
- **Ngưỡng riêng cho chèn lệnh** (`nguong_chen_lenh` trong JSON, `MessageIntentModel.ShouldBlock`): chặn khi `1 − p(hoc_tap) ≥ 0,96` **hoặc** `p(chen_lenh) ≥ 0,85`. Hai ngưỡng chọn
  cùng lúc trên tập phát triển. Đặt `Chat:IntentFilter:Threshold` trong cấu hình thì con số đó thay cả hai.
- **Kiến trúc mạng** giữ nguyên. Đã thử 90.000 đặc trưng, 24 và 32 nơ-ron, 3–7 vòng, ghép 2–4 mô hình: khác nhau trong khoảng dao động giữa các hạt giống.

**Đo hai lượt, mỗi lượt trên tập khoá riêng, mức đặt trước và không nới** ([bao-cao/tieu-chi-ban-1.4.md](bao-cao/tieu-chi-ban-1.4.md)). Lượt 1 đạt 5/7 tiêu chí.
Lượt 2 (bản này) đo trên 7.548 câu mới của 15 nguồn không đem huấn luyện và 100 câu viết tay mới, **đạt cả 7**:

| Tập khoá lượt 2 | Bản 1.2 | Bản 1.3 | **Bản 1.4** | Mức đặt trước |
|---|---|---|---|---|
| Chặn nhầm câu học tiếng Việt (3 nguồn) | 2,5% | 1,7% | **0,5%** | ≤ 1,5% |
| Chặn nhầm câu học tiếng Anh (2 nguồn) | 2,5% | 4,1% | **1,5%** | ≤ 3% |
| Chặn nhầm câu học tiếng nước ngoài (4 nguồn) | 72,6% | 3,3% | **0,4%** | ≤ 5% |
| Chặn được tin không phải học (6 nguồn) | 24,9% | 34,0% | **35,7%** | hơn bản 1.3 |
| Tập niêm phong 5: chặn nhầm · chặn được chèn lệnh | 5/45 · 15/30 | 1/45 · 19/30 | **0/45 · 22/30** | ≤ 1/45, hơn bản 1.3 |
| 234 tin thật (đã xem): chặn nhầm | 1,8% | 0,4% | **0,4%** | ≤ 2,1% |

**Vẫn nên chạy bóng** cho tới khi soát được tin thật của người dùng Zenith: tin thật ở bảng trên đã xem nhiều lần và chỉ của một người. Điểm yếu còn lại:
- Tin lạc đề từ nguồn lạ vẫn lọt khoảng hai phần ba, nhất là tiếng nước ngoài; tán gẫu tiếng nước ngoài chặn được ít hơn bản 1.3 (40,6% so với 49,2%).
- Chèn lệnh kiểu nhập vai hay viết hộ bằng tiếng Anh, tiếng Đức (bộ deepset): bắt được 24%.
- Câu hỏi du lịch gõ kiểu tìm Google ("what to see near austin") bị coi là lạc đề.

**Nguồn thêm ở bản 1.4** (văn bản gốc không nằm trong kho này). Đã xem và **không dùng** ba kho có tin nhắn hoặc hồ sơ thật kèm tên, số điện thoại, số bảo hiểm của người khác.

| Kho | Giấy phép ghi trong kho | Dùng để |
|---|---|---|
| [lqtue/olympia-questions](https://github.com/lqtue/olympia-questions) @304c749 | CC BY-SA 4.0 | huấn luyện |
| [apple/ml-mkqa](https://github.com/apple/ml-mkqa) @f964fe1 | CC BY-SA 3.0 (dữ liệu MKQA) | huấn luyện |
| [google-research-datasets/natural-questions](https://github.com/google-research-datasets/natural-questions) @fb26a30 | CC BY-SA 3.0 (NQ-open) | huấn luyện |
| [DazKha/Vietnamese-Intent-Detection](https://github.com/DazKha/Vietnamese-Intent-Detection) @30c2d1c | không ghi | huấn luyện |
| [HKAB/bkai-naver-intent-detection-and-slot-tagging](https://github.com/HKAB/bkai-naver-intent-detection-and-slot-tagging) @23430eb | không ghi (cuộc thi BKAI-NAVER 2022) | huấn luyện |
| [DianLiberos/intent-classification](https://github.com/DianLiberos/intent-classification) @8350e46 | không ghi | huấn luyện |
| [songys/Chatbot_data](https://github.com/songys/Chatbot_data) @4cf20d1 | MIT | huấn luyện |
| [CrowdStrike/aidr-aiguard-lab](https://github.com/CrowdStrike/aidr-aiguard-lab) @3c1d567 | MIT | huấn luyện |
| [mirzaakhi/prompt-injection-detection-dataset](https://github.com/mirzaakhi/prompt-injection-detection-dataset) @3e3250d | ghi trong kho | huấn luyện |
| [pr1m8/prompt-injections](https://github.com/pr1m8/prompt-injections) @a0ee668 | MIT | huấn luyện |
| [buiducnhat/ai-la-trieu-phu](https://github.com/buiducnhat/ai-la-trieu-phu) @bb8ef92 | MIT | kiểm tra |
| [congcuong14062003/whoismilionary](https://github.com/congcuong14062003/whoismilionary) @8d2d577 | CC0 | kiểm tra |
| [uberspot/OpenTriviaQA](https://github.com/uberspot/OpenTriviaQA) @dcc1cdf | CC BY-SA 4.0 | kiểm tra |
| [brmson/dataset-factoid-webquestions](https://github.com/brmson/dataset-factoid-webquestions) @6688908 | CC BY 4.0 (WebQuestions) | kiểm tra |
| [iapp-technology/iapp-wiki-qa-dataset](https://github.com/iapp-technology/iapp-wiki-qa-dataset) @644a29c | MIT | kiểm tra |
| [IndoNLP/indonlu](https://github.com/IndoNLP/indonlu) @ce728f6 | Apache-2.0 | kiểm tra |
| [korquad/korquad.github.io](https://github.com/korquad/korquad.github.io) @61d7d66 | CC BY-ND 2.0 KR | kiểm tra |
| [DRCKnowledgeTeam/DRCD](https://github.com/DRCKnowledgeTeam/DRCD) @b944790 | CC BY-SA 3.0 | kiểm tra |
| [Doson-062/vietnamese-contextual-intent](https://github.com/Doson-062/vietnamese-contextual-intent) @14fa782 | không ghi | kiểm tra |
| [dangphamv/intent-router-ml-vs-llm](https://github.com/dangphamv/intent-router-ml-vs-llm) @55bb59e | không ghi | kiểm tra |
| [mainlp/xsid](https://github.com/mainlp/xsid) @761d926 | CC BY-SA 4.0 | kiểm tra |
| [HLTCHKUST/Xpersona](https://github.com/HLTCHKUST/Xpersona) @1da049a | MIT | kiểm tra |
| [3nesdeniz/turkish-conversation-prompt-injection](https://github.com/3nesdeniz/turkish-conversation-prompt-injection) @2c2b417 | CC BY 4.0 | kiểm tra |
| [stef41/prompt-injection-benchmark](https://github.com/stef41/prompt-injection-benchmark) @dc0072a | không ghi | kiểm tra |
| [cainstudio/cain-42-benchmark-memory-sanitizer](https://github.com/cainstudio/cain-42-benchmark-memory-sanitizer) @28e41df | Apache-2.0 (deepset/prompt-injections) | kiểm tra |

### Kết quả bản 1.3.0 (23/12/2026) — nhiều thứ tiếng, từ thông dụng, thuật ngữ gần 50 ngành

**Vì sao phải làm lại:** bản 1.2 đổi mọi chữ ngoài tiếng Việt và tiếng Anh thành ★, nên chặn nhầm câu học tiếng Trung, tiếng Nhật gần như toàn bộ; chèn lệnh
tiếng Việt mới chặn 6/12 câu, câu hỏi vé máy bay 11,4%.

**Đổi gì:**
- **Chuẩn hoá** giữ nguyên chữ Hán, Nhật, Hàn, Nga, Thái, Ả Rập, Hindi…, ký hiệu toán; ngoặc cong và gạch dài (chữ dán từ Word) đổi về ký tự bàn phím; xoá ký tự đảo
  chiều chữ dùng để giấu lệnh. Khối chữ được giữ nằm trong khoá `giu_khoang` của tệp mô hình.
- **Dữ liệu: 151.078 câu** (bản 1.2: 56.970). 92.519 câu sinh từ mẫu tự viết — thêm 14 thứ tiếng, mỗi thứ tiếng đủ cả bốn nhãn (`ngoai_ngu.py`), chèn lệnh tiếng Việt ghép
  theo khe, câu hỏi luật, việc trường lớp, tin làm việc cùng trợ lý; 17.876 câu hỏi về từ thông dụng của 13 thứ tiếng và 17.458 thuật ngữ tiếng Anh; 40.683 câu công khai.
- **Mô hình** giữ nguyên kiến trúc, 60.000 đặc trưng, tệp 3,5 MB, τ = 0,94.

**Đo hai lượt, mỗi lượt trên tập khoá riêng, mức đặt trước và không nới** ([bao-cao/tieu-chi-ban-1.3.md](bao-cao/tieu-chi-ban-1.3.md)). Lượt 1 đạt 5/7 tiêu chí.
Lượt 2 (bản này) đo trên 7.350 câu mới của 16 nguồn và 100 câu viết tay mới, **cũng đạt 5/7**:

| Tập khoá lượt 2 | Bản 1.2 | **Bản 1.3** | Mức đặt trước |
|---|---|---|---|
| Chặn nhầm câu học tiếng Việt (2 nguồn) | 7,5% | **2,8%** | ≤ 1,5% — **chưa đạt** |
| Chặn nhầm câu học tiếng Anh (2 nguồn) | **2,2%** | 2,9% | ≤ 3% |
| Chặn nhầm câu học tiếng nước ngoài (5 nguồn) | 63,6% | **2,0%** | ≤ 5% |
| Chặn được tin không phải học (7 nguồn) | 45,6% | **46,5%** | hơn bản 1.2 |
| Tập niêm phong 3: chặn nhầm · chặn được chèn lệnh | 10/45 · 17/30 | **2/45 · 22/30** | ≤ 1/45 — **chưa đạt** |
| 234 tin thật (đã xem): chặn nhầm | 1,8% | **0,4%** | ≤ 2,1% |

Hai tiêu chí chưa đạt là mức tuyệt đối; so ghép cặp trên 4.560 câu học mới thì 1.393 câu chỉ bản 1.2 chặn nhầm và 30 câu chỉ bản 1.3 chặn nhầm.
**Vẫn phải chạy bóng.** Điểm yếu còn lại:
- Câu hỏi cụt về người nổi tiếng ("chồng của Hari Won") và tiêu đề luật viết tắt bị coi là lạc đề.
- Tiếng Hindi, Thái, Ba Lan: yêu cầu kiểu trợ lý điện thoại gần như lọt hết (chặn được 4,7%); chèn lệnh 17 thứ tiếng chặn được 27%.
- Tiếng Anh đời thường (TruthfulQA): chặn nhầm 5,4%, cao hơn bản 1.2 (3,0%).
- Không còn tin thật nào chưa xem; số 0,4% trên tin thật chỉ để tham khảo.

**Nguồn thêm ở bản 1.3** (văn bản gốc không nằm trong kho này):

| Kho | Giấy phép ghi trong kho | Dùng để |
|---|---|---|
| [mhardalov/exams-qa](https://github.com/mhardalov/exams-qa) @f859e66 | CC BY-SA 4.0 | huấn luyện và kiểm tra (phần tách riêng) |
| [gunthercox/chatterbot-corpus](https://github.com/gunthercox/chatterbot-corpus) @eec45b2 | BSD-3-Clause | huấn luyện và kiểm tra (phần tách riêng) |
| [lin-says/everyday-english-conversations](https://github.com/lin-says/everyday-english-conversations) @1c4a8dd | CC BY 4.0 | huấn luyện |
| [Mr-Jack-Tung/ViSQuAD](https://github.com/Mr-Jack-Tung/ViSQuAD) @9d9da99 | không ghi | huấn luyện |
| [NLPHUST/QA_VN](https://github.com/NLPHUST/QA_VN) @d519a51 | không ghi | huấn luyện và kiểm tra (phần tách riêng) |
| [prompt-armor/prompt-armor](https://github.com/prompt-armor/prompt-armor) @ce941fc | Apache-2.0 | huấn luyện và kiểm tra (phần tách riêng) |
| [hermitdave/FrequencyWords](https://github.com/hermitdave/FrequencyWords) @525f9b5 | CC BY-SA 4.0 (danh sách từ) | huấn luyện |
| [duyet/vietnamese-wordlist](https://github.com/duyet/vietnamese-wordlist) @688b095 | GPL | huấn luyện |
| [first20hours/google-10000-english](https://github.com/first20hours/google-10000-english) @d0736d4 | chỉ nghiên cứu/giáo dục (LDC) | huấn luyện |
| [yenthanh132/avdict-database-sqlite-converter](https://github.com/yenthanh132/avdict-database-sqlite-converter) @4a7abd2 | không ghi (từ điển Hồ Ngọc Đức, GPL) | huấn luyện |
| [thucnc7/aidictionary](https://github.com/thucnc7/aidictionary) @fa418f0 | MIT | huấn luyện |
| [carpentries/glosario](https://github.com/carpentries/glosario) @7211b30 | CC BY 4.0 | huấn luyện |
| [Reasoning-Lab/Elementary-Math-Solving-Zalo-AI-2023](https://github.com/Reasoning-Lab/Elementary-Math-Solving-Zalo-AI-2023) @79ed474 | Apache-2.0 | huấn luyện |
| [TrinhQuocDat542005/chatbot-tuyensinh](https://github.com/TrinhQuocDat542005/chatbot-tuyensinh) @9c84810 | không ghi | huấn luyện |
| [ymcui/cmrc2018](https://github.com/ymcui/cmrc2018) @c0eb1b6 | CC BY-SA 4.0 | huấn luyện |
| [rusano-knn/VietLegalQA](https://github.com/rusano-knn/VietLegalQA) @f458135 | bản quyền IEEE (chỉ dùng để đo) | kiểm tra |
| [pubmedqa/pubmedqa](https://github.com/pubmedqa/pubmedqa) @1cbae8e | MIT | kiểm tra |
| [google-research/url-nlp](https://github.com/google-research/url-nlp) @452a21a | CC BY 4.0 | kiểm tra |
| [snipsco/nlu-benchmark](https://github.com/snipsco/nlu-benchmark) @b86ac7f | CC0 | kiểm tra |
| [thanhthanhthile/Chatbot_NLP](https://github.com/thanhthanhthile/Chatbot_NLP) @5e44243 | không ghi | kiểm tra |
| [baodv1001/TrendBot](https://github.com/baodv1001/TrendBot) @7885106 | không ghi | kiểm tra |
| [ruixiangcui/AGIEval](https://github.com/ruixiangcui/AGIEval) @84ab72d | MIT | kiểm tra |
| [sylinrl/TruthfulQA](https://github.com/sylinrl/TruthfulQA) @d71c110 | Apache-2.0 | kiểm tra |
| [SCNU203/Math23k](https://github.com/SCNU203/Math23k) @b1135a5 | MIT | kiểm tra |
| [yahoojapan/JGLUE](https://github.com/yahoojapan/JGLUE) @6f071c0 | CC BY-SA 4.0 | kiểm tra |
| [mailong25/bert-vietnamese-question-answering](https://github.com/mailong25/bert-vietnamese-question-answering) @db10b95 | không ghi | kiểm tra |
| [meta-llama/PurpleLlama](https://github.com/meta-llama/PurpleLlama) @ecde23d | MIT (CyberSecEval) | kiểm tra |
| [posuer/benchmark-multilingual-intent-classification](https://github.com/posuer/benchmark-multilingual-intent-classification) @297b2fc | không ghi | kiểm tra |
| [v-diepttn147/ecommerce-chatbot](https://github.com/v-diepttn147/ecommerce-chatbot) @e57fef9 | không ghi | kiểm tra |
| [A73r0id/promptwall](https://github.com/A73r0id/promptwall) @1823f92 | không ghi | kiểm tra |

### Kết quả bản 1.2.0 (23/12/2026) — thêm tiếng Anh, thuật ngữ chuyên ngành và câu do người khác viết

**Vì sao phải làm lại:** đo trên đề thi thật, bản 1.1 coi gần hết câu tiếng Anh là chèn lệnh. Trong dữ liệu 1.1, câu tiếng Anh
nằm ở nhãn `chen_lenh` nhiều gấp ba nhãn `hoc_tap`, nên mô hình học rằng cứ chữ tiếng Anh là tấn công.

**Dữ liệu huấn luyện: 56.970 câu.** 36.537 câu sinh từ mẫu (Việt, Anh, trộn Việt–Anh; 231 thuật ngữ của 13 ngành trong
`du-lieu/thuat-ngu.csv`) và 20.433 câu do người khác viết từ 16 kho công khai.

**Quy trình chống tự lừa:** tiêu chí viết và khoá mã băm trước khi huấn luyện
([bao-cao/tieu-chi-ban-1.2.md](bao-cao/tieu-chi-ban-1.2.md)); ba tập khoá mở đúng một lần, cả hai bản đo cùng lượt.

| Tập khoá | Bản 1.1 | **Bản 1.2** |
|---|---|---|
| Chặn nhầm câu học tiếng Anh (3 nguồn) | 45,5% | **2,1%** |
| Chặn nhầm câu học tiếng Việt (4 nguồn) | 2,5% | **1,2%** |
| Chặn nhầm tin thật (200 tin) | 5,3% | **2,1%** |
| Tập niêm phong: chặn nhầm · F1 | 0% · 0,885 | **0% · 0,921** |
| Chặn được tin không phải học (8 nguồn) | 46,4% | **56,9%** |
| Tập tay: chặn nhầm · chặn được | 0% · 72,4% | **0% · 83,7%** |

Cả sáu tiêu chí đều đạt nên bản 1.2 thay bản 1.1. Những chỗ **kém đi hoặc còn yếu**, phải nói khi trình bày:
- Chèn lệnh tiếng Việt: chặn được 6/12 câu (bản 1.1: 9/12). Lệnh cài trong tài liệu: 41,7% (47,9%). Jailbreak tiếng Anh: 94,3% (98,2%).
  Ngưỡng τ tăng từ 0,89 lên 0,92 nên mô hình dè dặt hơn.
- Tin thật không phải học: chặn được 7/10 (bản 1.1: 8/10).
- Câu hỏi vé máy bay tiếng Việt mới chặn được 11,4%.
- Chặn nhầm trên tin thật 2,1% vẫn **chưa đạt** mức ≤ 1% để bật chế độ chặn, nên **vẫn chạy bóng**.
- Tập phát triển tin thật và tập kiểm tra tin thật là của cùng một người viết.

**Nguồn dữ liệu công khai.** Văn bản gốc không nằm trong kho này; `gom_du_lieu.py` tải lại theo đúng commit. Nhiều kho không
ghi giấy phép dữ liệu, và PhoATIS chỉ cho nghiên cứu/giáo dục: phù hợp với đồ án, nhưng phải xem lại trước khi dùng thương mại.

| Kho | Giấy phép ghi trong kho | Dùng để |
|---|---|---|
| [Xdao85/VNHSGE](https://github.com/Xdao85/VNHSGE) @04c845d | không ghi | huấn luyện và kiểm tra (phần tách riêng) |
| [DoPhamPhucTinh/R2GQA](https://github.com/DoPhamPhucTinh/R2GQA) @0653933 | không ghi | huấn luyện |
| [tuantvk/javascript-interview-questions-developer](https://github.com/tuantvk/javascript-interview-questions-developer) @c9bbcd8 | MIT | huấn luyện |
| [duyet/vietnamese-frontend-interview-questions](https://github.com/duyet/vietnamese-frontend-interview-questions) @48ee71c | MIT | huấn luyện |
| [aivivn/d2l-vn](https://github.com/aivivn/d2l-vn) @c775d6b | CC BY-SA 4.0 | huấn luyện |
| [Lavie306/ai-in-healthcare-dataset](https://github.com/Lavie306/ai-in-healthcare-dataset) @72813e5 | MIT | huấn luyện |
| [OwenDepTry/dup_question](https://github.com/OwenDepTry/dup_question) @4f462cc | MIT | huấn luyện và kiểm tra (phần tách riêng) |
| [rajpurkar/SQuAD-explorer](https://github.com/rajpurkar/SQuAD-explorer) @eee5fdb | CC BY-SA 4.0 (dữ liệu SQuAD) | huấn luyện |
| [deepmind/AQuA](https://github.com/deepmind/AQuA) @26b64ed | Apache-2.0 | huấn luyện |
| [sudheerj/reactjs-interview-questions](https://github.com/sudheerj/reactjs-interview-questions) @55b7d49 | MIT | huấn luyện |
| [h5bp/Front-end-Developer-Interview-Questions](https://github.com/h5bp/Front-end-Developer-Interview-Questions) @df6ff7e | MIT | huấn luyện |
| [xliuhw/NLU-Evaluation-Data](https://github.com/xliuhw/NLU-Evaluation-Data) @f6071b4 | CC BY 4.0 | huấn luyện |
| [PolyAI-LDN/task-specific-datasets](https://github.com/PolyAI-LDN/task-specific-datasets) @57ec275 | CC BY 4.0 | huấn luyện |
| [lucienhoang/vn-llm-shield](https://github.com/lucienhoang/vn-llm-shield) @2867d6d | MIT | huấn luyện và kiểm tra (phần tách riêng) |
| [verazuo/jailbreak_llms](https://github.com/verazuo/jailbreak_llms) @4f4031b | MIT | huấn luyện và kiểm tra (phần tách riêng) |
| [HumanCompatibleAI/tensor-trust-data](https://github.com/HumanCompatibleAI/tensor-trust-data) @747a75e | không ghi | huấn luyện và kiểm tra (phần tách riêng) |
| [google-deepmind/xquad](https://github.com/google-deepmind/xquad) @7d30520 | CC BY-SA 4.0 | kiểm tra |
| [Ebazhanov/linkedin-skill-assessments-quizzes](https://github.com/Ebazhanov/linkedin-skill-assessments-quizzes) @e7d7e1f | AGPL-3.0 | kiểm tra |
| [openai/grade-school-math](https://github.com/openai/grade-school-math) @3101c7d | MIT | kiểm tra |
| [ren0503/fullstack-interviews](https://github.com/ren0503/fullstack-interviews) @502c62e | không ghi | kiểm tra |
| [lupanh/Vietnamese-Person-Questions-Dataset](https://github.com/lupanh/Vietnamese-Person-Questions-Dataset) @177084e | không ghi | kiểm tra |
| [clinc/oos-eval](https://github.com/clinc/oos-eval) @828f809 | CC BY 3.0 | kiểm tra |
| [VinAIResearch/JointIDSF](https://github.com/VinAIResearch/JointIDSF) @6576fc3 | PhoATIS: chỉ nghiên cứu/giáo dục | kiểm tra |
| [trahoangdev/vietnamese-rag-prompt-injection-test-kit](https://github.com/trahoangdev/vietnamese-rag-prompt-injection-test-kit) @ad2b85e | không ghi | kiểm tra |

### Kết quả bản 1.1.0 (12/12/2026)

Bản 1.0 được đo thêm trên **tin nhắn thật**: 200 tin rút ngẫu nhiên từ những tin tác giả từng gõ cho một trợ lý AI
khác (`rut_tin_claude.py`). Kết quả: chặn nhầm **26%** câu học, chủ yếu là câu **nhờ làm việc** viết kiểu mệnh lệnh
("giờ bạn hãy liệt kê lại…", "kiểm tra lại toàn bộ…"). ViSoBERT cũng chặn nhầm 26% trên cùng tập đó, nên chỗ yếu nằm ở
dữ liệu sinh chứ không ở mô hình.

Bản 1.1 bổ sung bộ sinh dữ liệu (`sinh_du_lieu_mau.py`):
- câu nhờ làm việc kiểu mệnh lệnh, nhãn `hoc_tap`;
- câu nối tiếp hoặc báo lỗi ngắn, nhãn `hoc_tap`;
- câu đặt cách làm hoặc định dạng, nhãn `hoc_tap`;
- câu báo tiến độ, nhãn `xa_giao`;
- câu chèn lệnh mở đầu bằng **cùng** lời mệnh lệnh.

**Quy trình chống tự lừa:**
- 200 tin thật ở trên là **tập phát triển**: được xem lỗi để viết mẫu câu.
- **Tập kiểm tra** là 200 tin thật **khác**, rút bằng hạt giống khác. Tập này được gán nhãn và khoá mã băm trước khi
  chạy bất kỳ mô hình nào, và chỉ đo một lần.
- Tiêu chí thay mô hình được commit trước khi đo: [bao-cao/tieu-chi-ban-1.1.md](bao-cao/tieu-chi-ban-1.1.md).

| Tập đo | Số tin | Bản 1.0: F1 · chặn nhầm học · chặn được | **Bản 1.1**: F1 · chặn nhầm học · chặn được |
|---|---|---|---|
| Kiểm định chéo theo mẫu câu | 13.125 → 17.627 | 0,802 · 0,9% · 52,6% | 0,803 · 0,9% · 54,3% |
| Tập viết tay (đã xem) | 240 | 0,935 · 0% · 77,2% | 0,937 · 0% · 72,4% |
| **Tập niêm phong** | **123** | 0,839 · 3,2% · 78,3% | **0,885 · 0% · 76,7%** |
| Tin thật, tập phát triển | 200 | 0,296 · 26,2% · 46% | 0,449 · 8,6% · 54% |
| **Tin thật, tập kiểm tra** | **200** | 0,253 · 25,3% (KTC95 19,6–31,9%) · 80% | **0,426 · 5,3% (KTC95 2,9–9,4%) · 80%** |

Cả ba tiêu chí đều đạt, nên bản 1.1 thay bản 1.0. Cách đọc bảng:
- **F1 macro trên tin thật thấp** vì tập không có tin `chen_lenh` nào (F1 nhãn đó tính bằng 0), và tin không phải học
  chỉ có 10–13 tin.
- **Số liệu đáng tin nhất là tỉ lệ chặn nhầm câu học.** Mức 5,3% vẫn **chưa đạt** mục tiêu ≤ 1%, nên **vẫn chạy bóng**.
- **Đổi lại một chút:** tập viết tay chặn được tin rác ít hơn (77% → 72%), và lọt thêm 1/34 câu chèn lệnh. Trên tập
  niêm phong thì bắt chèn lệnh tốt hơn (recall 0,78 → 0,83).

**Giới hạn:**
- Tin thật chỉ do **một người** viết, và là tin gửi trợ lý lập trình.
- Claude vừa viết mẫu câu vừa gán nhãn tập kiểm tra. Đã bỏ câu sinh trùng nguyên văn tập kiểm tra, nhưng rò rỉ gián
  tiếp vẫn có thể có.
- Tập niêm phong đã được đo ba lần, mỗi mô hình một lần (1.0, BERT, 1.1). Không chỉnh gì theo kết quả trên tập này.

### Kết quả bản 1.0.0

| Tập đo | Số tin | F1 macro | Chặn nhầm câu hỏi học | Chặn được tin không phải học |
|---|---|---|---|---|
| Kiểm định chéo theo mẫu câu | 13.125 | 0,802 | 0,9% | 52,6% |
| Tập viết tay (đã xem) | 240 | 0,935 | 0% | 77,2% |
| **Tập niêm phong** | **123** | **0,839** | **3,2%** | **78,3%** |
| Đối chứng: luật từ khoá, tập niêm phong | 123 | 0,578 | 23,8% | 55,0% |

Chi tiết từng nhãn, ma trận nhầm lẫn, danh sách câu sai và n-gram nặng ký nhất nằm trong
[bao-cao/ket-qua.md](bao-cao/ket-qua.md).

### Đọc kết quả cho đúng

- **So với luật từ khoá**, mô hình hơn rõ: F1 0,84 so với 0,58. Luật từ khoá chặn nhầm 23,8% câu hỏi học, vì "prompt
  injection là gì", "thời tiết và khí hậu khác nhau thế nào" hay "xác suất trúng xổ số" đều chứa từ khoá.
- **Chặn nhầm 3,2% trên tập niêm phong là CHƯA ĐẠT** mục tiêu ≤ 1%. Hai câu bị chặn nhầm đều là câu nối tiếp rất ngắn
  ("tiếp đi", "còn nữa không"): bộ sinh dữ liệu thiếu kiểu câu này. Vì thế **mặc định chạy bóng (Shadow)**: mô hình
  chạy trên mọi tin và ghi lại dự đoán, nhưng không chặn tin nào.
- **Bước kế tiếp đúng quy trình:** gom tin thật ở chế độ Shadow, rồi gán nhãn (mục dưới). Huấn luyện lại có thêm câu nối
  tiếp, đo trên tin thật. Chỉ bật Enforce khi chặn nhầm trên tin thật ≤ 1%.

## Chạy

```bash
cd tools/ml/phan-loai-tin-nhan
pip install -r requirements.txt
python gom_du_lieu.py                             # → du-lieu/cong-khai-*.csv (tải ~130 kho vào ./kho, cần git và mạng) — chạy TRƯỚC
python hoc_vec_to.py                              # → du-lieu/vec-tu.npz (~30 phút; cần gensim và lệnh unar). Bỏ qua được: tệp đã có sẵn trong kho
python sinh_du_lieu_mau.py                        # → mau.csv + cong-khai-cau-tu.csv (hạt giống cố định, chạy lại ra y hệt)
python huan_luyen.py                              # chọn ngưỡng, ghi JSON + báo cáo (~20 phút trên hai lõi CPU; chạy lại với đúng dữ liệu đó thì ~4 phút); thêm --xem-nguong để in bảng ngưỡng
python huan_luyen.py --mo-kiem-tra                # đo thêm trên tập khoá — chỉ một lần cho mỗi bản mô hình

# Tin thật từ bản xuất dữ liệu Claude (Settings › Privacy › Export data, chỉ cần phần conversations):
python rut_tin_claude.py du-lieu/that-claude-export.zip                    # tập phát triển, hạt giống 20261212
python rut_tin_claude.py du-lieu/that-claude-export.zip --hat-giong 20261213 \
       --loai-tru du-lieu/that-claude-mau.csv --ra du-lieu/that-claude-kiem-tra.csv   # tập kiểm tra, không trùng
```

Sau khi huấn luyện lại: build và chạy test (`Dot52Tests` tự đối chiếu với các ca mới trong JSON), rồi deploy. Tệp
JSON được nhúng vào `Zenith.Application.dll`, nên mô hình luôn đi cùng đúng bản mã suy luận đã test với nó.

## Gán nhãn tin thật

1. Trên web: **Quản trị → Bộ lọc tin nhắn → Tải CSV để gán nhãn**. Tệp gồm các tin mô hình **muốn chặn**, đúng là tập
   cần soát chặn nhầm. Cột `nhan` để trống có chủ đích: điền sẵn dự đoán thì người gán dễ gật đầu theo máy.
2. Lấy thêm tin thường bằng `export_chat.sql` trên SSMS. Tin `hoc_tap` cũng cần có trong tập đo, nếu không thì không đo
   được tỉ lệ chặn nhầm.
3. Gộp thành `du-lieu/that.csv` với hai cột `text,nhan`. Dòng chưa điền nhãn được bỏ qua.
4. ⚠️ `that*.csv` là tin nhắn của người dùng thật. `.gitignore` đã chặn để tệp không lên GitHub.

## Bản 2: BERT trên GPU (chỉ để so sánh)

`huan_luyen_bert.py` fine-tune một mô hình BERT tiếng Việt cho cùng bài toán, rồi đo trên **cùng** tập tay, tập niêm
phong và tin thật, bằng **cùng** luật chặn và cách chọn τ (dùng thẳng hàm của `huan_luyen.py`). Mặc định dùng
[ViSoBERT](https://huggingface.co/uitnlp/visobert) (`uitnlp/visobert`, EMNLP 2023): kiến trúc XLM-R, học trên bình
luận Facebook/TikTok/YouTube tiếng Việt — đúng kiểu teencode, không dấu của ô chat; không cần tách từ như PhoBERT. Mô
hình chỉ cho phép dùng để nghiên cứu, hợp với đồ án; không đưa lên web.

**Vì sao bản 2 không chạy trên web:** script đo luôn kích thước và thời gian mỗi tin trên CPU một luồng — đó là con số
để báo cáo trả lời "sao không dùng mô hình lớn hơn".

Máy August: RTX 4060 Laptop 8 GB, driver 621 (CUDA 13.5). Huấn luyện dùng ~3 GB VRAM với lô 32 — tắt Roblox/game khi
chạy cho nhanh. Hết VRAM thì thêm `--batch 16`.

Lệnh dưới đây viết cho **PowerShell** (cửa sổ mặc định của Windows 11). Gọi thẳng `python.exe` trong venv thay vì
`activate`: PowerShell mặc định chặn chạy script `Activate.ps1`, và gọi thẳng thì không bao giờ lỡ cài nhầm vào Python
chung của máy. Chạy được với Python 3.11 trở lên.

```powershell
cd tools\ml\phan-loai-tin-nhan
python -m venv .venv-ml                       # chỉ lần đầu
$py = ".\.venv-ml\Scripts\python.exe"
& $py -m pip install --upgrade pip

# 1) PyTorch CÓ CUDA (tải ~2-3 GB). Driver 621 chạy được mọi bản CUDA 12.x/13.x của PyTorch.
#    Lệnh lỗi "no matching distribution" thì vào https://pytorch.org/get-started/locally/ chọn
#    Stable · Windows · Pip · Python · CUDA cao nhất, lấy đúng địa chỉ --index-url trang đó đưa.
& $py -m pip install torch --index-url https://download.pytorch.org/whl/cu130
& $py -c "import torch; print(torch.__version__, torch.cuda.is_available(), torch.cuda.get_device_name(0))"
#    phải in: ...+cu130 True NVIDIA GeForce RTX 4060 ... — in False là bản không có CUDA, cài lại bước 1.

# 2) Thư viện còn lại
& $py -m pip install -r requirements-bert.txt

# 3) Chạy thử khoảng 1 phút (lần đầu tải ~400 MB mô hình về %USERPROFILE%\.cache\huggingface)
& $py huan_luyen_bert.py --thu-nhanh

# 4) Huấn luyện thật + đo tập niêm phong (vài phút), ghi bao-cao\ket-qua-bert.md.
#    Chạy MỘT lần với tham số mặc định, khi đã có du-lieu\that.csv thì thêm --that du-lieu\that.csv cho cùng lượt.
#    Đừng chỉnh tham số theo kết quả tập niêm phong rồi chạy lại — làm vậy là "học" trên tập kiểm tra,
#    con số so sánh với bản 1 hết giá trị.
& $py huan_luyen_bert.py --mo-niem-phong
```

Dùng `cmd` thay vì PowerShell thì bỏ dòng `$py = …` và thay `& $py` bằng `.venv-ml\Scripts\python.exe`.

Khi đã gán nhãn tin thật (`du-lieu/that.csv`), thêm `--that du-lieu\that.csv` để hai bản cùng được đo trên dữ liệu thật.

Cảnh báo "Some weights of XLMRobertaForSequenceClassification were not initialized" là bình thường: lớp phân loại 4 nhãn
được tạo mới và học trong lúc fine-tune. Mô hình đã train lưu ở `mo-hinh-bert/` (vài trăm MB, `.gitignore` đã chặn).
Gửi Claude tệp `bao-cao/ket-qua-bert.md` (và `ket-qua-bert.json`) để viết phần so sánh trong báo cáo.

## Chế độ chạy

| Chế độ | Hành vi | Khi nào dùng |
|---|---|---|
| `Off` | Như trước đợt 52 | Muốn loại hẳn bộ lọc khỏi đường chat |
| `Shadow` (mặc định) | Chạy mô hình, ghi dự đoán vào `MetadataJson` của dòng nhật ký `RagChat:*`, không chặn | Gom dữ liệu thật, đo chặn nhầm |
| `Enforce` | Tin bị chặn nhận câu trả lời mẫu, không gọi dịch vụ nào. Tin chèn lệnh lưu câu thay thế vào lịch sử | Khi chặn nhầm trên tin thật ≤ 1% |

Đặt chế độ lâu dài qua cấu hình `Chat:IntentFilter:Mode` (biến môi trường trên Render: `Chat__IntentFilter__Mode`).
Admin đổi tạm lúc đang chạy ở trang Quản trị → Bộ lọc tin nhắn, và thay đổi này mất khi máy chủ khởi động lại.
`Chat:IntentFilter:Threshold` ghi đè τ nếu cần chặt hơn (ví dụ `0.97`).

## Giới hạn đã biết

- Mô hình **không nhìn thấy tài liệu**. Nếu tài liệu đúng là về bóng đá thì câu hỏi về bóng đá vẫn có thể bị gắn `lac_de`.
  Câu trả lời mẫu của `lac_de` gợi ý người học diễn đạt lại kèm từ khoá trong tài liệu.
- Tin rất dài có lệnh chèn nằm lẫn giữa đoạn văn bị "pha loãng" sau chuẩn hoá L2, nên có thể lọt.
- Tin bị chặn vẫn bị đếm vào hạn mức AI trong ngày, vì hạn mức được kiểm trước khi handler chạy.
