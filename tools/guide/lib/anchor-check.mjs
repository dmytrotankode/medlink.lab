import { queryCss, queryText, queryIcon } from './locator.mjs';

export function anchorInFiles (fileRecs, strategies) {
  for (const s of strategies || []) {
    if (s.type === 'reveal') continue;
    try {
      if (s.type === 'text' || s.type === 'aria') {
        const i = s.type === 'text' ? s.value.indexOf('|') : -1;
        const tag = i >= 0 ? s.value.slice(0, i) : '';
        const text = i >= 0 ? s.value.slice(i + 1) : s.value;
        if (tag === 'i') { if (queryIcon(fileRecs, text).length) return { found: true, via: 'icon' }; continue; }
        if (queryText(fileRecs, text, tag).length || queryText(fileRecs, text, tag, 1).length) return { found: true, via: s.type };
        continue;
      }
      const n = queryCss(fileRecs, s.value);
      if (n && n.length) return { found: true, via: s.type };
    } catch (e) { }
  }
  return { found: false, via: null };
}
