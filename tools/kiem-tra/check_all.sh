#!/bin/bash
# ══════════════════════════════════════════════════════════════════════════════════════
# BỘ KIỂM NHANH — chạy TRƯỚC mỗi lần bàn giao
#
# Vì sao tồn tại: trong môi trường phát triển có trợ lý AI, `dotnet build` không phải lúc
# nào cũng chạy được (proxy chặn NuGet). Những script này bắt đúng các lớp lỗi mà mắt
# người hay bỏ sót khi đọc mã mà không biên dịch:
#   • dùng một kiểu mà thiếu using
#   • gọi hàm dựng sai số đối số
#   • gọi thành viên IUnitOfWork không tồn tại
#   • lỗi cú pháp JavaScript (cả file rời lẫn đoạn nhúng trong Razor)
#   • tệp test có [Fact] mà quên `using Xunit;`
#   • bẫy độ ưu tiên: `x % 3 switch {...}` bị hiểu thành `x % (3 switch {...})`
#   • thuộc tính onclick/onsubmit/onchange nội tuyến — từ đợt 17 bị CSP chặn, nút sẽ IM LẶNG
#     không phản ứng chứ không báo lỗi gì
#
# ⚠️ Danh sách grep -v bên dưới là những CẢNH BÁO GIẢ đã xác minh từng cái một.
# Thêm vào đó chỉ khi đã tự tay kiểm tra là giả, không thêm cho "sạch màn hình".
#
# Cách dùng:  bash tools/kiem-tra/check_all.sh
# ══════════════════════════════════════════════════════════════════════════════════════
cd "$(dirname "$0")/../.." || exit 1
S="$(cd "$(dirname "$0")" && pwd)"

