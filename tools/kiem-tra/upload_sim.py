# -*- coding: utf-8 -*-
# Mô phỏng phép KIỂM CHỮ KÝ TỆP khi tải tài liệu lên (siết ở đợt 17), chạy trên tệp ZIP/PDF
# dựng THẬT chứ không phải chuỗi byte bịa — vì câu hỏi cần trả lời là "tệp .docx do công cụ
# thật sinh ra có lọt qua không", mà chuyện đó phụ thuộc vào thứ tự các mục bên trong ZIP.
#
# Vì sao mô phỏng: nếu siết quá tay thì người dùng tải tệp hợp lệ lên bị từ chối — hỏng kiểu
# im lặng và chỉ lộ ra khi đang trình bày trước hội đồng.
import io
import zipfile

SO_BYTE_SOI = 4096
SO_BYTE_CUOI = 64 * 1024

def la_pdf(dau):
    return len(dau) >= 4 and dau[:4] == b"%PDF"

CO_TIEU_DE_MUC = 30   # kich thuoc tieu de muc cuc bo cua ZIP; ten muc bat dau ngay sau do

def co_muc_bat_dau_bang(khoi, tien_to):
    """NEO vao ten muc that, khong tim chuoi con tu do.

    Ban dau chi hoi "4096 byte dau co chua chuoi word/ khong" — qua long: mot thu muc nen chua
    keywords/, password/ hay crossword/ deu lot qua, dung loai tep phep kiem nay sinh ra de chan.
    """
    vi_tri = 0
    while vi_tri + CO_TIEU_DE_MUC < len(khoi):
        tim = khoi.find(b"PK\x03\x04", vi_tri)
        if tim < 0:
            return False
        dau_ten = tim + CO_TIEU_DE_MUC
        if khoi[dau_ten:dau_ten + len(tien_to)] == tien_to:
            return True
        vi_tri = tim + 4
    return False

CO_BAN_GHI_TT = 46   # kich thuoc ban ghi thu muc trung tam; ten muc bat dau ngay sau do

def co_ten_sau_chu_ky(khoi, chu_ky, co_tieu_de, tien_to):
    vi_tri = 0
    while vi_tri + co_tieu_de < len(khoi):
        tim = khoi.find(chu_ky, vi_tri)
        if tim < 0:
            return False
        dau_ten = tim + co_tieu_de
        if khoi[dau_ten:dau_ten + len(tien_to)] == tien_to:
            return True
        vi_tri = tim + 4
    return False

def co_ten_trong_bang_thu_muc(khoi, tien_to):
    """Bang thu muc trung tam o CUOI tep liet ke ten MOI muc, bat ke chung nam dau."""
    return co_ten_sau_chu_ky(khoi, b"PK\x01\x02", CO_BAN_GHI_TT, tien_to)

def la_docx(dau, cuoi=b""):
    if len(dau) < 4 or dau[:4] != b"PK\x03\x04":
        return False
    # 🔧 (dot 18) CHI nhan [Content_Types].xml, BO nhanh word/.
    # Neo chan duoc ZIP TINH CO co muc keywords/ password/, nhung khong chan duoc nguoi CO Y dat
    # ten muc la "word/x.exe". [Content_Types].xml la muc BAT BUOC theo dac ta Open XML, ten co
    # dinh, moi cong cu tao .docx deu phai ghi.
    # 🔧 (dot 18) Soi CA phan dau LAN phan cuoi. Chi soi 4096 byte dau la KHONG an toan: neu
    # cong cu ghi mot anh truoc [Content_Types].xml — va anh that nao cung lon hon 4KB, lai la
    # JPEG/PNG nen khong nen them duoc — thi muc bat buoc ay nam o byte thu 100.000 va phep kiem
    # TU CHOI mot tep Word hoan toan hop le. Hong kieu do te hon ca lo hong dang va.
    return co_muc_bat_dau_bang(dau, b"[Content_Types].xml") \
        or co_ten_trong_bang_thu_muc(cuoi, b"[Content_Types].xml")

