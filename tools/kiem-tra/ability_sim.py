# -*- coding: utf-8 -*-
# Mô phỏng CỔNG AN TOÀN khi đưa năng lực θ ra màn hình (đợt 17), và kiểm luôn rằng ngưỡng sai
# số 0,7 tương ứng với một số câu hợp lý — con số đó viết trong chú thích, mà chú thích sai thì
# người sau tin nhầm.
import math

NGUONG_SAI_SO = 0.7

def probability(theta, b):
    """Rasch 1PL — cùng công thức ItemCalibration.Probability."""
    return 1.0 / (1.0 + math.exp(-(theta - b)))

def standard_error(theta, difficulties):
    """Giống AbilityEstimator.EstimateWithError: thông tin khởi tạo bằng 1 (tiên nghiệm N(0,1))."""
    info = 1.0
    for b in difficulties:
        p = probability(theta, b)
        info += p * (1.0 - p)
    return 1.0 / math.sqrt(info)

def reliable(is_confident, sai_so, tong_cau):
    return is_confident and sai_so < NGUONG_SAI_SO and tong_cau > 0

def note(predicted, adjusted, rel):
    if not rel:
        return None
    if abs(predicted - adjusted) < 12:
        return None
    return "de kho hon" if predicted > adjusted else "de de hon"

def ok(ten, dieu_kien):
    print(("PASS " if dieu_kien else "FAIL ") + ten)

# ── Ngưỡng 0,7 ứng với bao nhiêu câu? ────────────────────────────────────────
# Chú thích trong mã nói "khoảng năm câu có độ khó gần trình độ". Kiểm lại cho chắc.
se_theo_so_cau = [(n, standard_error(0.0, [0.0] * n)) for n in range(0, 10)]
dat = [n for n, se in se_theo_so_cau if se < NGUONG_SAI_SO]
ok("chua co cau nao -> sai so dung bang 1.0", abs(se_theo_so_cau[0][1] - 1.0) < 1e-9)
ok("nguong 0.7 can khoang 5 cau (chu thich noi vay)", dat and dat[0] == 5)
print("   sai so theo so cau:", [(n, round(se, 3)) for n, se in se_theo_so_cau])

# Câu quá dễ hoặc quá khó gần như không đóng góp thông tin — đó chính là lý do phải chặn bằng
# sai số chứ không phải bằng số câu.
se_de = standard_error(0.0, [4.0] * 30)
ok("30 cau qua de van khong du tin cay", se_de >= NGUONG_SAI_SO)
print("   sai so voi 30 cau b=+4:", round(se_de, 3))

# ── Cổng an toàn ─────────────────────────────────────────────────────────────
ok("chua lam cau nao -> khong hien", not reliable(False, 1.0, 0))
ok("du Wilson nhung sai so lon -> khong hien", not reliable(True, 0.85, 30))
ok("sai so nho nhung Wilson chua du -> khong hien", not reliable(False, 0.4, 3))
ok("du ca hai -> hien", reliable(True, 0.4, 20))
ok("sai so dung bang nguong -> khong hien (chat)", not reliable(True, NGUONG_SAI_SO, 20))

# ── Ghi chú so sánh ──────────────────────────────────────────────────────────
ok("chenh nho -> khong noi gi", note(62.0, 55.0, True) is None)
ok("de kho hon thi bao dung", note(75.0, 55.0, True) == "de kho hon")
ok("de de hon thi bao dung", note(45.0, 70.0, True) == "de de hon")
ok("khong tin cay thi khong bao gio noi", note(90.0, 20.0, False) is None)
ok("chenh dung 12 -> co noi", note(67.0, 55.0, True) == "de kho hon")
ok("chenh 11.9 -> khong noi", note(66.9, 55.0, True) is None)

# ── Ca thật: bài thích ứng kéo người giỏi về 70% ─────────────────────────────
# Người giỏi (θ=1,5) làm đề thích ứng nên toàn gặp câu khó quanh trình độ mình.
theta_gioi, do_kho_gap = 1.5, [1.3, 1.5, 1.7, 1.4, 1.6, 1.5, 1.5, 1.6]
du_doan_gioi = probability(theta_gioi, 0.0) * 100
ti_le_thuc_te = sum(probability(theta_gioi, b) for b in do_kho_gap) / len(do_kho_gap) * 100
ok("nguoi gioi: ti le dung quanh 50-60% nhung trinh do cao hon han",
   ti_le_thuc_te < 60 and du_doan_gioi > 80)
print("   nguoi gioi: ti le dung %.0f%% nhung du doan tren cau trung binh %.0f%%"
      % (ti_le_thuc_te, du_doan_gioi))
ok("va ghi chu phai bao 'de kho hon'", note(du_doan_gioi, ti_le_thuc_te, True) == "de kho hon")
