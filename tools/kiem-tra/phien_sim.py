# -*- coding: utf-8 -*-
"""
MÔ PHỎNG ĐỢT 22 — hai thứ không lỗi biên dịch nào bắt được:

  ① JwtCookieMiddleware.SapHetHan: quyết định "có nên đổi access token mới không".
     Sai theo hướng "luôn false" ⇒ phiên lại chết ở phút 60 như trước đợt 22, mà không ai thấy
     cho tới khi ngồi đủ một giờ. Sai theo hướng "luôn true" ⇒ MỌI request tốn một lượt truy vấn.
     Hàm dưới đây là bản chép từng bước của mã C#; sửa bên kia thì phải sửa bên này.

  ② Lịch Hangfire trong Program.cs: cron được ĐỌC TỪ CHÍNH TỆP NGUỒN rồi quy ngược về giờ Việt
     Nam. Trước đợt 22 bốn lịch ghi theo giờ Việt Nam nhưng Hangfire hiểu là UTC, nên chạy lệch 7
     tiếng suốt nhiều đợt — job vẫn "thành công", chỉ sai giờ. Đọc từ nguồn (không chép con số
     vào đây) để ai đổi cron mà quên trừ 7 giờ thì bộ kiểm đỏ ngay.

In PASS/FAIL từng dòng và thoát mã khác 0 khi có FAIL — đúng quy ước mà check_all.sh dựa vào.
"""
import base64, json, os, re, sys
from datetime import datetime, timedelta, timezone

loi = 0
def kiem(ten, dung):
    global loi
    if dung: print("PASS", ten)
    else:
        print("FAIL", ten); loi += 1

# ── ① SapHetHan ──────────────────────────────────────────────────────────────────────────
KHOANG_DEM = 60   # giây — khớp JwtCookieMiddleware.KhoangDem

def sap_het_han(token, bay_gio_utc):
    if not token: return True
    phan = token.split('.')
    if len(phan) != 3: return True
    try:
        b64 = phan[1].replace('-', '+').replace('_', '/')
        b64 = b64 + '=' * ((4 - len(b64) % 4) % 4)
        goc = json.loads(base64.b64decode(b64, validate=True))
        exp = goc.get('exp') if isinstance(goc, dict) else None
        if not isinstance(exp, int) or isinstance(exp, bool): return True
        het_han = datetime.fromtimestamp(exp, tz=timezone.utc)
        return (het_han - bay_gio_utc).total_seconds() <= KHOANG_DEM
    except Exception:
        return True

def tao_token(payload):
    ma = lambda d: base64.urlsafe_b64encode(json.dumps(d, ensure_ascii=False).encode()).decode().rstrip('=')
    return ma({"alg": "HS256", "typ": "JWT"}) + '.' + ma(payload) + '.chu-ky-khong-quan-trong-o-day'

now = datetime(2026, 10, 4, 3, 0, 0, tzinfo=timezone.utc)
giay = lambda dt: int(dt.timestamp())

kiem("không có cookie ⇒ cần làm mới", sap_het_han(None, now) and sap_het_han("", now))
kiem("chuỗi không phải JWT ⇒ cần làm mới", sap_het_han("abc", now) and sap_het_han("a.b", now) and sap_het_han("a.b.c.d", now))
kiem("phần giữa không phải base64 ⇒ cần làm mới (không ném lỗi)", sap_het_han("a.!!!.c", now))
kiem("phần giữa là base64 nhưng không phải JSON ⇒ cần làm mới", sap_het_han("a." + base64.urlsafe_b64encode(b"xin chao").decode().rstrip('=') + ".c", now))
kiem("JSON không có exp ⇒ cần làm mới", sap_het_han(tao_token({"sub": "1"}), now))
kiem("exp là chuỗi chứ không phải số ⇒ cần làm mới", sap_het_han(tao_token({"exp": "123"}), now))
kiem("còn 59 phút ⇒ KHÔNG làm mới", not sap_het_han(tao_token({"exp": giay(now + timedelta(minutes=59))}), now))
kiem("còn 61 giây ⇒ KHÔNG làm mới", not sap_het_han(tao_token({"exp": giay(now + timedelta(seconds=61))}), now))
kiem("còn đúng 60 giây ⇒ làm mới (biên)", sap_het_han(tao_token({"exp": giay(now + timedelta(seconds=60))}), now))
kiem("còn 5 giây ⇒ làm mới", sap_het_han(tao_token({"exp": giay(now + timedelta(seconds=5))}), now))
kiem("đã hết hạn 1 giờ ⇒ làm mới", sap_het_han(tao_token({"exp": giay(now - timedelta(hours=1))}), now))

