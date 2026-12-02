#!/usr/bin/env python3
# ══════════════════════════════════════════════════════════════════════════════════════
# 🆕 (2026-10-26, đợt 30) KIỂM HỆ GIAO DIỆN — zenith-ui.css
#
# Vì sao tồn tại: đợt 30 gộp bốn lớp CSS chồng nhau thành MỘT tệp. Ba lớp lỗi đã làm hỏng hệ
# cũ thì mắt người không thấy khi đọc diff, chỉ thấy khi mở đúng trang đó:
#   1. `!important` — một lần dùng là kéo theo cuộc đua độ ưu tiên (hệ cũ phải viết .td.td,
#      .btn-primary.btn-primary mới thắng). Luật dự án: KHÔNG dùng.
#   2. Ngoặc nhọn lệch — trình duyệt bỏ qua im lặng TỪ CHỖ LỆCH TỚI HẾT TỆP, nên một ký tự
#      thiếu ở mục 5 làm mất kiểu của mọi trang phía sau mà không báo gì.
#   3. Lớp được dùng trong view/JS nhưng không có kiểu nào — thường là đổi tên một bên mà quên
#      bên kia (đợt 30 bắt được một ca: chuỗi "gốc rễ" ở trang Phân tích mất kiểu).
# Thêm: không view nào còn nạp bốn tệp CSS cũ (đã xoá — nạp sẽ ra 404).
#
# Chỉ dùng thư viện chuẩn. Cách dùng:  python3 tools/kiem-tra/css_check.py   (từ thư mục src)
# Thoát mã 1 nếu có lỗi.
# ══════════════════════════════════════════════════════════════════════════════════════
import glob, os, re, sys

GOC = os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', '..', 'Zenith.Web')
CSS = os.path.join(GOC, 'wwwroot', 'css', 'zenith-ui.css')
# 🆕 (2026-10-29, đợt 34) Hai tệp CSS của dự án ngoài zenith-ui.css: lớp giao diện điện ảnh (nạp mọi trang) và trang
# chủ. Kiểm chung với zenith-ui.css — cùng luật !important / ngoặc nhọn, và lớp định nghĩa ở đó được tính là "có kiểu".
# Thiếu dòng này thì 89 lớp lp-c-* / cz-* bị báo "không có kiểu" và CI đỏ dù trang hiện đúng.
# 🔧 (2026-11-25, đợt 45) cinema.css đã gộp vào zenith-ui.css (mục 9) ⇒ chuyển sang danh sách CU: view hay service worker
# còn nạp nó là lỗi (tệp đã gỡ, nạp lại là chạy hai lớp đè chồng lên nhau một lần nữa).
CSS_THEM = [os.path.join(GOC, 'wwwroot', 'css', t) for t in ('landing.css',)]
CU = ('zenith.css', 'thien-dinh.css', 'thien-dinh-moi.css', 'hien-dai.css', 'cinema.css')

# Lớp dùng trong mã nhưng CỐ Ý không có kiểu: móc cho JS (querySelector), tên ngữ nghĩa, hoặc
# mảnh tiền tố do Razor ghép (doc-ft-@loai). Đã kiểm tay từng cái ở đợt 30. Chỉ thêm vào đây
# sau khi tự kiểm là cố ý — không thêm cho "sạch màn hình".
CHO_PHEP = set('''badge- bar blank buoc cite d doc-ft- doc-status-badge end key meta mm-edges mm-nodes name
note-tag- null of-cover opts paper q quiz-layout quiz-nav-row rp-days rp-empty rp-highlights
rp-next rp-topics stream-body td-alert-pop td-badges td-coach-btn td-de-colsum td-de-rowsum
td-empty-block td-heat td-heatmap td-remind-list td-today tt-stage viTriDung'''.split())
TRANG_THAI = {'active', 'selected', 'open', 'copied'}   # cùng is-*/has-*: kiểu nằm ở bộ chọn ghép

loi = 0
def bao(msg):
    global loi
    loi += 1
    print('  ✗', msg)

if not os.path.exists(CSS):
    print('Không thấy', CSS); sys.exit(1)
