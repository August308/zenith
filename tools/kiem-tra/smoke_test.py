#!/usr/bin/env python3
# ══════════════════════════════════════════════════════════════════════════════════════════════════════════════════════
# 🆕 (2026-10-29, đợt 33) CHẠY THỬ BẢN ĐÃ ĐÓNG GÓI — mở thật các trang của Zenith đang chạy trong container.
#
# Vì sao tồn tại: build xanh + 1.800 test xanh chỉ chứng minh mã BIÊN DỊCH được và các luật thuần đúng. Nó không chứng minh
# được ba thứ chỉ lộ ra lúc CHẠY: (1) chuỗi migration dựng được cơ sở dữ liệu từ TRỐNG (đúng tình huống lần đầu lên Azure),
# (2) các truy vấn EF dịch được sang SQL thật, (3) các trang Razor không ném lỗi khi dữ liệu rỗng. CI (build-va-test.yml)
# dựng image Docker y như Render sẽ dựng, chạy nó cạnh một SQL Server trống, rồi gọi tệp này.
#
# Làm gì: chờ /healthz → mở trang công khai → ĐĂNG KÝ một tài khoản sinh viên (đi qua token chống CSRF thật) → mở từng
# trang chính → đăng nhập tài khoản Admin do AdminSeeder tạo → mở các trang quản trị. Bất kỳ trang nào trả 5xx (hoặc
# không mở được) ⇒ thoát mã 1, CI đỏ, Render không deploy (render.yaml đặt autoDeployTrigger: checksPass).
#
# Chỉ dùng thư viện chuẩn của Python. Tự quản cookie bằng tay: cookie đăng nhập mang cờ Secure (ngoài môi trường
# Development), mà ở đây gọi http://localhost — trình duyệt/cookiejar sẽ KHÔNG gửi lại cookie Secure qua http, nên phải
# tự ghép tiêu đề Cookie. Gửi kèm X-Forwarded-Proto: https để Zenith (Proxy:TrustCloudflareHeaders) coi như đang ở https.
#
# Cách dùng:  python3 tools/kiem-tra/smoke_test.py http://localhost:8080 [email-admin] [mật-khẩu-admin]
# ══════════════════════════════════════════════════════════════════════════════════════════════════════════════════════
import json
import os
import re
import sys
import time
import urllib.error
import urllib.parse
import urllib.request

GOC = (sys.argv[1] if len(sys.argv) > 1 else "http://localhost:8080").rstrip("/")
ADMIN_EMAIL = sys.argv[2] if len(sys.argv) > 2 else ""
ADMIN_MK = sys.argv[3] if len(sys.argv) > 3 else ""
# 🆕 (2026-12-16, đợt 54.2) Nhóm game/động lực bật hay tắt trên máy chủ đang kiểm. Mặc định TẮT, khớp mặc định của web
# (Features:Gamification) và khớp container CI (không đặt biến đó). Kiểm một máy chủ đã bật nhóm game thì chạy kèm
# biến môi trường ZENITH_NHOM_GAME=1.
NHOM_GAME = os.environ.get("ZENITH_NHOM_GAME", "").strip().lower() in ("1", "true", "on", "yes")
# 🆕 (2026-12-24, đợt 61) Nhóm mục phụ (Features:Extras), cùng cách làm: mặc định TẮT; kiểm máy chủ đã bật thì đặt ZENITH_MUC_PHU=1.
MUC_PHU = os.environ.get("ZENITH_MUC_PHU", "").strip().lower() in ("1", "true", "on", "yes")


class KhongDiTheo(urllib.request.HTTPRedirectHandler):
    """Không tự đi theo chuyển hướng: cần thấy 302 của đăng nhập và cookie nó đặt."""
    def redirect_request(self, *a, **k):
        return None


MO = urllib.request.build_opener(KhongDiTheo)


class Phien:
    def __init__(self):
        self.cookie = {}

    def goi(self, duong, du_lieu=None, cho_json=False):
        tieu_de = {"X-Forwarded-Proto": "https", "Accept": "application/json" if cho_json else "text/html"}
        if self.cookie:
            tieu_de["Cookie"] = "; ".join(f"{k}={v}" for k, v in self.cookie.items())
        than = urllib.parse.urlencode(du_lieu).encode() if du_lieu is not None else None
        if than is not None:
            tieu_de["Content-Type"] = "application/x-www-form-urlencoded"
        yc = urllib.request.Request(GOC + duong, data=than, headers=tieu_de, method="POST" if than is not None else "GET")
        try:
            ph = MO.open(yc, timeout=60)
            ma, tieu, noi = ph.status, ph.headers, ph.read().decode("utf-8", "replace")
        except urllib.error.HTTPError as e:
            ma, tieu, noi = e.code, e.headers, e.read().decode("utf-8", "replace")
        for dong in tieu.get_all("Set-Cookie") or []:
            ten, _, gt = dong.split(";", 1)[0].partition("=")
            if gt == "":
                self.cookie.pop(ten.strip(), None)   # cookie bị xoá (đăng xuất / hết phiên)
            else:
                self.cookie[ten.strip()] = gt
        return ma, tieu, noi


