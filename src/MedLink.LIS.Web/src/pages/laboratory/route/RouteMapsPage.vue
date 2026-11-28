<!--
  «Технологічні карти» (FR-ROU-001…014, ТЗ розд. 40): маршрути виконання з етапами, контроль прострочень у реальному часі й відхилення,
  виконання маршруту проби, аналіз вузьких місць, порівняння, сценарій «що буде, якщо», журнал подій (CSV) для process mining.
-->
<template>
  <div data-testid="routeMapsPage">
    <page-header :title="$tr('Технологічні карти')" icon="fas fa-route" :subtitle="$tr('Маршрут виконання послуги, контроль етапів, відхилення й аналіз вузьких місць')">
      <q-btn flat dense color="primary" icon="refresh" :label="$tr('Оновити')" :loading="loading" data-guide-id="rt-refresh" @click="reloadTab" />
    </page-header>
    <api-error-banner v-if="apiError && !apiOffline" :message="apiError" @retry="reloadTab" />

    <q-tabs v-model="tab" dense align="left" class="text-primary" data-guide-id="rt-tabs" @input="reloadTab">
      <q-tab name="maps" icon="alt_route" :label="$tr('Карти')" data-guide-id="rt-tab-maps" />
      <q-tab name="control" icon="timer" :label="$tr('Контроль')" data-guide-id="rt-tab-control" />
      <q-tab name="sample" icon="biotech" :label="$tr('Проба')" data-guide-id="rt-tab-sample" />
      <q-tab name="analysis" icon="insights" :label="$tr('Аналіз')" data-guide-id="rt-tab-analysis" />
    </q-tabs>
    <q-separator />

    <q-tab-panels v-model="tab" animated class="bg-transparent">
      <!-- Карти -->
      <q-tab-panel name="maps" class="q-pa-none q-pt-md">
        <div class="q-mb-sm"><q-btn v-if="canManage" unelevated dense color="primary" icon="add" :label="$tr('Нова карта')" data-guide-id="rt-add" @click="openMap()" /></div>
        <q-table :data="maps" :columns="mapColumns" row-key="id" dense flat bordered :rows-per-page-options="[25, 100]" :no-data-label="$tr('Карт ще немає')" data-guide-id="rt-maps-table">
          <template v-slot:body="p">
            <q-tr :props="p" class="cursor-pointer" @click="openMap(p.row)">
              <q-td key="code" :props="p"><b>{{ p.row.code }}</b></q-td>
              <q-td key="name" :props="p">{{ p.row.name }}</q-td>
              <q-td key="scope" :props="p">{{ p.row.testCode ? p.row.testCode : (p.row.sectionCode || $tr('Усі')) }}</q-td>
              <q-td key="stepsCount" :props="p">{{ p.row.stepsCount }}</q-td>
              <q-td key="totalNormMinutes" :props="p">{{ p.row.totalNormMinutes }}</q-td>
              <q-td key="isDefault" :props="p"><q-icon v-if="p.row.isDefault" name="star" color="amber" /></q-td>
              <q-td key="isActive" :props="p"><q-icon :name="p.row.isActive ? 'check' : 'block'" :color="p.row.isActive ? 'positive' : 'grey'" /></q-td>
            </q-tr>
          </template>
        </q-table>
      </q-tab-panel>

      <!-- Контроль -->
      <q-tab-panel name="control" class="q-pa-none q-pt-md">
        <div class="row q-gutter-sm items-center q-mb-sm">
          <q-chip square color="blue-1" data-guide-id="rt-monitor-summary">{{ $tr('Активних проб:') }} <b class="q-ml-xs">{{ monitor.activeSamples }}</b></q-chip>
          <q-chip square :color="monitor.overdueCount ? 'orange-3' : 'green-1'">{{ $tr('Прострочено:') }} <b class="q-ml-xs">{{ monitor.overdueCount }}</b></q-chip>
          <q-chip square :color="monitor.critical ? 'red-3' : 'green-1'">{{ $tr('Критично:') }} <b class="q-ml-xs">{{ monitor.critical }}</b></q-chip>
          <q-space />
          <q-btn v-if="canControl" flat dense color="primary" icon="notifications_active" :label="$tr('Запустити ескалацію')" data-guide-id="rt-run" @click="runEscalation" />
        </div>
        <q-table :data="monitor.items" :columns="monitorColumns" row-key="barcode" dense flat bordered :rows-per-page-options="[25, 100]" :no-data-label="$tr('Прострочених етапів немає')" data-guide-id="rt-monitor-table">
          <template v-slot:body="p">
            <q-tr :props="p" :class="p.row.isCito ? 'bg-red-1' : ''">
              <q-td key="barcode" :props="p"><a class="cursor-pointer text-primary" @click="showSample(p.row.barcode)">{{ p.row.barcode }}</a></q-td>
              <q-td key="orderNumber" :props="p">{{ p.row.orderNumber }}<q-badge v-if="p.row.isCito" color="red" class="q-ml-xs">CITO</q-badge></q-td>
              <q-td key="routeCode" :props="p">{{ p.row.routeCode }}</q-td>
              <q-td key="stageName" :props="p">{{ p.row.stageName || p.row.stageCode }}</q-td>
              <q-td key="minutes" :props="p">{{ p.row.minutes }} / {{ p.row.limitMinutes }}</q-td>
              <q-td key="overMinutes" :props="p"><b class="text-negative">+{{ p.row.overMinutes }}</b></q-td>
              <q-td key="executorName" :props="p">{{ p.row.executorName || '—' }}</q-td>
              <q-td key="escalationLevel" :props="p">{{ p.row.escalationLevel || '—' }}</q-td>
            </q-tr>
          </template>
        </q-table>

        <div class="text-subtitle2 q-mt-lg q-mb-xs">{{ $tr('Порушення маршруту') }}</div>
        <div class="row q-gutter-sm q-mb-sm">
          <q-select v-model="devStatus" :options="devStatusOptions" emit-value map-options dense outlined style="min-width: 180px" :label="$tr('Стан')" data-guide-id="rt-dev-status" @input="loadDeviations" />
        </div>
        <q-table :data="deviations" :columns="devColumns" row-key="id" dense flat bordered :rows-per-page-options="[25, 100]" :no-data-label="$tr('Порушень немає')" data-guide-id="rt-dev-table">
          <template v-slot:body="p">
            <q-tr :props="p">
              <q-td key="detectedAt" :props="p">{{ fmt(p.row.detectedAt) }}</q-td>
              <q-td key="barcode" :props="p">{{ p.row.barcode }}</q-td>
              <q-td key="stageCode" :props="p">{{ p.row.stageCode }}</q-td>
              <q-td key="kind" :props="p">{{ kindLabel(p.row.kind) }}</q-td>
              <q-td key="minutesOver" :props="p">{{ p.row.minutesOver || '—' }}</q-td>
              <q-td key="escalationLevel" :props="p">{{ p.row.escalationLevel || '—' }}</q-td>
              <q-td key="reason" :props="p">{{ p.row.reason || '—' }}</q-td>
              <q-td key="actions" :props="p">
                <template v-if="canControl && p.row.isOpen">
                  <q-btn flat dense round size="sm" icon="edit_note" :title="$tr('Причина')" data-guide-id="rt-dev-reason" @click="askText('reason', p.row)" />
                  <q-btn flat dense round size="sm" icon="trending_up" :title="$tr('Ескалювати')" @click="escalate(p.row)" />
                  <q-btn flat dense round size="sm" icon="task_alt" color="positive" :title="$tr('Закрити')" data-guide-id="rt-dev-resolve" @click="askText('resolve', p.row)" />
                </template>
                <q-icon v-else-if="!p.row.isOpen" name="check" color="positive" />
              </q-td>
            </q-tr>
          </template>
        </q-table>
      </q-tab-panel>

      <!-- Проба -->
      <q-tab-panel name="sample" class="q-pa-none q-pt-md">
        <div class="row q-gutter-sm items-center q-mb-md">
          <q-input v-model="barcode" dense outlined :label="$tr('Штрихкод проби')" style="min-width: 260px" data-guide-id="rt-barcode" @keyup.enter="showSample(barcode)" />
          <q-btn unelevated color="primary" icon="search" :label="$tr('Показати')" :disable="!barcode" data-guide-id="rt-barcode-go" @click="showSample(barcode)" />
        </div>
        <div v-if="exec">
          <q-banner v-if="!exec.route" dense class="bg-orange-2">{{ $tr('Для проби не налаштовано маршрут виконання') }}</q-banner>
          <template v-else>
            <div class="row q-gutter-sm q-mb-sm">
              <q-chip square color="blue-1">{{ $tr('Маршрут:') }} <b class="q-ml-xs">{{ exec.route.code }}</b></q-chip>
              <q-chip square color="blue-1">{{ $tr('Замовлення:') }} <b class="q-ml-xs">{{ exec.orderNumber }}</b></q-chip>
              <q-chip v-if="exec.isCito" square color="red-3">CITO</q-chip>
              <q-chip square outline>{{ $tr('Загальний час, хв:') }} <b class="q-ml-xs">{{ exec.totalMinutes == null ? '—' : exec.totalMinutes }}</b></q-chip>
              <q-chip v-if="exec.orderViolations" square color="orange-3">{{ $tr('Порушень порядку:') }} <b class="q-ml-xs">{{ exec.orderViolations }}</b></q-chip>
            </div>
            <q-markup-table dense flat bordered data-guide-id="rt-exec-table">
              <thead><tr><th class="text-left">#</th><th class="text-left">{{ $tr('Етап') }}</th><th class="text-left">{{ $tr('Стан') }}</th><th class="text-left">{{ $tr('Вхід') }}</th>
                <th class="text-right">{{ $tr('Хв (факт / ліміт)') }}</th><th class="text-left">{{ $tr('Виконавець') }}</th><th class="text-left">{{ $tr('Прилад') }}</th></tr></thead>
              <tbody>
                <tr v-for="s in exec.steps" :key="s.seq" :class="s.overdue ? 'bg-orange-1' : ''">
                  <td>{{ s.seq }}</td><td>{{ s.name || s.stageCode }}<q-badge v-if="!s.isRequired" color="grey" class="q-ml-xs">{{ $tr('необов.') }}</q-badge></td>
                  <td>{{ stateLabel(s.state) }}</td><td>{{ fmt(s.entryAt) }}</td>
                  <td class="text-right">{{ s.minutes == null ? '—' : s.minutes }} / {{ s.limitMinutes }}<b v-if="s.overdue" class="text-negative q-ml-xs">+{{ s.overMinutes }}</b></td>
                  <td>{{ s.executorName || '—' }}</td><td>{{ s.instrumentName || '—' }}</td>
                </tr>
              </tbody>
            </q-markup-table>
            <div v-if="exec.suggestions.length" class="q-mt-md" data-guide-id="rt-suggestions">
              <div class="text-subtitle2 q-mb-xs">{{ $tr('Реакції на ситуації') }}</div>
              <q-list bordered separator dense>
                <q-item v-for="(x, i) in exec.suggestions" :key="i">
                  <q-item-section>
                    <q-item-label>{{ x.stageCode }} · {{ triggerLabel(x.trigger) }} → {{ actionLabel(x.action) }}<span v-if="x.altAnalyzerName"> ({{ x.altAnalyzerName }})</span></q-item-label>
                    <q-item-label v-if="x.note" caption>{{ x.note }}</q-item-label>
                  </q-item-section>
                  <q-item-section v-if="canControl" side><q-btn flat dense color="primary" :label="$tr('Застосувати')" @click="applyReaction(x)" /></q-item-section>
                </q-item>
              </q-list>
            </div>
          </template>
        </div>
      </q-tab-panel>

      <!-- Аналіз -->
      <q-tab-panel name="analysis" class="q-pa-none q-pt-md">
        <div class="row q-col-gutter-sm items-center q-mb-sm" data-guide-id="rt-filters">
          <div class="col-6 col-sm-2"><q-input v-model="from" type="date" dense outlined :label="$tr('З')" /></div>
          <div class="col-6 col-sm-2"><q-input v-model="to" type="date" dense outlined :label="$tr('По')" /></div>
          <div class="col-12 col-sm-3"><q-select v-model="routeId" :options="routeOptions" emit-value map-options clearable dense outlined :label="$tr('Карта')" /></div>
          <div class="col-auto"><q-btn unelevated color="primary" icon="query_stats" :label="$tr('Розрахувати')" data-guide-id="rt-analyze" @click="loadAnalysis" /></div>
          <div class="col-auto"><q-btn v-if="canExport" flat color="primary" icon="download" :label="$tr('Журнал подій (CSV)')" data-guide-id="rt-csv" @click="downloadCsv" /></div>
        </div>

        <div class="text-subtitle2 q-mb-xs">{{ $tr('Вузькі місця') }}</div>
        <q-table :data="bottlenecks" :columns="bnColumns" row-key="stageCode" dense flat bordered hide-bottom :rows-per-page-options="[0]" :no-data-label="$tr('Даних за період немає')" data-guide-id="rt-bottlenecks">
          <template v-slot:body-cell-recommendation="p"><q-td :props="p">{{ recLabel(p.row.recommendation) }}</q-td></template>
        </q-table>

        <div class="text-subtitle2 q-mt-lg q-mb-xs">{{ $tr('Порівняння маршрутів і підрозділів') }}</div>
        <q-table :data="compareRows" :columns="cmpColumns" row-key="rk" dense flat bordered hide-bottom :rows-per-page-options="[0]" :no-data-label="$tr('Даних за період немає')" data-guide-id="rt-compare" />

        <div class="text-subtitle2 q-mt-lg q-mb-xs">{{ $tr('Що буде, якщо') }}</div>
        <div class="row q-col-gutter-sm items-center" data-guide-id="rt-whatif">
          <div class="col-12 col-sm-3"><q-input v-model="wi.stageCode" dense outlined :label="$tr('Код етапу')" /></div>
          <div class="col-6 col-sm-2"><q-select v-model="wi.scenario" :options="[{ value: 'CAPACITY', label: $tr('Другий прилад') }, { value: 'SHIFT', label: $tr('Подовжена зміна') }]" emit-value map-options dense outlined :label="$tr('Сценарій')" /></div>
          <div class="col-6 col-sm-2"><q-input v-if="wi.scenario === 'SHIFT'" v-model.number="wi.extraShiftHours" type="number" min="1" dense outlined :label="$tr('Додаткових годин')" /></div>
          <div class="col-auto"><q-btn unelevated color="primary" icon="science" :label="$tr('Змоделювати')" :disable="!wi.stageCode" data-guide-id="rt-whatif-go" @click="runWhatIf" /></div>
        </div>
        <div v-if="whatIf" class="q-mt-sm">
          <q-banner v-if="whatIf.message" dense class="bg-orange-2">{{ whatIf.message }}</q-banner>
          <q-markup-table v-else dense flat bordered>
            <thead><tr><th /><th class="text-right">{{ $tr('Середній час, хв') }}</th><th class="text-right">{{ $tr('P90, хв') }}</th><th class="text-right">{{ $tr('Прострочено') }}</th><th class="text-right">%</th></tr></thead>
            <tbody>
              <tr><td>{{ $tr('Зараз') }}</td><td class="text-right">{{ whatIf.before.avgMinutes }}</td><td class="text-right">{{ whatIf.before.p90Minutes }}</td><td class="text-right">{{ whatIf.before.overdueCount }}</td><td class="text-right">{{ whatIf.before.overduePct }}</td></tr>
              <tr><td>{{ $tr('Після змін') }}</td><td class="text-right">{{ whatIf.after.avgMinutes }}</td><td class="text-right">{{ whatIf.after.p90Minutes }}</td><td class="text-right">{{ whatIf.after.overdueCount }}</td><td class="text-right">{{ whatIf.after.overduePct }}</td></tr>
            </tbody>
          </q-markup-table>
          <div v-if="!whatIf.message" class="text-caption text-grey-8 q-mt-xs">{{ $tr('Економія на пробу, хв: {0} · Усього, хв: {1}', [whatIf.savedMinutesPerCase, whatIf.savedMinutesTotal]) }}</div>
        </div>
      </q-tab-panel>
    </q-tab-panels>

    <!-- Редактор карти -->
    <q-dialog v-model="mapOpen" maximized>
      <q-card v-if="form" data-guide-id="rt-dialog">
        <q-card-section class="row items-center q-pb-none">
          <div class="text-h6">{{ form.id ? $tr('Технологічна карта') : $tr('Нова карта') }}</div>
          <q-space /><q-btn flat round dense icon="close" v-close-popup />
        </q-card-section>
        <q-card-section>
          <div class="row q-col-gutter-sm">
            <div class="col-12 col-sm-2"><q-input v-model="form.code" dense outlined :disable="!canManage" :label="$tr('Код')" data-guide-id="rt-code" /></div>
            <div class="col-12 col-sm-4"><q-input v-model="form.name" dense outlined :disable="!canManage" :label="$tr('Назва')" /></div>
            <div class="col-6 col-sm-2"><q-select v-model="form.sectionCode" :options="sectionOptions" emit-value map-options clearable dense outlined :disable="!canManage" :label="$tr('Підрозділ (секція)')" /></div>
            <div class="col-6 col-sm-2"><q-input v-model="form.testCode" dense outlined :disable="!canManage" :label="$tr('Код показника')" /></div>
            <div class="col-6 col-sm-2"><q-input v-model.number="form.escalationMinutes" type="number" min="1" dense outlined :disable="!canManage" :label="$tr('Ескалація на рівень 2, хв')" /></div>
            <div class="col-12 col-sm-8"><q-input v-model="form.note" dense outlined :disable="!canManage" :label="$tr('Примітка')" /></div>
            <div class="col-12 col-sm-4"><q-toggle v-model="form.isDefault" :disable="!canManage" :label="$tr('Типова')" /><q-toggle v-model="form.isActive" :disable="!canManage" :label="$tr('Діюча')" /></div>
          </div>

          <div class="text-subtitle2 q-mt-md q-mb-xs">{{ $tr('Етапи') }}</div>
          <q-markup-table dense flat bordered data-guide-id="rt-steps">
            <thead><tr>
              <th>#</th><th class="text-left">{{ $tr('Етап') }}</th><th class="text-left">{{ $tr('Назва') }}</th><th class="text-left">{{ $tr('Прилад') }}</th><th class="text-left">{{ $tr('Роль') }}</th>
              <th class="text-left">{{ $tr('Допуск') }}</th><th class="text-right">{{ $tr('Норма, хв') }}</th><th class="text-right">{{ $tr('Очікування, хв') }}</th><th class="text-right">{{ $tr('Допуск, хв') }}</th>
              <th class="text-left">{{ $tr('Чек-лист') }}</th><th class="text-left">{{ $tr('Реакція') }}</th><th />
            </tr></thead>
            <tbody>
              <tr v-for="(s, i) in form.steps" :key="i">
                <td>{{ i + 1 }}</td>
                <td><q-select v-model="s.stageCode" :options="stageOptions" emit-value map-options use-input new-value-mode="add-unique" dense borderless :disable="!canManage" style="min-width: 150px" @new-value="v => { s.stageCode = v; }" /></td>
                <td><q-input v-model="s.name" dense borderless :disable="!canManage" /></td>
                <td><q-select v-model="s.analyzerId" :options="analyzerOptions" emit-value map-options clearable dense borderless :disable="!canManage" style="min-width: 130px" /></td>
                <td><q-input v-model="s.roleCode" dense borderless :disable="!canManage" style="width: 90px" /></td>
                <td>
                  <div class="row no-wrap">
                    <q-select v-model="s.competencyKind" :options="competencyKinds" clearable dense borderless :disable="!canManage" style="min-width: 80px" />
                    <q-input v-if="s.competencyKind" v-model="s.competencyCode" dense borderless :disable="!canManage" style="width: 80px" />
                  </div>
                </td>
                <td><q-input v-model.number="s.normMinutes" type="number" min="0" dense borderless :disable="!canManage" input-class="text-right" style="width: 70px" /></td>
                <td><q-input v-model.number="s.normWaitMinutes" type="number" min="0" dense borderless :disable="!canManage" input-class="text-right" style="width: 70px" /></td>
                <td><q-input v-model.number="s.toleranceMinutes" type="number" min="0" dense borderless :disable="!canManage" input-class="text-right" style="width: 70px" /></td>
                <td><q-input v-model="s.checklistText" dense borderless :disable="!canManage" :placeholder="$tr('пункти через ;')" style="min-width: 160px" /></td>
                <td>
                  <div class="row no-wrap items-center">
                    <q-select v-model="s.rxTrigger" :options="triggerOptions" emit-value map-options clearable dense borderless :disable="!canManage" style="min-width: 110px" />
                    <q-select v-if="s.rxTrigger" v-model="s.rxAction" :options="actionOptions" emit-value map-options dense borderless :disable="!canManage" style="min-width: 120px" />
                  </div>
                </td>
                <td class="no-wrap">
                  <template v-if="canManage">
                    <q-btn flat dense round size="sm" icon="arrow_upward" :disable="i === 0" @click="move(i, -1)" />
                    <q-btn flat dense round size="sm" icon="arrow_downward" :disable="i === form.steps.length - 1" @click="move(i, 1)" />
                    <q-btn flat dense round size="sm" color="negative" icon="delete" @click="form.steps.splice(i, 1)" />
                  </template>
                </td>
              </tr>
              <tr v-if="!form.steps.length"><td colspan="12" class="text-grey-7">{{ $tr('Етапів ще немає') }}</td></tr>
            </tbody>
          </q-markup-table>
          <div v-if="canManage" class="row q-gutter-sm q-mt-sm">
            <q-btn flat dense color="primary" icon="add" :label="$tr('Етап')" data-guide-id="rt-add-step" @click="addStep" />
            <q-space />
            <q-btn v-if="form.id" flat color="negative" icon="delete" :label="$tr('Видалити карту')" @click="removeMap" />
            <q-btn unelevated color="primary" icon="save" :label="$tr('Зберегти')" :loading="saving" data-guide-id="rt-save" @click="saveMap" />
          </div>
        </q-card-section>
      </q-card>
    </q-dialog>

    <!-- Текстовий запит (причина / примітка закриття) -->
    <q-dialog v-model="askOpen">
      <q-card style="min-width: 380px">
        <q-card-section class="text-h6">{{ askMode === 'reason' ? $tr('Причина відхилення') : $tr('Закриття порушення') }}</q-card-section>
        <q-card-section><q-input v-model="askText_" type="textarea" outlined autogrow autofocus :label="askMode === 'reason' ? $tr('Причина') : $tr('Примітка')" /></q-card-section>
        <q-card-actions align="right">
          <q-btn flat :label="$tr('Скасувати')" v-close-popup />
          <q-btn unelevated color="primary" :label="$tr('Зберегти')" @click="submitAsk" />
        </q-card-actions>
      </q-card>
    </q-dialog>
  </div>
