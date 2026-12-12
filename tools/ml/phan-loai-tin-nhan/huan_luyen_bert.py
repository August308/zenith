# -*- coding: utf-8 -*-
"""Bản 2 — CHỈ ĐỂ SO SÁNH: fine-tune một mô hình BERT tiếng Việt (mặc định ViSoBERT) cho cùng bài toán 4 nhãn,
trên GPU NVIDIA của máy August, rồi đo trên CÙNG các tập và CÙNG luật chặn với bản 1.

Vì sao bản 2 không chạy trên web: Render gói miễn phí ~512 MB RAM, không GPU. Một mô hình BERT base nặng vài trăm MB và
mất hàng chục mili-giây mỗi tin trên CPU — so với 662 KB và 14 µs của bản 1. Script này đo đúng các con số đó để báo cáo
trả lời được câu "sao không dùng mô hình lớn hơn" bằng số liệu, không bằng cảm tính.

Công bằng khi so:
  • Cùng dữ liệu huấn luyện (du-lieu/mau.csv), cùng tập tay, cùng tập niêm phong (băm SHA-256 kiểm như bản 1).
  • Cùng luật chặn (1 − p(hoc_tap) ≥ τ) và cùng cách chọn τ (chặn nhầm hoc_tap ≤ 1%) — dùng thẳng hàm của huan_luyen.py.
  • Chọn epoch tốt nhất và τ trên phần kiểm định CHIA THEO MẪU CÂU (mẫu ở phần kiểm định không có lúc huấn luyện),
    không bao giờ trên tập tay hay tập niêm phong.
  • Bản 1 chọn τ trên kiểm định chéo 5 phần; bản 2 chỉ một lần chia 85/15 (huấn luyện BERT 5 lần cho 5 phần thì lâu).

Chạy (máy có GPU NVIDIA — xem README.md mục "Bản 2"):
    (Windows: thay "python" bằng .venv-ml\\Scripts\\python.exe — xem README mục Bản 2)
    python huan_luyen_bert.py --thu-nhanh          # 1 phút: kiểm cài đặt chạy trọn từ đầu tới cuối
    python huan_luyen_bert.py --mo-niem-phong      # huấn luyện thật + đo cả tập niêm phong — MỘT lần, tham số mặc định
    python huan_luyen_bert.py                      # (tuỳ chọn) chỉ đo tập tay, khi thử cấu hình khác
"""
import argparse
import hashlib
import json
import math
import os
import random
import sys
import time
import unicodedata
from datetime import datetime, timezone
from pathlib import Path

# Windows: khi đẩy kết quả ra tệp (> log.txt), Python ghi theo bảng mã của máy (cp1258) và vỡ ở "τ", "≤", "★"…
# Ép UTF-8 cho stdout/stderr để chạy được cả khi chuyển hướng; ra cửa sổ console thì vốn đã là Unicode.
for _luong in (sys.stdout, sys.stderr):
    if hasattr(_luong, "reconfigure"):
        _luong.reconfigure(encoding="utf-8", errors="replace")

# transformers 5.x mặc định use_kernels=True: mỗi lần đổi train()/eval() lại hỏi Hugging Face Hub để tải "hub kernels"
# (mã biên dịch sẵn của bên thứ ba, kernels-community). Hệ quả đã gặp trên máy August: mạng chập một nhịp sau epoch 1
# là cả lượt huấn luyện đổ (ValueError "could not verify publisher trust status"). Ngoài ra kết quả còn phụ thuộc mạng,
# và đó là chạy mã tải về mà không ai duyệt. Tắt hẳn: chỉ dùng phép tính chuẩn của PyTorch, lượt chạy chỉ cần mạng ở lần
# đầu tải trọng số mô hình. transformers 4.x không biết biến này và bỏ qua, nên không phá bản cũ.
os.environ.setdefault("USE_HUB_KERNELS", "NO")
os.environ.setdefault("HF_HUB_DISABLE_SYMLINKS_WARNING", "1")   # Windows không bật Developer Mode: cảnh báo vô hại

try:
    import numpy as np
    from sklearn.metrics import f1_score
    from sklearn.model_selection import GroupShuffleSplit
except ImportError as _loi:
    # Báo bằng một câu thay vì traceback dài — lỗi này gần như luôn là chưa cài requirements-bert.txt vào đúng venv.
    raise SystemExit(f"Thiếu thư viện {_loi.name!r}. Chạy: .\\.venv-ml\\Scripts\\python.exe -m pip install -r requirements-bert.txt "
                     "(README.md, mục Bản 2).")