def token(html):
    m = re.search(r'name="__RequestVerificationToken"[^>]*value="([^"]+)"', html) \
        or re.search(r'value="([^"]+)"[^>]*name="__RequestVerificationToken"', html)
    return m.group(1) if m else None


LOI = []


def kiem(nhan, ma, chap_nhan=(200,)):
    dat = ma in chap_nhan
    print(f"  {'✓' if dat else '✗'} {ma}  {nhan}")
    if not dat:
        LOI.append(f"{nhan} → {ma}")


# ── 1. chờ tiến trình lên ───────────────────────────────────────────────────────────────────────────────────────────
print("== chờ /healthz")
for i in range(90):
    try:
        if urllib.request.urlopen(GOC + "/healthz", timeout=5).status == 200:
            print(f"  ✓ lên sau ~{i * 2} giây")
            break
    except Exception:
        pass
    time.sleep(2)
else:
    print("  ✗ /healthz không trả 200 sau 3 phút")
    sys.exit(1)

# ── 2. trang công khai ──────────────────────────────────────────────────────────────────────────────────────────────
print("== trang công khai")
an_danh = Phien()
for duong in ["/", "/auth/login", "/auth/register", "/auth/forgotpassword", "/Home/Privacy", "/khong-ton-tai-123"]:
    ma, _, _ = an_danh.goi(duong)
    kiem(duong, ma, (404,) if "khong-ton-tai" in duong else (200,))
ma, _, _ = an_danh.goi("/dashboard")
kiem("/dashboard khi chưa đăng nhập ⇒ chuyển về đăng nhập", ma, (302,))

# ── 3. đăng ký sinh viên ────────────────────────────────────────────────────────────────────────────────────────────
print("== đăng ký một tài khoản sinh viên")
sv = Phien()
ma, _, html = sv.goi("/auth/register")
tk = token(html)
if not tk:
    print("  ✗ trang đăng ký không có token chống CSRF")
    sys.exit(1)
email = f"ci-{int(time.time())}@example.com"
ma, tieu, html = sv.goi("/auth/register", {
    "__RequestVerificationToken": tk, "FullName": "Sinh Viên CI", "Email": email,
    "Password": "CiKiemThu123!", "ConfirmPassword": "CiKiemThu123!",
})
kiem(f"POST /auth/register ({email}) ⇒ 302", ma, (302,))
if ma != 302:
    print(html[:2000])
    sys.exit(1)

print("== các trang của sinh viên (dữ liệu trống)")
# 🔧 (2026-12-16, đợt 54.2) Bỏ /leaderboard, /wordshooter, /duel khỏi danh sách này: từ đợt 54 chúng thuộc nhóm game, tắt
# thì trả 404 CỐ Ý — danh sách cũ đòi 200 nên job docker của CI đỏ ở commit đợt 54 và Render không deploy. Ba trang
# được kiểm riêng ngay bên dưới, theo đúng trạng thái công tắc.
for duong in ["/dashboard", "/document", "/quiz", "/flashcard", "/flashcard/review", "/chat", "/analysis",
              "/profile", "/course", "/tutor/due",
              "/exam", "/support", "/token"]:
    ma, tieu, _ = sv.goi(duong)
    # 302 chấp nhận được với vài trang khi chưa có dữ liệu (ví dụ ôn thẻ khi chưa có thẻ ⇒ về danh sách thẻ),
    # miễn KHÔNG phải bị đá về trang đăng nhập.
    vi_tri = tieu.get("Location", "") if ma == 302 else ""
    if ma == 302 and "/auth/login" in vi_tri.lower():
        kiem(f"{duong} (bị đăng xuất?)", ma, ())
    else:
        kiem(duong + (f" → {vi_tri}" if vi_tri else ""), ma, (200, 302))
# 🆕 (2026-12-16, đợt 54.2) Nhóm game: tắt ⇒ cả ba trang phải 404 (kiểm luôn công tắc chạy đúng trong image Docker thật,
# thứ test tích hợp trên SQLite không chạm tới); bật ⇒ mở được như mọi trang khác.
print("== nhóm game/động lực (" + ("bật" if NHOM_GAME else "tắt, mặc định") + ")")
for duong in ["/leaderboard", "/wordshooter", "/duel"]:
    ma, _, _ = sv.goi(duong)
    kiem(duong + ("" if NHOM_GAME else " ⇒ 404 vì nhóm game tắt"), ma, (200, 302) if NHOM_GAME else (404,))
