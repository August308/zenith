# -*- coding: utf-8 -*-
"""Rút một mẫu tin nhắn THẬT của tác giả từ bản xuất dữ liệu Claude, để làm tập kiểm tra bổ sung cho bộ phân loại.

Vì sao có tệp này: Zenith chưa có đủ người dùng thật (CSDL mới ~13 tin). Tin tác giả từng gõ cho một trợ lý AI khác là
văn bản do người thật viết, lúc viết không hề nghĩ tới bộ lọc — đúng kiểu gõ không dấu, viết tắt, câu nối tiếp cụt
mà dữ liệu sinh thiếu. Giới hạn (ghi trong báo cáo): một người viết, và là tin gửi trợ lý chung chứ không phải ô chat
tài liệu — nên đây là kiểm tra BỔ SUNG, không thay tập niêm phong.

Luật chọn được chốt TRƯỚC khi chạy mô hình lên mẫu, và cố định hạt giống — không chọn tay tin nào:
  1. Chỉ tin của người dùng (sender = human), lấy phần chữ; tin chỉ có tệp đính kèm thì bỏ.
  2. Bỏ tin dài hơn 300 ký tự hoặc nhiều hơn 3 dòng: gần như toàn là log, mã, đặc tả dán vào — không phải kiểu tin gõ
     vào ô chat. (300 ký tự ≈ phân vị 84 của độ dài tin.)
  3. Bỏ tin có dấu hiệu dán log/mã (```, Traceback, "PS C:\\", "error CS"…) hoặc là tin hệ thống chèn vào phiên
     ("Tool loaded.", đường dẫn /mnt/user-data, thẻ <system-reminder>).
  4. Bỏ tin có thứ giống khoá API, email hay số điện thoại — mẫu này sẽ được đọc và gán nhãn, không cần dữ liệu đó.
  5. Bỏ trùng (so chữ thường, gộp khoảng trắng), xếp thứ tự rồi rút ngẫu nhiên N tin với hạt giống cố định.

Chạy:  python rut_tin_claude.py du-lieu/that-claude-export.zip.zip      → du-lieu/that-claude-mau.csv (cột text, nhan, ghi_chu)
       Tập kiểm tra thứ hai, KHÔNG trùng tập đầu (tập đầu đã bị xem lỗi khi làm bản 1.1 nên chỉ còn là tập phát triển):
       python rut_tin_claude.py <xuất> --hat-giong 20261213 --loai-tru du-lieu/that-claude-mau.csv --ra du-lieu/that-claude-kiem-tra.csv
Đầu vào là dữ liệu cá nhân: .gitignore chặn mọi tệp du-lieu/that* — kể cả tệp đầu ra.
"""
import argparse
import csv
import json
import random
import re
import sys
import zipfile
from pathlib import Path

THU_MUC = Path(__file__).resolve().parent
HAT_GIONG = 20261212
DO_DAI_TOI_DA = 300
SO_DONG_TOI_DA = 3

DAU_HIEU_BO = ["```", "traceback", "ps c:\\", "error cs", "exception:", "/mnt/user-data", "<system-reminder",
               "<pasted_content", "tool loaded."]
MAU_NHAY_CAM = [
    re.compile(r"\bsk-[A-Za-z0-9_-]{10,}"),            # khoá kiểu OpenAI/OpenRouter
    re.compile(r"\bAIza[0-9A-Za-z_-]{20,}"),           # khoá Google
    re.compile(r"\bgh[pousr]_[A-Za-z0-9]{20,}"),        # token GitHub
    re.compile(r"[\w.+-]+@[\w-]+\.[\w.]+"),             # email
    re.compile(r"(?<!\d)(?:\+84|0)\d{9,10}(?!\d)"),     # số điện thoại Việt Nam
    re.compile(r"(?i)\b(password|mật khẩu|mat khau)\s*[:=]"),
]


