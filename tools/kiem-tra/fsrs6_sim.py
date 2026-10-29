# 🆕 (2026-10-22, đợt 27) MÔ PHỎNG 1:1 FsrsScheduler (FSRS-6) BẰNG PYTHON.
#
# Vì sao có tệp này: môi trường phát triển cùng trợ lý AI không chạy được `dotnet test`. Trước khi tin các
# kỳ vọng trong FsrsSchedulerTests.cs, ta chạy cùng công thức bằng Python và:
#   ① đối chiếu từng công thức lõi với THƯ VIỆN THAM CHIẾU py-fsrs 6.3.2 (nếu cài được:
#      `pip install fsrs==6.3.2`) — sai khác phải < 1e-9;
#   ② kiểm từng tính chất mà test C# khẳng định (cùng số liệu đầu vào).
# Cách chạy:  python3 tools/kiem-tra/fsrs6_sim.py      (in PASS/FAIL từng dòng, mã thoát 1 nếu có FAIL)
import math, sys
DEF=[0.212,1.2931,2.3065,8.2956,6.4133,0.8334,3.0194,0.001,1.8722,0.1666,0.796,1.4835,0.0614,0.2629,1.6483,0.6014,1.8729,0.5425,0.0912,0.0658,0.1542]
MinS=0.01; MaxI=36500
NEW,LEARN,REVIEW,RELEARN=0,1,2,3
def norm(p):
    if p is None: return DEF
    if len(p)==21 and all(math.isfinite(x) for x in p): return p
    if len(p)==19 and all(math.isfinite(x) for x in p): return list(p)+[0.0,0.5]
    return DEF
def decay(w): return -w[20]
def factor(w): d=decay(w); return 0.9**(1/d)-1
def R(t,S,w=None):
    w=norm(w)
    if S<=0: return 0
    if t<=0: return 1
    return (1+factor(w)*t/S)**decay(w)
def interval(S,dr=0.9,w=None):
    w=norm(w)
    if S<=0: return 1
    if dr<=0: return MaxI
    if dr>=1: return 1
    d=decay(w); f=factor(w)
    days=S/f*(dr**(1/d)-1)
    if not math.isfinite(days): return MaxI
    if days>=MaxI: return MaxI
    if days<=1: return 1
    return int(round_half_even(days))
def round_half_even(x):
    return round(x)  # Python round = banker's, như Math.Round mặc định của C#
def D0(w,g,clamp=True):
    v=w[4]-math.exp(w[5]*(g-1))+1
    return min(10,max(1,v)) if clamp else v
def nextD(w,D,g):
    delta=-w[6]*(g-3); damped=D+delta*(10-D)/9
    rev=w[7]*D0(w,4,False)+(1-w[7])*damped
    return min(10,max(1,rev))
def recallS(w,D,S,Rv,g):
    hp=w[15] if g==2 else 1; eb=w[16] if g==4 else 1
    return S*(1+math.exp(w[8])*(11-D)*S**(-w[9])*(math.exp(w[10]*(1-Rv))-1)*hp*eb)
def lapseS(w,D,S,Rv):
    long=w[11]*D**(-w[12])*((S+1)**w[13]-1)*math.exp(w[14]*(1-Rv))
    short=S/math.exp(w[17]*w[18])
    return min(long,short)
def shortS(w,S,g):
    inc=math.exp(w[17]*(g-3+w[18]))*S**(-w[19])
    if g>=2: inc=max(inc,1.0)
    return S*inc
def review(cur,g,last,now,p=None):
    # cur=(S,D,state,reps,lapses); last/now in days (float) or None
    w=norm(p); g=min(4,max(1,g))
    S0,Dc,st,reps,laps=cur
    isNew= st==NEW or S0<=0 or last is None
    el=0
    if isNew:
        S=max(MinS,w[g-1]); D=D0(w,g); Rv=0
    else:
        el=max(0,now-last); Rv=R(el,S0,w); D=nextD(w,Dc,g)
        if el<1:
            S=shortS(w,S0,g)
            if g==1 and st==REVIEW: laps+=1
        elif g==1:
            S=lapseS(w,D,S0,Rv); S=min(S,S0)
            if st==REVIEW: laps+=1
        else:
            S=recallS(w,D,S0,Rv,g)
    S=min(MaxI,max(MinS,S)); D=min(10,max(1,D))
    if g==1: ns= RELEARN if st==REVIEW else LEARN
    elif isNew: ns= REVIEW if g==4 else LEARN
    elif el<1 and st in (LEARN,RELEARN): ns=st
    else: ns=REVIEW
    iv=interval(S,0.9,w)
    if g==1: iv=1
    nreps=0 if g==1 else (reps+1 if (el>=1 or isNew) else reps)
    return (S,D,ns,nreps,laps,iv,Rv)
