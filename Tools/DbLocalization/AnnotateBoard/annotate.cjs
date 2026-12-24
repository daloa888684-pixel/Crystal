const fs = require('node:fs');
const path = require('node:path');

const [board, npcManifest, report] = process.argv.slice(2);
const prefix = '; 底板说明｜';
const decoder = new TextDecoder('utf-8', { fatal: true, ignoreBOM: true });
const changes = { npc: 0, mappedNpc: 0, drops: 0, configs: 0, keyAnnotations: 0, branchAnnotations: 0 };
const binding = new Map();
const normalized = value => value.replaceAll('\\', '/').toLowerCase();
for (const npc of JSON.parse(decoder.decode(fs.readFileSync(npcManifest)).replace(/^\uFEFF/u, ''))) {
  const key = normalized(npc.FileName) + '.txt';
  if (!binding.has(key)) binding.set(key, []);
  binding.get(key).push(npc);
}

const commands = new Map([
  ['MOVE', ['传送玩家', '依次填写地图资源键、目标 X、目标 Y。']],
  ['MAPMOVE', ['移动到指定地图', '核对地图资源键和目标坐标，保持原命令的参数顺序。']],
  ['GIVE', ['发放物品', '物品名用数据库可识别的内部名，数量在其后。']],
  ['TAKE', ['取走物品', '核对物品内部名及数量，通常配合 CHECKITEM 确认背包满足条件。']],
  ['CHECKITEM', ['检查背包物品', '依次填写物品内部名和需要的数量。']],
  ['CHECKGOLD', ['检查金币', '填写最低金币数量。']],
  ['TAKEGOLD', ['扣除金币', '填写要扣除的金币数量。']],
  ['GIVEGOLD', ['发放金币', '填写要发放的金币数量。']],
  ['CHECKLEVEL', ['检查角色等级', '填写等级门槛。']],
  ['MONGEN', ['生成怪物', '依次填写怪物内部名和数量，省略数量时为 1。']],
  ['GOTO', ['跳到脚本页', '填写本脚本已有的页标签，找到对应的 [@标签]。']],
  ['CALL', ['调用脚本页', '保留文件键及目标页的参数顺序。']],
  ['CALLEX', ['调用共享脚本页', '核对目标脚本路径、标签和实参。']],
  ['SET', ['设置脚本开关或标记', '核对标记编号和目标值，并搜索同一编号的读取位置。']],
  ['CHECK', ['读取脚本开关或标记', '核对标记编号和期望值，配合对应的设置命令。']],
  ['LOCALMESSAGE', ['发送当前范围的公告', '引号内填写玩家看到的文字，保留频道和参数。']],
  ['GLOBALMESSAGE', ['发送全服公告', '引号内填写玩家看到的文字，保留频道和参数。']],
  ['BREAK', ['结束当前动作执行', '无需填写参数。']],
]);
const builtinPages = new Map([
  ['@main','打开 NPC 时显示的入口'], ['@buysell','打开买入与卖出窗口'],
  ['@buy','打开买入窗口'], ['@sell','打开卖出窗口'], ['@repair','打开修理窗口'],
  ['@srepair','打开特殊修理窗口'], ['@storage','打开仓库窗口'],
  ['@getback','打开取回界面'], ['@exit','关闭当前 NPC 对话'],
  ['@quest','打开任务入口'], ['trade','声明出售的物品及每条商品数量'],
  ['types','声明窗口接受的物品类型编号'], ['usedtypes','声明二手商品的物品类型编号'],
  ['quests','声明任务绑定，正编号接取，负编号交付'],
  ['craft','声明制作条目'], ['@_initialize','脚本初始化入口'],
]);
const iniFiles = new Map(Object.entries({
  Attributes:'属性规则', AutoPlay:'自动练功', AwakeningSystem:'觉醒系统', BagSlots:'背包格数',
  BaseStats:'角色基础属性', BaseStatsArcher:'弓箭手基础属性', BaseStatsAssassin:'刺客基础属性',
  BaseStatsTaoist:'道士基础属性', BaseStatsWarrior:'战士基础属性', BaseStatsWizard:'法师基础属性',
  BeneConfig:'增益规则', BloodDice:'血骰配置', BossNotice:'首领公告', BossTimer:'首领计时',
  CombatPower:'战力计算', Command:'管理命令名称和开关', Currencies:'货币配置',
  CustomBuffs:'自定义状态', Dungeon:'副本', ExpList:'玩家等级经验', ExtraEquip:'扩展装备位',
  FishingSystem:'钓鱼功能', GameValidation:'游戏内容校验', GemSystem:'宝石系统',
  GomAdminRates:'脚本倍率参数', GomTriggers:'脚本触发', GoodsSystem:'商店交易',
  GuildSettings:'行会配置', HeroBaseStatsArcher:'英雄弓箭手基础属性',
  HeroBaseStatsAssassin:'英雄刺客基础属性', HeroBaseStatsTaoist:'英雄道士基础属性',
  HeroBaseStatsWarrior:'英雄战士基础属性', HeroBaseStatsWizard:'英雄法师基础属性',
  HeroExpList:'英雄升级经验', HeroSettings:'英雄功能', InterceptTriggers:'前置拦截触发',
  ItemBox:'物品容器', Language:'服务端语言词条', MailSystem:'邮件系统',
  MainButtons:'客户端常驻按钮', MarriageSystem:'结婚系统', MentorSystem:'师徒系统',
  Mines:'挖矿', MonsterRarity:'怪物稀有度', NewStats:'扩展属性',
  OrbsExpList:'经验珠经验', PickupSystem:'拾取规则', PKRules:'PK 相关规则',
  RandomItemStats:'装备随机属性', RebirthTitle:'转生与称号', Recharge:'充值服务',
  RecycleSystem:'回收功能', RefineSystem:'武器升级', ScriptLang:'脚本语法配置',
  ScriptVars:'脚本变量', Setup:'服务端基本设置及游戏功能开关', StatueBuffConfig:'雕像增益',
  Strengthen:'装备强化', SWBuffConfig:'沙巴克增益', WorldMap:'世界地图界面',
}));
const iniKeys = new Map(Object.entries({
  Language:'服务端语言。Chinese 为中文，English 为英文。',
  IPAddress:'服务端游戏监听地址。隔离服应绑定测试回环地址。',
  Port:'游戏监听端口。客户端必须填同一端口。',
  HTTPIPAddress:'HTTP 服务监听地址，可含端口和结尾斜杠。',
  HTTPTrustedIPAddress:'允许访问 HTTP 服务的受信地址。',
  StartHTTPService:'启用服务端 HTTP 功能。True 为开，False 为关。',
  AllowLogin:'允许账号登录。', AllowNewAccount:'允许新建账号。', AllowNewCharacter:'允许新建角色。',
  AllowDeleteCharacter:'允许删除角色。', AllowChangePassword:'允许修改密码。',
  AllowStartGame:'允许已登录账号进入游戏。', AllowCreateAssassin:'允许创建刺客。',
  AllowCreateArcher:'允许创建弓箭手。', MaxResolution:'允许的客户端最大分辨率宽度。',
  RequireStoragePassword:'仓库操作是否需要密码。', GMPassword:'游戏管理入口使用的密码。',
  TestServer:'测试模式。允许部分命令在测试服运行，只用于隔离服。',
  VersionPath:'客户端版本校验使用的文件路径。', CheckVersion:'启用客户端文件版本校验。',
  TimeOut:'连接超时，单位毫秒。', RelogDelay:'重新登录等待的设置值。',
  MaxUser:'同时在线用户数上限。', MaxIP:'单 IP 可建立的连接上限。',
  Multithreaded:'开启服务端多线程处理。', ThreadLimit:'多线程的线程数设置。',
  MonsterProcessWhenAlone:'无人地图是否继续处理怪物。',
  SafeZoneBorder:'绘制安全区边界。', SafeZoneHealing:'启用安全区治疗。',
  EnforceDBChecks:'启用数据库校验。', Enabled:'本段功能开关。True 为开，False 为关。',
  AllowStrengthened:'允许一键回收符合条件的强化装备。',
  AllowEquipped:'允许手动一键回收符合条件的已装备物品。',
  AllowBagSlots:'允许检查角色专属格中符合条件的物品。',
}));

