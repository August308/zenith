# -*- coding: utf-8 -*-
# 🆕 (2026-10-07, đợt 23) Mô phỏng BỘ ĐÁNH GIÁ RAG.
#
# Vì sao có tệp này: RagEvalMetrics / PerfStats / EvalQuestionGenerator tính ra những con số đi
# thẳng vào báo cáo đồ án. xUnit kiểm vài ca tính tay; tệp này kiểm TÍNH CHẤT trên hàng nghìn ca
# ngẫu nhiên (Recall đơn điệu theo k, MRR bị chặn bởi Recall, nới lỏng ≥ chặt, phân vị không lệch
# hạng vì số thực, chọn đoạn rải đều và tái lập) — thứ mà không lỗi biên dịch nào bắt được.
#
# Hằng số ĐỌC TỪ MÃ C#, không chép tay: đổi K hay MaxCount ở C# mà mô phỏng vẫn dùng số cũ thì nó
# kiểm một hệ thống không còn tồn tại.
import math, os, random, re, sys

GOC = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
def doc(*p): return open(os.path.join(GOC, *p), encoding='utf-8-sig').read()
def hang_so(src, ten):
    m = re.search(r'const\s+int\s+' + ten + r'\s*=\s*(\d+)', src)
    if not m: sys.exit('eval_sim: khong tim thay hang so ' + ten)
    return int(m.group(1))

M = doc('Zenith.Application', 'Features', 'Evaluation', 'RagEvalMetrics.cs')
G = doc('Zenith.Application', 'Features', 'Evaluation', 'EvalQuestionGenerator.cs')
R = doc('Zenith.Application', 'Features', 'Chat', 'RagRetrievalService.cs')
P = doc('Zenith.Application', 'Common', 'PerfStats.cs')

K = hang_so(M, 'K')
FINAL = hang_so(R, 'FinalChunkCount')
MINC, MAXC, BATCH = hang_so(G, 'MinCount'), hang_so(G, 'MaxCount'), hang_so(G, 'BatchSize')

def chk(ten, dk): print(('PASS ' if dk else 'FAIL ') + ten)

# ── bản Python của các hàm thuần ───────────────────────────────────────────────────────
def rank_of(ranked, expected, lenient=False):
    for i, c in enumerate(ranked):
        d = abs(c - expected)
        if d == 0 or (lenient and d == 1): return i + 1
    return 0
def rr(rank, k=K): return 0 if rank <= 0 or rank > k else 1.0 / rank
def hit(rank, k): return 0 < rank <= k
def pct_csharp(values, p):
    if not values: return 0
    s = sorted(values); h = math.ceil(p * len(s) / 100.0)
    return s[min(max(h, 1), len(s)) - 1]
