const fs = require('node:fs');
const path = require('node:path');
const [board, source, report, mode = 'npc'] = process.argv.slice(2);
const files = directory => fs.readdirSync(directory, {withFileTypes:true}).flatMap(entry => {
  const file = path.join(directory, entry.name);
  return entry.isSymbolicLink() ? [] : entry.isDirectory() ? files(file) : /\.txt$/i.test(file) ? [file] : [];
});
const unescape = value => value.replaceAll('\\t','\t').replaceAll('\\n','\n');
const dictionary = new Map();
for (const line of fs.readFileSync(source,'utf8').replace(/^\uFEFF/,'').split(/\r?\n/)) {
  if (line.startsWith('#')) continue;
  const tab=line.indexOf('\t');
  if(tab>0 && line.slice(tab+1)) dictionary.set(unescape(line.slice(0,tab)).trim(),unescape(line.slice(tab+1)));
}

function tokens(text) {
  return [
    ...text.matchAll(/<\$[^>]+>/gu),
    ...text.matchAll(/\/@[^<>|\s]+/gu),
    ...text.matchAll(/\/[a-z][a-z0-9]*\}/giu),
  ].map(match => match[0]).sort().join('\n');
}
function visiblyEnglish(text) {
  return /[A-Za-z]{2,}/.test(text.replace(/<\$[^>]+>|\/@[^<>|\s]+|\/[a-z][a-z0-9]*\}/giu,''));
}
const held = [], changed = [];
let replacements = 0;
const quest = mode === 'quest';
const root = path.join(board,'Envir',quest?'Quests':'NPCs');
for (const full of files(root)) {
  const relative=path.relative(board,full).replaceAll('\\','/');
  const original=fs.readFileSync(full,'utf8');
  let say=false, lineNo=0, count=0;
  function translate(text, context) {
    if (!text.trim()) return text;
    const target=dictionary.get(text.trim());
    if (!target || target.includes('\n') || tokens(text)!==tokens(target) || (context==='message' && target.includes('"'))) {
      if (visiblyEnglish(text) && !/\p{Script=Han}/u.test(text))
        held.push({file:relative,line:lineNo,text,reason:target?'脚本链接、占位符或单行格式不一致':'现有词库未命中'});
      return text;
    }
    if (text.trim()===target) return text;
    count++;
    return text.replace(/^(\s*)[\s\S]*?(\s*)$/u,(_whole,left,right)=>left+target+right);
  }
  const result=original.split(/(\r\n|\r|\n)/u).map((line,index)=>{
    if(index%2) return line;
    lineNo++;
    if(/^\s*(?:;|\/\/|$)/u.test(line)) return line;
    const page=/^\s*\uFEFF?\[([^\]]+)\]/u.exec(line);
    if(page){
      say=quest && ['@description','@taskdescription','@completion'].includes(page[1].toLowerCase());
      return line;
    }
    if(!quest && /^\s*#/u.test(line)){
      say=/^\s*#(?:ELSE)?SAY\b/iu.test(line);
      return line;
    }
    if(!quest && /^\s*(?:LOCALMESSAGE|GLOBALMESSAGE)\b/iu.test(line))
      return line.replace(/^(\s*(?:LOCALMESSAGE|GLOBALMESSAGE)\s+")([^"]+)(".*)$/iu,
        (_whole,before,text,after)=>before+translate(text,'message')+after);
    return say?translate(line,'dialogue'):line;
  }).join('');
  if(count){
    fs.writeFileSync(full,result,'utf8');
    changed.push({file:relative,lines:count});
    replacements+=count;
  }
}
fs.writeFileSync(report,JSON.stringify({mode,replacements,changed,held},null,2)+'\n');
console.log(JSON.stringify({mode,replacements,changed:changed.length,held:held.length}));