# Ba độ dài phần giữa khác nhau theo mod 4 — chỗ phép đệm '=' dễ sai nhất. Tên tiếng Việt có dấu
# làm base64url sinh ra cả '-' lẫn '_', là hai ký tự Convert.FromBase64String của .NET không nhận.
du = set(); co_gach = False
for ten in ["A", "Ân", "Huỳnh Huy", "Nguyễn Thị Ánh Tuyết", "ÿÿÿ>>>???", "~~~~", "Đỗ Ưu Ý"]:
    t = tao_token({"name": ten, "exp": giay(now + timedelta(minutes=30))})
    giua = t.split('.')[1]
    du.add(len(giua) % 4); co_gach = co_gach or ('-' in giua or '_' in giua)
    kiem("token hợp lệ, tên '%s' (phần giữa dài %d) ⇒ KHÔNG làm mới" % (ten, len(giua)), not sap_het_han(t, now))
kiem("bộ thử có phủ đủ các số dư độ dài 0/2/3 (1 không thể xảy ra với base64)", du >= {0, 2, 3})
kiem("bộ thử có ít nhất một token chứa '-' hoặc '_'", co_gach)

# ── ② Cron Hangfire: đọc từ Program.cs, quy về giờ Việt Nam ──────────────────────────────
goc_du_an = os.path.normpath(os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', '..'))
nguon = open(os.path.join(goc_du_an, 'Zenith.Web', 'Program.cs'), encoding='utf-8-sig').read()

def cron_cua(ma_job):
    m = re.search(r'"%s"\s*,\s*job\s*=>\s*job\.ExecuteAsync\(\)\s*,\s*"([^"]+)"' % re.escape(ma_job), nguon)
    return m.group(1) if m else None

def gio_viet_nam(cron):
    """Trả (thứ theo kiểu cron 0=CN…6=T7 hoặc None nếu hằng ngày, giờ, phút) theo giờ Việt Nam."""
    phut, gio, ngay, thang, thu = cron.split()
    assert ngay == '*' and thang == '*', "mô phỏng chỉ hiểu lịch hằng ngày / hằng tuần"
    gio_vn = int(gio) + 7
    lui_ngay = gio_vn >= 24
    gio_vn %= 24
    thu_vn = None if thu == '*' else (int(thu) + (1 if lui_ngay else 0)) % 7
    return thu_vn, gio_vn, int(phut)

mong_doi = {
    "daily-digest":      (None, 8, 0),   # 8 giờ sáng hằng ngày
    "weakness-snapshot": (None, 2, 0),   # 2 giờ sáng hằng ngày
    "fsrs-training":     (0, 3, 0),      # 3 giờ sáng Chủ nhật
    "item-calibration":  (0, 4, 0),      # 4 giờ sáng Chủ nhật
}
for ma, muon in mong_doi.items():
    c = cron_cua(ma)
    kiem("tìm thấy cron của job '%s' trong Program.cs" % ma, c is not None)
    if c is not None:
        thuc = gio_viet_nam(c)
        kiem("job '%s' (cron UTC \"%s\") chạy lúc %02d:%02d %s giờ Việt Nam" % (
            ma, c, muon[1], muon[2], "Chủ nhật" if muon[0] == 0 else "hằng ngày"), thuc == muon)

# Kiểm chéo phép quy đổi bằng datetime thật, để chính hàm gio_viet_nam không tự chấm điểm mình.
vn = timezone(timedelta(hours=7))
cn_3h_vn = datetime(2026, 10, 4, 3, 0, tzinfo=vn)           # 04/10/2026 là Chủ nhật
utc = cn_3h_vn.astimezone(timezone.utc)
kiem("kiểm chéo: 03:00 Chủ nhật giờ VN = 20:00 Thứ bảy UTC", (utc.hour, utc.isoweekday()) == (20, 6))

sys.exit(1 if loi else 0)
