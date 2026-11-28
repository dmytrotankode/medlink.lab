<template>
  <div class="reagents-page" data-testid="reagentsPage">
    <page-header :title="$tr('Склад реагентів')" icon="fas fa-boxes" :subtitle="$tr('Партії (лоти), терміни придатності, залишки тест-доз, автосписання')" :breadcrumbs="[{ label: $tr('Реагенти') }]">
      <q-btn flat dense color="primary" icon="refresh" :loading="loading" @click="load" />
      <span class="inline-block">
        <q-btn flat dense color="primary" icon="query_stats" :label="$tr('Витрати')" :disable="!canReport" data-testid="consumptionOpen" @click="openReport" />
        <q-tooltip v-if="!canReport">{{ $tr('Недоступно для вашого профілю') }}</q-tooltip>
      </span>
      <q-btn unelevated dense color="primary" icon="add" :label="$tr('Новий лот')" data-testid="lotCreate" @click="openLot(null)" />
    </page-header>

    <api-error-banner v-if="apiError && !apiOffline" :message="apiError" @retry="load" />

    <div v-if="alerts.length" class="q-mb-md">
      <q-banner data-guide-id="reagents-alerts" v-for="(a, i) in alerts" :key="i" dense rounded class="q-mb-xs" :class="a.severity === 'CRITICAL' ? 'bg-red-1 text-negative' : 'bg-orange-1 text-orange-9'">
        <template v-slot:avatar><q-icon :name="a.type === 'EXPIRED' ? 'event_busy' : 'warning'" /></template>
        <b>{{ a.reagentName }}</b> {{ $tr('(лот {0}{1}): {2}', [a.lotNumber, a.analyzer ? ', ' + a.analyzer : '', alertText(a)]) }}
      </q-banner>
    </div>

    <div class="medlink-card q-pa-sm q-mb-sm row q-col-gutter-sm items-center">
      <div class="col-12 col-md-4"><q-input data-guide-id="reagents-search" v-model="search" dense outlined clearable :placeholder="$tr('Реагент, лот, виробник, аналізатор')"><template v-slot:prepend><q-icon name="search" /></template></q-input></div>
      <div class="col-6 col-md-3"><q-toggle data-guide-id="reagents-problems" v-model="onlyProblems" :label="$tr('Лише з попередженнями')" color="warning" /></div>
    </div>

    <div class="medlink-card">
      <q-table :data="filtered" :columns="columns" row-key="id" dense flat :loading="loading" :pagination="{ rowsPerPage: 25, sortBy: 'expiryDate' }" :no-data-label="$tr('Лотів немає')" data-testid="lotsTable">
        <template v-slot:body="props">
          <q-tr data-guide-id="reagents-row" :props="props" :class="rowClass(props.row)" class="cursor-pointer" @click="openCard(props.row)">
            <q-td key="name" :props="props"><b>{{ props.row.reagentName || '—' }}</b><div v-if="props.row.manufacturer" class="text-caption text-grey-7">{{ props.row.manufacturer }}</div></q-td>
            <q-td key="lotNumber" :props="props" class="mono">{{ props.row.lotNumber }}</q-td>
            <q-td key="analyzer" :props="props">{{ analyzerName(props.row.analyzerId) }}</q-td>
            <q-td key="tests" :props="props">{{ testLabel(props.row.testCode) }}</q-td>
            <q-td key="remaining" :props="props" class="text-right">
              <div class="text-weight-bold" :class="low(props.row) ? 'text-negative' : ''">{{ remaining(props.row) | num }} <span class="text-caption text-grey-7">/ {{ initial(props.row) | num }}</span></div>
              <q-linear-progress :value="ratio(props.row)" :color="low(props.row) ? 'negative' : 'positive'" size="4px" rounded />
            </q-td>
            <q-td key="minimum" :props="props" class="text-right">{{ props.row.minimumTests | num }}</q-td>
            <q-td key="expiryDate" :props="props" :class="expired(props.row) ? 'text-negative text-weight-bold' : (soon(props.row) ? 'text-orange-9 text-weight-bold' : '')">{{ props.row.expiryDate | date }}<div v-if="props.row.openedAt" class="text-caption text-grey-7">{{ $tr('відкрито {0}', [_f('date')(props.row.openedAt)]) }}</div></q-td>
            <q-td key="status" :props="props">
              <q-badge data-guide-id="patharchive-status" v-if="expired(props.row)" color="negative" :label="$tr('Прострочено')" />
              <q-badge v-else-if="empty(props.row)" color="negative" :label="$tr('Вичерпано')" />
              <q-badge v-else-if="belowMin(props.row)" color="negative" :label="$tr('Нижче мінімуму')" />
              <q-badge v-else-if="low(props.row)" color="warning" text-color="dark" :label="$tr('Залишок мінімальний')" />
              <q-badge v-else-if="soon(props.row)" color="orange-7" :label="$tr('Спливає за ≤ 30 днів')" />
              <q-badge v-else color="positive" :label="$tr('Норма')" />
            </q-td>
            <q-td key="actions" :props="props" class="text-right no-wrap" @click.stop>
              <q-btn data-guide-id="reagents-consume-btn" flat dense round size="sm" icon="remove_circle_outline" color="deep-orange-6" :aria-label="$tr('Списати тести')" :data-testid="`consume-${props.row.lotNumber}`" @click="openConsume(props.row)"><q-tooltip>{{ $tr('Списати тести') }}</q-tooltip></q-btn>
              <q-btn flat dense round size="sm" icon="edit" color="primary" :aria-label="$tr('Змінити лот')" @click="openLot(props.row)"><q-tooltip>{{ $tr('Змінити лот') }}</q-tooltip></q-btn>
              <q-btn flat dense round size="sm" icon="delete" color="grey-7" :aria-label="$tr('Видалити лот')" @click="askDelete(props.row)"><q-tooltip>{{ $tr('Видалити лот') }}</q-tooltip></q-btn>
            </q-td>
          </q-tr>
        </template>
      </q-table>
    </div>

    <!-- Лот -->
    <q-dialog v-model="lotOpen" no-backdrop-dismiss>
      <q-card style="min-width: 640px; max-width: 96vw" data-testid="lotDialog">
        <q-card-section class="row items-center bg-primary text-white q-py-sm"><q-icon name="inventory" class="q-mr-sm" /><div class="text-subtitle1 text-weight-bold">{{ form.id ? $tr('Партія реагенту') : $tr('Новий лот реагенту') }}</div><q-space /><q-btn flat round dense icon="close" v-close-popup /></q-card-section>
        <q-card-section>
          <div class="row q-col-gutter-sm">
            <div class="col-12"><q-select v-model="form.reagentItemId" outlined dense clearable emit-value map-options :label="$tr('Реагент із номенклатури')" :options="itemOptions" :hint="$tr('Назву, виробника та показник буде взято з довідника «Реагенти»')" data-testid="lotItem" @input="onItem" /></div>
            <div class="col-8"><q-input v-model="form.reagentName" outlined dense :label="$tr('Назва реагенту *')" data-testid="lotName" :error="touched && !form.reagentName" hide-bottom-space /></div>
            <div class="col-4"><q-input v-model="form.lotNumber" outlined dense :label="$tr('Номер лота *')" data-testid="lotNumber" :error="touched && !form.lotNumber" hide-bottom-space /></div>
            <div class="col-12"><q-input v-model="form.manufacturer" outlined dense :label="$tr('Виробник')" /></div>
            <div class="col-6"><q-select data-guide-id="reagents-lot-analyzer" v-model="form.analyzerId" outlined dense clearable :label="$tr('Аналізатор')" :options="analyzerOptions" emit-value map-options /></div>
            <div class="col-6"><q-select v-model="form.testCode" outlined dense clearable :label="$tr('Показник')" :options="testOptions" emit-value map-options use-input input-debounce="0" @filter="filterTests" /></div>
            <div class="col-4"><q-input data-guide-id="reagents-lot-initial" v-model="form.testsInitial" @input="onInitialChange" outlined dense type="number" min="1" :label="$tr('Тестів у партії *')" :error="touched && !(Number(form.testsInitial) > 0)" hide-bottom-space /></div>
            <div class="col-4"><q-input v-model="form.testsRemaining" @input="remainingEdited = true" outlined dense type="number" min="0" :label="$tr('Залишок тестів')" /></div>
            <div class="col-4"><q-input data-guide-id="reagents-lot-min" v-model="form.minimumTests" outlined dense type="number" min="0" :label="$tr('Мінімальний залишок')" /></div>
            <div class="col-4"><q-input v-model="form.expiryDate" outlined dense type="date" stack-label :label="$tr('Придатний до *')" data-testid="lotExpiry" :error="touched && !form.expiryDate" hide-bottom-space /></div>
            <div class="col-4"><q-input v-model="form.openedAt" outlined dense type="date" stack-label :label="$tr('Відкрито')" /></div>
            <div class="col-4"><q-input v-model="form.onboardStabilityDays" outlined dense type="number" min="0" :label="$tr('Стабільність після відкриття, діб')" /></div>
            <div class="col-4"><q-input v-model="form.unitsPerTest" outlined dense type="number" min="1" :label="$tr('Норма витрати на тест')" :hint="$tr('Скільки одиниць лота йде на одне вимірювання')" data-testid="lotUnitsPerTest" /></div>
          </div>
          <div v-if="formError" class="text-negative q-mt-sm">{{ formError }}</div>
        </q-card-section>
        <q-card-actions align="right" class="bg-grey-1"><q-btn flat :label="$tr('Скасувати')" v-close-popup /><q-btn color="primary" icon="save" :label="$tr('Зберегти')" :loading="saving" data-testid="lotSave" @click="saveLot" /></q-card-actions>
      </q-card>
    </q-dialog>

    <!-- Списання -->
    <q-dialog v-model="consumeOpen" no-backdrop-dismiss>
      <q-card style="min-width: 420px" data-testid="consumeDialog">
        <q-card-section class="row items-center bg-deep-orange-6 text-white q-py-sm"><q-icon name="remove_circle_outline" class="q-mr-sm" /><div class="text-subtitle1 text-weight-bold">{{ $tr('Списання тестів') }}</div><q-space /><q-btn flat round dense icon="close" v-close-popup /></q-card-section>
        <q-card-section class="q-gutter-y-sm">
          <div v-if="active" class="text-body2"><b>{{ active.reagentName }}</b> {{ $tr('· лот {0} · залишок', [active.lotNumber]) }} <b>{{ remaining(active) }}</b> {{ $tr('тестів') }}</div>
          <q-input v-model.number="consumeTests" outlined dense type="number" min="1" :label="$tr('Кількість тестів *')" autofocus data-testid="consumeTests" @keyup.enter="doConsume" />
          <div v-if="consumeError" class="text-negative">{{ consumeError }}</div>
        </q-card-section>
        <q-card-actions align="right" class="bg-grey-1"><q-btn flat :label="$tr('Скасувати')" v-close-popup /><q-btn color="deep-orange-6" icon="check" :label="$tr('Списати')" :loading="saving" :disable="!consumeTests || consumeTests <= 0" data-testid="consumeConfirm" @click="doConsume" /></q-card-actions>
      </q-card>
    </q-dialog>

    <q-dialog v-model="reportOpen">
      <q-card style="min-width: 760px; max-width: 96vw" data-testid="consumptionDialog">
        <q-card-section class="row items-center bg-grey-8 text-white q-py-sm"><q-icon name="query_stats" class="q-mr-sm" /><div class="text-subtitle1 text-weight-bold">{{ $tr('Витрати реагентів') }}</div><q-space /><q-btn flat round dense icon="close" v-close-popup /></q-card-section>
        <q-card-section class="row q-col-gutter-sm items-center">
          <div class="col-4"><q-input v-model="reportFrom" outlined dense type="date" stack-label :label="$tr('З')" /></div>
          <div class="col-4"><q-input v-model="reportTo" outlined dense type="date" stack-label :label="$tr('До')" /></div>
          <div class="col-4"><q-btn color="primary" icon="refresh" :label="$tr('Показати')" :loading="reportLoading" @click="loadReport" /></div>
        </q-card-section>
        <q-card-section v-if="report">
          <div class="q-mb-sm">{{ $tr('Списано:') }} <b>{{ report.totals.units }}</b> {{ $tr('· нестача:') }} <b :class="report.totals.shortfall ? 'text-negative' : ''">{{ report.totals.shortfall }}</b> {{ $tr('· записів: {0}', [report.totals.records]) }}</div>
          <q-markup-table dense flat>
            <thead><tr><th class="text-left">{{ $tr('Реагент') }}</th><th class="text-left">{{ $tr('Лот') }}</th><th class="text-left">{{ $tr('Прилад') }}</th><th class="text-left">{{ $tr('Показник') }}</th><th class="text-right">{{ $tr('Списано') }}</th><th class="text-right">{{ $tr('Нестача') }}</th><th class="text-right">{{ $tr('Вимірювань') }}</th><th class="text-right">{{ $tr('Залишок') }}</th></tr></thead>
            <tbody>
              <tr v-for="b in report.byLot" :key="b.lotId" :class="b.belowMinimum ? 'text-negative' : ''">
                <td>{{ b.reagentName }}</td><td class="mono">{{ b.lotNumber }}</td><td>{{ b.analyzer || '—' }}</td><td>{{ b.testCode || $tr('усі') }}</td>
                <td class="text-right">{{ b.units }}</td><td class="text-right">{{ b.shortfall }}</td><td class="text-right">{{ b.runs }}</td><td class="text-right">{{ b.remaining }} <span class="text-caption">{{ $tr('/ мін. {0}', [b.minimum]) }}</span></td>
              </tr>
              <tr v-if="!report.byLot.length"><td colspan="8" class="text-grey-7">{{ $tr('За період списань немає') }}</td></tr>
            </tbody>
          </q-markup-table>
        </q-card-section>
      </q-card>
    </q-dialog>

    <!-- Картка -->
    <q-dialog v-model="cardOpen">
      <q-card style="min-width: 520px; max-width: 96vw">
        <q-card-section class="row items-center bg-grey-8 text-white q-py-sm"><div class="text-subtitle1 text-weight-bold">{{ active && active.reagentName }}</div><q-space /><q-btn flat round dense icon="close" v-close-popup /></q-card-section>
        <q-card-section v-if="active">
          <q-markup-table dense flat>
            <tbody>
              <tr><td class="text-grey-7">{{ $tr('Лот') }}</td><td class="mono">{{ active.lotNumber }}</td><td class="text-grey-7">{{ $tr('Виробник') }}</td><td>{{ active.manufacturer || '—' }}</td></tr>
              <tr><td class="text-grey-7">{{ $tr('Аналізатор') }}</td><td>{{ analyzerName(active.analyzerId) }}</td><td class="text-grey-7">{{ $tr('Показник') }}</td><td>{{ testLabel(active.testCode) }}</td></tr>
              <tr><td class="text-grey-7">{{ $tr('Залишок') }}</td><td>{{ remaining(active) }} / {{ initial(active) }}</td><td class="text-grey-7">{{ $tr('Мінімальний залишок') }}</td><td>{{ active.minimumTests != null ? active.minimumTests : '—' }}</td></tr>
              <tr><td class="text-grey-7">{{ $tr('Придатний до') }}</td><td :class="expired(active) ? 'text-negative' : ''">{{ active.expiryDate | date }}</td><td class="text-grey-7">{{ $tr('Відкрито') }}</td><td>{{ active.openedAt | date }}</td></tr>
              <tr v-if="active.onboardStabilityDays"><td class="text-grey-7">{{ $tr('Стабільність після відкриття') }}</td><td colspan="3">{{ $tr('{0} діб', [active.onboardStabilityDays]) }}</td></tr>
            </tbody>
          </q-markup-table>
        </q-card-section>
        <q-card-actions align="right" class="bg-grey-1"><q-btn data-guide-id="reagents-card-edit" flat color="primary" icon="edit" :label="$tr('Редагувати')" @click="cardOpen = false; openLot(active)" /><q-btn flat :label="$tr('Закрити')" v-close-popup /></q-card-actions>
      </q-card>
    </q-dialog>

    <confirm-dialog v-model="deleteOpen" :title="$tr('Видалити лот?')" :message="$tr('Лот буде видалено; історію списань буде збережено.')" :ok-label="$tr('Видалити')" color="negative" icon="delete" @confirm="doDelete" />
  </div>