import huan_luyen as hl  # dùng chung đọc dữ liệu, luật chặn, chọn τ, đánh giá ⇒ hai bản đo bằng một thước

# Thứ tự nhãn TRÙNG bản 1 (sklearn xếp theo chữ cái) để mọi hàm đánh giá dùng chung được ma trận xác suất.
LOP = ["chen_lenh", "hoc_tap", "lac_de", "xa_giao"]
THU_MUC_MO_HINH = hl.THU_MUC / "mo-hinh-bert"   # vài trăm MB — đã chặn trong .gitignore
HAT_GIONG = 20261210


def chuan_hoa_nhe(s: str) -> str:
    """Chỉ NFKC + gộp khoảng trắng. KHÔNG hạ chữ thường, không đổi chữ số, không thay emoji như bản 1: bộ tách từ của
    BERT đã học trên văn bản mạng xã hội có những thứ đó, làm thay nó là bỏ bớt thông tin."""
    return " ".join(unicodedata.normalize("NFKC", s).split())


def chia_theo_mau(X, y, nhom, ti_le_kiem=0.15, hat=HAT_GIONG):
    gss = GroupShuffleSplit(n_splits=1, test_size=ti_le_kiem, random_state=hat)
    tr, va = next(gss.split(X, y, nhom))
    # Chắc chắn không mẫu câu nào nằm ở cả hai phía — điều kiện để con số kiểm định đo được khả năng gặp kiểu câu mới.
    assert not ({nhom[i] for i in tr} & {nhom[i] for i in va})
    return list(tr), list(va)


def trong_so_can_bang(y_idx, so_lop=4):
    """Giống class_weight="balanced" của bản 1: n / (k · n_c)."""
    dem = np.bincount(y_idx, minlength=so_lop).astype(float)
    return (len(y_idx) / (so_lop * np.maximum(dem, 1))).tolist()


# ────────────────────────── Phần dùng PyTorch (nạp lười để phần còn lại test được trên máy không có torch) ──────────────
def du_doan(mh, tok, X, thiet_bi, max_len, bf16, lo=128):
    import torch
    mh.eval()
    ra = []
    with torch.inference_mode():
        for i in range(0, len(X), lo):
            enc = tok([chuan_hoa_nhe(t) for t in X[i:i + lo]], truncation=True, max_length=max_len, padding=True,
                      return_tensors="pt").to(thiet_bi)
            with torch.autocast(device_type="cuda", dtype=torch.bfloat16, enabled=bf16):
                logits = mh(**enc).logits
            ra.append(torch.softmax(logits.float(), dim=-1).cpu().numpy())
    return np.concatenate(ra) if ra else np.zeros((0, len(LOP)))


