<template>
  <div class="plate-page" data-testid="plateAssayPage">
    <page-header title="ПЛР та ІФА" icon="fas fa-dna" subtitle="Імпорт файлів ампліфікатора й рідера, інтерпретація (Ct, внутрішній контроль, cut-off, S/CO, сіра зона), перенесення результатів у замовлення" :breadcrumbs="[{ label: 'ПЛР та ІФА' }]">
      <q-btn flat dense color="primary" icon="refresh" label="Оновити" :loading="loading" data-guide-id="plate-refresh" @click="loadAll" />
    </page-header>

    <q-tabs v-model="tab" dense align="left" class="text-primary" data-guide-id="plate-tabs">
      <q-tab name="runs" label="Серії" data-guide-id="plate-tab-runs" />
      <q-tab name="protocols" label="Протоколи" data-guide-id="plate-tab-protocols" />
    </q-tabs>
    <q-separator />

    <q-tab-panels v-model="tab" animated class="bg-transparent">
      <q-tab-panel name="runs">
        <div class="medlink-card q-pa-sm q-mb-sm" data-guide-id="plate-import">
          <div class="text-subtitle2 q-mb-xs">Імпорт серії</div>
          <div class="row q-gutter-sm items-end">
            <q-select v-model="importForm.protocolCode" :options="protocols.filter(p => p.isActive).map(p => ({ value: p.code, label: `${p.name} (${p.kind === 'PCR' ? 'ПЛР' : 'ІФА'})` }))" emit-value map-options dense outlined label="Протокол" style="min-width: 260px" data-guide-id="plate-import-protocol" />
            <q-file v-model="importForm.file" dense outlined label="Файл ампліфікатора / рідера (CSV)" style="min-width: 260px" data-guide-id="plate-import-file" />
            <q-btn v-if="canRun" unelevated color="primary" icon="upload" label="Розрахувати" :disable="!importForm.protocolCode || !importForm.file" :loading="saving" data-guide-id="plate-import-run" data-testid="plateImportRun" @click="runImport" />
          </div>
          <div v-if="selectedKind === 'ELISA'" class="q-mt-sm" data-guide-id="plate-layout">
            <q-input v-model="layoutText" type="textarea" outlined autogrow dense label="Карта планшета: по рядку «лунка;роль;штрихкод», ролі BLANK, NC, PC, CAL, SAMPLE (напр. A1;BLANK, E1;SAMPLE;1234567890)" />
          </div>
        </div>

        <q-table :data="runs" :columns="runColumns" row-key="id" dense flat :rows-per-page-options="[15, 50]" no-data-label="Серій ще немає" data-guide-id="plate-runs-table">
          <template v-slot:body="props">
            <q-tr :props="props" class="cursor-pointer" @click="openRun(props.row)">
              <q-td key="number" :props="props"><b>{{ props.row.number }}</b></q-td>
              <q-td key="kind" :props="props">{{ props.row.kind === 'PCR' ? 'ПЛР' : 'ІФА' }}</q-td>
              <q-td key="importedAt" :props="props">{{ formatDateTime(props.row.importedAt) }}</q-td>
              <q-td key="status" :props="props"><q-chip dense square :color="props.row.isValid ? (props.row.status === 'APPLIED' ? 'green-2' : 'blue-2') : 'red-2'">{{ props.row.isValid ? (props.row.status === 'APPLIED' ? 'Перенесено' : 'Розраховано') : 'Невалідна' }}</q-chip></q-td>
              <q-td key="wells" :props="props">{{ props.row.wells }}</q-td>
              <q-td key="retests" :props="props"><span :class="props.row.retests ? 'text-negative text-weight-bold' : ''">{{ props.row.retests }}</span></q-td>
            </q-tr>
          </template>
        </q-table>
      </q-tab-panel>

      <q-tab-panel name="protocols">
        <div class="row q-mb-sm"><q-btn v-if="canSettings" unelevated dense color="primary" icon="add" label="Новий протокол" data-guide-id="plate-protocol-add" @click="openProtocol()" /></div>
        <q-table :data="protocols" :columns="[{ name: 'code', label: 'Код', field: 'code', align: 'left' }, { name: 'name', label: 'Назва', field: 'name', align: 'left' }, { name: 'kind', label: 'Вид', field: r => (r.kind === 'PCR' ? 'ПЛР' : 'ІФА'), align: 'left' }, { name: 'active', label: 'Активний', field: r => (r.isActive ? 'так' : 'ні'), align: 'left' }]" row-key="id" dense flat :rows-per-page-options="[15, 50]" no-data-label="Протоколів ще немає" data-guide-id="plate-protocols-table" @row-click="(e, row) => canSettings && openProtocol(row)" />
      </q-tab-panel>
    </q-tab-panels>

    <!-- Серія -->
    <q-dialog v-model="runOpen" maximized>
      <q-card v-if="run" data-guide-id="plate-run-card">
        <q-card-section class="row items-center">
          <div class="text-h6">Серія {{ run.number }} · {{ run.protocol.name }}</div><q-space /><q-btn flat round dense icon="close" v-close-popup />
        </q-card-section>
        <q-banner v-if="!run.isValid" dense class="bg-red-2 q-mx-md" data-guide-id="plate-run-invalid">{{ run.invalidReason }}</q-banner>
        <q-card-section>
          <div v-if="run.cutoff != null" class="q-mb-sm">Cut-off: <b>{{ run.cutoff }}</b></div>
          <div class="row q-gutter-sm q-mb-sm">
            <q-btn v-if="canRun && run.isValid && run.status !== 'APPLIED'" unelevated color="primary" icon="send" label="Перенести результати" :loading="saving" data-guide-id="plate-run-apply" data-testid="plateApply" @click="apply" />
          </div>
          <q-table :data="run.wells" :columns="wellColumns" row-key="id" dense flat :rows-per-page-options="[48, 96, 0]" data-guide-id="plate-wells-table">
            <template v-slot:body="props">
              <q-tr :props="props" :class="props.row.retestRequired ? 'bg-orange-1' : ''">
                <q-td key="well" :props="props"><b>{{ props.row.well }}</b></q-td>
                <q-td key="role" :props="props">{{ roleLabel(props.row.role) }}</q-td>
                <q-td key="barcode" :props="props">{{ props.row.barcode || '—' }}</q-td>
                <q-td key="target" :props="props">{{ props.row.target || '—' }}</q-td>
                <q-td key="value" :props="props">{{ props.row.value != null ? props.row.value : '—' }}</q-td>
                <q-td key="index" :props="props">{{ props.row.indexValue != null ? props.row.indexValue : '' }}{{ props.row.quantity != null ? props.row.quantity + ' копій/мл' : '' }}</q-td>
                <q-td key="interp" :props="props"><q-chip v-if="props.row.interpretation" dense square :color="interpColor(props.row.interpretation)">{{ props.row.interpretationLabel }}</q-chip></q-td>
                <q-td key="note" :props="props">{{ props.row.note }}<span v-if="props.row.appliedAt" class="text-positive"> · перенесено</span></q-td>
              </q-tr>
            </template>
          </q-table>
          <div v-if="applyResult && applyResult.skipped.length" class="q-mt-sm">
            <b>Не перенесено:</b>
            <div v-for="(s, i) in applyResult.skipped" :key="i" class="text-caption">{{ s.well }} {{ s.barcode }}: {{ s.reason }}</div>
          </div>
        </q-card-section>
      </q-card>
    </q-dialog>

    <!-- Протокол -->
    <q-dialog v-model="protocolOpen">
      <q-card style="min-width: 600px; max-width: 760px" data-guide-id="plate-protocol-dialog">
        <q-card-section class="text-h6">Протокол {{ form.kind === 'PCR' ? 'ПЛР' : 'ІФА' }}</q-card-section>
        <q-card-section class="q-gutter-sm">
          <q-select v-model="form.kind" :options="[{ value: 'PCR', label: 'ПЛР' }, { value: 'ELISA', label: 'ІФА' }]" emit-value map-options dense outlined label="Вид" :disable="!!form.id" />
          <div class="row q-col-gutter-sm">
            <div class="col-4"><q-input v-model="form.code" dense outlined label="Код" :disable="!!form.id" /></div>
            <div class="col-8"><q-input v-model="form.name" dense outlined label="Назва" /></div>
          </div>
          <template v-if="form.kind === 'PCR'">
            <q-input v-model="form.targetsText" dense outlined type="textarea" autogrow label="Мішені: по рядку «канал;код показника ЛІС;поріг Ct;нахил;перетин;LoQ;одиниця» (нахил/перетин/LoQ — для кількісних)" data-guide-id="plate-protocol-targets" />
            <div class="row q-col-gutter-sm">
              <div class="col-4"><q-input v-model="form.icTarget" dense outlined label="Канал внутрішнього контролю" /></div>
              <div class="col-4"><q-input v-model.number="form.icCtMin" type="number" dense outlined label="Ct ВК: мін" /></div>
              <div class="col-4"><q-input v-model.number="form.icCtMax" type="number" dense outlined label="Ct ВК: макс" /></div>
            </div>
          </template>
          <template v-else>
            <q-input v-model="form.testCode" dense outlined label="Код показника ЛІС для результату" />
            <div class="row q-col-gutter-sm">
              <div class="col-6"><q-select v-model="form.cutoffFormula" :options="[{ value: 'NC_MEAN_PLUS', label: 'сер. NC + K' }, { value: 'NC_MEAN_TIMES', label: 'сер. NC × K' }, { value: 'CAL_MEAN_TIMES', label: 'сер. калібратора × K' }, { value: 'FIXED', label: 'фіксований K' }]" emit-value map-options dense outlined label="Формула cut-off" /></div>
              <div class="col-6"><q-input v-model.number="form.cutoffK" type="number" step="any" dense outlined label="K (з інструкції набору)" /></div>
              <div class="col-3"><q-input v-model.number="form.greyLow" type="number" step="any" dense outlined label="Сіра зона від" /></div>
              <div class="col-3"><q-input v-model.number="form.greyHigh" type="number" step="any" dense outlined label="до" /></div>
              <div class="col-3"><q-input v-model.number="form.ncMaxOd" type="number" step="any" dense outlined label="NC: макс ОГ" /></div>
              <div class="col-3"><q-input v-model.number="form.pcMinOd" type="number" step="any" dense outlined label="PC: мін ОГ" /></div>
            </div>
            <q-toggle v-model="form.blankSubtract" label="Віднімати середню ОГ бланка" />
          </template>
          <q-toggle v-model="form.isActive" label="Активний" />
        </q-card-section>
        <q-card-actions align="right"><q-btn flat label="Скасувати" v-close-popup /><q-btn unelevated color="primary" label="Зберегти" :loading="saving" data-guide-id="plate-protocol-save" @click="saveProtocol" /></q-card-actions>
      </q-card>
    </q-dialog>
  </div>
