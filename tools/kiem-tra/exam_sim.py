from datetime import datetime, timedelta, date
MAXS=14; MAXD=60; WEAK=70; MAXACT=30
def build(exam, now, weak, due, quizUrl, hour, active):
    loi=[]; ngayThi=exam.date() if isinstance(exam,datetime) else exam
    homNay=now.date(); conLai=(ngayThi-homNay).days
    if conLai<0: return [],conLai,["qua"]
    if conLai==0: return [],0,["homnay"]
    if conLai>MAXD: loi.append("ngày cuối")
    soCho=MAXACT-active
    if soCho<=0: return [],conLai,["lời nhắc"]
    gio=hour if hour is not None and 0<=hour<=23 else 20
    soNgay=min(conLai,MAXD)
    yeu=sorted([t for t in weak if t[2]>=2 and t[1]<WEAK and t[0].strip()], key=lambda t:t[1])
    buoi=[]; tran=min(MAXS,soCho)
    soNgayChot=2 if soNgay>=4 else 1
    soNgayKienThuc=max(0,soNgay-soNgayChot)
    ngayHoc=[]
    for i in range(soNgayKienThuc):
        d=ngayThi-timedelta(days=soNgayChot+i+1)
        if d<homNay: break
        ngayHoc.append(d)
    ngayHoc.reverse()
    chot=[]
    if due>0 and soNgayChot==2:
        chot.append((datetime.combine(ngayThi-timedelta(days=2),datetime.min.time()).replace(hour=gio),f"Quét {due} thẻ ghi nhớ","flashcards","/flashcard/review","Chốt"))
    chot.append((datetime.combine(ngayThi-timedelta(days=1),datetime.min.time()).replace(hour=gio),"Tổng ôn trước ngày thi","quiz",quizUrl or "/quiz","Chốt"))
    tranHoc=max(0,tran-len(chot))
    ngayDung=ngayHoc[max(0,len(ngayHoc)-tranHoc):]
    if not yeu and ngayDung:
        loi.append("Chưa đủ dữ liệu")
        for d in ngayDung:
            buoi.append((datetime.combine(d,datetime.min.time()).replace(hour=gio),"Luyện đề tổng hợp","quiz",quizUrl or "/quiz","Học"))
    else:
        for i,d in enumerate(ngayDung):
            if not yeu: break
            c=yeu[i%len(yeu)]; lanHai=i>=len(yeu)
            buoi.append((datetime.combine(d,datetime.min.time()).replace(hour=gio),("Ôn lại: " if lanHai else "Ôn: ")+c[0],"custom","/analysis","Lặp lại" if lanHai else "Học"))
    buoi+=chot
    han=now+timedelta(minutes=10)
    buoi=sorted([b for b in buoi if b[0]>han])
    return buoi,conLai,loi

NOW=datetime(2026,9,15,9,0)
BA=[("Chuẩn hoá",40,10),("Khoá ngoại",55,10),("Truy vấn con",65,10)]
def chk(name,cond):
    print(("PASS " if cond else "FAIL ")+name)

s,_,l=build(date(2026,9,10),NOW,BA,0,None,20,0); chk("ngay thi da qua", not s and l)
s,c,_=build(date(2026,9,15),NOW,BA,0,None,20,0); chk("thi hom nay", not s and c==0)
s,_,l=build(date(2026,10,1),NOW,BA,5,None,20,MAXACT); chk("hop day", not s and any("lời nhắc" in x for x in l))
s,_,_=build(date(2026,9,30),NOW,BA,3,None,20,0); chk("buoi cuoi truoc ngay thi", s[-1][0].date()==date(2026,9,29) and s[-1][4]=="Chốt")
s,_,_=build(date(2026,9,16),NOW,BA,0,None,20,0); chk("khong qua khu", all(b[0]>NOW for b in s))
TOI=datetime(2026,9,15,21,0)
s,_,_=build(date(2026,9,25),TOI,BA,0,None,20,0); chk("gio da troi qua", all(b[0]>TOI for b in s) and not any(b[0].date()==TOI.date() for b in s))
s,_,_=build(date(2026,9,25),NOW,BA,0,None,20,0); hoc=[b for b in s if b[4]=="Học"]; chk("yeu nhat truoc","Chuẩn hoá" in hoc[0][1])
s,_,_=build(date(2026,9,29),NOW,BA,0,None,20,0); chk("lap lai", any(b[4]=="Lặp lại" for b in s))
s,_,_=build(date(2026,11,1),NOW,BA,9,None,20,MAXACT-3); chk("<=3 cho", len(s)<=3)
s,_,_=build(date(2026,11,1),NOW,BA,9,None,20,0); chk("<=14", len(s)<=MAXS)
s,_,l=build(NOW.date()+timedelta(days=120),NOW,BA,0,None,20,0); chk("thi xa", s and any("ngày cuối" in x for x in l))
s,_,l=build(date(2026,9,25),NOW,[],0,"/quiz/take/abc",20,0); chk("chua co diem yeu", s and all(b[2]=="quiz" for b in s) and any("Chưa đủ" in x for x in l))
s,_,l=build(date(2026,9,25),NOW,[("Ngẫu nhiên",0,1)],0,None,20,0); chk("1 cau khong yeu", any("Chưa đủ" in x for x in l))
s,_,_=build(date(2026,9,25),NOW,BA,12,None,20,0); chk("co the den han", any(b[2]=="flashcards" and "12" in b[1] for b in s))
s,_,_=build(date(2026,9,25),NOW,BA,0,None,20,0); chk("khong the", not any(b[2]=="flashcards" for b in s))
s,_,_=build(date(2026,9,25),NOW,BA,0,None,6,0); chk("gio rieng", all(b[0].hour==6 for b in s))
s,_,_=build(date(2026,10,5),NOW,BA,4,None,20,0); chk("tang dan", [b[0] for b in s]==sorted(b[0] for b in s))
from collections import Counter
s,_,_=build(date(2026,10,5),NOW,BA,4,None,20,0); cnt=Counter((b[0].date(),b[1]) for b in s); chk("khong trung", all(v==1 for v in cnt.values()))
s,_,_=build(date(2026,9,25),NOW,BA,5,"/quiz/take/abc",20,0); chk("url an toan", all(b[3].startswith("/") for b in s))
s,_,_=build(date(2026,9,25),NOW,BA,5,None,20,0); chk("kind hop le", all(b[2] in ("document","quiz","flashcards","custom") for b in s))
