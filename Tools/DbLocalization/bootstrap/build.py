import csv,re,collections,json,sys
D='/home/claude/dump'
def load(p): return list(csv.DictReader(open(p,encoding='utf-8')))
CJK=re.compile(r'[一-鿿]')
def ibase(n):  # ItemInfo.FriendlyName
    n=re.sub(r'\d+$','',n); n=re.sub(r'\[[^\]]*\]','',n); return n
def mbase(n): return re.sub(r'[\d-]','',n)  # MonsterInfo.GameName
out={}
# items
J=load(f'{D}/Jev/items.csv'); C=load(f'{D}/cjlaaa/items.csv'); cbi={r['Index']:r for r in C}
votes=collections.defaultdict(collections.Counter)
for r in J:
    c=cbi.get(r['Index'])
    if c and CJK.search(c['Name']) and (c['Image'],c['Type'],c['Shape'])==(r['Image'],r['Type'],r['Shape']):
        votes[ibase(r['Name'])][ibase(c['Name'])]+=1
key=lambda r:(r['Type'],r['Shape'],r['Image'],r['RequiredClass'])
ck=collections.defaultdict(set)
for r in C:
    if CJK.search(r['Name']): ck[key(r)].add(ibase(r['Name']))
items={}
for r in J:
    b=ibase(r['Name'])
    if b in items: continue
    if CJK.search(b): items[b]=('',b,'already-cn'); continue
    if votes[b]:
        best,cnt=votes[b].most_common(1)[0]; items[b]=(best,'cjlaaa-index',dict(votes[b]))
    else:
        s=ck.get(key(r))
        items[b]=(next(iter(s)),'cjlaaa-key',None) if s and len(s)==1 else ('','missing',sorted(s) if s else None)
c=collections.Counter(v[1] for v in items.values()); print('items',len(items),c)
json.dump(items,open('/home/claude/dump/items_auto.json','w'),ensure_ascii=False,indent=0)
# monsters
J=load(f'{D}/Jev/monsters.csv'); C=load(f'{D}/cjlaaa/monsters.csv'); cbi={r['Index']:r for r in C}
votes=collections.defaultdict(collections.Counter)
for r in J:
    c=cbi.get(r['Index'])
    if c and CJK.search(c['Name']) and c['Image']==r['Image']:
        votes[mbase(r['Name'])][mbase(c['Name'])]+=1
byimg=collections.defaultdict(collections.Counter)
for r in C:
    if CJK.search(r['Name']): byimg[r['Image']][mbase(r['Name'])]+=1
mons={}
for r in J:
    b=mbase(r['Name'])
    if b in mons: continue
    if votes[b]:
        best,_=votes[b].most_common(1)[0]; mons[b]=(best,'cjlaaa-index',dict(votes[b]))
    else:
        s=byimg.get(r['Image'])
        mons[b]=(s.most_common(1)[0][0],'cjlaaa-image',dict(s)) if s and len(s)==1 else ('','missing',dict(s) if s else None)
print('monsters',len(mons),collections.Counter(v[1] for v in mons.values()))
json.dump(mons,open('/home/claude/dump/mons_auto.json','w'),ensure_ascii=False,indent=0)
# maps by FileName
J=load(f'{D}/Jev/maps.csv'); C=load(f'{D}/cjlaaa/maps.csv')
cf=collections.defaultdict(collections.Counter)
for r in C:
    if CJK.search(r['Title']): cf[r['FileName'].lower()][r['Title']]+=1
maps={}
for r in J:
    k=r['Title']
    s=cf.get(r['FileName'].lower())
    maps.setdefault(k,[]).append((r['FileName'], s.most_common(1)[0][0] if s else ''))
print('map titles',len(maps), sum(1 for v in maps.values() if any(x[1] for x in v)))
json.dump(maps,open('/home/claude/dump/maps_auto.json','w'),ensure_ascii=False,indent=0)
