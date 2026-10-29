# -*- coding: utf-8 -*-
# 🆕 (2026-10-22, đợt 27) MÔ PHỎNG AudioOverview + ContextualRetrieval BẰNG PYTHON.
#
# Vì sao: môi trường phát triển cùng trợ lý AI không chạy được `dotnet test`. Tệp này chép 1:1 phần đọc
# kết quả AI (vá JSON bị cắt cụt, làm sạch lời để đọc thành tiếng, lấy mẫu rải đều, lập lô ngữ cảnh) rồi
# chạy ĐÚNG các vectơ trong AudioOverviewTests.cs và ContextualRetrievalTests.cs. Python json cũng khắt khe
# như System.Text.Json (không nhận dấu phẩy thừa, không nhận chú thích) nên phép vá JSON được thử thật.
# Cách chạy:  python3 tools/kiem-tra/audio_sim.py     (in PASS/FAIL, mã thoát 1 nếu có FAIL)
import json, math, re, sys

HONG = []
def ok(c, m):
    print(('PASS ' if c else 'FAIL ') + m)
    if not c: HONG.append(m)

# ── AudioOverview ───────────────────────────────────────────────────────────────────────────
MaxLines, MinUsable, MaxLineChars, MaxTitle, MaxFocus = 40, 6, 420, 90, 120
SampleBudget, MaxPerChunk, WPM = 14000, 1600, 155
KT = re.compile(r'\s+')
NGUON = re.compile(r'\[\s*(?:đoạn|doan|nguồn|nguon|source)?\s*#?\d+(?:\s*[,;–-]\s*\d+)*\s*\]'
                   r'|\(\s*(?:đoạn|doan|nguồn|nguon|source)\s*#?\d+(?:\s*[,;–-]\s*\d+)*\s*\)', re.I)
MD = re.compile(r'(\*\*|__|`+|^#+\s*|^\s*[-•]\s+)', re.M)

def cat(s, mx): return s if len(s) <= mx else s[:mx].rstrip() + '…'

def norm_focus(f):
    if f is None or not f.strip(): return None
    t = ''.join(' ' if (ord(ch) < 32 or ch in '<>{}') else ch for ch in f)
    t = KT.sub(' ', t).strip()
    if len(t) > MaxFocus: t = t[:MaxFocus].rstrip()
    return t or None

