import MedLinkGuide from '@guide/index.js';
import { API_BASE, getAccessToken } from '../services/http';
import { getOperationAccessLevel } from '../services/securityService';
import { ROLE } from '../utils/statuses';

export default ({ router, store }) => {
  const apiBase = API_BASE.replace(/\/lab\/?$/, '') + '/guide';
  const can = operation => getOperationAccessLevel(store.state.context.rights, operation) > 0;
  let current = null;

  const headers = () => {
    const h = { 'Accept-Language': 'uk' };
    const token = getAccessToken();
    if (token) h.Authorization = `Bearer ${token}`;
    return h;
  };

  const revealAnchor = anchor => {
    const hidden = el => { const r = el.getBoundingClientRect(); return r.right <= 0 || getComputedStyle(el).visibility === 'hidden'; };
    const sts = (anchor && anchor.strategies) || [];
    for (let i = 0; i < sts.length; i++) {
      if (sts[i].type === 'text') continue;
      let el = null;
      try { el = document.querySelector(sts[i].value); } catch (e) { el = null; }
      const drawer = el && el.closest('.q-drawer');
      if (drawer && hidden(drawer)) {
        const t = document.querySelector('[data-testid="menuToggle"]');
        if (t) { t.click(); return true; }
      }
    }
    return false;
  };

  const start = () => {
    const slot = document.getElementById('guide-help-slot');
    current = MedLinkGuide.init({
      appCode: 'lab',
      appCaption: 'MedLink LIS',
      apiBase,
      headers,
      revealAnchor,
      onDock: px => {
        document.documentElement.style.setProperty('--guide-dock', (px || 0) + 'px');
        document.body.classList.toggle('guide-docked', px > 0);
      },
      navigate: route => router.push(route).catch(() => null),
      currentRoute: () => router.currentRoute.fullPath,
      getRole: () => store.getters['context/currentRole'] || '',
      roles: Object.keys(ROLE).map(code => ({ code, label: ROLE[code] })),
      canEdit: () => can('GuideEditorRead'),
      button: slot ? { mount: slot } : true
    });
  };

  const stop = () => {
    if (current) { current.destroy(); current = null; }
  };

  const refresh = () => {
    stop();
    if (!can('GuideRead')) return;
    let tries = 0;
    const t = setInterval(() => {
      if (document.getElementById('guide-help-slot') || ++tries > 30) { clearInterval(t); if (!current && can('GuideRead')) start(); }
    }, 100);
  };

  router.onReady(() => {
    refresh();
    store.watch(s => s.context.rights, refresh);
  });
};
