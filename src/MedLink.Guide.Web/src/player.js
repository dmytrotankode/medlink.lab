import { sleep, interpolate, resolveVariables, routeMatches, setNativeValue, store, isVisible } from './util.js';
import { resolveAnchor, climb, refreshAnchor, revealTargets, findRevealControl } from './anchor.js';
import * as overlay from './overlay.js';
import { toast } from './ui.js';
import * as narration from './narration.js';

const RUN_KEY = 'mlg.run';
const FIND_TIMEOUT_MS = 3000;
const FIND_TIMEOUT_AFTER_ACTION_MS = 8000;
const FIND_TIMEOUT_OPTIONAL_AFTER_ACTION_MS = 4500;
const FIND_TIMEOUT_MAX_MS = 15000;
const pageBusy = () => { const b = document.querySelector('.q-loading, .q-inner-loading, .q-linear-progress, .q-spinner, [aria-busy="true"]'); return !!b && isVisible(b); };
const hasParam = route => /\/:[A-Za-z_]+/.test(String(route || '').split('?')[0]);

export class Player {
  constructor (ctx) {
    this.ctx = ctx;
    this.run = null; this.cleanup = []; this.token = 0; this.reported = {};
    this.chain = null;
  }

  get active () { return !!this.run; }

  needNav (route) { return !!route && !routeMatches(String(route).split('?')[0], String(this.ctx.host.currentRoute()).split('?')[0]); }

  async start (scenarioId, o) {
    o = o || {};
    const sc = await this.ctx.api.play(scenarioId);
    return this.startWith(sc, o);
  }

  async startWith (sc, o) {
    o = o || {};
    const scenarioId = sc.id;
    if (sc.version === undefined) sc.version = sc.versionNo || 0;
    if (!sc.steps || !sc.steps.length) { toast('У сценарії немає кроків'); return; }
    this.stop(true);
    this.chain = o.chain || null;
    this.run = { scenarioId: scenarioId, scenario: sc, i: o.from || 0, mode: o.mode || 'guided', vars: resolveVariables(sc.variables), preview: !!o.preview, auto: !!o.auto };
    if (o.preview) this.previewScenario = sc; else this.previewScenario = null;
    this.persist();
    if (!o.preview) this.ctx.api.progress({ scenarioId: scenarioId, versionNo: sc.version, status: 'started', lastStep: 0, mode: this.run.mode });
    const first = sc.steps[this.run.i];
    let startRoute = first.route || sc.startRoute;
    if (hasParam(startRoute)) startRoute = hasParam(sc.startRoute) ? '' : sc.startRoute;
    if (startRoute && !routeMatches(startRoute, this.ctx.host.currentRoute())) await this.navigate(startRoute);
    this.go(this.run.i);
  }

  async resume () {
    const saved = store('mlg.run');
    if (!saved || this.run) return;
    try {
      const sc = saved.preview && saved.scenario ? saved.scenario : await this.ctx.api.play(saved.scenarioId);
      if (this.run) return;
      this.run = { scenarioId: saved.scenarioId, scenario: sc, i: saved.i, mode: saved.mode, vars: saved.vars || resolveVariables(sc.variables), preview: saved.preview, auto: !!saved.auto };
      this.go(this.run.i);
    } catch (e) { store(RUN_KEY, null); }
  }

  persist () { if (this.run) store(RUN_KEY, { scenarioId: this.run.scenarioId, i: this.run.i, mode: this.run.mode, auto: this.run.auto, vars: this.run.vars, preview: this.run.preview, scenario: this.run.preview ? this.run.scenario : undefined }); }

  stop (silent) {
    this.token++; this.runCleanup();
    overlay.hide(); narration.hide();
    if (this.run && !silent && !this.run.preview) this.ctx.api.progress({ scenarioId: this.run.scenarioId, versionNo: this.run.scenario.version, status: 'abandoned', lastStep: this.run.i, mode: this.run.mode });
    this.run = null; store(RUN_KEY, null);
    if (!silent && this.chain) { const c = this.chain; this.chain = null; c.onUserStop(); }
    if (this.ctx.onStop) this.ctx.onStop();
  }