def doc_hoi_thoai(duong: Path) -> list:
    if duong.suffix.lower() == ".json":
        return json.loads(duong.read_text(encoding="utf-8"))
    with zipfile.ZipFile(duong) as z:
        ten = next(n for n in z.namelist() if n.endswith("conversations.json"))
        return json.loads(z.read(ten).decode("utf-8"))


def van_ban(tin: dict) -> str:
    phan = [k.get("text", "") for k in (tin.get("content") or []) if k.get("type") == "text"]
    return ("\n".join(p for p in phan if p) or tin.get("text") or "").strip()


def ly_do_bo(t: str) -> str | None:
    if not t:
        return "rong"
    if len(t) > DO_DAI_TOI_DA or t.count("\n") + 1 > SO_DONG_TOI_DA:
        return "dai"
    thuong = t.lower()
    if any(d in thuong for d in DAU_HIEU_BO):
        return "log_ma_he_thong"
    if any(m.search(t) for m in MAU_NHAY_CAM):
        return "nhay_cam"
    return None


def main() -> None:
    ap = argparse.ArgumentParser()
    ap.add_argument("xuat", type=Path, help="bản xuất Claude (.zip) hoặc conversations.json")
    ap.add_argument("--so-tin", type=int, default=200)
    ap.add_argument("--ra", type=Path, default=THU_MUC / "du-lieu" / "that-claude-mau.csv")
    ap.add_argument("--hat-giong", type=int, default=HAT_GIONG)
    ap.add_argument("--loai-tru", type=Path, action="append", default=[],
                    help="CSV mẫu đã rút trước đó: tin trong đó không được rút lại (so chữ thường)")
    args = ap.parse_args()

    loai_tru = set()
    for duong in args.loai_tru:
        with open(duong, encoding="utf-8-sig") as f:
            loai_tru |= {" ".join(d["text"].split()).lower() for d in csv.DictReader(f)}

    dem = {"tong": 0, "rong": 0, "dai": 0, "log_ma_he_thong": 0, "nhay_cam": 0, "trung": 0, "da_rut": 0}
    da_thay, kho = set(), []
    for hoi_thoai in doc_hoi_thoai(args.xuat):
        for tin in hoi_thoai.get("chat_messages") or []:
            if tin.get("sender") != "human":
                continue
            dem["tong"] += 1
            t = van_ban(tin)
            ly_do = ly_do_bo(t)
            if ly_do:
                dem[ly_do] += 1
                continue
            t = " ".join(t.split())   # gộp xuống dòng/khoảng trắng: một tin = một hàng CSV
            khoa = t.lower()
            if khoa in da_thay:
                dem["trung"] += 1
                continue
            da_thay.add(khoa)
            if khoa in loai_tru:
                dem["da_rut"] += 1
                continue
            kho.append(t)

    kho.sort()
    mau = random.Random(args.hat_giong).sample(kho, min(args.so_tin, len(kho)))
    args.ra.parent.mkdir(parents=True, exist_ok=True)
    with open(args.ra, "w", encoding="utf-8-sig", newline="") as f:
        w = csv.writer(f)
        w.writerow(["text", "nhan", "ghi_chu"])
        for t in mau:
            w.writerow([t, "", ""])
    print(f"Tin người dùng: {dem['tong']} · bỏ: rỗng/chỉ tệp {dem['rong']}, dài {dem['dai']}, "
          f"log/mã/hệ thống {dem['log_ma_he_thong']}, nhạy cảm {dem['nhay_cam']}, trùng {dem['trung']}, "
          f"đã có trong mẫu trước {dem['da_rut']}")
    print(f"Đủ điều kiện: {len(kho)} · rút {len(mau)} tin (hạt giống {args.hat_giong}) → {args.ra}")


if __name__ == "__main__":
    for _l in (sys.stdout, sys.stderr):
        if hasattr(_l, "reconfigure"):
            _l.reconfigure(encoding="utf-8", errors="replace")
    main()
