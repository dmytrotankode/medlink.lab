<template>
  <div class="eqa-page" data-testid="eqaPage">
    <page-header :title="tr('Зовнішня оцінка якості (ЗОЯ)')" icon="fas fa-globe-europe" :subtitle="tr('Програми й раунди ЗОЯ, оцінка z-score / SDI, альтернативна оцінка, зіставність приладів, верифікація методик, річний звіт')" :breadcrumbs="[{ label: tr('Контроль якості'), to: { name: 'lab-qc' } }, { label: tr('ЗОЯ') }]">
      <q-btn flat dense color="primary" icon="refresh" :label="tr('Оновити')" :loading="loading" @click="reload" />
    </page-header>

    <div v-if="reminders.overdue.length || reminders.dueSoon.length" class="medlink-card q-pa-sm q-mb-sm" data-guide-id="eqa-reminders" data-testid="eqaReminders">
      <div v-for="r in reminders.overdue" :key="r.id" class="text-negative"><q-icon name="error" /> {{ tr('Раунд {0} ({1}) прострочено на {2} дн.', [r.roundNumber, r.programName, r.daysOverdue]) }}</div>
      <div v-for="r in reminders.dueSoon" :key="r.id" class="text-orange-9"><q-icon name="alarm" /> {{ tr('Раунд {0} ({1}): подати до {2} (залишилось {3} дн.)', [r.roundNumber, r.programName, formatDateTime(r.dueAt), r.daysLeft]) }}</div>
    </div>

    <q-tabs v-model="tab" dense align="left" class="text-grey-8 medlink-card bg-white" active-color="primary" indicator-color="primary" data-guide-id="eqa-tabs">
      <q-tab name="programs" icon="assignment" :label="tr('Програми')" data-testid="tab-programs" />
      <q-tab name="rounds" icon="event_note" :label="tr('Раунди')" data-testid="tab-rounds" />
      <q-tab name="alt" icon="swap_horiz" :label="tr('Альтернативна оцінка')" data-testid="tab-alt" />
      <q-tab name="comp" icon="compare_arrows" :label="tr('Зіставність приладів')" data-testid="tab-comp" />
      <q-tab name="valid" icon="fact_check" :label="tr('Верифікація методик')" data-testid="tab-valid" />
      <q-tab name="annual" icon="summarize" :label="tr('Річний звіт')" data-testid="tab-annual" />
    </q-tabs>

    <q-tab-panels v-model="tab" animated class="bg-transparent q-mt-sm">
      <!-- Програми -->
      <q-tab-panel name="programs" class="q-pa-none">
        <div class="medlink-card q-pa-sm q-mb-sm text-right"><q-btn unelevated dense color="primary" icon="add" :label="tr('Нова програма')" :disable="!canManage" data-guide-id="eqa-program-add" data-testid="programAdd" @click="openProgram" /></div>
        <div class="medlink-card">
          <q-table :data="programs" :columns="programColumns" row-key="id" dense flat :pagination="{ rowsPerPage: 25 }" :no-data-label="tr('Програм ще не зареєстровано')" data-testid="programTable">
            <template v-slot:body-cell-analytes="props"><q-td :props="props">{{ props.row.analytes.map(a => testTitle(a)).join(', ') }}</q-td></template>
          </q-table>
        </div>
      </q-tab-panel>

      <!-- Раунди -->
      <q-tab-panel name="rounds" class="q-pa-none">
        <div class="medlink-card q-pa-sm q-mb-sm text-right"><q-btn unelevated dense color="primary" icon="add" :label="tr('Новий раунд')" :disable="!canManage" data-guide-id="eqa-round-add" data-testid="roundAdd" @click="openRound" /></div>
        <div class="medlink-card q-mb-sm">
          <q-table :data="rounds" :columns="roundColumns" row-key="id" dense flat :pagination="{ rowsPerPage: 15 }" :no-data-label="tr('Раундів ще немає')" data-testid="roundTable">
            <template v-slot:body-cell-status="props"><q-td :props="props"><q-chip dense square :color="props.row.overdue ? 'red-2' : 'grey-3'">{{ props.row.overdue ? tr('прострочено') : props.row.statusLabel }}</q-chip></q-td></template>
            <template v-slot:body-cell-actions="props"><q-td :props="props" class="text-right"><q-btn flat dense color="primary" :label="tr('Відкрити')" data-guide-id="eqa-round-open" @click="openRoundDetail(props.row.id)" /></q-td></template>
          </q-table>
        </div>
        <div v-if="round" class="medlink-card q-pa-sm" data-testid="roundDetail">
          <div class="row items-center q-mb-sm">
            <div class="text-subtitle1 col">{{ tr('Раунд {0} · {1} ·', [round.roundNumber, round.programName]) }} <b>{{ round.statusLabel }}</b> {{ tr('· подати до {0}', [formatDateTime(round.dueAt)]) }}</div>
            <q-btn flat dense color="primary" icon="send" :label="tr('Подано провайдеру')" :disable="!canEnter || round.status !== 'OPEN'" data-guide-id="eqa-submit" @click="submitRound" />
            <q-btn flat dense color="primary" icon="rule" :label="tr('Звіт провайдера (CSV)')" :disable="!canEvaluate || round.status === 'CLOSED'" data-guide-id="eqa-import" @click="csvOpen = true" />
            <q-btn flat dense color="green-8" icon="lock" :label="tr('Закрити раунд')" :disable="!canEvaluate || round.status === 'CLOSED'" data-guide-id="eqa-close" @click="closeRound" />
          </div>
          <div v-if="round.nonconformities.length" class="q-mb-sm text-negative">CAPA: <span v-for="n in round.nonconformities" :key="n.id" class="q-mr-sm">{{ n.number }} ({{ n.statusLabel }})</span></div>
          <div v-for="s in round.samples" :key="s.id" class="q-mb-sm">
            <div class="text-weight-medium">{{ tr('Зразок {0} · штрихкод {1}', [s.sampleCode, s.barcode]) }}</div>
            <q-markup-table dense flat>
              <thead><tr><th class="text-left">{{ tr('Показник') }}</th><th>{{ tr('Наш результат') }}</th><th>{{ tr('Приписане') }}</th><th>{{ tr('Група: середнє') }}</th><th>{{ tr('Учасників') }}</th><th>z</th><th class="text-left" style="width: 190px">{{ tr('Позиція серед групи') }}</th><th>SDI</th><th>{{ tr('Відхилення, %') }}</th><th>TEa, %</th><th class="text-left">{{ tr('Оцінка') }}</th></tr></thead>
              <tbody>
                <tr v-for="r in s.results" :key="r.id">
                  <td class="text-left">{{ testTitle(r) }}</td>
                  <td><q-input v-if="canEnter && round.status === 'OPEN'" :value="r.measuredValue" type="number" dense borderless style="width: 90px" @change="v => setResult(r, v)" /><span v-else>{{ r.measuredValue }}</span> <small v-if="r.valueSource === 'CONNECTOR'">{{ tr('(прилад)') }}</small></td>
                  <td>{{ r.assignedValue }}</td><td>{{ r.peerMean }}</td><td>{{ r.participants }}</td><td>{{ r.zScore }}</td>
                  <td class="text-left" data-testid="eqaZBar">
                    <svg v-if="r.zScore !== null && r.zScore !== undefined" viewBox="0 0 160 18" width="160" height="18" role="img" :aria-label="'z = ' + r.zScore">
                      <rect x="0" y="4" width="160" height="10" fill="#fdecea" /><rect x="32" y="4" width="96" height="10" fill="#fff4d6" /><rect x="64" y="4" width="32" height="10" fill="#e3f5e7" />
                      <line x1="80" y1="2" x2="80" y2="16" stroke="#4274A7" stroke-width="1.5" />
                      <circle :cx="Math.max(4, Math.min(156, 80 + r.zScore * 20))" cy="9" r="4.5" :fill="Math.abs(r.zScore) > 3 ? '#d04f45' : Math.abs(r.zScore) > 2 ? '#e6a700' : '#21ba45'" stroke="#fff" />
                    </svg>
                  </td><td>{{ r.sdi }}</td><td>{{ r.deviationPct }}</td><td>{{ r.teaPct }}</td>
                  <td class="text-left"><q-chip dense square :color="evalColor(r.evaluation)">{{ r.evaluationLabel }}</q-chip></td>
                </tr>
              </tbody>
            </q-markup-table>
          </div>
        </div>
      </q-tab-panel>

      <!-- Альтернативна оцінка -->
      <q-tab-panel name="alt" class="q-pa-none">
        <div class="medlink-card q-pa-sm q-mb-sm text-right"><q-btn unelevated dense color="primary" icon="add" :label="tr('Нова оцінка')" :disable="!canManage" data-guide-id="eqa-alt-add" data-testid="altAdd" @click="openAlt" /></div>
        <div class="medlink-card">
          <q-table :data="alternatives" :columns="altColumns" row-key="id" dense flat :pagination="{ rowsPerPage: 25 }" :no-data-label="tr('Альтернативних оцінок ще немає')" data-testid="altTable" />
        </div>
      </q-tab-panel>

      <!-- Зіставність -->
      <q-tab-panel name="comp" class="q-pa-none">
        <div class="medlink-card q-pa-sm q-mb-sm text-right"><q-btn unelevated dense color="primary" icon="add" :label="tr('Нове дослідження')" :disable="!canCompare" data-guide-id="eqa-comp-add" data-testid="compAdd" @click="openComp" /></div>
        <div class="medlink-card q-mb-sm">
          <q-table :data="studies" :columns="studyColumns" row-key="id" dense flat :pagination="{ rowsPerPage: 15 }" :no-data-label="tr('Досліджень ще немає')" data-testid="studyTable">
            <template v-slot:body-cell-actions="props"><q-td :props="props" class="text-right"><q-btn flat dense color="primary" :label="tr('Відкрити')" data-guide-id="eqa-comp-open" @click="openStudy(props.row.id)" /></q-td></template>
          </q-table>
        </div>
        <div v-if="study" class="medlink-card q-pa-sm" data-testid="studyDetail">
          <div class="text-subtitle1">{{ tr('{0} · критерій |різниця| ≤ {1} % ({2}) · стан:', [study.testCode, study.criterionPct, study.criterionSource]) }} <b>{{ study.status | status }}</b></div>
          <div class="row q-col-gutter-sm q-my-sm items-center" v-if="study.status === 'PLANNED'">
            <div class="col-12 col-md-4"><q-input v-model="pullBarcodes" dense outlined :label="tr('Штрихкоди зразків (через кому)')" data-guide-id="eqa-comp-pull-input" /></div>
            <div class="col-auto"><q-btn flat dense color="primary" :label="tr('Підтягнути з ЛІС')" :disable="!canCompare" data-guide-id="eqa-comp-pull" @click="pull" /></div>
            <div class="col-12 col-md-2"><q-input v-model="newValue.sampleLabel" dense outlined :label="tr('Зразок')" /></div>
            <div class="col-12 col-md-3"><q-select v-model="newValue.analyzerId" :options="studyAnalyzerOptions" emit-value map-options dense outlined :label="tr('Прилад')" /></div>
            <div class="col-6 col-md-1"><q-input v-model.number="newValue.value" type="number" dense outlined :label="tr('Значення')" /></div>
            <div class="col-auto"><q-btn flat dense color="primary" icon="add" :disable="!canCompare" @click="addValue" /></div>
          </div>
          <q-markup-table dense flat>
            <thead><tr><th class="text-left">{{ tr('Зразок') }}</th><th>{{ tr('Порівняльний') }}</th><th v-for="a in study.analyzers" :key="a.id">{{ tr('{0}: значення (різниця %)', [a.name]) }}</th></tr></thead>
            <tbody>
              <tr v-for="s in study.samples" :key="s.sampleLabel">
                <td class="text-left">{{ s.sampleLabel }}</td><td>{{ s.referenceValue }}</td>
                <td v-for="v in s.values" :key="v.analyzerId" :class="v.exceeds ? 'bg-red-1 text-negative' : ''">{{ v.value }} <small v-if="v.diffPct != null">({{ v.diffPct }} %)</small></td>
              </tr>
            </tbody>
          </q-markup-table>
          <div v-for="c in study.comparisons" :key="c.analyzerId" class="q-mt-sm text-caption">
            {{ tr('Бланд-Альтман: n = {0}, середня різниця {1}, межі узгодженості {2} … {3}', [c.blandAltman.n, c.blandAltman.meanDiff, c.blandAltman.lowerLoa, c.blandAltman.upperLoa]) }}
            <span v-if="c.passingBablok"> {{ tr('· Пассінг-Баблок: y = {0}·x + {1}', [c.passingBablok.slope, c.passingBablok.intercept]) }}</span>
          </div>
          <div class="q-mt-sm"><q-btn unelevated color="primary" icon="gavel" :label="tr('Висновок') + (study.suggestedConclusion ? ': ' + (study.suggestedConclusion === 'ACCEPTABLE' ? tr('прийнятно') : tr('неприйнятно')) : '')" :disable="!canCompare || study.status !== 'PLANNED'" data-guide-id="eqa-comp-conclude" @click="conclude" /></div>
        </div>
      </q-tab-panel>

      <!-- Верифікація методик -->
      <q-tab-panel name="valid" class="q-pa-none">
        <div class="medlink-card q-pa-sm q-mb-sm text-right"><q-btn unelevated dense color="primary" icon="add" :label="tr('Нова верифікація')" :disable="!canValidate" data-guide-id="eqa-valid-add" data-testid="validAdd" @click="openValid" /></div>
        <div class="medlink-card">
          <q-table :data="validations" :columns="validColumns" row-key="id" dense flat :pagination="{ rowsPerPage: 25 }" :no-data-label="tr('Записів верифікації ще немає')" data-testid="validTable">
            <template v-slot:body-cell-actions="props"><q-td :props="props" class="text-right"><q-btn v-if="props.row.status === 'IN_PROGRESS'" flat dense color="green-8" :label="tr('Завершити')" :disable="!canValidate" data-guide-id="eqa-valid-complete" @click="completeValid(props.row)" /></q-td></template>
          </q-table>
        </div>
      </q-tab-panel>

      <!-- Річний звіт -->
      <q-tab-panel name="annual" class="q-pa-none">
        <div class="medlink-card q-pa-sm q-mb-sm row items-center q-col-gutter-sm">
          <div class="col-6 col-md-2"><q-input v-model.number="year" type="number" dense outlined :label="tr('Рік')" @change="loadAnnual" data-guide-id="eqa-annual-year" /></div>
          <div class="col text-right"><q-btn flat dense color="primary" icon="download" label="XLSX" type="a" :href="$api.eqaAnnualReportUrl(year, 'xlsx')" target="_blank" /><q-btn flat dense color="primary" icon="picture_as_pdf" label="PDF" type="a" :href="$api.eqaAnnualReportUrl(year, 'pdf')" target="_blank" /></div>
        </div>
        <div v-if="annual" class="medlink-card q-pa-sm" data-testid="annualReport">
          <q-table :data="annual.analytes" :columns="annualColumns" row-key="testCode" dense flat :pagination="{ rowsPerPage: 25 }" :no-data-label="tr('Оцінених результатів за рік немає')" />
          <div class="q-mt-sm"><b>{{ tr('Показники без оцінки:') }}</b> {{ annual.notAssessed.length ? annual.notAssessed.join(', ') : tr('немає') }}</div>
          <div><b>CAPA:</b> {{ annual.capa.length ? annual.capa.map(c => c.number + ' (' + c.statusLabel + ')').join('; ') : tr('немає') }}</div>
        </div>
      </q-tab-panel>
    </q-tab-panels>

    <q-dialog v-model="programOpen"><q-card style="min-width: 480px"><q-card-section class="text-h6">{{ tr('Програма ЗОЯ') }}</q-card-section>
      <q-card-section class="q-gutter-sm">
        <q-input v-model="program.provider" dense outlined :label="tr('Провайдер *')" /><q-input v-model="program.name" dense outlined :label="tr('Назва програми *')" />
        <q-input v-model="program.participantId" dense outlined :label="tr('Номер учасника')" /><q-input v-model="program.contractNumber" dense outlined :label="tr('Договір')" />
        <div class="text-caption">{{ tr('Аналіти (показник[:ID приладу][:код провайдера][:коефіцієнт]) — по одному в рядку:') }}</div>
        <q-input v-model="program.analytesText" type="textarea" dense outlined autogrow data-guide-id="eqa-program-analytes" />
      </q-card-section>
      <q-card-actions align="right"><q-btn flat :label="tr('Скасувати')" v-close-popup /><q-btn unelevated color="primary" :label="tr('Зберегти')" data-testid="programSave" @click="saveProgram" /></q-card-actions></q-card></q-dialog>

    <q-dialog v-model="roundOpen"><q-card style="min-width: 420px"><q-card-section class="text-h6">{{ tr('Новий раунд') }}</q-card-section>
      <q-card-section class="q-gutter-sm">
        <q-select v-model="roundForm.programId" :options="programs.map(p => ({ value: p.id, label: p.name }))" emit-value map-options dense outlined :label="tr('Програма *')" />
        <q-input v-model="roundForm.roundNumber" dense outlined :label="tr('Номер раунду *')" /><q-input v-model="roundForm.dueAt" type="date" dense outlined :label="tr('Кінцевий термін подання *')" />
        <q-input v-model="roundForm.samples" dense outlined :label="tr('Коди зразків (через кому) *')" />
      </q-card-section>
      <q-card-actions align="right"><q-btn flat :label="tr('Скасувати')" v-close-popup /><q-btn unelevated color="primary" :label="tr('Створити')" data-testid="roundSave" @click="saveRound" /></q-card-actions></q-card></q-dialog>

    <q-dialog v-model="csvOpen"><q-card style="min-width: 560px"><q-card-section class="text-h6">{{ tr('Звіт провайдера (CSV)') }}</q-card-section>
      <q-card-section><div class="text-caption q-mb-sm">{{ tr('Колонки: sampleCode;analyte;assigned;sigmaPt;peerMean;peerSd;participants;providerEvaluation. Значення — в одиницях провайдера.') }}</div><q-input v-model="csv" type="textarea" dense outlined rows="8" data-guide-id="eqa-csv" /></q-card-section>
      <q-card-actions align="right"><q-btn flat :label="tr('Скасувати')" v-close-popup /><q-btn unelevated color="primary" :label="tr('Оцінити')" data-testid="csvSave" @click="importCsv" /></q-card-actions></q-card></q-dialog>

    <q-dialog v-model="altOpen"><q-card style="min-width: 480px"><q-card-section class="text-h6">{{ tr('Альтернативна оцінка') }}</q-card-section>
      <q-card-section class="q-gutter-sm">
        <q-input v-model="alt.testCode" dense outlined :label="tr('Показник *')" />
        <q-select v-model="alt.assessmentType" :options="altTypes" emit-value map-options dense outlined :label="tr('Тип *')" />
        <q-input v-model="alt.partner" dense outlined :label="tr('Партнер / метод')" />
        <div class="text-caption">{{ tr('Зразки (код;наш;референтний) — по одному в рядку:') }}</div>
        <q-input v-model="alt.samplesText" type="textarea" dense outlined autogrow />
      </q-card-section>
      <q-card-actions align="right"><q-btn flat :label="tr('Скасувати')" v-close-popup /><q-btn unelevated color="primary" :label="tr('Зберегти')" data-testid="altSave" @click="saveAlt" /></q-card-actions></q-card></q-dialog>

    <q-dialog v-model="compOpen"><q-card style="min-width: 440px"><q-card-section class="text-h6">{{ tr('Дослідження зіставності') }}</q-card-section>
      <q-card-section class="q-gutter-sm">
        <q-input v-model="comp.testCode" dense outlined :label="tr('Показник *')" />
        <q-select v-model="comp.referenceAnalyzerId" :options="analyzerOptions" emit-value map-options dense outlined :label="tr('Порівняльний прилад *')" />
        <q-select v-model="comp.analyzerIds" :options="analyzerOptions" emit-value map-options multiple use-chips dense outlined :label="tr('Інші прилади *')" />
        <q-select v-model="comp.kind" :options="['PERIODIC', 'VALIDATION', 'AFTER_REPAIR', 'AFTER_REAGENT_CHANGE']" dense outlined :label="tr('Тип')" />
      </q-card-section>
      <q-card-actions align="right"><q-btn flat :label="tr('Скасувати')" v-close-popup /><q-btn unelevated color="primary" :label="tr('Створити')" data-testid="compSave" @click="saveComp" /></q-card-actions></q-card></q-dialog>

    <q-dialog v-model="validOpen"><q-card style="min-width: 480px"><q-card-section class="text-h6">{{ tr('Верифікація / валідація методики') }}</q-card-section>
      <q-card-section class="q-gutter-sm">
        <q-input v-model="valid.testCode" dense outlined :label="tr('Показник *')" />
        <q-select v-model="valid.analyzerId" :options="analyzerOptions" emit-value map-options clearable dense outlined :label="tr('Прилад')" />
        <q-select v-model="valid.subject" :options="['NEW_METHOD', 'NEW_ANALYZER', 'NEW_REAGENT_LOT', 'AFTER_REPAIR', 'MODIFICATION']" dense outlined :label="tr('Предмет')" />
        <div class="text-caption">{{ tr('Параметри (назва;виміряне;критерій;LE|GE) — по одному в рядку:') }}</div>
        <q-input v-model="valid.parametersText" type="textarea" dense outlined autogrow data-guide-id="eqa-valid-params" />
      </q-card-section>
      <q-card-actions align="right"><q-btn flat :label="tr('Скасувати')" v-close-popup /><q-btn unelevated color="primary" :label="tr('Зберегти')" data-testid="validSave" @click="saveValid" /></q-card-actions></q-card></q-dialog>
  </div>
