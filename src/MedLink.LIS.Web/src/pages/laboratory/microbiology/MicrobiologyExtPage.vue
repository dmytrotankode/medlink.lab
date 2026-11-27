<template>
  <div class="mext-page" data-testid="microbiologyExtPage">
    <page-header title="Мікробіологія: правила, експорт і статистика" icon="fas fa-bacteria" subtitle="Експертні правила EUCAST, експорт у WHONET, імпорт з приладів (VITEK, Phoenix, MALDI-TOF, BacT/ALERT), статистика збудників і чутливості" :breadcrumbs="[{ label: 'Мікробіологія', to: { name: 'lab-microbiology' } }, { label: 'Правила, експорт, статистика' }]" />

    <q-tabs v-model="tab" dense align="left" class="text-primary" data-guide-id="mext-tabs">
      <q-tab name="stats" label="Статистика" data-guide-id="mext-tab-stats" />
      <q-tab name="rules" label="Експертні правила" data-guide-id="mext-tab-rules" />
      <q-tab name="whonet" label="WHONET" data-guide-id="mext-tab-whonet" />
      <q-tab name="instruments" label="Прилади" data-guide-id="mext-tab-instruments" />
    </q-tabs>
    <q-separator />

    <q-tab-panels v-model="tab" animated class="bg-transparent">
      <!-- Статистика -->
      <q-tab-panel name="stats">
        <div class="row q-gutter-sm items-end q-mb-sm">
          <q-input v-model="period.from" type="date" dense outlined stack-label label="З" data-guide-id="mext-stats-from" />
          <q-input v-model="period.to" type="date" dense outlined stack-label label="По" data-guide-id="mext-stats-to" />
          <q-toggle v-model="firstIsolate" label="Лише перший ізолят виду в пацієнта" data-guide-id="mext-stats-first" />
          <q-btn unelevated color="primary" icon="query_stats" label="Показати" :loading="loading" data-guide-id="mext-stats-run" @click="loadStats" />
        </div>
        <div v-if="stats" data-testid="mextStats">
          <div class="row q-gutter-sm q-mb-md">
            <q-chip square color="blue-1">Посівів: <b class="q-ml-xs">{{ stats.totals.cultures }}</b></q-chip>
            <q-chip square color="blue-1">З ростом: <b class="q-ml-xs">{{ stats.totals.withGrowth }} ({{ stats.totals.growthPct }}%)</b></q-chip>
            <q-chip square color="blue-1">Ізолятів: <b class="q-ml-xs">{{ stats.totals.isolates }}</b></q-chip>
            <q-chip square color="orange-2" data-guide-id="mext-stats-hospital">Внутрішньолікарняних посівів: <b class="q-ml-xs">{{ stats.hospitalAcquired.cultures }} ({{ stats.hospitalAcquired.sharePct }}%)</b></q-chip>
          </div>
          <div class="text-subtitle2">Збудники</div>
          <q-table :data="stats.pathogens" :columns="[{ name: 'organism', label: 'Збудник', field: r => r.organism || r.organismCode, align: 'left' }, { name: 'isolates', label: 'Ізолятів', field: 'isolates', align: 'right' }, { name: 'sharePct', label: '%', field: 'sharePct', align: 'right' }, { name: 'patients', label: 'Пацієнтів', field: 'patients', align: 'right' }, { name: 'hospitalAcquired', label: 'Внутрішньолікарняних', field: 'hospitalAcquired', align: 'right' }]" row-key="organismCode" dense flat :rows-per-page-options="[10, 50]" no-data-label="Ізолятів за період немає" data-guide-id="mext-stats-pathogens" />
          <div class="text-subtitle2 q-mt-md">Чутливість (% S / I / R за збудником і антибіотиком)</div>
          <div v-for="o in stats.susceptibility" :key="o.organismCode" class="q-mb-md">
            <b>{{ o.organism || o.organismCode }}</b> <span class="text-grey-7">({{ o.isolates }} ізолятів)</span>
            <q-markup-table dense flat data-guide-id="mext-stats-susceptibility">
              <thead><tr><th class="text-left">Антибіотик</th><th>Протестовано</th><th>S, %</th><th>I, %</th><th>R, %</th></tr></thead>
              <tbody><tr v-for="a in o.antibiotics" :key="a.antibioticCode"><td class="text-left">{{ a.antibiotic }}</td><td>{{ a.tested }}</td><td class="text-positive">{{ a.susceptiblePct }}</td><td>{{ a.intermediatePct }}</td><td class="text-negative">{{ a.resistantPct }}</td></tr></tbody>
            </q-markup-table>
          </div>
          <div class="text-subtitle2 q-mt-md">Відділення-замовники</div>
          <q-table :data="stats.wards" :columns="[{ name: 'ward', label: 'Відділення', field: 'ward', align: 'left' }, { name: 'cultures', label: 'Посівів', field: 'cultures', align: 'right' }, { name: 'positive', label: 'З ростом', field: 'positive', align: 'right' }, { name: 'isolates', label: 'Ізолятів', field: 'isolates', align: 'right' }, { name: 'hospitalAcquired', label: 'Внутрішньолікарняних', field: 'hospitalAcquired', align: 'right' }, { name: 'top', label: 'Провідні збудники', field: r => r.topOrganisms.map(x => x.organism + ' (' + x.isolates + ')').join(', '), align: 'left' }]" row-key="ward" dense flat :rows-per-page-options="[10, 50]" data-guide-id="mext-stats-wards" />
        </div>
      </q-tab-panel>

      <!-- Експертні правила -->
      <q-tab-panel name="rules">
        <div class="row q-gutter-sm q-mb-sm">
          <q-btn v-if="canSettings" unelevated dense color="primary" icon="library_add" label="Завантажити стартовий набір EUCAST" data-guide-id="mext-rules-starter" @click="loadStarter" />
          <q-btn v-if="canSettings" flat dense color="primary" icon="add" label="Нове правило" data-guide-id="mext-rules-add" @click="openRule()" />
        </div>
        <q-table :data="rules" :columns="ruleColumns" row-key="id" dense flat :rows-per-page-options="[25, 100]" no-data-label="Правил немає — завантажте стартовий набір" data-guide-id="mext-rules-table">
          <template v-slot:body="props">
            <q-tr :props="props" :class="canSettings ? 'cursor-pointer' : ''" @click="canSettings && openRule(props.row)">
              <q-td key="code" :props="props">{{ props.row.code }}</q-td>
              <q-td key="name" :props="props" class="mext-wrap">{{ props.row.name }}</q-td>
              <q-td key="scope" :props="props">{{ props.row.organismGroup || props.row.organismCodes }}</q-td>
              <q-td key="action" :props="props">{{ props.row.action }} → {{ props.row.targetAntibioticCodes }}</q-td>
              <q-td key="active" :props="props"><q-icon :name="props.row.isActive ? 'check_circle' : 'block'" :color="props.row.isActive ? 'positive' : 'grey'" /></q-td>
            </q-tr>
          </template>
        </q-table>
      </q-tab-panel>

      <!-- WHONET -->
      <q-tab-panel name="whonet">
        <div class="row q-gutter-sm items-end q-mb-sm">
          <q-input v-model="period.from" type="date" dense outlined stack-label label="З" />
          <q-input v-model="period.to" type="date" dense outlined stack-label label="По" />
          <q-select v-model="whonet.delimiter" :options="[{ value: 'TAB', label: 'TAB' }, { value: 'SEMICOLON', label: ';' }]" emit-value map-options dense outlined label="Роздільник" style="width: 120px" />
          <q-toggle v-model="firstIsolate" label="Лише перший ізолят" />
          <q-btn unelevated color="primary" icon="visibility" label="Перегляд" data-guide-id="mext-whonet-preview" @click="previewWhonet" />
          <q-btn v-if="canWhonet" unelevated color="positive" icon="download" label="Завантажити файл" type="a" @click="$openApiFile(whonetUrl, { download: true })" data-guide-id="mext-whonet-export" />
        </div>
        <q-banner v-if="whonetPreview && whonetPreview.unmapped.length" dense class="bg-orange-2 q-mb-sm" data-guide-id="mext-whonet-unmapped">
          Незіставлені коди ({{ whonetPreview.unmapped.length }}): експорт не переривається, але такі записи потрібно зіставити нижче.
          <div v-for="(u, i) in whonetPreview.unmapped.slice(0, 8)" :key="i" class="text-caption">{{ u.kind }} {{ u.code }} {{ u.name }}</div>
        </q-banner>
        <div v-if="whonetPreview" class="text-caption q-mb-sm">Рядків: {{ whonetPreview.total }}. Пацієнт передається псевдонімом, ПІБ не вивантажується.</div>
        <div class="text-subtitle2">Зіставлення кодів</div>
        <div class="row q-gutter-sm items-end q-mb-sm">
          <q-select v-model="mapForm.kind" :options="[{ value: 'ORGANISM', label: 'Збудник' }, { value: 'ANTIBIOTIC', label: 'Антибіотик' }, { value: 'SPECIMEN', label: 'Біоматеріал' }]" emit-value map-options dense outlined label="Вид" style="width: 150px" />
          <q-input v-model="mapForm.lisCode" dense outlined label="Код ЛІС" style="width: 140px" />
          <q-input v-model="mapForm.externalCode" dense outlined label="Код WHONET" style="width: 140px" />
          <q-btn v-if="canSettings" unelevated color="primary" icon="save" label="Зберегти" :disable="!mapForm.lisCode || !mapForm.externalCode" data-guide-id="mext-map-save" @click="saveMap" />
        </div>
        <q-table :data="maps" :columns="[{ name: 'kind', label: 'Вид', field: 'kind', align: 'left' }, { name: 'lisCode', label: 'Код ЛІС', field: 'lisCode', align: 'left' }, { name: 'externalCode', label: 'Код WHONET', field: 'externalCode', align: 'left' }]" row-key="id" dense flat :rows-per-page-options="[10, 50]" no-data-label="Зіставлень ще немає" data-guide-id="mext-maps-table" />
      </q-tab-panel>

      <!-- Прилади -->
      <q-tab-panel name="instruments">
        <div class="row q-gutter-sm q-mb-sm"><q-btn v-if="canSettings" unelevated dense color="primary" icon="add" label="Новий профіль приладу" data-guide-id="mext-profile-add" @click="openProfile()" /></div>
        <q-list bordered separator class="q-mb-md" data-guide-id="mext-profiles-list">
          <q-item v-for="p in profiles" :key="p.id" clickable @click="canSettings && openProfile(p)">
            <q-item-section><q-item-label>{{ p.name }} <span class="text-grey-7">{{ p.code }}</span></q-item-label><q-item-label caption>{{ p.vendor }} · {{ p.dataKind }} · {{ p.format }}</q-item-label></q-item-section>
          </q-item>
          <q-item v-if="!profiles.length"><q-item-section class="text-grey-7">Профілів приладів ще немає</q-item-section></q-item>
        </q-list>
        <div class="text-subtitle2">Імпорт файлу приладу</div>
        <div class="row q-gutter-sm items-end">
          <q-select v-model="importForm.profileCode" :options="profiles.map(p => ({ value: p.code, label: p.name }))" emit-value map-options dense outlined label="Профіль" style="min-width: 240px" data-guide-id="mext-import-profile" />
          <q-file v-model="importForm.file" dense outlined label="Файл експорту (CSV/ASTM)" style="min-width: 260px" data-guide-id="mext-import-file" />
          <q-btn v-if="canImport" unelevated color="primary" icon="upload" label="Імпортувати" :disable="!importForm.profileCode || !importForm.file" data-guide-id="mext-import-run" @click="runImport" />
        </div>
        <pre v-if="importResult" class="q-mt-sm mext-pre" data-guide-id="mext-import-result">{{ importResult }}</pre>
      </q-tab-panel>
    </q-tab-panels>

    <!-- Правило -->
    <q-dialog v-model="ruleOpen">
      <q-card style="min-width: 560px" data-guide-id="mext-rule-dialog">
        <q-card-section class="text-h6">Експертне правило</q-card-section>
        <q-card-section class="q-gutter-sm">
          <q-input v-model="ruleForm.code" dense outlined label="Код" :disable="!!ruleForm.id" />
          <q-input v-model="ruleForm.name" dense outlined label="Назва" />
          <q-select v-model="ruleForm.organismGroup" :options="groups" clearable dense outlined label="Група збудників" />
          <q-input v-model="ruleForm.organismCodes" dense outlined label="Або коди збудників (через кому)" />
          <div class="row q-col-gutter-sm">
            <div class="col-6"><q-input v-model="ruleForm.conditionAntibioticCode" dense outlined label="Умова: антибіотик" /></div>
            <div class="col-6"><q-select v-model="ruleForm.conditionInterpretation" :options="['S', 'I', 'R']" clearable dense outlined label="Умова: категорія" /></div>
          </div>
          <q-input v-model="ruleForm.conditionPhenotype" dense outlined label="Або умова: фенотип (MRSA, ESBL…)" />
          <q-select v-model="ruleForm.action" :options="['SET_R', 'SET_CATEGORY', 'ADD_COMMENT', 'HIDE']" dense outlined label="Дія" />
          <q-input v-model="ruleForm.targetAntibioticCodes" dense outlined label="Антибіотики (через кому)" />
          <q-input v-model="ruleForm.comment" dense outlined type="textarea" autogrow label="Коментар у бланку" />
          <q-toggle v-model="ruleForm.inferUntested" label="Виводити результат для неперевірених антибіотиків" />
          <q-toggle v-model="ruleForm.isActive" label="Активне" />
        </q-card-section>
        <q-card-actions align="right">
          <q-btn v-if="ruleForm.id" flat color="negative" label="Видалити" @click="deleteRule" />
          <q-btn flat label="Скасувати" v-close-popup /><q-btn unelevated color="primary" label="Зберегти" :loading="saving" @click="saveRule" />
        </q-card-actions>
      </q-card>
    </q-dialog>

    <!-- Профіль приладу -->
    <q-dialog v-model="profileOpen">
      <q-card style="min-width: 520px" data-guide-id="mext-profile-dialog">
        <q-card-section class="text-h6">Профіль приладу</q-card-section>
        <q-card-section class="q-gutter-sm">
          <q-input v-model="profileForm.code" dense outlined label="Код" :disable="!!profileForm.id" />
          <q-input v-model="profileForm.name" dense outlined label="Назва" />
          <q-select v-model="profileForm.vendor" :options="['VITEK2', 'VITEK_MS', 'PHOENIX', 'MALDI_BIOTYPER', 'BACTALERT', 'GENERIC']" dense outlined label="Виробник/прилад" />
          <q-select v-model="profileForm.dataKind" :options="['AST', 'ID', 'BLOOD_CULTURE']" dense outlined label="Дані" />
          <q-select v-model="profileForm.format" :options="['CSV', 'ASTM']" dense outlined label="Формат" />
          <q-input v-model="profileForm.delimiter" dense outlined label="Роздільник CSV" />
          <q-input v-model="profileForm.columnsText" dense outlined type="textarea" autogrow label="Колонки: поле=Назва колонки (barcode, organism, antibiotic, mic, zone, score…)" />
          <q-input v-model.number="profileForm.minScore" type="number" dense outlined label="Мін. бал MALDI-TOF" />
        </q-card-section>
        <q-card-actions align="right"><q-btn flat label="Скасувати" v-close-popup /><q-btn unelevated color="primary" label="Зберегти" :loading="saving" @click="saveProfile" /></q-card-actions>
      </q-card>
    </q-dialog>
  </div>
