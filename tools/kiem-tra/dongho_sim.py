# -*- coding: utf-8 -*-
# 🆕 (2026-10-07, đợt 23) Mô phỏng ĐỒNG HỒ LÀM BÀI Ở MÁY CHỦ + HẠN MỨC AI THEO NGÀY + CHẶN SỐ CÂU.
#
# Ba thứ này là các lỗ nền móng vá ở đợt 23. xUnit kiểm từng hàm; tệp này kiểm thứ xUnit không
# kiểm được: MỘT NGƯỜI CỐ TÌNH PHÁ (tải lại trang, mở thẳng câu giữa, nộp trễ, khai gian thời
# gian, gọi AI đều tay cả ngày) qua một CHUỖI thao tác ngẫu nhiên có lấy được lợi gì không.
#
# Hằng số đọc từ mã C#. Luật viết lại bằng Python theo đúng ExamClock.cs — nếu hai bên lệch
# nhau thì các phép kiểm "đọc mã" ở cuối tệp sẽ báo.
import os, random, re, sys

GOC = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
def doc(*p): return open(os.path.join(GOC, *p), encoding='utf-8-sig').read()
def hang_so(src, ten):
    m = re.search(r'const\s+int\s+' + ten + r'\s*=\s*([0-9 *]+);', src)
    if not m: sys.exit('dongho_sim: khong tim thay hang so ' + ten)
    return eval(m.group(1))

E = doc('Zenith.Application', 'Features', 'Quizzes', 'ExamClock.cs')
Q = doc('Zenith.Application', 'Common', 'AiQuota.cs')
L = doc('Zenith.Application', 'Common', 'GenerationLimits.cs')
S = doc('Zenith.Application', 'Features', 'Quizzes', 'Commands', 'SubmitQuizCommand.cs')
# 🔧 (2026-11-23, đợt 43) Logic trang làm bài (Take/Next, gắn đồng hồ) đã dời từ QuizController sang tầng Application
# (TakeQuizService) — kiểm ở nơi mã đang sống, không phải nơi cũ.
C = doc('Zenith.Application', 'Features', 'Quizzes', 'TakeQuizService.cs')
B = doc('Zenith.Web', 'Controllers', 'ZenithControllerBase.cs')
PR = doc('Zenith.Web', 'Program.cs')

GRACE = hang_so(E, 'GraceSeconds'); STALE = hang_so(E, 'UntimedStaleSeconds'); TOL = hang_so(E, 'TimeoutToleranceSeconds')
QUOTA = hang_so(Q, 'DefaultDailyLimit')
MINQ, MAXQ, DEFQ = hang_so(L, 'MinQuizQuestions'), hang_so(L, 'MaxQuizQuestions'), hang_so(L, 'DefaultQuizQuestions')
MINF, MAXF, DEFF = hang_so(L, 'MinFlashcards'), hang_so(L, 'MaxFlashcards'), hang_so(L, 'DefaultFlashcards')

def chk(ten, dk): print(('PASS ' if dk else 'FAIL ') + ten)

# ── bản Python của ExamClock ───────────────────────────────────────────────────────────
def co_gh(lim): return lim is not None and lim > 0
def elapsed(start, now): return max(0, int(now - start))
def can_resume(start, now, lim):
    e = elapsed(start, now)
    return e < lim if co_gh(lim) else e < STALE
def on_open(start, now, lim, first):
    if start is None: return 'fresh'
    if can_resume(start, now, lim): return 'resume'
    return 'fresh' if first else 'resume'
def resolve(start, now, lim, client, says_timeout):
    tran = lim if co_gh(lim) else STALE
    if start is None:
        k = min(max(client, 0), tran)
        return k, co_gh(lim) and says_timeout and k >= tran - TOL, False
    e = elapsed(start, now)
    if not co_gh(lim): return min(e, tran), False, True
    return min(e, tran), (e > tran + GRACE) or (says_timeout and e >= tran - TOL), True

# ── mô hình máy chủ: bảng QuizStart của MỘT người trên MỘT bài ─────────────────────────
class MayChu:
    def __init__(self, lim): self.lim = lim; self.mo = []      # các mốc đang mở
    def take(self, now, first):
        moi_nhat = max(self.mo) if self.mo else None
        if on_open(moi_nhat, now, self.lim, first) == 'resume': return moi_nhat, False
        self.mo = [now]                                        # đóng mốc cũ, mở mốc mới
        return now, True
    def submit(self, now, client, says_timeout):
        moc = max(self.mo) if self.mo else None
        kq = resolve(moc, now, self.lim, client, says_timeout)
        self.mo = []                                           # đóng TẤT CẢ
        return moc, kq

