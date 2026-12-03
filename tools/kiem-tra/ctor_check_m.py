# Kiểm số đối số của new X(...) với hàm dựng/record của kiểu Zenith
import re,glob,sys,collections
# 🔧 (2026-11-01, đợt 35) Đọc resolve_check.py (bản check_all.sh gọi), không phải resolve_check_m.py — bản _m trùng từng byte
# và đã xoá. Trước đây thay 'ctor_check' → 'resolve_check' nên tên tệp ra 'resolve_check_m.py'.
exec(open(__file__.replace('ctor_check_m','resolve_check')).read().split('errs=0')[0].replace("root=sys.argv[1] if len(sys.argv)>1 else '.'","root='.'"))
# 🔧 (2026-11-01, đợt 35) '<' / '>' CHỈ là ngoặc khi là danh sách kiểu generic (List<int>, Dictionary<string, int>).
# Bản cũ coi MỌI '>' là dấu đóng ⇒ lambda "a => a.Correct" và phép so sánh "x > 0" làm lệch độ sâu, đếm thiếu đối số
# ở mọi lời gọi có lambda: báo nhầm new QuenInfo / new Profile / new DueResultLine dù dotnet build xanh.
def _generic_end(s,i):
    """s[i]=='<': trả về vị trí ngay sau '>' khớp nếu đoạn này là danh sách kiểu generic, ngược lại None.
    Quét cân ngoặc (không dùng biểu thức chính quy "tham" — nó nuốt từ '<' đầu tới '>' cuối qua nhiều tham số)."""
    d=0;j=i
    while j<len(s):
        c=s[j]
        if c=='<': d+=1
        elif c=='>':
            d-=1
            if d==0: return j+1
        elif not (c.isalnum() or c in '_ \t\n,.?[]'): return None
        j+=1
    return None
def split_args(s):
    d=0;parts=[];cur='';i=0
    while i<len(s):
        ch=s[i]
        if ch=='<' and i>0 and (s[i-1].isalnum() or s[i-1]=='_'):
            e=_generic_end(s,i)
            if e: cur+=s[i:e]; i=e; continue
        if ch in '([{': d+=1
        if ch in ')]}': d-=1
        if ch==',' and d==0: parts.append(cur);cur=''
        else: cur+=ch
        i+=1
    if cur.strip(): parts.append(cur)
    return parts
def grab(t,i):
    d=0;j=i
    while j<len(t):
        if t[j]=='(':d+=1
        elif t[j]==')':
            d-=1
            if d==0:return t[i+1:j]
        j+=1
arity=collections.defaultdict(list)
for c,lst in types.items():
    for ns,p,f in lst:
        t=S[f]
        for m in re.finditer(r'\brecord\s+(?:class\s+|struct\s+)?'+c+r'\s*(?:<[^>]*>)?\s*\(',t):
            a=split_args(grab(t,m.end()-1));arity[c].append((sum(1 for x in a if '=' not in x),len(a)))
        for m in re.finditer(r'\b(?:public|internal|private|protected)\s+'+c+r'\s*\(',t):
            a=split_args(grab(t,m.end()-1));arity[c].append((sum(1 for x in a if '=' not in x and 'params ' not in x),99 if any('params ' in x for x in a) else len(a)))
        if re.search(r'\b(?:class|struct)\s+'+c+r'\b',t) and not arity[c]: arity[c].append((0,0))
n=0
for f,t in S.items():
    if 'Migrations' in f: continue
    for m in re.finditer(r'\bnew\s+([A-Z]\w*)\s*\(',t):
        c=m.group(1)
        if c not in arity or len(types[c])!=1: continue
        if la_kieu_ngoai(c,t): continue   # 🆕 (đợt 48) new Document(new Body()) của OpenXml — xem NGOAI ở resolve_check.py
        # 🔧 (đợt 35) Hai kiểu LỒNG cùng tên trong cùng namespace (SemanticChunker.Block và ReaderFormat.Block) bị bảng
        # types gộp làm một ⇒ so nhầm với hàm dựng của kiểu kia. Tên khai báo ở nhiều tệp thì không đủ thông tin: bỏ qua.
        if sum(1 for tt in S.values() if re.search(r'\b(?:record|class|struct)\s+(?:struct\s+|class\s+)?'+c+r'\b',tt))>1: continue
        a=split_args(grab(t,m.end()-1)); k=len(a)
        if not any(lo<=k<=hi for lo,hi in arity[c]):
            print(f"{f}:{t[:m.start()].count(chr(10))+1}: new {c}({k} đối số) — cần {arity[c]}");n+=1
print('TONG',n)