# 🔧 (2026-10-21, đợt 26) 'Evidence' và 'MindMap' là CẢNH BÁO GIẢ đã kiểm tay: đó là tên ACTION
# (ChatController.Evidence, DocumentController.MindMap) trùng tên một lớp trong namespace chưa using —
# script đọc "Task<IActionResult> MindMap(" thành dùng kiểu MindMap. Trong thân hai action, lớp thật
# đều được gọi bằng tên đầy đủ (Zenith.Application.Features.…), nên không có mơ hồ khi biên dịch.
# 🔧 (đợt 29) Thêm 'Page' (SkyLayout.Page trùng tên thuộc tính DTO.Page — báo nhầm) và "new Block(" (record có
# tham số mặc định, công cụ đếm đối số không hiểu giá trị mặc định). Cả hai đã kiểm bằng dotnet build thật.
# 🔧 (2026-11-01, đợt 35) In "sạch" khi không còn dòng nào sau bộ lọc. Trước đây dòng "TONG n" của script vẫn in ra
# và đếm CẢ những mục đã lọc là báo nhầm — màn hình hiện "TONG 22" mà không có dòng lỗi nào, đọc như còn 22 lỗi.
ra=$(python3 $S/resolve_check.py . | grep -v "^TONG\|Result'\|StudyGuide'\|Outline'\|'Response\|Response'\|'Line'\|'Status'\|'Attempt'\|'Item'\|'Estimate'\|'User'\|'Evidence'\|'MindMap'\|'Page'")
echo "== phân giải tên"; [ -z "$ra" ] && echo "  sạch" || echo "$ra"
ra=$(python3 $S/ctor_check_m.py | grep -v "^TONG\|StreakSnapshot\|new Star(\|CourseCardVm\|new Trace(\|new ChunkTrace(\|new LeaderboardRow(\|new Block(")
echo "== hàm dựng"; [ -z "$ra" ] && echo "  sạch" || echo "$ra"
echo "== unit of work"; python3 $S/uow_check_m.py | tail -2
echo "== js tệp rời"; for f in Zenith.Web/wwwroot/js/*.js Zenith.Web/wwwroot/sw.js; do node --check $f || echo FAIL $f; done
# 🆕 (2026-12-22, đợt 56) Nút gọi AI phải hiện đúng lý do khi bị chặn hạn mức (chạy script thật của trang).
echo "== js: bị chặn hạn mức"; node tools/kiem-tra/hanmuc_js_test.mjs || echo "FAIL hanmuc_js_test"
echo "== js trong razor"; python3 $S/razor_js_check.py
echo "== xunit"; python3 $S/xunit_check.py
echo "== độ ưu tiên switch"; python3 $S/precedence_check.py
echo "== thuộc tính sự kiện nội tuyến (CSP)"; python3 $S/csp_check.py
# 🆕 (2026-09-29, đợt 20) Dùng biến cục bộ TRƯỚC điểm khai báo (CS0841). Lớp lỗi này lọt qua CẢ BA
# script phía trên và làm cả solution không biên dịch được — xem đầu decl_order_check.py.
echo "== dùng biến trước khai báo"; python3 $S/decl_order_check.py | tail -3
# 🆕 (2026-09-30, đợt 20) Biểu thức Razor ngầm bắt đầu bằng `new`/`typeof`/… (CS1526). Lọt qua TOÀN
# BỘ các script trên vì chúng chỉ đọc .cs, còn razor_js_check chỉ kiểm phần JavaScript trong .cshtml.
echo "== biểu thức Razor thiếu ngoặc"; python3 $S/razor_expr_check.py | tail -3
# 🆕 (2026-10-22, đợt 28) nút "?" (@Hint.Tip): cướp nhãn của ô nhập, nằm trong thuộc tính, nháy/ngoặc lệch.
echo "== nút \"?\" (Hint.Tip)"; python3 $S/hint_check.py | grep -v "^PASS tự thử" || echo "  ✗ hint_check.py báo lỗi"
# 🆕 (2026-10-26, đợt 30) Hệ giao diện một tệp: không !important, ngoặc cân, không nạp CSS cũ, lớp nào dùng cũng có kiểu.
echo "== giao diện (zenith-ui.css)"; python3 $S/css_check.py | grep "✗\|KẾT QUẢ" ; [ "${PIPESTATUS[0]}" -eq 0 ] || echo "  ✗ css_check.py báo lỗi"
# 🆕 (2026-10-07, đợt 23) Khối `@{ }` lồng trong khối mã Razor (RZ1010) — lớp lỗi làm cả dự án không
# biên dịch được mà các script trên không thấy. Chạy tự thử trước: canh gác mà không bắt nổi ca hỏng
# cố ý của chính nó thì con số 0 bên dưới không có nghĩa gì.
echo "== @{ lồng trong khối mã Razor"; python3 $S/razor_ctx_check.py --tu-thu | grep -v '^PASS'; python3 $S/razor_ctx_check.py | tail -3
# 🆕 (2026-10-07, đợt 23) Biến mẫu (`is int x`) nối bằng && / || với một phép so sánh trên ViewBag (CS0165)
# — từng vế hợp lệ, ghép lại thì không biên dịch được. Xem đầu dynamic_pattern_check.py.
echo "== biến mẫu + so sánh dynamic"; python3 $S/dynamic_pattern_check.py --tu-thu | grep -v '^PASS'; python3 $S/dynamic_pattern_check.py | tail -3

# 🆕 (2026-09-29, đợt 20) Mô phỏng thuật toán — CHỈ in ra dòng FAIL và tổng số.
#
# Vì sao gộp vào đây thay vì để chạy tay: các mô phỏng này là nơi DUY NHẤT kiểm được những tính
# chất mà không lỗi biên dịch nào bắt được — "thẻ dài có đủ thời gian gõ không", "đường tăng khó
# có dùng được trong một ván không", "bộ lọc AI có loại oan không". Đợt 20 để chúng ngoài
# check_all.sh và hậu quả là một lỗi thiết kế (cấp 5-8 không bao giờ tới được) sống qua cả vòng
# soi độc lập, chỉ lộ ra khi mô phỏng NỔ vì một phép đo phụ.
echo "== mô phỏng thuật toán"
# 🆕 (2026-10-04, đợt 22) phien_sim.py: quyết định làm mới access token + lịch Hangfire quy về giờ
# Việt Nam (đọc cron từ chính Program.cs). Xem đầu tệp đó.
# 🆕 (2026-10-07, đợt 23) Ba mô phỏng mới — xem đầu từng tệp:
#   eval_sim.py   độ đo của bộ đánh giá RAG (Recall/MRR/phân vị), chọn đoạn đặt câu hỏi
#   dongho_sim.py đồng hồ làm bài ở máy chủ trước một người cố tình phá, hạn mức AI theo ngày, chặn số câu
#   hoc_sim.py    ngưỡng PDF quét, "hôm nay học gì", nhảy tới đoạn ở màn chia đôi, hàng rào phạm vi khoá học
# 🆕 (2026-10-08, đợt 24)
#   de_sim.py     hệ thống ra đề: SplitMix64 đối chiếu vectơ công bố, trộn mã đề, rút theo ma trận, chấm,
#                 phân tích câu hỏi (p, D, KR-20 tính tay), luật ca thi, và dây nối biểu mẫu ↔ action
#   🆕 (2026-10-22, đợt 27) fsrs6_sim.py  bộ lập lịch FSRS-6: mọi tính chất trong FsrsSchedulerTests.cs, nâng
#                 bộ 19 tham số cũ, và (nếu đã `pip install fsrs==6.3.2`) đối chiếu công thức với py-fsrs
#   🆕 (đợt 27) audio_sim.py  đọc kết quả AI của Tổng quan âm thanh (vá JSON cụt, làm sạch lời đọc) và của
#                 Contextual Retrieval (lập lô, bỏ số đoạn bịa) — cùng vectơ với hai tệp test C#
for sim in $S/shooter_sim.py $S/scale_sim.py $S/ability_sim.py $S/upload_sim.py $S/exam_sim.py $S/prereq_sim.py $S/phien_sim.py $S/eval_sim.py $S/dongho_sim.py $S/hoc_sim.py $S/de_sim.py $S/fsrs6_sim.py $S/audio_sim.py $S/demo_check.py; do
    ten=$(basename "$sim")
    ra=$(python3 "$sim" 2>&1)
    # ⚠️ ĐỪNG đổi `ra=$(…)` thành `local ra=$(…)`: với `local`/`declare`/`export` đứng trước thì
    # $? là mã thoát của CHÍNH `local` (luôn 0), không phải của python3 — và canh gác lại chết im.
    # 🔧 XÉT MÃ THOÁT, không chỉ đếm dòng FAIL.
    #
    # Bản đầu của vòng lặp này chỉ đếm PASS/FAIL, và nó BÁO XANH cho một script nổ ở đoạn CUỐI —
    # vì lúc đó các dòng PASS đã in xong rồi. Tự thử trên ca hỏng cố ý mới lộ ra (luật 2.4 bước 2),
    # và đó đúng là "canh gác im lặng" mà bài học đợt 17 nói còn tệ hơn không có canh gác.
    ma=$?
    loi=$(echo "$ra" | grep -c '^FAIL')
    dat=$(echo "$ra" | grep -c '^PASS')
    if [ "$loi" -gt 0 ] || [ "$dat" -eq 0 ] || [ "$ma" -ne 0 ]; then
        echo "  ✗ $ten — $dat PASS / $loi FAIL / ma thoat $ma"
        echo "$ra" | grep '^FAIL' | sed 's/^/      /'
        # Mã thoát khác 0 nghĩa là script NỔ — in mấy dòng cuối để thấy ngoại lệ.
        [ "$ma" -ne 0 ] && echo "$ra" | tail -4 | sed 's/^/      /'
    else
        echo "  ✓ $ten — $dat PASS"
    fi
done