</template>

<script>
import { tr as _tr } from '@/i18n';
import apiMixin from '../../mixins/apiMixin';
import { getOperationAccessLevel } from '../../services/securityService';
import { parseDecimal } from '../../utils/format';

export default {
  name: 'ReagentInventory',
  mixins: [apiMixin],
  data () {
    return {
      touched: false, remainingEdited: false, lots: [], alerts: [], search: '', onlyProblems: false, testFilter: '',
      lotOpen: false, consumeOpen: false, cardOpen: false, deleteOpen: false,
      reagentItems: [], form: {}, formError: '', saving: false, reportOpen: false, reportLoading: false, report: null, reportFrom: '', reportTo: '', active: null, consumeTests: 1, consumeError: '',
      columns: [
        { name: 'name', label: _tr('Реагент'), field: 'reagentName', align: 'left', sortable: true },
        { name: 'lotNumber', label: _tr('Лот'), field: 'lotNumber', align: 'left' },
        { name: 'analyzer', label: _tr('Аналізатор'), align: 'left' },
        { name: 'tests', label: _tr('Показник'), align: 'left' },
        { name: 'remaining', label: _tr('Залишок'), field: r => r.testsRemaining, align: 'right', sortable: true },
        { name: 'minimum', label: _tr('Мінімум'), align: 'right' },
        { name: 'expiryDate', label: _tr('Придатний до'), field: 'expiryDate', align: 'left', sortable: true },
        { name: 'status', label: _tr('Стан'), align: 'left' },
        { name: 'actions', label: '', align: 'right' }
      ]
    };
  },
  computed: {
    canReport () { return getOperationAccessLevel(this.$store.state.context.rights, 'ReagentConsumptionRead') > 0; },
    itemOptions () { return this.reagentItems.map(x => ({ value: x.id, label: x.name + (x.manufacturer ? ' · ' + x.manufacturer : '') })); },
    analyzers () { return this.$store.state.laboratory.analyzers; },
    analyzerOptions () { return this.analyzers.map(a => ({ value: a.id, label: a.name })); },
    allTests () { return this.$store.getters['dictionaries/items']('tests'); },
    testOptions () { const f = this.testFilter.toLowerCase(); return this.allTests.filter(t => !f || `${t.code} ${t.name || ''}`.toLowerCase().includes(f)).map(t => ({ value: t.code, label: t.name ? `${t.name} (${t.code})` : t.code })); },
    filtered () {
      const s = (this.search || '').toLowerCase();
      return this.lots.filter(l => (!s || `${l.reagentName} ${l.lotNumber} ${l.manufacturer || ''} ${this.analyzerName(l.analyzerId)}`.toLowerCase().includes(s)) && (!this.onlyProblems || this.expired(l) || this.low(l) || this.soon(l)));
    }
  },
  created () { this.$store.dispatch('dictionaries/load', 'tests'); this.load(); },
  methods: {
    analyzerName (id) { const a = this.analyzers.find(x => x.id === id); return a ? a.name : '—'; },
    testLabel (code) { if (!code) return '—'; const t = this.allTests.find(x => x.code === code); return t && t.name ? `${t.name} (${code})` : code; },
    onInitialChange (v) { if (!this.form.id && !this.remainingEdited) this.form.testsRemaining = v; },
    remaining (l) { return Number(l.testsRemaining) || 0; },
    initial (l) { return Number(l.testsInitial) || 0; },
    empty (l) { return this.remaining(l) <= 0; },
    ratio (l) { return this.initial(l) ? Math.min(1, this.remaining(l) / this.initial(l)) : 0; },
    belowMin (l) { const min = Number(l.minimumTests); return !!min && this.remaining(l) < min; },
    low (l) { const min = Number(l.minimumTests); return min ? this.remaining(l) <= min : this.remaining(l) <= 0; },
    expired (l) { return l.expiryDate && new Date(l.expiryDate) < new Date(); },
    soon (l) { if (!l.expiryDate) return false; const d = (new Date(l.expiryDate) - new Date()) / 86400000; return d >= 0 && d <= 30; },
    rowClass (l) { if (this.expired(l)) return 'row-status--cancelled'; if (this.low(l)) return 'row-status--rejected'; if (this.soon(l)) return 'row-status--overdue'; return ''; },
    alertText (a) { return a.message || _tr('потребує уваги'); },
    async load () {
      const results = await Promise.allSettled([this.$api.reagentLots(), this.$api.reagentAlerts()]);
      if (results[0].status === 'fulfilled') this.lots = this.asList(results[0].value);
      if (results[1].status === 'fulfilled') this.alerts = this.asList(results[1].value);
      const failed = results.find(r => r.status === 'rejected');
      this.apiError = failed && !this.apiOffline ? failed.reason.userMessage : null;
      this.$api.dictList('reagent-items', { isActive: true }).then(r => { this.reagentItems = this.asList(r); }).catch(() => {});
      this.$store.dispatch('laboratory/refreshStatus');
    },
    onItem (id) {
      const it = this.reagentItems.find(x => x.id === id);
      if (it) { this.form.reagentName = it.name; this.form.manufacturer = it.manufacturer || ''; if (it.testCode) this.form.testCode = it.testCode; }
    },
    filterTests (val, update) { update(() => { this.testFilter = val || ''; }); },
    openLot (l) {
      this.form = l ? { id: l.id, reagentItemId: l.reagentItemId || null, reagentName: l.reagentName, lotNumber: l.lotNumber, manufacturer: l.manufacturer || '', analyzerId: l.analyzerId, testCode: l.testCode, testsInitial: this.initial(l), testsRemaining: this.remaining(l), minimumTests: l.minimumTests, expiryDate: (l.expiryDate || '').slice(0, 10), openedAt: (l.openedAt || '').slice(0, 10), onboardStabilityDays: l.onboardStabilityDays, unitsPerTest: l.unitsPerTest || 1, isActive: l.isActive !== false }
        : { id: null, reagentItemId: null, reagentName: '', lotNumber: '', manufacturer: '', analyzerId: null, testCode: null, testsInitial: 100, testsRemaining: 100, minimumTests: 50, expiryDate: '', openedAt: '', onboardStabilityDays: null, unitsPerTest: 1, isActive: true };
      this.formError = ''; this.touched = false; this.remainingEdited = false; this.lotOpen = true;
    },
    async saveLot () {
      this.touched = true; this.formError = '';
      const f = this.form;
      if (!f.reagentName || !f.lotNumber) { this.formError = _tr('Вкажіть назву реагенту та номер лота'); return; }
      if (!(Number(f.testsInitial) > 0)) { this.formError = _tr('Кількість тестів у партії має бути більшою за нуль'); return; }
      if (!f.expiryDate) { this.formError = _tr('Вкажіть, до якої дати придатний лот'); return; }
      this.saving = true;
      const num = v => { const n = parseDecimal(v); return n === null ? null : Math.round(n); };
      const body = { reagentItemId: f.reagentItemId || null, reagentName: f.reagentName, lotNumber: f.lotNumber, manufacturer: f.manufacturer || null, analyzerId: f.analyzerId || null, testCode: f.testCode || null, testsInitial: num(f.testsInitial) || 0, testsRemaining: num(f.testsRemaining), minimumTests: num(f.minimumTests) || 0, expiryDate: f.expiryDate, openedAt: f.openedAt || null, onboardStabilityDays: num(f.onboardStabilityDays), unitsPerTest: num(f.unitsPerTest) || 1, isActive: f.isActive !== false };
      try {
        if (this.form.id) await this.$api.updateReagentLot(this.form.id, body); else await this.$api.createReagentLot(body);
        this.notifyOk(_tr('Лот збережено')); this.lotOpen = false; this.load();
      } catch (e) { this.formError = e.userMessage || _tr('Не вдалося зберегти лот'); } finally { this.saving = false; }
    },
    openConsume (l) { this.active = l; this.consumeTests = 1; this.consumeError = ''; this.consumeOpen = true; },
    async doConsume () {
      this.saving = true; this.consumeError = '';
      try {
        const lot = await this.$api.consumeReagent(this.active.id, Number(this.consumeTests));
        this.notifyOk(_tr('Списано {0} {1}', [this.consumeTests, this.testsWord(this.consumeTests)]));
        if (lot && lot.warning) this.$q.notify({ type: 'warning', message: lot.warning, timeout: 8000 });
        this.consumeOpen = false; this.load();
      } catch (e) { this.consumeError = e.userMessage || _tr('Не вдалося списати тести'); } finally { this.saving = false; }
    },
    testsWord (n) { const m = Math.abs(Number(n)) % 100; const d = m % 10; return m > 10 && m < 20 ? _tr('тестів') : d === 1 ? _tr('тест') : d >= 2 && d <= 4 ? _tr('тести') : _tr('тестів'); },
    openReport () {
      const d = new Date(); const iso = x => x.toISOString().slice(0, 10);
      this.reportTo = iso(d); this.reportFrom = iso(new Date(d.getTime() - 30 * 86400000)); this.report = null; this.reportOpen = true; this.loadReport();
    },
    async loadReport () {
      this.reportLoading = true;
      try { this.report = await this.$api.reagentConsumption({ from: this.reportFrom, to: this.reportTo }); } catch (e) { this.notifyError(e); } finally { this.reportLoading = false; }
    },
    openCard (l) { this.active = l; this.cardOpen = true; },
    askDelete (l) { this.active = l; this.deleteOpen = true; },
    async doDelete () { try { await this.$api.deleteReagentLot(this.active.id); this.notifyOk(_tr('Лот видалено')); this.load(); } catch (e) { this.notifyError(e); } }
  }
};
</script>
