const fs = require('node:fs');
const path = require('node:path');

const [boardArg, source, reportJson, reportMarkdown] = process.argv.slice(2);
const board = fs.realpathSync(boardArg);
const rows = JSON.parse(fs.readFileSync(source, 'utf8').replace(/^\uFEFF/u, ''));
const references = new Map();
for (const row of rows) {
    row.file = row.file.replaceAll('\\', '/');
    row.name = String(row.name);
    if (!references.has(row.file)) references.set(row.file, []);
    references.get(row.file).push(row);
}

const disabled = '; 失效引用｜';
const decoder = new TextDecoder('utf-8', { fatal: true, ignoreBOM: true });
const section = /^\[/u;
const conditionStart = /^#(?:IF|OR)(?:\(|\s|$)/iu;
const directive = /^#/u;
const phrase = value => value.replace(/[|<>]/gu, character => ({'|': '｜', '<': '＜', '>': '＞'}[character]));
const report = [];
const files = [];

for (const [relative, referencesInFile] of references) {
    const full = path.resolve(board, relative);
    const inside = path.relative(board, full);
    if (inside.startsWith('..') || path.isAbsolute(inside)) throw Error('引用路径越界 ' + relative);
    const original = decoder.decode(fs.readFileSync(full));
    const parts = original.split(/(\r\n|\r|\n)/u);
    const lines = parts.filter((_part, index) => index % 2 === 0);
    const plain = lines.map(line => line.replace(/^\uFEFF/u, ''));
    const marked = new Map();

    function mark(index, row) {
        if (!plain[index]?.trim() || /^\s*(?:;|\/\/)/u.test(plain[index])) return;
        if (!marked.has(index)) marked.set(index, new Set());
        marked.get(index).add(row.name);
    }

    for (const row of referencesInFile) {
        const index = row.line - 1;
        const raw = plain[index];
        if (!raw || !raw.toLowerCase().includes(row.name.toLowerCase()) || /^\s*(?:;|\/\/)/u.test(raw))
            throw Error('原引用待核对 ' + relative + ':' + row.line + ' ' + row.name);
        if (row.category === '地图' && row.name.toLowerCase() === 'whitevilage' &&
            /^MOVE whitevilage 334 248\s*$/iu.test(raw) &&
            /(?:\/GM\/GM-Teleporter|\/Encampment\/Signpost)\.txt$/iu.test(relative) &&
            fs.existsSync(path.join(board, 'Maps', 'WhiteVillage.map'))) {
            parts[index * 2] = lines[index].replace(/whitevilage/iu, 'WhiteVillage');
            report.push({ ...row, action: '改为 WhiteVillage', original: raw });
            continue;
        }

        const npc = relative.startsWith('Envir/NPCs/');
        let start = index;
        let end = index;
        if (npc && (row.kind === '检查任务' || row.kind === 'checkitem')) {
            // Removing a failed predicate alone could turn its guarded block into an unconditional action.
            while (start > 0 && !conditionStart.test(plain[start]) && !section.test(plain[start])) start -= 1;
            if (!conditionStart.test(plain[start])) throw Error('失效条件未找到控制段 ' + relative + ':' + row.line);
            while (end + 1 < plain.length &&
                !section.test(plain[end + 1]) && !conditionStart.test(plain[end + 1])) end += 1;
        } else if (npc && /^(?:giveitem|takeitem|地图传送|怪物引用)$/u.test(row.kind) &&
            /^\s*(?:MOVE|MAPMOVE|GROUPMAPMOVE|INSTANCEMOVE|GIVEITEM|TAKEITEM|MONGEN|MONRECALL|MOB)\b/iu.test(raw)) {
            // Keep related charging, grant and follow-up actions together.
            while (start > 0 && !directive.test(plain[start]) && !section.test(plain[start])) start -= 1;
            if (/^#(?:ELSE)?ACT\b/iu.test(plain[start])) {
                while (end + 1 < plain.length && !section.test(plain[end + 1]) && !directive.test(plain[end + 1])) end += 1;
            } else {
                start = index;
            }
        }
        for (let number = start; number <= end; number += 1) mark(number, row);
        report.push({ ...row, action: start === end ? '注释原行' : '注释对应控制段 ' + (start + 1) + '–' + (end + 1), original: raw });
    }
    for (const [index, names] of marked) {
        const bom = lines[index].startsWith('\uFEFF') ? '\uFEFF' : '';
        parts[index * 2] = bom + disabled + plain[index] + ' #失效引用 ' + [...names].join(' / ');
    }
    files.push({ full, updated: parts.join(''), count: marked.size, original });
}

for (const { full, updated, original } of files) {
    if (updated !== original) fs.writeFileSync(full, updated, 'utf8');
}
const summary = {
    references: report.length, updatedFiles: files.filter(file => file.original !== file.updated).length,
    fixed: report.filter(row => row.action.startsWith('改为')).length,
    disabledLines: files.reduce((total, file) => total + file.count, 0),
};
fs.writeFileSync(reportJson, JSON.stringify({summary, rows: report}, null, 2) + '\n');
const intro = [
    '# 底板失效引用清单', '',
    '处理基于迁移原版的数据库和实际资源键。已确认的雪原书店拼写直接修正。停用行保留原文字，行尾列出原名或编号。',
    '缺失条件涉及脚本动作时，将该控制段一同停用，避免移除检查后出现无条件扣款、发放或任务状态变动。',
    '', '核对 ' + summary.references + ' 处引用，修正 ' + summary.fixed + ' 处，涉及 ' + summary.updatedFiles + ' 个文件。',
];
for (const category of ['物品', '怪物', '地图', '任务']) {
    intro.push('', '## ' + category, '', '| 相对路径 | 原行号 | 原名或编号 | 处理 |', '| --- | --- | --- | --- |');
    for (const row of report.filter(row => row.category === category)) {
        intro.push('| ' + phrase(row.file) + ' | ' + row.line + ' | ' + phrase(row.name) + ' | ' + row.action + ' |');
    }
}
fs.writeFileSync(reportMarkdown, intro.join('\n') + '\n');
console.log(JSON.stringify(summary));
