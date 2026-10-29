# -*- coding: utf-8 -*-
# 🆕 (2026-10-22, đợt 28) CANH GÁC NÚT "?" (Helpers/Hint.cs).
#
# Đợt 28 chuyển hàng chục đoạn giải thích vào @Hint.Tip("…"). Ba kiểu hỏng KHÔNG có lỗi biên dịch nào báo:
#
#  1. Nút "?" nằm trong <label> KHÔNG có for= mà label đó bọc một ô nhập. Theo chuẩn HTML, label không có for
#     lấy PHẦN TỬ ĐIỀU KHIỂN ĐẦU TIÊN bên trong làm đối tượng — và <button> cũng là phần tử điều khiển. Nút "?"
#     đứng trước ô nhập thì cướp mất nhãn: bấm chữ nhãn mở bong bóng thay vì đưa con trỏ vào ô, trình đọc màn
#     hình đọc ô nhập là "không có nhãn". Đã gặp thật ở Tutor/Index (sửa bằng for="tt-topic").
#  2. @Hint.Tip đặt TRONG giá trị thuộc tính (title="… @Hint.Tip(…)") — Razor vẫn chèn được, nhưng ra một
#     chuỗi HTML nằm giữa dấu nháy: thuộc tính vỡ, phần còn lại của thẻ hiện thành chữ rác.
#  3. Ngoặc/nháy trong lời giải thích lệch (quên \" giữa câu) — Razor đọc biểu thức sai chỗ kết thúc và
#     phần đuôi in thẳng ra trang. Công cụ đếm ngoặc CÓ HIỂU chuỗi C#.
#
# Chạy: python3 hint_check.py            → quét Zenith.Web/Views
#       python3 hint_check.py --tu-thu    → tự thử trên ca hỏng cố ý (luật 2.4: canh gác phải bắt được lỗi
#                                           mà nó sinh ra để bắt, nếu không thì nó chỉ làm ta tin nhầm)
import os
import re
import sys

GOC = os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', '..', 'Zenith.Web', 'Views')
MO = '@Hint.Tip('


def bo_chu_thich(s):
    """Thay chú thích Razor/HTML bằng khoảng trắng cùng độ dài — giữ nguyên vị trí để báo đúng số dòng."""
    def thay(m):
        return re.sub(r'[^\n]', ' ', m.group())
    s = re.sub(r'@\*.*?\*@', thay, s, flags=re.S)
    s = re.sub(r'<!--.*?-->', thay, s, flags=re.S)
    return s


def ket_thuc_bieu_thuc(s, i):
    """i trỏ vào '(' sau Tip. Trả vị trí ngay sau ')' khớp, hoặc -1. Hiểu chuỗi "…" (có \\ thoát) và '…'."""
    sau = 0
    j = i
    while j < len(s):
        c = s[j]
        if c == '"' or c == "'":
            k = j + 1
            while k < len(s) and s[k] != c:
                if s[k] == '\\':
                    k += 1
                elif s[k] == '\n':
                    return -1          # chuỗi C# thường không được xuống dòng ⇒ nháy lệch
                k += 1
            j = k + 1
            # Sau khi đóng một chuỗi chỉ có thể là toán tử / dấu phẩy / ngoặc đóng. Gặp CHỮ ngay sau chuỗi
            # ("Bấm "Làm lại" nhé") nghĩa là một dấu nháy giữa câu chưa được thoát — Razor vẫn đếm ngoặc
            # khớp nên KHÔNG báo lỗi, nhưng C# sẽ báo ở lúc biên dịch trang (tức là lúc người dùng mở trang).
            k = j
            while k < len(s) and s[k] in ' \t':
                k += 1
            if k < len(s) and s[k] not in '+,).?:]\n;':
                return -1
            continue
        if c == '(':
            sau += 1
        elif c == ')':
            sau -= 1
            if sau == 0:
                return j + 1
        elif c == '<' and sau == 1 and s[j + 1:j + 2] in ('/', 'p', 'd', 's', 'b'):
            return -1                  # gặp thẻ HTML khi còn trong ngoặc ⇒ biểu thức chưa đóng
        j += 1
    return -1


