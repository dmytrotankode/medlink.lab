<template>
  <div data-testid="pathologyCasesPage">
    <page-header :title="cito ? $tr('Термінові інтраопераційні') : cyto ? $tr('Журнал цитології') : $tr('Журнал справ ПГД')" :icon="cito ? 'fas fa-stopwatch' : cyto ? 'fas fa-microscope' : 'fas fa-folder-open'"
      :subtitle="cito ? $tr('Таймер від надходження, ціль {0} хв; результат повідомляється в операційну з підтвердженням отримувача', [target]) : ''"
      :breadcrumbs="[{ label: cyto ? $tr('Цитологія') : $tr('Патоморфологія') }, { label: cito ? $tr('Термінові') : cyto ? $tr('Журнал цитології') : $tr('Журнал справ') }]">
      <q-input v-if="!cito" v-model="q" dense outlined clearable debounce="300" :placeholder="$tr('№ справи, ПІБ, штрихкод')" style="min-width: 240px" class="q-mr-sm" data-testid="pathSearch">
        <template v-slot:prepend><q-icon name="search" /></template>
      </q-input>
      <q-select data-guide-id="pathjournal-source" v-if="!cito" v-model="src" dense outlined clearable emit-value map-options :options="sourceOptions" :label="$tr('Джерело')" style="min-width: 170px" class="q-mr-sm" />
      <q-btn data-guide-id="pathjournal-refresh" flat dense color="primary" icon="refresh" :label="$tr('Оновити')" :loading="loading" @click="load" />
    </page-header>
    <api-error-banner v-if="apiError && !apiOffline" :message="apiError" :retryable="apiErrorRetryable" @retry="load" @dismiss="apiError = null" />

    <div v-if="!cito" class="row q-col-gutter-sm q-mb-xs">
      <div v-for="t in tiles" :key="t.value" class="col-6 col-sm-4 col-md">
        <div data-guide-id="pathjournal-stage" class="medlink-card q-pa-sm cursor-pointer tile" :class="{ 'tile-active': stage === t.value }" :data-testid="`tile-${t.value}`" @click="stage = stage === t.value ? 'all' : t.value">
          <div class="text-caption text-grey-7">{{ t.label }}</div>
          <div class="text-h6" :class="t.cls">{{ t.count }}</div>
        </div>
      </div>
    </div>
    <div v-if="!cito && queues.length" class="row items-center q-gutter-xs q-mb-xs" data-testid="stageQueues" data-guide-id="pathjournal-queues">
      <span class="text-caption text-grey-7">{{ $tr('Черги етапів:') }}</span>
      <q-chip v-for="sq in queues" :key="sq.stage" dense square outline :color="sq.overdue ? 'negative' : 'primary'" :data-testid="`queue-${sq.stage}`">
        {{ sq.label }}: {{ sq.count }}<template v-if="sq.cito"> {{ $tr('· терміново {0}', [sq.cito]) }}</template><template v-if="sq.overdue"> {{ $tr('· прострочено {0}', [sq.overdue]) }}</template>
      </q-chip>
    </div>
    <div v-if="!cito" class="text-caption text-grey-7 q-mb-md">{{ $tr('Лічильники плиток — за весь період, пошук і джерело на них не впливають.') }}</div>

    <div v-if="cyto && an" class="row q-col-gutter-sm q-mb-md" data-testid="cytoAnalytics">
      <div v-for="a in analyticsTiles" :key="a.label" class="col-6 col-sm-4 col-md">
        <div class="medlink-card q-pa-sm"><div class="text-caption text-grey-7">{{ a.label }}</div><div class="text-subtitle1 text-weight-bold">{{ a.value }}</div></div>
      </div>
    </div>

    <div class="medlink-card">
      <q-table data-guide-id="pathjournal-table" :data="items" :columns="columns" row-key="id" flat dense :pagination="{ rowsPerPage: 50 }" :loading="loading" :no-data-label="$tr('Справ немає')" data-testid="pathCasesTable"
        @row-click="(e, r) => openCase(r)">
        <template v-slot:no-data>
          <div class="full-width row flex-center q-pa-md text-grey-7 q-gutter-sm" data-testid="noCases">
            <q-icon name="search_off" size="sm" />
            <q-spinner v-if="loading" color="primary" size="18px" />
            <span>{{ loading ? $tr('Завантаження…') : filtered ? $tr('За вибраними умовами справ немає') : $tr('Справ немає') }}</span>
            <q-btn v-if="filtered && !loading" flat dense color="primary" no-caps :label="$tr('Скинути фільтри')" data-testid="resetFilters" @click="resetFilters" />
          </div>
        </template>
        <template v-slot:body-cell-caseNo="p">
          <q-td :props="p">
            <b :class="p.row.overdue ? 'text-negative' : 'text-primary'">{{ p.row.caseNo }}</b>
            <q-badge v-if="p.row.cito" color="negative" :label="$tr('Терміново')" class="q-ml-xs" />
            <q-badge v-if="p.row.ihcInWork" color="purple-5" :label="$tr('ІГХ у роботі: {0}', [p.row.ihcInWork])" class="q-ml-xs" />
          </q-td>
        </template>
        <template v-slot:body-cell-source="p">
          <q-td :props="p">{{ p.row.sourceLabel }}<div v-if="deptShort(p.row)" class="text-caption text-grey-7 ellipsis" style="max-width: 260px">{{ deptShort(p.row) }}</div></q-td>
        </template>
        <template v-slot:body-cell-stage="p">
          <q-td :props="p">
            <div class="row items-center no-wrap">
              <div class="mini-progress q-mr-sm">
                <span v-for="i in (cyto ? 4 : 8)" :key="i" :class="stepClass(i - 1, p.row)"><q-tooltip>{{ segmentLabel(i - 1) }}</q-tooltip></span>
              </div>
              <span class="text-caption">{{ p.row.stageLabel }}</span>
            </div>
          </q-td>
        </template>
        <template v-slot:body-cell-sla="p">
          <q-td :props="p">
            <template v-if="p.row.stage === 'SIGNED'">
              <span class="text-positive">{{ $tr('підписано {0}', [_f('datetime')(p.row.signedAt)]) }}</span>
            </template>
            <template v-else-if="p.row.cito && p.row.citoMinutes !== null">
              <q-badge :color="p.row.citoMinutes > target ? 'negative' : 'orange-7'" :label="$tr('{0} хв від надходження', [p.row.citoMinutes])" data-testid="citoTimer" />
              <div v-if="p.row.citoNotifiedAt" class="text-caption text-positive" style="white-space: normal; min-width: 150px">{{ $tr('повідомлено в операційну {0}', [_f('datetime')(p.row.citoNotifiedAt)]) }}</div>
            </template>
            <span v-else :class="p.row.overdue ? 'text-negative text-weight-bold' : ''">{{ p.row.slaDueAt | datetime }}</span>
            <q-icon v-if="p.row.overdue && p.row.stage !== 'SIGNED'" name="timer_off" color="negative" class="q-ml-xs"><q-tooltip>{{ p.row.cito ? (p.row.citoNotifiedAt ? $tr('Повідомлено пізніше за ціль ({0} хв)', [target]) : $tr('Ціль {0} хв минула, результат ще не повідомлено', [target])) : $tr('Строк виконання минув') }}</q-tooltip></q-icon>
            <div class="text-caption text-grey-7">{{ $tr('прийнято {0}', [_f('datetime')(p.row.receivedAt)]) }}</div>
          </q-td>
        </template>
      </q-table>
    </div>
  </div>