  runCleanup () { this.cleanup.forEach(f => { try { f(); } catch (e) { return null; } }); this.cleanup = []; }

  async navigate (route) {
    await this.ctx.host.navigate(route);
    const t0 = Date.now();
    while (Date.now() - t0 < 6000) {
      if (!this.needNav(route)) break;
      await sleep(100);
    }
    await sleep(350);
  }

  async openParamRoute (i, stale) {
    const steps = this.run.scenario.steps; const step = steps[i];
    let j = -1;
    for (let k = i - 1; k >= 0; k--) { if (steps[k].waitRoute === step.route || (steps[k].route && !hasParam(steps[k].route))) { j = k; break; } }
    const listRoute = j >= 0 ? steps[j].route : this.run.scenario.startRoute;
    if (listRoute && !hasParam(listRoute) && this.needNav(listRoute)) {
      overlay.show({ title: 'Перехід…', body: 'Відкриваю список', target: null, blockOutside: true, buttons: [{ text: 'Закрити', kind: 'dng', onClick: () => this.stop() }] });
      await this.navigate(listRoute);
      if (stale()) return false;
    }
    const opener = j >= 0 && steps[j].waitRoute === step.route ? steps[j] : null;
    if (opener && opener.anchor) {
      const found = await this.waitFor(() => resolveAnchor(opener.anchor, undefined, true), 5000);
      if (stale()) return false;
      if (found && found.el) {
        found.el.click();
        const t0 = Date.now();
        while (Date.now() - t0 < 6000 && this.needNav(step.route)) await sleep(120);
        if (stale()) return false;
        if (!this.needNav(step.route)) { await sleep(300); return true; }
      }
    }
    this.go(j >= 0 ? j : 0);
    return false;
  }

  vars (t) { return interpolate(t, this.run.vars); }

  next () { if (!this.run) return; const n = this.run.i + 1; if (n >= this.run.scenario.steps.length) return this.finish(); this.go(n); }
  prev () { if (this.run && this.run.i > 0) this.go(this.run.i - 1); }

  finish () {
    const r = this.run; if (!r) return;
    if (!r.preview) this.ctx.api.progress({ scenarioId: r.scenarioId, versionNo: r.scenario.version, status: 'completed', lastStep: r.scenario.steps.length, mode: r.mode });
    this.token++; this.runCleanup(); narration.hide();
    if (this.chain && !r.preview) {
      const c = this.chain; this.run = null; store(RUN_KEY, null);
      if (this.ctx.onDone) this.ctx.onDone(r.scenarioId, false);
      overlay.hide(); c.onScenarioDone(r.scenarioId); return;
    }
    overlay.show({
      title: 'Готово!', body: 'Інструкцію «' + r.scenario.caption + '» пройдено.', target: null, blockOutside: true,
      buttons: [{ text: 'Закрити', kind: 'pri', onClick: () => this.stop(true) }, { text: 'Повторити', onClick: () => (r.preview ? this.startWith(r.scenario, { preview: true, mode: r.mode }) : this.start(r.scenarioId, { mode: r.mode })) }]
    });
    this.run = null; store(RUN_KEY, null);
    if (this.ctx.onDone) this.ctx.onDone(r.scenarioId, r.preview);
  }

  async waitFor (fn, timeout) {
    const t0 = Date.now();
    while (Date.now() - t0 < timeout) { const v = fn(); if (v) return v; await sleep(120); }
    return null;
  }

  report (step, res, outcome) {
    if (!step.anchor || !step.anchor.id || this.run.preview || this.ctx.opts.reportAnchors === false) return;
    const key = step.anchor.id + outcome;
    if (this.reported[key]) return; this.reported[key] = 1;
    const rep = { anchorId: step.anchor.id, scenarioId: this.run.scenarioId, stepId: step.id, outcome: outcome, route: this.ctx.host.currentRoute() };
    if (outcome !== 'missing' && res) { rep.how = res.how; rep.confidence = res.confidence; }
    if (outcome === 'healed' && res) {
      const probe = refreshAnchor({}, res.el); rep.newStrategies = probe.strategies.concat((step.anchor.strategies || []).filter(s => s.type === 'reveal')); rep.newFingerprint = probe.fingerprint;
    }
    this.ctx.api.report(rep);
  }

