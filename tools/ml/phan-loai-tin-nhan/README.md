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
sinh_du_lieu_mau.py → du-lieu/mau.csv                 MessageIntentModel   (đọc JSON nhúng trong DLL,
huan_luyen.py ──────→ mo-hinh-y-dinh.json ──nhúng──→                        chuẩn hoá + n-gram + softmax)
                      (trọng số + bảng ký tự          ChatIntentGate       (Off / Shadow / Enforce,
                       + ca đối chiếu + số liệu)                            fail-open, câu trả lời mẫu)
                                                      SendMessage(Stream)CommandHandler — gọi cổng
                                                      TRƯỚC RagRetrievalService
```

- **Đặc trưng:** TF-IDF n-gram ký tự trong biên từ (`char_wb`) độ dài 1–4, tf log, chuẩn L2. N-gram ký tự chịu được
  tiếng Việt không dấu, teencode và lỗi gõ, đúng kiểu người dùng gõ vào ô chat.
- **Mô hình:** hồi quy logistic đa lớp (softmax), `class_weight = balanced`.
- **Luật chặn:** chặn khi `1 − p(hoc_tap) ≥ τ`. Nhãn chặn là nhãn có xác suất lớn nhất trong ba nhãn còn lại. τ được chọn
  là giá trị nhỏ nhất giữ tỉ lệ chặn nhầm câu hỏi học ≤ 1% trên kiểm định chéo.
- **Suy luận viết lại bằng C# thuần**, không gọi Python hay ONNX lúc chạy. Bộ nhớ chỉ ~3 MB.

  | Đo bằng `MessageIntentModel` bản Release | Kết quả |
  |---|---|
  | Nạp mô hình (một lần) | 54 ms |
  | Tin thường | 14 µs/tin |
  | Tin dài tối đa 4.000 ký tự | 0,83 ms/tin |

- **Khớp Python ↔ C#:** tệp mô hình mang sẵn 59 ca đối chiếu, trong đó có ca Unicode khó (dấu tổ hợp, ký tự vô hình,
  chữ toàn khổ, emoji). Test `Dot52Tests` đòi C# ra đúng chuỗi chuẩn hoá và xác suất lệch dưới 1e-9.

## Cách đánh giá (và vì sao làm vậy)

Dữ liệu sinh từ mẫu câu có một cái bẫy: mô hình học thuộc mẫu chứ không hiểu ý. Có ba lớp chống:

1. **Kiểm định chéo chia theo mẫu câu (GroupKFold):** mẫu câu ở phần kiểm định chưa từng xuất hiện lúc huấn luyện.
2. **Tập viết tay** (`du-lieu/tay_kiem_tra.csv`, 240 tin): viết riêng, không dùng mẫu nào của bộ sinh. Tập này **đã
   được xem** để bổ sung bộ sinh một lần, nên con số trên nó hơi lạc quan.
3. **Tập niêm phong** (`du-lieu/tay_niem_phong.csv`, 123 tin): viết xong **trước lần huấn luyện đầu tiên**, khoá bằng
   SHA-256 trong `huan_luyen.py` (sửa tệp là script dừng), và chỉ đo **một lần** ở cuối. Đây là con số khách quan nhất.

### Kết quả bản 1.1.0 (đang chạy trên web, 12/12/2026)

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
python sinh_du_lieu_mau.py                        # → du-lieu/mau.csv (hạt giống cố định, chạy lại ra y hệt)
python huan_luyen.py                              # chọn cấu hình, đo tập tay, ghi JSON + báo cáo (~25 giây CPU)
python huan_luyen.py --that du-lieu/that.csv      # đo thêm trên tin thật đã gán nhãn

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
