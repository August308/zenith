#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""
🆕 (2026-10-08, đợt 24) MÔ PHỎNG HỆ THỐNG RA ĐỀ — chép lại bằng Python các thuật toán của
Zenith.Application/Features/Exams rồi kiểm những TÍNH CHẤT mà không lỗi biên dịch nào lộ ra:

  A. SplitMix64 (SeededRandom)  : đối chiếu vectơ thử đã công bố; hằng số trong C# đúng từng chữ số
  B. Trộn mã đề (ExamShuffler)  : mỗi mã là một hoán vị; câu khoá thứ tự không bị đảo; các mã không
                                  trùng thứ tự câu khi CÓ THỂ khác; tăng số mã thì mã cũ giữ nguyên
  C. Rút đề (ExamBlueprint)     : đúng số câu mỗi ô, không trùng câu, không phụ thuộc thứ tự kho,
                                  thiếu thì báo thiếu chứ không lấp bằng ô khác
  D. Chấm (ExamGrading)         : thang 10, gộp bài gửi lên vào bản đã lưu
  E. Phân tích (ItemAnalysis)   : p, D, r điểm–nhị phân, KR-20 trên dữ liệu tính tay; câu sai đáp án
                                  phải ra D âm và bị gắn "Có vấn đề"
  F. Ca thi (ExamSessionRules)  : hạn nộp = mốc tới trước; mã vào thi không có ký tự dễ nhầm
  G. Dây nối                    : tên trường của biểu mẫu khớp tham số action; trang làm bài không in
                                  đáp án; chỉ mục duy nhất "mỗi người một lượt" có trong cấu hình

