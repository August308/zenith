# -*- coding: utf-8 -*-
# Tạo migration viết tay: cập nhật snapshot + sinh Designer từ snapshot mới.
#
# 🔧 (2026-09-29, đợt 20) ĐƯỜNG DẪN suy ra từ vị trí tệp này, không còn ghi cứng.
# Bản cũ ghi cứng '/home/claude/z2/Zenith-skeleton-final/ZenithFinal/...' — một workspace đã
# không còn tồn tại. Hậu quả: gọi snapshot() là FileNotFoundError ngay dòng đầu, nên công cụ
# hỗ trợ viết migration đã CHẾT trong im lặng suốt mấy đợt mà không ai biết, vì nó không nằm
# trong check_all.sh nên không có gì chạy thử nó.
import os
import sys
import json

_DAY = os.path.dirname(os.path.abspath(__file__))          # tools/kiem-tra
_GOC = os.path.dirname(os.path.dirname(_DAY))              # gốc solution
MIG = os.path.join(_GOC, 'Zenith.Infrastructure', 'Migrations') + os.sep

# Thất bại NGAY và NÓI RÕ, thay vì để FileNotFoundError nổ ở chỗ khác. Suy đường dẫn sai mà
# im lặng thì người dùng công cụ sẽ tưởng snapshot không có thuộc tính nào cần thêm.
if not os.path.isdir(MIG):
    sys.exit('mig.py: khong thay thu muc Migrations tai ' + MIG)


def snapshot():
    # utf-8-sig: snapshot do EF sinh ra CÓ BOM. Đọc bằng utf-8 thường thì ký tự đầu thành
    # '﻿' và mọi phép so mốc neo ở đầu tệp đều trượt.
    return open(MIG + 'AppDbContextModelSnapshot.cs', encoding='utf-8-sig').read()


def save_snapshot(s):
    open(MIG + 'AppDbContextModelSnapshot.cs', 'w', encoding='utf-8').write(s)


def insert_before(s, anchor, text):
    assert s.count(anchor) == 1, anchor[:80]
    return s.replace(anchor, text + anchor)


def designer(migid, cls):
    s = snapshot()
    d = s.replace(
        '    [DbContext(typeof(AppDbContext))]\n    partial class AppDbContextModelSnapshot : ModelSnapshot\n    {\n        protected override void BuildModel(ModelBuilder modelBuilder)',
        f'    [DbContext(typeof(AppDbContext))]\n    [Migration("{migid}")]\n    partial class {cls}\n    {{\n        /// <inheritdoc />\n        protected override void BuildTargetModel(ModelBuilder modelBuilder)')
    if 'using Microsoft.EntityFrameworkCore.Migrations;' not in d:
        d = d.replace('using Microsoft.EntityFrameworkCore.Metadata;\n',
                      'using Microsoft.EntityFrameworkCore.Metadata;\nusing Microsoft.EntityFrameworkCore.Migrations;\n')
    assert 'BuildTargetModel' in d
    # 🔧 (đợt 20) Kiểm phép replace ĐÃ ĂN. Không có dòng này thì mốc neo lệch một khoảng trắng
    # sẽ sinh ra một Designer vẫn mang tên AppDbContextModelSnapshot — hai lớp cùng tên trong
    # cùng namespace ⇒ CS0101, cả solution không biên dịch được, mà công cụ báo thành công.
    assert 'partial class ' + cls in d, 'moc neo dau lop khong khop — Designer se sai'
    assert 'AppDbContextModelSnapshot : ModelSnapshot' not in d
    open(MIG + migid + '.Designer.cs', 'w', encoding='utf-8').write(d)