function fileList(directory, extension) {
  return fs.readdirSync(directory, { withFileTypes: true })
    .sort((left, right) => left.name.localeCompare(right.name, 'en'))
    .flatMap(entry => {
      const file = path.join(directory, entry.name);
      if (entry.isDirectory()) return fileList(file, extension);
      return entry.isFile() && file.toLowerCase().endsWith(extension) ? [file] : [];
    });
}

function annotate(file, readLines) {
  const text = decoder.decode(fs.readFileSync(file));
  const bom = text.startsWith('\uFEFF') ? '\uFEFF' : '';
  const parts = text.slice(bom.length).split(/(\r\n|\n|\r)/u);
  const newline = parts[1] || '\r\n';
  const original = [];
  for (let i = 0; i < parts.length; i += 2) {
    if (!parts[i].startsWith(prefix)) original.push({ text: parts[i], ending: parts[i + 1] || '' });
  }
  const render = messages => messages.map(text => prefix + text + newline).join('');
  const proposed = readLines(original.map(line => line.text));
  const result = render(proposed.header) + original.map((line, i) =>
    render(proposed.inline?.get(i) || []) + line.text + line.ending).join('');
  const recovered = result.replace(/^; 底板说明｜[^\r\n]*(?:\r\n|\n|\r)/gmu, '');
  if (recovered !== original.map(line => line.text + line.ending).join(''))
    throw new Error('原文件内容未完整保留 ' + file);
  if (bom + result !== text) fs.writeFileSync(file, bom + result, 'utf8');
}

