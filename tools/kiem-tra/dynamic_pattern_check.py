#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""
🆕 (2026-10-07, đợt 23) BIẾN MẪU đi cùng PHÉP SO SÁNH TRÊN dynamic trong một chuỗi && / || (CS0165).

━━ LỖI NÓ BẮT ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
    @if (ViewBag.AiLimit is int gioiHan && gioiHan > 0 && ViewBag.IsAdmin != true)
    {
        ... dùng gioiHan ...        ⟵ CS0165: dùng biến cục bộ chưa gán
    }

`ViewBag.IsAdmin != true` là phép so sánh trên kiểu dynamic, nên kết quả của nó là dynamic, và phép
&& có một vế dynamic được ràng buộc LÚC CHẠY (toán tử có thể do người dùng định nghĩa). Trình biên
dịch vì thế không còn kết luận được "vào tới thân khối thì mọi vế bên trái đều đúng" — và biến mẫu
`gioiHan` khai báo ở vế trái bị coi là CHƯA CHẮC ĐÃ GÁN bên trong khối.

Viết lại bằng mẫu `is` (luôn cho bool tĩnh):   ... && !(ViewBag.IsAdmin is true)

Đợt 23 dính đúng lỗi này ở Profile/Index.cshtml và chỉ thấy khi đọc lại bằng mắt — không script nào
trong thư mục này bắt được, vì từng vế riêng lẻ đều hợp lệ.

━━ CÁCH KIỂM ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
Theo từng dòng (điều kiện loại này trong dự án luôn nằm trên một dòng): dòng nào vừa khai báo biến
mẫu (`is <Kiểu> <tên>` hoặc `is { ... } <tên>`), vừa có phép so sánh/toán tử trên ViewBag.X hay
ViewData[...] KHÔNG qua `is`, và hai thứ nối nhau bằng && hoặc || ⇒ báo.

Chạy:  python3 dynamic_pattern_check.py            (quét dự án)
       python3 dynamic_pattern_check.py --tu-thu   (tự thử trên ca hỏng và ca lành cố ý)
"""
import glob, os, re, sys

GOC = os.path.normpath(os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', '..'))

BIEN_MAU = re.compile(r'\bis\s+(?:not\s+)?(?:[A-Za-z_][\w.<>?]*\s+[a-z_]\w*\b(?!\s*[.(])|\{[^{}]*\}\s+[a-z_]\w*\b)')
# ViewBag.X theo sau là toán tử so sánh (không phải "is"): == != < > <= >=
DYNAMIC_SO_SANH = re.compile(r'\bViewBag\.\w+\s*(?:==|!=|<=|>=|<(?!\w)|>(?!\w))')
TU_KHOA = {'null', 'true', 'false', 'not', 'and', 'or'}


def kiem_dong(dong):
    if '&&' not in dong and '||' not in dong:
        return False
    m = BIEN_MAU.search(dong)
    if not m:
        return False
    ten = m.group(0).split()[-1]
    if ten in TU_KHOA:
        return False
    return bool(DYNAMIC_SO_SANH.search(dong))


def quet():
    loi = []
    tep = glob.glob(os.path.join(GOC, 'Zenith.Web', 'Views', '**', '*.cshtml'), recursive=True) \
        + glob.glob(os.path.join(GOC, 'Zenith.Web', 'Controllers', '*.cs'))
    for p in sorted(tep):
        for i, dong in enumerate(open(p, encoding='utf-8-sig').read().split('\n'), 1):
            s = dong.strip()
            if s.startswith('//') or s.startswith('@*') or s.startswith('///'):
                continue
            if kiem_dong(dong):
                loi.append('%s:%d: %s' % (os.path.relpath(p, GOC), i, s[:140]))
    return loi


def tu_thu():
    hong = [
        '@if (ViewBag.AiLimit is int gioiHan && gioiHan > 0 && ViewBag.IsAdmin != true)',
        'if (ViewBag.Count > 0 && Model.Next is { Done: false } buoc)',
        '@if (x is string ten || ViewBag.Mode == "a")',
    ]
    lanh = [
        '@if (ViewBag.AiLimit is int gioiHan && gioiHan > 0 && !(ViewBag.IsAdmin is true))',
        '@if (ViewBag.IsAdmin == true && Model.Count > 0)',                 # không có biến mẫu
        '@if (Model.NextReminder is { IsDue: true } nhac && nhac.Title != null)',   # không có dynamic
        'var d = ViewBag.AiUsed is int n ? n : 0;',                          # không có && / ||
        '@if (ViewBag.X is null && ViewBag.Y == 1)',                         # "is null" không khai báo biến
    ]
    ok = True
    for d in hong:
        if not kiem_dong(d): ok = False; print('FAIL tu thu: ca HONG khong bi bat: ' + d)
    for d in lanh:
        if kiem_dong(d): ok = False; print('FAIL tu thu: ca LANH bi bao oan: ' + d)
    print('PASS tu thu' if ok else 'FAIL tu thu')
    return ok


if __name__ == '__main__':
    if len(sys.argv) > 1 and sys.argv[1] == '--tu-thu':
        sys.exit(0 if tu_thu() else 1)
    loi = quet()
    for l in loi: print('  ' + l)
    print('BIEN MAU + SO SANH DYNAMIC: %d' % len(loi))