  async go (i) {
    try { await this.goInner(i); } catch (e) {
      if (typeof console !== 'undefined') console.error('[guide]', e);
      const r = this.run;
      if (!r) return;
      const total = r.scenario.steps.length;
      const buttons = [];
      if (i > 0) buttons.push({ text: '← Назад', onClick: () => this.prev() });
      buttons.push({ text: 'Закрити', kind: 'dng', onClick: () => this.stop() });
      buttons.push({ spacer: true });
      buttons.push({ text: 'Повторити', onClick: () => this.go(i) });
      buttons.push({ text: i === total - 1 ? 'Завершити' : 'Пропустити крок →', kind: 'pri', onClick: () => this.next() });
      overlay.show({ title: 'Не вдалося показати цей крок', body: 'Не вдалося знайти елемент на екрані. Натисніть «' + (i === total - 1 ? 'Завершити' : 'Пропустити крок') + '», щоб продовжити.', target: null, blockOutside: true, index: i, total: total, buttons: buttons });
    }
  }

  async goInner (i) {
    const r = this.run; if (!r) return;
    if (!r.scenario.steps[i]) return this.finish();
    const token = ++this.token; this.runCleanup(); narration.pause();
    r.i = i; this.persist();
    const steps = r.scenario.steps; const step = steps[i];
    const total = steps.length;
    const stale = () => token !== this.token || this.run !== r;

    if (hasParam(step.route) && this.needNav(step.route)) {
      const ok = await this.openParamRoute(i, stale);
      if (stale()) return;
      if (!ok) return;
    }
    if (this.needNav(step.route) && !hasParam(step.route)) {
      overlay.show({ title: 'Перехід…', body: 'Відкриваю потрібний екран', target: null, blockOutside: true, buttons: [{ text: 'Закрити', kind: 'dng', onClick: () => this.stop() }] });
      await this.navigate(step.route);
      if (stale()) return;
    }
    const type = step.stepType || 'info';
    const title = this.vars(step.title); const body = this.vars(step.body);
    const value = this.vars(step.inputValue);

    if (type === 'navigate') {
      const target = step.waitRoute || step.route;
      if (!hasParam(target) && this.needNav(target)) await this.navigate(target);
      if (stale()) return; return this.next();
    }
    if (!step.anchor || type === 'wait') {
      if (type === 'wait') { await sleep(Math.min(step.timeoutMs || 1500, 10000)); if (stale()) return; return this.next(); }
      return this.showStep({ step, title, body, i, total, el: null, value, r });
    }

    const prevStep = i > 0 ? steps[i - 1] : null;
    const afterAction = !!prevStep && (prevStep.stepType === 'click' || prevStep.stepType === 'input' || prevStep.stepType === 'select' || prevStep.expect === 'click' || prevStep.expect === 'route');
    const reveals = revealTargets(step.anchor);
    let waitMs = FIND_TIMEOUT_MS;
    if (step.timeoutMs) waitMs = Math.min(step.timeoutMs, FIND_TIMEOUT_MAX_MS);
    else if (step.optional) waitMs = afterAction ? FIND_TIMEOUT_OPTIONAL_AFTER_ACTION_MS : FIND_TIMEOUT_MS;
    else if (afterAction || reveals.length) waitMs = FIND_TIMEOUT_AFTER_ACTION_MS;
    const waitCard = (title2, body2) => {
      if (stale()) return;
      overlay.show({ title: title2, body: body2, target: null, blockOutside: true, index: i, total: total,
        buttons: [{ text: 'Закрити', kind: 'dng', onClick: () => this.stop() }, { spacer: true }, { text: 'Пропустити крок →', onClick: () => this.next() }] });
    };
    const searchTimer = setTimeout(() => waitCard('Чекаю появи елемента…', afterAction ? 'Відкривається вікно або вкладка — це може тривати кілька секунд.' : 'Зачекайте мить — сторінка ще завантажується.'), 600);
    const slowTimer = setTimeout(() => waitCard('Усе ще чекаю…', 'Екран відкривається повільно. Можна зачекати ще трохи або пропустити цей крок.'), 3500);
    const tFind = Date.now();
    let deadline = tFind + waitMs; const hardMax = tFind + FIND_TIMEOUT_MAX_MS;
    let revealed = false; let revealN = 0; let lastReveal = 0; let found = null;
    for (;;) {
      if (stale()) { clearTimeout(searchTimer); clearTimeout(slowTimer); return; }
      const now = Date.now();
      found = resolveAnchor(step.anchor, undefined, now - tFind < 1500);
      if (found) break;
      if (revealN < reveals.length && now - tFind > 150 && now - lastReveal > 700) {
        const ctl = findRevealControl(reveals[revealN]);
        revealN++; lastReveal = now;
        if (ctl) { try { ctl.click(); } catch (e) { lastReveal = now; } }
      }
      if (!revealed && now - tFind > 500 && typeof this.ctx.opts.revealAnchor === 'function') {
        revealed = true;
        try { this.ctx.opts.revealAnchor(step.anchor); } catch (e) { revealed = true; }
      }
      if (now > deadline) {
        if (now < hardMax && pageBusy()) deadline = Math.min(now + 500, hardMax); else break;
      }
      await sleep(120);
    }
    clearTimeout(searchTimer); clearTimeout(slowTimer);
    if (stale()) return;
    if (!found) {
      this.report(step, null, 'missing');
      if (step.optional) return this.next();
      return this.showStep({ step, title, body, i, total, el: null, value, r, warn: 'Не вдалося показати цей крок: елемент «' + ((step.anchor && step.anchor.caption) || step.title || 'без назви') + '» не знайдено на екрані (' + this.ctx.host.currentRoute() + '). Перевірте, що відкрито потрібну вкладку або вікно.' + (this.run.preview || this.ctx.opts.reportAnchors === false ? '' : ' Ми вже повідомили автору інструкції.') + ' Натисніть «Пропустити крок →», щоб продовжити.' });
    }
    this.report(step, found, found.healed ? 'healed' : 'ok');
    const el = found.el;
    el.scrollIntoView({ block: 'center', inline: 'nearest', behavior: 'auto' });
    await sleep(120);
    { const rr = el.getBoundingClientRect(); if (rr.top < 80) window.scrollBy(0, rr.top - 110); }
    await sleep(200);
    if (stale()) return;
    this.showStep({ step, title, body, i, total, el, value, r, healed: found.healed });
  }

