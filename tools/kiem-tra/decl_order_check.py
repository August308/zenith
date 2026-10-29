# -*- coding: utf-8 -*-
# ══════════════════════════════════════════════════════════════════════════════════════
# BẮT LỖI CS0841 — dùng biến cục bộ TRƯỚC điểm khai báo.
#
# 🆕 (2026-09-29, đợt 20) Vì sao có công cụ này: đợt 20 vá lại SaveWordShooterRunCommand và
# dời một khối tính toán xuống dưới chỗ dùng nó. C# KHÔNG cho phép điều đó (khác JavaScript,
# nơi `var` được hoisting), nên cả solution không biên dịch được — nhưng KHÔNG script nào
# trong bộ kiểm bắt được: resolve_check tìm kiểu thiếu using, ctor_check tìm sai số đối số,
# uow_check tìm thành viên không tồn tại. Lỗi này lọt qua cả ba và chỉ lộ ra ở lượt soi thứ tư.
#
# Trong môi trường không chạy được `dotnet build`, mỗi lớp lỗi biên dịch bị bỏ sót là một
# lần August mất buổi làm việc. Nên có gì bắt được thì bắt.
#
# ━━ CÁCH LÀM, VÀ GIỚI HẠN CỦA NÓ ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
# Theo ĐỘ SÂU NGOẶC để biết một khai báo thuộc khối nào, và chỉ báo khi lần dùng nằm TRONG
# CÙNG khối (hoặc khối con) với khai báo, ở dòng TRƯỚC nó. Nhờ vậy hai phương thức cùng khai
# một tên biến không bị báo oan — đó là ca đầu tiên làm bản nháp của công cụ này báo sai.
#
# KHÔNG phải trình phân tích C#. Nó cố ý thà bỏ sót hơn báo oan:
#   • bỏ qua chuỗi và chú thích (làm rỗng trước khi xét);
#   • chỉ xét `var X =` và `Kiểu X;` đơn giản, không xét khai báo trong `for`/`foreach`/`using`;
#   • bỏ qua tên trùng với thành viên lớp (vì lúc đó phép dùng phía trên có thể là hợp lệ).
# ══════════════════════════════════════════════════════════════════════════════════════
import os
import re
import sys

GOC = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))

# Chỉ quét mã mình viết, không quét mã sinh tự động.
BO_QUA_DUONG = ('/obj/', '/bin/', '/Migrations/', '\\obj\\', '\\bin\\', '\\Migrations\\')

KHAI_VAR = re.compile(r'^\s*var\s+([A-Za-z_]\w*)\s*=')
# `Kiểu X;` hoặc `Kiểu<T> X;` — khai báo không khởi tạo, dạng đã gây lỗi ở đợt 20.
KHAI_KIEU = re.compile(r'^\s*[A-Z][\w.<>,?\[\]]*\s+([a-z_]\w*)\s*;\s*$')

# Từ khoá không phải tên biến.
TU_KHOA = {'return', 'new', 'if', 'else', 'while', 'for', 'foreach', 'switch', 'case',
           'try', 'catch', 'finally', 'using', 'await', 'throw', 'lock', 'do'}


def loc_chuoi_va_chu_thich(s):
    """Làm rỗng chuỗi và chú thích, GIỮ NGUYÊN số dòng.

    Không làm bước này thì một tên biến xuất hiện trong chú thích giải thích ("xem tranThe ở
    dưới") sẽ bị tính là một lần dùng — và công cụ báo oan đúng ở những tệp có chú thích kỹ
    nhất, tức đúng những tệp của dự án này.
    """
    ra = []
    trong_khoi_ct = False
    for dong in s.split('\n'):
        if trong_khoi_ct:
            if '*/' in dong:
                dong = ' ' * (dong.index('*/') + 2) + dong[dong.index('*/') + 2:]
                trong_khoi_ct = False
            else:
                ra.append('')
                continue
        # chú thích dòng
        i = dong.find('//')
        if i >= 0:
            dong = dong[:i]
        # mở khối chú thích
        j = dong.find('/*')
        if j >= 0:
            if '*/' in dong[j:]:
                k = dong.index('*/', j) + 2
                dong = dong[:j] + ' ' * (k - j) + dong[k:]
            else:
                dong = dong[:j]
                trong_khoi_ct = True
        # chuỗi (kể cả chuỗi nội suy) — thay bằng khoảng trắng
        dong = re.sub(r'"(?:[^"\\]|\\.)*"', lambda m: ' ' * len(m.group(0)), dong)
        dong = re.sub(r"'(?:[^'\\]|\\.)*'", lambda m: ' ' * len(m.group(0)), dong)
        ra.append(dong)
    return ra


def do_sau(dong_list):
    """Độ sâu ngoặc { } TẠI ĐẦU mỗi dòng."""
    sau = []
    d = 0
    for l in dong_list:
        sau.append(d)
        d += l.count('{') - l.count('}')
    return sau


def thanh_vien_lop(dong_list):
    """Tên thành viên ở độ sâu 2 (trong namespace + class) — bỏ qua để tránh báo oan."""
    ten = set()
    sau = do_sau(dong_list)
    for i, l in enumerate(dong_list):
        if sau[i] > 3:
            continue
        m = re.search(r'\b([A-Za-z_]\w*)\s*(?:\{\s*get|=>|;)', l)
        if m:
            ten.add(m.group(1))
    return ten


def soi_tep(duong):
    goc = open(duong, encoding='utf-8-sig').read()
    dong = loc_chuoi_va_chu_thich(goc)
    sau = do_sau(dong)
    tv = thanh_vien_lop(dong)
    loi = []

    for i, l in enumerate(dong):
        m = KHAI_VAR.match(l) or KHAI_KIEU.match(l)
        if not m:
            continue
        ten = m.group(1)
        if ten in TU_KHOA or ten in tv or len(ten) < 2:
            continue

        # Tìm ngược lên, DỪNG khi ra khỏi khối chứa khai báo — đó là ranh giới phương thức.
        muc = sau[i]
        for j in range(i - 1, -1, -1):
            if sau[j] < muc:
                break                      # đã ra khỏi khối chứa khai báo
            if re.search(r'\b' + re.escape(ten) + r'\b', dong[j]):
                loi.append((j + 1, ten, i + 1, dong[j].strip()[:90]))
                break
    return loi


def main():
    tong = 0
    for thu_muc, _, tep in os.walk(GOC):
        if any(b in thu_muc.replace('\\', '/') + '/' for b in BO_QUA_DUONG):
            continue
        for t in tep:
            if not t.endswith('.cs'):
                continue
            d = os.path.join(thu_muc, t)
            for dong_dung, ten, dong_khai, chu in soi_tep(d):
                rel = os.path.relpath(d, GOC)
                print(f"{rel}:{dong_dung}: dùng '{ten}' TRƯỚC khai báo ở dòng {dong_khai} (CS0841)")
                print(f"    {chu}")
                tong += 1
    print(f"DUNG TRUOC KHAI BAO: {tong}")
    return 0


if __name__ == '__main__':
    sys.exit(main())
