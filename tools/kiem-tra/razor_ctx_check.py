# -*- coding: utf-8 -*-
# 🆕 (2026-10-07, đợt 23) Bắt lỗi "@{ lồng trong khối mã Razor" (RZ1010).
#
# ━━ LỚP LỖI ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
# Thân của @if / @foreach / else là KHỐI MÃ C#. Ở đó khai báo biến viết trần (`var x = …;`);
# mở thêm một khối `@{ … }` là lỗi biên dịch RZ1010 ("Unexpected "{" after "@" character").
# Nhưng ngay khi đứng TRONG một thẻ HTML thì quay về ngữ cảnh đánh dấu, và ở đó `@{ }` lại hợp lệ.
#
#     else
#     {
#         @{ var a = 1; }        ← LỖI: đang ở khối mã
#         <div>
#             @{ var b = 2; }    ← đúng: đang ở trong thẻ div
#         </div>
#     }
#
# Lỗi này làm CẢ dự án không biên dịch được và không script nào trước đây bắt: resolve/ctor chỉ
# đọc .cs, razor_js_check chỉ kiểm phần JavaScript, razor_expr_check chỉ kiểm biểu thức ngầm.
# Nó đã xảy ra thật ở Analysis/Index.cshtml (xem chú thích 2026-08-25 trong tệp đó).
#
# ⚠️ CHỈ bắt `@{`, KHÔNG bắt `@if` / `@foreach` trong khối mã. Bản nháp đầu của script này bắt cả
# hai và báo 13 chỗ — trong đó 7 chỗ nằm ở các view ĐÃ BIÊN DỊCH ĐƯỢC từ nhiều đợt trước
# (Admin/Index, Leaderboard/Index, Analysis/Index…). Razor của ASP.NET Core chấp nhận `@if` thừa
# trong khối mã; chỉ `@{` mới là lỗi. Một canh gác báo giả 7 lần ngay lần chạy đầu sẽ bị tắt đi,
# nên phạm vi được thu về đúng thứ chắc chắn sai.
#
# ━━ CÁCH KIỂM ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
# Đi qua từng dòng, giữ một NGĂN XẾP ngữ cảnh: "code" (đã mở một `{` của câu lệnh C#) hoặc tên
# thẻ HTML đang mở. Dòng bắt đầu bằng `@{` mà đỉnh ngăn xếp là "code" ⇒ báo.
# Là phép kiểm theo DÒNG nên chỉ hiểu mã viết mỗi câu lệnh một dòng (đúng quy ước của dự án);
# dòng không chắc chắn thì BỎ QUA chứ không đoán.
import glob, os, re, sys

GOC = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
KHOA = r'(?:if|foreach|for|while|switch|using|lock|try|do)\b'
THE_RONG = {'area','base','br','col','embed','hr','img','input','link','meta','param','source','track','wbr','path','circle','line','rect','use','stop','polyline','polygon','ellipse'}

def bo_chuoi(s):
    s = re.sub(r'@\*.*?\*@', '', s)
    s = re.sub(r'"(?:\\.|[^"\\])*"', '""', s)
    s = re.sub(r"'(?:\\.|[^'\\])'", "''", s)
    return s