</template>

<script>
import apiMixin from '../../../mixins/apiMixin';
import { allows } from '../../../utils/resultRules';

const today = () => new Date().toISOString().substring(0, 10);
const readText = file => new Promise((resolve, reject) => { const r = new FileReader(); r.onload = () => resolve(String(r.result)); r.onerror = reject; r.readAsText(file); });

export default {
  name: 'MicrobiologyExtPage',
  mixins: [apiMixin],
  data () {
    return {
      tab: 'stats', saving: false,
      period: { from: new Date(Date.now() - 90 * 86400000).toISOString().substring(0, 10), to: today() }, firstIsolate: false,
      stats: null, rules: [], ruleOpen: false, ruleForm: {}, groups: ['STAPH_AUREUS', 'ENTEROBACTERALES', 'ENTEROCOCCUS', 'PSEUDOMONAS', 'ACINETOBACTER', 'GRAM_POSITIVE', 'GRAM_NEGATIVE', 'ANY'],
      whonet: { delimiter: 'TAB' }, whonetPreview: null, maps: [], mapForm: { kind: 'ORGANISM', lisCode: '', externalCode: '' },
      profiles: [], profileOpen: false, profileForm: {}, importForm: { profileCode: null, file: null }, importResult: '',
      ruleColumns: [
        { name: 'code', label: 'Код', align: 'left' }, { name: 'name', label: 'Правило', align: 'left' }, { name: 'scope', label: 'Збудники', align: 'left' },
        { name: 'action', label: 'Дія', align: 'left' }, { name: 'active', label: 'Активне', align: 'left' }
      ]
    };
  },
  computed: {
    rights () { return this.$store.state.context.rights; },
    canSettings () { return allows(this.rights, 'MicrobiologySettings'); },
    canWhonet () { return allows(this.rights, 'MicrobiologyWhonetExport'); },
    canImport () { return allows(this.rights, 'MicrobiologyInstrumentImport'); },
    whonetUrl () { return this.$api.whonetExportUrl({ from: this.period.from, to: this.period.to, delimiter: this.whonet.delimiter, firstIsolateOnly: this.firstIsolate ? 'true' : '' }); }
  },
  created () { this.loadStats(); this.loadRules(); this.loadMaps(); this.loadProfiles(); },
  methods: {
    async loadStats () { this.stats = await this.callApi(() => this.$api.microStatistics({ from: this.period.from, to: this.period.to, firstIsolateOnly: this.firstIsolate ? 'true' : '' })); },
    async loadRules () { this.rules = this.asList(await this.$api.microRules().catch(() => [])); },
    async loadMaps () { this.maps = this.asList(await this.$api.microCodeMaps({ scope: 'WHONET' }).catch(() => [])); },
    async loadProfiles () { this.profiles = this.asList(await this.$api.microProfiles().catch(() => [])); },
    async loadStarter () { const res = await this.callApi(() => this.$api.microLoadStarterRules(), { success: 'Стартовий набір завантажено' }); if (res) this.loadRules(); },
    openRule (row) { this.ruleForm = row ? Object.assign({}, row) : { action: 'SET_R', isActive: true, inferUntested: false }; this.ruleOpen = true; },
    async saveRule () {
      this.saving = true;
      const res = await this.callApi(() => this.$api.microSaveRule(this.ruleForm.id, this.ruleForm), { loading: false, success: 'Правило збережено' });
      this.saving = false;
      if (res) { this.ruleOpen = false; this.loadRules(); }
    },
    async deleteRule () { const res = await this.callApi(() => this.$api.microDeleteRule(this.ruleForm.id), { success: 'Правило видалено' }); if (res !== undefined) { this.ruleOpen = false; this.loadRules(); } },
    async previewWhonet () { this.whonetPreview = await this.callApi(() => this.$api.whonetPreview({ from: this.period.from, to: this.period.to, firstIsolateOnly: this.firstIsolate ? 'true' : '' })); },
    async saveMap () {
      const res = await this.callApi(() => this.$api.microSaveCodeMap({ scope: 'WHONET', ...this.mapForm }), { success: 'Зіставлення збережено' });
      if (res) { this.mapForm.lisCode = ''; this.mapForm.externalCode = ''; this.loadMaps(); this.previewWhonet(); }
    },
    openProfile (row) {
      this.profileForm = row ? Object.assign({}, row, { columnsText: Object.entries(row.columns || {}).map(([k, v]) => `${k}=${v}`).join('\n') }) : { vendor: 'VITEK2', dataKind: 'AST', format: 'CSV', delimiter: ';', columnsText: '' };
      this.profileOpen = true;
    },
    async saveProfile () {
      const f = this.profileForm;
      const columns = {};
      (f.columnsText || '').split('\n').forEach(l => { const [k, ...v] = l.split('='); if (k && v.length) columns[k.trim()] = v.join('=').trim(); });
      const body = { code: f.code, name: f.name, vendor: f.vendor, dataKind: f.dataKind, format: f.format, delimiter: f.delimiter, columns, minScore: f.minScore || null };
      this.saving = true;
      const res = await this.callApi(() => this.$api.microSaveProfile(f.id, body), { loading: false, success: 'Профіль збережено' });
      this.saving = false;
      if (res) { this.profileOpen = false; this.loadProfiles(); }
    },
    async runImport () {
      const content = await readText(this.importForm.file);
      const res = await this.callApi(() => this.$api.microInstrumentImport({ profileCode: this.importForm.profileCode, content }), { success: 'Файл оброблено' });
      if (res) this.importResult = JSON.stringify(res, null, 2);
    }
  }
};
</script>

<style scoped>
.mext-wrap { max-width: 420px; white-space: normal; }
.mext-pre { background: #f5f5f5; padding: 8px; max-height: 300px; overflow: auto; }
</style>