# 🆕 (2026-12-24, đợt 61) Mục phụ: tắt ⇒ 404; /tutor/due (kiểm lại điểm yếu) KHÔNG thuộc nhóm này nên vẫn nằm ở danh sách trên.
print("== nhóm mục phụ (" + ("bật" if MUC_PHU else "tắt, mặc định") + ")")
for duong in ["/tutor", "/report", "/reminder"]:
    ma, _, _ = sv.goi(duong)
    kiem(duong + ("" if MUC_PHU else " ⇒ 404 vì mục phụ tắt"), ma, (200, 302) if MUC_PHU else (404,))
ma, _, _ = sv.goi("/notification/list", cho_json=True)
kiem("/notification/list (JSON)", ma)
ma, _, _ = sv.goi("/admin")
kiem("/admin với tài khoản sinh viên ⇒ 404 (cố ý giấu)", ma, (404,))

# 🆕 (2026-12-17, đợt 55) Ví token trên SQL Server THẬT (test tích hợp chạy SQLite): bảng mới có mặt (migration đã áp),
# token đồng thời (Version, Status) ghi được, và trọn luồng nạp mô phỏng — image CI không có khoá VNPay.
print("== ví token")
ma, _, than = sv.goi("/token/status", cho_json=True)
kiem("/token/status (JSON)", ma)
try:
    trang_thai = json.loads(than)
    kiem("/token/status: người mới bắt đầu được lượt AI", 200 if trang_thai.get("canStart") else 0)
except Exception:
    kiem("/token/status trả JSON hợp lệ", 0)
ma, _, html = sv.goi("/token")
ma, tieu, _ = sv.goi("/token/buy", {"__RequestVerificationToken": token(html) or "", "package": "nho"})
vi_tri = tieu.get("Location", "") if ma == 302 else ""
kiem("POST /token/buy ⇒ 302 sang trang thanh toán mô phỏng", 302 if vi_tri.startswith("/token/simulate/") else ma, (302,))
if vi_tri.startswith("/token/simulate/"):
    ma, _, html = sv.goi(vi_tri)
    ma, tieu, _ = sv.goi(vi_tri, {"__RequestVerificationToken": token(html) or "", "choice": "pay"})
    kiem("POST xác nhận thanh toán mô phỏng ⇒ 302", ma, (302,))
    ma, _, than = sv.goi("/token/status", cho_json=True)
    try:
        kiem("Sau khi nạp gói nhỏ: token đã nạp = 200.000", 200 if json.loads(than).get("paid") == 200000 else 0)
    except Exception:
        kiem("/token/status sau khi nạp trả JSON hợp lệ", 0)
ma, _, than = sv.goi("/token/vnpay-ipn", cho_json=True)
kiem("/token/vnpay-ipn không đăng nhập vẫn trả lời (chưa cấu hình ⇒ RspCode 99)", 200 if '"RspCode":"99"' in than else ma)

# ── 4. Admin ────────────────────────────────────────────────────────────────────────────────────────────────────────
if ADMIN_EMAIL and ADMIN_MK:
    print("== đăng nhập Admin (do AdminSeeder tạo lúc khởi động)")
    ad = Phien()
    ma, _, html = ad.goi("/auth/login")
    ma, tieu, html = ad.goi("/auth/login", {"__RequestVerificationToken": token(html) or "", "Email": ADMIN_EMAIL, "Password": ADMIN_MK})
    kiem("POST /auth/login (Admin) ⇒ 302", ma, (302,))
    if ma == 302:
        for duong in ["/admin", "/admin/course", "/admin/exams", "/admin/bank", "/admin/support", "/admin/tokens", "/admin/model-eval",
                      "/admin/chat-filter", "/admin/fsrs-lab", "/demo"]:
            ma, _, _ = ad.goi(duong)
            kiem(duong, ma, (200, 302))
        ma, _, _ = ad.goi("/admin/eval")
        kiem("/admin/eval" + ("" if MUC_PHU else " ⇒ 404 vì mục phụ tắt"), ma, (200, 302) if MUC_PHU else (404,))

print()
if LOI:
    print(f"KẾT QUẢ: {len(LOI)} chỗ hỏng")
    for x in LOI:
        print("  -", x)
    sys.exit(1)
print("KẾT QUẢ: mọi trang mở được")
