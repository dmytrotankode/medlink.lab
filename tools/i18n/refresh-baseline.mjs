import { createHash } from 'node:crypto';
import { readFileSync, writeFileSync, readdirSync, statSync, existsSync } from 'node:fs';
import { join, relative, sep } from 'node:path';
import { pathToFileURL } from 'node:url';

export const skipDirs = new Set(['obj', 'bin', 'node_modules', '.git', 'dist']); // dist — локальна збірка фронтенду (не в git)
export const cyrillic = /[А-Яа-яІіЇїЄєҐґ]/;

export function compileExemption (pattern) {
  return new RegExp('^' + pattern
    .replace(/[.+^${}()|[\]\\]/g, '\\$&')
    .replace(/\*\*/g, '\u0000')
    .replace(/\*/g, '[^/]*')
    .replace(/\u0000/g, '.*') + '$');
}

export function isExemptPath (repoRelativePath, patterns) {
  return patterns.some(regex => regex.test(repoRelativePath));
}

function walk (dir) {
  const out = [];
  for (const entry of readdirSync(dir)) {
    if (skipDirs.has(entry)) continue;
    const full = join(dir, entry);
    const info = statSync(full);
    if (info.isDirectory()) out.push(...walk(full));
    else out.push(full);
  }
  return out;
}

function scanQuoted (file, lineNo, line, quotes, lineIsComment, sink) {
  if (lineIsComment) return;
  for (let i = 0; i < line.length; i++) {
    const ch = line[i];
    if (!quotes.includes(ch)) continue;
    let j = i + 1;
    let value = '';
    while (j < line.length && line[j] !== ch) {
      if (line[j] === '\\') { value += line[j]; j++; if (j < line.length) { value += line[j]; j++; } continue; }
      value += line[j];
      j++;
    }
    if (j >= line.length) return;
    if (cyrillic.test(value)) sink.push({ file, line: lineNo, value: value.trim() });
    i = j;
  }
}

function stripTrailingComment (line, marker) {
  let inString = null;
  for (let i = 0; i < line.length; i++) {
    const ch = line[i];
    if (inString) {
      if (ch === '\\') { i++; continue; }
      if (ch === inString) inString = null;
      continue;
    }
    if (ch === '"' || ch === "'" || ch === '`') { inString = ch; continue; }
    if (line.startsWith(marker, i)) return line.slice(0, i);
  }
  return line;
}

function scanCSharp (file, text, sink) {
  let inRaw = false;
  text.split('\n').forEach((raw, index) => {
    let line = raw;
    const trimmed = line.trim();
    if (inRaw) {
      if (line.includes('"""')) inRaw = false;
      return;
    }
    if (trimmed.includes('"""')) {
      const first = line.indexOf('"""');
      const second = line.indexOf('"""', first + 3);
      if (second === -1) { inRaw = true; return; }
      line = line.slice(0, first) + line.slice(second + 3);
      inRaw = false;
    }
    if (trimmed.startsWith('///') || trimmed.startsWith('//') || trimmed.startsWith('/*') || trimmed.startsWith('*')) return;
    scanQuoted(file, index + 1, stripTrailingComment(line, '//'), '"', false, sink);
  });
}

function scanScript (file, text, sink) {
  let inBlockComment = false;
  text.split('\n').forEach((raw, index) => {
    let line = raw;
    if (inBlockComment) {
      const end = line.indexOf('*/');
      if (end === -1) return;
      line = line.slice(end + 2);
      inBlockComment = false;
    }
    const blockStart = line.indexOf('/*');
    if (blockStart !== -1) {
      const blockEnd = line.indexOf('*/', blockStart + 2);
      if (blockEnd === -1) { inBlockComment = true; line = line.slice(0, blockStart); }
      else line = line.slice(0, blockStart) + line.slice(blockEnd + 2);
    }
    const trimmed = line.trim();
    if (trimmed.startsWith('//') || trimmed.startsWith('<!--')) return;
    scanQuoted(file, index + 1, line, "'\"`", false, sink);
  });
}

export function collect (root, exemptionSource) {
  const patterns = Object.keys(exemptionSource).map(compileExemption);
  const literals = [];
  for (const file of walk(join(root, 'src'))) {
    const rel = relative(root, file).split(sep).join('/');
    if (!/\.(cs|vue|js)$/.test(rel)) continue;
    if (isExemptPath(rel, patterns)) continue;
    const text = readFileSync(file, 'utf8');
    if (rel.endsWith('.cs')) scanCSharp(rel, text, literals);
    else scanScript(rel, text, literals);
  }
  return literals;
}

export function payloadOf (literals) {
  const counts = {};
  for (const entry of literals) counts[entry.file] = (counts[entry.file] || 0) + 1;
  const sorted = {};
  for (const key of Object.keys(counts).sort()) sorted[key] = counts[key];
  return {
    total: literals.length,
    files: Object.keys(sorted).length,
    sha256: createHash('sha256').update(literals.map(e => `${e.file}:${e.value}`).sort().join('\n')).digest('hex'),
    counts: sorted
  };
}

export function grownFiles (previousCounts, currentCounts) {
  return Object.keys(currentCounts)
    .filter(file => currentCounts[file] > (previousCounts[file] || 0))
    .sort();
}

export function bodyOf (payload) {
  return JSON.stringify(payload, null, 2) + '\n';
}

function main () {
  const root = process.cwd();
  const baselinePath = join(root, 'tools', 'i18n', 'literals-baseline.json');
  const exemptionsPath = join(root, 'tools', 'i18n', 'exemptions.json');
  const exemptions = existsSync(exemptionsPath) ? JSON.parse(readFileSync(exemptionsPath, 'utf8')) : {};

  const payload = payloadOf(collect(root, exemptions));
  const previous = existsSync(baselinePath) ? JSON.parse(readFileSync(baselinePath, 'utf8')) : null;
  const write = process.argv.includes('--write');
  const allowGrowth = process.argv.includes('--allow-growth');
  const reasonIndex = process.argv.indexOf('--reason');
  const reason = reasonIndex >= 0 ? (process.argv[reasonIndex + 1] || '').trim() : '';

  const grown = previous && previous.counts ? grownFiles(previous.counts, payload.counts) : [];
  if (grown.length > 0) {
    if (!allowGrowth || reason.length === 0) {
      console.error('Кількість українських літералів зросла:');
      for (const file of grown) console.error(`  ${file}: ${previous.counts[file] || 0} -> ${payload.counts[file]}`);
      console.error('Перенесіть текст у ресурс (ApiText.resx або uk.json).');
      console.error('Зрощення приймається лише явно: node tools/i18n/refresh-baseline.mjs --write --allow-growth --reason "..."');
      process.exit(1);
    }
    console.log(`Зрощення прийнято (${reason}): ${grown.join(', ')}`);
  }

  const body = bodyOf(payload);
  if (write || !previous) {
    writeFileSync(baselinePath, body, 'utf8');
    console.log(`Базова лінія записана: ${payload.total} літералів у ${payload.files} файлах`);
    return;
  }
  if (readFileSync(baselinePath, 'utf8') !== body) {
    console.error(`Базова лінія застаріла: ${payload.total} літералів у ${payload.files} файлах (запустіть --write)`);
    process.exit(1);
  }
  console.log(`Базова лінія актуальна: ${payload.total} літералів у ${payload.files} файлах`);
}

if (process.argv[1] && import.meta.url === pathToFileURL(process.argv[1]).href) main();