def pct_exact(values, p):
    if not values: return 0
    s = sorted(values); h = -(-p * len(s) // 100)
    return s[min(max(h, 1), len(s)) - 1]
def pick(eligible, count, exclude=()):
    uv = sorted(set(i for i in eligible if i not in exclude))
    if not uv or count <= 0: return []
    if count >= len(uv): return uv
    buoc = len(uv) / count; out = []
    for i in range(count):
        c = uv[min(len(uv) - 1, int(math.floor((i + 0.5) * buoc)))]
        if c not in out: out.append(c)
    return out

# ── 1. hằng số hai nơi phải khớp ───────────────────────────────────────────────────────
chk('K cua do do = so doan dua vao prompt (%d)' % FINAL, K == FINAL)
chk('cong thuc phan vi trong C# la nhan truoc chia sau', 'p * sapXep.Length / 100.0' in P)
chk('khoang so cau hop le', 0 < MINC < MAXC and BATCH >= 1)

# ── 2. tính chất của độ đo trên ca ngẫu nhiên ──────────────────────────────────────────
rnd = random.Random(23)
ok_mono = ok_mrr = ok_len = ok_bound = True
for _ in range(3000):
    n = rnd.randint(1, 40); ds = []
    for _ in range(n):
        exp = rnd.randint(0, 60)
        ranked = rnd.sample(range(0, 61), rnd.randint(0, K))
        ds.append((exp, ranked))
    r = [rank_of(x[1], x[0]) for x in ds]; rl = [rank_of(x[1], x[0], True) for x in ds]
    r1 = sum(hit(x, 1) for x in r) / n; r3 = sum(hit(x, 3) for x in r) / n; r5 = sum(hit(x, K) for x in r) / n
    mrr = sum(rr(x) for x in r) / n; mrrl = sum(rr(x) for x in rl) / n; r5l = sum(hit(x, K) for x in rl) / n
    ok_mono &= r1 <= r3 <= r5
    ok_mrr &= r1 - 1e-12 <= mrr <= r5 + 1e-12      # trúng hạng 1 đóng góp 1; trúng bất kỳ đóng góp ≤ 1
    ok_len &= r5l >= r5 and mrrl >= mrr - 1e-12
    ok_bound &= 0 <= mrr <= 1 and 0 <= r5 <= 1
chk('Recall@1 <= Recall@3 <= Recall@K', ok_mono)
chk('Recall@1 <= MRR <= Recall@K', ok_mrr)
chk('noi long khong bao gio thap hon khop chat', ok_len)
chk('moi do do nam trong [0, 1]', ok_bound)

chk('hang: dung dau', rank_of([7, 3, 9], 7) == 1)
chk('hang: truot', rank_of([7, 3, 9], 4) == 0)
chk('hang noi long: doan ke', rank_of([30, 12, 11], 11, True) == 2)
chk('hang noi long: lech hai doan van truot', rank_of([13], 11, True) == 0)
chk('nghich dao hang ngoai K = 0', rr(K + 1) == 0 and rr(0) == 0 and rr(1) == 1)

# ── 3. phân vị: không lệch hạng vì số thực ─────────────────────────────────────────────
lech = [(p, n) for p in range(1, 100) for n in range(1, 501)
        if pct_csharp(list(range(n)), p) != pct_exact(list(range(n)), p)]
chk('phan vi khop phep tinh so nguyen voi moi p=1..99, n=1..500', not lech)
cu = [(p, n) for p in range(1, 100) for n in range(1, 501) if math.ceil(p / 100.0 * n) != -(-p * n // 100)]
chk('cong thuc CU (chia truoc nhan sau) thuc su lech o %d ca — ly do phai doi' % len(cu), len(cu) > 0)
chk('p95 cua 20 mau la mau thu 19', pct_csharp(list(range(1, 21)), 95) == 19)
chk('p50 cua 4 mau la mau thu 2', pct_csharp([40, 10, 30, 20], 50) == 20)
chk('phan vi cua tap rong = 0', pct_csharp([], 95) == 0)

# ── 4. chọn đoạn để đặt câu hỏi ────────────────────────────────────────────────────────
chk('100 doan chon 4 -> 12 37 62 87', pick(range(100), 4) == [12, 37, 62, 87])
ok_cnt = ok_sorted = ok_spread = ok_excl = True
for _ in range(2000):
    tong = rnd.randint(1, 400); so = rnd.randint(MINC, MAXC)
    excl = set(rnd.sample(range(tong), rnd.randint(0, tong // 3)))
    ds = pick(range(tong), so, excl)
    con = tong - len(excl)
    ok_cnt &= len(ds) == min(so, con)                      # không bao giờ thiếu, không bao giờ trùng
    ok_sorted &= ds == sorted(ds) and len(set(ds)) == len(ds)
    ok_excl &= not (set(ds) & excl)
    if con >= 4 * so and not excl:                         # tài liệu đủ dài: phải phủ cả nửa đầu lẫn nửa sau
        ok_spread &= ds[0] < tong / 2 <= ds[-1] and ds[0] > 0 and ds[-1] < tong - 1
chk('so doan chon = min(xin, con lai), khong trung', ok_cnt)
chk('ket qua tang dan', ok_sorted)
chk('khong chon doan da co cau hoi', ok_excl)
chk('tai lieu dai: phu ca hai nua, khong lay doan dau va doan cuoi', ok_spread)
chk('tai lap: hai lan goi ra cung ket qua', pick(range(57), 13) == pick(range(57), 13) and len(pick(range(57), 13)) == 13)

# ── 5. ước lượng thời gian một lượt chạy (thông báo trên trang quản trị) ───────────────
# Controller hứa "khoảng ⌈n/9⌉ phút". Hạn mức là 10 lượt/phút; mô phỏng cửa sổ trượt 60 giây với
# chu kỳ chờ 7 giây như RetrieveForEvalAsync để xem lời hứa có sai quá xa không.
def mo_phong(n, han_muc=10, moi_cau=1.2, cho=7.0):
    t = 0.0; goi = []
    for _ in range(n):
        t += moi_cau
        while True:
            goi = [x for x in goi if t - x <= 60]
            if len(goi) < han_muc: goi.append(t); break
            t += cho
    return t / 60.0
ok_eta = True
for n in (10, 20, 30, 40, 50):
    thuc = mo_phong(n); hua = max(1, math.ceil(n / 9.0))
    ok_eta &= thuc <= hua + 1.0                            # sai lệch tối đa một phút
chk('loi hua thoi gian chay (n/9 phut) khong lech qua 1 phut', ok_eta)
chk('cho toi da 75 giay du de co suat xep hang lai (cua so 60 giay)', 'FromSeconds(75)' in doc('Zenith.Infrastructure', 'Services', 'Background', 'RagEvalJob.cs'))
