const fs = require('node:fs');
const path = require('node:path');
const board = fs.realpathSync(process.argv[2]);
const plan = JSON.parse(fs.readFileSync(process.argv[3], 'utf8').replace(/^\uFEFF/, ''));
const knownNames = JSON.parse(fs.readFileSync(process.argv[4], 'utf8').replace(/^\uFEFF/, ''));
const reportPath = process.argv[5];
const key = name => name.replaceAll(' ', '').toLowerCase();
const names = new Set(knownNames.map(key));
const rename = new Map();
for (const item of plan) {
  const original = key(item.OriginalName);
  if (!rename.has(original)) rename.set(original, item.CurrentName);
}
const after = new Set(plan.map(item => key(item.CurrentName)));
for (const name of names) if (!rename.has(name)) after.add(name);

const questSections = new Set(['@itemtasks', '@carryitems', '@fixedrewards', '@selectrewards']);
const sellSections = new Set(['trade', 'recipe']);
const recipeSections = new Set(['tools', 'ingredients']);
const itemSlots = new Map(Object.entries({
  give: [1], giveitem: [1], givehumitem: [2], take: [1], takeitem: [1], takeex: [1],
  checkitem: [1], checkitemw: [1], checkbagitem: [1], checkuseitem: [1], checktakeonitem: [1],
  checkgroupitem: [1], startkillmonitem: [], checkitemname: [1], checkitemcount: [1],
  changemakeiteminfo: [1], throwitem: [1], scatterbagitems: [], equipitem: [1], takeonitem: [1],
  checknpcitem: [1], setstorageitem: [1], finditem: [1], getcharitemcount: [1], uiitem: [7],
  getstorageitemcount: [1], takeitemex: [1], checkweapon: [], repair: [],
}));
const typedSections = new Set([...questSections, ...sellSections, ...recipeSections]);

const changed = [];
const unresolved = [];
const indirect = [];
let typedReferences = 0;

function allFiles(directory) {
  return fs.readdirSync(directory, { withFileTypes: true }).flatMap(entry => {
    if (entry.isSymbolicLink()) return [];
    const name = path.join(directory, entry.name);
    return entry.isDirectory() ? allFiles(name) : entry.isFile() ? [name] : [];
  });
}
function replaceReference(token, file, line, location) {
  let raw = token;
  let close = '';
  if (token.startsWith('"') && token.endsWith('"')) {
    raw = token.slice(1, -1);
    close = '"';
  }
  if (!raw || /^[0-9]+$/u.test(raw) || /[<$*@]/u.test(raw)) return token;
  const lookup = key(raw);
  if (rename.has(lookup)) {
    const newName = rename.get(lookup);
    if (!after.has(key(newName))) throw Error('改名目标不在新字典 ' + newName);
    typedReferences++;
    return close + newName + close;
  }
  if (names.has(lookup) || after.has(lookup)) {
    typedReferences++;
    return token;
  }
  if (location === 'quest' && (names.has(lookup + '(m)') || names.has(lookup + '(f)'))) {
    indirect.push({ file, line, kind: '性别奖励经原名索引解析', name: raw });
    return token;
  }
  unresolved.push({ file, line, kind: location, name: raw });
  return token;
}
function patchTokens(line, indices, relative, number, kind) {
  const parts = [...line.matchAll(/"[^"]*"|[^\s]+/gu)];
  for (const index of indices.slice().sort((a,b) => b-a)) {
    const part = parts[index];
    if (!part) continue;
    const replaced = replaceReference(part[0], relative, number, kind);
    if (replaced !== part[0]) line = line.slice(0, part.index) + replaced + line.slice(part.index + part[0].length);
  }
  return line;
}
const all = allFiles(path.join(board, 'Envir')).filter(file => /\.txt$/iu.test(file));
for (const file of all) {
  const relative = path.relative(board, file).replaceAll('\\', '/');
  const family = relative.split('/')[1]?.toLowerCase();
  if (!['drops','npcs','quests','recipe'].includes(family)) continue;

  const original = fs.readFileSync(file, 'utf8');
  const bom = original.startsWith('\uFEFF') ? '\uFEFF' : '';
  const input = original.slice(bom.length);
  let section = '', code = false, lineNumber = 0;
  const output = input.split(/(\r\n|\r|\n)/u).map((line, index) => {
    if (index % 2) return line;
    lineNumber++;
    if (/^\s*(?:;|\/\/|$)/u.test(line)) return line;
    const heading = /^\s*\[([^\]]+)\]/u.exec(line);
    if (heading) {
      section = heading[1].toLowerCase();
      code = false;
      return line;
    }
    if (family === 'drops') {
      const drop = /^\s*\d+\/\d+ +(\S+)/u.exec(line);
      if (!drop || /^(?:gold$|group)/iu.test(drop[1])) return line;
      return patchTokens(line, [1], relative, lineNumber, 'drop');
    }
    if (family === 'quests' && questSections.has(section))
      return patchTokens(line, [0], relative, lineNumber, 'quest');
    if (family === 'recipe' && recipeSections.has(section))
      return patchTokens(line, [0], relative, lineNumber, 'recipe');
    if (family === 'npcs' && sellSections.has(section))
      return patchTokens(line, [0], relative, lineNumber, 'NPC trade/recipe');
    if (family !== 'npcs' || typedSections.has(section)) return line;
    if (/^\s*#/u.test(line)) {
      code = /^\s*#(?:ELSE)?(?:IF|ACT)\b/iu.test(line);
      return line;
    }
    if (!code || /^\s*<[^$]/u.test(line)) return line;
    const command = /^\s*(\S+)/u.exec(line)?.[1]?.toLowerCase();
    if (!itemSlots.has(command)) return line;
    return patchTokens(line, itemSlots.get(command), relative, lineNumber, command);
  }).join('');
  let target = file;
  if (family === 'recipe' && rename.has(key(path.basename(file, '.txt')))) {
    target = path.join(path.dirname(file), rename.get(key(path.basename(file, '.txt'))) + '.txt');
    if (target !== file && fs.existsSync(target)) throw Error('合成文件名冲突 ' + target);
  }
  if (target !== file) fs.renameSync(file, target);
  if (output !== input) fs.writeFileSync(target, bom + output, 'utf8');
  if (output !== input || target !== file)
    changed.push({ from: relative, to: path.relative(board, target).replaceAll('\\', '/') });
}

fs.writeFileSync(reportPath, JSON.stringify({ typedReferences, changed, unresolved, indirect, binaryShopFiles: 'MSD entries use database indices' }, null, 2) + '\n');
console.log(JSON.stringify({ typedReferences, changedFiles: changed.length, unresolved: unresolved.length, indirect: indirect.length }));
