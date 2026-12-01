<template>
  <div class="slide-viewer" data-testid="slideViewerPage">
    <page-header :title="$tr('Переглядач скелець')" icon="biotech" :breadcrumbs="crumbs">
      <q-select v-if="slideOptions.length > 1" v-model="slideSel" dense outlined emit-value map-options :options="slideOptions" :label="$tr('Скельце')" style="min-width: 170px" class="q-mr-sm" data-testid="svSlideSelect" @input="goSlide" />
      <q-btn flat dense color="primary" icon="arrow_back" :label="$tr('До справи')" :disable="!d" @click="toCase" />
    </page-header>

    <div class="sv-body">
      <div ref="stage" class="sv-stage" :class="{ 'sv-full': isFull }" data-testid="svStage">
        <div ref="osd" class="sv-osd" />
        <svg ref="svg" class="sv-svg" :class="{ 'sv-drawing': drawing }" @mousedown="onDown" @mousemove="onMove" @mouseup="onUp" @dblclick.prevent="onDbl" @wheel.prevent="onWheel">
          <g v-for="s in shapes" :key="s.id" :class="{ 'sv-sel': s.id === selected }" @click.stop="select(s.id, false)">
            <polygon v-if="s.kind === 'RECT' || s.kind === 'POLYGON'" :points="s.svg" :stroke="s.color" fill="none" />
            <template v-else-if="s.kind === 'RULER'">
              <line :x1="s.p[0][0]" :y1="s.p[0][1]" :x2="s.p[1][0]" :y2="s.p[1][1]" :stroke="s.color" />
              <circle v-for="(q, i) in s.p" :key="i" :cx="q[0]" :cy="q[1]" r="3" :fill="s.color" />
            </template>
            <circle v-else-if="s.kind === 'POINT'" :cx="s.p[0][0]" :cy="s.p[0][1]" r="6" :stroke="s.color" fill="none" />
            <circle v-else-if="s.kind === 'TEXT'" :cx="s.p[0][0]" :cy="s.p[0][1]" r="2.5" :fill="s.color" />
            <text v-if="s.caption" :x="s.tx" :y="s.ty" class="sv-caption" :fill="s.color">{{ s.caption }}</text>
          </g>
          <g v-if="draftShape" class="sv-draft">
            <polygon v-if="draftShape.closed" :points="draftShape.svg" :stroke="color" fill="none" />
            <polyline v-else :points="draftShape.svg" :stroke="color" fill="none" />
            <text v-if="draftShape.caption" :x="draftShape.tx" :y="draftShape.ty" class="sv-caption" :fill="color">{{ draftShape.caption }}</text>
          </g>
        </svg>

        <div v-if="ready" class="sv-toolbar" data-testid="svToolbar">
          <q-btn-toggle v-model="tool" dense unelevated no-caps toggle-color="primary" color="white" text-color="grey-9" :options="toolOptions" data-testid="svTools">
            <template v-slot:t0><q-tooltip>{{ $tr('Переміщення') }}</q-tooltip></template>
            <template v-slot:t1><q-tooltip>{{ $tr('Точка') }}</q-tooltip></template>
            <template v-slot:t2><q-tooltip>{{ $tr('Прямокутник') }}</q-tooltip></template>
            <template v-slot:t3><q-tooltip>{{ $tr('Полігон') }}</q-tooltip></template>
            <template v-slot:t4><q-tooltip>{{ $tr('Лінійка') }}</q-tooltip></template>
            <template v-slot:t5><q-tooltip>{{ $tr('Текстова позначка') }}</q-tooltip></template>
          </q-btn-toggle>
          <input v-if="canAnnotate" v-model="color" type="color" class="sv-color" :title="$tr('Колір')">
          <q-separator vertical class="q-mx-xs" />
          <q-btn dense flat round icon="rotate_left" @click="rotate(-90)"><q-tooltip>{{ $tr('Повернути ліворуч') }}</q-tooltip></q-btn>
          <q-btn dense flat round icon="rotate_right" @click="rotate(90)"><q-tooltip>{{ $tr('Повернути праворуч') }}</q-tooltip></q-btn>
          <q-btn dense flat round icon="zoom_out_map" @click="home"><q-tooltip>{{ $tr('Усе скельце') }}</q-tooltip></q-btn>
          <q-btn dense flat round :icon="isFull ? 'fullscreen_exit' : 'fullscreen'" data-testid="svFullscreen" @click="toggleFull"><q-tooltip>{{ $tr('Повноекранний режим') }}</q-tooltip></q-btn>
          <q-btn v-if="canAnnotate" dense flat round icon="photo_camera" :loading="shooting" data-testid="svSnapshot" @click="snapshot"><q-tooltip>{{ $tr('Знімок поля зору для висновку') }}</q-tooltip></q-btn>
        </div>
        <div v-if="ready" class="sv-zoom">{{ zoomLabel }}</div>
        <div v-if="scale" class="sv-scale" data-testid="svScale"><div class="sv-scale-bar" :style="{ width: scale.px + 'px' }" /><span>{{ scale.label }}</span></div>

        <div v-if="!ready" class="sv-state" data-testid="svState">
          <q-spinner v-if="loadingState" size="32px" color="grey-5" />
          <div v-else-if="processing"><q-spinner size="28px" color="grey-5" class="q-mr-sm" />{{ $tr('Зображення готується до перегляду') }}</div>
          <div v-else-if="d && d.image && d.image.status === 'UNSUPPORTED'">{{ $tr('Формат файлу не підтримується переглядачем') }}<div class="q-mt-sm"><q-btn flat dense no-caps color="primary" icon="download" :label="$tr('Завантажити оригінал')" @click="downloadOriginal" /></div></div>
          <div v-else-if="d && d.image && d.image.status === 'FAILED'">{{ d.image.error || $tr('Зображення не вдалося підготувати') }}</div>
          <div v-else-if="d">{{ $tr('Зображення скельця не завантажено') }}</div>
        </div>
      </div>

      <div class="sv-side" data-testid="svSide">
        <div v-if="d" class="sv-block">
          <div class="text-weight-bold q-mb-xs">{{ $tr('Скельце {0}', [d.code]) }}</div>
          <table class="sv-meta">
            <tr><td>{{ $tr('Справа') }}</td><td>{{ d.caseNo || '—' }}</td></tr>
            <tr><td>{{ $tr('Блок') }}</td><td>{{ d.blockCode || '—' }}</td></tr>
            <tr><td>{{ $tr('Фарбування') }}</td><td>{{ d.stainMethod }}<span v-if="d.marker"> · {{ d.marker }}</span></td></tr>
            <tr><td>{{ $tr('Збільшення') }}</td><td>{{ d.magnification ? d.magnification + '×' : '—' }}</td></tr>
            <tr><td>{{ $tr('Мкм/піксель') }}</td><td>{{ mpp ? fmt(mpp, 4) : '—' }}</td></tr>
            <tr v-if="d.image && d.image.width"><td>{{ $tr('Розмір') }}</td><td>{{ d.image.width }} × {{ d.image.height }}</td></tr>
          </table>
          <q-btn v-if="canMeta && d.image" flat dense no-caps size="sm" color="primary" icon="tune" :label="$tr('Калібрування')" data-testid="svMetaBtn" @click="openMeta" />
        </div>

        <div v-if="ready" class="sv-block">
          <div class="text-weight-bold q-mb-xs">{{ $tr('Анотації') }}</div>
          <div v-if="!annotations.length" class="text-caption text-grey-6">{{ $tr('Анотацій немає') }}</div>
          <q-list dense separator data-testid="svAnnotations">
            <q-item v-for="a in annotations" :key="a.id" clickable :active="a.id === selected" active-class="sv-active" :data-testid="`svAnn-${a.kind}`" @click="select(a.id, true)">
              <q-item-section avatar style="min-width: 28px"><q-icon :name="kindIcon(a.kind)" :style="{ color: a.color || defaultColor }" size="18px" /></q-item-section>
              <q-item-section>
                <q-item-label lines="2">{{ a.label || kindLabel(a.kind) }}</q-item-label>
                <q-item-label caption>{{ measure(a) }}<span v-if="measure(a)"> · </span>{{ a.authorName }}</q-item-label>
              </q-item-section>
              <q-item-section v-if="canAnnotate && mine(a)" side class="row no-wrap">
                <q-btn flat dense round size="sm" icon="edit" @click.stop="editLabel(a)" />
                <q-btn flat dense round size="sm" icon="delete_outline" color="negative" :data-testid="`svAnnDelete-${a.kind}`" @click.stop="removeAnnotation(a)" />
              </q-item-section>
            </q-item>
          </q-list>
        </div>

        <div v-if="ready && snapshots.length" class="sv-block">
          <div class="text-weight-bold q-mb-xs">{{ $tr('Знімки') }}</div>
          <q-list dense separator data-testid="svSnapshots">
            <q-item v-for="s in snapshots" :key="s.id" clickable @click="openSnapshot(s)">
              <q-item-section avatar style="min-width: 28px"><q-icon name="image" size="18px" color="grey-7" /></q-item-section>
              <q-item-section><q-item-label>{{ s.fileName }}</q-item-label><q-item-label caption>{{ s.createdOn | datetime }}</q-item-label></q-item-section>
              <q-item-section v-if="canAnnotate" side><q-btn flat dense round size="sm" icon="delete_outline" color="negative" @click.stop="removeSnapshot(s)" /></q-item-section>
            </q-item>
          </q-list>
        </div>
      </div>
    </div>

    <q-dialog v-model="labelOpen" persistent>
      <q-card style="min-width: 360px">
        <q-card-section class="q-gutter-sm">
          <q-input v-model="labelText" dense outlined autofocus :label="labelRequired ? $tr('Текст позначки *') : $tr('Підпис')" maxlength="512" data-testid="svLabel" @keyup.enter="labelOk" />
        </q-card-section>
        <q-card-actions align="right">
          <q-btn flat :label="$tr('Скасувати')" @click="labelCancel" />
          <q-btn unelevated color="primary" :label="$tr('Зберегти')" :disable="labelRequired && !labelText.trim()" data-testid="svLabelOk" @click="labelOk" />
        </q-card-actions>
      </q-card>
    </q-dialog>

    <q-dialog v-model="metaOpen">
      <q-card style="min-width: 360px" data-testid="svMetaDialog">
        <q-card-section class="text-h6">{{ $tr('Калібрування') }}</q-card-section>
        <q-card-section class="q-gutter-sm">
          <q-input v-model.number="meta.magnification" dense outlined type="number" min="1" max="200" :label="$tr('Збільшення, ×')" />
          <q-input v-model.number="meta.mpp" dense outlined type="number" step="0.0001" min="0" :label="$tr('Мкм/піксель')" data-testid="svMpp" />
        </q-card-section>
        <q-card-actions align="right">
          <q-btn flat :label="$tr('Скасувати')" v-close-popup />
          <q-btn unelevated color="primary" :label="$tr('Зберегти')" data-testid="svMetaSave" @click="saveMeta" />
        </q-card-actions>
      </q-card>
    </q-dialog>
  </div>