</template>

<script>
import { tr as _tr } from '@/i18n';
import apiMixin from '../../../mixins/apiMixin';
import { allows } from '../../../utils/resultRules';

const TRIGGERS = [{ value: 'HEMOLYSIS', label: _tr('Гемоліз') }, { value: 'ANALYZER_DOWN', label: _tr('Прилад на обслуговуванні') }, { value: 'CITO', label: 'CITO' }, { value: 'OVERDUE', label: _tr('Прострочення') }];
const ACTIONS = [{ value: 'RECOLLECT', label: _tr('Повторний забір') }, { value: 'ALT_ANALYZER', label: _tr('Резервний прилад') }, { value: 'SEND_OUT', label: _tr('Направити стороннім') }, { value: 'PRIORITY', label: _tr('Підвищити пріоритет') }, { value: 'ESCALATE', label: _tr('Ескалювати') }];
const KINDS = { OVERDUE: _tr('Прострочення'), SKIPPED: _tr('Пропущений етап'), ORDER: _tr('Порушення порядку'), WRONG_ANALYZER: _tr('Не той прилад'), NO_COMPETENCY: _tr('Немає допуску'), REACTION: _tr('Реакція') };
const STATES = { DONE: _tr('Виконано'), CURRENT: _tr('Триває'), PENDING: _tr('Очікує'), SKIPPED: _tr('Пропущено') };
const RECS = { OK: 'OK', NO_NORM: _tr('Немає норми'), ADD_CAPACITY: _tr('Додати потужність'), REVIEW_SCHEDULE: _tr('Переглянути графік'), REVIEW_NORM: _tr('Переглянути норму') };

