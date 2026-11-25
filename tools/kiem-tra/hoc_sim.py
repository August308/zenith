# -*- coding: utf-8 -*-
# 🆕 (2026-10-07, đợt 23) Mô phỏng nhóm "LUỒNG HỌC": nhận ra PDF quét, "hôm nay học gì", nhảy tới
# đoạn ở màn chia đôi, thanh tiến độ xử lý tài liệu, và hàng rào phạm vi của hỏi đáp cả khoá học.
#
# Mỗi mục trả lời một câu mà test đơn vị không trả lời được:
#   1. Ngưỡng "bản quét" có TỪ CHỐI OAN tài liệu thật không, trên hàng nghìn tài liệu giả lập?
#   2. Danh sách việc hôm nay có bao giờ RỖNG, quá dài, hay trỏ ra ngoài trang không?
#   3. Trang mà trình duyệt tính ra khi nhảy tới đoạn N có ĐÚNG là trang máy chủ chứa đoạn N?
#   4. Thanh tiến độ có đi LÙI hoặc chạm 100% trước khi xong không?
#   5. Hỏi đáp trên khoá RỖNG có rơi xuống truy vấn không lọc (quét dữ liệu của mọi người) không?
import math, os, random, re, sys

GOC = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
def doc(*p): return open(os.path.join(GOC, *p), encoding='utf-8-sig').read()
def hang_so(src, ten):
    m = re.search(r'const\s+int\s+' + ten + r'\s*=\s*(\d+)', src)
    if not m: sys.exit('hoc_sim: khong tim thay hang so ' + ten)
    return int(m.group(1))
def bo_chu_thich(src): return '\n'.join(l for l in src.split('\n') if not l.strip().startswith('//'))
def chk(ten, dk): print(('PASS ' if dk else 'FAIL ') + ten)

Q = doc('Zenith.Application', 'Features', 'Documents', 'ExtractionQuality.cs')
T = doc('Zenith.Application', 'Features', 'Dashboard', 'TodaySession.cs')
RD = doc('Zenith.Application', 'Features', 'Documents', 'Queries', 'GetDocumentReaderQuery.cs')
JOB = doc('Zenith.Infrastructure', 'Services', 'Background', 'DocumentProcessingJob.cs')
RAG = doc('Zenith.Application', 'Features', 'Chat', 'RagRetrievalService.cs')
QD = doc('Zenith.Infrastructure', 'Services', 'AI', 'QdrantVectorService.cs')
JS = doc('Zenith.Web', 'wwwroot', 'js', 'zenith.js')
ST = doc('Zenith.Web', 'wwwroot', 'js', 'study.js')

MIN_PAGE, MIN_TOTAL = hang_so(Q, 'MinLettersPerPdfPage'), hang_so(Q, 'MinLettersTotal')
MAX_STEPS, MAX_CARDS, SEC_CARD = hang_so(T, 'MaxSteps'), hang_so(T, 'MaxCardsPerSession'), hang_so(T, 'SecondsPerCard')
WEAK_MIN, DAILY_MIN, READ_MIN = hang_so(T, 'WeakTopicMinutes'), hang_so(T, 'DailyChallengeMinutes'), hang_so(T, 'ReadingMinutes')
PER_PAGE = hang_so(RD, 'ChunksPerPage')
TONG_BUOC = hang_so(JOB, 'TongSoBuoc')
rnd = random.Random(1007)

# ── 1. PDF quét ────────────────────────────────────────────────────────────────────────
def danh_gia(loai, so_chu, so_trang):
    if loai == 'pdf' and so_trang > 0 and so_chu < so_trang * MIN_PAGE: return 'quet'
    return 'khong_chu' if so_chu < MIN_TOTAL else 'ok'

oan = 0; lot = 0; N = 6000
for _ in range(N):
    kieu = rnd.choice(['giao_trinh', 'slide', 'slide_thua', 'de_cuong'])
    if kieu == 'giao_trinh': trang = rnd.randint(8, 400); chu = sum(rnd.randint(1200, 3200) for _ in range(trang))
    elif kieu == 'slide':    trang = rnd.randint(8, 120); chu = sum(rnd.randint(90, 420) for _ in range(trang))
    elif kieu == 'slide_thua':                                     # slide nhiều hình: 1/3 số trang gần như không có chữ
        trang = rnd.randint(10, 80); chu = sum(rnd.choice([rnd.randint(0, 12), rnd.randint(60, 260), rnd.randint(60, 260)]) for _ in range(trang))
    else:                    trang = rnd.randint(1, 6);  chu = sum(rnd.randint(500, 2500) for _ in range(trang))
    if danh_gia('pdf', chu, trang) != 'ok': oan += 1
for _ in range(N):
    trang = rnd.randint(1, 300)
    kieu = rnd.choice(['trang_tron', 'so_trang', 'dau_mo'])
    if kieu == 'trang_tron': chu = 0
    elif kieu == 'so_trang': chu = sum(len(str(i)) for i in range(1, trang + 1))          # máy quét đánh số trang
    else:                    chu = trang * rnd.randint(0, 14)                              # dấu mờ / tên máy quét mỗi trang
    if danh_gia('pdf', chu, trang) == 'ok': lot += 1