def trong_thuoc_tinh(s, i):
    """@Hint.Tip ở vị trí i có nằm trong giá trị thuộc tính của một thẻ đang mở không."""
    mo = s.rfind('<', 0, i)
    dong = s.rfind('>', 0, i)
    if mo <= dong:
        return False
    the = s[mo:i]
    # Đếm dấu nháy kép NGOÀI các biểu thức @(…): số lẻ ⇒ đang ở trong một giá trị thuộc tính.
    the = re.sub(r'@\([^)]*\)', '', the)
    return the.count('"') % 2 == 1


def kiem(ten, s):
    loi = []
    s = bo_chu_thich(s)
    dong = lambda i: s.count('\n', 0, i) + 1
    for m in re.finditer(re.escape(MO), s):
        i = m.start()
        het = ket_thuc_bieu_thuc(s, m.end() - 1)
        if het < 0:
            loi.append(f'{ten}:{dong(i)}: @Hint.Tip không đóng ngoặc/nháy đúng')
        if trong_thuoc_tinh(s, i):
            loi.append(f'{ten}:{dong(i)}: @Hint.Tip nằm trong giá trị thuộc tính HTML')
    for m in re.finditer(r'<label\b([^>]*)>(.*?)</label>', s, flags=re.S | re.I):
        thuoc_tinh, ruot = m.group(1), m.group(2)
        if MO in ruot and not re.search(r'\bfor\s*=', thuoc_tinh) and re.search(r'<(input|select|textarea)\b', ruot, re.I):
            loi.append(f'{ten}:{dong(m.start())}: <label> không có for= bọc ô nhập và chứa @Hint.Tip — nút "?" cướp nhãn')
    return loi


def tu_thu():
    ca = [
        ('label-cuop', '<label>Chủ đề @Hint.Tip("a") <input name="x" /></label>', 1),
        ('label-co-for', '<label for="x">Chủ đề @Hint.Tip("a") <input id="x" /></label>', 0),
        ('label-khong-o', '<label>Độ khó @Hint.Tip("a")</label><select></select>', 0),
        ('trong-title', '<span title="xem @Hint.Tip("a")">x</span>', 1),
        ('style-bieu-thuc', '<b style="x:@("y")">k</b> @Hint.Tip("a")', 0),
        ('nhay-lech', '<p>x @Hint.Tip("Bấm "Làm lại" nhé")</p>', 1),
        ('nhay-thoat', '<p>x @Hint.Tip("Bấm \\"Làm lại\\" nhé", "về")</p>', 0),
        ('noi-chuoi', '<p>@Hint.Tip("Mỗi câu " + (a + 1) + " giây.\\nHết.", "luật")</p>', 0),
        ('thieu-ngoac', '<p>x @Hint.Tip("a"</p>', 1),
        ('chu-thich', '@* <label>@Hint.Tip("a") <input /></label> *@', 0),
    ]
    hong = 0
    for ten, s, can in ca:
        co = len(kiem(ten, s))
        ok = (co > 0) == (can > 0)
        print(('PASS' if ok else 'FAIL') + f' tự thử {ten}: {co} lỗi (cần {"≥1" if can else "0"})')
        hong += 0 if ok else 1
    return hong


def main():
    if '--tu-thu' in sys.argv:
        sys.exit(1 if tu_thu() else 0)
    hong = tu_thu()
    loi, so_goi = [], 0
    for thu_muc, _, tep in os.walk(GOC):
        for t in tep:
            if t.endswith('.cshtml'):
                p = os.path.join(thu_muc, t)
                s = open(p, encoding='utf-8').read()
                so_goi += s.count(MO)
                loi += kiem(os.path.relpath(p, GOC), s)
    for l in loi:
        print('FAIL ' + l)
    if not loi:
        print(f'PASS quét Views: {so_goi} lần gọi @Hint.Tip, không lỗi')
    sys.exit(1 if (loi or hong) else 0)


if __name__ == '__main__':
    main()