</template>

<script>
import apiMixin from '../../../mixins/apiMixin';
import testNamesMixin from '../../../mixins/testNamesMixin';
import { formatDateTime } from '../../../utils/format';
import { allows } from '../../../utils/resultRules';

/** Текст з підстановкою {0}, {1}… (у цій версії інтерфейс лише українською). */
const _tr = (text, params) => (params ? String(text).replace(/\{(\d+)\}/g, (m, i) => (params[i] == null ? '' : params[i])) : text);

export default {
  name: 'EqaPage',
  mixins: [apiMixin, testNamesMixin],
  data () {
    return {
      tab: 'programs', analyzers: [], reminders: { overdue: [], dueSoon: [] },
      programs: [], rounds: [], round: null, alternatives: [], studies: [], study: null, validations: [], annual: null, year: new Date().getFullYear(),
      programOpen: false, program: {}, roundOpen: false, roundForm: {}, csvOpen: false, csv: '', altOpen: false, alt: {}, compOpen: false, comp: {}, validOpen: false, valid: {},
      pullBarcodes: '', newValue: { sampleLabel: '', analyzerId: null, value: null },
      altTypes: [{ value: 'SAMPLE_EXCHANGE', label: _tr('Обмін зразками') }, { value: 'ARCHIVED_RETEST', label: _tr('Архівні зразки') }, { value: 'REFERENCE_METHOD', label: _tr('Референтний метод') }, { value: 'CLINICAL_CORRELATION', label: _tr('Клінічна кореляція') }],
      programColumns: [
        { name: 'provider', label: _tr('Провайдер'), field: 'provider', align: 'left' }, { name: 'name', label: _tr('Програма'), field: 'name', align: 'left' },
        { name: 'pid', label: _tr('Номер учасника'), field: 'participantId', align: 'left' }, { name: 'analytes', label: _tr('Аналіти'), align: 'left' }
      ],
      roundColumns: [
        { name: 'no', label: _tr('Раунд'), field: 'roundNumber', align: 'left' }, { name: 'prog', label: _tr('Програма'), field: 'programName', align: 'left' },
        { name: 'due', label: _tr('Подати до'), field: r => formatDateTime(r.dueAt), align: 'left' }, { name: 'status', label: _tr('Стан'), align: 'left' },
        { name: 'ev', label: _tr('Результатів / виміряно'), field: r => `${r.results} / ${r.measured}`, align: 'left' }, { name: 'actions', label: '', align: 'right' }
      ],
      altColumns: [
        { name: 't', label: _tr('Показник'), field: 'testCode', align: 'left' }, { name: 'type', label: _tr('Тип'), field: 'typeLabel', align: 'left' },
        { name: 'p', label: _tr('Партнер'), field: 'partner', align: 'left' }, { name: 'c', label: _tr('Критерій'), field: 'criterion', align: 'left' },
        { name: 'r', label: _tr('Висновок'), field: 'conclusionLabel', align: 'left' }
      ],
      studyColumns: [
        { name: 't', label: _tr('Показник'), field: 'testCode', align: 'left' }, { name: 'k', label: _tr('Тип'), field: 'kind', align: 'left' },
        { name: 's', label: _tr('Стан'), field: 'status', align: 'left' }, { name: 'n', label: _tr('Наступне'), field: r => formatDateTime(r.nextDueAt), align: 'left' }, { name: 'actions', label: '', align: 'right' }
      ],
      validColumns: [
        { name: 't', label: _tr('Показник'), field: 'testCode', align: 'left' }, { name: 'k', label: _tr('Тип'), field: 'kind', align: 'left' }, { name: 'sub', label: _tr('Предмет'), field: 'subject', align: 'left' },
        { name: 's', label: _tr('Стан'), field: 'status', align: 'left' }, { name: 'actions', label: '', align: 'right' }
      ],
      annualColumns: [
        { name: 't', label: _tr('Показник'), field: 'testCode', align: 'left' }, { name: 'a', label: _tr('Прилад'), field: 'analyzerName', align: 'left' },
        { name: 'e', label: _tr('Оцінено'), field: 'evaluated', align: 'right' }, { name: 'sat', label: _tr('Задовільно'), field: 'satisfactory', align: 'right' },
        { name: 'q', label: _tr('Сумнівно'), field: 'questionable', align: 'right' }, { name: 'u', label: _tr('Незадовільно'), field: 'unsatisfactory', align: 'right' },
        { name: 'pct', label: _tr('% задовільних'), field: 'satisfactoryPct', align: 'right' },
        { name: 'z', label: _tr('z за раундами'), field: r => r.zScores.map(z => z.roundNumber + ': ' + z.z).join('; '), align: 'left' }
      ]
    };
  },
  computed: {
    rights () { return this.$store.state.context.rights; },
    canManage () { return allows(this.rights, 'EqaManage'); },
    canEnter () { return allows(this.rights, 'EqaResultEnter'); },
    canEvaluate () { return allows(this.rights, 'EqaEvaluate'); },
    canCompare () { return allows(this.rights, 'ComparabilityManage'); },
    canValidate () { return allows(this.rights, 'MethodValidationManage'); },
    analyzerOptions () { return this.analyzers.map(a => ({ value: a.id, label: a.name })); },
    studyAnalyzerOptions () { return this.study ? [{ value: this.study.referenceAnalyzerId, label: (this.study.referenceAnalyzerName || _tr('Порівняльний')) }, ...this.study.analyzers.map(a => ({ value: a.id, label: a.name }))] : []; }
  },
  created () { this.init(); },
  methods: {
    tr: _tr,
    formatDateTime,
    async init () {
      try { this.analyzers = this.asList(await this.$api.getAnalyzers()); } catch (e) { this.analyzers = []; }
      this.reload();
    },
    async reload () {
      this.loading = true;
      await Promise.allSettled([this.loadPrograms(), this.loadRounds(), this.loadAlt(), this.loadStudies(), this.loadValid(), this.loadAnnual(), this.loadReminders()]);
      this.loading = false;
    },
    async loadReminders () { try { this.reminders = await this.$api.eqaReminders(); } catch (e) { /* без нагадувань */ } },
    async loadPrograms () { try { this.programs = await this.$api.eqaPrograms(); } catch (e) { this.notifyError(e); } },
    async loadRounds () { try { this.rounds = await this.$api.eqaRounds(); } catch (e) { this.notifyError(e); } },
    async loadAlt () { try { this.alternatives = await this.$api.eqaAlternatives(); } catch (e) { this.notifyError(e); } },
    async loadStudies () { try { this.studies = await this.$api.comparabilityStudies(); } catch (e) { this.notifyError(e); } },
    async loadValid () { try { this.validations = await this.$api.methodValidations(); } catch (e) { this.notifyError(e); } },
    async loadAnnual () { try { this.annual = await this.$api.eqaAnnualReport(this.year); } catch (e) { this.notifyError(e); } },
    evalColor (e) { return ({ SATISFACTORY: 'green-2', QUESTIONABLE: 'orange-2', UNSATISFACTORY: 'red-2' })[e] || 'grey-3'; },
    lines (t) { return (t || '').split('\n').map(l => l.trim()).filter(Boolean); },
    // програми
    openProgram () { this.program = { provider: '', name: '', participantId: '', contractNumber: '', analytesText: '' }; this.programOpen = true; },
    async saveProgram () {
      const analytes = this.lines(this.program.analytesText).map(l => { const [testCode, analyzerId, code, factor] = l.split(':'); return { testCode, analyzerId: analyzerId || null, providerAnalyteCode: code || null, conversionFactor: factor ? Number(factor) : null }; });
      const ok = await this.callApi(() => this.$api.saveEqaProgram(null, { ...this.program, analytes }), { success: _tr('Програму збережено') });
      if (ok) { this.programOpen = false; this.loadPrograms(); }
    },
    // раунди
    openRound () { this.roundForm = { programId: null, roundNumber: '', dueAt: '', samples: '' }; this.roundOpen = true; },
    async saveRound () {
      const f = this.roundForm;
      const ok = await this.callApi(() => this.$api.createEqaRound({ programId: f.programId, roundNumber: f.roundNumber, dueAt: f.dueAt, sampleCodes: f.samples.split(',').map(s => s.trim()).filter(Boolean) }), { success: _tr('Раунд створено') });
      if (ok) { this.roundOpen = false; this.loadRounds(); this.loadReminders(); this.round = ok; }
    },
    async openRoundDetail (id) { this.round = await this.callApi(() => this.$api.eqaRound(id)); },
    async setResult (r, v) { const x = await this.callApi(() => this.$api.setEqaResult(r.id, { measuredValue: v === '' || v == null ? null : Number(v) }), { loading: false }); if (x) this.round = x; },
    async submitRound () { const x = await this.callApi(() => this.$api.submitEqaRound(this.round.id), { success: _tr('Позначено «подано провайдеру»') }); if (x) { this.round = x; this.loadRounds(); this.loadReminders(); } },
    async importCsv () {
      const x = await this.callApi(() => this.$api.importEqaEvaluation(this.round.id, { csv: this.csv, inProviderUnits: true }), { success: _tr('Оцінку виконано') });
      if (x) { this.round = x; this.csvOpen = false; this.loadRounds(); }
    },
    closeRound () {
      this.$q.dialog({ title: _tr('Закрити раунд'), message: _tr('Якщо є незакриті записи CAPA — вкажіть обґрунтування «не потребує дій»:'), prompt: { model: '', type: 'text' }, cancel: true }).onOk(async j => {
        const x = await this.callApi(() => this.$api.closeEqaRound(this.round.id, { justification: j || null }), { success: _tr('Раунд закрито') });
        if (x) { this.round = x; this.loadRounds(); }
      });
    },
    // альтернативна оцінка
    openAlt () { this.alt = { testCode: '', assessmentType: 'SAMPLE_EXCHANGE', partner: '', samplesText: '' }; this.altOpen = true; },
    async saveAlt () {
      const samples = this.lines(this.alt.samplesText).map(l => { const [code, our, ref] = l.split(';'); return { code, ourValue: Number(our), referenceValue: Number(ref) }; });
      const ok = await this.callApi(() => this.$api.saveEqaAlternative(null, { testCode: this.alt.testCode, assessmentType: this.alt.assessmentType, partner: this.alt.partner, samples }), { success: _tr('Збережено') });
      if (ok) { this.altOpen = false; this.loadAlt(); }
    },
    // зіставність
    openComp () { this.comp = { testCode: '', referenceAnalyzerId: null, analyzerIds: [], kind: 'PERIODIC' }; this.compOpen = true; },
    async saveComp () {
      const ok = await this.callApi(() => this.$api.createComparabilityStudy(this.comp), { success: _tr('Дослідження створено') });
      if (ok) { this.compOpen = false; this.loadStudies(); this.study = ok; }
    },
    async openStudy (id) { this.study = await this.callApi(() => this.$api.comparabilityStudy(id)); },
    async pull () {
      const r = await this.callApi(() => this.$api.pullComparability(this.study.id, { barcodes: this.pullBarcodes.split(',').map(s => s.trim()).filter(Boolean) }));
      if (r) this.study = r.study;
    },
    async addValue () {
      const x = await this.callApi(() => this.$api.setComparabilityValue(this.study.id, this.newValue), { loading: false });
      if (x) this.study = x;
    },
    async conclude () {
      const x = await this.callApi(() => this.$api.concludeComparability(this.study.id, {}), { success: _tr('Висновок зафіксовано й підписано') });
      if (x) { this.study = x; this.loadStudies(); }
    },
    // валідація
    openValid () { this.valid = { testCode: '', analyzerId: null, subject: 'NEW_METHOD', parametersText: '' }; this.validOpen = true; },
    async saveValid () {
      const parameters = this.lines(this.valid.parametersText).map(l => { const [parameter, measured, acceptance, comparison] = l.split(';'); return { parameter: (parameter || '').trim(), label: (parameter || '').trim(), measured: Number(measured), acceptance: Number(acceptance), comparison: comparison || 'LE' }; });
      const ok = await this.callApi(() => this.$api.saveMethodValidation(null, { kind: 'VERIFICATION', subject: this.valid.subject, testCode: this.valid.testCode, analyzerId: this.valid.analyzerId, parameters }), { success: _tr('Запис збережено') });
      if (ok) { this.validOpen = false; this.loadValid(); }
    },
    async completeValid (row) {
      const x = await this.callApi(() => this.$api.completeMethodValidation(row.id, {}), { success: _tr('Методику допущено до роботи') });
      if (x) this.loadValid();
    }
  }
};
</script>