def sample(chunks, budget=SampleBudget):
    if not chunks or budget <= 0: return []
    c2 = [(i, cat(c or '', MaxPerChunk)) for i, c in chunks]
    tb = max(1, int(sum(len(t) for _, t in c2) / len(c2)))
    so = min(max(budget // tb, 1), len(c2)); buoc = len(c2) / so
    out = []; tong = 0; da = set()
    for i in range(so):
        vt = min(len(c2) - 1, math.floor(i * buoc))
        if vt in da: continue
        da.add(vt); c = c2[vt]
        if not c[1]: continue
        if tong + len(c[1]) > budget and out: break
        out.append(c); tong += len(c[1])
    return out

def sanitize_line(s):
    if s is None or not s.strip(): return None
    t = MD.sub(' ', s); t = NGUON.sub(' ', t)
    t = ''.join(' ' if ord(ch) < 32 else ch for ch in t)
    t = KT.sub(' ', t).strip()
    t = re.sub(r'\s+([.,;:!?…])', r'\1', t)
    if len(t) > MaxLineChars:
        c = t[:MaxLineChars]
        het = max(c.rfind(x) for x in '.!?…')
        if het > MaxLineChars // 2: c = c[:het + 1]
        else:
            k = c.rfind(' ')
            c = (c[:k] if k > MaxLineChars // 2 else c).rstrip(',;: ') + '…'
        t = c
    return None if len(t) < 2 else t

def speaker(s):
    t = (s or '').strip().lower()
    if t in ('a', 'minh', '1', 'host_a', 'người dẫn 1') or t.startswith('minh'): return 'A'
    if t in ('b', 'lan', '2', 'host_b', 'người dẫn 2') or t.startswith('lan'): return 'B'
    return None

def doc_json(raw, dau):
    cuoi = raw.rfind('}')
    if cuoi > dau:
        try: return json.loads(raw[dau:cuoi + 1])
        except ValueError: pass
    vt = cuoi
    for _ in range(60):
        if vt <= dau: break
        try: return json.loads(raw[dau:vt + 1] + ']}')
        except ValueError: vt = raw.rfind('}', 0, vt)
    return None

def cat_tieu_de(s):
    t = KT.sub(' ', (s or '').strip()).strip('"“”')
    return t if len(t) <= MaxTitle else t[:MaxTitle].rstrip() + '…'

def parse(raw, valid, fallback):
    rong = (cat_tieu_de(fallback), [])
    if raw is None or not raw.strip(): return rong
    dau = raw.find('{')
    if dau < 0: return rong
    g = doc_json(raw, dau)
    if not isinstance(g, dict): return rong
    td = cat_tieu_de(g['tieu_de']) if isinstance(g.get('tieu_de'), str) else ''
    if not td: td = cat_tieu_de(fallback)
    lines = []; truoc = None
    for m in g.get('loi', []) if isinstance(g.get('loi'), list) else []:
        if not isinstance(m, dict): continue
        noi = sanitize_line(m['noi']) if isinstance(m.get('noi'), str) else None
        if noi is None: continue
        ai = speaker(m['ai']) if isinstance(m.get('ai'), str) else None
        if ai is None: ai = 'B' if truoc == 'A' else 'A'
        ng = m.get('nguon'); src = None
        if isinstance(ng, int) and not isinstance(ng, bool) and ng in valid: src = ng
        elif isinstance(ng, str) and ng.strip().lstrip('-').isdigit() and int(ng) in valid: src = int(ng)
        lines.append((ai, noi, src)); truoc = ai
        if len(lines) >= MaxLines: break
    return (td, lines)

def usable(lines): return len(lines) >= MinUsable and any(l[0] == 'A' for l in lines) and any(l[0] == 'B' for l in lines)
def minutes(lines): return max(1, math.ceil(sum(len(l[1].split()) for l in lines) / WPM))

def kich_ban(n, td='Mô hình OSI trong 5 phút'):
    cac = [('{"ai": "Minh", "noi": "Câu hỏi số %d về mô hình OSI?", "nguon": 3}' % i) if i % 2 == 0
           else ('{"ai": "Lan", "noi": "Câu trả lời số %d, tầng vật lý truyền bit."}' % i) for i in range(n)]
    return '{"tieu_de": "' + td + '", "loi": [' + ', '.join(cac) + ']}'

NG = {0, 3, 7}
ok(norm_focus('  TCP\n<script>  ') == 'TCP script', 'focus clean')
ok(norm_focus('   ') is None and norm_focus(None) is None, 'focus empty')
ok(len(norm_focus('x' * 200)) == MaxFocus, 'focus cap')
m = sample([(i, 'a' * 1000) for i in range(100)], 14000)
ok(len(m) == 14 and m[0][0] == 0 and m[-1][0] >= 85 and all(a[0] < b[0] for a, b in zip(m, m[1:])), 'sample spread %s' % [x[0] for x in m])
m = sample([(0, 'b' * 5000), (1, 'ngắn')])
ok(all(len(x[1]) <= MaxPerChunk + 1 for x in m) and sample([]) == [], 'sample cut')
td, L = parse(kich_ban(8), NG, 'Mạng máy tính')
ok(usable(L) and td == 'Mô hình OSI trong 5 phút' and len(L) == 8 and L[0][0] == 'A' and L[1][0] == 'B' and L[0][2] == 3 and L[1][2] is None, 'parse valid')
td, L = parse(kich_ban(8), {0}, 'X'); ok(len(L) == 8 and all(l[2] is None for l in L), 'bia nguon')
day = kich_ban(8); cut = day[:day.rfind('Câu trả lời số 7')]
td, L = parse(cut, NG, 'Mạng máy tính'); ok(len(L) == 7 and usable(L) and td == 'Mô hình OSI trong 5 phút', 'cat cut -> %d' % len(L))
td, L = parse('Đây là kịch bản:\n```json\n' + kich_ban(6) + '\n```\nChúc bạn học tốt!', NG, 'X'); ok(len(L) == 6, 'fence')
mot = '{"tieu_de": "Độc thoại", "loi": [' + ', '.join('{"ai": "Lan", "noi": "Câu %d của Lan."}' % i for i in range(8)) + ']}'
ok(not usable(parse(mot, NG, 'X')[1]), 'mot nguoi')
la = '{"loi": [{"ai": "Người dẫn", "noi": "Xin chào các bạn."}, {"noi": "Chào Minh."}, {"ai": "?", "noi": "Hôm nay ta học gì?"}]}'
td, L = parse(la, NG, 'Tên tài liệu'); ok([l[0] for l in L] == ['A', 'B', 'A'] and td == 'Tên tài liệu', 'xen ke')
for r in (None, '', 'Xin lỗi, tôi không làm được.', '{"tieu_de": "cụt'):
    ok(parse(r, NG, 'X')[1] == [], 'rac %r' % (r,))
for v, r in (('A', 'A'), ('minh', 'A'), ('Minh (người dẫn)', 'A'), ('LAN', 'B'), ('b', 'B'), ('Hùng', None)):
    ok(speaker(v) == r, 'speaker %s' % v)
for v, r in (('**TCP** dùng bắt tay ba bước [3].', 'TCP dùng bắt tay ba bước.'),
             ('Theo tài liệu (nguồn 4), tầng mạng định tuyến gói tin.', 'Theo tài liệu, tầng mạng định tuyến gói tin.'),
             ('Có hai bước (1) và (2) cần nhớ.', 'Có hai bước (1) và (2) cần nhớ.'),
             ('Dòng một\nDòng `hai`', 'Dòng một Dòng hai')):
    ok(sanitize_line(v) == r, 'sanitize %r -> %r' % (v, sanitize_line(v)))
s = sanitize_line('Tầng vật lý truyền bit qua dây dẫn. ' * 20); ok(len(s) <= MaxLineChars and s.endswith('.'), 'cut sentence %d' % len(s))
ok(minutes([('A', ' '.join(['từ'] * 160), None), ('B', ' '.join(['từ'] * 150), None)]) == 2 and minutes([('A', 'Chào', None)]) == 1, 'minutes')

# ── ContextualRetrieval ─────────────────────────────────────────────────────────────────────
Batch, MaxCtx, MinCtx, MaxChunksCtx = 8, 320, 15, 240
def plan(n):
    tran = min(max(0, n), MaxChunksCtx)
    return [list(range(d, min(tran, d + Batch))) for d in range(0, tran, Batch)]
def ctx_sanitize(s):
    if s is None or not s.strip(): return None
    t = ''.join(' ' if ord(ch) < 32 else ch for ch in s)
    t = KT.sub(' ', t).strip().strip('"“”\'[]{}').strip()
    if len(t) > MaxCtx:
        k = t.rfind(' ', 0, MaxCtx + 1)
        t = (t[:k] if k > MaxCtx // 2 else t[:MaxCtx]).rstrip(',;: ') + '…'
    return None if len(t) < MinCtx else t
def ctx_parse(raw, exp):
    out = {}
    if not raw or not raw.strip(): return out
    d = raw.find('['); c = raw.rfind(']')
    if d < 0 or c <= d: return out
    try: arr = json.loads(raw[d:c + 1])
    except ValueError: return {}
    if not isinstance(arr, list): return out
    for m in arr:
        if not isinstance(m, dict): continue
        so = m.get('so')
        if isinstance(so, str) and so.isdigit(): so = int(so)
        if not isinstance(so, int) or so not in exp or so in out: continue
        if not isinstance(m.get('ngu_canh'), str): continue
        s = ctx_sanitize(m['ngu_canh'])
        if s: out[so] = s
    return out
p = plan(20); ok(p == [list(range(8)), list(range(8, 16)), list(range(16, 20))], 'plan 20')
p = plan(1000); ok(sum(len(x) for x in p) == 240 and p[-1][-1] == 239, 'plan cap')
ok(plan(0) == [] and plan(-3) == [], 'plan empty')
tra = 'Đây là kết quả:\n```json\n[{"so": 8, "ngu_canh": "Đoạn này thuộc phần mô hình OSI, nói về số tầng."}, {"so": "9", "ngu_canh": "Đoạn này mô tả tầng vật lý của mô hình OSI."}]\n```'
r = ctx_parse(tra, {8, 9}); ok(len(r) == 2 and r[8] == 'Đoạn này thuộc phần mô hình OSI, nói về số tầng.', 'ctx fence')
tra = ('[{"so": 99, "ngu_canh": "Câu cho một đoạn không tồn tại trong lô."},{"so": 8, "ngu_canh": "Câu thứ nhất hợp lệ về mô hình OSI."},'
       '{"so": 8, "ngu_canh": "Câu thứ hai bị bỏ qua vì trùng số."},{"so": 9}]')
r = ctx_parse(tra, {8, 9}); ok(r == {8: 'Câu thứ nhất hợp lệ về mô hình OSI.'}, 'ctx bia/trung')
for x in (None, '', 'Xin lỗi, tôi không thể làm việc này.', '[{"so": 8, "ngu_canh": '): ok(ctx_parse(x, {8}) == {}, 'ctx rac %r' % (x,))
ok(ctx_sanitize('  "Đoạn này\n thuộc   phần OSI."  ') == 'Đoạn này thuộc phần OSI.', 'ctx clean')
ok(all(ctx_sanitize(x) is None for x in ('N/A', '   ', None)), 'ctx short')
s = ctx_sanitize('từ ' * 140); ok(len(s) <= MaxCtx + 1 and s.endswith('từ…'), 'ctx cut %d' % len(s))

print('\n%d FAIL' % len(HONG) if HONG else '\nTẤT CẢ PASS')
sys.exit(1 if HONG else 0)
