# -*- coding: utf-8 -*-
# ══════════════════════════════════════════════════════════════════════════════════════
# BẮT LỖI CS1526 và họ hàng — biểu thức Razor NGẦM bắt đầu bằng từ khoá cần ngoặc.
#
# 🆕 (2026-09-30, đợt 20) Vì sao có công cụ này: đợt 20 viết
#     placeholder="@new string('•', DuelRules.CodeLength)"
# và Razor KHÔNG cho biểu thức ngầm bắt đầu bằng `new` — nó cắt sau `new string` rồi báo
# CS1526 "A new expression requires an argument list or (), [], or {} after type". Phải viết
# `@(new string(...))`.
#
# Lớp lỗi này lọt qua TOÀN BỘ bộ kiểm đang có:
#   • resolve_check / ctor_check / uow_check chỉ đọc tệp .cs, không đọc .cshtml;
#   • razor_js_check chỉ kiểm cú pháp JAVASCRIPT nhúng trong .cshtml, không kiểm phần C#;
#   • decl_order_check cũng chỉ .cs.
# Và nó chỉ hiện ra ở `dotnet build` — tức trên máy August, sau khi đã gửi bài đi.
#
# ━━ VÌ SAO CHỈ BẮT MỘT NHÓM TỪ KHOÁ, KHÔNG PHÂN TÍCH CẢ RAZOR ━━━━━━━━━━━━━━━━━━━━━━━━
# Viết một trình phân tích Razor là việc lớn và sẽ báo oan. Danh sách dưới đây là những từ
# khoá mà biểu thức NGẦM chắc chắn không nhận, nên phép kiểm này không có cảnh báo giả —
# mà một công cụ ồn ào thì sẽ bị bỏ qua, và lúc đó nó tệ hơn không có (bài học đợt 17).
# ══════════════════════════════════════════════════════════════════════════════════════
import os
import re
import sys

GOC = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))

# Những từ khoá C# mà Razor KHÔNG nhận ở đầu một biểu thức ngầm.
#
# `await` có trong danh sách dù Razor CÓ hỗ trợ `@await Html.PartialAsync(...)`: nó chỉ chạy
# khi lời gọi là một chuỗi thành viên đơn giản, còn `@await Foo(a + b)` thì vỡ. Báo ra để
# người viết tự nhìn lại — ca dùng đúng thì thêm ngoặc cũng không mất gì.
TU_KHOA = ('new', 'typeof', 'sizeof', 'checked', 'unchecked', 'default', 'stackalloc')

# @<tu khoa> + khoảng trắng, KHÔNG có ngoặc mở ngay sau @ và không phải @(...)
MAU = re.compile(r'@(' + '|'.join(TU_KHOA) + r')\s')

# @@ là dấu @ đã thoát, @* *@ là chú thích Razor — cả hai không phải biểu thức.
DA_THOAT = re.compile(r'@@')


def loc_chu_thich_razor(noi_dung):
    """Làm rỗng @* ... *@ và @@ nhưng GIỮ NGUYÊN số dòng.

    Không làm bước này thì một chú thích giải thích chính lớp lỗi này ("đừng viết @@new …")
    sẽ bị tính là lỗi — và công cụ báo oan đúng ở tệp đã cẩn thận ghi chú về nó.
    """
    ra = []
    trong_ct = False
    for dong in noi_dung.split('\n'):
        if trong_ct:
            if '*@' in dong:
                k = dong.index('*@') + 2
                dong = ' ' * k + dong[k:]
                trong_ct = False
            else:
                ra.append('')
                continue
        while True:
            i = dong.find('@*')
            if i < 0:
                break
            if '*@' in dong[i:]:
                k = dong.index('*@', i) + 2
                dong = dong[:i] + ' ' * (k - i) + dong[k:]
            else:
                dong = dong[:i]
                trong_ct = True
                break
        dong = DA_THOAT.sub('  ', dong)   # @@ -> hai khoảng trắng, giữ độ dài
        ra.append(dong)
    return ra


def soi_tep(duong):
    loi = []
    for i, dong in enumerate(loc_chu_thich_razor(open(duong, encoding='utf-8-sig').read())):
        for m in MAU.finditer(dong):
            loi.append((i + 1, m.group(1), m.start() + 1, dong.strip()[:100]))
    return loi


def main():
    tong = 0
    for thu_muc, _, tep in os.walk(os.path.join(GOC, 'Zenith.Web')):
        if '/obj/' in thu_muc.replace('\\', '/') + '/' or '/bin/' in thu_muc.replace('\\', '/') + '/':
            continue
        for t in sorted(tep):
            if not t.endswith('.cshtml'):
                continue
            d = os.path.join(thu_muc, t)
            for dong, tu, cot, chu in soi_tep(d):
                rel = os.path.relpath(d, GOC)
                print(f"{rel}:{dong},{cot}: '@{tu} ...' thiếu ngoặc — phải viết '@({tu} ...)'")
                print(f"    {chu}")
                tong += 1
    print(f"BIEU THUC RAZOR THIEU NGOAC: {tong}")
    return 0


if __name__ == '__main__':
    sys.exit(main())
