<template>
  <div data-testid="workByReferralsPage">
    <page-header :title="$tr('Робота за направленнями')" icon="fas fa-tasks" :subtitle="$tr('Черги аналізаторів, пацієнти й дослідження: що в черзі, в аналізі, з результатом, без обладнання')" :breadcrumbs="[{ label: $tr('Робота за направленнями') }]">
      <q-btn flat dense color="primary" icon="download" :label="$tr('Завантажити в Excel')" data-testid="wkExport" class="q-mr-sm" @click="$openApiFile(exportUrl)" />
      <q-btn flat dense color="primary" icon="refresh" :label="$tr('Оновити')" :loading="loading" @click="load" />
    </page-header>
    <api-error-banner v-if="apiError && !apiOffline" :message="apiError" @retry="load" />

    <div class="medlink-card q-pa-sm q-mb-sm row q-gutter-sm items-center">
      <q-select data-guide-id="work-f-source" v-model="f.source" dense outlined clearable emit-value map-options :options="sourceOptions" :label="$tr('Джерело')" style="min-width: 180px" />
      <q-input data-guide-id="work-f-dept" v-model="f.department" dense outlined clearable :label="$tr('Відділення')" :placeholder="$tr('Назва відділення')" style="min-width: 180px" />
      <q-input v-model="f.q" dense outlined clearable :label="$tr('№ направлення, штрихкод, пацієнт')" data-testid="wkSearch" style="min-width: 300px" @keyup.enter="load" />
      <q-toggle data-guide-id="work-f-pack" v-model="f.packagesOnly" :label="$tr('Лише пакети')" dense class="q-mr-sm" />
      <q-toggle data-guide-id="work-f-cito" v-model="citoOnly" :label="$tr('Лише термінові')" dense color="deep-orange-6" class="q-mr-sm" />
      <span class="text-caption text-grey-7">{{ $tr('Показати направлення:') }}</span>
      <q-btn-toggle v-model="f.status" data-testid="wkStatusToggle" dense unelevated toggle-color="primary" color="grey-2" text-color="grey-9" :options="[{ label: $tr('Активні'), value: 'active' }, { label: $tr('Усі'), value: 'all' }]" />
    </div>

    <q-tabs v-model="tab" dense align="left" active-color="primary" indicator-color="primary" class="text-grey-8 q-mb-sm">
      <q-tab name="analyzers" icon="fas fa-server" :label="$tr('Аналізатори')" data-testid="wkTabAnalyzers" />
      <q-tab name="patients" icon="people" :label="$tr('Пацієнти')" data-testid="wkTabPatients" />
      <q-tab name="services" icon="fas fa-vials" :label="$tr('Дослідження')" data-testid="wkTabServices" />
    </q-tabs>

    <div v-show="tab === 'analyzers'">
      <div class="row q-col-gutter-sm q-mb-sm">
        <div v-for="a in summary.analyzers || []" :key="a.id" class="col-6 col-sm-4 col-md-3 col-lg-2">
          <q-card data-guide-id="work-tile" flat bordered class="cursor-pointer an-tile" :class="{ 'an-tile--active': analyzerId === a.id, 'an-tile--bad': a.longOffline }" @click="openAnalyzer(a.id)">
            <q-card-section class="q-pa-sm">
              <div class="text-weight-bold ellipsis">{{ a.name }}</div>
              <div class="text-caption text-grey-7 ellipsis">{{ a.location }}</div>
              <div class="row q-gutter-xs q-mt-xs">
                <q-badge color="grey-7" :label="$tr('У черзі: {0}', [a.queue])" />
                <q-badge v-if="a.inAnalysis" color="primary" :label="$tr('В аналізі: {0}', [a.inAnalysis])" />
                <q-badge v-if="a.results" color="teal-6" :label="$tr('Очікує верифікації: {0}', [a.results])" />
                <q-badge v-if="a.cito" color="deep-orange-6" :label="$tr('Термінових: {0}', [a.cito])" />
              </div>
              <div v-if="a.longOffline" class="text-caption text-negative q-mt-xs"><q-icon name="wifi_off" /> {{ $tr('Немає зв’язку') }}</div>
              <div v-if="a.lockouts.length" class="text-caption text-negative"><q-icon name="lock" /> {{ $tr('Заблоковано: {0}', [lockoutText(a)]) }}</div>
            </q-card-section>
          </q-card>
        </div>
        <div class="col-6 col-sm-4 col-md-3 col-lg-2">
          <q-card data-guide-id="work-tile" flat bordered class="cursor-pointer an-tile an-tile--none" data-testid="wkTileNoEquipment" :class="{ 'an-tile--active': analyzerId === 'none' }" @click="openAnalyzer('none')">
            <q-card-section class="q-pa-sm">
              <div class="text-weight-bold">{{ $tr('Без аналізатора') }}</div>
              <div class="text-caption text-grey-7">{{ $tr('зовнішня лабораторія / вручну / відхилено') }}</div>
              <q-badge class="q-mt-xs" :color="summary.noEquipment ? 'negative' : 'grey-5'" :label="String(summary.noEquipment || 0)"><q-tooltip>{{ $tr('Показники, для яких немає аналізатора') }}</q-tooltip></q-badge>
            </q-card-section>
          </q-card>
        </div>
      </div>
      <div v-if="analyzerView" class="medlink-card">
        <div class="q-pa-sm row items-center">
          <div class="text-subtitle1 text-weight-bold">{{ analyzerView.analyzer }}</div>
          <span class="text-caption text-grey-7 q-ml-sm">{{ $tr('{0} · позицій {1}', [analyzerView.location, analyzerView.total]) }}</span>
          <q-space />
          <q-btn v-if="currentTile && currentTile.longOffline && analyzerView.total > 0" outline dense color="negative" icon="alt_route" :label="$tr('Переназначити чергу')" data-testid="wkReroute" @click="reroute" />
          <q-btn v-if="analyzerId && analyzerId !== 'none' && analyzerView.total > 0" outline dense color="primary" icon="swap_horiz" class="q-ml-sm" :label="$tr('Перенести чергу…')" data-testid="wkMoveQueue" @click="openMove" />
        </div>
        <q-table data-guide-id="work-an-table" :data="analyzerView.items" :columns="rowColumns" row-key="orderTestId" dense flat :pagination="{ rowsPerPage: 50 }" :no-data-label="$tr('У черзі нічого немає')"
          :selection="analyzerId && analyzerId !== 'none' ? 'multiple' : 'none'" :selected.sync="selectedRows">
          <template v-slot:body-cell-order="props">
            <q-td :props="props"><router-link :to="{ name: 'lab-order-card', params: { id: props.row.orderId } }" class="text-primary">{{ props.row.orderNumber }}</router-link> <q-badge v-if="props.row.isCito" color="deep-orange-6" :label="$tr('Терміново')" /></q-td>
          </template>
          <template v-slot:body-cell-view="props">
            <q-td :props="props"><q-badge :color="viewColor(props.row.view)" :label="props.row.viewLabel" /> <q-icon v-if="props.row.manual" name="pan_tool" color="orange-8" size="14px"><q-tooltip>{{ $tr('Змінено вручну') }}</q-tooltip></q-icon></q-td>
          </template>
        </q-table>
      </div>
    </div>

    <q-dialog v-model="moveOpen" no-backdrop-dismiss>
      <q-card style="min-width: 460px; max-width: 96vw" data-testid="wkMoveDialog">
        <q-card-section class="row items-center bg-primary text-white q-py-sm"><q-icon name="swap_horiz" class="q-mr-sm" /><div class="text-subtitle1 text-weight-bold">{{ $tr('Перенести чергу') }} · {{ analyzerView && analyzerView.analyzer }}</div><q-space /><q-btn flat round dense icon="close" v-close-popup /></q-card-section>
        <q-card-section class="q-gutter-y-sm">
          <q-select v-model="move.targetAnalyzerId" outlined dense emit-value map-options :options="moveTargets" :label="$tr('На прилад')" data-testid="wkMoveTarget" />
          <q-select v-model="move.reason" outlined dense use-input fill-input hide-selected new-value-mode="add-unique" :options="moveReasons" :label="$tr('Причина') + ' *'" data-testid="wkMoveReason" @input-value="v => (move.reason = v)" />
          <q-toggle v-if="selectedRows.length" v-model="move.onlySelected" dense :label="$tr('Лише позначені ({0})', [selectedRows.length])" />
          <q-toggle v-if="move.targetAnalyzerId" v-model="move.allowAny" dense :label="$tr('Зокрема показники, не налаштовані на приладі')" />
        </q-card-section>
        <q-card-actions align="right" class="bg-grey-1"><q-btn flat :label="$tr('Скасувати')" v-close-popup /><q-btn color="primary" :label="$tr('Перенести')" :disable="!move.reason" data-testid="wkMoveSave" @click="saveMove" /></q-card-actions>
      </q-card>
    </q-dialog>

    <div v-show="tab === 'patients'" class="row q-col-gutter-md">
      <div class="col-12 col-md-4">
        <div class="medlink-card">
          <q-list separator dense>
            <q-item data-guide-id="work-list-item" v-for="p in patients" :key="p.patientId" clickable :active="patientView && patientView.patientId === p.patientId" active-class="bg-blue-1" @click="openPatient(p.patientId)">
              <q-item-section>
                <q-item-label><b>{{ p.patientName }}</b> <q-badge v-if="p.cito" color="deep-orange-6" :label="$tr('Терміново')" /></q-item-label>
                <q-item-label caption>{{ $tr('{0} · направлень {1}', [p.department || '—', p.orders]) }}</q-item-label>
              </q-item-section>
              <q-item-section side><span class="text-caption">{{ p.done }}/{{ p.total }}</span><q-linear-progress :value="p.total ? p.done / p.total : 0" color="positive" style="width: 60px" /></q-item-section>
            </q-item>
          </q-list>
          <empty-state v-if="!patients.length" :title="$tr('Немає пацієнтів')" icon="people" />
        </div>
      </div>
      <div class="col-12 col-md-8">
        <div v-if="patientView" class="medlink-card q-pa-sm">
          <div class="row items-center q-mb-sm">
            <div class="text-subtitle1 text-weight-bold">{{ patientView.patientName }}</div>
            <span class="text-caption text-grey-7 q-ml-sm">{{ patientView.ageGender }}</span>
            <q-space />
            <q-btn data-guide-id="work-pat-cumul" flat dense color="primary" icon="timeline" :label="$tr('Кумулятивний звіт')" :to="{ name: 'lab-reports', query: { patient: patientView.patientId } }" />
          </div>
          <div v-for="o in patientView.orders" :key="o.orderId" class="q-mb-md">
            <div class="text-weight-bold">
              <router-link :to="{ name: 'lab-order-card', params: { id: o.orderId } }" class="text-primary">{{ o.orderNumber }}</router-link>
              <span class="text-caption text-grey-7"> · {{ o.orderDatetime | datetime }} · {{ o.sourceLabel }}<span v-if="o.department"> · {{ o.department }}</span><span v-if="o.bed"> · {{ o.bed }}</span></span>
              <q-badge v-if="o.packageCode" color="purple-5" class="q-ml-xs" :label="o.packageName || o.packageCode" />
              <q-badge v-if="o.isCito" color="deep-orange-6" class="q-ml-xs" :label="$tr('Терміново')" />
            </div>
            <div v-for="s in o.services" :key="s.service" class="q-ml-md q-mt-xs">
              <div class="text-caption text-weight-bold">{{ s.service }} · {{ s.done }}/{{ s.total }}</div>
              <!-- клік по показнику — перехід до рядка на робочому столі лаборанта -->
              <span data-guide-id="work-chip" data-testid="wrTestChip" v-for="t in s.tests" :key="t.orderTestId" class="test-chip" :class="[`test-chip--${t.view}`, { 'cursor-pointer test-chip--link': canOpenWorkstation }]"
                :tabindex="canOpenWorkstation ? 0 : undefined" @click="openWorkstation(o.orderId, o.orderNumber, t.testCode)" @keyup.enter="openWorkstation(o.orderId, o.orderNumber, t.testCode)">
                {{ testTitle(t) }}<span v-if="t.value"> {{ t.value }}</span><q-tooltip>{{ t.viewLabel }}<span v-if="t.analyzer"> · {{ t.analyzer }}</span><div v-if="canOpenWorkstation">{{ $tr('Відкрити на робочому столі') }}</div></q-tooltip>
              </span>
            </div>
          </div>
        </div>
        <empty-state v-else :title="$tr('Оберіть пацієнта')" :hint="$tr('Оберіть пацієнта зі списку ліворуч, щоб побачити його дослідження')" icon="person" />
      </div>
    </div>

    <div v-show="tab === 'services'" class="row q-col-gutter-md">
      <div class="col-12 col-md-4">
        <div class="medlink-card">
          <q-list separator dense>
            <q-item data-guide-id="work-list-item" v-for="s in services" :key="s.serviceCode" clickable :active="serviceView && serviceView.serviceCode === s.serviceCode" active-class="bg-blue-1" @click="openService(s.serviceCode)">
              <q-item-section>
                <q-item-label><b>{{ s.service }}</b></q-item-label>
                <q-item-label caption>{{ $tr('{0} · направлень {1} · показників {2}', [s.serviceCode, s.referrals, s.indicators]) }}</q-item-label>
                <q-item-label caption>{{ s.byAnalyzer.map(a => `${a.analyzer}: ${a.count}`).join(' · ') }}</q-item-label>
              </q-item-section>
              <q-item-section side>
                <q-badge v-if="s.noEquipment" color="negative" :label="$tr('без обл. {0}', [s.noEquipment])" />
              </q-item-section>
            </q-item>
          </q-list>
        </div>
      </div>
      <div class="col-12 col-md-8">
        <div v-if="serviceView" class="medlink-card q-pa-sm">
          <div class="text-subtitle1 text-weight-bold q-mb-sm">{{ serviceView.service }}</div>
          <div data-guide-id="work-matrix" class="matrix-scroll">
            <q-markup-table dense flat bordered>
              <thead><tr><th class="text-left">{{ $tr('Направлення') }}</th><th class="text-left">{{ $tr('Пацієнт') }}</th><th v-for="c in serviceView.columns" :key="c">{{ c }}</th></tr></thead>
              <tbody>
                <tr v-for="r in serviceView.rows" :key="r.orderId">
                  <td><router-link :to="{ name: 'lab-order-card', params: { id: r.orderId } }" class="text-primary">{{ r.orderNumber }}</router-link> <q-badge v-if="r.isCito" color="deep-orange-6" :label="$tr('Терміново')" /></td>
                  <td>{{ r.patientName }}</td>
                  <td v-for="c in serviceView.columns" :key="c" class="text-center">
                    <span v-if="r.cells[c].notOrdered" class="text-grey-5">·</span>
                    <span data-guide-id="work-chip" data-testid="wrTestCell" v-else class="test-chip" :class="[`test-chip--${r.cells[c].view}`, { 'cursor-pointer test-chip--link': canOpenWorkstation }]"
                      :tabindex="canOpenWorkstation ? 0 : undefined" @click="openWorkstation(r.orderId, r.orderNumber, c)" @keyup.enter="openWorkstation(r.orderId, r.orderNumber, c)">
                      {{ shortAnalyzer(r.cells[c].analyzer) }}<q-tooltip v-if="canOpenWorkstation">{{ $tr('Відкрити на робочому столі') }}</q-tooltip>
                    </span>
                  </td>
                </tr>
              </tbody>
            </q-markup-table>
          </div>
          <div class="text-caption text-grey-7 q-mt-xs">{{ $tr('«·» — показник не обрано лікарем; колір — стан (черга / аналіз / результат / верифіковано / без обладнання)') }}</div>
        </div>
        <empty-state v-else :title="$tr('Оберіть дослідження')" icon="science" />
      </div>
    </div>
  </div>