chk('nguong ban quet: KHONG tu choi oan tai lieu that nao tren %d mau' % N, oan == 0)
chk('nguong ban quet: bat het %d ban quet gia lap' % N, lot == 0)
chk('docx/pptx khong bao gio bi goi la ban quet', danh_gia('pptx', 3, 50) == 'khong_chu' and danh_gia('docx', 3, 0) == 'khong_chu')
chk('so trang 0 khong gay chia cho khong', danh_gia('pdf', 0, 0) == 'khong_chu' and danh_gia('pdf', 900, 0) == 'ok')
jc = bo_chu_thich(JOB)
chk('quy trinh xu ly: kiem chat luong TRUOC khi cat doan va goi AI',
    0 < jc.find('ExtractionQuality.Assess(') < jc.find('_chunker.ChunkText(') < jc.find('GenerateEmbeddingsAsync('))
chk('quy trinh xu ly: tep bi tu choi duoc dat Failed va co loi giai thich', 'doc.ErrorMessage = loiGiai;' in JOB and 'NotifyDocumentFailedAsync(doc.UserId, doc.Id, loiGiai)' in JOB)

# ── 2. Hôm nay học gì ──────────────────────────────────────────────────────────────────
def card_min(n):
    n = max(0, min(n, MAX_CARDS)); return 0 if n == 0 else max(1, math.ceil(n * SEC_CARD / 60.0))
def an_toan(url, mac_dinh):
    return url if url and url.startswith('/') and not url.startswith('//') and not url.startswith('/\\') else mac_dinh
def build(x):
    if x['ready'] == 0 or not x['asked'] or x['attempts'] == 0:
        b = [dict(done=x['ready'] > 0, url='/document'),
             dict(done=x['asked'], url='/document/study/x' if x['doc'] else '/chat'),
             dict(done=x['attempts'] > 0, url='/quiz/create')]
        return dict(onb=True, steps=b, minutes=0, done=sum(s['done'] for s in b))
    v = []
    if x['rem_due'] and (x['rem_title'] or '').strip(): v.append(dict(url=an_toan(x['rem_url'], '/reminder'), min=0))
    if x['due'] > 0: v.append(dict(url='/flashcard/review', min=card_min(x['due'])))
    if x['weak_dim'] and (x['weak'] or '').strip(): v.append(dict(url='/analysis', min=WEAK_MIN))
    if x['daily']: v.append(dict(url=an_toan(x['daily_url'], '/quiz'), min=DAILY_MIN))
    if not v:
        if x['doc']: v.append(dict(url='/document/study/x', min=READ_MIN))
        v.append(dict(url='/quiz/create', min=0))
    v = v[:MAX_STEPS]
    return dict(onb=False, steps=v, minutes=sum(s['min'] for s in v), done=0)

URL_XAU = ['//ke-xau.example', 'https://ke-xau.example', 'javascript:alert(1)', '/\\ke-xau', '', None, '/flashcard/review', '/quiz/take/abc']
ok_rong = ok_dai = ok_url = ok_onb = ok_phut = True
for _ in range(20000):
    x = dict(ready=rnd.choice([0, 0, 1, 5]), asked=rnd.random() < .6, attempts=rnd.choice([0, 0, 1, 9]),
             due=rnd.choice([0, 0, 1, 12, 30, 31, 500]), weak=rnd.choice([None, '', 'Định tuyến']), weak_dim=rnd.random() < .5,
             daily=rnd.random() < .5, daily_url=rnd.choice(URL_XAU), rem_due=rnd.random() < .4,
             rem_title=rnd.choice([None, '  ', 'Ôn chương 3']), rem_url=rnd.choice(URL_XAU), doc=rnd.random() < .7)
    if x['ready'] == 0: x['doc'] = False
    k = build(x)
    ok_rong &= len(k['steps']) > 0
    ok_dai &= (len(k['steps']) == 3) if k['onb'] else (len(k['steps']) <= MAX_STEPS)
    ok_url &= all(s['url'].startswith('/') and not s['url'].startswith('//') and not s['url'].startswith('/\\') for s in k['steps'])
    if k['onb']:
        ok_onb &= k['done'] < 3 and any(not s['done'] for s in k['steps'])       # còn ít nhất một bước ⇒ luôn có "việc tiếp"
    else:
        ok_phut &= 0 <= k['minutes'] <= card_min(MAX_CARDS) + WEAK_MIN + DAILY_MIN + READ_MIN
chk('hom nay: khong bao gio rong', ok_rong)
chk('hom nay: nguoi moi dung 3 buoc, nguoi dang hoc toi da %d viec' % MAX_STEPS, ok_dai)
chk('hom nay: moi duong dan deu noi bo, ke ca khi lich hoc mang duong dan xau', ok_url)
chk('hom nay: che do nguoi moi luon con viec tiep theo', ok_onb)
chk('hom nay: tong so phut nam trong gioi han mot phien ngan (<= %d phut)' % (card_min(MAX_CARDS) + WEAK_MIN + DAILY_MIN + READ_MIN), ok_phut)
chk('mot phien toi da khong qua nua tieng', card_min(MAX_CARDS) + WEAK_MIN + DAILY_MIN <= 30)

