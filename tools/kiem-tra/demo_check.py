# Mo phong CHINH XAC .NET Random (thuat toan subtractive cua Knuth) de kiem tung assert
class NetRandom:
    MBIG=2147483647; MSEED=161803398
    def __init__(self,seed):
        self._seedArray=[0]*56
        subtraction = abs(seed) if seed!=-2147483648 else 2147483647
        mj=self.MSEED-subtraction; self._seedArray[55]=mj; mk=1
        for i in range(1,55):
            ii=(21*i)%55
            self._seedArray[ii]=mk
            mk=mj-mk
            if mk<0: mk+=self.MBIG
            mj=self._seedArray[ii]
        for k in range(1,5):
            for i in range(1,56):
                self._seedArray[i]-=self._seedArray[1+(i+30)%55]
                if self._seedArray[i]<0: self._seedArray[i]+=self.MBIG
        self._inext=0; self._inextp=21
    def _sample_int(self):
        self._inext+=1
        if self._inext>=56: self._inext=1
        self._inextp+=1
        if self._inextp>=56: self._inextp=1
        r=self._seedArray[self._inext]-self._seedArray[self._inextp]
        if r==self.MBIG: r-=1
        if r<0: r+=self.MBIG
        self._seedArray[self._inext]=r
        return r
    def sample(self): return self._sample_int()*(1.0/self.MBIG)
    def next(self,a=None,b=None):
        if a is None: return self._sample_int()
        if b is None: return int(self.sample()*a)
        rng=b-a
        return int(self.sample()*rng)+a

DAYS=30; SEED=20260915
TOPICS=[("Chuẩn hoá dữ liệu",42),("Khoá chính và khoá ngoại",58),("Truy vấn lồng nhau",64),("Chỉ mục và hiệu năng",78),("Giao dịch và khoá",88)]
def build_days():
    r=NetRandom(SEED); ds=[]
    for i in range(DAYS-1,-1,-1):
        nghi=(6<=i<=7) or (i>20 and r.next(100)<30)
        soViec=0 if nghi else 1+r.next(4)
        ds.append((i,not nghi,soViec))
    return ds
def build_attempts(ds):
    r=NetRandom(SEED+1); ra=[]; soCau=10; idx=0
    for d in [x for x in ds if x[1]]:
        if r.next(3)==0: idx+=1; continue
        cd=TOPICS[idx%len(TOPICS)]
        tienBo=round(12.0*(DAYS-d[0])/DAYS)
        diem=max(10,min(100,cd[1]+tienBo+r.next(-8,9)))
        diem=diem//(100//soCau)*(100//soCau)
        ra.append((d[0],cd[0],diem,soCau,180+r.next(240))); idx+=1
    return ra

ds=build_days(); at=build_attempts(ds)
dmap={d[0]:d for d in ds}
cur=0
for i in range(DAYS):
    if dmap[i][1]: cur+=1
    else: break
dai=0;chay=0
for d in sorted(ds,key=lambda x:-x[0]):
    chay=chay+1 if d[1] else 0; dai=max(dai,chay)
# 🔧 (2026-11-04, đợt 37) In PASS/FAIL thay cho True/False để check_all.sh chạy được tệp này: trước đợt 37 nó chỉ in
# giá trị thật/giả, vòng mô phỏng (cần dòng PASS) không nhận nên tệp đứng ngoài bộ kiểm — chạy tay mới thấy.
import sys
_loi = 0
def kiem(ten, dung):
    global _loi
    print(("PASS " if dung else "FAIL ") + ten)
    if not dung: _loi += 1

kiem("mỗi ngày một offset riêng", len(ds) == len(set(d[0] for d in ds)))
kiem(f"chuỗi hiện tại = 6 (thấy {cur})", cur == 6)
kiem(f"chuỗi dài nhất >= 13 (thấy {dai})", dai >= 13)
kiem("có ngày nghỉ", any(not d[1] for d in ds))
kiem("ngày nghỉ không có hoạt động", all((d[2] > 0) == d[1] for d in ds))
kiem("lượt làm đều rơi vào ngày học", all(a[0] in {d[0] for d in ds if d[1]} for a in at))
kiem("mỗi ngày <= 1 lượt", len(set(a[0] for a in at)) == len(at))
kiem("điểm chia hết", all(a[2] * a[3] % 100 == 0 for a in at))
kiem("điểm trong 0..100", all(0 <= a[2] <= 100 for a in at))
kiem("chủ đề nào cũng có lượt", all(any(a[1] == t[0] for a in at) for t in TOPICS))
tb = {}
for a in at: tb.setdefault(a[1], []).append(a[2])
avg = {k: sum(v) / len(v) for k, v in tb.items()}
kiem("có chủ đề yếu < 70", any(v < 70 for v in avg.values()))
kiem("có chủ đề khá >= 70", any(v >= 70 for v in avg.values()))
gan = [a[2] for a in at if a[0] < DAYS // 2]; xa = [a[2] for a in at if a[0] >= DAYS // 2]
kiem(f"điểm gần đây cao hơn ({sum(gan)/len(gan):.1f} > {sum(xa)/len(xa):.1f})", sum(gan) / len(gan) > sum(xa) / len(xa))
kiem("thời gian làm bài dương", all(a[4] > 0 for a in at))
xp = sum(10 + a[2] // 10 for a in at) + sum(1 for d in ds if d[1]) * 5
xp1 = sum(10 + a[2] // 10 for a in at[:1]) + sum(1 for d in ds if d[1]) * 5
kiem(f"XP cộng dồn theo lượt ({xp} > {xp1})", xp > xp1)
print("so luot:", len(at))
sys.exit(1 if _loi else 0)
