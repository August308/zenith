# Kiểm mọi lời gọi Uow.<Repo>.<Method> có thật trong IUnitOfWork + interface repository
import re,glob
R='./'
u=open(R+'Zenith.Domain/Interfaces/IUnitOfWork.cs').read()
props=dict((n,t) for t,n in re.findall(r'(I\w+(?:<[\w.]+>)?)\s+(\w+)\s*\{\s*get;',u))
def methods(iface):
    base=re.match(r'(\w+)',iface).group(1)
    ms=set()
    for f in [R+'Zenith.Domain/Interfaces/Repositories/%s.cs'%base, R+'Zenith.Domain/Interfaces/Repositories/IRepository.cs']:
        try: ms|=set(re.findall(r'\s(\w+)\s*(?:<[^>]*>)?\s*\(',open(f).read()))
        except FileNotFoundError: pass
    return ms
meths={n:methods(t) for n,t in props.items()}
bad=0
for f in glob.glob(R+'**/*.cs',recursive=True)+glob.glob(R+'**/*.cshtml',recursive=True):
    if '/obj/' in f or '/bin/' in f: continue
    s=open(f,encoding='utf-8-sig').read()
    for m in re.finditer(r'\b(?:Uow|_uow|uow)\.(\w+)(?:\.(\w+))?',s):
        p,me=m.group(1),m.group(2)
        if p in ('SaveChangesAsync','TrySaveChangesAsync','ClearTracking','BeginTransactionAsync','CommitTransactionAsync','RollbackTransactionAsync','Dispose'): continue
        if p not in props: print('THIEU REPO',f,p); bad+=1; continue
        if me and me not in meths[p]: print('THIEU HAM',f,p,me); bad+=1
print('UOW TONG',bad)
