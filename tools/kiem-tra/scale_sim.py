# -*- coding: utf-8 -*-
# Mô phỏng BuildTrend sau khi thêm lọc theo THANG ĐO (đợt 17), để đối chiếu từng kỳ vọng
# trong WeaknessTrendTests trước khi tin vào test.
#
# Vì sao mô phỏng lại thay vì đọc test: test và mã do cùng một lượt sửa sinh ra, nên nếu hiểu
# sai luật thì cả hai cùng sai theo một hướng và vẫn "xanh". Dựng lại thuật toán từ mô tả rồi
# so số là cách duy nhất phát hiện chuyện đó.
RAW = 0
CURRENT = 2

def comparable(v):
    return v == CURRENT

def build_trend(snaps):
    """snaps: list (ngay, risk, {chude: diem}, scale) đã sắp tăng dần theo ngày."""
    out = {"points": [], "skipped": 0, "tracked": [], "improved": None,
           "improved_delta": 0.0, "declined": None, "declined_delta": 0.0}
    if not snaps:
        return out
    comp = [s for s in snaps if comparable(s[3])]

    # 🔧 (dot 18) Dem MOC (ngay), khong dem BAN GHI — mot ngay co the co 4-5 ban ghi.
    # Va mot ngay vua co anh cu vua co anh moi thi VAN hien tren bieu do, khong tinh la bi bo.
    def ngay(x):
        return x[0].date() if hasattr(x[0], "date") else x[0]
    ngay_con_hien = {ngay(s) for s in comp}
    ngay_bi_bo = {ngay(s) for s in snaps if not comparable(s[3])}
    out["skipped"] = len(ngay_bi_bo - ngay_con_hien)

    if not comp:
        return out
    # gộp mỗi ngày một điểm, lấy bản mới nhất trong ngày
    theo_ngay = {}
    for s in comp:
        d = s[0].date() if hasattr(s[0], "date") else s[0]
        if d not in theo_ngay or s[0] > theo_ngay[d][0]:
            theo_ngay[d] = s
    daily = [theo_ngay[k] for k in sorted(theo_ngay)]
    out["points"] = [{"date": s[0], "risk": s[1], "topics": s[2]} for s in daily]

    dem = {}
    for p in out["points"]:
        for t in p["topics"]:
            dem[t] = dem.get(t, 0) + 1
    out["tracked"] = [k for k, v in sorted(dem.items(), key=lambda kv: (-kv[1], kv[0])) if v >= 2]

    best = worst = 0.0
    for t in out["tracked"]:
        co = [p for p in out["points"] if t in p["topics"]]
        if len(co) < 2:
            continue
        delta = co[-1]["topics"][t] - co[0]["topics"][t]
        if delta > best:
            best, out["improved"] = delta, t
        if delta < worst:
            worst, out["declined"] = delta, t
    out["improved_delta"], out["declined_delta"] = round(best, 1), round(worst, 1)
    return out

def risk_delta(r):
    pts = r["points"]
    return pts[-1]["risk"] - pts[0]["risk"] if len(pts) >= 2 else 0

from datetime import datetime, timedelta
N1 = datetime(2026, 8, 1, 2, 0, 0)

def ok(ten, dieu_kien):
    print(("PASS " if dieu_kien else "FAIL ") + ten)

# ① Mốc thang cũ bị bỏ, mốc mới được giữ, và cú rơi giả không lọt vào
r = build_trend([
    (N1,                    90, {"SQL": 85}, RAW),
    (N1 + timedelta(1),     88, {"SQL": 83}, RAW),
    (N1 + timedelta(2),     40, {"SQL": 60}, CURRENT),
    (N1 + timedelta(3),     38, {"SQL": 62}, CURRENT),
])
ok("thang cu bi bo", len(r["points"]) == 2 and r["skipped"] == 2)
ok("khong co cu roi gia", risk_delta(r) == -2)