</template>

<script>
import apiMixin from '../../../mixins/apiMixin';
import { allows } from '../../../utils/resultRules';
import { formatDateTime } from '../../../utils/format';

const readText = file => new Promise((resolve, reject) => { const r = new FileReader(); r.onload = () => resolve(String(r.result)); r.onerror = reject; r.readAsText(file); });
const ROLES = { SAMPLE: 'Зразок', NC: 'Негативний контроль', PC: 'Позитивний контроль', CAL: 'Калібратор', BLANK: 'Бланк' };

export default {
  name: 'PlateAssayPage',
  mixins: [apiMixin],
  data () {
    return {
      tab: 'runs', saving: false, protocols: [], runs: [], run: null, runOpen: false, applyResult: null,
      importForm: { protocolCode: null, file: null }, layoutText: '',
      protocolOpen: false, form: {},
      runColumns: [
        { name: 'number', label: 'Серія', align: 'left' }, { name: 'kind', label: 'Вид', align: 'left' }, { name: 'importedAt', label: 'Імпортовано', align: 'left' },
        { name: 'status', label: 'Стан', align: 'left' }, { name: 'wells', label: 'Лунок', align: 'right' }, { name: 'retests', label: 'До повтору', align: 'right' }
      ],
      wellColumns: [
        { name: 'well', label: 'Лунка', align: 'left' }, { name: 'role', label: 'Роль', align: 'left' }, { name: 'barcode', label: 'Штрихкод', align: 'left' }, { name: 'target', label: 'Мішень', align: 'left' },
        { name: 'value', label: 'Ct / ОГ', align: 'right' }, { name: 'index', label: 'S/CO / кількість', align: 'right' }, { name: 'interp', label: 'Інтерпретація', align: 'left' }, { name: 'note', label: 'Примітка', align: 'left' }
      ]
    };
  },
  computed: {
    rights () { return this.$store.state.context.rights; },
    canRun () { return allows(this.rights, 'PlateAssayRun'); },
    canSettings () { return allows(this.rights, 'PlateAssaySettings'); },
    selectedKind () { const p = this.protocols.find(x => x.code === this.importForm.protocolCode); return p ? p.kind : null; }
  },
  created () { this.loadAll(); },
  methods: {
    formatDateTime,
    roleLabel (r) { return ROLES[r] || r; },
    interpColor (i) { return ({ DETECTED: 'red-2', POSITIVE: 'red-2', NOT_DETECTED: 'green-2', NEGATIVE: 'green-2', INVALID: 'orange-3', GREY_ZONE: 'amber-3', CONTROL_OK: 'green-1', CONTROL_FAIL: 'red-3' })[i] || 'grey-3'; },
    async loadAll () {
      this.loading = true;
      this.protocols = this.asList(await this.$api.plateProtocols().catch(() => []));
      this.runs = this.asList(await this.$api.plateRuns().catch(() => []));
      this.loading = false;
    },
    parseLayout () {
      return this.layoutText.split('\n').map(l => l.trim()).filter(Boolean).map(l => { const [well, role, barcode] = l.split(';').map(x => x.trim()); return { well, role: role || 'SAMPLE', barcode: barcode || null }; });
    },
    async runImport () {
      const content = await readText(this.importForm.file);
      const body = { protocolCode: this.importForm.protocolCode, fileName: this.importForm.file.name, content };
      if (this.selectedKind === 'ELISA' || this.layoutText.trim()) body.layout = this.parseLayout();
      this.saving = true;
      const res = await this.callApi(() => this.$api.plateImport(body), { loading: false, success: 'Серію розраховано' });
      this.saving = false;
      if (res) { this.run = res; this.applyResult = null; this.runOpen = true; this.loadAll(); }
    },
    async openRun (row) {
      const res = await this.callApi(() => this.$api.plateRun(row.id), { loading: false });
      if (res) { this.run = res; this.applyResult = null; this.runOpen = true; }
    },
    async apply () {
      this.saving = true;
      const res = await this.callApi(() => this.$api.plateApply(this.run.id), { loading: false, success: 'Результати перенесено' });
      this.saving = false;
      if (res) { this.applyResult = res; this.run = res.run; this.loadAll(); }
    },
    openProtocol (row) {
      if (row) {
        this.form = Object.assign({}, row, { targetsText: (row.targets || []).map(t => [t.target, t.testCode, t.ctCutoff, t.slope != null ? t.slope : '', t.intercept != null ? t.intercept : '', t.loq != null ? t.loq : '', t.unit || ''].join(';')).join('\n') });
      } else {
        this.form = { kind: 'PCR', isActive: true, cutoffFormula: 'NC_MEAN_PLUS', greyLow: 0.9, greyHigh: 1.1, blankSubtract: false, targetsText: '' };
      }
      this.protocolOpen = true;
    },
    async saveProtocol () {
      const f = this.form;
      const num = v => (v === '' || v === undefined ? null : Number(v));
      const body = { code: f.code, name: f.name, kind: f.kind, isActive: f.isActive };
      if (f.kind === 'PCR') {
        body.targets = (f.targetsText || '').split('\n').map(l => l.trim()).filter(Boolean).map(l => {
          const [target, testCode, ct, slope, intercept, loq, unit] = l.split(';').map(x => x.trim());
          return { target, testCode, ctCutoff: Number(ct), slope: num(slope), intercept: num(intercept), loq: num(loq), unit: unit || null };
        });
        Object.assign(body, { icTarget: f.icTarget || '', icCtMin: f.icCtMin, icCtMax: f.icCtMax });
      } else {
        Object.assign(body, { testCode: f.testCode, cutoffFormula: f.cutoffFormula, cutoffK: f.cutoffK, greyLow: f.greyLow, greyHigh: f.greyHigh, ncMaxOd: f.ncMaxOd, pcMinOd: f.pcMinOd, blankSubtract: !!f.blankSubtract });
      }
      this.saving = true;
      const res = await this.callApi(() => this.$api.plateSaveProtocol(f.id, body), { loading: false, success: 'Протокол збережено' });
      this.saving = false;
      if (res) { this.protocolOpen = false; this.loadAll(); }
    }
  }
};
</script>