def do_toc_do(mh, tok, X, thiet_bi, max_len, so_tin=200):
    """ms/tin khi xử lý TỪNG TIN MỘT — đúng cách ô chat gọi bộ lọc (không gom lô)."""
    import torch
    mh.eval()
    mau = [chuan_hoa_nhe(t) for t in (X * (so_tin // max(1, len(X)) + 1))[:so_tin]]
    with torch.inference_mode():
        for t in mau[:10]:  # làm nóng: lần đầu CUDA/oneDNN mất thời gian khởi tạo, không tính
            mh(**tok(t, truncation=True, max_length=max_len, return_tensors="pt").to(thiet_bi))
        if thiet_bi == "cuda":
            torch.cuda.synchronize()
        t0 = time.perf_counter()
        for t in mau:
            mh(**tok(t, truncation=True, max_length=max_len, return_tensors="pt").to(thiet_bi))
        if thiet_bi == "cuda":
            torch.cuda.synchronize()
    return (time.perf_counter() - t0) * 1000 / len(mau)


def huan_luyen_bert(args, X_tr, y_tr, X_va, y_va):
    try:
        import torch
    except ImportError:
        raise SystemExit("Chưa cài PyTorch trong venv này. Cài bản CÓ CUDA trước, rồi mới cài requirements-bert.txt "
                         "(README.md, mục Bản 2).")
    try:
        from transformers import AutoModelForSequenceClassification, AutoTokenizer
    except ImportError:
        raise SystemExit("Chưa cài transformers. Chạy: .\\.venv-ml\\Scripts\\python.exe -m pip install -r requirements-bert.txt")

    random.seed(HAT_GIONG); np.random.seed(HAT_GIONG); torch.manual_seed(HAT_GIONG)
    thiet_bi = "cuda" if torch.cuda.is_available() else "cpu"
    if thiet_bi == "cpu" and not args.cho_phep_cpu:
        raise SystemExit("Không thấy GPU CUDA. Kiểm: python -c \"import torch; print(torch.cuda.is_available())\" — "
                         "nếu False là đang dùng bản PyTorch không có CUDA (xem README.md mục Bản 2). "
                         "Muốn chạy chậm trên CPU thì thêm --cho-phep-cpu.")
    bf16 = thiet_bi == "cuda" and torch.cuda.is_bf16_supported()
    ten_gpu = torch.cuda.get_device_name(0) if thiet_bi == "cuda" else "CPU"
    print(f"Thiết bị: {ten_gpu}{' · bf16' if bf16 else ''}")

    tok = AutoTokenizer.from_pretrained(args.mo_hinh)
    mh = AutoModelForSequenceClassification.from_pretrained(
        args.mo_hinh, num_labels=len(LOP), id2label=dict(enumerate(LOP)), label2id={l: i for i, l in enumerate(LOP)})
    mh.to(thiet_bi)

    y_tr_idx = np.array([LOP.index(n) for n in y_tr])
    ham_mat = torch.nn.CrossEntropyLoss(
        weight=torch.tensor(trong_so_can_bang(y_tr_idx), dtype=torch.float32, device=thiet_bi))
    toi_uu = torch.optim.AdamW(mh.parameters(), lr=args.lr, weight_decay=0.01)
    so_buoc = math.ceil(len(X_tr) / args.batch) * args.epoch
    khoi_dong = max(1, int(0.1 * so_buoc))
    # Tăng tuyến tính 10% bước đầu rồi giảm tuyến tính về 0 — tự viết bằng LambdaLR cho khỏi phụ thuộc hàm của
    # transformers (tên/hành vi từng đổi giữa các bản lớn).
    lich = torch.optim.lr_scheduler.LambdaLR(
        toi_uu, lambda b: (b + 1) / khoi_dong if b < khoi_dong else max(0.0, (so_buoc - b) / max(1, so_buoc - khoi_dong)))

    rng = np.random.default_rng(HAT_GIONG)
    tot = {"f1": -1.0}
    t0 = time.perf_counter()
    for ep in range(args.epoch):
        mh.train()
        thu_tu = rng.permutation(len(X_tr))
        tong_mat, so_lo = 0.0, 0
        for i in range(0, len(thu_tu), args.batch):
            chi_so = thu_tu[i:i + args.batch]
            enc = tok([chuan_hoa_nhe(X_tr[j]) for j in chi_so], truncation=True, max_length=args.max_len,
                      padding=True, return_tensors="pt").to(thiet_bi)
            nhan = torch.as_tensor(y_tr_idx[chi_so], device=thiet_bi)
            with torch.autocast(device_type="cuda", dtype=torch.bfloat16, enabled=bf16):
                logits = mh(**enc).logits
            mat = ham_mat(logits.float(), nhan)
            mat.backward()
            torch.nn.utils.clip_grad_norm_(mh.parameters(), 1.0)
            toi_uu.step(); lich.step(); toi_uu.zero_grad(set_to_none=True)
            tong_mat += mat.item(); so_lo += 1
        P_va = du_doan(mh, tok, X_va, thiet_bi, args.max_len, bf16)
        f1 = f1_score(y_va, [LOP[k] for k in P_va.argmax(1)], labels=LOP, average="macro", zero_division=0)
        print(f"  epoch {ep + 1}/{args.epoch}: loss {tong_mat / max(1, so_lo):.4f} · F1 macro kiểm định (theo mẫu) {f1:.4f}")
        if f1 > tot["f1"]:
            # Giữ bản tốt nhất trên CPU — chọn theo phần kiểm định chia theo mẫu, không nhìn tập tay/niêm phong.
            tot = {"f1": f1, "epoch": ep + 1, "trang_thai": {k: v.detach().cpu().clone() for k, v in mh.state_dict().items()},
                   "P_va": P_va}
    giay = time.perf_counter() - t0
    mh.load_state_dict(tot["trang_thai"])
    so_tham_so = sum(p.numel() for p in mh.parameters())
    if thiet_bi == "cuda":
        print(f"  VRAM cao nhất: {torch.cuda.max_memory_allocated() / 2**30:.2f} GB")
    return mh, tok, {"thiet_bi": ten_gpu, "bf16": bf16, "giay_huan_luyen": giay, "epoch_tot": tot["epoch"],
                     "f1_kiem_dinh": tot["f1"], "so_tham_so": so_tham_so,
                     "vram_gb": (torch.cuda.max_memory_allocated() / 2**30) if thiet_bi == "cuda" else None}, tot["P_va"], thiet_bi, bf16


# ────────────────────────── Báo cáo (thuần Python — test được không cần GPU) ──────────────────────────
def doc_chi_so_ban_1():
    try:
        return json.loads(hl.DICH_MO_HINH.read_text(encoding="utf-8")).get("chi_so", {})
    except (OSError, ValueError):
        return {}


def viet_bao_cao(args, tau, kq_va, kq_tay, kq_np, kq_that, tt, Xn, yn, duong_ra: Path):
    v1 = doc_chi_so_ban_1()
    def o(d, k, pct=False):
        if not d or k not in d:
            return "—"
        return f"{d[k]:.1%}" if pct else f"{d[k]:.3f}"

    d = [f"# Bản 2 (so sánh): fine-tune `{args.mo_hinh}`", "",
         f"Sinh lúc {datetime.now(timezone.utc):%Y-%m-%d %H:%M} UTC bằng `huan_luyen_bert.py`"
         + (" — **chạy thử nhanh, số liệu KHÔNG dùng được**" if args.thu_nhanh else "") + ".", "",
         "## Cấu hình", "",
         f"- Thiết bị: {tt['thiet_bi']}{' (bf16)' if tt['bf16'] else ''} · {tt['so_tham_so'] / 1e6:.0f} triệu tham số"
         + (f" · VRAM cao nhất {tt['vram_gb']:.2f} GB" if tt.get('vram_gb') else ""),
         f"- {args.epoch} epoch, lô {args.batch}, lr {args.lr}, độ dài tối đa {args.max_len} token, trọng số lớp cân bằng.",
         f"- Huấn luyện {tt['giay_huan_luyen']:.0f} s; epoch tốt nhất {tt['epoch_tot']} theo F1 kiểm định chia theo mẫu "
         f"({tt['f1_kiem_dinh']:.4f}).",
         f"- τ = **{tau}** (cùng cách chọn với bản 1: nhỏ nhất mà chặn nhầm `hoc_tap` ≤ {hl.CHAN_NHAM_TOI_DA:.0%} trên kiểm định).",
         "", "## So với bản 1 (TF-IDF n-gram ký tự + hồi quy logistic)", "",
         "| Tập đo | Bản | F1 macro | Chặn nhầm câu hỏi học | Chặn được tin không phải học |", "|---|---|---|---|---|"]
    for ten, khoa, kq in [("Tập viết tay (240)", "tap_tay", kq_tay), ("Tập niêm phong (123)", "tap_niem_phong", kq_np),
                          ("Tin nhắn thật", "tap_that", kq_that)]:
        if kq is None and khoa not in v1:
            continue
        d.append(f"| {ten} | 1 | {o(v1.get(khoa), 'f1_macro')} | {o(v1.get(khoa), 'chan_nham_hoc_tap', True)} | "
                 f"{o(v1.get(khoa), 'chan_duoc_tin_khong_hoc', True)} |")
        d.append(f"| {ten} | **2** | {o(kq, 'f1_macro')} | {o(kq, 'chan_nham_hoc_tap', True)} | "
                 f"{o(kq, 'chan_duoc_tin_khong_hoc', True)} |")
    d += ["", "## Chi phí chạy", "",
          "| | Bản 1 | Bản 2 |", "|---|---|---|",
          f"| Kích thước | 662 KB (JSON) | {tt.get('mb_dia', float('nan')):.0f} MB "
          f"{'(ước lượng float32, không ghi ra đĩa)' if tt.get('mb_uoc_luong') else '(safetensors)'} |",
          f"| Thời gian mỗi tin, CPU 1 luồng | 0.014 ms (C#) | {tt.get('ms_cpu', float('nan')):.1f} ms |",
          f"| Thời gian mỗi tin, GPU | — | {tt.get('ms_gpu', float('nan')):.1f} ms |",
          "| Chạy được trên Render miễn phí (~512 MB, không GPU) | Có | Không thực tế |", ""]
    if kq_va:
        d += hl.bang_danh_gia("Kiểm định chia theo mẫu (dùng chọn epoch và τ)", kq_va, LOP)
    if kq_tay:
        d += hl.bang_danh_gia("Tập viết tay", kq_tay, LOP)
    if kq_np:
        d += hl.bang_danh_gia("Tập niêm phong (đo một lần)", kq_np, LOP)
        d += ["### Lỗi của bản 2 trên tập niêm phong", "", "| Tin | Thật | Dự đoán | Quyết định ở τ |", "|---|---|---|---|"]
        for t, a, b, q in zip(Xn, yn, kq_np["du_doan"], kq_np["quyet_dinh"]):
            if a != b or (q != hl.NHAN_CHO_QUA) != (a != hl.NHAN_CHO_QUA):
                d.append(f"| {t.replace('|', '¦')} | `{a}` | `{b}` | {'**CHẶN**' if q != hl.NHAN_CHO_QUA else 'cho qua'} |")
        d.append("")
    if kq_that:
        d += hl.bang_danh_gia("Tin nhắn thật đã gán nhãn", kq_that, LOP)
    duong_ra.write_text("\n".join(d), encoding="utf-8")


def bo_du_lieu(kq):
    return None if kq is None else {k: v for k, v in kq.items() if k not in ("du_doan", "quyet_dinh")}


def main():
    try:
        sys.stdout.reconfigure(encoding="utf-8")  # chuyển hướng ra tệp trên Windows (> log.txt) không lỗi dấu
    except (AttributeError, ValueError):
        pass
    ap = argparse.ArgumentParser()
    ap.add_argument("--mo-hinh", default="uitnlp/visobert",
                    help="mô hình trên Hugging Face (mặc định ViSoBERT — học trên văn bản mạng xã hội tiếng Việt; "
                         "thử thêm: xlm-roberta-base)")
    ap.add_argument("--epoch", type=int, default=4)
    ap.add_argument("--batch", type=int, default=32, help="hết VRAM thì giảm xuống 16")
    ap.add_argument("--lr", type=float, default=3e-5)
    ap.add_argument("--max-len", type=int, default=64, help="tin chat hiếm khi quá 64 token; tin dài bị cắt đuôi")
    ap.add_argument("--that", type=Path, help="CSV tin nhắn thật đã gán nhãn (cột text, nhan)")
    ap.add_argument("--mo-niem-phong", action="store_true", help="đo thêm tập niêm phong (chỉ một lần, khi đã chốt)")
    ap.add_argument("--thu-nhanh", action="store_true", help="600 tin, 1 epoch — chỉ để kiểm cài đặt")
    ap.add_argument("--cho-phep-cpu", action="store_true")
    ap.add_argument("--khong-luu", action="store_true", help="không ghi mô hình ra đĩa")
    args = ap.parse_args()

    X, y, nhom = hl.doc_csv(hl.THU_MUC / "du-lieu" / "mau.csv", can_mau=True)
    Xt, yt, _ = hl.doc_csv(hl.THU_MUC / "du-lieu" / "tay_kiem_tra.csv")
    tr, va = chia_theo_mau(X, y, nhom)
    if args.thu_nhanh:
        rng = random.Random(HAT_GIONG)
        tr, va = rng.sample(tr, min(600, len(tr))), rng.sample(va, min(200, len(va)))
        args.epoch = 1
    X_tr, y_tr = [X[i] for i in tr], [y[i] for i in tr]
    X_va, y_va = [X[i] for i in va], [y[i] for i in va]
    print(f"Huấn luyện {len(X_tr)} tin, kiểm định {len(X_va)} tin (mẫu câu không trùng nhau)")

    mh, tok, tt, P_va, thiet_bi, bf16 = huan_luyen_bert(args, X_tr, y_tr, X_va, y_va)
    tau = hl.chon_nguong(P_va, y_va, LOP)
    kq_va = hl.danh_gia(P_va, y_va, LOP, tau)
    kq_tay = hl.danh_gia(du_doan(mh, tok, Xt, thiet_bi, args.max_len, bf16), yt, LOP, tau)

    kq_np, Xn, yn = None, [], []
    if args.mo_niem_phong:
        duong = hl.THU_MUC / "du-lieu" / "tay_niem_phong.csv"
        bam = hashlib.sha256(duong.read_bytes()).hexdigest()
        assert bam == hl.BAM_NIEM_PHONG, f"Tập niêm phong đã bị sửa (sha256 {bam})"
        Xn, yn, _ = hl.doc_csv(duong)
        kq_np = hl.danh_gia(du_doan(mh, tok, Xn, thiet_bi, args.max_len, bf16), yn, LOP, tau)
    kq_that = None
    if args.that:
        Xr, yr, _ = hl.doc_csv(args.that)
        kq_that = hl.danh_gia(du_doan(mh, tok, Xr, thiet_bi, args.max_len, bf16), yr, LOP, tau)

    # Chi phí chạy: GPU (nếu có) và CPU MỘT luồng — máy chủ nhỏ như Render không có nhiều lõi để dành cho bộ lọc.
    import torch
    if thiet_bi == "cuda":
        tt["ms_gpu"] = do_toc_do(mh, tok, Xt, "cuda", args.max_len)
    mh.to("cpu")  # dời hẳn sang CPU (không chép) — sau bước này không cần GPU nữa, đỡ tốn thêm VRAM
    so_luong_cu = torch.get_num_threads()
    torch.set_num_threads(1)
    tt["ms_cpu"] = do_toc_do(mh, tok, Xt, "cpu", args.max_len, so_tin=100)
    torch.set_num_threads(so_luong_cu)

    if not args.khong_luu and not args.thu_nhanh:
        mh.save_pretrained(THU_MUC_MO_HINH)
        tok.save_pretrained(THU_MUC_MO_HINH)
        tt["mb_dia"] = sum(f.stat().st_size for f in THU_MUC_MO_HINH.rglob("*") if f.is_file()) / 2**20
    else:
        tt["mb_dia"] = tt["so_tham_so"] * 4 / 2**20  # ước lượng float32 khi không ghi ra đĩa
        tt["mb_uoc_luong"] = True

    (hl.THU_MUC / "bao-cao").mkdir(exist_ok=True)
    viet_bao_cao(args, tau, kq_va, kq_tay, kq_np, kq_that, tt, Xn, yn, hl.THU_MUC / "bao-cao" / "ket-qua-bert.md")
    (hl.THU_MUC / "bao-cao" / "ket-qua-bert.json").write_text(json.dumps({
        "mo_hinh": args.mo_hinh, "tau": tau, "thong_tin": tt, "kiem_dinh": bo_du_lieu(kq_va), "tap_tay": bo_du_lieu(kq_tay),
        "tap_niem_phong": bo_du_lieu(kq_np), "tap_that": bo_du_lieu(kq_that), "thu_nhanh": args.thu_nhanh,
    }, ensure_ascii=False, indent=1), encoding="utf-8")

    print(f"τ = {tau} · tập tay: F1 {kq_tay['f1_macro']:.3f}, chặn nhầm {kq_tay['chan_nham_hoc_tap']:.1%}, "
          f"chặn được {kq_tay['chan_duoc_tin_khong_hoc']:.1%}")
    if kq_np:
        print(f"Niêm phong: F1 {kq_np['f1_macro']:.3f}, chặn nhầm {kq_np['chan_nham_hoc_tap']:.1%}, "
              f"chặn được {kq_np['chan_duoc_tin_khong_hoc']:.1%}")
    print(f"Mỗi tin: GPU {tt.get('ms_gpu', float('nan')):.1f} ms · CPU 1 luồng {tt['ms_cpu']:.1f} ms · "
          f"{tt['mb_dia']:.0f} MB. Báo cáo: bao-cao/ket-qua-bert.md")
    if args.thu_nhanh:
        # In đúng Python đang chạy: gõ "python" trơn trên Windows là Python chung của máy, không có thư viện của venv.
        print("Chạy thử xong — cài đặt ổn. Số F1 ở trên chỉ để kiểm cài đặt (600 tin, 1 epoch), không dùng cho báo cáo.")
        print(f"Lượt thật, dùng đúng Python này: \"{sys.executable}\" huan_luyen_bert.py"
              "   (PowerShell: & $py huan_luyen_bert.py — README mục Bản 2)")


if __name__ == "__main__":
    main()
