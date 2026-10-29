# -*- coding: utf-8 -*-
# Mô phỏng WordShooterRules. Câu hỏi cần trả lời KHÔNG phải "hàm có chạy không" mà là
# "con số sinh ra có chơi được không" — một sàn thời gian đặt hụt thì thẻ dài trở thành thẻ
# bất khả thi, và kiểu hỏng đó chỉ lộ ra khi người chơi thật ngồi trước màn hình.
MAX_ANSWER = 20
MIN_PROMPT = 2
MAX_PROMPT = 500
MAX_HINT = 200
MAX_LEVEL = 8
PER_LEVEL = 3
CAP_ON_SCREEN = 5
GOLDEN_NTH = 5
BASE = 100
TIME_BONUS = 50
GOLD_MUL = 2
STREAK_PER = 10
STREAK_CAP = 5


def level_for(destroyed):
    if destroyed < 0:
        destroyed = 0
    return min(destroyed // PER_LEVEL + 1, MAX_LEVEL)


def max_on_screen(level):
    level = max(1, level)
    return min(2 + (level - 1) // 2, CAP_ON_SCREEN)


def min_fall(n):
    n = max(1, n)
    return 3.0 + 0.2 * n


def fall_seconds(level, n, known):
    level = max(1, level)
    n = max(1, n)
    s = 9.0 + 0.25 * n - 0.6 * (level - 1) - (1.5 if known else 0.0)
    s = max(s, min_fall(n))
    return min(s, 20.0)


def is_golden(i):
    return i > 0 and i % GOLDEN_NTH == 0


def lam_tron_nua_len(x):
    """Lam tron NUA LEN, giong Math.round cua JS va MidpointRounding.AwayFromZero cua .NET.

    round() cua Python lam tron VE SO CHAN (banker's rounding) y nhu Math.Round mac dinh cua .NET:
    round(22.5) = 22 nhung round(23.5) = 24. Dung no o day thi mo phong lech voi JS o dung cac moc
    x,5 — va luc do khong biet ben nao moi la ben sai.
    """
    import math
    return math.floor(x + 0.5)


def points(golden, ratio, streak):
    ratio = min(1.0, max(0.0, ratio))
    streak = max(0, streak)
    d = BASE + lam_tron_nua_len(TIME_BONUS * ratio) + min(streak, STREAK_CAP) * STREAK_PER
    return d * GOLD_MUL if golden else d


def normalize(s):
    if s is None or not s.strip():
        return ""
    out, vua_trang = [], False
    for c in s.strip():
        if c.isspace():
            if not vua_trang:
                out.append(" ")
            vua_trang = True
            continue
        vua_trang = False
        out.append(c)
    return "".join(out).lower()


def matches(typed, answer):
    a = normalize(answer)
    return a != "" and normalize(typed) == a


def is_playable(prompt, answer):
    p = (prompt or "").strip()
    a = (answer or "").strip()
    if len(p) < MIN_PROMPT or len(p) > MAX_PROMPT:
        return False
    if len(a) == 0 or len(a) > MAX_ANSWER:
        return False
    if normalize(p) == normalize(a):
        return False
    return True


def ok(ten, dieu_kien):
    print(("PASS " if dieu_kien else "FAIL ") + ten)


# ── Sàn thời gian phải ĐỦ GÕ, đây là phép kiểm quan trọng nhất của tệp này ───────────
# Mốc tham chiếu: 300 ký tự/phút = 5 ký tự/giây là mức gõ KHÁ NHANH của sinh viên.
# Nếu ở cấp cao nhất mà tốc độ đòi hỏi vượt mức đó thì thẻ là bất khả thi, không phải khó.
print("== san thoi gian co du go khong (cap toi da) ==")
for n in (1, 3, 5, 10, 15, 20):
    giay = fall_seconds(MAX_LEVEL, n, known=True)   # ca xấu nhất: cấp cao + thẻ đã vững
    toc_do = n / giay
    ok("dap an %2d ky tu: %.1fs -> %.1f ky tu/giay (phai <= 5)" % (n, giay, toc_do),
       toc_do <= 5.0)

print("== va o cap 1 phai that thoai mai (<= 2.5 ky tu/giay) ==")
for n in (1, 5, 10, 20):
    giay = fall_seconds(1, n, known=False)
    ok("dap an %2d ky tu: %.1fs -> %.1f ky tu/giay" % (n, giay, n / giay), n / giay <= 2.5)

# ── Đơn điệu: lên cấp không bao giờ được DỄ hơn ─────────────────────────────────────
print("== len cap khong bao gio de hon ==")
loi = []
for n in (1, 5, 10, 20):
    for lv in range(1, MAX_LEVEL):
        if fall_seconds(lv + 1, n, False) > fall_seconds(lv, n, False):
            loi.append((n, lv))
ok("thoi gian roi giam dan (hoac bang) theo cap, moi do dai", not loi)

print("== dap an dai hon luon duoc nhieu thoi gian hon (hoac bang) ==")
loi = []
for lv in range(1, MAX_LEVEL + 1):
    for n in range(1, MAX_ANSWER):
        if fall_seconds(lv, n + 1, False) < fall_seconds(lv, n, False):
            loi.append((lv, n))
ok("khong co ca dap an dai lai roi nhanh hon", not loi)

print("== the da vung khong bao gio roi cham hon the chua chac ==")
loi = [(lv, n) for lv in range(1, MAX_LEVEL + 1) for n in range(1, MAX_ANSWER + 1)
       if fall_seconds(lv, n, True) > fall_seconds(lv, n, False)]
ok("known=True luon <= known=False", not loi)

# ── Cấp độ & số vật thể ─────────────────────────────────────────────────────────────
print("== cap do ==")
ok("0 the pha -> cap 1", level_for(0) == 1)
ok("2 the -> van cap 1", level_for(2) == 1)
ok("3 the -> cap 2", level_for(3) == 2)
ok("chan tran o cap %d" % MAX_LEVEL, level_for(10_000) == MAX_LEVEL)
ok("so am khong lam am cap", level_for(-5) == 1)
ok("cap khong bao gio giam khi pha them",
   all(level_for(i + 1) >= level_for(i) for i in range(0, 200)))

print("== so vat the cung luc ==")
ok("cap 1 -> 2 vat the", max_on_screen(1) == 2)
ok("cap 2 -> 2", max_on_screen(2) == 2)
ok("cap 3 -> 3", max_on_screen(3) == 3)
ok("chan tran %d" % CAP_ON_SCREEN, max_on_screen(99) == CAP_ON_SCREEN)
ok("cap 0 hoac am khong lam so vat the < 2", max_on_screen(0) == 2 and max_on_screen(-3) == 2)
ok("khong bao gio giam khi len cap",
   all(max_on_screen(i + 1) >= max_on_screen(i) for i in range(1, 50)))

# ── Thuyền vàng ─────────────────────────────────────────────────────────────────────
print("== thuyen vang ==")
ok("luot dau tien KHONG phai thuyen vang", not is_golden(0))
ok("luot thu %d la thuyen vang" % GOLDEN_NTH, is_golden(GOLDEN_NTH))
vang = [i for i in range(20) if is_golden(i)]
ok("trong 20 luot co dung %d thuyen vang (%s)" % (20 // GOLDEN_NTH - 1, vang),
   len(vang) == 20 // GOLDEN_NTH - 1)

# ── Chấm điểm ───────────────────────────────────────────────────────────────────────
print("== cham diem ==")
ok("ban cham ma dung (0 thuong, 0 chuoi) = %d" % BASE, points(False, 0, 0) == BASE)
ok("ban nhanh nhat = %d" % (BASE + TIME_BONUS), points(False, 1, 0) == BASE + TIME_BONUS)
ok("thuyen vang nhan doi", points(True, 1, 0) == (BASE + TIME_BONUS) * GOLD_MUL)
ok("chuoi bi chan tran", points(False, 0, 99) == BASE + STREAK_CAP * STREAK_PER)
ok("ti le ngoai [0,1] bi kep", points(False, -5, 0) == BASE and points(False, 9, 0) == BASE + TIME_BONUS)
ok("chuoi am khong tru diem", points(False, 0, -9) == BASE)
# Tính chất PHẢI giữ: bắn sai = 0, nên cham-dung luon hon nhanh-sai.
ok("ban cham ma DUNG luon hon ban nhanh ma SAI (0 diem)", points(False, 0, 0) > 0)
ok("diem luon tang theo thoi gian con lai",
   all(points(False, r / 10, 0) <= points(False, (r + 1) / 10, 0) for r in range(10)))

# ── So đáp án ───────────────────────────────────────────────────────────────────────
# ── LAM TRON o moc x,5 phai giong nhau ba ben (C#, JS, Python) ──────────────────────
# ratio = 0,45 -> 50*0,45 = 22,5. Banker's rounding cho 22, nua-len cho 23.
ok("moc 22,5 lam tron LEN thanh 23 (khop Math.round cua JS)",
   points(False, 0.45, 0) == BASE + 23)
ok("moc 23,5 cung lam tron LEN thanh 24", lam_tron_nua_len(23.5) == 24)
ok("   (round() cua Python thi cho 22 va 24 — day chinh la cho tung lech)",
   round(22.5) == 22 and round(23.5) == 24)

print("== so dap an ==")
ok("khop hoa/thuong", matches("Photosynthesis", "photosynthesis"))
ok("khop khoang trang dau/cuoi", matches("  n log n  ", "n log n"))
ok("khoang trang gap doi van khop", matches("N  Log   N", "n log n"))
ok("tab va khoang trang coi nhu nhau", matches("n\tlog\tn", "n log n"))
ok("SAI DAU tieng Viet -> KHONG khop (co y)", not matches("hoc may", "học máy"))
ok("dung dau tieng Viet -> khop", matches("Học Máy", "học máy"))
ok("go thieu chu -> khong khop", not matches("photosynthesi", "photosynthesis"))
ok("go them chu -> khong khop", not matches("photosynthesiss", "photosynthesis"))
ok("dap an rong thi khong the dung", not matches("", "") and not matches("gi cung duoc", "   "))
ok("go rong khong khop dap an that", not matches("", "cat"))
ok("None khong lam no ham", not matches(None, "cat") and not matches("cat", None))

# ── Thẻ chơi được ───────────────────────────────────────────────────────────────────
print("== the choi duoc ==")
ok("the binh thuong", is_playable("quang hop", "photosynthesis"))
ok("dap an dung %d ky tu -> con choi duoc" % MAX_ANSWER, is_playable("x", "a" * MAX_ANSWER) is False)
ok("   (vi goi nhac 1 ky tu < %d, kiem rieng ben duoi)" % MIN_PROMPT, True)
ok("dap an dung %d ky tu + goi nhac du dai -> choi duoc" % MAX_ANSWER,
   is_playable("goi nhac day du", "a" * MAX_ANSWER))
ok("dap an %d ky tu -> BI LOAI" % (MAX_ANSWER + 1),
   not is_playable("goi nhac day du", "a" * (MAX_ANSWER + 1)))
ok("dap an rong -> bi loai", not is_playable("goi nhac", ""))
ok("goi nhac qua ngan -> bi loai", not is_playable("a", "cat"))
ok("goi nhac TRUNG dap an -> bi loai", not is_playable("photosynthesis", "photosynthesis"))
ok("trung nhung khac hoa/thuong -> van bi loai", not is_playable("Photosynthesis", "photosynthesis"))
ok("None -> bi loai", not is_playable(None, None))
# Ca thật từ tài liệu học thuật — lý do luật 20 ký tự tồn tại
ok("'n log n' choi duoc", is_playable("do phuc tap trung binh cua quicksort", "n log n"))
ok("dinh nghia dai -> BI LOAI (dung y)",
   not is_playable("dieu kien cay AVL can bang",
                   "hieu chieu cao hai cay con khong vuot qua 1"))
ok("'1954' choi duoc", is_playable("Hiep dinh Geneve duoc ky nam nao", "1954"))


# ══════════════════════════════════════════════════════════════════════════════════════
# 🆕 (đợt 20) Mô phỏng WordPackExtraction.Filter — bộ LỌC đầu ra của AI.
#
# Câu hỏi cần trả lời: "với đầu ra thật của mô hình, bộ lọc giữ lại được bao nhiêu và có
# loại oan thẻ nào không". Loại oan tệ hơn cho lọt: cho lọt thì người chơi gặp một thẻ khó
# bắn, còn loại oan thì bộ 40 khái niệm còn 3 thẻ và người dùng kết luận game bị lỗi.
# ══════════════════════════════════════════════════════════════════════════════════════
MAX_PACK = 60

THIEU, DAI, CHUA, TRUNG = "ThieuNoiDung", "DapAnQuaDai", "GoiNhacChuaDapAn", "TrungDapAn"
PROMPT_DAI = "GoiNhacQuaDai"


def goi_nhac_chua_dap_an(prompt, answer):
    p, a = normalize(prompt), normalize(answer)
    if len(a) < 3:
        return False
    return a in p


def filter_cards(raw, max_cards=MAX_PACK):
    max_cards = max(1, max_cards)
    cards, loai, da_co, tong = [], {}, set(), 0

    def ghi(ly):
        loai[ly] = loai.get(ly, 0) + 1

    for pr, an, hi in raw:
        tong += 1
        prompt = (pr or "").strip()
        answer = (an or "").strip()

        if len(prompt) < MIN_PROMPT or len(answer) == 0:
            ghi(THIEU); continue
        if len(prompt) > MAX_PROMPT:
            ghi(PROMPT_DAI); continue
        if len(answer) > MAX_ANSWER:
            ghi(DAI); continue
        if goi_nhac_chua_dap_an(prompt, answer):
            ghi(CHUA); continue
        khoa = normalize(answer)
        if khoa in da_co:
            ghi(TRUNG); continue
        da_co.add(khoa)
        if not is_playable(prompt, answer):
            ghi(THIEU); da_co.discard(khoa); continue
        hint = (hi or "").strip()
        if len(hint) > MAX_HINT:
            hint = hint[:MAX_HINT]          # CAT, khong loai the
        cards.append((prompt, answer, hint if hint else None))
        if len(cards) >= max_cards:
            break
    return cards, tong, loai


print("== bo loc dau ra AI ==")

# Đầu ra THẬT điển hình của mô hình trên một tài liệu mạng máy tính: có thẻ tốt, có định
# nghĩa dài, có thẻ cho không, có thẻ trùng.
tho = [
    ("giao thuc van chuyen dam bao thu tu goi tin", "TCP", "3 ky tu"),
    ("so cong mac dinh cua HTTPS", "443", ""),
    ("giao thuc TCP la gi", "TCP", ""),                     # goi nhac chua dap an
    ("dieu kien de cay AVL can bang", "hieu chieu cao hai cay con khong vuot qua 1", ""),
    ("tang nao cua mo hinh OSI lo dinh tuyen", "tang mang", None),
    ("so cong mac dinh cua giao thuc web bao mat", "443", ""),   # trung 443
    ("", "UDP", ""),                                        # thieu prompt
    ("giao thuc khong dam bao thu tu", "udp", ""),
]
cards, tong, loai = filter_cards(tho)
ok("giu lai dung 4 the", len(cards) == 4)
ok("dem dung tong tho = 8", tong == 8)
ok("bat duoc 1 the 'goi nhac chua dap an'", loai.get(CHUA) == 1)
ok("bat duoc 1 the 'dap an qua dai'", loai.get(DAI) == 1)
ok("bat duoc 1 the 'trung dap an'", loai.get(TRUNG) == 1)
ok("bat duoc 1 the 'thieu noi dung'", loai.get(THIEU) == 1)
ok("hint rong -> None chu khong phai chuoi rong",
   cards[1][2] is None and cards[0][2] == "3 ky tu")
ok("giu NGUYEN thu tu AI sinh", [c[1] for c in cards] == ["TCP", "443", "tang mang", "udp"])

# Thẻ trùng bị loại KHÔNG được chiếm chỗ: 'udp' phải lọt dù 'UDP' đã bị loại vì thiếu prompt.
ok("the bi loai vi thieu prompt KHONG giu cho dap an",
   "udp" in [normalize(c[1]) for c in cards])

# ── Đáp án NGẮN không bị phép "chứa sẵn" loại oan ────────────────────────────────────
# Đây là ca dễ làm hỏng nhất: nếu bỏ điều kiện len(a) < 3 thì mọi thẻ ký hiệu toán bị loại.
ok("dap an 1 ky tu 'n' KHONG bi loai oan",
   not goi_nhac_chua_dap_an("so phan tu trong mang dau vao", "n"))
ok("dap an 2 ky tu 'pi' KHONG bi loai oan",
   not goi_nhac_chua_dap_an("ty so chu vi tren duong kinh", "pi"))
ok("nhung dap an 3 ky tu thi CO kiem",
   goi_nhac_chua_dap_an("giao thuc TCP hoat dong the nao", "tcp"))
ok("va van bi loai neu TRUNG y nguyen du ngan",
   not is_playable("n", "n"))

# ── Trần số thẻ ─────────────────────────────────────────────────────────────────────
nhieu = [("goi nhac so %d" % i, "dapan%d" % i, "") for i in range(100)]
cards, tong, loai = filter_cards(nhieu, max_cards=MAX_PACK)
ok("tran %d the" % MAX_PACK, len(cards) == MAX_PACK)
ok("dung o tran thi KHONG tinh phan con lai la bi loai", not loai)
cards, _, _ = filter_cards(nhieu, max_cards=0)
ok("max_cards=0 duoc keo len 1, khong tra ve rong", len(cards) == 1)

# ── Bộ rỗng / toàn rác ──────────────────────────────────────────────────────────────
cards, tong, loai = filter_cards([])
ok("dau vao rong -> bo rong, khong no", cards == [] and tong == 0 and not loai)
cards, tong, loai = filter_cards([(None, None, None), ("", "", "")])
ok("toan rac -> 0 the, 2 the bi loai", len(cards) == 0 and loai.get(THIEU) == 2)

# ── Đủ thẻ để chơi hay không (MinCardsToPlay) ──────────────────────────────────────
MIN_PLAY = 4
ok("4 the la du choi", len(filter_cards(tho)[0]) >= MIN_PLAY)
it = [("goi nhac mot", "aaa", ""), ("goi nhac hai", "bbb", "")]
ok("2 the -> KHONG du choi, phai bao nguoi dung", len(filter_cards(it)[0]) < MIN_PLAY)

# ── Tỉ lệ lọt thực tế: vì sao phải XIN GẤP RƯỠI ────────────────────────────────────
# Mô phỏng tài liệu học thuật: 40% khái niệm không rút được thành đáp án ngắn.
hoc_thuat = []
for i in range(30):
    if i % 5 < 2:
        hoc_thuat.append(("khai niem %d" % i, "dinh nghia rat dai khong the go kip %d" % i, ""))
    else:
        hoc_thuat.append(("goi nhac %d" % i, "dap%d" % i, ""))
cards, tong, loai = filter_cards(hoc_thuat)
ti_le = len(cards) / tong
ok("ti le lot ~60%% tren tai lieu hoc thuat (%.0f%%)" % (ti_le * 100), 0.5 <= ti_le <= 0.7)
ok("xin gap ruoi thi 20 the yeu cau -> con >= 15 sau loc",
   int(min(round(20 * 1.5), 60) * ti_le) >= 15)

# ══════════════════════════════════════════════════════════════════════════════════════
# 🔧 (đợt 20) HAI ĐIỂM MÙ của chính tệp này, tìm ra bằng cách làm hỏng cố ý (luật 2.4 bước 2).
# ══════════════════════════════════════════════════════════════════════════════════════
print("== hai diem mu da va ==")

# ── ĐIỂM MÙ 1: phép kiểm "the bi loai khong giu cho" là VÔ NGHIA ────────────────────
# Ca cũ dùng ("", "UDP", "") — thẻ đó rơi ở phép kiểm prompt rỗng, TRƯỚC khi đáp án được
# ghi vào tập đã-có, nên đường discard không bao giờ chạy. Bỏ discard đi mà mô phỏng vẫn
# xanh hết.
#
# Ca THẬT chạm được đường đó: prompt TRÙNG y nguyên đáp án, và đáp án dưới 3 ký tự nên
# phép "chứa sẵn" bỏ qua ⇒ lọt tới is_playable rồi mới bị loại ở đó.
chong_cho = [
    ("ab", "ab", ""),                      # bi loai o is_playable, SAU khi da ghi 'ab'
    ("chu cai dau bang chu cai", "ab", ""),  # phai LOT, vi cho chua bi chiem
]
cards, tong, loai = filter_cards(chong_cho)
ok("the bi loai o is_playable KHONG giu cho dap an (that su kiem duoc)",
   len(cards) == 1 and normalize(cards[0][1]) == "ab" and loai.get(THIEU) == 1)

# ── ĐIỂM MÙ 2: SÀN THỜI GIAN hiện là MÃ CHẾT ───────────────────────────────────────
# Đổi min_fall thành hằng số 4.0 mà mô phỏng vẫn xanh hết — nghĩa là chưa có phép kiểm nào
# chạm tới sàn. Lý do: MAX_LEVEL = 8 chặn mức giảm trước khi sàn kịp có tác dụng.
#
#   fall thấp nhất = 9.0 + 0.25n - 0.6*(8-1) - 1.5 = 3.3 + 0.25n
#   sàn            = 3.0 + 0.20n
#   hiệu           = 0.3 + 0.05n  > 0 với mọi n ≥ 1  ⇒ sàn KHÔNG BAO GIỜ chạm
#
# Sàn là lá chắn PHÒNG XA, không phải phép chặn đang hoạt động. Ghi rõ điều đó ở đây, và
# khoá bằng hai phép kiểm: nếu ai nâng MAX_LEVEL hay đổi hệ số thì một trong hai sẽ đỏ và
# nói luôn là sàn đã bắt đầu có tác dụng hay chưa.
san_chua_cham = all(
    fall_seconds(MAX_LEVEL, n, True) > min_fall(n)
    for n in range(1, MAX_ANSWER + 1)
)
ok("san thoi gian hien la LA CHAN PHONG XA, chua cham (dung nhu tinh toan)", san_chua_cham)

# Và dù sàn chưa chạm, mức thấp nhất THẬT vẫn phải gõ kịp: 5 ky tu/giay la muc go kha nhanh,
# nên doi hoi <= 3 ky tu/giay moi goi la choi duoc.
toi_te_nhat = [(n, fall_seconds(MAX_LEVEL, n, True)) for n in range(1, MAX_ANSWER + 1)]
ok("muc thap nhat that (cap %d, the da vung) van doi <= 3 ky tu/giay" % MAX_LEVEL,
   all(n / s <= 3.0 for n, s in toi_te_nhat))
print("   vi du: %d ky tu -> %.2f giay (%.2f ky tu/giay)"
      % (MAX_ANSWER, fall_seconds(MAX_LEVEL, MAX_ANSWER, True),
         MAX_ANSWER / fall_seconds(MAX_LEVEL, MAX_ANSWER, True)))

# ══════════════════════════════════════════════════════════════════════════════════════
# 🆕 (đợt 20, sau lượt soi độc lập) NHỊP SINH của ván ĐẤU — WordShooterRoomStore.BuildSchedule.
#
# Lỗi mà lượt soi tìm ra: nhịp CỐ ĐỊNH 2200 ms làm số vật thể cùng lúc CAO ở cấp thấp rồi
# GIẢM dần khi lên cấp — tức đường tăng khó chạy NGƯỢC, và vượt cả trần ngay đầu ván.
# Đây là phép kiểm bảo đảm công thức mới không lặp lại chuyện đó.
# ══════════════════════════════════════════════════════════════════════════════════════
MIN_GAP_MS = 900


def build_schedule(answer_lens, gap_co_dinh_ms=None):
    """Trả về [(chiSo, appearAtMs, fallMs)]. gap_co_dinh_ms != None ⇒ mô phỏng bản CŨ (hỏng)."""
    out, moc = [], 0.0
    for i, n in enumerate(answer_lens):
        cap = level_for(i)
        fall_ms = fall_seconds(cap, n, False) * 1000.0
        out.append((i, moc, fall_ms))
        if gap_co_dinh_ms is not None:
            moc += gap_co_dinh_ms
        else:
            moc += max(fall_ms / max_on_screen(cap), MIN_GAP_MS)
    return out


def dem_cung_luc(lich):
    """Số vật thể cùng lúc trên màn hình tại thời điểm mỗi thẻ xuất hiện."""
    ra = []
    for i, appear, fall in lich:
        song = sum(1 for (_j, a2, f2) in lich if a2 <= appear < a2 + f2)
        ra.append((level_for(i), song))
    return ra


print("== nhip sinh van dau ==")

# Trường hợp xấu nhất cho nhịp: mọi đáp án dài tối đa (thời gian rơi dài nhất).
dai = [MAX_ANSWER] * 20
moi = dem_cung_luc(build_schedule(dai))
cu = dem_cung_luc(build_schedule(dai, gap_co_dinh_ms=2200))

ok("cong thuc moi: KHONG BAO GIO vuot tran %d vat the" % CAP_ON_SCREEN,
   all(s <= CAP_ON_SCREEN for _c, s in moi))
ok("cong thuc moi: khong vuot MaxOnScreen(cap) qua 1 vat the",
   all(s <= max_on_screen(c) + 1 for c, s in moi))
ok("   (ban CU thi VUOT tran — day chinh la loi da va)",
   any(s > CAP_ON_SCREEN for _c, s in cu))
print("   cu:  cap1 -> %d vat the, cap8 -> %d" % (cu[0][1], cu[-1][1]))
print("   moi: cap1 -> %d vat the, cap8 -> %d" % (moi[0][1], moi[-1][1]))

# Đường tăng khó phải ĐI LÊN (hoặc phẳng), không đi xuống.
# 🔧 Dùng cấp CAO NHẤT THẬT SỰ ĐẠT ĐƯỢC, không ghim cứng "cấp 7".
# Bản đầu viết `if c >= 7` và NỔ ValueError vì ván 20 thẻ với PER_LEVEL = 6 chỉ tới cấp 4 —
# chính cú nổ đó làm lộ ra lỗi "cấp 5-8 là cấp chết" và dẫn tới việc hạ PER_LEVEL xuống 3.
cap_cao = max(c for c, _s in moi)
dau = max(s for c, s in moi if c <= 2)
cuoi = max(s for c, s in moi if c == cap_cao)
ok("cong thuc moi: so vat the cung luc TANG hoac bang khi len cap", cuoi >= dau)
# Bản CŨ (nhịp cố định): đỉnh nằm ở GIỮA ván rồi tụt, thay vì tăng dần tới cuối. Đo được:
#   cũ:  cấp 1→3 vật thể, cấp 3→7 (đỉnh), cấp 7→6   ⇒ vượt trần 5 và đỉnh sai chỗ
#   mới: cấp 1→2,          cấp 4→4,        cấp 7→5   ⇒ khớp MaxOnScreen(cấp), đỉnh ở cuối
def dinh_o_dau(d):
    theo = {}
    for c, x in d:
        theo[c] = max(theo.get(c, 0), x)
    cap_dinh = max(theo, key=lambda c: theo[c])
    return cap_dinh, max(theo), theo

cu_dinh, cu_cap_cuoi, cu_theo = dinh_o_dau(cu)
moi_dinh, moi_cap_cuoi, moi_theo = dinh_o_dau(moi)

ok("   (ban CU: dinh nam o GIUA van, khong phai cuoi)", cu_dinh < cu_cap_cuoi)
# MaxOnScreen di theo BAC DOI (cap 6 va 7 deu cho 5 vat the), nen dinh xuat hien o cap dau
# tien cua bac cuoi — doi dung == cap cuoi la sai phep do, khong phai sai cong thuc.
ok("cong thuc moi: dinh nam o BAC CUOI (cap >= %d)" % (moi_cap_cuoi - 1),
   moi_dinh >= moi_cap_cuoi - 1)
ok("cong thuc moi: khop MaxOnScreen(cap) tung cap (lech <= 1)",
   all(abs(moi_theo[c] - max_on_screen(c)) <= 1 for c in moi_theo))
print("   cu:  %s" % sorted(cu_theo.items()))
print("   moi: %s" % sorted(moi_theo.items()))

# ── DUONG TANG KHO PHAI DUNG DUOC TRONG MOT VAN ─────────────────────────────────────
# Day la phep kiem da THIEU, va vi thieu nen "cap chet" song sot.
CARDS_PER_ROUND = 20
cap_dat_duoc = level_for(CARDS_PER_ROUND - 1)
ok("van %d the phai dung >= 3/4 thang cap do (dat cap %d/%d)"
   % (CARDS_PER_ROUND, cap_dat_duoc, MAX_LEVEL),
   cap_dat_duoc >= MAX_LEVEL * 0.75)
ok("va phai cham duoc tran so vat the cung luc trong mot van",
   max_on_screen(cap_dat_duoc) == CAP_ON_SCREEN)
print("   so vat the cung luc di tu %d (cap 1) den %d (cap %d)"
      % (max_on_screen(1), max_on_screen(cap_dat_duoc), cap_dat_duoc))

# Đáp án ngắn: nhịp không được rơi xuống dưới sàn.
ngan = [3] * 20
lich_ngan = build_schedule(ngan)
khoang = [lich_ngan[i + 1][1] - lich_ngan[i][1] for i in range(len(lich_ngan) - 1)]
ok("dap an ngan: moi khoang cach >= san %d ms" % MIN_GAP_MS, all(k >= MIN_GAP_MS - 1e-9 for k in khoang))

# Thẻ đầu phải xuất hiện NGAY, không bắt người chơi nhìn màn hình trống.
ok("the dau tien xuat hien o moc 0", build_schedule(dai)[0][1] == 0)

# ── SAN KHOANG CACH cung la MA CHET, y nhu san thoi gian roi ────────────────────────
# Tim ra bang cach lam hong co y: bo MIN_GAP_MS ma mo phong van xanh het.
#   khoang cach nho nhat = min qua MOI cap x MOI do dai dap an cua fall/max_on_screen
#                        = 1010 ms  >  san 900 ms
# (Khong tinh tay: doan duoi day quet het roi in ra so that.)
# Ghi ro de nguoi sau KHONG tuong san dang gac. Neu doi he so lam san bat dau co tac dung
# thi phep kiem nay do va noi luon dieu do.
nho_nhat = min(
    fall_seconds(cap, n, False) * 1000.0 / max_on_screen(cap)
    for cap in range(1, MAX_LEVEL + 1) for n in range(1, MAX_ANSWER + 1)
)
ok("san khoang cach hien la LA CHAN PHONG XA, chua cham (nho nhat %.0f ms > san %d ms)"
   % (nho_nhat, MIN_GAP_MS), nho_nhat > MIN_GAP_MS)

# Lịch phải TĂNG DẦN — hàm ChotNguoiHetLich của Hub dùng Max() thay vì phần tử cuối chính vì
# không muốn phụ thuộc tính chất này, nhưng nếu nó vỡ thì nhịp game đã sai từ trước đó.
lich = build_schedule([5, 20, 3, 18, 7, 12] * 3)
ok("appearAtMs tang dan", all(lich[i][1] < lich[i + 1][1] for i in range(len(lich) - 1)))

# Thời điểm ván "đáng lẽ xong" theo đồng hồ máy chủ — cơ sở của ChotNguoiHetLich.
xong = max(a + f for _i, a, f in lich)
ok("moc xong van > moc xuat hien the cuoi", xong > lich[-1][1])
print("   van 18 the ket thuc sau %.0f giay" % (xong / 1000))


# ══════════════════════════════════════════════════════════════════════════════════════
# 🆕 (đợt 20, lượt soi thứ tư) TRẦN ĐỘ DÀI phải khớp CỘT cơ sở dữ liệu.
#
# Vì sao kiểm: chuỗi vượt cột làm SaveChangesAsync nem "String or binary data would be
# truncated" — SAU KHI da ton mot lan goi AI co tien. Nguoi dung thay "khong tao duoc bo
# the" ma khong hieu vi sao, va thu lai bao nhieu lan cung the.
# ══════════════════════════════════════════════════════════════════════════════════════
print("== tran do dai khop cot DB ==")

COT_PROMPT, COT_HINT, COT_ANSWER = 500, 200, 50

ok("MAX_PROMPT khop cot nvarchar(%d)" % COT_PROMPT, MAX_PROMPT == COT_PROMPT)
ok("MAX_HINT khop cot nvarchar(%d)" % COT_HINT, MAX_HINT == COT_HINT)
ok("MAX_ANSWER (%d) NHO HON cot nvarchar(%d) — cot rong hon luat mot quang"
   % (MAX_ANSWER, COT_ANSWER), MAX_ANSWER < COT_ANSWER)

# Gợi nhắc quá dài: LOẠI, và có lý do riêng để nói với người dùng.
cards, tong, loai = filter_cards([("g" * (MAX_PROMPT + 1), "abc", "")])
ok("goi nhac dai hon tran -> BI LOAI", len(cards) == 0)
ok("   va bao dung ly do rieng (khong gop vao ThieuNoiDung)", loai.get(PROMPT_DAI) == 1)

cards, _, _ = filter_cards([("g" * MAX_PROMPT, "abc", "")])
ok("goi nhac dung tran -> van lot", len(cards) == 1)

# Gợi ý quá dài: CẮT, không loại thẻ.
cards, _, loai = filter_cards([("goi nhac binh thuong", "abc", "h" * (MAX_HINT + 50))])
ok("goi y dai hon tran -> the VAN LOT (cat, khong loai)", len(cards) == 1)
ok("   va goi y bi cat dung tran", cards and len(cards[0][2]) == MAX_HINT)
ok("   khong tinh la bi loai", not loai)

# is_playable cũng phải chặn — đây là phép kiểm CUỐI lúc dựng ván.
ok("is_playable chan goi nhac qua dai", not is_playable("g" * (MAX_PROMPT + 1), "abc"))
ok("is_playable cho qua goi nhac dung tran", is_playable("g" * MAX_PROMPT, "abc"))

# ── TRAN CAC CON SO CUA MOT VAN (SaveWordShooterRunCommand) ────────────────────────
# Tran phai suy tu LUAT, khong phai hang so roi: tran long gap 60 lan thi du lieu rac van
# ghi duoc va moi phep thong ke sau nay van sai — dung thu ma phep kep sinh ra de chan.
print("== tran con so mot van ==")

CARDS_PER_ROUND = 20
tran_the = CARDS_PER_ROUND
tran_diem_mot_the = (BASE + TIME_BONUS + STREAK_CAP * STREAK_PER) * GOLD_MUL
tran_diem = tran_the * tran_diem_mot_the

# Diem toi da THAT: moi the la thuyen vang, ban ngay tuc thi, chuoi day.
diem_that = sum(points(True, 1.0, min(i, STREAK_CAP)) for i in range(CARDS_PER_ROUND))
ok("tran diem (%d) >= diem toi da that (%d)" % (tran_diem, diem_that), tran_diem >= diem_that)
ok("tran diem KHONG long qua 2 lan diem that", tran_diem <= diem_that * 2)
print("   tran %d · that %d · ty le %.2f" % (tran_diem, diem_that, tran_diem / diem_that))
ok("tran so lan ban trung = so the mot van", tran_the == CARDS_PER_ROUND)
ok("   (ban CU kep o 500 — long gap %.0f lan)" % (500 / tran_the), 500 / tran_the >= 20)