function npcNotes(file, metadata) {
  annotate(file, lines => {
    const pages = [];
    const inline = new Map();
    let page;
    let area = '';
    lines.forEach((line, index) => {
      const section = /^\s*\[([^\]]+)\]\s*$/u.exec(line);
      if (section) {
        page = { name: section[1], kinds: new Set(), links: new Set(), showsText: false, hasCondition: false };
        pages.push(page);
        area = '';
        return;
      }
      if (!page || /^\s*(?:;|\/\/|$)/u.test(line)) return;
      const stage = /^\s*#(\w+)\b/u.exec(line);
      if (stage) {
        area = stage[1].toUpperCase();
        if (/^(?:IF|OR)$/.test(area)) page.hasCondition = true;
      }
      if (/^(?:SAY|ELSESAY)$/.test(area) && !stage) {
        page.showsText = true;
        for (const link of line.matchAll(/\/(@[^<>|\s]+)/gu)) page.links.add(link[1]);
      }
      if (!/^(?:ACT|ELSEACT|IF|OR)$/.test(area) || stage) return;
      const token = /^\s*(\w+)\b/u.exec(line)?.[1].toUpperCase();
      const command = commands.get(token);
      if (!command) return;
      page.kinds.add(command[0]);
      inline.set(index, [command.join('。')]);
      changes.keyAnnotations += 1;
    });
    const header = metadata.length
      ? metadata.map(npc => npc.Name + '（数据库 ' + npc.Index + '）在 ' +
        (npc.MapName || '数据库地图标题待核对') + '，地图资源 ' + (npc.MapFile || '待核对') +
        '，坐标 (' + npc.X + ',' + npc.Y + ')。')
      : ['数据库的 NPC 表没有直接挂载本文件。可从共享包含、触发入口和事件脚本中查找调用位置。'];
    const functions = new Set(pages.flatMap(section => {
      const purpose = builtinPages.get(section.name.toLowerCase());
      return [purpose, ...section.kinds].filter(Boolean);
    }));
    header.push('用途：' + (functions.size ? Array.from(functions).slice(0, 8).join('、') :
      pages.some(section => section.showsText) ? '提供对话和以下脚本页面' : '提供脚本段或共享配置') + '。');
    for (const section of pages) {
      const details = [];
      const builtin = builtinPages.get(section.name.toLowerCase());
      if (builtin) details.push(builtin);
      if (section.hasCondition) details.push('检查条件');
      if (section.showsText) details.push('显示对话');
      details.push(...section.kinds);
      if (section.links.size) details.push('链接到 ' + Array.from(section.links).join('、'));
      header.push('[' + section.name + '] ' + (details.length ? details.join('，') : '执行该页已有脚本或提供配置数据') + '。');
      changes.branchAnnotations += 1;
    }
    return { header, inline };
  });
}

const npcRoot = path.join(board, 'Envir', 'NPCs');
for (const file of fileList(npcRoot, '.txt')) {
  const metadata = binding.get(normalized(path.relative(npcRoot, file))) || [];
  npcNotes(file, metadata);
  changes.npc += 1;
  if (metadata.length) changes.mappedNpc += 1;
}
for (const file of fileList(path.join(board, 'Envir', 'Drops'), '.txt')) {
  annotate(file, () => ({ header: [
    '爆率表。格式为 1/N 物品内部名，可选 Q 表示任务物品。普通物品行每次生成一件，数量由物品配置决定的特殊行为除外。',
    '金币行写 1/N Gold 基准数量，实际金币在基准值附近随机。最终概率还受倍率、怪物和角色规则影响。',
    '例：1/100 WoodenSword。改成 1/50 WoodenSword 后，基础判定从百分之一改为五十分之一。',
    '例：1/20 Gold 250。金币的第三列是基准数量，普通物品不要加这一列。',
    'GROUP* 从命中的物品中随机选一件，GROUP^ 命中第一条就停。保留成组的大括号和 #INSERT 引用路径。',
  ] }));
  changes.drops += 1;
}
for (const file of fileList(path.join(board, 'Configs'), '.ini')) {
  annotate(file, lines => {
    const inline = new Map();
    const name = path.basename(file, '.ini');
    lines.forEach((line, i) => {
      const term = /^\s*([A-Za-z][A-Za-z0-9_]*)=/u.exec(line)?.[1];
      const label = iniKeys.get(term);
      if (label && (name === 'Setup' || name === 'RecycleSystem' || term === 'Enabled'))
        inline.set(i, [label]);
    });
    return { header: [(iniFiles.get(name) || '服务端功能') + '配置。保留段名与等号左侧的键。布尔值填 True 或 False。'], inline };
  });
  changes.configs += 1;
}
fs.writeFileSync(report, JSON.stringify(changes, null, 2) + '\n', 'utf8');
console.log(JSON.stringify(changes));
