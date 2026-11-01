# Kiểm phân giải tên kiểu Zenith + thành viên lớp tĩnh (thay cho trình biên dịch)
import re,glob,sys,collections
root=sys.argv[1] if len(sys.argv)>1 else '.'
def src(f):
    t=open(f,encoding='utf-8-sig').read()
    t=re.sub(r'/\*.*?\*/',lambda m:'\n'*m.group().count('\n'),t,flags=re.S)
    t=re.sub(r'@?\$?"""[\s\S]*?"""','""',t)
    t=re.sub(r'@"(?:""|[^"])*"','""',t)
    t=re.sub(r'"(?:\\.|[^"\\\n])*"','""',t)
    t=re.sub(r"'(?:\\.|[^'\\\n])'","' '",t)
    t=re.sub(r'//[^\n]*','',t)
    return t
files=[f for f in glob.glob(root+'/**/*.cs',recursive=True) if '/obj/' not in f and '/bin/' not in f]
proj=lambda f:[x for x in f.split('/') if x.startswith('Zenith.')][0]
refs={'Zenith.Domain':[],'Zenith.Application':['Zenith.Domain'],'Zenith.Infrastructure':['Zenith.Domain','Zenith.Application'],'Zenith.Web':['Zenith.Domain','Zenith.Application','Zenith.Infrastructure'],'Zenith.Application.Tests':['Zenith.Domain','Zenith.Application']}
types=collections.defaultdict(list) # name -> [(ns,proj,file)]
members=collections.defaultdict(set)
S={}
for f in files:
    t=src(f);S[f]=t
    ns=re.search(r'^\s*namespace\s+([\w.]+)',t,re.M); ns=ns.group(1) if ns else ''
    for m in re.finditer(r'\b(?:class|record|interface|enum|struct)\s+(\w+)',t):
        c=m.group(1)
        if (ns,proj(f)) not in [(a,b) for a,b,_ in types[c]]: types[c].append((ns,proj(f),f))
        # thành viên: lấy mọi identifier đứng trước ( hoặc = hoặc { hoặc ; sau khai báo kiểu
    for m in re.finditer(r'\b(?:public|internal|private|protected)\s+(?:[\w<>\[\],.?() ]+?\s+)?(\w+)\s*(?:[(<{=;]|=>)',t):
        pass
# thành viên theo lớp: phân tích thô theo khối
def class_members(c):
    out=set()
    for ns,p,f in types[c]:
        t=S[f]
        m=re.search(r'\b(?:class|record|struct|enum|interface)\s+'+c+r'\b',t)
        if not m: continue
        i=t.find('{',m.end()); 
        head=t[m.end():i]
        out|=set(re.findall(r'(\w+)\s*[,)]',head)) # tham số record chính
        depth=0;j=i;body=[]
        while j<len(t):
            ch=t[j]
            if ch=='{':depth+=1
            elif ch=='}':
                depth-=1
                if depth==0:break
            j+=1
        b=t[i:j]
        out|=set(re.findall(r'\b(\w+)\s*(?:<[^;{}()]*?>)?\s*\(',b))
        out|=set(re.findall(r'\b(\w+)\s*(?:=|;|\{|=>)',b))
        out|=set(re.findall(r'(?:class|record|enum|struct|interface)\s+(\w+)',b))
        if 'enum' in t[m.start():m.start()+10]: out|=set(re.findall(r'\b(\w+)\b',b))
        base=re.search(r':\s*([\w.<>, ]+)$',head.strip())
        if base:
            for bc in re.findall(r'\b([A-Z]\w+)',base.group(1)):
                if bc in types and bc!=c: out|=class_members(bc)|{'__base__'}
    return out
errs=0
for f in files:
    t=S[f];p=proj(f)
    if 'Migrations' in f: continue
    ns=re.search(r'^\s*namespace\s+([\w.]+)',t,re.M); ns=ns.group(1) if ns else ''
    us=set(re.findall(r'^\s*(?:global\s+)?using\s+(?:static\s+)?([\w.]+)\s*;',t,re.M))
    alias=set(re.findall(r'^\s*using\s+(\w+)\s*=',t,re.M))
    vis=set(refs.get(p,[]))|{p}
    local=set(re.findall(r'\b(?:class|record|interface|enum|struct)\s+(\w+)',t))
    for lineno,line in enumerate(t.split('\n'),1):
        for m in re.finditer(r'(?<![\w.])([A-Z]\w*)\b(?=\s*(\.|\(|<|\s+\w+\s*[=;,)]|>|\?|\[\]))',line):
            c=m.group(1)
            if c not in types or c in local or c in alias: continue
            # 🔧 (2026-11-01, đợt 35) Tên viết hoa đứng ngay trước "(" mà KHÔNG có "new" phía trước là LỜI GỌI HÀM hoặc
            # khai báo hàm (Step(...), Grade(...), action Evidence(...)), không phải dùng kiểu — kiểu chỉ đi với "(" sau
            # "new". Trước đây chỗ này báo nhầm mỗi khi một hàm trùng tên với một kiểu ở namespace khác.
            if m.group(2)=='(' and not re.search(r'\bnew\s+$',line[:m.start()]): continue
            cands=[(n,pp) for n,pp,_ in types[c] if pp in vis]
            if not cands: 
                continue
            ok=any(n==ns or ns.startswith(n+'.') or n in us or n=='' for n,pp in cands)
            # còn là tên thành viên/biến trùng? bỏ qua nếu đi sau từ khoá khai báo tham số tên
            if not ok:
                print(f"{f}:{lineno}: kiểu '{c}' không có using ({[n for n,_ in cands]})");errs+=1
        # thành viên lớp tĩnh
        for m in re.finditer(r'(?<![\w.])([A-Z]\w*)\.([A-Z]\w*)\b',line):
            c,mem=m.groups()
            if c not in types or len(types[c])!=1 or c in alias: continue
            ms=class_members(c)
            if '__base__' in ms and mem not in ms: continue
            if mem not in ms and not re.search(r'\b(?:namespace|using)\b',line):
                print(f"{f}:{lineno}: '{c}.{mem}' — không thấy thành viên '{mem}' trong {c}");errs+=1
print('TONG',errs)
