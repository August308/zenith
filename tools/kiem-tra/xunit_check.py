import os,re
bad=[]
for f in sorted(os.listdir('Zenith.Application.Tests')):
    if not f.endswith('.cs'): continue
    s=open('Zenith.Application.Tests/'+f,encoding='utf-8').read()
    dungXunit = re.search(r'\[(Fact|Theory|InlineData|MemberData)', s)
    coUsing = re.search(r'^using Xunit;', s, re.M)
    if dungXunit and not coUsing: bad.append(f)
print("THIEU using Xunit:", bad or "khong co")
