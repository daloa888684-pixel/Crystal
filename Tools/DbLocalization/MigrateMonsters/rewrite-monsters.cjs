const fs = require('node:fs');
const path = require('node:path');

const [board, planFile, originalFile, reportFile] = process.argv.slice(2);
const readJson = file => JSON.parse(fs.readFileSync(file, 'utf8').replace(/^\uFEFF/, ''));
const key = value => value.replaceAll(' ', '').toLowerCase();
const changes = new Map(readJson(planFile).map(row => [key(row.OriginalName), row.CurrentName]));
const original = new Set(readJson(originalFile).map(key));
const unresolved = [];
const changed = [];

function files(folder) {
  return fs.readdirSync(folder, { withFileTypes: true }).flatMap(entry => {
    if (entry.isSymbolicLink()) return [];
    const item = path.join(folder, entry.name);
    return entry.isDirectory() ? files(item) : entry.isFile() && /\.txt$/i.test(item) ? [item] : [];
  });
}
for (const scope of ['NPCs', 'Quests']) {
  for (const file of files(path.join(board, 'Envir', scope))) {
    const relative = path.relative(board, file).replaceAll('\\','/');
    const before = fs.readFileSync(file, 'utf8');
    let section = '', executable = false;
    const after = before.split(/(\r\n|\r|\n)/u).map((line, index) => {
      if (index % 2 || /^\s*(?:;|\/\/|$)/u.test(line)) return line;
      const header = /^\s*\uFEFF?\[([^\]]+)\]/u.exec(line);
      if (header) { section = header[1].toLowerCase(); executable = false; return line; }
      if (/^\s*#/u.test(line)) {
        executable = /^\s*#(?:ELSE)?(?:ACT|IF)\b/iu.test(line);
        return line;
      }
      let match;
      if (scope === 'Quests' && section === '@killtasks') match = /^(\s*)("[^"]+"|\S+)/u.exec(line);
      if (scope === 'NPCs' && executable)
        match = /^(\s*(?:MONGEN|GIVEPET|CHECKEXACTMON|SETMONSTERLOOTTOBAG)\s+)("[^"]+"|\S+)/iu.exec(line);
      if (!match) return line;
      const raw = match[2];
      const quoted = raw.startsWith('"');
      const name = quoted ? raw.slice(1,-1) : raw;
      if (/[<$*@]/u.test(name) || /^\d+$/u.test(name)) return line;
      const replacement = changes.get(key(name));
      if (!replacement && !original.has(key(name)))
        unresolved.push({ file: relative, line: Math.floor(index / 2) + 1, name });
      if (!replacement) return line;
      return match[1] + (quoted ? '"' + replacement + '"' : replacement) + line.slice(match[0].length);
    }).join('');
    if (after !== before) {
      fs.writeFileSync(file, after, 'utf8');
      changed.push(relative);
    }
  }
}
fs.writeFileSync(reportFile, JSON.stringify({changed, unresolved}, null, 2) + '\n');
console.log(JSON.stringify({changed: changed.length, unresolved: unresolved.length}));