def preview(cur,last,now,p=None):
    return [review(cur,g,last,now,p)[5] for g in (1,2,3,4)]


HONG=[]
def ok(c,m):
    print(('PASS ' if c else 'FAIL ')+m)
    if not c: HONG.append(m)

def doi_chieu_py_fsrs():
    try:
        from fsrs import Scheduler, Rating, Card
    except ImportError:
        print('BỎ QUA đối chiếu py-fsrs (chưa cài: pip install fsrs==6.3.2)'); return
    import datetime
    sch=Scheduler()
    for g in (1,2,3,4):
        ok(abs(sch._initial_stability(rating=Rating(g))-DEF[g-1])<1e-12,'py-fsrs S0 g=%d'%g)
        ok(abs(sch._initial_difficulty(rating=Rating(g),clamp=True)-D0(DEF,g))<1e-12,'py-fsrs D0 g=%d'%g)
    for (D,S,Rv,g) in [(5,10,0.9,3),(2,50,0.7,2),(9,3,0.95,4),(7,1.5,0.5,3)]:
        ok(abs(sch._next_recall_stability(difficulty=D,stability=S,retrievability=Rv,rating=Rating(g))-recallS(DEF,D,S,Rv,g))<1e-9,'py-fsrs recall %s'%((D,S,Rv,g),))
        ok(abs(sch._next_forget_stability(difficulty=D,stability=S,retrievability=Rv)-lapseS(DEF,D,S,Rv))<1e-9,'py-fsrs forget %s'%((D,S,Rv),))
        ok(abs(sch._short_term_stability(stability=S,rating=Rating(g))-shortS(DEF,S,g))<1e-9,'py-fsrs short-term %s'%((S,g),))
        ok(abs(sch._next_difficulty(difficulty=D,rating=Rating(g))-nextD(DEF,D,g))<1e-9,'py-fsrs difficulty %s'%((D,g),))
    c=Card(); c.stability=10; c.last_review=datetime.datetime(2026,1,1,tzinfo=datetime.timezone.utc)
    for t in (3,10,30,90):
        r=sch.get_card_retrievability(c,current_datetime=c.last_review+datetime.timedelta(days=t))
        ok(abs(r-R(t,10))<1e-9,'py-fsrs R(t=%d)'%t)

