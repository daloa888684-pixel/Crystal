import csv,re,json,collections,sys
sys.path.insert(0,'/home/claude/tools/py')
from manual import *
D='/home/claude/dump'
def load(p): return list(csv.DictReader(open(p,encoding='utf-8')))
LAT=re.compile('[A-Za-z]'); CJK=re.compile('[一-鿿]')
def ibase(n): n=re.sub(r'\d+$','',n); return re.sub(r'\[[^\]]*\]','',n)
def mbase(n): return re.sub(r'[\d-]','',n)
ok=lambda s: s and not LAT.search(re.sub(r'\((H|PK|HP|MP)\)|PK|HP|MP|EXP','',s))
# ---- magic
mag={}
cm={r['Spell']:r['Name'] for r in load(f'{D}/cjlaaa/magics.csv')}
for r in load(f'{D}/Jev/magics.csv'):
    v=MAGIC.get(r['Spell']) or MAGIC.get(r['Name']) or (cm.get(r['Spell']) if CJK.search(cm.get(r['Spell'],'')) else '')
    mag[r['Name']]=v
magByName=dict(mag)
# ---- items
auto=json.load(open(f'{D}/items_auto.json'))
core={}
for k,v in auto.items():
    if v[1]=='cjlaaa-index' and ok(v[0]): core[k]=v[0]
core.update(ITEM_FIX)
GENDER={'(M)':'(男)','(F)':'(女)'}
def tr_item(b,typ):
    if b in ITEM_FIX: return ITEM_FIX[b]
    if b in core: return core[b]
    if b in magByName and magByName[b]: return magByName[b]
    pre=''; m=re.match(r'^(\([^)]*\))(.*)$',b)
    if m and m.group(1) in PREFIX: pre=PREFIX[m.group(1)]; b2=m.group(2)
    elif m and m.group(1) in SUFFIX: pre=SUFFIX[m.group(1)]; b2=m.group(2)
    else: b2=b
    sufs=[]
    while True:
        m=re.match(r'^(.*?)(\([^)]*\)|\+\d+)$',b2)
        if not m or not m.group(1): break
        sufs.insert(0,m.group(2)); b2=m.group(1)
    if b2==b and not pre: return ''
    c=tr_item(b2,typ) if b2!=b else ''
    if not c: return ''
    out=[]
    for s in sufs:
        if s=='(M)': out.append('(男)' if typ=='Armour' else '(中)')
        elif s in SUFFIX: out.append(SUFFIX[s])
        elif s in GENDER: out.append(GENDER[s])
        elif s.startswith('+') or re.match(r'\(\+?\d+\)',s): out.append(s)
        else: return ''
    return pre+c+''.join(out)
items={}; miss=[]
for r in load(f'{D}/Jev/items.csv'):
    b=ibase(r['Name'])
    if b in items: continue
    if CJK.search(b) and not LAT.search(b): items[b]=b; continue
    v=tr_item(b,r['Type'])
    if v and ok(v): items[b]=v
    else: miss.append((b,r['Type']))
# ---- monsters
ma=json.load(open(f'{D}/mons_auto.json'))
mons={}; mmiss=[]
for r in load(f'{D}/Jev/monsters.csv'):
    b=mbase(r['Name'])
    if not b or b in mons: continue
    v=MONSTER.get(b) or (ma.get(b,['','x'])[0] if ma.get(b,['','x'])[1]=='cjlaaa-index' else '')
    if v and ok(v): mons[b]=v
    else: mmiss.append(b)
# ---- maps (FileName -> title)
mpa=json.load(open(f'{D}/maps_auto.json'))
maps={}; mpmiss=[]
for r in load(f'{D}/Jev/maps.csv'):
    t=r['Title']; fn=r['FileName']
    sug=dict((f,s) for f,s in mpa.get(t,[]))
    v=MAP_TITLE.get(t) or sug.get(fn,'')
    if not v:
        m=re.match(r'^RedCavern_(\d+)F$',t)
        if m: v='赤月峡谷%s层'%CN_NUM[int(m.group(1))] if int(m.group(1))<len(CN_NUM) else ''
        m=re.match(r'^DogYoMineLobby(\d)$',t)
        if m: v='道窑矿区大厅%s'%CN_NUM[int(m.group(1))]
        m=re.match(r'^DYMine(\d)(\d)$',t)
        if m: v='道窑矿区%s-%s'%(m.group(1),m.group(2))
    if not v:
        # same title elsewhere has a suggestion
        vs=[s for f,s in mpa.get(t,[]) if s]
        if vs: v=collections.Counter(vs).most_common(1)[0][0]
    if v: maps[fn]=v
    else: mpmiss.append((fn,t))
json.dump(dict(items=items,mons=mons,maps=maps,mag=mag),open(f'{D}/gen.json','w'),ensure_ascii=False)
print('items',len(items),'miss',len(miss)); print(miss)
print('mons',len(mons),'miss',len(mmiss)); print(mmiss)
print('maps',len(maps),'miss',len(mpmiss)); print(mpmiss)
print('magic miss',[k for k,v in mag.items() if not v])
# ---- npcs (key = Name; value = display)
npcs={}; nmiss=[]
for r in load(f'{D}/Jev/npcs.csv'):
    n=r['Name']; fn=r['FileName'].split('/')[-1].lower()
    if n in npcs: continue
    v=NPC_WHOLE.get(n)
    if not v:
        role=n.split('_')[0]
        if role in ('Merchant',):
            v=next((c for k,c in MERCHANT_BY_FILE if k in fn),'')
        else: v=NPC_ROLE.get(role,'')
    if v: npcs[n]=v
    else: nmiss.append((n,r['FileName']))
print('npcs',len(npcs),'miss',len(nmiss)); print(nmiss)
g=json.load(open(f'{D}/gen.json')); g['npcs']=npcs; json.dump(g,open(f'{D}/gen.json','w'),ensure_ascii=False)
# ---- quests
qs={}; qmiss=[]
C=load(f'{D}/cjlaaa/quests.csv'); ci={r['Index']:r['Name'] for r in C}; cf={r['FileName'].lower():r['Name'] for r in C}
for r in load(f'{D}/Jev/quests.csv'):
    n=r['Name']
    if n in qs: continue
    v=QUEST_FIX.get(n) or cf.get(r['FileName'].lower()) or ci.get(r['Index'],'')
    if v and ok(v) and CJK.search(v): qs[n]=v
    else: qmiss.append(n)
print('quests',len(qs),'miss',qmiss)
# ---- write
import os
OUT=sys.argv[1] if len(sys.argv)>1 else '/home/claude/crystal/Server.MirForms/Localization/Chinese'
os.makedirs(OUT,exist_ok=True)
HDR={'Items':'物品','Monsters':'怪物','Maps':'地图（左边是地图文件名，也可以写英文标题）','Magics':'技能','NPCs':'NPC（左边是 NPC 内部名）','Quests':'任务名'}
def wr(name,d):
    with open(f'{OUT}/{name}.txt','w',encoding='utf-8',newline='\n') as f:
        f.write(f'# 底板汉化对照表：{HDR[name]}\n# 每行：英文内部名<Tab>中文显示名。只影响玩家看到的名字，脚本和爆率仍用英文名。\n# 左边找不到的会显示原英文；改完重启服务端生效。\n')
        for k in sorted(d, key=str.lower):
            if d[k] and d[k]!=k: f.write(f'{k}\t{d[k]}\n')
wr('Items',items); wr('Monsters',mons); wr('Maps',maps); wr('Magics',g['mag'] if False else mag); wr('NPCs',npcs); wr('Quests',qs)
print('written',OUT)
