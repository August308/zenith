# Kiểm cú pháp JS bên trong <script> của .cshtml: thay biểu thức Razor bằng hằng số rồi node --check
import re,subprocess,tempfile,os,sys,glob
def strip_razor(js):
    out=[];i=0
    while i<len(js):
        c=js[i]
        if c=='@' and i+1<len(js):
            j=i+1
            if js[j]=='(' or js.startswith('Html.Raw(',j) or js.startswith('Json.Serialize(',j):
                k=js.index('(',j); d=0
                while k<len(js):
                    if js[k]=='(':d+=1
                    elif js[k]==')':
                        d-=1
                        if d==0:break
                    k+=1
                out.append('0'); i=k+1; continue
            m=re.match(r'@[A-Za-z_][\w.]*',js[i:])
            if m: out.append('0'); i+=m.end(); continue
        out.append(c); i+=1
    return ''.join(out)
bad=0
for p in sys.argv[1:] or glob.glob('**/*.cshtml',recursive=True):
    s=open(p,encoding='utf-8-sig').read()
    s=re.sub(r'@\*.*?\*@','',s,flags=re.S)
    for n,body in enumerate(re.findall(r'<script(?![^>]*\bsrc=)[^>]*>(.*?)</script>',s,flags=re.S)):
        js=strip_razor(body).replace('<text>','').replace('</text>','')
        f=tempfile.NamedTemporaryFile('w',suffix='.js',delete=False,encoding='utf-8'); f.write(js); f.close()
        r=subprocess.run(['node','--check',f.name],capture_output=True,text=True)
        os.unlink(f.name)
        if r.returncode: print('JS LỖI',p,'#%d'%n, r.stderr.split(chr(10))[3] if len(r.stderr.split(chr(10)))>3 else r.stderr[:200]); bad+=1
print('JS-IN-RAZOR TONG',bad)
