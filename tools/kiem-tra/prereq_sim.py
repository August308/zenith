import json,re
MAXEDGES=120; MAXDEPTH=4; MAXTOPICS=25
def parse(js, known=None):
    kq=[]
    if not js or not js.strip(): return kq
    s=js.strip(); mo=s.find('['); dong=s.rfind(']')
    if mo<0 or dong<=mo: return kq
    s=s[mo:dong+1]
    try: tho=json.loads(s)
    except Exception: return kq
    if tho is None: return kq
    biet={t.lower() for t in known} if known is not None else None
    daCo=set()
    for c in tho:
        if len(kq)>=MAXEDGES: break
        f=(c.get('from') or '').strip(); t=(c.get('to') or '').strip()
        if not f or not t: continue
        if f.lower()==t.lower(): continue
        if biet is not None and (f.lower() not in biet or t.lower() not in biet): continue
        if (f.lower(),t.lower()) in daCo: continue
        daCo.add((f.lower(),t.lower())); kq.append((f,t))
    return kq

def find_root(edges, weak, is_weak):
    duong=[weak]
    if not edges or not weak.strip(): return (weak,weak,duong)
    truoc={}
    for f,t in edges: truoc.setdefault(t.lower(),[]).append(f)
    daTham={weak.lower()}; hien=weak
    for _ in range(MAXDEPTH):
        ds=truoc.get(hien.lower())
        if not ds: break
        ke=next((t for t in ds if t.lower() not in daTham and is_weak(t)), None)
        if ke is None: break
        daTham.add(ke.lower()); duong.insert(0,ke); hien=ke
    return (weak,duong[0],duong)

def find_all(edges, weaks, is_weak, mx=3):
    kq=[]
    for t in (weaks or []):
        if len(kq)>=mx: break
        r=find_root(edges,t,is_weak)
        if r[1].lower()!=r[0].lower(): kq.append(r)
    return kq

CHUDE=["Phụ thuộc hàm","Chuẩn hoá 3NF","Khoá chính","Chỉ mục"]
DOTHI=[("Phụ thuộc hàm","Chuẩn hoá 3NF"),("Khoá chính","Phụ thuộc hàm"),("Khoá chính","Chỉ mục")]
def ok(n,c): print(("PASS " if c else "FAIL ")+n)

ok("parse binh thuong", len(parse('[{"from":"Phụ thuộc hàm","to":"Chuẩn hoá 3NF"}]',CHUDE))==1)
ok("parse boc khoi ma", len(parse('```json\n[{"from":"Khoá chính","to":"Chỉ mục"}]\n```',CHUDE))==1)
ok("parse hong -> rong", parse('[{"from": bể rồi',CHUDE)==[] and parse('xin lỗi',CHUDE)==[] and parse(None,CHUDE)==[] and parse('',CHUDE)==[])
ok("loai tu tro", parse('[{"from":"Khoá chính","to":"Khoá chính"}]',CHUDE)==[])
ok("loai chu de bia", parse('[{"from":"Đại số quan hệ","to":"Chuẩn hoá 3NF"}]',CHUDE)==[])
ok("khong co danh sach -> giu", len(parse('[{"from":"A","to":"B"}]'))==1)
ok("loai trung", len(parse('[{"from":"Khoá chính","to":"Chỉ mục"},{"from":"khoá chính","to":"CHỈ MỤC"}]',CHUDE))==1)
nhieu=",".join('{"from":"A%d","to":"B%d"}'%(i,i) for i in range(MAXEDGES+50))
ok("chan tran canh", len(parse("["+nhieu+"]"))<=MAXEDGES)

r=find_root(DOTHI,"Chuẩn hoá 3NF",lambda t:True)
ok("goc re sau nhat", r[1]=="Khoá chính" and r[2]==["Khoá chính","Phụ thuộc hàm","Chuẩn hoá 3NF"])
yeu={"Chuẩn hoá 3NF","Phụ thuộc hàm"}
r=find_root(DOTHI,"Chuẩn hoá 3NF",lambda t:t in yeu)
ok("dung o tang khong yeu", r[1]=="Phụ thuộc hàm" and len(r[2])==2)
r=find_root(DOTHI,"Chuẩn hoá 3NF",lambda t:False)
ok("khong ai yeu -> chinh no", r[1]=="Chuẩn hoá 3NF" and len(r[2])==1)
r=find_root(DOTHI,"Giao dịch",lambda t:True)
ok("ngoai do thi", r[1]=="Giao dịch")
ok("do thi rong", find_root([], "A", lambda t:True)[1]=="A")
r=find_root([("A","B"),("B","A")],"A",lambda t:True)
ok("vong 2 dinh khong treo", r[2]==["B","A"])
r=find_root([("A","B"),("B","C"),("C","A")],"A",lambda t:True)
ok("vong 3 dinh", len(r[2])<=MAXDEPTH+1 and len(set(r[2]))==len(r[2]))
dai=[("T%d"%(i+1),"T%d"%i) for i in range(10)]
r=find_root(dai,"T0",lambda t:True)
ok("chuoi dai bi cat", len(r[2])==MAXDEPTH+1)
yeu3={"Chuẩn hoá 3NF","Phụ thuộc hàm","Chỉ mục"}
ds=find_all(DOTHI,list(yeu3),lambda t:t in yeu3)
ok("findall chi giu sau hon", all(c[1].lower()!=c[0].lower() for c in ds) and not any(c[0]=="Chỉ mục" for c in ds))
ok("findall gioi han", len(find_all(DOTHI,["Chuẩn hoá 3NF","Phụ thuộc hàm"],lambda t:t in yeu,1))<=1)
ok("findall null", find_all(DOTHI,None,lambda t:True)==[])
prompt_topics=["ChuDe%d"%i for i in range(100)][:MAXTOPICS]
ok("prompt cat bot", "ChuDe%d"%MAXTOPICS not in "\n".join(prompt_topics))
