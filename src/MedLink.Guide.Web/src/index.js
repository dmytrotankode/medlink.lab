import { HttpApi, MemoryApi } from './api.js';
import { Player } from './player.js';
import { HelpPanel } from './panel.js';
import { Builder } from './builder.js';
import { SetRunner } from './setplayer.js';
import { Presentations } from './presentations.js';
import { getRoot, destroyRoot, toast } from './ui.js';

let instance = null;

function init (opts) {
  opts = opts || {};
  if (instance) instance.destroy();
  getRoot();
  const host = {
    currentRoute: opts.currentRoute || (() => location.pathname + location.search),
    navigate: opts.navigate || (route => { location.assign(route); return new Promise(() => null); })
  };
  const api = opts.api || (opts.memory ? new MemoryApi(opts) : new HttpApi(opts));
  const ctx = {
    opts: opts, api: api, host: host, toast: toast,
    canEdit: () => typeof opts.canEdit === 'function' ? !!opts.canEdit() : !!opts.canEdit,
    openBuilder: id => builder.open(id),
    openSets: () => builder.openSets()
  };
  const player = new Player(ctx); ctx.player = player;
  const builder = new Builder(ctx); ctx.builder = builder;
  const presentations = new Presentations(ctx); ctx.presentations = presentations;
  ctx.openPresentations = code => { panel.close(); return presentations.open(code); };
  const panel = new HelpPanel(ctx); ctx.panel = panel;
  const setRunner = new SetRunner(ctx); ctx.setRunner = setRunner;
  const backToBuilder = () => { if (builder.el) { builder.minimized = false; builder.render(); } };
  ctx.onStop = backToBuilder; ctx.onDone = (id, preview) => { if (preview) backToBuilder(); else panel.markDone(id); };

  panel.mountButton();
  setTimeout(() => { player.resume().then(() => setRunner.resume()); }, 400);

  instance = {
    open: () => panel.show(),
    close: () => panel.close(),
    start: (id, o) => player.start(id, o),
    stop: () => player.stop(),
    startSet: (set, o) => setRunner.start(set, o),
    openSets: () => builder.openSets(),
    openPresentations: code => ctx.openPresentations(code),
    openBuilder: id => builder.open(id),
    closeBuilder: () => builder.close(),
    player: player,
    builder: builder,
    setRunner: setRunner,
    api: api,
    destroy: () => { player.stop(true); builder.close(true); presentations.close(); panel.close(); panel.unmountButton(); destroyRoot(); instance = null; }
  };
  return instance;
}

const MedLinkGuide = { init: init, MemoryApi: MemoryApi, HttpApi: HttpApi, get instance () { return instance; } };
if (typeof window !== 'undefined') window.MedLinkGuide = MedLinkGuide;
export { init, MemoryApi, HttpApi };
export default MedLinkGuide;