export default {
  name: 'RouteMapsPage',
  mixins: [apiMixin],
  data () {
    const today = new Date(); const ago = new Date(today.getTime() - 30 * 86400000);
    return {
      tab: 'maps', maps: [], options: { builtInStages: [], templateStages: [], sections: [], competencyKinds: [] }, analyzers: [],
      mapOpen: false, form: null, saving: false,
      monitor: { activeSamples: 0, overdueCount: 0, critical: 0, items: [] }, deviations: [], devStatus: 'open',
      askOpen: false, askMode: 'reason', askText_: '', askRow: null,
      barcode: '', exec: null,
      from: ago.toISOString().slice(0, 10), to: today.toISOString().slice(0, 10), routeId: null, bottlenecks: [], compareRows: [], wi: { stageCode: '', scenario: 'CAPACITY', extraShiftHours: 2 }, whatIf: null,
      devStatusOptions: [{ value: 'open', label: _tr('Відкриті') }, { value: 'resolved', label: _tr('Закриті') }, { value: null, label: _tr('Усі') }],
      mapColumns: [
        { name: 'code', label: _tr('Код'), field: 'code', align: 'left' }, { name: 'name', label: _tr('Назва'), field: 'name', align: 'left' }, { name: 'scope', label: _tr('Охоплення'), field: 'sectionCode', align: 'left' },
        { name: 'stepsCount', label: _tr('Етапів'), field: 'stepsCount', align: 'right' }, { name: 'totalNormMinutes', label: _tr('Норма, хв'), field: 'totalNormMinutes', align: 'right' },
        { name: 'isDefault', label: _tr('Типова'), field: 'isDefault', align: 'center' }, { name: 'isActive', label: _tr('Діюча'), field: 'isActive', align: 'center' }
      ],
      monitorColumns: [
        { name: 'barcode', label: _tr('Проба'), field: 'barcode', align: 'left' }, { name: 'orderNumber', label: _tr('Замовлення'), field: 'orderNumber', align: 'left' }, { name: 'routeCode', label: _tr('Карта'), field: 'routeCode', align: 'left' },
        { name: 'stageName', label: _tr('Етап'), field: 'stageName', align: 'left' }, { name: 'minutes', label: _tr('Хв (факт / ліміт)'), field: 'minutes', align: 'right' }, { name: 'overMinutes', label: _tr('Прострочення, хв'), field: 'overMinutes', align: 'right' },
        { name: 'executorName', label: _tr('Виконавець'), field: 'executorName', align: 'left' }, { name: 'escalationLevel', label: _tr('Ескалація'), field: 'escalationLevel', align: 'center' }
      ],
      devColumns: [
        { name: 'detectedAt', label: _tr('Виявлено'), field: 'detectedAt', align: 'left' }, { name: 'barcode', label: _tr('Проба'), field: 'barcode', align: 'left' }, { name: 'stageCode', label: _tr('Етап'), field: 'stageCode', align: 'left' },
        { name: 'kind', label: _tr('Вид'), field: 'kind', align: 'left' }, { name: 'minutesOver', label: _tr('Хв'), field: 'minutesOver', align: 'right' }, { name: 'escalationLevel', label: _tr('Ескалація'), field: 'escalationLevel', align: 'center' },
        { name: 'reason', label: _tr('Причина'), field: 'reason', align: 'left' }, { name: 'actions', label: '', field: 'id', align: 'right' }
      ],
      bnColumns: [
        { name: 'routeCode', label: _tr('Карта'), field: 'routeCode', align: 'left' }, { name: 'stageCode', label: _tr('Етап'), field: 'stageCode', align: 'left' }, { name: 'n', label: _tr('Проходжень'), field: 'n', align: 'right' },
        { name: 'avgMinutes', label: _tr('Середнє, хв'), field: 'avgMinutes', align: 'right' }, { name: 'p90Minutes', label: 'P90', field: 'p90Minutes', align: 'right' }, { name: 'limitMinutes', label: _tr('Ліміт, хв'), field: 'limitMinutes', align: 'right' },
        { name: 'overduePct', label: _tr('Прострочено, %'), field: 'overduePct', align: 'right' }, { name: 'overMinutesTotal', label: _tr('Втрати, хв'), field: 'overMinutesTotal', align: 'right' }, { name: 'recommendation', label: _tr('Висновок'), field: 'recommendation', align: 'left' }
      ],
      cmpColumns: [
        { name: 'group', label: _tr('Група'), field: 'group', align: 'left' }, { name: 'key', label: _tr('Код'), field: 'key', align: 'left' }, { name: 'name', label: _tr('Назва'), field: 'name', align: 'left' },
        { name: 'cases', label: _tr('Проб'), field: 'cases', align: 'right' }, { name: 'avgTotalMinutes', label: _tr('Середній час, хв'), field: 'avgTotalMinutes', align: 'right' }, { name: 'p90TotalMinutes', label: 'P90', field: 'p90TotalMinutes', align: 'right' },
        { name: 'overduePct', label: _tr('З прострочками, %'), field: 'overduePct', align: 'right' }, { name: 'orderViolations', label: _tr('Порушень порядку'), field: 'orderViolations', align: 'right' }, { name: 'deviations', label: _tr('Відхилень'), field: 'deviations', align: 'right' }
      ]
    };
  },
  computed: {
    rights () { return this.$store.state.context.rights; },
    canManage () { return allows(this.rights, 'RouteManage'); },
    canControl () { return allows(this.rights, 'RouteControl'); },
    canExport () { return allows(this.rights, 'RouteAnalyticsExport'); },
    triggerOptions () { return TRIGGERS; },
    actionOptions () { return ACTIONS; },
    competencyKinds () { return this.options.competencyKinds || []; },
    sectionOptions () { return (this.options.sections || []).map(s => ({ value: s.code, label: `${s.code} ${s.name || ''}` })); },
    analyzerOptions () { return this.analyzers.map(a => ({ value: a.id, label: a.name })); },
    routeOptions () { return this.maps.map(m => ({ value: m.id, label: `${m.code} ${m.name}` })); },
    stageOptions () {
      const set = new Map();
      (this.options.builtInStages || []).forEach(c => set.set(c, c));
      (this.options.templateStages || []).forEach(t => (t.stages || []).forEach(s => set.set(s.code, `${s.code} · ${s.name}`)));
      return Array.from(set, ([value, label]) => ({ value, label }));
    }
  },
  created () { this.loadMaps(); this.$api.routeMapOptions().then(o => { this.options = o; }).catch(() => {}); this.$api.getAnalyzers().then(a => { this.analyzers = this.asList(a); }).catch(() => {}); },
  methods: {
    fmt (d) { return d ? new Date(d.endsWith && !d.endsWith('Z') && d.indexOf('+') < 0 ? d + 'Z' : d).toLocaleString() : '—'; },
    kindLabel (k) { return KINDS[k] || k; },
    stateLabel (s) { return STATES[s] || s; },
    recLabel (r) { return RECS[r] || r; },
    triggerLabel (t) { const o = TRIGGERS.find(x => x.value === t); return o ? o.label : t; },
    actionLabel (a) { const o = ACTIONS.find(x => x.value === a); return o ? o.label : a; },
    reloadTab () {
      if (this.tab === 'maps') this.loadMaps();
      else if (this.tab === 'control') { this.loadMonitor(); this.loadDeviations(); } else if (this.tab === 'analysis') { this.loadMaps(); this.loadAnalysis(); }
    },
    async loadMaps () { this.maps = this.asList(await this.callApi(() => this.$api.routeMaps())); },
    async loadMonitor () { const m = await this.callApi(() => this.$api.routeMonitor({})); if (m) this.monitor = m; },
    async loadDeviations () { this.deviations = this.asList(await this.callApi(() => this.$api.routeDeviations({ status: this.devStatus || undefined }))); },
    async runEscalation () { const r = await this.callApi(() => this.$api.routeRun(), { success: _tr('Ескалацію виконано') }); if (r) this.reloadTab(); },
    askText (mode, row) { this.askMode = mode; this.askRow = row; this.askText_ = mode === 'reason' ? (row.reason || '') : ''; this.askOpen = true; },
    async submitAsk () {
      const row = this.askRow;
      const call = this.askMode === 'reason' ? () => this.$api.routeDeviationReason(row.id, this.askText_) : () => this.$api.routeDeviationResolve(row.id, this.askText_);
      const r = await this.callApi(call, { success: _tr('Збережено') });
      if (r) { this.askOpen = false; this.loadDeviations(); this.loadMonitor(); }
    },
    async escalate (row) { const r = await this.callApi(() => this.$api.routeDeviationEscalate(row.id), { success: _tr('Ескальовано') }); if (r) { this.loadDeviations(); this.loadMonitor(); } },
    async showSample (code) { if (!code) return; this.barcode = code; this.tab = 'sample'; this.exec = await this.callApi(() => this.$api.routeExecution(code)); },
    async applyReaction (x) {
      const r = await this.callApi(() => this.$api.routeReaction(this.barcode, { stageCode: x.stageCode, trigger: x.trigger, action: x.action, altAnalyzerId: x.altAnalyzerId, note: x.note }), { success: _tr('Реакцію зафіксовано') });
      if (r) this.showSample(this.barcode);
    },
    async openMap (row) {
      if (!row) { this.form = { code: '', name: '', sectionCode: null, testCode: '', isDefault: false, isActive: true, escalationMinutes: 30, note: '', steps: [] }; this.mapOpen = true; return; }
      const m = await this.callApi(() => this.$api.routeMap(row.id));
      if (!m) return;
      this.form = Object.assign({}, m, {
        steps: m.steps.map(s => {
          const rx = (s.reactions || [])[0] || {};
          return Object.assign({}, s, { checklistText: (s.checklist || []).map(c => c.text).join('; '), rxTrigger: rx.trigger || null, rxAction: rx.action || 'ESCALATE', rxAlt: rx.altAnalyzerId || null });
        })
      });
      this.mapOpen = true;
    },
    addStep () { this.form.steps.push({ stageCode: '', name: '', analyzerId: null, roleCode: '', competencyKind: null, competencyCode: '', normMinutes: 0, normWaitMinutes: 0, toleranceMinutes: 0, checklistText: '', rxTrigger: null, rxAction: 'ESCALATE', isRequired: true }); },
    move (i, d) { const a = this.form.steps; const j = i + d; const t = a[i]; this.$set(a, i, a[j]); this.$set(a, j, t); },
    async saveMap () {
      const f = this.form;
      const body = {
        code: f.code, name: f.name, sectionCode: f.sectionCode || null, testCode: f.testCode || null, isDefault: !!f.isDefault, isActive: !!f.isActive, escalationMinutes: f.escalationMinutes || 30, note: f.note || null,
        steps: f.steps.map(s => ({
          stageCode: s.stageCode, name: s.name || null, isRequired: s.isRequired !== false, divisionId: s.divisionId || null, roleCode: s.roleCode || null,
          competencyKind: s.competencyKind || null, competencyCode: s.competencyKind ? s.competencyCode : null, analyzerId: s.analyzerId || null, altAnalyzerIds: s.altAnalyzerIds || [],
          normMinutes: s.normMinutes || 0, normWaitMinutes: s.normWaitMinutes || 0, toleranceMinutes: s.toleranceMinutes || 0,
          checklist: (s.checklistText || '').split(';').map(x => x.trim()).filter(Boolean).map(text => ({ text, required: true })),
          reactions: s.rxTrigger ? [{ trigger: s.rxTrigger, action: s.rxAction || 'ESCALATE', altAnalyzerId: s.rxAlt || null }] : []
        }))
      };
      this.saving = true;
      const r = await this.callApi(() => this.$api.routeMapSave(f.id, body), { loading: false, success: _tr('Карту збережено') });
      this.saving = false;
      if (r) { this.mapOpen = false; this.loadMaps(); }
    },
    async removeMap () {
      const r = await this.callApi(() => this.$api.routeMapDelete(this.form.id), { success: _tr('Карту видалено') });
      if (r !== undefined) { this.mapOpen = false; this.loadMaps(); }
    },
    params () { return { from: this.from || undefined, to: this.to || undefined, routeId: this.routeId || undefined }; },
    async loadAnalysis () {
      const b = await this.callApi(() => this.$api.routeBottlenecks(this.params()));
      this.bottlenecks = b ? b.steps : [];
      const c = await this.callApi(() => this.$api.routeCompare(this.params()));
      this.compareRows = c ? [].concat(c.routes.map(r => Object.assign({ group: _tr('Карта'), rk: 'r' + r.key }, r)), c.sections.map(r => Object.assign({ group: _tr('Підрозділ'), rk: 's' + r.key }, r))) : [];
    },
    async runWhatIf () {
      const p = Object.assign(this.params(), { stageCode: this.wi.stageCode });
      if (this.wi.scenario === 'SHIFT') p.extraShiftHours = this.wi.extraShiftHours; else p.capacityFactor = 2;
      this.whatIf = await this.callApi(() => this.$api.routeWhatIf(p));
    },
    downloadCsv () { window.open(this.$api.routeEventsUrl(this.params()), '_blank'); }
  }
};
</script>