def soi(du_lieu, ext):
    dau = du_lieu[:SO_BYTE_SOI]
    if ext == ".pdf":
        return la_pdf(dau)
    cuoi = du_lieu[-SO_BYTE_CUOI:] if len(du_lieu) > SO_BYTE_CUOI else du_lieu
    return la_docx(dau, cuoi)

def docx(muc, do_don=0):
    """Dựng DOCX với thứ tự mục cho trước; do_don = số byte đệm vào document.xml."""
    buf = io.BytesIO()
    noi_dung = {
        "[Content_Types].xml": "<Types/>",
        "_rels/.rels": "<Relationships/>",
        "word/document.xml": "<document>" + ("x" * do_don) + "</document>",
    }
    with zipfile.ZipFile(buf, "w", zipfile.ZIP_DEFLATED) as z:
        for ten in muc:
            z.writestr(ten, noi_dung[ten])
    return buf.getvalue()

def ok(ten, dieu_kien):
    print(("PASS " if dieu_kien else "FAIL ") + ten)

# ── Tệp hợp lệ phải LỌT QUA ─────────────────────────────────────────────────
ok("docx thu tu chuan",
   soi(docx(["[Content_Types].xml", "_rels/.rels", "word/document.xml"]), ".docx"))
ok("docx ghi _rels truoc",
   soi(docx(["_rels/.rels", "word/document.xml", "[Content_Types].xml"]), ".docx"))
ok("docx ghi word/ truoc (van co [Content_Types].xml)",
   soi(docx(["word/document.xml", "[Content_Types].xml", "_rels/.rels"]), ".docx"))

# Tệp lớn: nội dung nén của mục đầu đẩy các dấu vết sau xuống xa. Đây chính là lý do soi 4096
# byte chứ không phải 4 — và cũng là chỗ dễ đặt ngưỡng hụt nhất.
lon = docx(["_rels/.rels", "word/document.xml", "[Content_Types].xml"], do_don=2_000_000)
ok("docx 2MB van lot qua", soi(lon, ".docx"))
print("   vi tri dau vet dau tien trong tep 2MB:",
      min(x for x in (lon.find(b"[Content_Types].xml"), lon.find(b"word/")) if x >= 0))

# PDF thật
ok("pdf that", soi(b"%PDF-1.7\n%\xe2\xe3\xcf\xd3\n" + b"A" * 9000, ".pdf"))

# ── Tệp giả mạo phải BỊ CHẶN ────────────────────────────────────────────────
# Đây là ca mà bản đợt 15 KHÔNG chặn được: nén mã độc rồi đổi đuôi thành .docx.
gia = io.BytesIO()
with zipfile.ZipFile(gia, "w") as z:
    z.writestr("payload.exe", "MZ" + "A" * 50_000)
gia = gia.getvalue()
ok("zip gia mao .docx bi chan", not soi(gia, ".docx"))
ok("   (va bản chỉ kiểm PK thì KHÔNG chặn được — đây là lỗ đã vá)",
   gia[:4] == b"PK\x03\x04")

ok("exe doi ten .pdf bi chan", not soi(b"MZ\x90\x00" + b"A" * 5000, ".pdf"))
ok("exe doi ten .docx bi chan", not soi(b"MZ\x90\x00" + b"A" * 5000, ".docx"))
ok("tep rong bi chan", not soi(b"", ".pdf") and not soi(b"", ".docx"))
ok("tep 3 byte bi chan", not soi(b"%PD", ".pdf"))
ok("pdf that nhung doi duoi thanh docx -> chan", not soi(b"%PDF-1.7\n" + b"A" * 100, ".docx"))
ok("docx that nhung doi duoi thanh pdf -> chan",
   not soi(docx(["[Content_Types].xml", "word/document.xml"]), ".pdf"))

