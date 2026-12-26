# -*- coding: utf-8 -*-
"""Học VÉC-TƠ TỪ tiếng Việt từ văn bản KHÔNG NHÃN — thêm ở bản 1.6 của bộ phân loại tin nhắn.

Vì sao: bộ đếm n-gram chỉ biết từ nó đã gặp trong dữ liệu có nhãn. "Vé tàu" không có trong dữ liệu thì với nó là chữ lạ, dù "vé xe" có hàng trăm câu. Véc-tơ từ học từ báo, bản dịch và bình
luận mạng (khoảng 45 triệu âm tiết, không cần ai gán nhãn) đặt "vé tàu" gần "vé xe", "trả góp" gần cả "tra gop" gõ không dấu, nên nhãn học được ở từ này lan sang từ kia.

Mỗi câu được học dưới ba dạng: âm tiết đã ghép cụm hai chữ (trả_góp), âm tiết rời, và bỏ dấu — người dùng gõ đủ cả ba kiểu.
Văn bản của tập khoá 8 KHÔNG nằm trong đây.

Cần:   pip install gensim ; lệnh unar (mở tệp .rar của kho VNTC). Đầu ra: du-lieu/vec-tu.npz. Mất khoảng 30 phút trên hai lõi CPU.
Chạy:  python hoc_vec_to.py [thư mục chứa kho]      (sau gom_du_lieu.py, trước huan_luyen.py)
"""
import csv
import io
import random
import re
import subprocess
import sys
import tarfile
import tempfile
import zipfile
from multiprocessing import Pool
from pathlib import Path

import numpy as np

import huan_luyen as h
from gom_du_lieu import bo_dau

KHO_VAN_BAN = {"VNTC": ("duyvuleo/VNTC", "533a3d6"), "generalcorpus": ("tienhapt/generalcorpus", "dd036d5"), "word_embeddings": ("undertheseanlp/word_embeddings", "1b5b734")}
CHIEU, SO_TU, HE_SO = 64, 20000, 2e-4


def tach_cau(s):
    ra = []
    for c in re.split(r"[.!?…\n;:]+", s):
        t = h.tach_am_tiet(h.chuan_hoa(c))
        if len(t) >= 3:
            ra.append(" ".join(t[:80]))
    return ra


def doc_vntc(p):
    try:
        return tach_cau(Path(p).read_bytes().decode("utf-16"))
    except UnicodeError:
        return []


def gom(kho, ra):
    def git(ten, *a):
        d = kho / ten
        if not d.exists():
            subprocess.run(["git", "clone", "-q", "--filter=blob:none", "--no-checkout", f"https://github.com/{KHO_VAN_BAN[ten][0]}.git", str(d)], check=True)
        return subprocess.run(["git", "-C", str(d), *a], capture_output=True, check=True).stdout

    with Pool() as p, tempfile.TemporaryDirectory() as tam, open(ra, "w", encoding="utf-8") as f:
        rar = Path(tam) / "a.rar"
        rar.write_bytes(git("VNTC", "show", KHO_VAN_BAN["VNTC"][1] + ":Data/10Topics/Ver1.1/Train_Full.rar"))
        subprocess.run(["unar", "-q", "-o", tam + "/vntc", str(rar)], check=True, stdout=subprocess.DEVNULL)
        zip_ = zipfile.ZipFile(io.BytesIO(git("generalcorpus", "show", KHO_VAN_BAN["generalcorpus"][1] + ":corpus270vn.zip")))
        tar = tarfile.open(fileobj=io.BytesIO(git("word_embeddings", "archive", KHO_VAN_BAN["word_embeddings"][1], "corpus")))
        bao = [re.sub(r"\n+", " ", tar.extractfile(m).read().decode("utf-8", "ignore")) for m in tar.getmembers() if m.isfile()]
        for ham, ds in ((doc_vntc, [str(x) for x in Path(tam, "vntc").rglob("*.txt")]), (tach_cau, zip_.read("corpus270.vn").decode("utf-8", "ignore").split("\n")), (tach_cau, bao)):
            for cau in p.imap(ham, ds, chunksize=200):
                f.writelines(c + "\n" for c in cau)
        # Câu tiếng Việt đã có trong dữ liệu huấn luyện, lặp ba lần: để véc-tơ biết cả giọng gõ vội mà báo không có.
        with open(h.THU_MUC / "du-lieu" / "cong-khai-huan-luyen.csv", encoding="utf-8") as g:
            chat = [d["text"] for d in csv.DictReader(g) if d["nguon"].endswith("_vi") or d["nguon"] in ("quy_che", "viquad", "d2l_bai_tap")]
        for _ in range(3):
            for t in chat:
                f.writelines(c + "\n" for c in tach_cau(t))


def xuat(kv, dich):
    """Giữ SO_TU từ gặp nhiều nhất, trừ véc-tơ trung bình, lượng tử về số nguyên 8 bit; hệ số mỗi từ gồm cả trọng số a/(a+tần suất) để từ quá phổ biến ("là", "của") không lấn át."""
    tu = kv.index_to_key[:SO_TU]
    dv = lambda a: a / np.maximum(np.linalg.norm(a, axis=1, keepdims=True), 1e-9)
    v = dv(kv.vectors[:SO_TU].astype(np.float64))
    v = dv(v - v.mean(0))
    so = np.array([kv.get_vecattr(t, "count") for t in tu], float)
    buoc = np.abs(v).max(1) / 127
    he_so = (buoc * HE_SO / (HE_SO + so / so.sum())).astype(np.float32)
    np.savez_compressed(dich, tu=np.array(tu), q=np.round(v / buoc[:, None]).astype(np.int8), he_so=he_so)


def main():
    from gensim.models import Word2Vec
    from gensim.models.phrases import Phrases
    kho = Path(sys.argv[1]).resolve() if len(sys.argv) > 1 else h.THU_MUC / "kho"
    with tempfile.TemporaryDirectory() as tam:
        a, b = Path(tam, "van-ban.txt"), Path(tam, "hoc.txt")
        gom(kho, a)

        class Cau:
            def __iter__(self):
                with open(a, encoding="utf-8") as f:
                    for l in f:
                        yield l.split()

        cum = Phrases(Cau(), min_count=25, threshold=0.22, scoring="npmi", delimiter="_", max_vocab_size=30_000_000).freeze()
        r = random.Random(0)
        with open(b, "w", encoding="utf-8") as f:
            for c in Cau():
                g = " ".join(cum[c])
                f.write(g + "\n")
                if r.random() < .6:
                    f.write(" ".join(c) + "\n")
                if r.random() < .35:
                    f.write(bo_dau(g) + "\n")
        m = Word2Vec(corpus_file=str(b), vector_size=CHIEU, window=6, min_count=25, sg=1, negative=8, sample=1e-4, epochs=4, workers=2, seed=0)
    xuat(m.wv, h.THU_MUC / "du-lieu" / "vec-tu.npz")


if __name__ == "__main__":
    main()