</template>

<script>
// deep-zoom переглядач тайлової піраміди (тайли DZI з API ЛІС)
import OpenSeadragon from 'openseadragon';
import { tr as _tr } from '@/i18n';
import apiMixin from '../../../mixins/apiMixin';
import { getAccessToken } from '../../../services/http';
import { acceptLanguage } from '../../../i18n';
import { getOperationAccessLevel } from '../../../services/securityService';

const KINDS = {
  PAN: 'pan', POINT: 'POINT', RECT: 'RECT', POLYGON: 'POLYGON', RULER: 'RULER', TEXT: 'TEXT'
};

export default {
  name: 'SlideViewerPage',
  mixins: [apiMixin],
  props: { id: { type: String, required: true } },
  data () {
    return {
      d: null, caseSlides: [], slideSel: null, annotations: [], snapshots: [],
      loadingState: true, tool: KINDS.PAN, color: '#e53935', defaultColor: '#e53935', selected: null,
      tick: 0, draft: null, cursor: null, isFull: false, shooting: false,
      labelOpen: false, labelText: '', labelRequired: false, labelResolve: null,
      metaOpen: false, meta: { magnification: null, mpp: null }
    };
  },
  computed: {
    rights () { return this.$store.state.context.rights; },
    me () { return this.$store.state.context.employeeId; },
    canAnnotate () { return getOperationAccessLevel(this.rights, 'PathologyReportSave') > 0; },
    canMeta () { return getOperationAccessLevel(this.rights, 'PathologyWsiAttach') > 0; },
    ready () { return !!(this.d && this.d.image && this.d.image.status === 'READY'); },
    processing () { return !!(this.d && this.d.image && this.d.image.status === 'PROCESSING'); },
    drawing () { return this.tool !== KINDS.PAN; },
    mpp () { return this.d && this.d.image ? this.d.image.mppX : null; },
    crumbs () {
      const c = [{ label: _tr('Патоморфологія') }];
      if (this.d) c.push({ label: this.d.caseNo || _tr('Справа'), to: { name: 'lab-path-case', params: { id: this.d.caseId } } }, { label: this.d.code });
      return c;
    },
    slideOptions () { return this.caseSlides.map(s => ({ label: `${s.code} · ${s.stainMethod}`, value: s.id })); },
    toolOptions () {
      const all = [
        { value: KINDS.PAN, icon: 'pan_tool', slot: 't0', tip: _tr('Переміщення') },
        { value: KINDS.POINT, icon: 'place', slot: 't1', tip: _tr('Точка') },
        { value: KINDS.RECT, icon: 'crop_square', slot: 't2', tip: _tr('Прямокутник') },
        { value: KINDS.POLYGON, icon: 'change_history', slot: 't3', tip: _tr('Полігон') },
        { value: KINDS.RULER, icon: 'straighten', slot: 't4', tip: _tr('Лінійка') },
        { value: KINDS.TEXT, icon: 'title', slot: 't5', tip: _tr('Текстова позначка') }
      ];
      return this.canAnnotate ? all : all.slice(0, 1);
    },
    shapes () {
      // eslint-disable-next-line no-unused-expressions
      this.tick;
      if (!this.viewer || !this.ready) return [];
      return this.annotations.map(a => this.toShape(a.kind, a.points, a.color || this.defaultColor, this.caption(a), a.id)).filter(Boolean);
    },
    draftShape () {
      // eslint-disable-next-line no-unused-expressions
      this.tick;
      if (!this.draft || !this.viewer) return null;
      const pts = this.draft.points.concat(this.cursor && this.draft.kind !== KINDS.RECT && this.draft.kind !== KINDS.RULER ? [this.cursor] : []);
      const s = this.toShape(this.draft.kind, pts, this.color, this.draft.kind === KINDS.RULER && pts.length === 2 ? this.lengthLabel(pts) : '', 'draft');
      if (!s) return null;
      return { ...s, closed: this.draft.kind === KINDS.RECT, svg: s.svg || (s.p || []).map(q => q.join(',')).join(' ') };
    },
    scale () {
      // eslint-disable-next-line no-unused-expressions
      this.tick;
      if (!this.viewer || !this.ready || !this.mpp) return null;
      const zoom = this.imageZoom();
      if (!zoom) return null;
      const umPerPx = this.mpp / zoom;
      const target = umPerPx * 120;
      const pow = Math.pow(10, Math.floor(Math.log10(target)));
      const nice = [1, 2, 5, 10].map(m => m * pow).filter(v => v <= target).pop() || pow;
      return { px: Math.round(nice / umPerPx), label: nice >= 1000 ? `${this.fmt(nice / 1000, 2)} мм` : `${this.fmt(nice, 2)} мкм` };
    },
    zoomLabel () {
      // eslint-disable-next-line no-unused-expressions
      this.tick;
      const z = this.imageZoom();
      if (!z) return '';
      const mag = this.d && this.d.magnification;
      return mag ? `${this.fmt(mag * z, 1)}×` : `${this.fmt(z * 100, 0)}%`;
    }
  },
  watch: {
    id: { immediate: true, handler () { this.load(); } },
    tool (t) {
      this.draft = null; this.cursor = null;
      if (this.viewer) this.viewer.setMouseNavEnabled(t === KINDS.PAN);
    }
  },
  created () { this.viewer = null; this.poll = null; this.token = null; },
  mounted () {
    document.addEventListener('fullscreenchange', this.onFullChange);
    window.addEventListener('keydown', this.onKey);
  },
  beforeDestroy () {
    document.removeEventListener('fullscreenchange', this.onFullChange);
    window.removeEventListener('keydown', this.onKey);
    this.destroyViewer();
    clearTimeout(this.poll);
  },
  methods: {
    mine (a) { return !!(a.authorId && this.me && String(a.authorId).toLowerCase() === String(this.me).toLowerCase()); },
    fmt (v, digits) { return Number(v).toLocaleString('uk-UA', { maximumFractionDigits: digits }); },
    kindIcon (k) { return { POINT: 'place', RECT: 'crop_square', POLYGON: 'change_history', RULER: 'straighten', TEXT: 'title' }[k] || 'place'; },
    kindLabel (k) { return { POINT: _tr('Точка'), RECT: _tr('Прямокутник'), POLYGON: _tr('Полігон'), RULER: _tr('Лінійка'), TEXT: _tr('Текстова позначка') }[k] || k; },
    um (v) { return v >= 1000 ? `${this.fmt(v / 1000, 2)} мм` : `${this.fmt(v, 1)} мкм`; },
    um2 (v) { return v >= 1e6 ? `${this.fmt(v / 1e6, 3)} мм²` : `${this.fmt(v, 0)} мкм²`; },
    measure (a) {
      if (a.kind === 'RULER' && a.lengthUm != null) return this.um(a.lengthUm);
      if ((a.kind === 'RECT' || a.kind === 'POLYGON') && a.areaUm2 != null) return this.um2(a.areaUm2);
      return '';
    },
    caption (a) {
      if (a.kind === 'RULER') return [a.label, a.lengthUm != null ? this.um(a.lengthUm) : null].filter(Boolean).join(' · ');
      return a.label || '';
    },
    lengthLabel (pts) {
      if (!this.mpp || pts.length < 2) return '';
      const dx = pts[1][0] - pts[0][0]; const dy = pts[1][1] - pts[0][1];
      return this.um(Math.sqrt(dx * dx + dy * dy) * this.mpp);
    },
    async load () {
      this.loadingState = true; this.selected = null; this.tool = KINDS.PAN;
      clearTimeout(this.poll);
      this.destroyViewer();
      this.d = await this.callApi(() => this.$api.pathSlideViewer(this.id), { silent: true });
      this.loadingState = false;
      if (!this.d) return;
      this.slideSel = this.d.slideId;
      this.loadCaseSlides();
      if (this.processing) { this.poll = setTimeout(() => this.refreshState(), 3000); return; }
      if (this.ready) {
        this.$nextTick(() => this.createViewer());
        await Promise.all([this.loadAnnotations(), this.loadSnapshots()]);
      }
    },
    async refreshState () {
      const d = await this.callApi(() => this.$api.pathSlideViewer(this.id), { silent: true, loading: false });
      if (!d) return;
      this.d = d;
      if (this.processing) { this.poll = setTimeout(() => this.refreshState(), 3000); return; }
      if (this.ready) { this.$nextTick(() => this.createViewer()); await Promise.all([this.loadAnnotations(), this.loadSnapshots()]); }
    },
    async loadCaseSlides () {
      const c = await this.callApi(() => this.$api.pathCase(this.d.caseId), { silent: true, loading: false });
      if (!c || !c.objects) return;
      this.caseSlides = c.objects.flatMap(o => o.blocks.flatMap(b => b.slides)).filter(s => s.wsiImageId);
    },
    async loadAnnotations () { this.annotations = (await this.callApi(() => this.$api.pathSlideAnnotations(this.id), { silent: true, loading: false })) || []; },
    async loadSnapshots () { this.snapshots = (await this.callApi(() => this.$api.pathSlideSnapshots(this.id), { silent: true, loading: false })) || []; },
    goSlide (id) { if (id && id !== this.id) this.$router.replace({ name: 'lab-path-slide-viewer', params: { id } }); },
    toCase () { if (this.d) this.$router.push({ name: 'lab-path-case', params: { id: this.d.caseId } }); },
    headers () {
      const t = getAccessToken();
      const h = { 'Accept-Language': acceptLanguage() };
      if (t) h.Authorization = `Bearer ${t}`;
      return h;
    },

    // ---------------------------------------------------------------- deep-zoom переглядач
    createViewer () {
      if (this.viewer || !this.$refs.osd || !this.ready) return;
      const img = this.d.image;
      const slideId = this.d.slideId;
      const v = img.id.slice(0, 8);
      this.token = getAccessToken();
      this.viewer = OpenSeadragon({
        element: this.$refs.osd,
        drawer: 'canvas',
        showNavigationControl: false,
        showNavigator: true,
        navigatorPosition: 'BOTTOM_RIGHT',
        navigatorSizeRatio: 0.18,
        navigatorAutoFade: false,
        navigatorRotate: true,
        loadTilesWithAjax: true,
        ajaxHeaders: this.headers(),
        visibilityRatio: 0.3,
        maxZoomPixelRatio: 2,
        minZoomImageRatio: 0.5,
        animationTime: 0.5,
        gestureSettingsMouse: { clickToZoom: false, dblClickToZoom: true },
        tileSources: {
          width: img.width,
          height: img.height,
          tileSize: img.tileSize,
          tileOverlap: img.overlap,
          getTileUrl: (level, x, y) => this.$api.pathSlideTileUrl(slideId, level, x, y, v)
        }
      });
      const redraw = () => { this.tick++; };
      ['animation', 'update-viewport', 'resize', 'rotate', 'open'].forEach(e => this.viewer.addHandler(e, redraw));
      this.viewer.addHandler('tile-load-failed', () => this.renewToken());
    },
    renewToken () {
      const t = getAccessToken();
      if (this.viewer && t && t !== this.token) { this.token = t; this.viewer.setAjaxHeaders(this.headers(), true); }
    },
    destroyViewer () {
      if (this.viewer) { this.viewer.destroy(); this.viewer = null; }
      this.annotations = []; this.snapshots = []; this.draft = null;
    },
    imageZoom () {
      if (!this.viewer || !this.viewer.world.getItemCount()) return null;
      return this.viewer.viewport.viewportToImageZoom(this.viewer.viewport.getZoom(true));
    },
    toScreen (p) {
      const s = this.viewer.viewport.imageToViewerElementCoordinates(new OpenSeadragon.Point(p[0], p[1]));
      return [Math.round(s.x * 10) / 10, Math.round(s.y * 10) / 10];
    },
    toImage (x, y) {
      const p = this.viewer.viewport.viewerElementToImageCoordinates(new OpenSeadragon.Point(x, y));
      const w = this.d.image.width; const h = this.d.image.height;
      return [Math.min(w, Math.max(0, Math.round(p.x * 100) / 100)), Math.min(h, Math.max(0, Math.round(p.y * 100) / 100))];
    },
    toShape (kind, points, color, caption, id) {
      if (!points || !points.length) return null;
      let pts = points;
      if (kind === KINDS.RECT) {
        if (points.length < 2) return null;
        const [a, b] = points;
        pts = [[a[0], a[1]], [b[0], a[1]], [b[0], b[1]], [a[0], b[1]]];
      }
      const p = pts.map(q => this.toScreen(q));
      const top = p.reduce((m, q) => (q[1] < m[1] ? q : m), p[0]);
      return { id, kind, color, caption, p, svg: p.map(q => q.join(',')).join(' '), tx: top[0] + 8, ty: top[1] - 8 };
    },
    rotate (deg) { if (this.viewer) this.viewer.viewport.setRotation((this.viewer.viewport.getRotation() + deg + 360) % 360); },
    home () { if (this.viewer) this.viewer.viewport.goHome(); },
    toggleFull () {
      const el = this.$refs.stage;
      if (!document.fullscreenElement) { if (el.requestFullscreen) el.requestFullscreen(); } else if (document.exitFullscreen) document.exitFullscreen();
    },
    onFullChange () { this.isFull = document.fullscreenElement === this.$refs.stage; this.$nextTick(() => { this.tick++; }); },
    onKey (e) {
      if (e.key === 'Escape' && this.draft) { this.draft = null; this.cursor = null; }
      if (e.key === 'Enter' && this.draft && this.draft.kind === KINDS.POLYGON) this.finishPolygon();
    },
    select (id, fit) {
      this.selected = id;
      if (!fit || !this.viewer) return;
      const a = this.annotations.find(x => x.id === id);
      if (!a) return;
      const xs = a.points.map(p => p[0]); const ys = a.points.map(p => p[1]);
      const pad = Math.max(200, (Math.max(...xs) - Math.min(...xs)) * 0.3, (Math.max(...ys) - Math.min(...ys)) * 0.3);
      const r = this.viewer.viewport.imageToViewportRectangle(Math.min(...xs) - pad, Math.min(...ys) - pad, Math.max(...xs) - Math.min(...xs) + 2 * pad, Math.max(...ys) - Math.min(...ys) + 2 * pad);
      this.viewer.viewport.fitBounds(r);
    },

    // ---------------------------------------------------------------- малювання анотацій
    local (e) { const r = this.$refs.svg.getBoundingClientRect(); return [e.clientX - r.left, e.clientY - r.top]; },
    onWheel (e) {
      if (!this.viewer) return;
      const [x, y] = this.local(e);
      const at = this.viewer.viewport.viewerElementToViewportCoordinates(new OpenSeadragon.Point(x, y));
      this.viewer.viewport.zoomBy(e.deltaY < 0 ? 1.2 : 1 / 1.2, at);
    },
    onDown (e) {
      if (!this.drawing || e.button !== 0) return;
      const p = this.toImage(...this.local(e));
      if (this.tool === KINDS.RECT || this.tool === KINDS.RULER) this.draft = { kind: this.tool, points: [p, p] };
    },
    onMove (e) {
      if (!this.drawing) return;
      const p = this.toImage(...this.local(e));
      if (this.draft && (this.draft.kind === KINDS.RECT || this.draft.kind === KINDS.RULER)) this.draft.points.splice(1, 1, p);
      else this.cursor = p;
    },
    async onUp (e) {
      if (!this.drawing || e.button !== 0) return;
      const p = this.toImage(...this.local(e));
      if (this.tool === KINDS.POINT) return this.create(KINDS.POINT, [p], false);
      if (this.tool === KINDS.TEXT) return this.create(KINDS.TEXT, [p], true);
      if (this.tool === KINDS.POLYGON) {
        if (!this.draft) { this.draft = { kind: KINDS.POLYGON, points: [p] }; return; }
        const first = this.toScreen(this.draft.points[0]); const [x, y] = this.local(e);
        if (this.draft.points.length >= 3 && Math.hypot(first[0] - x, first[1] - y) < 10) return this.finishPolygon();
        this.draft.points.push(p);
        return;
      }
      if (this.draft && (this.tool === KINDS.RECT || this.tool === KINDS.RULER)) {
        const [a, b] = this.draft.points;
        const sa = this.toScreen(a); const sb = this.toScreen(b);
        const kind = this.draft.kind;
        this.draft = null;
        if (Math.hypot(sa[0] - sb[0], sa[1] - sb[1]) < 4) return;
        return this.create(kind, [a, b], false);
      }
    },
    onDbl () { if (this.draft && this.draft.kind === KINDS.POLYGON) this.finishPolygon(); },
    finishPolygon () {
      const pts = this.draft.points.filter((q, i, arr) => i === 0 || q[0] !== arr[i - 1][0] || q[1] !== arr[i - 1][1]);
      this.draft = null; this.cursor = null;
      if (pts.length >= 3) this.create(KINDS.POLYGON, pts, false);
    },
    askLabel (initial, required) {
      this.labelText = initial || ''; this.labelRequired = required; this.labelOpen = true;
      return new Promise(resolve => { this.labelResolve = resolve; });
    },
    labelOk () { if (this.labelRequired && !this.labelText.trim()) return; this.labelOpen = false; this.labelResolve(this.labelText.trim()); },
    labelCancel () { this.labelOpen = false; this.labelResolve(null); },
    async create (kind, points, needLabel) {
      let label = null;
      if (needLabel || kind === KINDS.POINT || kind === KINDS.RECT || kind === KINDS.POLYGON) {
        label = await this.askLabel('', needLabel);
        if (label === null) return;
      }
      const a = await this.callApi(() => this.$api.pathSlideAnnotationAdd(this.id, { kind, points, label: label || null, color: this.color }), { loading: false });
      if (a) { this.annotations.push(a); this.selected = a.id; }
    },
    async editLabel (a) {
      const label = await this.askLabel(a.label, a.kind === KINDS.TEXT);
      if (label === null) return;
      const r = await this.callApi(() => this.$api.pathSlideAnnotationUpdate(a.id, { label }), { loading: false });
      if (r) this.annotations.splice(this.annotations.indexOf(a), 1, r);
    },
    removeAnnotation (a) {
      this.$q.dialog({ title: _tr('Видалити анотацію?'), cancel: { label: _tr('Скасувати'), flat: true }, ok: { label: _tr('Видалити'), color: 'negative' }, persistent: true })
        .onOk(async () => { if (await this.callApi(() => this.$api.pathSlideAnnotationDelete(a.id), { loading: false })) this.annotations = this.annotations.filter(x => x.id !== a.id); });
    },

    // ---------------------------------------------------------------- калібрування
    openMeta () { this.meta = { magnification: this.d.magnification || null, mpp: this.mpp || null }; this.metaOpen = true; },
    async saveMeta () {
      const body = { magnification: this.meta.magnification || null, mppX: this.meta.mpp || null, mppY: this.meta.mpp || null };
      const d = await this.callApi(() => this.$api.pathSlideMeta(this.id, body), { success: _tr('Збережено') });
      if (d) { this.d = d; this.metaOpen = false; await this.loadAnnotations(); this.tick++; }
    },

    // ---------------------------------------------------------------- знімок поля зору
    drawOverlay (ctx, k) {
      ctx.lineWidth = 2 * k; ctx.font = `${13 * k}px sans-serif`;
      this.shapes.forEach(s => {
        ctx.strokeStyle = s.color; ctx.fillStyle = s.color;
        const p = s.p.map(q => [q[0] * k, q[1] * k]);
        ctx.beginPath();
        if (s.kind === 'POINT') ctx.arc(p[0][0], p[0][1], 6 * k, 0, 2 * Math.PI);
        else if (s.kind === 'TEXT') { ctx.arc(p[0][0], p[0][1], 2.5 * k, 0, 2 * Math.PI); ctx.fill(); }
        else { p.forEach((q, i) => (i ? ctx.lineTo(q[0], q[1]) : ctx.moveTo(q[0], q[1]))); if (s.kind !== 'RULER') ctx.closePath(); }
        ctx.stroke();
        if (s.caption) { ctx.lineWidth = 3 * k; ctx.strokeStyle = 'rgba(255,255,255,.85)'; ctx.strokeText(s.caption, s.tx * k, s.ty * k); ctx.fillText(s.caption, s.tx * k, s.ty * k); ctx.lineWidth = 2 * k; }
      });
      if (this.scale) {
        const x = 16 * k; const y = ctx.canvas.height - 24 * k;
        ctx.fillStyle = 'rgba(255,255,255,.85)'; ctx.fillRect(x - 6 * k, y - 18 * k, this.scale.px * k + 90 * k, 28 * k);
        ctx.fillStyle = '#212121'; ctx.fillRect(x, y, this.scale.px * k, 4 * k);
        ctx.fillText(this.scale.label, x + this.scale.px * k + 8 * k, y + 5 * k);
      }
    },
    async snapshot () {
      if (!this.viewer || !this.viewer.drawer || !this.viewer.drawer.canvas) return;
      this.shooting = true;
      try {
        const src = this.viewer.drawer.canvas;
        const out = document.createElement('canvas');
        out.width = src.width; out.height = src.height;
        const ctx = out.getContext('2d');
        ctx.fillStyle = '#ffffff'; ctx.fillRect(0, 0, out.width, out.height);
        ctx.drawImage(src, 0, 0);
        this.drawOverlay(ctx, src.width / this.$refs.osd.clientWidth);
        const blob = await new Promise(resolve => out.toBlob(resolve, 'image/png'));
        const s = await this.callApi(() => this.$api.pathSlideSnapshotAdd(this.id, blob, `${this.d.code}.png`), { success: _tr('Знімок збережено'), loading: false });
        if (s) this.snapshots.push(s);
      } finally { this.shooting = false; }
    },
    openSnapshot (s) { this.$openApiFile(this.$api.pathSnapshotUrl(s.id)); },
    removeSnapshot (s) {
      this.$q.dialog({ title: _tr('Видалити знімок?'), cancel: { label: _tr('Скасувати'), flat: true }, ok: { label: _tr('Видалити'), color: 'negative' }, persistent: true })
        .onOk(async () => { if (await this.callApi(() => this.$api.pathSnapshotDelete(s.id), { loading: false })) this.snapshots = this.snapshots.filter(x => x.id !== s.id); });
    },
    downloadOriginal () { this.$openApiFile(this.$api.pathWsiImageUrl(this.d.slideId), { download: true }); }
  }
};
</script>

