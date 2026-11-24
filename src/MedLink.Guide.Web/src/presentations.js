import { h } from './util.js';
import { getLayer } from './ui.js';

const SPEEDS = [0.75, 1, 1.25, 1.5, 2];

export function formatDuration (sec) {
  const s = Math.max(0, Math.round(sec || 0));
  const m = Math.floor(s / 60); const r = s % 60;
  if (!m) return r + ' с';
  return r ? m + ' хв ' + r + ' с' : m + ' хв';
}

export class Presentations {
  constructor (ctx) { this.ctx = ctx; this.el = null; this.items = null; this.error = null; }

  async load () {
    try { this.items = await this.ctx.api.presentations(); this.error = null; } catch (e) { this.items = []; this.error = e.message; }
  }

  count () { return this.items ? this.items.filter(i => i.available).length : null; }

  media (url) {
    const api = this.ctx.api;
    if (!url || typeof api.blobUrl !== 'function') return Promise.resolve(url);
    return api.blobUrl(url).catch(() => null);
  }

  async open (code) {
    this.close();
    this.el = h('div', { class: 'pres-back', onclick: e => { if (e.target === this.el) this.close(); } });
    getLayer().appendChild(this.el);
    this.el.appendChild(h('div', { class: 'pres' }, h('div', { class: 'empty', text: 'Завантаження…' })));
    await this.load();
    const item = code && this.items.find(i => i.code === code && i.available);
    if (item) this.play(item); else this.renderCatalog();
  }

  close () {
    if (this.el) { const v = this.el.querySelector('video'); if (v) { v.pause(); v.removeAttribute('src'); v.load(); } this.el.remove(); }
    this.el = null;
  }

  frame (title, back) {
    const box = h('div', { class: 'pres', 'data-guide-id': 'presentations-window' });
    box.appendChild(h('div', { class: 'ph' },
      back ? h('button', { class: 'pbk', text: '‹ Усі презентації', onclick: () => this.renderCatalog() }) : null,
      h('b', { text: title }),
      h('button', { class: 'pcl', title: 'Закрити', 'aria-label': 'Закрити', text: '✕', onclick: () => this.close() })));
    this.el.innerHTML = ''; this.el.appendChild(box);
    return box;
  }

  renderCatalog () {
    const box = this.frame('Презентації', false);
    const body = h('div', { class: 'pb' });
    const list = (this.items || []).filter(i => i.available);
    if (this.error) body.appendChild(h('div', { class: 'warn', text: 'Не вдалося завантажити: ' + this.error }));
    else if (!list.length) body.appendChild(h('div', { class: 'empty', text: 'Презентацій поки немає' }));
    else {
      body.appendChild(h('div', { class: 'pintro', text: 'Короткі відеоогляди системи з живою демонстрацією та українською озвучкою.' }));
      const grid = h('div', { class: 'pgrid' });
      list.forEach(it => {
        const img = it.posterUrl ? h('img', { alt: '' }) : null;
        if (img) this.media(it.posterUrl).then(u => { if (u) img.src = u; });
        grid.appendChild(h('div', { class: 'pcard', 'data-guide-id': 'presentation-card', tabindex: '0', role: 'button', 'aria-label': it.title, onclick: () => this.play(it), onkeydown: e => { if (e.key === 'Enter') this.play(it); } },
          h('div', { class: 'pimg' }, img, h('span', { class: 'pplay', text: '▶' }), h('span', { class: 'pdur', text: formatDuration(it.durationSec) })),
          h('div', { class: 'ptxt' }, h('b', { text: it.title }), it.description ? h('span', { text: it.description }) : null)));
      });
      body.appendChild(grid);
    }
    box.appendChild(body);
  }

  async play (it) {
    const box = this.frame(it.title, true);
    const video = h('video', { class: 'pvid', controls: '', preload: 'metadata', playsinline: '' });
    const speed = h('select', { class: 'inp psp', 'aria-label': 'Швидкість відтворення', onchange: () => { video.playbackRate = parseFloat(speed.value); } },
      SPEEDS.map(s => h('option', { value: String(s), text: s === 1 ? 'Звичайна швидкість' : '×' + String(s).replace('.', ',') })));
    speed.value = '1';
    const cc = it.subtitlesUrl ? h('label', { class: 'pcc' }, h('input', { type: 'checkbox', checked: '', onchange: e => { const t = video.textTracks[0]; if (t) t.mode = e.target.checked ? 'showing' : 'hidden'; } }), ' Субтитри') : null;
    box.appendChild(h('div', { class: 'pb' }, video,
      h('div', { class: 'pbar2' }, h('span', { class: 'pdesc', text: it.description || '' }), cc, speed)));
    const [poster, src, subs] = await Promise.all([this.media(it.posterUrl), this.media(it.videoUrl), this.media(it.subtitlesUrl)]);
    if (!this.el || !box.parentNode) return;
    if (poster) video.setAttribute('poster', poster);
    if (src) video.src = src;
    if (subs) video.appendChild(h('track', { kind: 'subtitles', srclang: 'uk', label: 'Українська', src: subs, default: '' }));
    const sub = video.textTracks && video.textTracks[0]; if (sub) sub.mode = 'showing';
    video.play().catch(() => null);
  }
}