# ② Toàn bộ là thang cũ → không vẽ gì nhưng vẫn đếm
r = build_trend([(N1, 90, {}, RAW), (N1 + timedelta(1), 80, {}, RAW)])
ok("toan bo thang cu", len(r["points"]) == 0 and r["skipped"] == 2)

# ③ Thang đo tương lai cũng bị bỏ
r = build_trend([(N1, 50, {}, CURRENT + 1), (N1 + timedelta(1), 45, {}, CURRENT)])
ok("thang tuong lai bi bo", len(r["points"]) == 1 and r["skipped"] == 1)

# ④ Rỗng → không báo mốc bị bỏ
r = build_trend([])
ok("rong khong bao gi", r["skipped"] == 0)

# ⑤ Không hồi quy: toàn bộ cùng thang hiện tại thì hành vi y như trước đợt 17
r = build_trend([
    (N1,                80, {"SQL": 40}, CURRENT),
    (N1 + timedelta(1), 60, {"SQL": 70}, CURRENT),
])
ok("khong hoi quy", r["skipped"] == 0 and len(r["points"]) == 2
   and r["improved"] == "SQL" and r["improved_delta"] == 30)

# ⑥ Gộp ngày vẫn chạy sau khi lọc: hai bản ghi cùng ngày, lấy bản mới nhất
r = build_trend([
    (N1.replace(hour=2),  80, {"SQL": 40}, CURRENT),
    (N1.replace(hour=20), 55, {"SQL": 65}, CURRENT),
    (N1 + timedelta(1),   50, {"SQL": 70}, CURRENT),
])
ok("gop ngay van dung", len(r["points"]) == 2 and r["points"][0]["risk"] == 55)

# ⑧ (dot 18) NHIEU BAN GHI TRONG MOT NGAY chi tinh la MOT moc bi bo
r = build_trend([
    (N1.replace(hour=2),  90, {"SQL": 85}, RAW),
    (N1.replace(hour=9),  89, {"SQL": 84}, RAW),
    (N1.replace(hour=16), 88, {"SQL": 83}, RAW),
    (N1.replace(hour=22), 87, {"SQL": 82}, RAW),
    (N1 + timedelta(1),   40, {"SQL": 60}, CURRENT),
    (N1 + timedelta(2),   38, {"SQL": 62}, CURRENT),
])
ok("4 ban ghi cung ngay = 1 moc bi bo", r["skipped"] == 1)

# ⑨ (dot 18) NGAY CHUYEN GIAO: cung ngay co ca anh cu va anh moi -> ngay do VAN hien
r = build_trend([
    (N1.replace(hour=2),  90, {"SQL": 85}, RAW),
    (N1.replace(hour=20), 45, {"SQL": 61}, CURRENT),
    (N1 + timedelta(1),   38, {"SQL": 62}, CURRENT),
])
ok("ngay chuyen giao khong tinh la bi bo", r["skipped"] == 0 and len(r["points"]) == 2)

# ⑩ (dot 18) Nhieu ngay cu, moi ngay nhieu ban ghi
r = build_trend(
    [(N1 + timedelta(d), 90, {"SQL": 85}, RAW) for d in range(3) for _ in range(5)]
    + [(N1 + timedelta(10), 40, {"SQL": 60}, CURRENT),
       (N1 + timedelta(11), 38, {"SQL": 62}, CURRENT)]
)
ok("15 ban ghi tren 3 ngay = 3 moc bi bo", r["skipped"] == 3)

# ⑦ Mốc cũ nằm XEN GIỮA (khôi phục bản sao lưu cũ) — vẫn phải bỏ đúng mốc đó
r = build_trend([
    (N1,                40, {"SQL": 60}, CURRENT),
    (N1 + timedelta(1), 90, {"SQL": 85}, RAW),
    (N1 + timedelta(2), 38, {"SQL": 62}, CURRENT),
])
ok("moc cu xen giua", len(r["points"]) == 2 and r["skipped"] == 1 and risk_delta(r) == -2)