<style scoped>
.sv-body { display: flex; gap: 12px; height: calc(100vh - 150px); min-height: 480px; }
.sv-stage { position: relative; flex: 1 1 auto; min-width: 0; background: #f5f5f5; border: 1px solid #e0e0e0; border-radius: 6px; overflow: hidden; }
.sv-stage.sv-full { border-radius: 0; border: 0; background: #fff; }
.sv-osd { position: absolute; inset: 0; }
.sv-svg { position: absolute; inset: 0; width: 100%; height: 100%; pointer-events: none; }
.sv-svg g { pointer-events: visiblePainted; cursor: pointer; }
.sv-svg.sv-drawing { pointer-events: all; cursor: crosshair; }
.sv-svg polygon, .sv-svg polyline, .sv-svg line, .sv-svg circle { stroke-width: 2; vector-effect: non-scaling-stroke; }
.sv-svg .sv-sel polygon, .sv-svg .sv-sel line, .sv-svg .sv-sel circle { stroke-width: 3.5; }
.sv-draft polyline, .sv-draft polygon { stroke-dasharray: 6 4; }
.sv-caption { font-size: 13px; paint-order: stroke; stroke: rgba(255, 255, 255, .85); stroke-width: 3px; }
.sv-toolbar { position: absolute; top: 10px; left: 10px; display: flex; align-items: center; gap: 2px; background: rgba(255, 255, 255, .95); border-radius: 6px; padding: 3px 6px; box-shadow: 0 1px 4px rgba(0, 0, 0, .15); }
.sv-color { width: 26px; height: 24px; border: 0; padding: 0; margin-left: 6px; background: none; cursor: pointer; }
.sv-zoom { position: absolute; top: 12px; right: 12px; background: rgba(255, 255, 255, .9); border-radius: 4px; padding: 2px 8px; font-size: 12px; }
.sv-scale { position: absolute; left: 14px; bottom: 14px; display: flex; align-items: center; gap: 8px; background: rgba(255, 255, 255, .9); border-radius: 4px; padding: 4px 8px; font-size: 12px; }
.sv-scale-bar { height: 4px; background: #212121; }
.sv-state { position: absolute; inset: 0; display: flex; align-items: center; justify-content: center; text-align: center; color: #757575; }
.sv-side { flex: 0 0 300px; overflow-y: auto; }
.sv-block { background: #fff; border: 1px solid #e0e0e0; border-radius: 6px; padding: 10px 12px; margin-bottom: 12px; }
.sv-meta { width: 100%; font-size: 13px; border-collapse: collapse; margin-bottom: 4px; }
.sv-meta td { padding: 2px 0; vertical-align: top; }
.sv-meta td:first-child { color: #757575; width: 45%; }
.sv-active { background: #e3f2fd; }
@media (max-width: 900px) {
  .sv-body { flex-direction: column; height: auto; }
  .sv-stage { height: 70vh; }
  .sv-side { flex: none; }
}
</style>
