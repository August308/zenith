import os,re
# Bay ve do uu tien: "<bieu thuc> <toan tu> <toan hang> switch {" -> switch bam vao TOAN HANG
pat=re.compile(r'[^\s(][ ]*[%*/+\-][ ]*[A-Za-z0-9_\.]+[ ]+switch\b')
hits=[]
for r,d,fs in os.walk('.'):
    if any(x in r for x in ('/bin','/obj','/.git')): continue
    for f in fs:
        if not f.endswith(('.cs','.cshtml')): continue
        p=os.path.join(r,f)
        for i,line in enumerate(open(p,encoding='utf-8',errors='replace'),1):
            # 🔧 (2026-11-01, đợt 35) Bỏ phần chú thích "//" và "///" trước khi dò: chú thích GIẢI THÍCH cái bẫy này
            # (DemoSeeder.cs dòng 50) chứa đúng mẫu "chiSo % 3 switch" và bị báo nhầm ở mọi lần chạy.
            # Cắt từ "//" đầu tiên ngoài chuỗi — đủ cho mã của dự án (không có "//" bên trong chuỗi C# đứng trước switch).
            line = re.sub(r'"(?:\\.|[^"\\])*"', '""', line)
            line = line.split('//', 1)[0]
            if pat.search(line) and 'switch' in line:
                hits.append(f"{p}:{i}: {line.strip()[:110]}")
print("BAY DO UU TIEN switch:", *hits, sep="\n  ") if hits else print("BAY DO UU TIEN switch: khong co")