if __name__=='__main__':
    def DaOn(S=10,D=5): return (S,D,REVIEW,3,0)
    TheMoi=(0,0,NEW,0,0)
    now=1000.0
    ok(abs(R(10,10)-0.9)<1e-6 and abs(R(100,100)-0.9)<1e-6,'R(S)=0.9')
    r10,r30,r90=R(10,10),R(30,10),R(90,10); ok(r10>r30>r90>0,'monotone')
    ok(interval(10)==10 and interval(45)==45,'interval=S')
    ok(interval(30,0.95)<interval(30,0.9)<interval(30,0.8),'retention knob %s %s %s'%(interval(30,0.95),interval(30,0.9),interval(30,0.8)))
    ok(review(TheMoi,4,None,now)[2]==REVIEW,'easy new -> review')
    ok(review(TheMoi,4,None,now)[1]<review(TheMoi,2,None,now)[1],'easy D < hard D')
    som=review(DaOn(),3,now-5,now)[0]; dung=review(DaOn(),3,now-10,now)[0]; muon=review(DaOn(),3,now-60,now)[0]
    ok(som<dung<muon,'late recall bigger %.2f %.2f %.2f'%(som,dung,muon))
    ok(abs(review(DaOn(),3,now-10,now)[6]-0.9)<1e-3,'R at due = .9')
    for s in (1,5,20,100): ok(review(DaOn(s),1,now-s,now)[0]<=s,'lapse <= S (%s)'%s)
    ok(review(DaOn(100),1,now-100,now)[5]==1,'again -> 1 day')
    k=review((10,5,REVIEW,7,2),1,now-10,now); ok(k[4]==3 and k[3]==0 and k[2]==RELEARN,'lapse counts')
    k=review((1.5,7,RELEARN,0,1),3,now-1,now); ok(k[2]==REVIEW and k[3]==1,'relearn graduate')
    c=DaOn()
    for i in range(20): c=review(c,2,now-10,now)[:5]
    b=c[1]
    for i in range(5): c=review(c,4,now-10,now)[:5]
    ok(c[1]<b,'ease hell escape %.2f->%.2f'%(b,c[1]))
    c=DaOn(); inr=True
    for i in range(60):
        c=review(c,[1,2,3,4][i%4],now-3,now)[:5]
        inr = inr and 1<=c[1]<=10 and MinS<=c[0]<=MaxI
    ok(inr,'ranges')
    tn=review(DaOn(),3,now-4/24,now)[0]; dh=review(DaOn(),3,now-10,now)[0]; ok(tn<dh,'same day < due %.2f %.2f'%(tn,dh))
    for cur in (TheMoi,DaOn(),DaOn(50,2),DaOn(3,9)):
        last=None if cur[2]==NEW else now-10
        pv=preview(cur,last,now); ok(all(pv[i]<=pv[i+1] for i in range(3)),'preview monotone %s'%pv)
    # legacy sm2 conversion 60 days
    S=60; D=min(10,max(1,10-(2.5-1.3)*(5/1.2)))
    k=review((S,D,REVIEW,8,0),3,now-60,now); ok(k[5]>30,'sm2 keep progress %s'%k[5])
    ok(review(DaOn(30000,1),4,now-30000,now)[5]<=MaxI,'max interval')
    ok(review(DaOn(),3,now+5,now)[5]>=1,'future last')
    # legacy 19 params == appended [0,0.5]
    F5=[0.40255,1.18385,3.173,15.69105,7.1949,0.5345,1.4604,0.0046,1.54575,0.1192,1.01925,1.9395,0.11,0.29605,2.2698,0.2315,2.9898,0.51655,0.6621]
    a=review(DaOn(),3,now-10,now,F5); b2=review(DaOn(),3,now-10,now,F5+[0.0,0.5]); ok(a==b2,'legacy19 == +[0,.5]')
    ok(abs(R(30,10,F5)-(1+19/81*3)**-0.5)<1e-9,'legacy decay .5 curve')
    # same-day Good never lowers stability
    for S in (0.5,2,10,100,1000): ok(review(DaOn(S),3,now-0.1,now)[0]>=S-1e-9,'same-day good no drop S=%s -> %.3f'%(S,review(DaOn(S),3,now-0.1,now)[0]))
    # same-day Again lowers
    ok(review(DaOn(10),1,now-0.1,now)[0]<10,'same-day again lowers')
    # Bản đồ sao giữ đường −0,5: 200 ngày không đụng tới thì sao phải mờ (< 0,45)
    ok((1+19/81*200/7)**-0.5<0.45 and R(200,7)>0.45,'skymap can giu duong -0.5 (FSRS-6 mac dinh %.3f)'%R(200,7))

    # ── Các test mới của đợt 27 (cùng số liệu với FsrsSchedulerTests.cs) ──
    ok([review(TheMoi,g,None,now)[5] for g in (1,2,3,4)]==[1,1,2,8],'the moi 1/1/2/8')
    ok(abs(factor(DEF)-(0.9**(1/-0.1542)-1))<1e-12,'factor mac dinh')
    ok(abs(factor(F5+[0,0.5])-19/81)<1e-12,'factor FSRS-5 = 19/81')
    ok(R(90,10)>R(90,10,F5),'FSRS-6 thoai hon o 9S')
    for g in (2,3,4): ok(review(DaOn(10),g,now-3/24,now)[0]>=10,'trong ngay nho duoc khong giam (g=%d)'%g)
    yeu=review(DaOn(2),4,now-1/24,now)[0]/2; ben=review(DaOn(200),4,now-1/24,now)[0]/200
    ok(yeu>ben,'the ben on trong ngay it tac dung %.3f > %.3f'%(yeu,ben))
    for s in (5,30,300): ok(review(DaOn(s),1,now-s,now)[0]<=s/math.exp(DEF[17]*DEF[18])+1e-9,'quen <= S/e^(w17w18) (S=%s)'%s)
    for w20 in (0.1,0.1542,0.3,0.5,0.8):
        w=list(DEF); w[20]=w20; ok(interval(37,0.9,w)==37,'interval=S voi w20=%s'%w20)
    for g in (1,2,3,4):
        a=review(DaOn(),g,now-12,now,F5); b=review(DaOn(),g,now-12,now,F5+[0.0,0.5]); ok(a==b,'legacy19 g=%d'%g)

    doi_chieu_py_fsrs()
    print('\n%d FAIL' % len(HONG) if HONG else '\nTẤT CẢ PASS')
    sys.exit(1 if HONG else 0)