</template>

<script>
import { tr as _tr } from '@/i18n';
import apiMixin from '../../../mixins/apiMixin';
import regNumberApi from '../../../services/regNumberApi';
import testNamesMixin from '../../../mixins/testNamesMixin';
import { testTitle } from '../../../utils/format';
import { routeModuleEnabled, routeRightGranted } from '../../../utils/menuAccess';

export default {
  name: 'WorkByReferralsPage',
  mixins: [apiMixin, testNamesMixin],
  data () {
    return {
      tab: 'analyzers', citoOnly: false,
      f: { source: null, department: '', q: '', packagesOnly: false, status: 'active' },
      summary: {}, analyzerId: null, analyzerView: null, selectedRows: [], moveOpen: false, move: { targetAnalyzerId: null, reason: '', onlySelected: false, allowAny: false }, patients: [], patientView: null, services: [], serviceView: null,
      sourceOptions: [{ label: _tr('Стаціонар'), value: 'INPATIENT' }, { label: _tr('Поліклініка'), value: 'POLYCLINIC' }, { label: _tr('Е-направлення ЄСОЗ'), value: 'EHEALTH' }, { label: _tr('Партнер'), value: 'PARTNER' }, { label: _tr('Інше'), value: 'OTHER' }],
      rowColumns: [
        { name: 'pos', label: '№', field: 'position', align: 'right' },
        { name: 'order', label: _tr('Направлення'), field: 'orderNumber', align: 'left' },
        { name: 'barcode', label: _tr('Штрихкод'), field: 'barcode', align: 'left', classes: 'mono' },
        { name: 'patient', label: _tr('Пацієнт'), field: 'patientName', align: 'left' },
        { name: 'dept', label: _tr('Відділення · ліжко'), field: r => [r.department, r.bed].filter(Boolean).join(' · '), align: 'left', classes: 'text-caption' },
        { name: 'service', label: _tr('Дослідження'), field: 'service', align: 'left' },
        { name: 'test', label: _tr('Показник'), field: 'testCode', align: 'left' },
        { name: 'source', label: _tr('Джерело'), field: 'sourceLabel', align: 'left', classes: 'text-caption' },
        { name: 'view', label: _tr('Стан'), field: 'view', align: 'left' },
        { name: 'value', label: _tr('Результат'), field: r => r.value || '', align: 'left' }
      ]
    };
  },
  computed: {
    params () { return { ...this.f, cito: this.citoOnly ? true : null }; },
    currentTile () { return (this.summary.analyzers || []).find(a => a.id === this.analyzerId); },
    moveTargets () {
      return [{ label: _tr('Найкращий доступний прилад'), value: null }].concat((this.summary.analyzers || []).filter(a => a.id !== this.analyzerId).map(a => ({ label: a.name, value: a.id })));
    },
    moveReasons () { return [_tr('Несправність приладу'), _tr('ВКЯ не пройдено'), _tr('Завантаження приладу'), _tr('Технічне обслуговування')]; },
    /** FR-WRK-010: перехід на робочий стіл — лише якщо профіль має доступ до екрана (та сама таблиця, що й меню) */
    canOpenWorkstation () { return routeRightGranted('lab-workstation', this.$store.state.context.rights) && routeModuleEnabled('lab-workstation', this.$store.getters['context/modules']); },
    exportUrl () {
      const key = this.tab === 'analyzers' ? this.analyzerId : this.tab === 'patients' ? (this.patientView && this.patientView.patientId) : (this.serviceView && this.serviceView.serviceCode);
      return this.$api.workExportUrl({ ...this.params, view: { analyzers: 'analyzer', patients: 'patient', services: 'service' }[this.tab], key });
    }
  },
  watch: {
    params: { deep: true, handler () { this.load(); } },
    tab () { this.load(); }
  },
  created () {
    this.$store.dispatch('dictionaries/load', 'tests');
    // глибоке посилання з дашборда: ?tab=analyzers&analyzer={id}
    const q = this.$route.query;
    if (['analyzers', 'patients', 'services'].includes(q.tab)) this.tab = q.tab;
    if (q.analyzer) { this.tab = 'analyzers'; this.analyzerId = String(q.analyzer); }
    if (q.status === 'all') this.f.status = 'all';
    this.load();
  },
  methods: {
    viewColor (v) { return { queue: 'grey-7', run: 'primary', res: 'teal-6', ver: 'positive', none: 'negative', rej: 'grey-5' }[v] || 'grey'; },
    lockoutText (a) {
      const raw = (a.lockoutNames && a.lockoutNames.length ? a.lockoutNames : a.lockouts) || [];
      const tests = this.$store.getters['dictionaries/items']('tests');
      const names = raw.map(v => {
        const s = String(v == null ? '' : v);
        const t = tests.find(x => x.code === s);
        return testTitle(t && t.name ? t.name : s);
      });
      return [...new Set(names)].join(', ');
    },
    testName (code) { const t = this.$store.getters['dictionaries/items']('tests').find(x => x.code === code); return (t && t.name) || code; },
    shortAnalyzer (a) { return a ? a.replace(/^(Mindray|MedicalSystem|Sysmex|Roche)\s+/, '') : '—'; },
    async load () {
      await this.callApi(async () => {
        if (this.tab === 'analyzers') {
          this.summary = await this.$api.workSummary(this.params);
          if (this.analyzerId) this.analyzerView = await this.$api.workByAnalyzer(this.analyzerId, this.params);
        } else if (this.tab === 'patients') {
          this.patients = await this.$api.workPatients(this.params);
          if (this.patientView) this.patientView = await this.$api.workByPatient(this.patientView.patientId, this.params);
        } else {
          this.services = await this.$api.workServices(this.params);
          if (this.serviceView) this.serviceView = await this.$api.workByService(this.serviceView.serviceCode, this.params);
        }
      });
    },
    async openAnalyzer (id) { this.analyzerId = id; this.analyzerView = await this.callApi(() => this.$api.workByAnalyzer(id, this.params)); },
    async openPatient (id) { this.patientView = await this.callApi(() => this.$api.workByPatient(id, this.params)); },
    /** FR-WRK-010: робочий стіл лаборанта, відфільтрований за направленням і показником */
    openWorkstation (orderId, orderNumber, testCode) {
      if (!this.canOpenWorkstation || !orderId) return;
      this.$router.push({ name: 'lab-workstation', query: { orderId, orderNumber, testCode } }).catch(() => {});
    },
    async openService (code) { this.serviceView = await this.callApi(() => this.$api.workByService(code, this.params)); },
    openMove () { this.move = { targetAnalyzerId: null, reason: '', onlySelected: this.selectedRows.length > 0, allowAny: false }; this.moveOpen = true; },
    async saveMove () {
      const body = { targetAnalyzerId: this.move.targetAnalyzerId, reason: this.move.reason, allowAny: this.move.allowAny, orderTestIds: this.move.onlySelected ? this.selectedRows.map(r => r.orderTestId) : null };
      const r = await this.callApi(() => regNumberApi.moveQueue(this.analyzerId, body));
      if (r) {
        this.moveOpen = false; this.selectedRows = [];
        this.$q.notify({ type: r.skipped.length ? 'warning' : 'positive', message: _tr('Перенесено: {0}; не перенесено: {1}', [r.moved.length, r.skipped.length]) });
        this.load();
      }
    },
    reroute () {
      this.$q.dialog({ title: _tr('Переназначити чергу приладу?'), message: _tr('Тести в черзі буде перенесено на доступні прилади на зв’язку'), prompt: { model: _tr('Прилад без зв’язку'), type: 'text', label: _tr('Причина') }, cancel: true })
        .onOk(async reason => { await this.callApi(() => this.$api.rerouteAnalyzer(this.analyzerId, reason), { success: _tr('Черга переназначена') }); this.load(); });
    }
  }
};
</script>

<style scoped>
.an-tile { border-left: 4px solid #1976d2; }
.an-tile--active { background: #e3f2fd; }
.an-tile--bad { border-left-color: #c10015; }
.an-tile--none { border-left-color: #9e9e9e; }
.matrix-scroll { overflow-x: auto; }
.test-chip { display: inline-block; padding: 1px 6px; margin: 2px; border-radius: 10px; font-size: 11.5px; background: #eeeeee; }
.test-chip--queue { background: #eeeeee; }
.test-chip--run { background: #bbdefb; }
.test-chip--res { background: #b2dfdb; }
.test-chip--ver { background: #c8e6c9; }
.test-chip--none { background: #ffcdd2; }
.test-chip--rej { background: #e0e0e0; text-decoration: line-through; }
.test-chip--link:hover, .test-chip--link:focus { outline: 1px solid #1976d2; }
</style>
