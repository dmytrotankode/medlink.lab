<template>
  <div class="qc-iso-page" data-testid="qcIsoPage">
    <page-header :title="tr('ВКЯ: Sigma, невизначеність, ризики')" icon="fas fa-ruler-combined" :subtitle="tr('TEa, Sigma-метрика й підказка правил, невизначеність вимірювань ISO/TS 20914, EWMA, Z- і R-карти, ретроспектива, реєстр ризиків')" :breadcrumbs="[{ label: tr('Контроль якості'), to: { name: 'lab-qc' } }, { label: 'ISO 15189' }]">
      <q-btn flat dense color="primary" icon="refresh" :label="tr('Оновити')" :loading="loading" @click="reload" />
    </page-header>

    <div class="medlink-card q-pa-sm q-mb-sm row q-col-gutter-sm items-center">
      <div class="col-12 col-md-4"><q-select v-model="analyzerId" :options="analyzerOptions" emit-value map-options clearable dense outlined :label="tr('Аналізатор')" data-guide-id="qciso-f-analyzer" @input="reload" /></div>
      <div class="col-12 col-md-3"><q-input v-model="testCode" dense outlined clearable :label="tr('Показник (код)')" data-guide-id="qciso-f-test" @change="reload" /></div>
    </div>

    <q-tabs v-model="tab" dense align="left" class="text-grey-8 medlink-card bg-white" active-color="primary" indicator-color="primary" data-guide-id="qciso-tabs">
      <q-tab name="sigma" icon="calculate" :label="tr('Sigma-метрика')" data-testid="tab-sigma" />
      <q-tab name="tea" icon="rule" :label="tr('Довідник TEa')" data-testid="tab-tea" />
      <q-tab name="uncertainty" icon="straighten" :label="tr('Невизначеність')" data-testid="tab-uncertainty" />
      <q-tab name="charts" icon="show_chart" :label="tr('Карти EWMA / Z / R')" data-testid="tab-charts" />
      <q-tab name="retro" icon="history" :label="tr('Ретроспектива')" data-testid="tab-retro" />
      <q-tab name="risks" icon="warning" :label="tr('Ризики методики')" data-testid="tab-risks" />
    </q-tabs>

    <q-tab-panels v-model="tab" animated class="bg-transparent q-mt-sm">
      <!-- Sigma -->
      <q-tab-panel name="sigma" class="q-pa-none">
        <div class="medlink-card q-pa-sm q-mb-sm row q-col-gutter-sm items-center">
          <div class="col-12 col-md-4"><q-btn-toggle v-model="biasSource" unelevated dense toggle-color="primary" :options="[{ label: tr('bias з ВКЯ'), value: 'QC' }, { label: tr('bias з ЗОЯ'), value: 'EQA' }]" data-guide-id="qciso-bias-source" @input="loadSigma" /></div>
          <div class="col text-right">
            <q-btn flat dense color="primary" icon="download" label="XLSX" type="a" :href="sigmaUrl('xlsx')" target="_blank" data-guide-id="qciso-sigma-xlsx" />
            <q-btn flat dense color="primary" icon="picture_as_pdf" label="PDF" type="a" :href="sigmaUrl('pdf')" target="_blank" />
          </div>
        </div>
        <div class="medlink-card q-mb-sm">
          <q-table :data="sigma" :columns="sigmaColumns" row-key="materialId" dense flat :loading="loading" :pagination="{ rowsPerPage: 25 }" :no-data-label="tr('Немає контрольних матеріалів')" data-testid="sigmaTable">
            <template v-slot:body-cell-sigma="props">
              <q-td :props="props"><q-chip v-if="props.row.sigma != null" dense square :color="sigmaColor(props.row.sigmaClass)" text-color="white">σ = {{ props.row.sigma }}</q-chip><span v-else class="text-grey-7">{{ props.row.statusText }}</span></q-td>
            </template>
            <template v-slot:body-cell-rules="props">
              <q-td :props="props">
                <span v-if="props.row.suggestion">{{ props.row.suggestion.rules.join('/') }} · N={{ props.row.suggestion.measurementsPerRun }}</span>
                <q-btn v-if="props.row.suggestion" flat dense size="sm" color="primary" :label="tr('Застосувати')" :disable="!canRules" data-guide-id="qciso-apply-rules" @click="applyRules(props.row)"><q-tooltip>{{ tr('Лише пропозиція: правила матеріалу змінюються після вашого підтвердження (аудит «було → стало»)') }}</q-tooltip></q-btn>
                <q-btn v-if="props.row.sigma != null && props.row.sigma < 3" flat dense size="sm" color="negative" label="CAPA" :disable="!canRules" @click="sigmaCapa(props.row)" />
              </q-td>
            </template>
          </q-table>
        </div>
        <div class="medlink-card q-pa-sm" data-guide-id="qciso-decision-chart">
          <div class="text-subtitle2 q-mb-xs">{{ tr('Діаграма рішень методу (CV/TEa — по X, |bias|/TEa — по Y)') }}</div>
          <svg viewBox="0 0 420 300" class="decision-chart" role="img" :aria-label="tr('Діаграма рішень методу')">
            <rect x="40" y="10" width="360" height="260" fill="#fafafa" stroke="#ccc" />
            <polygon v-for="z in zones" :key="z.sigma" :points="z.points" :fill="z.color" opacity="0.35" />
            <text v-for="z in zones" :key="'t' + z.sigma" :x="z.lx" :y="z.ly" font-size="10" fill="#444">{{ z.sigma }}σ</text>
            <circle v-for="p in sigma.filter(r => r.chartX != null)" :key="'c' + p.materialId" :cx="40 + Math.min(p.chartX, 0.5) / 0.5 * 360" :cy="270 - Math.min(p.chartY, 0.5) / 0.5 * 260" r="5" fill="#1565c0"><title>{{ p.testCode }}: σ = {{ p.sigma }}</title></circle>
            <text x="220" y="292" font-size="10" text-anchor="middle">CV / TEa</text>
            <text x="12" y="140" font-size="10" transform="rotate(-90 12 140)" text-anchor="middle">|bias| / TEa</text>
          </svg>
        </div>
      </q-tab-panel>

      <!-- TEa -->
      <q-tab-panel name="tea" class="q-pa-none">
        <div class="medlink-card q-pa-sm q-mb-sm row items-center">
          <div class="col text-caption text-grey-7">{{ tr('Одне чинне значення на показник (або пару «прилад + показник»); зміна — нова версія з датою, історія зберігається.') }}</div>
          <q-toggle v-model="teaHistory" dense :label="tr('Показувати історію')" @input="loadTea" />
          <q-btn flat dense color="primary" icon="cloud_download" :label="tr('Завантажити CLIA 2024')" class="q-ml-sm" :disable="!canTea" data-guide-id="qciso-tea-import" @click="importTea" />
          <q-btn unelevated dense color="primary" icon="add" :label="tr('Нова версія TEa')" class="q-ml-sm" :disable="!canTea" data-guide-id="qciso-tea-add" data-testid="teaAdd" @click="openTea" />
        </div>
        <div class="medlink-card">
          <q-table :data="tea" :columns="teaColumns" row-key="id" dense flat :pagination="{ rowsPerPage: 25 }" :no-data-label="tr('TEa ще не задано')" data-testid="teaTable">
            <template v-slot:body-cell-current="props"><q-td :props="props"><q-chip dense square :color="props.row.isCurrent ? 'green-2' : 'grey-3'">{{ props.row.isCurrent ? tr('чинна') : tr('історія') }}</q-chip></q-td></template>
          </q-table>
        </div>
      </q-tab-panel>

      <!-- Невизначеність -->
      <q-tab-panel name="uncertainty" class="q-pa-none">
        <div class="medlink-card q-pa-sm q-mb-sm row q-col-gutter-sm items-center">
          <div class="col-12 col-md-3"><q-toggle v-model="includeBias" dense :label="tr('Враховувати зміщення ЗОЯ (u_bias)')" @input="loadUncertainty" /></div>
          <div class="col-12 col-md-2"><q-input v-model.number="mauPct" type="number" dense outlined clearable :label="tr('MAU, % (типово TEa/2)')" @change="loadUncertainty" /></div>
          <div class="col text-right">
            <q-btn flat dense color="primary" icon="straighten" :label="tr('Сертифікат калібратора')" :disable="!canUncertainty" data-guide-id="qciso-cal-u" @click="openCal" />
            <q-btn unelevated dense color="primary" icon="description" :label="tr('Сформувати звіт з підписом')" class="q-ml-sm" :disable="!canUncertainty" data-guide-id="qciso-uncertainty-report" data-testid="uncertaintyReport" @click="makeReport" />
          </div>
        </div>
        <div v-if="lastReport" class="medlink-card q-pa-sm q-mb-sm text-caption">
          Звіт сформовано {{ formatDateTime(lastReport.runAt) }}, підписав: {{ lastReport.signatures.map(s => s.fullName + ', ' + s.position).join('; ') }}.
          <a :href="$api.uncertaintyReportUrl(lastReport.reportId, 'pdf')" target="_blank">PDF</a> · <a :href="$api.uncertaintyReportUrl(lastReport.reportId, 'xlsx')" target="_blank">XLSX</a>
        </div>
        <div class="medlink-card">
          <q-table :data="uncertainty" :columns="uncColumns" row-key="materialId" dense flat :loading="loading" :pagination="{ rowsPerPage: 25 }" :no-data-label="tr('Немає даних')" data-testid="uncertaintyTable">
            <template v-slot:body-cell-verdict="props"><q-td :props="props"><q-chip v-if="props.row.verdict" dense square :color="props.row.verdict === 'MEETS' ? 'green-2' : 'red-2'">{{ props.row.verdictText }}</q-chip><span v-else class="text-grey-7">{{ props.row.statusText }}</span></q-td></template>
          </q-table>
        </div>
      </q-tab-panel>

      <!-- Карти -->
      <q-tab-panel name="charts" class="q-pa-none">
        <div class="medlink-card q-pa-sm q-mb-sm row q-col-gutter-sm items-center">
          <div class="col-6 col-md-2"><q-input v-model.number="lambda" type="number" step="0.05" dense outlined label="λ (EWMA)" /></div>
          <div class="col-6 col-md-2"><q-input v-model.number="lWidth" type="number" step="0.5" dense outlined :label="tr('L (межі)')" /></div>
          <div class="col-6 col-md-2"><q-input v-model.number="subgroup" type="number" min="1" max="10" dense outlined :label="tr('Підгрупа (1 = MR)')" /></div>
          <div class="col"><q-btn unelevated color="primary" icon="show_chart" :label="tr('Побудувати')" :disable="!testCode || !analyzerId" data-guide-id="qciso-charts-build" data-testid="chartsBuild" @click="loadCharts" /></div>
        </div>
        <div v-if="!testCode || !analyzerId" class="text-grey-7 q-pa-md">{{ tr('Оберіть аналізатор і введіть код показника.') }}</div>
        <div v-if="ewma" class="medlink-card q-pa-sm q-mb-sm">
          <div class="text-subtitle2">{{ tr('EWMA (λ = {0}, L = {1}): межі {2} … {3}', [ewma.lambda, ewma.L, ewma.lower, ewma.upper]) }}</div>
          <div v-if="ewma.signal" class="text-negative">{{ tr('{0} — з точки {1} ({2})', [ewma.signal.text, ewma.signal.index + 1, formatDateTime(ewma.signal.at)]) }}</div>
          <svg viewBox="0 0 420 130" class="decision-chart" role="img" aria-label="EWMA">
            <line x1="10" x2="410" :y1="yEwma(ewma.upper)" :y2="yEwma(ewma.upper)" stroke="#c62828" stroke-dasharray="4" />
            <line x1="10" x2="410" :y1="yEwma(ewma.lower)" :y2="yEwma(ewma.lower)" stroke="#c62828" stroke-dasharray="4" />
            <polyline :points="ewma.points.map((p, i) => xs(i, ewma.points.length) + ',' + yEwma(p.ewma)).join(' ')" fill="none" stroke="#1565c0" stroke-width="2" />
            <circle v-for="(p, i) in ewma.points.filter(p => p.outOfControl)" :key="'o' + i" :cx="xs(ewma.points.indexOf(p), ewma.points.length)" :cy="yEwma(p.ewma)" r="3" fill="#c62828" />
          </svg>
        </div>
        <div v-if="zchart" class="medlink-card q-pa-sm q-mb-sm">
          <div class="text-subtitle2">{{ tr('Z-карта: усі рівні контролю на одній осі (z)') }}</div>
          <svg viewBox="0 0 420 130" class="decision-chart" role="img" :aria-label="tr('Z-карта')">
            <line v-for="l in [-3, -2, 2, 3]" :key="l" x1="10" x2="410" :y1="yz(l)" :y2="yz(l)" :stroke="Math.abs(l) === 3 ? '#c62828' : '#f9a825'" stroke-dasharray="4" />
            <line x1="10" x2="410" :y1="yz(0)" :y2="yz(0)" stroke="#2e7d32" />
            <g v-for="(s, si) in zchart.series" :key="s.materialId">
              <circle v-for="(p, i) in s.points" :key="i" :cx="xs(i, Math.max(s.points.length, 1))" :cy="yz(p.z)" r="3.5" :fill="['#1565c0', '#6a1b9a', '#ef6c00'][si % 3]"><title>{{ s.level }}: z = {{ p.z }}</title></circle>
            </g>
          </svg>
          <div class="text-caption"><span v-for="(s, si) in zchart.series" :key="s.materialId" class="q-mr-md"><q-icon name="circle" :style="{ color: ['#1565c0', '#6a1b9a', '#ef6c00'][si % 3] }" /> {{ s.level }} ({{ s.lotNumber }})</span></div>
        </div>
        <div v-if="rchart" class="medlink-card q-pa-sm">
          <div class="text-subtitle2">{{ tr('Карта розмахів {0}: R̄ = {1}, UCL = {2} (D4 = {3}), LCL = {4} (D3 = {5}); за межами: {6}', [rchart.kind, rchart.rBar, rchart.ucl, rchart.d4, rchart.lcl, rchart.d3, rchart.outOfControl]) }}</div>
          <q-table :data="rchart.points" :columns="rColumns" row-key="index" dense flat :pagination="{ rowsPerPage: 10 }" />
        </div>
      </q-tab-panel>

      <!-- Ретроспектива -->
      <q-tab-panel name="retro" class="q-pa-none">
        <div class="medlink-card q-pa-sm q-mb-sm row q-col-gutter-sm items-center">
          <div class="col-6 col-md-2"><q-input v-model="from" type="date" dense outlined :label="tr('З')" @input="loadRetro" /></div>
          <div class="col-6 col-md-2"><q-input v-model="to" type="date" dense outlined :label="tr('По')" @input="loadRetro" /></div>
        </div>
        <div v-if="retro" class="medlink-card q-pa-sm q-mb-sm" data-testid="retroSummary">
          {{ tr('Серій: {0}, із відхиленнями: {1} ({2} %); попереджень: {3}, бракувань: {4}, блокувань: {5}; пацієнтських результатів у серіях з порушеннями:', [retro.totalRuns, retro.runsWithDeviation, retro.deviationRunsPct, retro.warnings, retro.rejections, retro.lockouts]) }} <b>{{ retro.patientResultsInViolatedRuns }}</b>.
        </div>
        <div v-if="retro" class="row q-col-gutter-sm">
          <div class="col-12 col-md-5"><div class="medlink-card"><q-table :title="tr('Частота правил')" :data="retro.ruleFrequency" :columns="[{ name: 'rule', label: tr('Правило'), field: 'rule', align: 'left' }, { name: 'count', label: tr('К-сть'), field: 'count', align: 'right' }, { name: 'd', label: tr('Пояснення'), field: 'description', align: 'left' }]" row-key="rule" dense flat hide-pagination :pagination="{ rowsPerPage: 0 }" :no-data-label="tr('Порушень немає')" /></div></div>
          <div class="col-12 col-md-7"><div class="medlink-card"><q-table :title="tr('Look-back: результати пацієнтів у вікні порушення')" :data="retro.lookBack" :columns="lookColumns" row-key="qcResultId" dense flat :pagination="{ rowsPerPage: 10 }" :no-data-label="tr('Бракувань немає')" data-testid="lookBackTable" /></div></div>
        </div>
      </q-tab-panel>

      <!-- Ризики -->
      <q-tab-panel name="risks" class="q-pa-none">
        <div class="medlink-card q-pa-sm q-mb-sm row items-center">
          <div class="col text-caption text-grey-7">{{ tr('Ризик = ймовірність × наслідки (1–5 × 1–5): ≥ 15 — високий, ≥ 8 — середній.') }}</div>
          <q-btn unelevated dense color="primary" icon="add" :label="tr('Додати ризик')" :disable="!canRisk" data-guide-id="qciso-risk-add" data-testid="riskAdd" @click="openRisk()" />
        </div>
        <div class="medlink-card">
          <q-table :data="risks" :columns="riskColumns" row-key="id" dense flat :pagination="{ rowsPerPage: 25 }" :no-data-label="tr('Ризиків ще не внесено')" data-testid="riskTable">
            <template v-slot:body-cell-level="props"><q-td :props="props"><q-chip dense square :color="({ HIGH: 'red-2', MEDIUM: 'orange-2', LOW: 'green-2' })[props.row.level]">{{ props.row.score }}</q-chip></q-td></template>
            <template v-slot:body-cell-actions="props"><q-td :props="props" class="text-right"><q-btn flat dense round size="sm" icon="edit" :disable="!canRisk" @click="openRisk(props.row)" /><q-btn flat dense round size="sm" icon="delete" color="negative" :disable="!canRisk" @click="delRisk(props.row)" /></q-td></template>
          </q-table>
        </div>
      </q-tab-panel>
    </q-tab-panels>

    <q-dialog v-model="teaOpen"><q-card style="min-width: 420px"><q-card-section class="text-h6">{{ tr('Нова версія TEa') }}</q-card-section>
      <q-card-section class="q-gutter-sm">
        <q-input v-model="teaForm.testCode" dense outlined :label="tr('Показник (код) *')" data-guide-id="qciso-tea-test" />
        <q-select v-model="teaForm.analyzerId" :options="analyzerOptions" emit-value map-options clearable dense outlined :label="tr('Прилад (необов\'язково)')" />
        <q-input v-model.number="teaForm.teaPct" type="number" dense outlined label="TEa, % *" />
        <q-input v-model.number="teaForm.teaAbs" type="number" dense outlined clearable :label="tr('Абсолютна межа (одиниці показника)')" />
        <q-select v-model="teaForm.source" :options="teaSources" emit-value map-options dense outlined :label="tr('Джерело *')" />
        <q-input v-model="teaForm.comment" dense outlined :label="tr('Коментар')" />
      </q-card-section>
      <q-card-actions align="right"><q-btn flat :label="tr('Скасувати')" v-close-popup /><q-btn unelevated color="primary" :label="tr('Зберегти')" data-testid="teaSave" @click="saveTea" /></q-card-actions></q-card></q-dialog>

    <q-dialog v-model="calOpen"><q-card style="min-width: 420px"><q-card-section class="text-h6">{{ tr('Невизначеність калібратора (сертифікат)') }}</q-card-section>
      <q-card-section class="q-gutter-sm">
        <q-select v-model="calForm.analyzerId" :options="analyzerOptions" emit-value map-options dense outlined :label="tr('Прилад *')" />
        <q-input v-model="calForm.testCode" dense outlined :label="tr('Показник *')" />
        <q-input v-model="calForm.calibratorLot" dense outlined :label="tr('Лот калібратора *')" />
        <q-input v-model.number="calForm.expandedUncertaintyPct" type="number" dense outlined :label="tr('Розширена U, % *')" />
        <q-input v-model.number="calForm.coverageK" type="number" dense outlined label="k" />
      </q-card-section>
      <q-card-actions align="right"><q-btn flat :label="tr('Скасувати')" v-close-popup /><q-btn unelevated color="primary" :label="tr('Зберегти')" @click="saveCal" /></q-card-actions></q-card></q-dialog>

    <q-dialog v-model="riskOpen"><q-card style="min-width: 460px"><q-card-section class="text-h6">{{ tr('Ризик методики') }}</q-card-section>
      <q-card-section class="q-gutter-sm">
        <q-input v-model="riskForm.testCode" dense outlined :label="tr('Показник *')" />
        <q-select v-model="riskForm.analyzerId" :options="analyzerOptions" emit-value map-options clearable dense outlined :label="tr('Прилад')" />
        <q-input v-model="riskForm.risk" dense outlined type="textarea" autogrow :label="tr('Ризик *')" />
        <div class="row q-col-gutter-sm"><div class="col-6"><q-input v-model.number="riskForm.probability" type="number" min="1" max="5" dense outlined :label="tr('Ймовірність 1–5')" /></div><div class="col-6"><q-input v-model.number="riskForm.severity" type="number" min="1" max="5" dense outlined :label="tr('Наслідки 1–5')" /></div></div>
        <q-input v-model="riskForm.consequences" dense outlined :label="tr('Наслідки (опис)')" />
        <q-input v-model="riskForm.measures" dense outlined type="textarea" autogrow :label="tr('Заходи')" />
        <q-select v-model="riskForm.status" :options="['OPEN', 'MITIGATED', 'ACCEPTED', 'CLOSED']" dense outlined :label="tr('Статус')" />
      </q-card-section>
      <q-card-actions align="right"><q-btn flat :label="tr('Скасувати')" v-close-popup /><q-btn unelevated color="primary" :label="tr('Зберегти')" data-testid="riskSave" @click="saveRisk" /></q-card-actions></q-card></q-dialog>
  </div>