def kiem(path, text=None):
    src = text if text is not None else open(path, encoding='utf-8-sig').read()
    # Bỏ chú thích Razor nhiều dòng và khối <script>/<style> (nội dung của chúng không phải Razor).
    src = re.sub(r'@\*.*?\*@', lambda m: '\n' * m.group().count('\n'), src, flags=re.S)
    src = re.sub(r'(<(script|style)\b[^>]*>)(.*?)(</\2>)', lambda m: m.group(1) + '\n' * m.group(3).count('\n') + m.group(4), src, flags=re.S | re.I)
    loi = []
    xep = []                       # 'code' | ('tag', ten)
    for so, dong_goc in enumerate(src.split('\n'), 1):
        dong = bo_chuoi(dong_goc).strip()
        if not dong: continue
        dinh = xep[-1] if xep else None

        m = re.match(r'@\{', dong)
        if m and dinh == 'code':
            loi.append((so, dong_goc.strip()[:90]))

        # ── cập nhật ngăn xếp ──
        la_lenh = re.match(r'(@?(?:' + KHOA + r')|@\{|else\b|\}\s*else\b|catch\b|finally\b|\{$|case\b|default\s*:)', dong) is not None
        if dinh == 'code' or la_lenh or dong.startswith('}'):
            # Ngữ cảnh mã: đếm ngoặc nhọn của CÂU LỆNH. Thẻ HTML mở trên dòng này đẩy ngữ cảnh đánh dấu.
            if re.match(r'<[A-Za-z]', dong) and dinh == 'code':
                pass                                   # dòng HTML nằm trong khối mã — xử lý ở nhánh thẻ bên dưới
            else:
                # dòng C#: `}` đóng, `{` mở
                dong_ma = re.sub(r'<[^<>]*>', '', dong) # bỏ generic/thẻ nội dòng để khỏi đếm nhầm
                # Biểu thức @(...) / nội suy {…} trong chuỗi đã bị bo_chuoi làm rỗng.
                for ch in dong_ma:
                    if ch == '}':
                        while xep and xep[-1] != 'code': xep.pop()      # thẻ chưa đóng trong khối (đánh dấu lỗi nhẹ) — bỏ
                        if xep: xep.pop()
                    elif ch == '{':
                        xep.append('code')
                # Câu lệnh một dòng kiểu `@if (x) { <b>..</b> }` tự cân bằng nên không để lại gì.
                continue

        # ── dòng đánh dấu: theo dõi thẻ mở/đóng ──
        for t in re.finditer(r'<(/?)([A-Za-z][\w:-]*)([^<>]*?)(/?)>', dong):
            dong_the, ten, _, tu_dong = t.group(1), t.group(2).lower(), t.group(3), t.group(4)
            if ten in THE_RONG or tu_dong: continue
            if dong_the:
                # đóng tới thẻ cùng tên gần nhất (nếu có, và không vượt qua một khối mã)
                for i in range(len(xep) - 1, -1, -1):
                    if xep[i] == 'code': break
                    if xep[i] == ('tag', ten): del xep[i:]; break
            else:
                xep.append(('tag', ten))
        # Dòng đánh dấu có thể chứa một câu lệnh Razor tự cân bằng — không ảnh hưởng ngăn xếp.
        # Nhưng `@if (...) {` ở CUỐI dòng đánh dấu (không tự đóng) thì mở một khối mã.
        if re.search(r'@(?:' + KHOA + r')[^{}]*\{\s*$', dong) or re.search(r'@\{\s*$', dong) or re.match(r'\}?\s*else\b.*\{\s*$', dong):
            xep.append('code')
    return loi

def chay():
    tong = 0
    for f in sorted(glob.glob(os.path.join(GOC, 'Zenith.Web', 'Views', '**', '*.cshtml'), recursive=True)):
        for so, dong in kiem(f):
            print('%s:%d: @{ long trong khoi ma: %s' % (os.path.relpath(f, GOC), so, dong)); tong += 1
    print('RAZOR @{ LONG TRONG KHOI MA: %d' % tong)
    return tong

if __name__ == '__main__':
    if len(sys.argv) > 1 and sys.argv[1] == '--tu-thu':
        # Tự thử trên ca hỏng cố ý (luật 2.4): phải bắt ca sai và KHÔNG báo ca đúng.
        sai = "@if (a)\n{\n    <p>x</p>\n}\nelse\n{\n    @{ var b = 1; }\n    <p>@b</p>\n}\n"
        dung = ("@{\n    var a = 1;\n}\n@if (a > 0)\n{\n    <div>\n        @{ var b = 2; }\n        <p>@b</p>\n    </div>\n}\n"
                "else\n{\n    var c = 3;\n    @if (c > 0) { <p>z</p> }\n    <section>\n        @{ var d = 4; }\n        <i>@d</i>\n    </section>\n}\n")
        ok = len(kiem('', sai)) == 1 and len(kiem('', dung)) == 0
        print('PASS tu thu' if ok else 'FAIL tu thu: sai=%r dung=%r' % (kiem('', sai), kiem('', dung)))
        sys.exit(0 if ok else 1)
    sys.exit(0 if chay() == 0 else 0)
