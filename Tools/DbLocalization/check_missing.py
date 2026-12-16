# -*- coding: utf-8 -*-
"""找出底板里还没有中文的名字和对话，写成待翻译清单。

用法（Windows 装了 Python 3 即可）：
  1. dotnet run --project DbDump -- <Server.MirDB 路径> dump
  2. python check_missing.py dump <Envir 目录> <Localization\\Chinese 目录>

会在当前目录生成 待翻译.txt：每段对应一个对照表文件，每行 “英文<Tab>”，
把中文填在 Tab 后面，再整段复制进对应的 .txt 对照表即可。新版底板也照这个流程跑。
"""
import csv, os, re, sys

def load_csv(p):
    return list(csv.DictReader(open(p, encoding='utf-8')))

def load_table(folder, name):
    d = {}
    p = os.path.join(folder, name)
    if os.path.exists(p):
        for line in open(p, encoding='utf-8-sig'):
            line = line.rstrip('\r\n')
            if not line or line.startswith('#') or '\t' not in line:
                continue
            k, v = line.split('\t', 1)
            if v:
                d[k.replace('\\t', '\t')] = v
    return d

def item_base(n):
    return re.sub(r'\[[^\]]*\]', '', re.sub(r'\d+$', '', n))

def monster_base(n):
    return re.sub(r'[\d-]', '', n)

def say_lines(envir):
    """NPC 脚本里 #SAY / #ELSESAY 下面的文字行。"""
    out = []
    for dp, _, files in os.walk(os.path.join(envir, 'NPCs')):
        for f in files:
            if f.lower().endswith('.txt'):
                out += _say(os.path.join(dp, f))
    for dp, _, files in os.walk(os.path.join(envir, 'SystemScripts')):
        for f in files:
            if f.lower().endswith('.txt'):
                out += _say(os.path.join(dp, f))
    return out

def _say(path):
    out, mode = [], None
    for line in open(path, encoding='utf-8', errors='replace'):
        s = line.strip()
        if s.startswith('['):
            mode = None
            continue
        if s.startswith('#'):
            mode = 'say' if s[1:].strip().upper() in ('SAY', 'ELSESAY') else None
            continue
        if mode and s and not s.startswith(';') and re.search('[A-Za-z]', s):
            out.append(s)
    return out

def quest_lines(envir):
    keep = {'[@DESCRIPTION]', '[@TASKDESCRIPTION]', '[@RETURNDESCRIPTION]', '[@COMPLETION]'}
    out = []
    for dp, _, files in os.walk(os.path.join(envir, 'Quests')):
        for f in files:
            sec = None
            for line in open(os.path.join(dp, f), encoding='utf-8', errors='replace'):
                s = line.strip()
                if s.startswith('['):
                    sec = s.upper()
                    continue
                if s.startswith('//'):
                    sec = None
                    continue
                if sec in keep and s and re.search('[A-Za-z]', s):
                    out.append(s)
    return out

def act_messages(envir):
    """脚本里 LOCALMESSAGE / GLOBALMESSAGE 的引号文字，同样查 NPCDialog.txt"""
    out = []
    pat = re.compile(r'^\s*(LOCALMESSAGE|GLOBALMESSAGE)\s+"([^"]*)"', re.I)
    for sub in ('NPCs', 'SystemScripts', 'Quests'):
        for dp, _, files in os.walk(os.path.join(envir, sub)):
            for f in files:
                if not f.lower().endswith('.txt'):
                    continue
                for line in open(os.path.join(dp, f), encoding='utf-8', errors='replace'):
                    m = pat.match(line)
                    if m and re.search('[A-Za-z]', m.group(2)):
                        out.append(m.group(2).strip())
    return out

def main():
    dump, envir, tables = sys.argv[1], sys.argv[2], sys.argv[3]
    todo = {}

    def need(table, keys):
        t = load_table(tables, table)
        seen = []
        for k in keys:
            if k and k not in t and k not in seen and re.search('[A-Za-z]', k):
                seen.append(k)
        todo[table] = seen

    items = load_table(tables, 'Items.txt')
    need('Items.txt', [item_base(r['Name']) for r in load_csv(os.path.join(dump, 'items.csv'))
                       if r['Name'] not in items])
    mons = load_table(tables, 'Monsters.txt')
    need('Monsters.txt', [monster_base(r['Name']) for r in load_csv(os.path.join(dump, 'monsters.csv'))
                          if r['Name'] not in mons])
    maps = load_table(tables, 'Maps.txt')
    need('Maps.txt', [r['FileName'] for r in load_csv(os.path.join(dump, 'maps.csv')) if r['Title'] not in maps])
    need('Magics.txt', [r['Name'] for r in load_csv(os.path.join(dump, 'magics.csv'))])
    need('NPCs.txt', [r['Name'] for r in load_csv(os.path.join(dump, 'npcs.csv'))])
    need('Quests.txt', [r['Name'] for r in load_csv(os.path.join(dump, 'quests.csv'))])
    # 提示文字里的换行在对照表里写成 \n
    tips = [r['ToolTip'].replace('\r', '').replace('\n', '\\n') for r in load_csv(os.path.join(dump, 'items.csv')) if r['ToolTip']]
    need('ToolTips.txt', tips)
    if os.path.isdir(envir):
        need('NPCDialog.txt', say_lines(envir) + act_messages(envir))
        need('QuestText.txt', quest_lines(envir))

    with open('待翻译.txt', 'w', encoding='utf-8', newline='\n') as f:
        for table, keys in todo.items():
            f.write(f'# ===== {table}：{len(keys)} 条 =====\n')
            for k in keys:
                f.write(f'{k}\t\n')
    for table, keys in todo.items():
        print(f'{table}: 还差 {len(keys)} 条')
    print('已写入 待翻译.txt')

if __name__ == '__main__':
    main()
