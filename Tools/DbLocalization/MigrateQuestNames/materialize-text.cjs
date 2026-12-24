const fs = require('node:fs');
const path = require('node:path');

const [board, source, report] = process.argv.slice(2);
const headings = new Set(['@description', '@taskdescription', '@completion', '@returndescription']);
const translations = new Map();
for (const line of fs.readFileSync(source, 'utf8').replace(/^\uFEFF/, '').split(/\r?\n/)) {
  if (line.startsWith('#')) continue;
  const tab = line.indexOf('\t');
  if (tab > 0 && line.slice(tab + 1)) translations.set(line.slice(0, tab).trim(), line.slice(tab + 1));
}

function questFiles(directory) {
  return fs.readdirSync(directory, { withFileTypes: true }).flatMap(entry => {
    const file = path.join(directory, entry.name);
    if (entry.isDirectory()) return questFiles(file);
    return entry.isFile() && /\.txt$/i.test(file) ? [file] : [];
  });
}

function tokens(text, includeColors) {
  const protectedText = text.match(/<\$[^>]+>|\/@[^<>|\s]+|\{(?:item|monster|npc|map|quest):[^}]+\}/giu) ?? [];
  if (includeColors) protectedText.push(...(text.match(/\/[a-z][a-z0-9]*\}/giu) ?? []));
  return protectedText.sort().join('\n');
}

const changed = [];
const held = [];
let replacements = 0;
for (const file of questFiles(path.join(board, 'Envir', 'Quests'))) {
  const relative = path.relative(board, file).replaceAll('\\', '/');
  const parts = fs.readFileSync(file, 'utf8').split(/(\r\n|\r|\n)/u);
  let count = 0;
  let description = false;
  let block = [];
  function translateBlock() {
    const candidates = block.map(index => {
      const original = parts[index];
      const target = translations.get(original.trim());
      return target && !/[\r\n]/.test(target) && tokens(original, false) === tokens(target, false) ? target : original.trim();
    });
    const originalTokens = tokens(block.map(index => parts[index]).join('\n'), true);
    const translatedTokens = tokens(candidates.join('\n'), true);
    block.forEach((index, position) => {
      const original = parts[index];
      const translation = candidates[position];
      if (translation !== original.trim() &&
          (originalTokens === translatedTokens || tokens(original, true) === tokens(translation, true))) {
        parts[index] = original.replace(/^(\s*)[\s\S]*?(\s*)$/u, (_match, left, right) => left + translation + right);
        count += 1;
      } else if (/[A-Za-z]{2,}/u.test(original) && !/\p{Script=Han}/u.test(original)) {
        held.push({ file: relative, line: index / 2 + 1, text: original,
          reason: translations.has(original.trim()) ? '色标或脚本占位符不一致' : '现有词库未命中' });
      }
    });
    block = [];
  }
  for (let index = 0; index < parts.length; index += 2) {
    const page = /^\s*\[([^\]]+)\]/u.exec(parts[index]);
    if (page || /^\s*(?:\/\/|$)/u.test(parts[index])) translateBlock();
    if (page) description = headings.has(page[1].toLowerCase());
    else if (/^\s*\/\//u.test(parts[index])) description = false;
    else if (description && parts[index].trim()) block.push(index);
  }
  translateBlock();
  if (!count) continue;
  fs.writeFileSync(file, parts.join(''), 'utf8');
  replacements += count;
  changed.push({ file: relative, lines: count });
}
fs.writeFileSync(report, JSON.stringify({ replacements, changed, held }, null, 2) + '\n');
console.log(JSON.stringify({ replacements, changed: changed.length, held: held.length }));