</template>

<script>
import { tr as _tr } from '@/i18n';
import apiMixin from '../../../mixins/apiMixin';
import { getOperationAccessLevel } from '../../../services/securityService';

const KIND_SHORT = { CYTO: _tr('Цитологія'), BIOPSY: _tr('Біопсія діагностична'), CITO: _tr('Термінова інтраопераційна'), OPERATIVE: _tr('Операційний матеріал'), CONSULT: _tr('Консультація препаратів') };
const HISTO_SEGMENTS = [_tr('Прийнято'), _tr('Вирізка'), _tr('Декальцинація'), _tr('Проводка'), _tr('Заливка'), _tr('Мікротомія'), _tr('Фарбування'), _tr('Мікроскопія й опис')];
const CYTO_SEGMENTS = [_tr('Приготування'), _tr('Фарбування'), _tr('Скринінг і висновок'), _tr('Підписано')];
const hoursText = h => (h < 1 ? _tr('{0} хв', [Math.max(1, Math.round(h * 60))]) : _tr('{0} год', [String(h).replace('.', ',')]));

export default {
  name: 'PathologyCasesPage',
  mixins: [apiMixin],
  data () {
    return {
      data: {}, an: null, stage: 'all', src: null, q: '', target: 20, timer: null,
      sourceOptions: [{ label: _tr('Стаціонар'), value: 'INPATIENT' }, { label: _tr('Поліклініка'), value: 'POLYCLINIC' }, { label: _tr('Е-направлення ЄСОЗ'), value: 'EHEALTH' }, { label: _tr('Клініка-партнер'), value: 'PARTNER' }]
    };
  },
  computed: {
    columns () {
      const cyto = this.cyto;
      return [
        { name: 'caseNo', label: _tr('№ справи'), field: 'caseNo', align: 'left', sortable: true },
        { name: 'patient', label: _tr('Пацієнт'), field: 'patient', align: 'left', sortable: true },
        { name: 'kind', label: cyto ? _tr('Вид матеріалу') : _tr('Тип матеріалу'), field: r => (r.kind === 'CYTO' ? r.materialLabel || KIND_SHORT.CYTO : KIND_SHORT[r.kind] || r.kindLabel), align: 'left' },
        { name: 'source', label: _tr('Джерело'), field: 'sourceLabel', align: 'left', sortable: true },
        cyto ? { name: 'bs', label: _tr('Скельця'), field: 'slides', align: 'center' } : { name: 'bs', label: _tr('Блоки / скельця'), field: r => `${r.blocks} / ${r.slides}`, align: 'center' },
        { name: 'stage', label: _tr('Етап'), field: 'stageIndex', align: 'left', sortable: true, format: (v, r) => r.stageLabel },
        { name: 'sla', label: this.cito ? _tr('Від надходження') : _tr('Строк'), field: r => r.slaDueAt, align: 'left', sortable: true }
      ];
    },
    queues () { return ((this.data && this.data.queues) || []).filter(x => x.count > 0); },
    filtered () { return this.stage !== 'all' || !!this.src || !!(this.q && this.q.trim()); },
    cito () { return !!this.$route.meta.cito; },
    cyto () { return this.$route.meta.group === 'cyto'; },
    canAnalytics () { return getOperationAccessLevel(this.$store.state.context.rights, 'PathologyJournalRead') > 0; },
    analyticsTiles () {
      const a = this.an || {};
      return [
        { label: _tr('Непридатний матеріал'), value: `${a.unsatisfactory || 0} (${a.unsatisfactoryShare || 0}%)` },
        { label: _tr('Розбіжність скринінгу й лікаря'), value: `${a.mismatches || 0} з ${a.screened || 0} (${String(a.mismatchShare || 0).replace('.', ',')}%)` },
        { label: _tr('Час виконання, медіана'), value: a.tatMedianHours == null ? '—' : hoursText(a.tatMedianHours) }
      ];
    },
    items () { return this.data.items || []; },
    tiles () {
      const t = this.data.tiles || {};
      if (this.cyto) {
        return [
          { value: 'all', label: _tr('Усі справи'), count: this.data.total || 0 },
          { value: 'work', label: _tr('У роботі'), count: this.data.inWork || 0 },
          { value: 'overdue', label: _tr('Прострочені'), count: this.data.overdue || 0, cls: 'text-negative' },
          { value: 'GROSS', label: _tr('Приготування'), count: (t.RCV || 0) + (t.GROSS || 0) },
          { value: 'STAIN', label: _tr('Фарбування'), count: t.STAIN || 0 },
          { value: 'MICRO', label: _tr('Скринінг і висновок'), count: t.MICRO || 0 },
          { value: 'SIGNED', label: _tr('Підписано'), count: t.SIGNED || 0, cls: 'text-positive' }
        ];
      }
      return [
        { value: 'all', label: _tr('Усі справи'), count: this.data.total || 0 },
        { value: 'work', label: _tr('У роботі'), count: this.data.inWork || 0 },
        { value: 'cito', label: _tr('Терміново'), count: this.data.cito || 0, cls: 'text-negative' },
        { value: 'overdue', label: _tr('Прострочені'), count: this.data.overdue || 0, cls: 'text-negative' },
        { value: 'GROSS', label: _tr('Вирізка'), count: (t.RCV || 0) + (t.GROSS || 0) },
        { value: 'lab', label: _tr('Лаб. обробка'), count: this.data.lab || 0 },
        { value: 'MICRO', label: _tr('Мікроскопія й опис'), count: t.MICRO || 0 },
        { value: 'SIGNED', label: _tr('Підписано'), count: t.SIGNED || 0, cls: 'text-positive' }
      ];
    }
  },
  watch: {
    stage () { this.load(); },
    src () { this.load(); },
    q () { this.load(); },
    '$route.name' () { this.load(); }
  },
  created () {
    this.load();
    this.timer = setInterval(() => { if (this.cito) this.load(true); }, 30000);
  },
  beforeDestroy () { clearInterval(this.timer); },
  methods: {
    async load (silent) {
      const stage = this.cito ? 'cito' : this.stage === 'GROSS' ? 'all' : this.stage;
      const group = this.cito ? null : this.$route.meta.group || null;
      if (this.cyto && this.canAnalytics && silent !== true) this.an = await this.$api.pathCytoAnalytics().catch(() => null);
      const res = await this.callApi(() => this.$api.pathCases({ stage, src: this.src, q: this.q, group }), { silent: silent === true, loading: silent !== true });
      if (res) {
        if (this.stage === 'GROSS' && !this.cito) res.items = res.items.filter(i => i.stage === 'RCV' || i.stage === 'GROSS');
        this.data = res;
      }
    },
    stepClass (i, row) {
      const idx = this.cyto ? ({ RCV: 0, GROSS: 0, STAIN: 1, MICRO: 2, SIGNED: 3 }[row.stage] || 0) : row.stageIndex;
      return i < idx || row.stage === 'SIGNED' ? 'done' : i === idx ? 'cur' : '';
    },
    segmentLabel (i) { return (this.cyto ? CYTO_SEGMENTS : HISTO_SEGMENTS)[i] || ''; },
    deptShort (row) {
      return String(row.department || '').split('·').map(s => s.trim()).filter(s => s && s !== row.sourceLabel).join(' · ');
    },
    resetFilters () { this.stage = 'all'; this.src = null; this.q = ''; },
    openCase (r) { this.$router.push({ name: 'lab-path-case', params: { id: r.id } }); }
  }
};
</script>

<style scoped>
.tile { border: 1px solid transparent; transition: border-color .15s; }
.tile-active { border-color: var(--q-color-primary, #4274a7); border-width: 2px; background: #eef4fb; }
.mini-progress { display: inline-flex; gap: 2px; }
.mini-progress span { width: 9px; height: 6px; border-radius: 2px; background: #dde3ea; }
.mini-progress span.done { background: #4caf50; }
.mini-progress span.cur { background: #ff9800; }
</style>