</template>

<script>
import apiMixin from '../../../mixins/apiMixin';
import { formatDateTime } from '../../../utils/format';
import { allows } from '../../../utils/resultRules';

/** Текст з підстановкою {0}, {1}… (у цій версії інтерфейс лише українською). */
const _tr = (text, params) => (params ? String(text).replace(/\{(\d+)\}/g, (m, i) => (params[i] == null ? '' : params[i])) : text);

export default {
  name: 'QcIsoPage',
  mixins: [apiMixin],
  data () {
    return {
      tab: 'sigma', analyzerId: null, testCode: '', analyzers: [],
      biasSource: 'QC', sigma: [], tea: [], teaHistory: false, uncertainty: [], includeBias: false, mauPct: null, lastReport: null,
      lambda: 0.2, lWidth: 3, subgroup: 1, ewma: null, zchart: null, rchart: null,
      from: '', to: '', retro: null, risks: [],
      teaOpen: false, teaForm: {}, calOpen: false, calForm: {}, riskOpen: false, riskForm: {},
      teaSources: [{ value: 'CLIA_2024', label: 'CLIA 2024' }, { value: 'RILIBAK', label: 'RiliBÄK' }, { value: 'EFLM_BV_OPTIMAL', label: _tr('EFLM БВ — оптимальна') }, { value: 'EFLM_BV_DESIRABLE', label: _tr('EFLM БВ — бажана') }, { value: 'EFLM_BV_MINIMUM', label: _tr('EFLM БВ — мінімальна') }, { value: 'MANUFACTURER', label: _tr('Вимога виробника') }, { value: 'OWN', label: _tr('Власна') }],
      zones: [
        { sigma: 6, color: '#2e7d32', points: '40,270 40,225 76,270', lx: 44, ly: 262 },
        { sigma: 4, color: '#f9a825', points: '76,270 40,225 40,140 180,270', lx: 90, ly: 250 },
        { sigma: 3, color: '#ef6c00', points: '180,270 40,140 40,10 270,10 400,140 400,270', lx: 300, ly: 200 }
      ],
      sigmaColumns: [
        { name: 'analyzer', label: _tr('Прилад'), field: 'analyzerName', align: 'left' },
        { name: 'test', label: _tr('Показник'), field: 'testCode', align: 'left', sortable: true },
        { name: 'level', label: _tr('Рівень'), field: r => (r.level || '').replace('LEVEL_', '').replace(/_/g, ' '), align: 'left' },
        { name: 'n', label: 'N', field: 'n', align: 'right' },
        { name: 'cv', label: 'CV, %', field: 'cvPct', align: 'right' },
        { name: 'tea', label: 'TEa, %', field: 'teaPct', align: 'right' },
        { name: 'bias', label: 'bias, %', field: 'biasPct', align: 'right' },
        { name: 'sigma', label: 'σ', align: 'left' },
        { name: 'cls', label: _tr('Клас'), field: 'classLabel', align: 'left' },
        { name: 'rules', label: _tr('Підказка правил'), align: 'left' }
      ],
      teaColumns: [
        { name: 't', label: _tr('Показник'), field: 'testCode', align: 'left', sortable: true },
        { name: 'pct', label: 'TEa, %', field: 'teaPct', align: 'right' },
        { name: 'abs', label: _tr('Абс. межа'), field: r => (r.teaAbs ? `${r.teaAbs} ${r.unit || ''}` : '—'), align: 'right' },
        { name: 'src', label: _tr('Джерело'), field: 'sourceLabel', align: 'left' },
        { name: 'from', label: _tr('Діє з'), field: r => formatDateTime(r.validFrom), align: 'left' },
        { name: 'by', label: _tr('Затвердив'), field: 'approvedByName', align: 'left' },
        { name: 'current', label: _tr('Стан'), align: 'left' }
      ],
      uncColumns: [
        { name: 'analyzer', label: _tr('Прилад'), field: 'analyzerName', align: 'left' },
        { name: 'test', label: _tr('Показник'), field: 'testCode', align: 'left' },
        { name: 'n', label: 'N', field: 'n', align: 'right' },
        { name: 'urw', label: 'u_Rw, %', field: 'uRwPct', align: 'right' },
        { name: 'ucal', label: 'u_cal, %', field: r => (r.uCalPct == null ? _tr('без u_cal') : r.uCalPct), align: 'right' },
        { name: 'ubias', label: 'u_bias, %', field: 'uBiasPct', align: 'right' },
        { name: 'uc', label: 'u_c, %', field: 'ucPct', align: 'right' },
        { name: 'u', label: 'U (k = 2), %', field: 'uPct', align: 'right' },
        { name: 'uu', label: _tr('U, од.'), field: 'uUnits', align: 'right' },
        { name: 'mau', label: 'MAU, %', field: 'mauPct', align: 'right' },
        { name: 'verdict', label: _tr('Висновок'), align: 'left' }
      ],
      rColumns: [{ name: 'i', label: '#', field: r => r.index + 1, align: 'left' }, { name: 'at', label: _tr('Час'), field: r => formatDateTime(r.at), align: 'left' }, { name: 'r', label: _tr('Розмах'), field: 'range', align: 'right' }, { name: 'o', label: _tr('За межами'), field: r => (r.outOfControl ? _tr('так') : ''), align: 'left' }],
      lookColumns: [
        { name: 'at', label: _tr('Порушення'), field: r => formatDateTime(r.violationAt), align: 'left' },
        { name: 'test', label: _tr('Показник'), field: 'testCode', align: 'left' },
        { name: 'rules', label: _tr('Правила'), field: r => r.rules.join(', '), align: 'left' },
        { name: 'win', label: _tr('Вікно'), field: r => formatDateTime(r.windowFrom) + ' — ' + formatDateTime(r.windowTo), align: 'left' },
        { name: 'n', label: _tr('Результатів пацієнтів'), field: 'patientResults', align: 'right' }
      ],
      riskColumns: [
        { name: 't', label: _tr('Показник'), field: 'testCode', align: 'left', sortable: true },
        { name: 'risk', label: _tr('Ризик'), field: 'risk', align: 'left' },
        { name: 'level', label: _tr('Оцінка'), align: 'left' },
        { name: 'measures', label: _tr('Заходи'), field: 'measures', align: 'left' },
        { name: 'status', label: _tr('Статус'), field: 'status', align: 'left' },
        { name: 'actions', label: '', align: 'right' }
      ]
    };
  },
  computed: {
    rights () { return this.$store.state.context.rights; },
    canRules () { return allows(this.rights, 'QcRulesApply'); },
    canTea () { return allows(this.rights, 'QcTeaManage'); },
    canUncertainty () { return allows(this.rights, 'QcUncertaintyManage'); },
    canRisk () { return allows(this.rights, 'QcRiskManage'); },
    analyzerOptions () { return this.analyzers.map(a => ({ value: a.id, label: a.name })); }
  },
  created () { this.init(); },
  methods: {
    tr: _tr,
    formatDateTime,
    async init () {
      try { this.analyzers = this.asList(await this.$api.getAnalyzers()); } catch (e) { this.analyzers = []; }
      this.reload();
    },
    params () { return { analyzerId: this.analyzerId, testCode: this.testCode }; },
    async reload () {
      this.loading = true;
      await Promise.allSettled([this.loadSigma(), this.loadTea(), this.loadUncertainty(), this.loadRetro(), this.loadRisks()]);
      this.loading = false;
    },
    async loadSigma () { try { this.sigma = (await this.$api.qcSigma({ ...this.params(), biasSource: this.biasSource })).rows || []; } catch (e) { this.notifyError(e); } },
    async loadTea () { try { this.tea = await this.$api.qcTea({ testCode: this.testCode, analyzerId: this.analyzerId, history: this.teaHistory }); } catch (e) { this.notifyError(e); } },
    async loadUncertainty () { try { this.uncertainty = (await this.$api.qcUncertainty({ ...this.params(), includeBias: this.includeBias, mauPct: this.mauPct })).rows || []; } catch (e) { this.notifyError(e); } },
    async loadRetro () { try { this.retro = await this.$api.qcRetrospective({ ...this.params(), from: this.from, to: this.to }); } catch (e) { this.notifyError(e); } },
    async loadRisks () { try { this.risks = await this.$api.qcRisks({ testCode: this.testCode, analyzerId: this.analyzerId }); } catch (e) { this.notifyError(e); } },
    sigmaUrl (format) { return this.$api.qcSigmaExportUrl({ ...this.params(), biasSource: this.biasSource, format }); },
    sigmaColor (c) { return ({ WORLD_CLASS: 'green-8', SIGMA_5: 'green-6', SIGMA_4: 'lime-8', SIGMA_3: 'orange-8', UNACCEPTABLE: 'red-8' })[c] || 'grey'; },
    async applyRules (row) {
      this.$q.dialog({ title: _tr('Застосувати правила'), message: _tr('Для {0} (σ = {1}) встановити набір {2}? Зміна записується в аудит.', [row.testCode, row.sigma, row.suggestion.rules.join('/')]), cancel: true }).onOk(async () => {
        const ok = await this.callApi(() => this.$api.applyQcRules(row.materialId, { sigma: row.sigma }), { success: _tr('Правила застосовано') });
        if (ok) this.loadSigma();
      });
    },
    async sigmaCapa (row) {
      const ok = await this.callApi(() => this.$api.qcSigmaCapa({ analyzerId: row.analyzerId, testCode: row.testCode, sigma: row.sigma }), { success: _tr('Запис CAPA створено') });
      return ok;
    },
    openTea () { this.teaForm = { testCode: this.testCode || '', analyzerId: this.analyzerId, teaPct: null, teaAbs: null, source: 'OWN', comment: '' }; this.teaOpen = true; },
    async saveTea () {
      const ok = await this.callApi(() => this.$api.createQcTea({ ...this.teaForm, teaAbs: this.teaForm.teaAbs || null }), { success: _tr('TEa збережено') });
      if (ok) { this.teaOpen = false; this.loadTea(); this.loadSigma(); }
    },
    async importTea () {
      const r = await this.callApi(() => this.$api.importQcTea());
      if (r) { this.notifyOk(_tr('Додано: {0}, пропущено: {1}', [r.added.length, r.skipped])); this.loadTea(); }
    },
    openCal () { this.calForm = { analyzerId: this.analyzerId, testCode: this.testCode, calibratorLot: '', expandedUncertaintyPct: null, coverageK: 2 }; this.calOpen = true; },
    async saveCal () {
      const ok = await this.callApi(() => this.$api.createCalibratorUncertainty(this.calForm), { success: _tr('Збережено') });
      if (ok) { this.calOpen = false; this.loadUncertainty(); }
    },
    async makeReport () {
      const r = await this.callApi(() => this.$api.createUncertaintyReport({ ...this.params(), includeBias: this.includeBias, mauPct: this.mauPct }), { success: _tr('Звіт сформовано й підписано') });
      if (r) this.lastReport = r;
    },
    xs (i, n) { return 10 + (n <= 1 ? 200 : (400 * i) / (n - 1)); },
    yEwma (v) {
      const e = this.ewma; const span = (e.upper - e.lower) * 1.6 || 1; const mid = e.center;
      return 65 - ((v - mid) / span) * 120;
    },
    yz (z) { return 65 - (Math.max(-4, Math.min(4, z)) / 4) * 60; },
    async loadCharts () {
      const base = { analyzerId: this.analyzerId, testCode: this.testCode };
      this.ewma = null; this.zchart = null; this.rchart = null;
      try { this.ewma = await this.$api.qcEwma({ ...base, lambda: this.lambda, l: this.lWidth }); } catch (e) { this.notifyError(e); }
      try { this.zchart = await this.$api.qcZChart(base); } catch (e) { this.notifyError(e); }
      try { this.rchart = await this.$api.qcRangeChart({ ...base, subgroupSize: this.subgroup }); } catch (e) { this.notifyError(e); }
    },
    openRisk (row) {
      this.riskForm = row ? { ...row } : { testCode: this.testCode || '', analyzerId: this.analyzerId, risk: '', probability: 3, severity: 3, status: 'OPEN' };
      this.riskOpen = true;
    },
    async saveRisk () {
      const ok = await this.callApi(() => this.$api.saveQcRisk(this.riskForm.id, this.riskForm), { success: _tr('Ризик збережено') });
      if (ok) { this.riskOpen = false; this.loadRisks(); }
    },
    async delRisk (row) {
      this.$q.dialog({ title: _tr('Видалити ризик?'), message: row.risk, cancel: true }).onOk(async () => {
        await this.callApi(() => this.$api.deleteQcRisk(row.id), { success: _tr('Видалено') });
        this.loadRisks();
      });
    }
  }
};
</script>

<style scoped>
.decision-chart { width: 100%; max-width: 560px; height: auto; }
</style>
