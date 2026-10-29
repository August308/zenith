# -*- coding: utf-8 -*-
# Canh gac CSP: tu dot 17 da bo HET thuoc tinh xu ly su kien noi tuyen va siet
# script-src-attr ve 'none'. Them mot onclick tro lai se lam nut do IM LANG khong phan ung —
# trinh duyet chan va chi ghi mot dong vao console, khong loi bien dich, khong test nao do.
# Day dung la loai hong khong the phat hien bang doc ma, nen can mot canh gac.
import os
import re

# 🔧 (2026-09-20, dot 17) BAT MOI thuoc tinh on* thay vi liet ke tung ten.
#
# Ban dau lay theo danh sach ten su kien, va danh sach do THIEU dragover/dragleave/drop —
# dung ba thuoc tinh con sot lai o khung keo-tha tai lieu. Cong cu bao "khong co" trong khi
# loi van nam do: canh gac im lang con te hon khong co canh gac, vi no lam moi dot kiem sau
# tin nham. Do la ly do ban nay bat theo HINH DANG chu khong theo danh sach ten.
#
# 🔧 (lan hai, sau luot soi doc lap) Nhan ca ba kieu viet gia tri thuoc tinh:
#   onclick="..."  onclick='...'  onclick=x()
# Ban truoc doi dau nhay KEP, nen onclick='...' va onclick=x() deu lot — cung mot lo hong,
# chi doi hinh dang. Mot canh gac ma chi bat duoc dung mot cach viet thi khong phai canh gac.
SU_KIEN = re.compile(r"""\son([a-z]{2,})\s*=\s*["']?""", re.I)

# Tu tieng Anh bat dau bang "on" co the xuat hien lam TEN thuoc tinh that su (khong phai su
# kien). Hien chua co ca nao trong ma, giu san de khong bao dong gia ve sau.
KHONG_PHAI_SU_KIEN = {'only', 'onto'}


def loc_chu_thich(noi_dung):
    """Thay MOI khoi chu thich bang dong trong, giu nguyen SO DONG de bao cao dung so dong.

    Vi sao can: ban truoc chi bo qua dong BAT DAU bang '//' hoac '@*', nen mot khoi chu thich
    Razor NHIEU DONG co chua onclick= se bi bao nham tu dong thu hai tro di. Bao dong gia lam
    nguoi ta quen them ngoai le vao — va ngoai le la duong de loi that lot qua.
    """
    def thay(m):
        return '\n' * m.group().count('\n')

    noi_dung = re.sub(r'@\*.*?\*@', thay, noi_dung, flags=re.S)   # chu thich Razor
    noi_dung = re.sub(r'/\*.*?\*/', thay, noi_dung, flags=re.S)   # chu thich khoi JS/CSS
    noi_dung = re.sub(r'<!--.*?-->', thay, noi_dung, flags=re.S)  # chu thich HTML
    noi_dung = re.sub(r'(?m)^\s*//.*$', '', noi_dung)             # chu thich mot dong JS
    return noi_dung


bad = []
for r, d, fs in os.walk('.'):
    if any(x in r for x in ('/bin', '/obj', '/.git', '/lib')):
        continue
    for f in fs:
        if not f.endswith(('.cshtml', '.html')):
            continue
        p = os.path.join(r, f)
        noi_dung = loc_chu_thich(open(p, encoding='utf-8-sig', errors='replace').read())
        for i, line in enumerate(noi_dung.split('\n'), 1):
            for m in SU_KIEN.finditer(line):
                if m.group(1).lower() in KHONG_PHAI_SU_KIEN:
                    continue
                bad.append(f"{p}:{i}: on{m.group(1)}= — CSP chan, se im lang khong phan ung. Dung data-act.")

# Va chinh sach phai con siet. Kiem ca hai dau: thuoc tinh bi them lai, VA chinh sach bi noi
# long. Thieu ve thu hai thi ai do co the "sua" loi bao bang cach mo lai unsafe-inline.
csp = open('Zenith.Web/Middleware/SecurityHeadersMiddleware.cs', encoding='utf-8-sig').read()
if '"script-src-attr \'none\'"' not in csp:
    bad.append("SecurityHeadersMiddleware: script-src-attr khong con 'none' — CSP da bi noi long.")

print("CSP NOI TUYEN:", *bad, sep="\n  ") if bad else print("CSP NOI TUYEN: khong co")