# ── 1. kẻ phá ngẫu nhiên trên đề thi thử ───────────────────────────────────────────────
rnd = random.Random(2310)
LIM = 1800
ok_khong_loi = ok_tran = ok_co = ok_khai = True
vi_du = None
for _ in range(20000):
    mc = MayChu(LIM); t = 0.0
    mc.take(t, True); luot_bat_dau = t
    for _ in range(rnd.randint(0, 12)):
        t += rnd.choice([1, 5, 30, 120, 400, 900, 2000])
        first = rnd.random() < 0.5                             # tải lại câu đầu, hoặc mở thẳng câu giữa
        _, fresh = mc.take(t, first)
        if fresh: luot_bat_dau = t                             # lượt mới: đáp án cũ đã bị xoá
    t += rnd.choice([0, 3, 60, 600, 1700, 1795, 1810, 1830, 2500, 5000])
    khai = rnd.choice([0, 5, 60, LIM, 10**9, -3]); bao_het = rnd.random() < 0.5
    moc, (ghi, het, tu_may_chu) = mc.submit(t, khai, bao_het)
    that = t - luot_bat_dau                                    # thời gian THẬT của lượt được chấm
    # (a) không ghi nhận được thời gian TỐT hơn thật (trừ khi thật đã vượt giới hạn ⇒ ghi đúng giới hạn)
    if ghi < min(int(that), LIM): ok_khong_loi = False; vi_du = (that, ghi)
    # (b) không bao giờ vượt giới hạn
    ok_tran &= 0 <= ghi <= LIM
    # (c) vượt giới hạn quá dung sai thì LUÔN mang cờ hết giờ, khai gì cũng vậy
    if that > LIM + GRACE and not het: ok_co = False
    # (d) con số khai không bao giờ được dùng khi có mốc
    ok_khai &= tu_may_chu and moc is not None
chk('ke pha: khong the lam thoi gian ghi nhan TOT hon thoi gian that', ok_khong_loi)
chk('ke pha: thoi gian ghi nhan nam trong [0, gioi han]', ok_tran)
chk('ke pha: lam qua gio qua dung sai thi LUON co co het gio', ok_co)
chk('ke pha: luon co moc may chu, so tu khai khong duoc dung', ok_khai)

# Tổng thời gian mà MỘT lượt được chấm có thể kéo dài: tải lại câu đầu khi còn giờ không cho thêm giờ.
mc = MayChu(LIM); mc.take(0, True)
them_gio = any(mc.take(t, True)[1] for t in range(1, LIM))
chk('tai lai cau dau khi con gio KHONG mo luot moi (lo hong cu)', not them_gio)
chk('het gio roi mo lai cau dau thi mo luot moi (khong tu nop bai cu)', mc.take(LIM + 1, True)[1])
mc = MayChu(LIM); mc.take(0, True)
chk('het gio roi mo thang cau giua thi KHONG co luot moi', not mc.take(LIM + 500, False)[1])

# ── 2. các ca biên của Resolve ─────────────────────────────────────────────────────────
chk('tu nop dung luc het gio la het gio', resolve(0, LIM + 2, LIM, LIM, True)[1])
chk('khai het gio khi con nhieu gio: khong tin', not resolve(0, 300, LIM, LIM, True)[1])
chk('nop tay tre trong dung sai: khong gan co', not resolve(0, LIM + GRACE, LIM, 0, False)[1])
chk('nop tre qua dung sai 1 giay: gan co', resolve(0, LIM + GRACE + 1, LIM, 0, False)[1])
chk('quiz khong gioi han: khong bao gio het gio', not resolve(0, 10**7, None, 0, True)[1])
chk('quiz khong gioi han: thoi gian bi chan o moc bo do', resolve(0, 10**7, None, 0, False)[0] == STALE)
chk('khong co moc: so khai bi kep', resolve(None, 0, LIM, 10**9, False)[0] == LIM and resolve(None, 0, LIM, -9, False)[0] == 0)
chk('gioi han 0 hoac am coi nhu khong gioi han', not resolve(0, 600, 0, 0, True)[1] and not resolve(0, 600, -1, 0, True)[1])
chk('dung sai hop ly (5..60 giay) va nho hon gioi han ngan nhat co nghia', 5 <= GRACE <= 60 and TOL < GRACE)