Hằng số được ĐỌC TỪ MÃ C# (không chép tay) nên đổi một ngưỡng ở C# mà quên đây là FAIL chứ không lệch
im lặng. In ra các vectơ mà ExamSystemTests.cs dùng làm kỳ vọng (chạy với --vecto).
"""
import math, os, re, sys, uuid

GOC = os.path.normpath(os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', '..'))
def doc(*p): return open(os.path.join(GOC, *p), encoding='utf-8-sig').read()
def bo_chu_thich(s):
    s = re.sub(r'/\*.*?\*/', '', s, flags=re.S)
    return '\n'.join(l for l in s.split('\n') if not l.strip().startswith('//'))

EX = lambda f: doc('Zenith.Application', 'Features', 'Exams', f)
SH, BP, GR, IA, SR, BR, PM = EX('ExamShuffler.cs'), EX('ExamBlueprint.cs'), EX('ExamGrading.cs'), EX('ItemAnalysis.cs'), EX('ExamSessionRules.cs'), EX('BankRules.cs'), EX('ExamPrintModel.cs')

def hang(src, ten, kieu=r'int|double|string'):
    m = re.search(r'const\s+(?:' + kieu + r')\s+' + ten + r'\s*=\s*([^;]+);', src)
    if not m: raise SystemExit('khong thay hang so ' + ten)
    return m.group(1).strip()

PASS = FAIL = 0
def chk(ten, dk, them=''):
    global PASS, FAIL
    if dk: PASS += 1; print('PASS ' + ten)
    else: FAIL += 1; print('FAIL ' + ten + (' :: ' + str(them) if them != '' else ''))

M = (1 << 64) - 1

# ── A. SplitMix64 ───────────────────────────────────────────────────────────────────────────────
class Rng:
    def __init__(s, seed): s.s = seed & M
    def next(s):
        s.s = (s.s + 0x9E3779B97F4A7C15) & M
        z = s.s
        z = ((z ^ (z >> 30)) * 0xBF58476D1CE4E5B9) & M
        z = ((z ^ (z >> 27)) * 0x94D049BB133111EB) & M
        return z ^ (z >> 31)
    def next_int(s, n): return 0 if n <= 1 else s.next() % n
    def shuffle(s, ds):
        for i in range(len(ds) - 1, 0, -1):
            j = s.next_int(i + 1); ds[i], ds[j] = ds[j], ds[i]

def mix(seed, a, b):
    tron = (seed & M) ^ (((a & 0xFFFFFFFF) * 0x9E3779B97F4A7C15) & M) ^ (((b & 0xFFFFFFFF) << 32) & M)
    return Rng(tron).next()

# Vectơ thử của SplitMix64 với hạt giống 1234567 (bản tham chiếu của Sebastiano Vigna).
r = Rng(1234567); ba_so = [r.next() for _ in range(3)]
chk('A1 SplitMix64 khop vecto thu da cong bo (seed 1234567)', ba_so == [6457827717110365317, 3203168211198807973, 9817491932198370423], ba_so)
for h in ['0x9E3779B97F4A7C15UL', '0xBF58476D1CE4E5B9UL', '0x94D049BB133111EBUL']:
    chk('A2 hang so ' + h + ' co trong C#', h in SH)
chk('A3 thu tu dich bit trong C# la 30, 27, 31', re.search(r'z >> 30\).*?z >> 27\).*?z >> 31', bo_chu_thich(SH), re.S) is not None)
chk('A4 C# khong dung System.Random cho phep tron', 'new Random(' not in bo_chu_thich(SH))
chk('A5 Mix trong C#: (uint)a nhan hang so, (uint)b dich 32', '(ulong)(uint)a * 0x9E3779B97F4A7C15UL' in SH and '(ulong)(uint)b << 32' in SH)

# ── B. Trộn mã đề ───────────────────────────────────────────────────────────────────────────────
FIRST = int(hang(SH, 'FirstCode')); MAXV = int(hang(SH, 'MaxVersions')); RETRY = int(hang(SH, 'MaxRetries'))

def next_perm(a):
    i = len(a) - 2
    while i >= 0 and a[i] >= a[i + 1]: i -= 1
    if i >= 0:
        j = len(a) - 1
        while a[j] <= a[i]: j -= 1
        a[i], a[j] = a[j], a[i]
    a[i + 1:] = a[i + 1:][::-1]

def build_all(items, seed, count, sq=True, so=True):
    """items: list (id, so_phuong_an, duoc_dao). Tra ve list cac ma: [(id, [thu tu phuong an])]"""
    count = max(1, min(MAXV, count)); kq = []; da_co = []
    hoan_vi = 1; i = 2
    while i <= len(items) and hoan_vi < MAXV: hoan_vi *= i; i += 1
    for v in range(count):
        thu_tu = list(range(len(items)))
        if sq and len(items) > 1:
            for lan in range(RETRY + 1):
                thu_tu = list(range(len(items))); Rng(mix(seed, v, lan)).shuffle(thu_tu)
                if tuple(thu_tu) not in da_co or hoan_vi <= v: break
            if hoan_vi > v:
                while tuple(thu_tu) in da_co: next_perm(thu_tu)
        da_co.append(tuple(thu_tu))
        cau = []
        for goc in thu_tu:
            ma, n, dao = items[goc]; pa = list(range(max(0, n)))
            if so and dao and len(pa) > 1: Rng(mix(seed, v, 1000 + goc)).shuffle(pa)
            cau.append((ma, pa))
        kq.append(cau)
    return kq

def de(n, khoa=()): return [('c%d' % i, 4, i not in khoa) for i in range(n)]

ok_hv = ok_khoa = ok_khac = ok_on = True
for seed in range(1, 400):
    n = 2 + seed % 39; soma = 1 + seed % MAXV; khoa = {seed % n, (seed * 7) % n}
    its = de(n, khoa); vs = build_all(its, seed * 7919, soma)
    for v in vs:
        ok_hv &= sorted(m for m, _ in v) == sorted(m for m, _, _ in its)
        for ma, pa in v:
            ok_hv &= sorted(pa) == [0, 1, 2, 3]
            if int(ma[1:]) in khoa: ok_khoa &= pa == [0, 1, 2, 3]
    thu_tu = [tuple(m for m, _ in v) for v in vs]
    if math.factorial(n) >= soma: ok_khac &= len(set(thu_tu)) == len(thu_tu)
    nua = build_all(its, seed * 7919, max(1, soma // 2))
    ok_on &= nua == vs[:len(nua)]
chk('B1 moi ma de la mot hoan vi cua de goc, moi cau du 4 phuong an', ok_hv)
chk('B2 cau khoa thu tu KHONG bi dao phuong an', ok_khoa)
chk('B3 cac ma de khong trung thu tu cau khi co du hoan vi', ok_khac)
chk('B4 tang so ma de thi cac ma cu giu nguyen (luat 3)', ok_on)
v3 = build_all(de(3), 99, 6); chk('B5 de 3 cau tron 6 ma: du ca 6 hoan vi', len({tuple(m for m, _ in v) for v in v3}) == 6)
v2 = build_all(de(2), 99, 6); chk('B6 de 2 cau tron 6 ma: 2 ma dau khac nhau, khong treo', len(v2) == 6 and v2[0] != v2[1])
# Ca hiểm của luật ②: đề NGẮN xin NHIỀU mã (4 câu = đúng 24 hoán vị, xin đủ 24). Chỉ trộn lại thì
# khoảng 1/3 hạt giống ra hai mã trùng; phải có lưới cuối "hoán vị kế tiếp".
ok_ngan = True; so_lan_can_luoi = 0
for seed in range(300):
    for n, soma in ((4, 24), (4, 20), (3, 6), (5, 24)):
        tt = [tuple(m for m, _ in v) for v in build_all(de(n), seed, soma)]
        ok_ngan &= len(set(tt)) == soma
chk('B11 de ngan xin nhieu ma (4 cau/24 ma, 3 cau/6 ma...) van khong trung, tren 300 hat giong', ok_ngan)
chk('B12 C# co luoi cuoi NextPermutation sau vong tron lai', 'NextPermutation(thuTu)' in SH and 'soHoanVi > v' in SH)
p4 = [0, 1, 2, 3]; thay = set()
for _ in range(24): thay.add(tuple(p4)); next_perm(p4)
chk('B13 next_perm di het 24 hoan vi cua 4 phan tu roi quay ve dau', len(thay) == 24 and p4 == [0, 1, 2, 3])
chk('B7 de 1 cau va de rong khong no', len(build_all(de(1), 5, 4)) == 4 and build_all([], 5, 2) == [[], []])
tat = build_all(de(10), 5, 3, sq=False, so=False)
chk('B8 tat ca hai phep dao thi moi ma giong de goc', all([m for m, _ in v] == ['c%d' % i for i in range(10)] and all(p == [0, 1, 2, 3] for _, p in v) for v in tat))
# phân bố vị trí đáp án: phương án gốc số 0 phải rơi đều vào 4 vị trí
dem = [0, 0, 0, 0]
for seed in range(2000):
    for ma, pa in build_all(de(5), seed, 1)[0]: dem[pa.index(0)] += 1
chk('B9 vi tri dap an sau khi dao phan bo deu (moi vi tri 20-30%)', all(0.20 < d / sum(dem) < 0.30 for d in dem), dem)
chk('B10 ma de dau tien la 101', FIRST == 101 and 'FirstCode + Math.Max(0, versionNo)' in SH)

# ── C. Rút đề theo ma trận ──────────────────────────────────────────────────────────────────────
def draw(rows, pool, seed, exclude=()):
    """rows: [(o, so_cau)], pool: [(id_hex, o)]"""
    theo_o = {}
    for ma, o in pool:
        if ma in exclude: continue
        theo_o.setdefault(o, []).append(ma)
    rut, thieu = [], []
    for i, (o, so) in enumerate(rows):
        uv = sorted(set(theo_o.get(o, []))); Rng(mix(seed, i, o[1])).shuffle(uv)
        rut += uv[:so]
        if len(uv) < so: thieu.append((o, so, len(uv)))
    return rut, thieu

import random
rnd = random.Random(7)
pool = [(uuid.UUID(int=rnd.getrandbits(128)).hex, (t, l)) for t in 'ABC' for l in (1, 2, 3) for _ in range(12)]
rows = [(('A', 1), 5), (('A', 2), 3), (('B', 1), 4), (('C', 3), 12)]
r1, t1 = draw(rows, pool, 2024); xao = pool[:]; rnd.shuffle(xao); r2, _ = draw(rows, xao, 2024)
chk('C1 rut dung tong so cau va khong thieu', len(r1) == 24 and t1 == [])
chk('C2 khong cau nao bi rut hai lan', len(set(r1)) == len(r1))
o_cua = dict(pool); chk('C3 moi cau rut ra thuoc dung o cua dong ma tran', [o_cua[m] for m in r1] == [o for o, so in rows for _ in range(so)])
chk('C4 ket qua KHONG phu thuoc thu tu kho doc tu CSDL', r1 == r2)
chk('C5 doi hat giong thi ra de khac', draw(rows, pool, 2025)[0] != r1)
r3, t3 = draw([(('A', 1), 20)], pool, 1); chk('C6 kho thieu: rut het 12 cau co va BAO THIEU (20/12)', len(r3) == 12 and t3 == [(('A', 1), 20, 12)])
r4, _ = draw([(('A', 1), 5)], pool, 2024, exclude=set(r1)); chk('C7 loai tru: cau doi khong trung cau dang co trong de', not set(r4) & set(r1))
chk('C8 C# sap ung vien theo ma truoc khi tron', 'OrderBy(p => p.Id.ToString("N"), StringComparer.Ordinal)' in BP)
chk('C9 C# gop dong trung o truoc khi rut (Normalize)', 'theoO[khoa] = cu with { Count = cu.Count + r.Count }' in BP)

# ── D. Chấm ─────────────────────────────────────────────────────────────────────────────────────
def grade(key, ans):
    """key: [(id, dung_index, diem)]"""
    tong = sum(d for _, _, d in key); dat = sum(d for i, c, d in key if ans.get(i) == c)
    return round(dat / tong * 10 + 1e-12, 2) if tong > 0 else 0
key = [('q%d' % i, i % 4, 1) for i in range(40)]
chk('D1 dung het = 10, sai het = 0, dung 30/40 = 7.5', grade(key, {i: c for i, c, _ in key}) == 10 and grade(key, {}) == 0 and grade(key, {i: c for i, c, _ in key[:30]}) == 7.5)
chk('D2 diem theo trong so: 2 cau 1d + 1 cau 2d, dung cau 2d = 5.0', grade([('a', 0, 1), ('b', 0, 1), ('c', 0, 2)], {'c': 0}) == 5.0)
def merge(stored, incoming):
    kq = dict(stored)
    for k, v in incoming.items():
        if v is None or str(v).strip() == '': kq.pop(k, None)
        else: kq[k] = v
    return kq
chk('D3 gop: ban gui RONG khong xoa ban da luu', merge({'a': '1', 'b': '2'}, {}) == {'a': '1', 'b': '2'})
chk('D4 gop: khoa co trong ban gui thi de, gia tri rong thi xoa', merge({'a': '1', 'b': 'x'}, {'a': '3', 'b': ''}) == {'a': '3'})
chk('D5 C#: Submit va Save deu di qua ExamGrading.Merge roi Sanitize', doc('Zenith.Web', 'Controllers', 'ExamController.cs').count('ExamGrading.Merge(') == 2)

def from_displayed(incoming, key, order):
    """key: [(id, kieu, so_phuong_an)]; order: id -> thu tu phuong an cua ma de. Mirror ExamGrading.FromDisplayed."""
    kq = {}
    for ma, kieu, n in key:
        if ma not in incoming or incoming[ma] is None: continue
        v = incoming[ma]
        if v.strip() == '': kq[ma] = ''; continue
        if kieu == 'fill': kq[ma] = v; continue
        if ma not in order: continue
        if re.fullmatch(r'[0-9]+', v) and int(v) < len(order[ma]) and 0 <= order[ma][int(v)] < n: kq[ma] = str(order[ma][int(v)])
    return kq
kd = [('a', 'mc', 4), ('b', 'mc', 4), ('c', 'fill', 0), ('d', 'tf', 2)]; od = {'a': [2, 0, 3, 1], 'b': [0, 1, 2, 3], 'd': [0, 1]}
chk('D7 vi tri hien thi -> chi so goc: o A cua ma de (vi tri 0) la phuong an goc so 2', from_displayed({'a': '0', 'b': '3', 'c': ' TCP ', 'd': '1'}, kd, od) == {'a': '2', 'b': '3', 'c': ' TCP ', 'd': '1'})
chk('D8 gia tri la (ngoai khoang, "2.0", " 2", am, chu) bi BO; cau khong thuoc de bi bo', from_displayed({'a': '9', 'b': '2.0', 'd': '-1', 'z': '0'}, kd, od) == {} and from_displayed({'a': ' 2', 'b': 'x'}, kd, od) == {})
chk('D9 gia tri RONG duoc giu (= xoa cau tra loi) va gop xong thi cau do bien mat', merge({'a': '1', 'c': 'cu'}, from_displayed({'c': '  '}, kd, od)) == {'a': '1'})
chk('D10 gia tri hong gui len KHONG de mat cau da luu (truoc day: de roi bi Sanitize xoa)', merge({'a': '1'}, from_displayed({'a': '9'}, kd, od)) == {'a': '1'})
ok_vong = True
for seed in range(200):
    vs = build_all(de(8), seed, 6)
    for v in vs:
        for ma, pa in v:
            for goc in range(4):
                ok_vong &= from_displayed({ma: str(pa.index(goc))}, [(ma, 'mc', 4)], {ma: pa}) == {ma: str(goc)}
chk('D11 khu hoi: chon phuong an goc g o BAT KY ma de nao thi luu dung g (200 hat giong x 6 ma x 8 cau x 4 phuong an)', ok_vong)
chk('D12 C#: FromDisplayed dung NumberStyles.None va kiem ca hai khoang', 'viTri >= 0 && viTri < thuTu.Length && thuTu[viTri] >= 0 && thuTu[viTri] < cau.Options.Count' in GR)
chk('D13 C#: diem moi cau dung chung MOT ham cho cham va in (EffectivePoints)', 'var diemCau = EffectivePoints(cau.Points);' in GR and 'ExamGrading.EffectivePoints(item.Points)' in EX('ExamPrintModel.cs'))
chk('D6 C#: thang diem 10, lam tron 2 chu so', 'Scale = 10.0' in GR and 'Math.Round(datDuoc / tongDiem * Scale, 2' in GR)

# ── E. Phân tích câu hỏi ────────────────────────────────────────────────────────────────────────
GS = float(hang(IA, 'GroupShare')); MINN = int(hang(IA, 'MinForDiscrimination'))
GOOD = float(hang(IA, 'GoodDiscrimination')); FAIR = float(hang(IA, 'FairDiscrimination'))
EASY = float(hang(IA, 'TooEasy')); HARD = float(hang(IA, 'TooHard')); NF = float(hang(IA, 'NonFunctioningShare'))
def group_size(n): return 0 if n <= 0 else max(1, int(math.floor(n * GS + 0.5)))
def sd(xs): m = sum(xs) / len(xs); return math.sqrt(sum((x - m) ** 2 for x in xs) / len(xs))
def analyze(sheets, k):
    """sheets: list cac list 0/1 do dai k. Tra (p[], D[], rpb[], kr20)"""
    n = len(sheets); diem = [sum(s) / k * 10 for s in sheets]
    xep = sorted(range(n), key=lambda i: -diem[i]); g = group_size(n)
    tren, duoi = xep[:g], xep[max(0, n - g):]
    ps, ds, rs = [], [], []
    s_all = sd(diem); mean = sum(diem) / n
    for c in range(k):
        p = sum(s[c] for s in sheets) / n; ps.append(p)
        ds.append((sum(sheets[i][c] for i in tren) - sum(sheets[i][c] for i in duoi)) / g)
        d1 = [diem[i] for i in range(n) if sheets[i][c]]; d0 = [diem[i] for i in range(n) if not sheets[i][c]]
        rs.append(None if not d1 or not d0 or s_all < 1e-9 else (sum(d1) / len(d1) - sum(d0) / len(d0)) / s_all * math.sqrt(p * (1 - p)))
    raw = [sum(s) for s in sheets]; var = sd(raw) ** 2
    kr = None if var < 1e-9 or k < 2 else k / (k - 1) * (1 - sum(p * (1 - p) for p in ps) / var)
    return ps, ds, rs, kr

chk('E1 co nhom 27%: 10 bai -> 3, 30 bai -> 8, 100 bai -> 27, 1 bai -> 1', [group_size(x) for x in (10, 30, 100, 1)] == [3, 8, 27, 1])
# 10 người, 4 câu, xếp sẵn theo năng lực giảm dần (Guttman): câu 0 dễ … câu 3 khó
gut = [[1, 1, 1, 1], [1, 1, 1, 1], [1, 1, 1, 0], [1, 1, 1, 0], [1, 1, 0, 0], [1, 1, 0, 0], [1, 0, 0, 0], [1, 0, 0, 0], [0, 0, 0, 0], [0, 0, 0, 0]]
ps, ds, rs, kr = analyze(gut, 4)
chk('E2 do kho p tinh tay: 0.8 0.6 0.4 0.2', ps == [0.8, 0.6, 0.4, 0.2])
chk('E3 D tinh tay (nhom 3 nguoi): 2/3, 1, 1, 2/3', [round(d, 3) for d in ds] == [0.667, 1.0, 1.0, 0.667], ds)
# số câu đúng: 4,4,3,3,2,2,1,1,0,0 ⇒ trung bình 2, phương sai tổng thể (4+4+1+1+0+0+1+1+4+4)/10 = 2,0; Σpq = 0,16+0,24+0,24+0,16 = 0,8
chk('E4 KR-20 cua bo du lieu Guttman = 0.800 (k=4, tong pq=0.8, phuong sai=2.0)', kr is not None and abs(kr - 4 / 3 * (1 - 0.8 / 2.0)) < 1e-9 and round(kr, 3) == 0.8, kr)
chk('E5 r diem-nhi phan duong voi cau tot', all(r is not None and r > 0.5 for r in rs), rs)
# câu SAI ĐÁP ÁN: người giỏi "sai", người yếu "đúng"
sai_key = [s[:3] + [1 - s[3]] for s in gut]  # đảo cột cuối
_, ds2, rs2, _ = analyze(sai_key, 4)
chk('E6 cau ghi nham dap an cho D AM va r AM', ds2[3] < 0 and rs2[3] < 0, (ds2[3], rs2[3]))
chk('E7 nguong doc tu C#: tot >= 0.30, tam >= 0.10, qua de > 0.90, qua kho < 0.20, nhieu chet < 5%', (GOOD, FAIR, EASY, HARD, NF) == (0.30, 0.10, 0.90, 0.20, 0.05))
chk('E8 duoi %d bai thi KHONG tinh D (tra null)' % MINN, MINN == 10 and 'if (duMau && coNhom > 0)' in IA and 'var duMau = n >= MinForDiscrimination;' in IA)
chk('E9 thu tu ket luan: D am / phuong an dang ngo xet TRUOC qua de, qua kho', bo_chu_thich(IA).index('dd < 0) return VerdictBad') < bo_chu_thich(IA).index('o.Suspicious)) return VerdictBad') < bo_chu_thich(IA).index('TooEasy || p < TooHard ? VerdictReview'))
chk('E10 nguoi bo trong tinh la SAI trong p (mau so la so bai, khong phai so nguoi tra loi)', 'var p = n == 0 ? 0 : (double)soDung / n;' in IA)
ps3, ds3, _, kr3 = analyze([[1, 1]] * 12, 2); chk('E11 moi nguoi cung diem: KR-20 khong tinh duoc (None), khong chia cho 0', kr3 is None and ds3 == [0.0, 0.0])
hist = [0] * 10
for x in (0, 0.5, 9.99, 10, 5, 5.0): hist[min(9, int(math.floor(x)))] += 1
chk('E12 pho diem: diem 10 roi vao cot cuoi, khong tran mang', hist[9] == 2 and hist[0] == 2 and hist[5] == 2 and 'Math.Min(HistogramBins - 1, i)' in IA)

# ── F. Ca thi ───────────────────────────────────────────────────────────────────────────────────
GRACE_EXPR = hang(SR, 'GraceSeconds'); ALPHA = hang(SR, 'CodeAlphabet', 'string').strip('"'); CL = int(hang(SR, 'CodeLength'))
GRACE = int(hang(doc('Zenith.Application', 'Features', 'Quizzes', 'ExamClock.cs'), 'GraceSeconds'))
def deadline(start, dur_min, close): return min(start + dur_min * 60, close)
chk('F1 han nop = moc toi truoc: vao dung gio duoc du thoi luong', deadline(0, 45, 3600) == 2700)
chk('F2 vao tre 20 phut o ca 45 phut dong sau 60 phut: chi con toi gio dong', deadline(1200, 45, 3600) == 3600)
chk('F3 dung sai nop bai dung chung hang so voi thi thu (ExamClock.GraceSeconds = %d)' % GRACE, GRACE_EXPR == 'ExamClock.GraceSeconds' and 5 <= GRACE <= 60)
chk('F4 bang ky tu ma vao thi: 31 ky tu khong trung, toan chu hoa va so, khong co 0 O 1 I L', len(set(ALPHA)) == len(ALPHA) and len(ALPHA) == 31, len(ALPHA) == 31 and all(c.isdigit() or c.isupper() for c in ALPHA) and not set(ALPHA) & set('01OIL'))
chk('F5 so ma co the co: %d^%d > 800 trieu' % (len(ALPHA), CL), len(ALPHA) ** CL > 800_000_000)
vong = [n % 4 for n in range(10)]; chk('F6 phat ma de xoay vong: 2 nguoi vao lien nhau luon khac ma (khi co >= 2 ma)', all(vong[i] != vong[i + 1] for i in range(9)) and '% ExamShuffler.ClampVersions(versionCount)' in SR)
chk('F7 trang thai ca thi la HAM cua dong ho, khong co cot Status', 'Status' not in doc('Zenith.Domain', 'Entities', 'ExamSession.cs').split('public class ExamSubmission')[0].replace('SessionState', ''))

def can_see(show_now, cancelled, closes, now): return (not cancelled) and (show_now or now > closes + GRACE)
chk('F8 xem ket qua: ca "cho xem ngay" thay ngay; ca "cho dong" phai QUA HAN DUNG SAI (khong phai dung luc dong)', can_see(True, False, 100, 0) and not can_see(False, False, 100, 100) and not can_see(False, False, 100, 100 + GRACE) and can_see(False, False, 100, 101 + GRACE))
chk('F9 ca BI HUY khong bao gio hien dap an, ke ca ca "cho xem ngay"', not can_see(True, True, 100, 9999) and not can_see(False, True, 100, 9999))
chk('F10 C#: CanSeeResult dung luat do', 'if (isCancelled) return false;' in SR and 'return showImmediately || nowUtc > closesAtUtc.AddSeconds(GraceSeconds);' in SR)
def can_extend(state, show_now, any_sub): return False if state == 'Cancelled' else (show_now or not any_sub) if state == 'Closed' else True
chk('F11 gia han: ca huy KHONG; ca dong chi khi chua ai nop hoac ca cho xem ngay; ca mo/sap mo luon duoc', not can_extend('Cancelled', True, False) and not can_extend('Closed', False, True) and can_extend('Closed', False, False) and can_extend('Closed', True, True) and can_extend('Open', False, True) and can_extend('Scheduled', False, False))
chk('F12 C#: CanExtend co du ba nhanh va khong con dong bo co huy khi gia han', 'SessionState.Cancelled => false' in SR and 'SessionState.Closed => showImmediately || !anySubmitted' in SR and 'ca.IsCancelled = false' not in doc('Zenith.Web', 'Controllers', 'AdminExamController.cs'))

# ── H. Khoá phân biệt của ngân hàng (BankRules.DistinctKey) ─────────────────────────────────────
import unicodedata
def normalize(raw):
    if raw is None or raw.strip() == '': return ''
    t = unicodedata.normalize('NFD', raw.replace('đ', 'd').replace('Đ', 'D')); kq = []
    for ch in t:
        if unicodedata.category(ch) == 'Mn': continue
        if ch.isalnum(): kq.append(ch.lower())
        elif ch.isspace(): kq.append(' ')
    return ' '.join(''.join(kq).split())
def distinct_key(raw, cat_cuoi=True):
    nguyen = (raw or '').strip(); t = nguyen.rstrip('.,;:!?…').rstrip() if cat_cuoi else nguyen
    if t == '': t = nguyen
    kq = []; truoc_la_chu = False
    for ch in unicodedata.normalize('NFD', t.replace('đ', 'd').replace('Đ', 'D')):
        if unicodedata.category(ch) == 'Mn':
            if not truoc_la_chu: kq.append(ch)
            continue
        truoc_la_chu = unicodedata.category(ch).startswith('L')
        kq.append(' ' if ch.isspace() else ch.lower())
    return ' '.join(''.join(kq).split())
khac = [('C', 'C++'), ('C++', 'C#'), ('x > 0', 'x < 0'), ('i++', '++i'), ('10.5', '105'), ('-5', '5'), ('O(n)', 'O(n²)'), ('.NET', 'NET'), ('?', '!'), ('Chương 1.1', 'Chương 11'), ('a + b', 'a - b'), ('a[i]', 'a(i)'), ('Đ', 'Đ.Đ'), ('x ≠ 0', 'x = 0'), ('a ∉ S', 'a ∈ S'), ('A ⊄ B', 'A ⊂ B'), ('x ≮ y', 'x < y')]
giong = [('TCP', 'tcp'), ('TCP.', 'TCP'), ('Định tuyến', '  dinh   TUYEN '), ('TCP là gì?', '  tcp la gi  '), ('Bắt tay ba bước', 'bat tay ba buoc'), ('ĐÚNG', 'dung'), ('C++', 'c++ ')]
chk('H1 khoa phan biet: ky hieu lam nen khac biet (C / C++ / C#, > / <, 10.5 / 105, -5 / 5...)', all(distinct_key(a) != distinct_key(b) for a, b in khac), [(a, b) for a, b in khac if distinct_key(a) == distinct_key(b)])
chk('H2 khoa phan biet: dau, hoa thuong, khoang trang va dau cau CUOI chuoi thi bo qua', all(distinct_key(a) == distinct_key(b) for a, b in giong), [(a, b) for a, b in giong if distinct_key(a) != distinct_key(b)])
chk('H3 Normalize cu (dung de CHAM dien khuyet) dung la coi C va C++ nhu nhau — ly do phai co khoa rieng', normalize('C') == normalize('C++') == normalize('C#'))
BK = EX('BankRules.cs')
pa = [('int', 'int?'), ('5', '5!'), ('a', 'a...'), ('TCP', 'TCP.')]
chk('H2b so PHUONG AN voi nhau thi KHONG cat dau cau cuoi (int / int?, 5 / 5!)', all(distinct_key(a, False) != distinct_key(b, False) for a, b in pa) and 'daThay.Add(DistinctKey(x, false))' in BK and 'DistinctKey(x, false) == khoa' in BK)
chk('H2c dau to hop chi bo khi dung tren CHU CAI (C#)', 'if (!truocLaChu) sb.Append(ch);' in BK and 'truocLaChu = char.IsLetter(ch);' in BK)
chk('H3b C#: ky hieu giu TAI CHO (khong gom ve cuoi) va thay d gach bang tay', "else sb.Append(char.ToLowerInvariant(ch));" in BK and ".Replace('đ', 'd').Replace('Đ', 'D').Normalize(" in BK)
chk('H4 C#: phuong an trung, chu de va cau nhap trung deu dung DistinctKey; khong con KhoaPhuongAn', 'daThay.Add(DistinctKey(x, false))' in BK and 'TopicKey(string? topic) => DistinctKey(NormalizeTopic(topic))' in BK and '+ ":" + DistinctKey(content)' in BK and 'KhoaPhuongAn' not in BK)

# ── G. Dây nối ──────────────────────────────────────────────────────────────────────────────────
V = lambda *p: doc('Zenith.Web', 'Views', *p)
CB, CE, CS = doc('Zenith.Web', 'Controllers', 'AdminBankController.cs'), doc('Zenith.Web', 'Controllers', 'AdminExamController.cs'), doc('Zenith.Web', 'Controllers', 'ExamController.cs')
# 🔧 (2026-11-23, đợt 43) Toàn bộ logic quản trị đề thi đã dời từ AdminExamController sang ExamAdminService (tầng
# Application); controller chỉ còn nhận/trả HTTP. Ghép cả hai để các luật dưới kiểm ở nơi mã đang sống.
CE = CE + doc('Zenith.Application', 'Features', 'Exams', 'ExamAdminService.cs')
new, edit, take, res, det = V('AdminExam', 'New.cshtml'), V('AdminBank', 'Edit.cshtml'), V('Exam', 'Take.cshtml'), V('Exam', 'Result.cshtml'), V('AdminExam', 'Detail.cshtml')
JS = doc('Zenith.Web', 'wwwroot', 'js', 'exam.js')
chk('G1 ma tran: moi HANG mot truong topics, moi O mot truong c_{hang}_{muc} — view va Create dung cung ten', 'name="topics"' in new and 'name="c_@(hang)_@(muc)"' in new and 'Request.Form[$"c_{i}_{muc}"]' in CE and 'hang++;' in new)
chk('G2 ma tran: KHONG con ba danh sach song song (o trong lam lech chi so) va da noi tran so truong', 'name="counts"' not in new and 'name="levels"' not in new and 'List<int>? counts' not in CE and '[RequestFormLimits(ValueCountLimit = 8192)]' in CE)
chk('G3 soan cau: ba khoi dap an dung ba ten truong rieng', all('name="%s"' % t in edit for t in ('correctIndex', 'tfAnswer', 'fillAnswer')) and 'int? correctIndex, string? tfAnswer, string? fillAnswer' in CB)
chk('G4 correctIndex la int? (khong tick o nao thi KHONG thanh "phuong an dau la dap an")', 'var viTriChon = correctIndex ?? -1;' in CB)
chk('G5 trang lam bai KHONG in dap an (AnswerLabel / CorrectAnswer / IsKey)', not re.search(r'AnswerLabel|CorrectAnswer|is-key', bo_chu_thich(re.sub(r'@\*.*?\*@', '', take, flags=re.S))))
take_sach = re.sub(r'@\*.*?\*@', '', take, flags=re.S)
chk('G6 trang lam bai gui VI TRI HIEN THI (value="@k"); chi so goc KHONG nam trong thuoc tinh nao', 'value="@k" data-answer="choice"' in take_sach and not re.search(r'(value|data-[a-z-]+)="@[^"]*OriginalIndex', take_sach))
chk('G6b may chu doi vi tri hien thi ve chi so goc o CA Save lan Submit', CS.count('ExamGrading.FromDisplayed(') == 2 and 'ExamPaperMap.OptionOrders(ExamPaperMap.VersionOf(paper, items, bai.VersionNo))' in CS)
chk('G7 ket qua: khi chua duoc xem thi may chu KHONG gui de xuong (Paper = null)', 'if (duocXem)' in CS and 'vm.Paper = ExamPrintModel.Build' in CS.split('if (duocXem)')[1])
chk('G8 moi nguoi mot luot: chi muc DUY NHAT (ExamSessionId, UserId)', 'HasIndex(x => new { x.ExamSessionId, x.UserId }).IsUnique()' in doc('Zenith.Infrastructure', 'Data', 'Configurations', 'ExamConfigurations.cs') and 'unique: true' in doc('Zenith.Infrastructure', 'Migrations', '20261008000000_ExamSystem.cs'))
chk('G9 Start: kiem trang thai Open, ma vao thi, va ghi danh khoa', all(x in CS for x in ('trangThai != ExamSessionRules.SessionState.Open', 'ExamSessionRules.CodeMatches(code, ca.AccessCode)', 'CourseRules.CanOpenCourseAsync(Uow, maKhoa, toi, ct)')))
chk('G10 nop tre hoac ca da huy: may chu cham ban DA LUU, khong nhan bai gui kem', 'if (!ca.IsCancelled && ExamSessionRules.AcceptsPayload(han, bayGio))' in CS and 'b => ExamGrading.ParseAnswers(b.AnswersJson), bayGio < han ? bayGio : han, tuDong: true' in CS)
chk('G11 bai lam chi cua chinh nguoi dang dang nhap', 'if (bai == null || bai.UserId != toi) return null;' in CS)
chk('G12 de da khoa: Swap va doi cach tron bi chan', 'if (await DaCoBaiLamAsync(id, ct))' in CE and 'paper.VersionCount = Math.Max(paper.VersionCount, soMa);' in CE)
chk('G13 exam.js khong dung innerHTML / eval', not re.search(r'innerHTML|outerHTML|insertAdjacentHTML|\beval\(', bo_chu_thich(JS)))
chk('G14 exam.js: het gio thi nop bang form.submit() (khong hoi xac nhan)', 'form.submit();' in JS and 'if (conLai <= 0) nopNgay();' in JS)
chk('G15 moi POST cua ba controller deu co ValidateAntiForgeryToken', all(c.count('[HttpPost(') == c.count('[ValidateAntiForgeryToken]') for c in (CB, CE, CS)), [(c.count('[HttpPost('), c.count('[ValidateAntiForgeryToken]')) for c in (CB, CE, CS)])
chk('G16 hai controller quan tri ke thua AdminControllerBase (404 voi nguoi khong phai Admin)', ': ExamAdminControllerBase' in CB and ': ExamAdminControllerBase' in CE and 'ExamAdminControllerBase : AdminControllerBase' in doc('Zenith.Web', 'Controllers', 'ExamAdminControllerBase.cs'))
chk('G17 mo hinh in dung chung cho giay, Word va man hinh thi', 'ExamPrintModel.Build(' in CE and 'ExamPrintModel.Build(' in CS and 'ExamPrintModel.PrintPaper' in doc('Zenith.Infrastructure', 'Services', 'Exams', 'ExamDocxWriter.cs'))
CFG = doc('Zenith.Infrastructure', 'Data', 'Configurations', 'ExamConfigurations.cs'); MIG = doc('Zenith.Infrastructure', 'Migrations', '20261008000000_ExamSystem.cs')
rv = 'b.Property<byte[]>("RowVersion")'
chk('G19 dau phien ban dong cua bai lam co o CA BON cho: thuc the, cau hinh, migration, Designer + snapshot', 'public byte[]? RowVersion' in doc('Zenith.Domain', 'Entities', 'ExamSession.cs') and 'Property(x => x.RowVersion).IsRowVersion()' in CFG and 'RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: true)' in MIG and rv in doc('Zenith.Infrastructure', 'Migrations', '20261008000000_ExamSystem.Designer.cs').split('Entities.ExamSubmission"')[1] and rv in doc('Zenith.Infrastructure', 'Migrations', 'AppDbContextModelSnapshot.cs').split('Entities.ExamSubmission"')[1])
chk('G20 luu tu dong va chot bai deu ghi bang TrySaveChangesAsync (thua thi KHONG de)', CS.count('Uow.TrySaveChangesAsync(ct)') == 2 and 'await Uow.SaveChangesAsync(ct);' not in CS.split('public async Task<IActionResult> Take')[1])
chk('G21 ca bi huy: Take chot bai, Save tu choi (IsLocked), Score chot bai', 'if (ca.IsCancelled || ExamSessionRules.NeedsFinalize(bai.SubmittedAt, han, bayGio))' in CS and 'ExamSessionRules.IsLocked(ca.IsCancelled, bai.SubmittedAt, han, bayGio)' in CS and 'if (!ca.IsCancelled && !ExamSessionRules.NeedsFinalize(bai.SubmittedAt, han, bayGio)) return RedirectToAction(nameof(Take)' in CS)
chk('G22 khong co JavaScript van nop duoc bai: o dien khuyet co name, Submit doc Request.Form["q-..."]', 'name="q-@cau.ItemId" class="td-input td-thi-fill"' in take and 'Request.Form.TryGetValue("q-" + cau.Id' in CS)
chk('G23 exam.js: chi gui cau DA DOI (chuaLuu), ngat luot luu dang bay khi nop, khong dung zenithFetch o trang thi', 'gomCauTraLoi(dangGui)' in JS and 'ngatLuu.abort()' in JS and "zenithFetch('/exam/save" not in JS)
PG = doc('Zenith.Web', 'Program.cs')
chk('G24 chong do ma vao thi: chinh sach "examcode" co trong Program.cs va gan cho Join + Start', 'options.AddPolicy("examcode"' in PG and CS.count('[EnableRateLimiting("examcode")]') == 2)
chk('G25 ma vao thi sinh tu bo sinh so MAT MA, khong tu Random.Shared', 'RandomNumberGenerator.GetBytes(8)' in CE and 'new SeededRandom((ulong)Random.Shared' not in CE)
chk('G26 diem moi cau doc bang van hoa bat bien (khong nhan double tu bieu mau)', 'string? pointsLevel1 = null' in CE and 'CultureInfo.InvariantCulture, out var d)' in CE and 'double pointsLevel1' not in CE)
chk('G27 soan cau: nut gui DAU TIEN trong ma nguon la "Luu" (Enter khong duoc duyet cau hoi)', 0 <= edit.find('name="approve" value="false"') < edit.find('name="approve" value="true"'))
chk('G28 theo doi ca: /state co kiem pham vi nhu moi action khac', 'if (de == null || !(de.CourseId.HasValue || de.OwnerId == me)) return Result<ExamSessionStateDto>.NotFound();' in CE)
chk('G18 khoa thu tu: Dung/Sai va dien khuyet khong bao gio bi dao phuong an', 'i.Type == QuestionType.MultipleChoice && !i.FixedOptionOrder && soPhuongAn > 1' in EX('ExamPaperMap.cs'))

if '--vecto' in sys.argv:
    print('\n# vecto cho ExamSystemTests.cs')
    print('Mix(42,0,0)   =', mix(42, 0, 0)); print('Mix(42,3,1001)=', mix(42, 3, 1001))
    r = Rng(42); print('Rng(42) 3 so  =', [r.next() for _ in range(3)])
    ds = list(range(8)); Rng(42).shuffle(ds); print('Shuffle(0..7, seed 42) =', ds)
    its = [('c%d' % i, 4, i != 2) for i in range(6)]
    for i, v in enumerate(build_all(its, 20261008, 4)): print('ma', FIRST + i, [int(m[1:]) for m, _ in v], [p for _, p in v])

print('\n%d PASS / %d FAIL' % (PASS, FAIL))
sys.exit(1 if FAIL else 0)
