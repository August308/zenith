# Kiểm số đối số của new X(...) với hàm dựng/record của kiểu Zenith
import re,glob,sys,collections
exec(open(__file__.replace('ctor_check','resolve_check')).read().split('errs=0')[0].replace("root=sys.argv[1] if len(sys.argv)>1 else '.'","root='.'"))
def split_args(s):
    d=0;parts=[];cur=''
    for ch in s:
        if ch in '([{<': d+=1
        if ch in ')]}>': d-=1
        if ch==',' and d==0: parts.append(cur);cur=''
        else: cur+=ch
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
        a=split_args(grab(t,m.end()-1)); k=len(a)
        if not any(lo<=k<=hi for lo,hi in arity[c]):
            print(f"{f}:{t[:m.start()].count(chr(10))+1}: new {c}({k} đối số) — cần {arity[c]}");n+=1
print('TONG',n)