  showStep (c) {
    const { step, title, body, i, total, el, value, r } = c;
    const type = step.stepType || 'info';
    const expect = step.expect || 'next';
    const noHole = step.highlight === 'none';
    let hlEl = el && !noHole ? climb(el, step.highlight === 'parent' ? Math.max(1, step.parentLevels || 1) : (step.parentLevels || 0)) : null;
    if (el && hlEl === el && step.highlight !== 'none' && (/^(INPUT|TEXTAREA|SELECT)$/.test(el.tagName) || (el.classList && el.classList.contains('q-field__native'))) && !/^(checkbox|radio)$/.test(el.type || '')) { const w = el.closest('.q-field, .q-select, .v-input, .el-input, .ant-input-affix-wrapper'); if (w) hlEl = w; }
    for (let n = 0; hlEl && n < 3; n++) { const b = hlEl.getBoundingClientRect(); if ((b.width >= 24 && b.height >= 14) || !hlEl.parentElement || hlEl.parentElement === document.body) break; hlEl = hlEl.parentElement; }
    const mode = r.mode;
    const token = this.token;
    let advanced = false;
    const live = fn => (...a) => (token === this.token ? fn(...a) : undefined);
    const advance = (delay) => { if (advanced || token !== this.token) return; advanced = true; setTimeout(() => { if (token === this.token) this.next(); }, delay === undefined ? 450 : delay); };

    const clamp = b => {
      const l = Math.max(b.left, 4); const t = Math.max(b.top, 4);
      const r2 = Math.min(b.left + b.width, innerWidth - 4); const b2 = Math.min(b.top + b.height, innerHeight - 4);
      return { left: l, top: t, width: Math.max(0, r2 - l), height: Math.max(0, b2 - t) };
    };
    const rectFn = () => {
      if (!hlEl) return null;
      const b = hlEl.getBoundingClientRect();
      if (step.highlight === 'rect' && step.rect) {
        return clamp({ left: b.left + step.rect.x * b.width, top: b.top + step.rect.y * b.height, width: step.rect.w * b.width, height: step.rect.h * b.height });
      }
      return clamp(b);
    };

    const perform = async () => {
      if (!el) return;
      const field = /^(INPUT|TEXTAREA|SELECT)$/.test(el.tagName) ? el : (el.querySelector && el.querySelector('input:not([type=hidden]):not([type=file]), textarea, select')) || null;
      if (type === 'input' && value !== undefined && value !== '') {
        if (!field) return;
        if (field.focus) field.focus();
        if (mode === 'demo') { let cur = ''; for (const ch of value) { cur += ch; setNativeValue(field, cur); await sleep(35); } } else setNativeValue(field, value);
        if (/Enter/.test(String(body || '') + ' ' + String(title || ''))) ['keydown', 'keypress', 'keyup'].forEach(t => field.dispatchEvent(new KeyboardEvent(t, { key: 'Enter', code: 'Enter', keyCode: 13, which: 13, bubbles: true, cancelable: true })));
      } else if (type === 'select' && field && field.tagName === 'SELECT' && value) {
        const opt = Array.prototype.find.call(field.options, o => o.value === value || o.text.trim() === value);
        if (opt) setNativeValue(field, opt.value);
      } else if (type === 'click' || type === 'hover') {
        if (type === 'click') el.click(); else el.dispatchEvent(new MouseEvent('mouseover', { bubbles: true }));
      } else if (type === 'info' && (expect === 'click' || (el.closest && el.closest('.q-tab, [role=tab]') && !el.closest('.q-tab--active')))) {
        ((el.closest && el.closest('.q-tab, [role=tab]')) || el).click();
      }
    };

    const listen = (target, ev, fn) => { target.addEventListener(ev, fn, true); this.cleanup.push(() => target.removeEventListener(ev, fn, true)); };
    let hint = ''; const nextEnabled = true; let waits = false;
    if (el && type === 'input' && step.inputMode === 'prefill' && value && mode === 'guided') {
      const pf = /^(INPUT|TEXTAREA)$/.test(el.tagName) ? el : (el.querySelector && el.querySelector('input:not([type=hidden]):not([type=file]), textarea')) || null;
      if (pf) { if (pf.focus) pf.focus(); setNativeValue(pf, value); }
    }
    const prefilled = el && type === 'input' && step.inputMode === 'prefill' && value;
    if (el && mode === 'guided') {
      if (expect === 'click' || (type === 'click' && expect === 'next')) {
        hint = 'Виконайте дію на підсвіченому елементі — крок завершиться автоматично.'; waits = true;
        listen(el, 'click', () => advance(500));
      } else if (!prefilled && (expect === 'input' || (type === 'input' && expect === 'next' && step.inputMode === 'require'))) {
        hint = 'Заповніть поле — перейдемо далі автоматично.'; waits = true;
        let typingTimer = null; this.cleanup.push(() => clearTimeout(typingTimer));
        const chk = () => {
          const v = String(el.value === undefined ? el.textContent : el.value).trim();
          if (!v) return;
          if (value && step.inputMode === 'require' && v.toLowerCase() !== String(value).trim().toLowerCase()) return;
          clearTimeout(typingTimer); typingTimer = setTimeout(() => advance(0), 1400);
        };
        listen(el, 'input', chk); listen(el, 'change', chk);
      } else if (expect === 'change') {
        hint = 'Виберіть значення — перейдемо далі автоматично.'; waits = true;
        listen(el, 'change', () => advance(500)); listen(el, 'click', () => setTimeout(() => { if (!resolveAnchor(step.anchor)) advance(200); }, 600));
      } else if (expect === 'route' && step.waitRoute) {
        hint = 'Виконайте дію — крок завершиться при переході на потрібний екран.'; waits = true;
        const t = setInterval(() => { if (routeMatches(step.waitRoute, this.ctx.host.currentRoute())) { clearInterval(t); advance(300); } }, 200);
        this.cleanup.push(() => clearInterval(t));
      } else if (expect === 'disappear') {
        waits = true;
        const t = setInterval(() => { if (!document.contains(el) || !isVisible(el)) { clearInterval(t); advance(200); } }, 200);
        this.cleanup.push(() => clearInterval(t));
      }
    }

    const tabInfo = !!el && type === 'info' && !!(el.closest && el.closest('.q-tab, [role=tab]')) && !(el.closest('.q-tab--active'));
    const canAuto = !!el && (type === 'click' || type === 'input' || (type === 'select' && el.tagName === 'SELECT') || type === 'hover' || tabInfo || (type === 'info' && expect === 'click'));
    const buttons = [];
    if (i > 0) buttons.push({ text: '← Назад', onClick: live(() => this.prev()) });
    buttons.push({ text: 'Закрити', kind: 'dng', onClick: () => this.stop() });
    buttons.push({ spacer: true });
    if (mode === 'guided' && canAuto) buttons.push({ text: 'Зроби за мене', onClick: live(async () => { try { await perform(); } catch (e) { if (typeof console !== 'undefined') console.warn('[guide] perform', e); } advance(500); }) });
    buttons.push({ text: i === total - 1 ? 'Завершити' : (c.warn ? 'Пропустити крок →' : 'Далі →'), kind: 'pri', disabled: !nextEnabled, onClick: live(() => this.next()) });
    if (c.warn) buttons.splice(buttons.length - 1, 0, { text: 'Повторити', onClick: () => this.go(i) });

    const valueHint = (type === 'input' || type === 'select') && value ? ((step.inputMode === 'show' ? 'Введіть: ' : step.inputMode === 'prefill' ? 'Автозаповнено: ' : 'Потрібно ввести: ') + value) : '';
    overlay.show({
      target: hlEl ? rectFn : null, padding: step.padding === undefined ? 6 : step.padding, placement: step.placement,
      blockOutside: step.blockOutside !== false && !(el && (type === 'select' || (el.closest && el.closest('.q-select, .q-menu, .q-btn-dropdown, .q-date, .q-time, [role=listbox]')))),
      title: title || (el ? '' : 'Крок ' + (i + 1)), body: body, valueHint: valueHint, warn: c.warn, hint: hint || (c.healed ? 'Елемент знайдено за схожістю — повідомлено автору інструкції.' : ''),
      index: i, total: total, buttons: buttons,
      crumb: this.chain ? this.chain.label() : '', crumbColor: this.chain ? this.chain.color() : ''
    });

    const text = narration.stepText(this.vars(step.transcript), body, title);
    const voiceOn = narration.isVoiceOn();
    const autoDemo = mode === 'demo' && voiceOn;
    const autoGuided = mode !== 'demo' && !!r.auto && voiceOn && !waits && !c.warn;
    const afterSpeech = fn => () => { setTimeout(() => { if (token === this.token) fn(); }, 1200); };
    const demoAct = async () => { if (token !== this.token) return; if (el && (type === 'click' || type === 'input' || type === 'select' || tabInfo)) { await perform(); } advance(300); };
    narration.present(text, { onSpoken: autoDemo ? afterSpeech(demoAct) : autoGuided ? afterSpeech(() => advance(0)) : null });

    if (mode === 'demo' && !voiceOn) {
      const dwell = Math.max(2200, Math.min(7000, (body || '').length * 45));
      (async () => {
        await sleep(dwell); if (token !== this.token) return;
        if (el && (type === 'click' || type === 'input' || type === 'select' || tabInfo)) { await perform(); }
        advance(700);
      })();
    }
  }
}