# ── Không soi được thì TỪ CHỐI, không phải cho qua ───────────────────────────
# Luồng không tua lại được ⇒ hàm đọc trả mảng rỗng ⇒ mọi phép kiểm trả false.
ok("khong soi duoc thi tu choi", not soi(b"", ".pdf") and not soi(b"", ".docx"))

# ── 🔧 (dot 17, sau luot soi doc lap) NEO theo ten muc ──────────────────────
# Loi do agent soi doc lap tim ra: "word/" tim tu do trong 4096 byte dau qua long.
for ten_muc in ("keywords/ghi-chu.txt", "password/list.txt", "crossword/puzzle.dat"):
    gia = io.BytesIO()
    with zipfile.ZipFile(gia, "w") as z:
        z.writestr(ten_muc, "A" * 2000)
        z.writestr("payload.exe", "MZ" + "A" * 20_000)
    gia = gia.getvalue()
    ok("zip co muc '%s' KHONG duoc coi la docx" % ten_muc, not soi(gia, ".docx"))

# Chu "word" nam trong NOI DUNG (khong nen) cung khong duoc tinh
gia = io.BytesIO()
with zipfile.ZipFile(gia, "w", zipfile.ZIP_STORED) as z:
    z.writestr("ghi-chu.txt", "tai lieu nay noi ve word/ va [Content_Types].xml")
gia = gia.getvalue()
ok("chu trong NOI DUNG khong duoc tinh la ten muc", not soi(gia, ".docx"))

# Va cac tep docx that VAN phai lot qua sau khi neo
# ── 🔧 (dot 18) DOCX THAT CO ANH LON — ca suyt lam hong chuc nang tai tai lieu ─
# Neu chi soi 4096 byte dau: cong cu nao ghi anh TRUOC [Content_Types].xml se lam muc bat buoc
# ay nam o byte thu ~100.000, va phep kiem TU CHOI mot tep Word hoan toan hop le. Moi anh that
# deu lon hon 4KB va la JPEG/PNG nen khong nen them duoc, nen day KHONG phai ca hiem.
import os as _os

def docx_co_anh(co_anh):
    """DOCX voi anh KHONG NEN DUOC ghi TRUOC [Content_Types].xml — thu tu xau nhat."""
    buf = io.BytesIO()
    with zipfile.ZipFile(buf, "w", zipfile.ZIP_DEFLATED) as z:
        z.writestr("_rels/.rels", "<Relationships/>")
        z.writestr("word/media/anh.jpg", _os.urandom(co_anh))
        z.writestr("word/document.xml", "<document/>")
        z.writestr("[Content_Types].xml", "<Types/>")
    return buf.getvalue()

for co in (10_000, 100_000, 2_000_000):
    d = docx_co_anh(co)
    vt = d.find(b"[Content_Types].xml")
    ok("docx that co anh %s byte van lot (muc bat buoc o byte %s)" % (f"{co:,}", f"{vt:,}"),
       soi(d, ".docx"))
    ok("   (va xac nhan no NAM NGOAI 4096 byte dau -> chi soi dau la se tu choi oan)",
       vt >= SO_BYTE_SOI)

# ── 🔧 (dot 18) CO Y dat ten muc "word/" phai BI CHAN ───────────────────────
gia = io.BytesIO()
with zipfile.ZipFile(gia, "w") as z:
    z.writestr("word/x.exe", "MZ" + "A" * 30_000)
gia = gia.getvalue()
ok("CO Y dat ten muc word/ -> bi chan", not soi(gia, ".docx"))

gia = io.BytesIO()
with zipfile.ZipFile(gia, "w") as z:
    z.writestr("word/document.xml", "<fake/>")
    z.writestr("payload.exe", "MZ" + "A" * 30_000)
gia = gia.getvalue()
ok("gia mao word/document.xml ma thieu [Content_Types].xml -> bi chan", not soi(gia, ".docx"))