# ── 3. hạn mức AI: gọi đều tay dưới trần phút suốt 24 giờ ──────────────────────────────
m = re.search(r'AddPolicy\("ai".*?PermitLimit\s*=\s*(\d+)', PR, re.S)
PHUT = int(m.group(1)) if m else sys.exit('dongho_sim: khong doc duoc PermitLimit cua chinh sach ai')
def mo_phong_ngay(moi_phut, gioi_han):
    dem = 0; qua = 0
    for _ in range(24 * 60):
        for _ in range(min(moi_phut, PHUT)):                   # trần phút chặn trước
            if gioi_han <= 0 or dem < gioi_han: dem += 1; qua += 1
    return qua
chk('truoc dot 23: goi deu %d luot/phut qua duoc %d luot/ngay' % (PHUT - 1, (PHUT - 1) * 1440), mo_phong_ngay(PHUT - 1, 0) == (PHUT - 1) * 1440)
chk('sau dot 23: cung kieu goi do chi qua duoc %d luot' % QUOTA, mo_phong_ngay(PHUT - 1, QUOTA) == QUOTA)
chk('han muc ngay lon hon han muc phut (khong chan nguoi hoc that trong mot phut)', QUOTA > PHUT)
chk('mot buoi hoc nang (~140 luot) khong cham tran', QUOTA >= 140)

# ── 4. chặn số câu / số thẻ ────────────────────────────────────────────────────────────
def kep(n, lo, hi, mac_dinh): return mac_dinh if n <= 0 else max(lo, min(hi, n))
ok_kep = all(MINQ <= kep(n, MINQ, MAXQ, DEFQ) <= MAXQ and MINF <= kep(n, MINF, MAXF, DEFF) <= MAXF
             for n in [-2**31, -1, 0, 1, 4, 5, 30, 31, 40, 41, 5000, 2**31 - 1])
chk('moi so nguyen deu bi kep vao khoang hop le', ok_kep)
chk('mac dinh nam trong khoang', MINQ <= DEFQ <= MAXQ and MINF <= DEFF <= MAXF)

# ── 5. ĐỌC MÃ: luật phải thật sự được DÙNG, không chỉ tồn tại ──────────────────────────
GQ = doc('Zenith.Application', 'Features', 'Quizzes', 'Commands', 'GenerateQuizCommand.cs')
GF = doc('Zenith.Application', 'Features', 'Flashcards', 'Commands', 'GenerateFlashcardsCommand.cs')
def bo_chu_thich(src): return '\n'.join(l for l in src.split('\n') if not l.strip().startswith('//'))
chk('sinh quiz di qua ClampQuizQuestions', 'GenerationLimits.ClampQuizQuestions(dto.QuestionCount)' in GQ)
chk('sinh quiz khong con doc dto.QuestionCount o cho khac', bo_chu_thich(GQ).count('dto.QuestionCount') == 1)
chk('sinh the di qua ClampFlashcards', 'GenerationLimits.ClampFlashcards(dto.Count)' in GF and bo_chu_thich(GF).count('dto.Count') == 1)
chk('nop bai tinh gio bang ExamClock.Resolve', 'ExamClock.Resolve(' in S)
chk('nop bai KHONG con ghi thang so trinh duyet khai', 'TimeTakenSeconds = dto.TimeTakenSeconds' not in bo_chu_thich(S))
chk('nop bai dong moc trong ca vong thu lai', bo_chu_thich(S).count('await DongMocAsync();') >= 2)
# 🔧 (2026-11-30, đợt 46) Đợt 45 đổi tên: Take mở/dùng tiếp mốc qua MoMocAsync (2 nhánh), Next đọc mốc đang mở qua
# MocDangMoAsync (Next KHÔNG được tạo mốc mới — tạo ở đó là cho phép đặt lại đồng hồ giữa bài). Luật kiểm vẫn là một:
# cả hai đường đều đi qua bảng QuizStart chứ không tin giờ trình duyệt.
chk('ca Take lan Next deu gan dong ho',
    bo_chu_thich(C).count('await MoMocAsync(') >= 2 and bo_chu_thich(C).count('await MocDangMoAsync(') >= 1)
chk('han muc ngay kiem o lop co so, theo dau [EnableRateLimiting("ai")]', 'TryConsume(' in B and 'PolicyName == "ai"' in B)
chk('bo dem han muc dang ky Singleton', 'AddSingleton(new Zenith.Application.Common.AiDailyQuota(' in PR)
T = doc('Zenith.Web', 'Views', 'Quiz', 'Take.cshtml')
chk('trang lam bai dung moc tu may chu (ElapsedMs), khong doc moc tu sessionStorage',
    'Date.now() - daTroiMs' in T and 'docPhien(khoaMocBatDau)' not in T)