# ── 3. Nhảy tới đoạn ở màn chia đôi ────────────────────────────────────────────────────
# Máy chủ: trang p chứa các đoạn có vị trí [p*PER_PAGE, (p+1)*PER_PAGE). Trình duyệt: floor(N / moiTrang).
ok_trang = True
for tong in list(range(1, 60)) + [199, 200, 201, 1000]:
    so_trang = max(1, math.ceil(tong / PER_PAGE))
    for n in range(tong):
        p = n // PER_PAGE
        ok_trang &= 0 <= p < so_trang and p * PER_PAGE <= n < (p + 1) * PER_PAGE
chk('nhay toi doan: trang trinh duyet tinh ra dung la trang may chu chua doan do', ok_trang)
chk('study.js dung dung cong thuc do va doc so doan/trang tu may chu', 'Math.floor(so / moiTrang)' in ST and 'goc.dataset.perPage' in ST)
ST_MA = re.sub(r'//[^\n]*', '', re.sub(r'/\*.*?\*/', '', ST, flags=re.S))      # bỏ chú thích: chính chú thích có nhắc tới innerHTML
chk('study.js khong dua noi dung tai lieu vao trang bang innerHTML', 'innerHTML' not in ST_MA and 'textContent' in ST_MA)
chk('zenith.js goi moc cua man chia doi truoc khi mo o trich dan', 'window.zenithSourceChipHook' in JS and 'window.zenithSourceChipHook = function' in ST)
V = doc('Zenith.Web', 'Views', 'Document', 'Study.cshtml')
chk('man chia doi dung lai partial chat chung va initChat', '"_ChatPanel"' in V and 'initChat(' in V and 'initStudy()' in V)

# ── 4. Thanh tiến độ xử lý tài liệu ────────────────────────────────────────────────────
def be_rong(step, total): return max(6, min(94, round(100 * step / (total + 0.5)))) if total > 0 else 6
ds = [be_rong(s, TONG_BUOC) for s in range(1, TONG_BUOC + 1)]
chk('tien do: khong bao gio di lui qua %d buoc %s' % (TONG_BUOC, ds), all(a <= b for a, b in zip(ds, ds[1:])))
chk('tien do: buoc cuoi chua cham 100%% (buoc tom tat con dang chay)', ds[-1] < 100 and ds[0] >= 6)
buoc_bao = sorted(set(int(m) for m in re.findall(r'BaoTienDoAsync\(doc,\s*(\d+)', JOB)))
chk('tien do: cac buoc bao ra la 1..%d lien tuc: %s' % (TONG_BUOC, buoc_bao), buoc_bao == list(range(1, TONG_BUOC + 1)))
chk('tien do: zenith.js co nghe su kien DocumentProgress', "notificationHub.on('DocumentProgress'" in JS)

# ── 5. Hàng rào phạm vi khi hỏi cả khoá học ────────────────────────────────────────────
rc = bo_chu_thich(RAG)
chk('khoa rong: nhanh vector dung lai truoc khi goi xuong', rc.count('scope.IsCourse && scope.CourseDocumentIds.Count == 0') >= 2)
qc = bo_chu_thich(QD)
i = qc.find('SearchInDocumentsAsync(')
chk('Qdrant: danh sach tai lieu rong tra ve rong, khong tao bo loc rong',
    i > 0 and 'documentIds.Count == 0) return Array.Empty<VectorSearchResult>()' in qc[i:i + 600])
chk('bo dem ngu nghia dung khoa pham vi (tai lieu HOAC khoa hoc)', '_cache.TryGet(userId, CacheScopeOf(session), queryVector)' in RAG
    and 'session.DocumentId ?? session.CourseId' in RAG)
CR = doc('Zenith.Infrastructure', 'Repositories', 'ChatRepository.cs')
chk('phien chat mac dinh loai phien khoa hoc ra (CourseId == null)', 's.DocumentId == documentId && s.CourseId == null && !s.IsSocratic' in CR)
# 🔧 (2026-11-23, đợt 43) ChatController mỏng đi: kiểm quyền khoá học nay nằm trong GetChatPageQuery (mở trang) và
# ToggleSocraticCommand (bật/tắt Socratic) — hai cửa mở phiên khoá học, mỗi cửa phải có một lần kiểm.
CC = doc('Zenith.Application', 'Features', 'Chat', 'Queries', 'GetChatPageQuery.cs') + doc('Zenith.Application', 'Features', 'Chat', 'Commands', 'ToggleSocraticCommand.cs')
chk('mo phien khoa hoc phai qua kiem quyen', bo_chu_thich(CC).count('CanOpenCourseAsync(') >= 2)