# Va docx THAT (luon co [Content_Types].xml) van phai lot, o moi thu tu
ok("docx that van lot sau khi neo (thu tu 1)",
   soi(docx(["[Content_Types].xml", "_rels/.rels", "word/document.xml"]), ".docx"))
ok("docx that van lot sau khi neo (thu tu 2)",
   soi(docx(["_rels/.rels", "word/document.xml", "[Content_Types].xml"]), ".docx"))
ok("docx that van lot sau khi neo (thu tu 3)",
   soi(docx(["word/document.xml", "[Content_Types].xml", "_rels/.rels"]), ".docx"))
ok("docx 2MB van lot sau khi neo",
   soi(docx(["_rels/.rels", "word/document.xml", "[Content_Types].xml"], do_don=2_000_000), ".docx"))

# ── 🆕 (2026-10-07, đợt 23) PPTX ──────────────────────────────────────────────────────
# PPTX cũng là gói Open XML nên đi chung phép kiểm với DOCX. Hai điều phải giữ: (1) PPTX thật
# lọt qua kể cả khi tệp nặng vì hình — mục [Content_Types].xml lúc đó chỉ còn tìm được ở bảng thư
# mục cuối tệp; (2) mã C# thật sự coi .pptx là gói Open XML, tức là CÓ đọc phần cuối tệp cho nó.
# Điều (2) đọc từ mã nguồn: quên đổi một chỗ thì PPTX nhiều hình bị từ chối oan mà mô phỏng
# bằng Python vẫn xanh.
import os, random
def pptx(so_slide, byte_hinh=0, types_truoc=True):
    buf = io.BytesIO()
    with zipfile.ZipFile(buf, "w", zipfile.ZIP_DEFLATED) as z:
        if types_truoc: z.writestr("[Content_Types].xml", "<Types/>")
        if byte_hinh:
            # Hình JPEG không nén thêm được ⇒ dùng byte ngẫu nhiên để ZIP không ép nhỏ lại.
            z.writestr("ppt/media/image1.jpeg", random.Random(1).randbytes(byte_hinh))
        z.writestr("ppt/presentation.xml", "<presentation/>")
        for i in range(1, so_slide + 1):
            z.writestr("ppt/slides/slide%d.xml" % i, "<sld>noi dung %d</sld>" % i)
        if not types_truoc: z.writestr("[Content_Types].xml", "<Types/>")
    return buf.getvalue()

ok("pptx that lot qua", soi(pptx(12), ".pptx"))
ok("pptx 3MB hinh, [Content_Types].xml ghi CUOI van lot (nho bang thu muc cuoi tep)",
   soi(pptx(40, byte_hinh=3_000_000, types_truoc=False), ".pptx"))
ok("zip gia mao .pptx (khong co [Content_Types].xml) bi chan",
   not soi(gia, ".pptx"))

_GOC = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
_SRC = open(os.path.join(_GOC, "Zenith.Application", "Features", "Documents", "Commands",
                         "UploadDocumentCommand.cs"), encoding="utf-8-sig").read()
ok("ma C#: .pptx duoc coi la goi Open XML", 'ext == ".docx" || ext == ".pptx"' in _SRC)
ok("ma C#: goi Open XML nao cung duoc doc phan cuoi tep", "var kyTuCuoi = laGoiOpenXml" in _SRC)
_EXT = open(os.path.join(_GOC, "Zenith.Infrastructure", "Services", "Documents",
                         "DocumentTextExtractor.cs"), encoding="utf-8-sig").read()
ok("ma C#: bo rut chu co nhanh pptx", '"pptx"' in _EXT and "DocTuPptx(" in _EXT)
ok("ma C#: slide doc theo SlideIdList, khong theo SlideParts", "SlideIdList" in _EXT and ".SlideParts" not in
   "\n".join(l for l in _EXT.split("\n") if not l.strip().startswith("//")))
