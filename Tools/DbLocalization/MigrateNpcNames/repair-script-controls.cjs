const fs = require('node:fs');
const path = require('node:path');

const root = path.join(fs.realpathSync(process.argv[2]), 'Envir', 'NPCs');
const files = [
  'BichonProvince/BichonWall/Sir.Mogu.txt',
  'BichonProvince/BichonWall/Sir.MoguBW.txt',
  'WhiteValley/Encampment/Captain.txt',
];
const fixes = files.map(relative => {
  const file = path.join(root, relative);
  const original = fs.readFileSync(file, 'utf8');
  let updated = original;
  if (relative.includes('Sir.Mogu')) {
    if (!/\/@before1>/iu.test(original)) throw Error('找不到该页的既有入口 ' + relative);
    const malformed = /^\[@before1>(?=\r?$)/gmu;
    const repaired = /^\[@before1\](?=\r?$)/gmu;
    if ((original.match(malformed) || []).length + (original.match(repaired) || []).length !== 1)
      throw Error('该页定义数量不符 ' + relative);
    updated = original.replace(malformed, '[@before1]');
  } else {
    if (!/\nCHECK \[526\] 1\r?\n#ACT\r?\nGOTO @MAIN1\r?\n/u.test(original))
      throw Error('营地卫兵的原条件不符 ' + relative);
    const section = '[@MAIN1]';
    updated = original.replace(/\[@MAIN1\](\r?\n)#SAY\1SET \[526\] 1(?=\r?\n)/u, (_text, line) =>
      [section, '#ACT', 'SET [526] 1', '#SAY', '<关闭/@Exit>'].join(line));
    if (!/\[@MAIN1\]\r?\n#ACT\r?\nSET \[526\] 1\r?\n#SAY\r?\n<关闭\/@Exit>/u.test(updated))
      throw Error('营地卫兵页面格式不符 ' + relative);
  }
  return { file, original, updated };
});
for (const { file, original, updated } of fixes) {
  if (updated !== original) fs.writeFileSync(file, updated, 'utf8');
}