nguon = open(CSS, encoding='utf-8').read()
bo_chu_thich = re.sub(r'/\*.*?\*/', '', nguon, flags=re.S)
# Mỗi tệp kiểm ngoặc riêng (lệch ngoặc ở tệp này không được "bù" bởi tệp kia); dò lớp thì dùng phần ghép.
cac_tep = [(CSS, bo_chu_thich)] + [(f, re.sub(r'/\*.*?\*/', '', open(f, encoding='utf-8').read(), flags=re.S))
                                    for f in CSS_THEM if os.path.exists(f)]

print('== !important')
for tep, noi_dung in cac_tep:
    for i, dong in enumerate(noi_dung.split('\n'), 1):
        if '!important' in dong.replace(' ', '').lower() or re.search(r'!\s*important', dong, re.I):
            bao(f'{os.path.basename(tep)} dòng ~{i}: {dong.strip()[:90]}')

print('== cân ngoặc nhọn')
for tep, noi_dung in cac_tep:
    sau = 0; trong_chuoi = None
    for i, ch in enumerate(noi_dung):
        if trong_chuoi:
            if ch == trong_chuoi and noi_dung[i - 1] != '\\': trong_chuoi = None
            continue
        if ch in '"\'': trong_chuoi = ch
        elif ch == '{': sau += 1
        elif ch == '}':
            sau -= 1
            if sau < 0:
                bao(f'{os.path.basename(tep)}: thừa "}}" ở dòng {noi_dung[:i].count(chr(10)) + 1}'); sau = 0
    if sau: bao(f'{os.path.basename(tep)}: thiếu {sau} dấu "}}" — mọi quy tắc sau chỗ lệch sẽ bị trình duyệt bỏ')

print('== [hidden] thắng mọi lớp')
# Thiếu dòng này thì <button class="btn" hidden> vẫn hiện (xem chú thích tại chỗ trong zenith-ui.css mục 2).
if not re.search(r'\[hidden\]:not\(#[\w-]+\)\s*\{\s*display\s*:\s*none', bo_chu_thich):
    bao('mất quy tắc "[hidden]:not(#_) { display: none; }" — phần tử ẩn bằng thuộc tính hidden sẽ hiện ra')

print('== còn nạp CSS cũ')
for f in glob.glob(GOC + '/Views/**/*.cshtml', recursive=True) + [os.path.join(GOC, 'wwwroot', 'sw.js')]:
    s = re.sub(r'@\*.*?\*@', '', open(f, encoding='utf-8').read(), flags=re.S)
    s = re.sub(r'//.*', '', s) if f.endswith('.js') else s
    for ten in CU:
        if re.search(r'["\'/]' + re.escape(ten) + r'(\?|["\'])', s):
            bao(f'{os.path.relpath(f, GOC)} còn nạp {ten}')

print('== lớp dùng mà không có kiểu')
dinh_nghia = set(re.findall(r'\.([a-zA-Z][\w-]*)', '\n'.join(n for _, n in cac_tep)))
dung = {}
for f in (glob.glob(GOC + '/Views/**/*.cshtml', recursive=True) + glob.glob(GOC + '/wwwroot/js/*.js')
          + glob.glob(GOC + '/Helpers/*.cs')):
    s = open(f, encoding='utf-8').read()
    for m in re.finditer(r'class(?:Name)?\s*=\s*["\'`]([^"\'`]*)["\'`]', s):
        sach = re.sub(r'@\([^)]*\)|@[\w.]+(\([^)]*\))?|\$\{[^}]*\}', '', m.group(1))
        for c in re.split(r'\s+', sach):
            if re.fullmatch(r'[a-zA-Z][\w-]*', c): dung.setdefault(c, os.path.relpath(f, GOC))
    for m in re.finditer(r"classList\.(?:add|toggle|remove)\(\s*'([\w-]+)'", s):
        dung.setdefault(m.group(1), os.path.relpath(f, GOC))
for c in sorted(dung):
    if c in dinh_nghia or c in CHO_PHEP or c in TRANG_THAI or c.startswith(('is-', 'has-')): continue
    bao(f'.{c}  (dùng ở {dung[c]})')
for c in sorted(CHO_PHEP & dinh_nghia):
    print(f'  ℹ .{c} nay đã có kiểu — có thể bỏ khỏi CHO_PHEP')

print('KẾT QUẢ:', 'sạch' if loi == 0 else f'{loi} lỗi')
sys.exit(1 if loi else 0)
