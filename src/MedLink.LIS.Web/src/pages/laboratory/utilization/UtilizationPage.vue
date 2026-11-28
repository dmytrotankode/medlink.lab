<template>
  <div class="util-page" data-testid="utilizationPage">
    <page-header :title="$tr('Зайнятість ресурсів')" icon="fas fa-th" :subtitle="$tr('Завантаженість приладів, персоналу й пунктів забору, прогноз реагентів, теплові карти та рекомендації щодо розкладу змін і ТО')" :breadcrumbs="[{ label: $tr('Зайнятість ресурсів') }]">
      <q-btn flat dense color="primary" icon="refresh" :loading="loading" data-guide-id="util-refresh" @click="load" />
      <q-btn-dropdown outline dense color="positive" icon="table_view" :label="$tr('Експорт')" :disable="!exportable" data-guide-id="util-export">
        <q-list dense>
          <q-item clickable v-close-popup data-testid="utilExportCsv" @click="exportCurrent('csv')"><q-item-section>CSV</q-item-section></q-item>
          <q-item clickable v-close-popup data-testid="utilExportXlsx" @click="exportCurrent('xlsx')"><q-item-section>XLSX</q-item-section></q-item>
        </q-list>
      </q-btn-dropdown>
    </page-header>

    <api-error-banner v-if="apiError && !apiOffline" :message="apiError" @retry="load" />

    <div class="medlink-card q-pa-sm q-mb-md">
      <div class="row q-col-gutter-sm items-center">
        <div class="col-6 col-md-2"><q-input data-guide-id="util-from" v-model="filters.from" dense outlined type="date" stack-label :label="$tr('З')" @change="load" /></div>
        <div class="col-6 col-md-2"><q-input data-guide-id="util-to" v-model="filters.to" dense outlined type="date" stack-label :label="$tr('По')" @change="load" /></div>
        <div class="col-12 col-md-8 text-caption text-grey-7">
          {{ tr('Робочі години {0}:00–{1}:00, потужність приладу {2} показників/год, норма {3} хв на дію персоналу. Зміна параметрів перераховує всі розділи.', [pad(filters.dayStart), pad(filters.dayEnd), filters.capacity, filters.minutesPerAction]) }}
          <q-btn flat dense no-caps size="sm" color="primary" :icon="paramsOpen ? 'expand_less' : 'tune'" :label="$tr('Параметри')" data-guide-id="util-params-toggle" @click="paramsOpen = !paramsOpen" />
        </div>
      </div>
      <div v-show="paramsOpen" class="row q-col-gutter-sm q-mt-xs" data-guide-id="util-params" data-testid="utilParams">
        <div class="col-6 col-md-2"><q-input v-model.number="filters.dayStart" dense outlined type="number" min="0" max="23" stack-label :label="$tr('Початок робочого дня, год')" @change="load" /></div>
        <div class="col-6 col-md-2"><q-input v-model.number="filters.dayEnd" dense outlined type="number" min="0" max="24" stack-label :label="$tr('Кінець робочого дня, год')" @change="load" /></div>
        <div class="col-6 col-md-2"><q-input v-model.number="filters.capacity" dense outlined type="number" min="1" stack-label :label="$tr('Потужність приладу, показників/год')" @change="load" /></div>
        <div class="col-6 col-md-2"><q-input v-model.number="filters.minutesPerAction" dense outlined type="number" min="0.5" step="0.5" stack-label :label="$tr('Хвилин на одну дію')" @change="load" /></div>
        <div class="col-6 col-md-2"><q-input v-model.number="filters.shiftHours" dense outlined type="number" min="1" max="24" stack-label :label="$tr('Тривалість зміни, год')" @change="load" /></div>
        <div class="col-6 col-md-2"><q-input v-model.number="filters.peakFactor" dense outlined type="number" min="1" step="0.1" stack-label :label="$tr('Пік: ≥ середнього ×')" @change="load" /></div>
        <div class="col-6 col-md-2"><q-input v-model.number="filters.lowPct" dense outlined type="number" min="0" max="100" stack-label :label="$tr('Низьке завантаження, %')" @change="load" /></div>
        <div class="col-6 col-md-2"><q-input v-model.number="filters.highPct" dense outlined type="number" min="1" stack-label :label="$tr('Високе завантаження, %')" @change="load" /></div>
        <div class="col-6 col-md-2"><q-input v-model.number="filters.dayFrom" dense outlined type="number" min="0" max="23" stack-label :label="$tr('Початок денної зміни')" @change="load" /></div>
        <div class="col-6 col-md-2"><q-input v-model.number="filters.eveningFrom" dense outlined type="number" min="0" max="23" stack-label :label="$tr('Початок вечірньої зміни')" @change="load" /></div>
        <div class="col-6 col-md-2"><q-input v-model.number="filters.nightFrom" dense outlined type="number" min="0" max="23" stack-label :label="$tr('Початок нічної зміни')" @change="load" /></div>
        <div class="col-6 col-md-2"><q-input v-model.number="filters.windowDays" dense outlined type="number" min="1" stack-label :label="$tr('Вікно темпу реагентів, діб')" @change="load" /></div>
        <div class="col-6 col-md-2"><q-input v-model.number="filters.horizonDays" dense outlined type="number" min="1" stack-label :label="$tr('Горизонт прогнозу, діб')" @change="load" /></div>
        <div class="col-6 col-md-2 flex items-center"><q-btn flat dense no-caps color="grey-8" icon="restart_alt" :label="$tr('Типові значення')" @click="resetParams" /></div>
      </div>
    </div>

    <div class="row q-col-gutter-sm q-mb-md" data-guide-id="util-kpi" data-testid="utilKpi">
      <div class="col-6 col-md-2"><div class="kpi-tile kpi-tile--accent"><div class="kpi-tile__label">{{ $tr('Завантаженість приладів') }}</div><div class="kpi-tile__value">{{ eqTotals.avgUtilizationPct || 0 }}%</div><div class="kpi-tile__hint">{{ tr('приладів: {0}, показників: {1}', [eqTotals.analyzers || 0, eqTotals.tests || 0]) }}</div></div></div>
      <div class="col-6 col-md-2"><div class="kpi-tile" :class="(eqTotals.avgAvailabilityPct || 100) < 90 ? 'kpi-tile--warning' : 'kpi-tile--positive'"><div class="kpi-tile__label">{{ $tr('Доступність приладів') }}</div><div class="kpi-tile__value">{{ eqTotals.avgAvailabilityPct === undefined ? 100 : eqTotals.avgAvailabilityPct }}%</div><div class="kpi-tile__hint">{{ tr('простої {0} год, lockout {1} год', [eqTotals.downtimeHours || 0, eqTotals.lockoutHours || 0]) }}</div></div></div>
      <div class="col-6 col-md-2"><div class="kpi-tile"><div class="kpi-tile__label">{{ $tr('Дій персоналу') }}</div><div class="kpi-tile__value">{{ staffTotals.actions || 0 }}</div><div class="kpi-tile__hint">{{ tr('співробітників: {0}, ≈ {1} год', [staffTotals.employees || 0, round1((staffTotals.estimatedMinutes || 0) / 60)]) }}</div></div></div>
      <div class="col-6 col-md-2"><div class="kpi-tile"><div class="kpi-tile__label">{{ $tr('Проб на пунктах забору') }}</div><div class="kpi-tile__value">{{ pointTotals.collected || 0 }}</div><div class="kpi-tile__hint">{{ tr('талонів черги: {0}', [pointTotals.queueIssued || 0]) }}</div></div></div>
      <div class="col-6 col-md-2"><div class="kpi-tile" :class="(rgTotals.critical || 0) ? 'kpi-tile--negative' : (rgTotals.warning || 0) ? 'kpi-tile--warning' : 'kpi-tile--positive'"><div class="kpi-tile__label">{{ $tr('Реагенти: потрібна увага') }}</div><div class="kpi-tile__value">{{ (rgTotals.critical || 0) + (rgTotals.warning || 0) }}</div><div class="kpi-tile__hint">{{ tr('критичних: {0}', [rgTotals.critical || 0]) }}</div></div></div>
      <div class="col-6 col-md-2"><div class="kpi-tile" :class="(recTotals.critical || 0) ? 'kpi-tile--negative' : (recTotals.warning || 0) ? 'kpi-tile--warning' : 'kpi-tile--positive'"><div class="kpi-tile__label">{{ $tr('Рекомендацій') }}</div><div class="kpi-tile__value">{{ recTotals.total || 0 }}</div><div class="kpi-tile__hint">{{ tr('важливих: {0}', [(recTotals.critical || 0) + (recTotals.warning || 0)]) }}</div></div></div>
    </div>

    <div class="medlink-card">
      <q-tabs v-model="tab" dense align="left" class="text-primary" active-color="primary" indicator-color="primary" data-guide-id="util-tabs" @input="onTab">
        <q-tab name="equipment" icon="precision_manufacturing" :label="$tr('Обладнання')" data-guide-id="util-tab-equipment" />
        <q-tab name="staff" icon="groups" :label="$tr('Персонал')" data-guide-id="util-tab-staff" />
        <q-tab name="points" icon="place" :label="$tr('Пункти забору й черга')" data-guide-id="util-tab-points" />
        <q-tab name="reagents" icon="science" :label="$tr('Реагенти')" data-guide-id="util-tab-reagents" />
        <q-tab name="heatmap" icon="grid_on" :label="$tr('Теплові карти')" data-guide-id="util-tab-heatmap" />
        <q-tab name="recommendations" icon="tips_and_updates" data-guide-id="util-tab-recs" :label="$tr('Рекомендації')"><q-badge v-if="recTotals.total" color="deep-orange" floating>{{ recTotals.total }}</q-badge></q-tab>
      </q-tabs>
      <q-separator />
      <q-tab-panels v-model="tab" animated keep-alive>
        <!-- ---------------------------------------------------------------- обладнання -->
        <q-tab-panel name="equipment" class="q-pa-sm">
          <q-table data-guide-id="util-equipment-table" data-testid="utilEquipmentTable" :data="equipment" :columns="eqColumns" row-key="id" dense flat :loading="loading" :pagination="{ rowsPerPage: 25, sortBy: 'utilizationPct', descending: true }" :no-data-label="$tr('Приладів немає')">
            <template v-slot:body-cell-name="props"><q-td :props="props"><b>{{ props.row.name }}</b> <span class="text-grey-7">{{ props.row.code }}</span> <q-badge v-if="props.row.serviceStatus !== 'ACTIVE'" color="orange" :label="statusLabel(props.row.serviceStatus)" /></q-td></template>
            <template v-slot:body-cell-utilizationPct="props">
              <q-td :props="props" style="min-width: 170px">
                <div class="row items-center no-wrap"><q-linear-progress :value="Math.min(1, props.row.utilizationPct / 100)" :color="levelColor(props.row.level)" size="10px" rounded class="col" /><span class="q-ml-sm text-weight-bold" style="width: 52px; text-align: right">{{ props.row.utilizationPct }}%</span></div>
                <div class="text-caption" :class="'text-' + levelColor(props.row.level)">{{ levelLabel(props.row.level) }}</div>
              </q-td>
            </template>
            <template v-slot:body-cell-peakHour="props"><q-td :props="props">{{ hourOrDash(props.row.peakHour) }}</q-td></template>
            <template v-slot:body-cell-availabilityPct="props"><q-td :props="props" class="text-right"><span :class="props.row.availabilityPct < 90 ? 'text-negative text-weight-bold' : ''">{{ props.row.availabilityPct }}%</span><q-tooltip>{{ tr('Недоступний {0} год: простої {1}, ТО {2}, lockout {3}', [props.row.unavailableHours, props.row.downtimeHours, props.row.maintenanceHours, props.row.lockoutHours]) }}</q-tooltip></q-td></template>
          </q-table>
        </q-tab-panel>

        <!-- ---------------------------------------------------------------- персонал -->
        <q-tab-panel name="staff" class="q-pa-sm">
          <div class="row q-col-gutter-md q-mb-md" data-guide-id="util-staff-shifts" data-testid="utilShifts">
            <div v-for="s in staff.shifts || []" :key="s.code" class="col-12 col-md-4">
              <div class="kpi-tile" :class="s.actions && s.loadPct >= (params.highPct || 85) ? 'kpi-tile--negative' : ''">
                <div class="kpi-tile__label">{{ $tr('{0} · {1}:00 ({2} год)', [shiftLabel(s.code), pad(shiftStart(s.code)), s.hours]) }}</div>
                <div class="kpi-tile__value">{{ s.loadPct }}%</div>
                <q-linear-progress :value="Math.min(1, s.loadPct / 100)" :color="levelColor(s.level)" size="8px" rounded class="q-my-xs" />
                <div class="kpi-tile__hint">{{ tr('дій: {0}, ≈ {1} хв, співробітників: {2}', [s.actions, round1(s.minutes), s.employees]) }}</div>
              </div>
            </div>
          </div>
          <div class="row q-col-gutter-md">
            <div class="col-12 col-lg-5">
              <div class="text-subtitle2 text-weight-bold q-mb-xs">{{ $tr('За ролями') }}</div>
              <q-table :data="staff.roles || []" :columns="roleColumns" row-key="label" dense flat hide-bottom :pagination="{ rowsPerPage: 0 }" :no-data-label="$tr('Дій за період немає')" data-testid="utilRoles">
                <template v-slot:body-cell-label="props"><q-td :props="props">{{ roleLabel(props.row.role) }}</q-td></template>
              </q-table>
            </div>
            <div class="col-12 col-lg-7">
              <div class="text-subtitle2 text-weight-bold q-mb-xs">{{ $tr('Співробітники') }}</div>
              <q-table data-guide-id="util-staff-table" :data="staff.employees || []" :columns="staffColumns" row-key="id" dense flat :pagination="{ rowsPerPage: 15, sortBy: 'actions', descending: true }" :no-data-label="$tr('Дій за період немає')" data-testid="utilStaffTable">
                <template v-slot:body-cell-roleLabel="props"><q-td :props="props">{{ roleLabel(props.row.role) }}</q-td></template>
                <template v-slot:body-cell-loadPct="props">
                  <q-td :props="props" style="min-width: 140px"><div class="row items-center no-wrap"><q-linear-progress :value="Math.min(1, props.row.loadPct / 100)" :color="levelColor(props.row.level)" size="8px" rounded class="col" /><span class="q-ml-sm">{{ props.row.loadPct }}%</span></div></q-td>
                </template>
                <template v-slot:body-cell-peakHour="props"><q-td :props="props">{{ hourOrDash(props.row.peakHour) }}<q-tooltip>{{ kindsText(props.row.kinds) }}</q-tooltip></q-td></template>
              </q-table>
            </div>
          </div>
        </q-tab-panel>

        <!-- ---------------------------------------------------------------- пункти забору й черга -->
        <q-tab-panel name="points" class="q-pa-sm">
          <div class="text-subtitle2 text-weight-bold q-mb-xs">{{ $tr('Пункти забору') }}</div>
          <q-table data-guide-id="util-points-table" data-testid="utilPointsTable" :data="points.points || []" :columns="pointColumns" row-key="id" dense flat :pagination="{ rowsPerPage: 15, sortBy: 'collected', descending: true }" :no-data-label="$tr('Проб за період немає')">
            <template v-slot:body-cell-name="props"><q-td :props="props">{{ props.row.id === '' ? $tr('Без пункту забору') : props.row.name }}</q-td></template>
            <template v-slot:body-cell-peakHour="props"><q-td :props="props">{{ hourOrDash(props.row.peakHour) }}</q-td></template>
          </q-table>
          <div class="row q-col-gutter-md q-mt-sm">
            <div class="col-12 col-lg-7">
              <div class="text-subtitle2 text-weight-bold q-mb-xs">{{ $tr('Електронна черга за годинами (талонів / порушень SLA)') }}</div>
              <svg v-if="queueTotal > 0" :viewBox="`0 0 ${vw} ${vh}`" style="width: 100%; height: 220px" data-guide-id="util-queue-chart" data-testid="utilQueueChart">
                <g v-for="b in queueBars" :key="b.hour">
                  <rect :x="b.x" :y="b.y" :width="barW" :height="b.h" fill="#4274A7" rx="2"><title>{{ pad(b.hour) }}:00 — {{ tr('талонів: {0}', [b.issued]) }}</title></rect>
                  <rect v-if="b.breaches" :x="b.x" :y="b.y" :width="barW" :height="b.hb" fill="#e53935" rx="2"><title>{{ pad(b.hour) }}:00 — {{ tr('порушень SLA: {0}', [b.breaches]) }}</title></rect>
                  <text v-if="b.issued" :x="b.x + barW / 2" :y="b.y - 3" text-anchor="middle" font-size="10" fill="#374151">{{ b.issued }}</text>
                  <text :x="b.x + barW / 2" :y="vh - 8" text-anchor="middle" font-size="10" :fill="b.peak ? '#c2620b' : '#6b7280'" :font-weight="b.peak ? 700 : 400">{{ pad(b.hour) }}</text>
                </g>
              </svg>
              <empty-state v-else :title="$tr('За період талонів черги немає')" icon="confirmation_number" />
            </div>
            <div class="col-12 col-lg-5">
              <div class="text-subtitle2 text-weight-bold q-mb-xs">{{ $tr('За послугами черги') }}</div>
              <q-table :data="points.queueByService || []" :columns="queueColumns" row-key="code" dense flat hide-bottom :pagination="{ rowsPerPage: 0 }" :no-data-label="$tr('За період талонів черги немає')" data-testid="utilQueueTable" />
            </div>
          </div>
        </q-tab-panel>

        <!-- ---------------------------------------------------------------- реагенти -->
        <q-tab-panel name="reagents" class="q-pa-sm">
          <div class="text-caption text-grey-7 q-mb-sm">{{ tr('Темп витрати за останні {0} діб; прогноз потреби на {1} діб. Дата вичерпання — за поточним темпом.', [reagents.windowDays || params.windowDays || 28, reagents.horizonDays || params.horizonDays || 30]) }}</div>
          <q-table data-guide-id="util-reagent-table" data-testid="utilReagentTable" :data="reagents.lots || []" :columns="reagentColumns" row-key="reagentName" dense flat :pagination="{ rowsPerPage: 25 }" :no-data-label="$tr('Лотів реагентів немає')">
            <template v-slot:body-cell-severity="props"><q-td :props="props"><q-badge :color="sevColor(props.row.severity)" :label="sevLabel(props.row.severity)" /></q-td></template>
            <template v-slot:body-cell-reagentName="props"><q-td :props="props"><b>{{ props.row.reagentName }}</b><span v-if="props.row.testCode" class="text-grey-7"> · {{ props.row.testCode }}</span><div v-if="props.row.analyzerName" class="text-caption text-grey-7">{{ props.row.analyzerName }}</div></q-td></template>
            <template v-slot:body-cell-daysLeft="props"><q-td :props="props" class="text-right"><span :class="props.row.severity === 'CRITICAL' ? 'text-negative text-weight-bold' : ''">{{ props.row.daysLeft === null || props.row.daysLeft === undefined ? '—' : props.row.daysLeft }}</span></q-td></template>
            <template v-slot:body-cell-runOutDate="props"><q-td :props="props">{{ props.row.runOutDate ? fmtDate(props.row.runOutDate) : '—' }}</q-td></template>
            <template v-slot:body-cell-earliestExpiry="props"><q-td :props="props">{{ fmtDate(props.row.earliestExpiry) }}</q-td></template>
            <template v-slot:body-cell-dailyRate="props"><q-td :props="props" class="text-right">{{ props.row.dailyRate }}<q-tooltip>{{ props.row.rateSource === 'CONSUMPTION' ? $tr('за списаннями лотів') : props.row.rateSource === 'RESULTS' ? $tr('за кількістю результатів приладу') : $tr('списань і результатів немає') }}</q-tooltip></q-td></template>
          </q-table>
          <div class="text-subtitle2 text-weight-bold q-mt-md q-mb-xs">{{ $tr('Склад: позиції реагентів за нормами витрати') }}</div>
          <q-table :data="reagents.stockItems || []" :columns="stockColumns" row-key="itemId" dense flat :pagination="{ rowsPerPage: 15 }" :no-data-label="$tr('Норм витрати складу немає')" data-testid="utilStockTable">
            <template v-slot:body-cell-severity="props"><q-td :props="props"><q-badge :color="sevColor(props.row.severity)" :label="sevLabel(props.row.severity)" /></q-td></template>
          </q-table>
        </q-tab-panel>

        <!-- ---------------------------------------------------------------- теплові карти -->
        <q-tab-panel name="heatmap" class="q-pa-sm">
          <div class="row items-center q-mb-sm">
            <q-btn-toggle v-model="heatKind" dense no-caps unelevated toggle-color="primary" data-guide-id="util-heat-kind" data-testid="utilHeatKind" :options="heatOptions" @input="loadHeat" />
            <q-space />
            <span class="text-caption text-grey-7">{{ $tr('Година доби (за Києвом) × ресурс; число — сума за період') }}</span>
          </div>
          <util-heatmap v-if="heat" :grid="heat" data-guide-id="util-heatmap" />
        </q-tab-panel>

        <!-- ---------------------------------------------------------------- рекомендації -->
        <q-tab-panel name="recommendations" class="q-pa-sm">
          <div class="text-caption text-grey-7 q-mb-sm">{{ $tr('Прості правила: пікові години, простої приладів, ТО у пікові години, блокування за ВКЯ, перевантажені зміни, порушення SLA черги, реагенти, що закінчуються.') }}</div>
          <div v-if="recommendations.length" data-guide-id="util-recs" data-testid="utilRecs">
            <q-card v-for="(r, i) in recommendations" :key="i" flat bordered class="q-mb-sm util-rec" :class="'util-rec--' + r.severity.toLowerCase()" :data-testid="`utilRec-${r.code}`">
              <q-card-section class="row no-wrap items-start q-py-sm">
                <q-icon :name="sevIcon(r.severity)" :color="sevColor(r.severity)" size="24px" class="q-mr-sm" />
                <div class="col">
                  <div class="text-weight-bold">{{ recTitle(r) }} <q-badge outline color="grey-7" class="q-ml-xs">{{ resLabel(r) }}</q-badge></div>
                  <div class="text-body2 text-grey-9">{{ recDetail(r) }}</div>
                </div>
                <q-badge :color="sevColor(r.severity)" :label="sevLabel(r.severity)" />
              </q-card-section>
            </q-card>
          </div>
          <empty-state v-else :title="$tr('Рекомендацій немає')" icon="thumb_up" :hint="$tr('За вибраний період завантаження ресурсів у межах норми')" />
        </q-tab-panel>
      </q-tab-panels>
    </div>
  </div>
</template>

<script>
import { tr as _tr } from '@/i18n';
import { tr } from '../../../utils/text';
import { allows } from '../../../utils/resultRules';
import apiMixin from '../../../mixins/apiMixin';
import UtilHeatmap from '../../../components/charts/UtilHeatmap.vue';
import { daysAgoIso, todayIso, formatDate } from '../../../utils/format';

const DEFAULTS = { dayStart: 8, dayEnd: 20, capacity: 40, minutesPerAction: 2.5, shiftHours: 8, peakFactor: 1.5, lowPct: 25, highPct: 85, dayFrom: 7, eveningFrom: 15, nightFrom: 23, windowDays: 28, horizonDays: 30 };
const EXPORT_SECTION = { equipment: 'equipment', staff: 'staff', points: 'collection-points', reagents: 'forecast/reagents', heatmap: 'heatmap', recommendations: 'recommendations' };
const KINDS = { SAMPLE_COLLECT: _tr('забір проб'), SAMPLE_RECEIVE: _tr('прийом проб'), STAGE: _tr('стадії проб'), RESULT_ENTER: _tr('введення результатів'), RESULT_VERIFY: _tr('верифікація'), QUEUE_CALL: _tr('виклики черги'), EQUIPMENT_LOG: _tr('журнал обладнання'), AUDIT: _tr('інші дії') };

export default {
  name: 'UtilizationPage',
  components: { UtilHeatmap },
  mixins: [apiMixin],
  data () {
    return {
      tab: 'equipment', paramsOpen: false, filters: { from: daysAgoIso(13), to: todayIso(), ...DEFAULTS },
      equipmentRes: {}, staff: {}, points: {}, reagents: {}, recs: {}, heat: null, heatKind: 'equipment',
      heatOptions: [{ value: 'equipment', label: _tr('Прилади') }, { value: 'staff', label: _tr('Персонал') }, { value: 'collection-points', label: _tr('Пункти забору') }, { value: 'queue', label: _tr('Черга') }],
      vw: 640, vh: 220,
      eqColumns: [
        { name: 'name', label: _tr('Прилад'), field: 'name', align: 'left', sortable: true },
        { name: 'tests', label: _tr('Показників'), field: 'tests', align: 'right', sortable: true },
        { name: 'testsPerWorkHour', label: _tr('Показників/год'), field: 'testsPerWorkHour', align: 'right', sortable: true },
        { name: 'activeHours', label: _tr('Годин роботи'), field: 'activeHours', align: 'right', sortable: true },
        { name: 'utilizationPct', label: _tr('Завантаженість'), field: 'utilizationPct', align: 'left', sortable: true },
        { name: 'avgAnalysisMinutes', label: _tr('Середній аналіз, хв'), field: r => (r.avgAnalysisMinutes === null || r.avgAnalysisMinutes === undefined ? '—' : r.avgAnalysisMinutes), align: 'right', sortable: true },
        { name: 'peakHour', label: _tr('Пік'), field: 'peakHour', align: 'left', sortable: true },
        { name: 'downtimeHours', label: _tr('Простої, год'), field: 'downtimeHours', align: 'right', sortable: true },
        { name: 'maintenanceHours', label: _tr('ТО, год'), field: 'maintenanceHours', align: 'right', sortable: true },
        { name: 'lockoutHours', label: _tr('Lockout ВКЯ, год'), field: 'lockoutHours', align: 'right', sortable: true },
        { name: 'availabilityPct', label: _tr('Доступність'), field: 'availabilityPct', align: 'right', sortable: true }
      ],
      roleColumns: [
        { name: 'label', label: _tr('Роль'), field: 'label', align: 'left' },
        { name: 'employees', label: _tr('Співробітників'), field: 'employees', align: 'right' },
        { name: 'actions', label: _tr('Дій'), field: 'actions', align: 'right' },
        { name: 'minutes', label: _tr('≈ хв'), field: 'minutes', align: 'right' },
        { name: 'avgActionsPerEmployee', label: _tr('Дій на особу'), field: 'avgActionsPerEmployee', align: 'right' }
      ],
      staffColumns: [
        { name: 'name', label: _tr('Співробітник'), field: 'name', align: 'left', sortable: true },
        { name: 'roleLabel', label: _tr('Роль'), field: 'roleLabel', align: 'left', sortable: true },
        { name: 'actions', label: _tr('Дій'), field: 'actions', align: 'right', sortable: true },
        { name: 'estimatedMinutes', label: _tr('≈ хв'), field: 'estimatedMinutes', align: 'right', sortable: true },
        { name: 'activeDays', label: _tr('Днів'), field: 'activeDays', align: 'right', sortable: true },
        { name: 'loadPct', label: _tr('Зайнятість'), field: 'loadPct', align: 'left', sortable: true },
        { name: 'peakHour', label: _tr('Пік'), field: 'peakHour', align: 'left', sortable: true }
      ],
      pointColumns: [
        { name: 'name', label: _tr('Пункт забору'), field: 'name', align: 'left', sortable: true },
        { name: 'collected', label: _tr('Проб зібрано'), field: 'collected', align: 'right', sortable: true },
        { name: 'perWorkHour', label: _tr('Проб/год'), field: 'perWorkHour', align: 'right', sortable: true },
        { name: 'peakHour', label: _tr('Пік'), field: 'peakHour', align: 'left', sortable: true },
        { name: 'rejected', label: _tr('Браковано'), field: 'rejected', align: 'right', sortable: true },
        { name: 'avgTransitMinutes', label: _tr('Забір → отримання, хв'), field: r => (r.avgTransitMinutes === null || r.avgTransitMinutes === undefined ? '—' : r.avgTransitMinutes), align: 'right', sortable: true }
      ],
      queueColumns: [
        { name: 'name', label: _tr('Послуга'), field: 'name', align: 'left' },
        { name: 'issued', label: _tr('Талонів'), field: 'issued', align: 'right' },
        { name: 'served', label: _tr('Обслуговано'), field: 'served', align: 'right' },
        { name: 'avgWaitMinutes', label: _tr('Очікування, хв'), field: r => (r.avgWaitMinutes === null || r.avgWaitMinutes === undefined ? '—' : r.avgWaitMinutes), align: 'right' },
        { name: 'slaBreaches', label: _tr('Порушень SLA'), field: 'slaBreaches', align: 'right' }
      ],
      reagentColumns: [
        { name: 'severity', label: _tr('Стан'), field: 'severity', align: 'left', sortable: true },
        { name: 'reagentName', label: _tr('Реагент'), field: 'reagentName', align: 'left', sortable: true },
        { name: 'remaining', label: _tr('Залишок, од.'), field: 'remaining', align: 'right', sortable: true },
        { name: 'dailyRate', label: _tr('Темп, од./добу'), field: 'dailyRate', align: 'right', sortable: true },
        { name: 'daysLeft', label: _tr('Вистачить, діб'), field: 'daysLeft', align: 'right', sortable: true },
        { name: 'runOutDate', label: _tr('Вичерпається'), field: 'runOutDate', align: 'left' },
        { name: 'earliestExpiry', label: _tr('Найближчий строк'), field: 'earliestExpiry', align: 'left', sortable: true },
        { name: 'wasteUnits', label: _tr('Не встигнуть, од.'), field: 'wasteUnits', align: 'right', sortable: true },
        { name: 'suggestedOrder', label: _tr('Заявка, од.'), field: 'suggestedOrder', align: 'right', sortable: true }
      ],
      stockColumns: [
        { name: 'severity', label: _tr('Стан'), field: 'severity', align: 'left' },
        { name: 'name', label: _tr('Позиція'), field: 'name', align: 'left' },
        { name: 'balance', label: _tr('Залишок'), field: r => `${r.balance} ${r.unit}`, align: 'right' },
        { name: 'dailyRate', label: _tr('Темп на добу'), field: 'dailyRate', align: 'right' },
        { name: 'daysLeft', label: _tr('Вистачить, діб'), field: r => (r.daysLeft === null || r.daysLeft === undefined ? '—' : r.daysLeft), align: 'right' },
        { name: 'suggestedOrder', label: _tr('Заявка'), field: r => `${r.suggestedOrder} ${r.unit}`, align: 'right' }
      ]
    };
  },
  computed: {
    equipment () { return this.equipmentRes.rows || []; },
    eqTotals () { return this.equipmentRes.totals || {}; },
    staffTotals () { return this.staff.totals || {}; },
    pointTotals () { return this.points.totals || {}; },
    rgTotals () { return this.reagents.totals || {}; },
    recTotals () { return this.recs.totals || {}; },
    recommendations () { return this.recs.items || []; },
    params () { return this.equipmentRes.parameters || this.filters; },
    exportable () { return !this.loading && allows(this.$store.state.context.rights, 'UtilizationExport'); },
    queueByHour () { return this.points.queueByHour || []; },
    queueTotal () { return this.queueByHour.reduce((s, h) => s + Number(h.issued || 0), 0); },
    queueMax () { return Math.max(1, ...this.queueByHour.map(h => Number(h.issued || 0))); },
    barW () { return (this.vw - 20) / 24 - 4; },
    queuePeaks () { return this.pointTotals.queuePeakHours || []; },
    queueBars () {
      const innerH = this.vh - 36;
      return this.queueByHour.map(h => {
        const hh = (Number(h.issued || 0) / this.queueMax) * innerH;
        const hb = (Number(h.slaBreaches || 0) / this.queueMax) * innerH;
        return { hour: h.hour, issued: Number(h.issued || 0), breaches: Number(h.slaBreaches || 0), x: 10 + h.hour * ((this.vw - 20) / 24), y: this.vh - 22 - hh, h: hh, hb, peak: this.queuePeaks.includes(h.hour) };
      });
    }
  },
  created () { this.load(); },
  methods: {
    tr,
    pad (n) { return String(n === undefined || n === null ? 0 : n).padStart(2, '0'); },
    round1 (n) { return Math.round(Number(n || 0) * 10) / 10; },
    hourOrDash (h) { return h === null || h === undefined ? '—' : `${this.pad(h)}:00`; },
    fmtDate (d) { return formatDate(d); },
    // Дати розрахунку — межі київської доби, передаємо як UTC; сервер групує за київською годиною
    query (extra = {}) {
      const f = this.filters;
      const from = f.from ? new Date(`${f.from}T00:00:00`).toISOString() : undefined;
      const to = f.to ? new Date(`${f.to}T23:59:59`).toISOString() : undefined;
      return { from, to, dayStart: f.dayStart, dayEnd: f.dayEnd, capacity: f.capacity, minutesPerAction: f.minutesPerAction, shiftHours: f.shiftHours, peakFactor: f.peakFactor, lowPct: f.lowPct, highPct: f.highPct, dayFrom: f.dayFrom, eveningFrom: f.eveningFrom, nightFrom: f.nightFrom, windowDays: f.windowDays, horizonDays: f.horizonDays, ...extra };
    },
    resetParams () { this.filters = { ...this.filters, ...DEFAULTS }; this.load(); },
    async load () {
      this.loading = true;
      this.apiError = null;
      try {
        const q = this.query();
        const [eq, st, pt, rg, rc] = await Promise.all([
          this.callApi(() => this.$api.utilization('equipment', q), { loading: false }),
          this.callApi(() => this.$api.utilization('staff', q), { loading: false, silent: true }),
          this.callApi(() => this.$api.utilization('collection-points', q), { loading: false, silent: true }),
          this.callApi(() => this.$api.utilization('forecast/reagents', q), { loading: false, silent: true }),
          this.callApi(() => this.$api.utilization('recommendations', q), { loading: false, silent: true })
        ]);
        this.equipmentRes = eq || {}; this.staff = st || {}; this.points = pt || {}; this.reagents = rg || {}; this.recs = rc || {};
        await this.loadHeat();
      } finally { this.loading = false; }
    },
    async loadHeat () {
      this.heat = await this.callApi(() => this.$api.utilization('heatmap', this.query({ kind: this.heatKind })), { loading: false, silent: true }) || null;
    },
    onTab () { /* дані всіх розділів завантажено разом із періодом */ },
    exportCurrent (format) {
      const section = EXPORT_SECTION[this.tab];
      const extra = this.tab === 'heatmap' ? { kind: this.heatKind } : {};
      this.$openApiFile(this.$api.utilizationUrl(section, format, this.query(extra)), { download: true });
    },
    // ----- підписи
    statusLabel (s) { return { ACTIVE: _tr('Працює'), MAINTENANCE: _tr('ТО'), REPAIR: _tr('Ремонт'), RETIRED: _tr('Виведено') }[s] || s; },
    levelLabel (l) { return { LOW: _tr('Низьке'), NORMAL: _tr('Помірне'), HIGH: _tr('Високе') }[l] || l; },
    levelColor (l) { return { LOW: 'blue-grey-5', NORMAL: 'positive', HIGH: 'negative' }[l] || 'primary'; },
    shiftLabel (c) { return { DAY: _tr('Денна зміна'), EVENING: _tr('Вечірня зміна'), NIGHT: _tr('Нічна зміна') }[c] || c; },
    shiftStart (c) { const p = this.params; return { DAY: p.dayFrom, EVENING: p.eveningFrom, NIGHT: p.nightFrom }[c]; },
    roleLabel (r) { return { LAB_ADMIN: _tr('Адміністратор'), LAB_DOCTOR: _tr('Лікар-лаборант'), LAB_TECHNICIAN: _tr('Лаборант'), PHLEBOTOMIST: _tr('Медсестра (забір)'), REGISTRAR: _tr('Реєстратор'), COURIER: _tr('Кур\'єр'), LOGISTICS_MAN: _tr('Логіст'), SENIOR_NURSE: _tr('Старша медсестра'), PATHOLOGIST: _tr('Патологоанатом'), HISTOTECHNICIAN: _tr('Гістотехнік'), LAB_HEAD: _tr('Завідувач лабораторії'), QUALITY_MANAGER: _tr('Менеджер якості'), BACTERIOLOGIST: _tr('Лікар-бактеріолог'), AUDITOR: _tr('Аудитор') }[r] || _tr('Без ролі ЛІС'); },
    kindsText (kinds) { return Object.keys(kinds || {}).map(k => `${KINDS[k] || k}: ${kinds[k]}`).join(', '); },
    sevColor (s) { return { CRITICAL: 'negative', WARNING: 'orange-8', INFO: 'blue-6', OK: 'positive' }[s] || 'grey'; },
    sevLabel (s) { return { CRITICAL: _tr('Критично'), WARNING: _tr('Увага'), INFO: _tr('Інформація'), OK: _tr('Норма') }[s] || s; },
    sevIcon (s) { return { CRITICAL: 'error', WARNING: 'warning', INFO: 'info' }[s] || 'info'; },
    resLabel (r) {
      if (r.resourceType === 'STAFF' && ['DAY', 'EVENING', 'NIGHT'].includes(r.resourceId)) return this.shiftLabel(r.resourceId);
      if (r.code === 'UTL-STAFF-PEAK') return _tr('Персонал');
      if (r.code === 'UTL-SCHEDULE-MAINT') return _tr('Графік ТО');
      if (r.code === 'UTL-QUEUE-SLA') return _tr('Електронна черга');
      return r.resourceName;
    },
    recTitle (r) {
      return ({
        'UTL-EQ-HIGH': _tr('Прилад перевантажений'), 'UTL-EQ-IDLE': _tr('Прилад не використовувався'), 'UTL-EQ-LOW': _tr('Прилад недовантажений'), 'UTL-EQ-MAINT-PEAK': _tr('ТО припадає на пікові години'),
        'UTL-EQ-LOCKOUT': _tr('Часті блокування за ВКЯ'), 'UTL-EQ-DOWNTIME': _tr('Низька доступність приладу'), 'UTL-SCHEDULE-MAINT': _tr('Найкращі години для планового ТО'),
        'UTL-STAFF-SHIFT-HIGH': _tr('Зміна перевантажена'), 'UTL-STAFF-SHIFT-LOW': _tr('Зміна недовантажена'), 'UTL-STAFF-PEAK': _tr('Пікові години навантаження персоналу'), 'UTL-STAFF-EMP-HIGH': _tr('Високе навантаження співробітника'),
        'UTL-CP-PEAK': _tr('Пікові години пункту забору'), 'UTL-QUEUE-SLA': _tr('Порушення SLA очікування в черзі'), 'UTL-RGT-RUNOUT': _tr('Реагент закінчується'), 'UTL-RGT-WASTE': _tr('Реагент не буде використано до кінця терміну')
      })[r.code] || r.title;
    },
    recDetail (r) {
      const p = r.params || {};
      switch (r.code) {
        case 'UTL-EQ-HIGH': return tr('Завантаженість {0}% (межа {1}%). Розподіліть частину показників на інший прилад або додайте зміну в години піку: {2}.', [p.pct, p.limit, p.hours]);
        case 'UTL-EQ-IDLE': return _tr('За період немає жодного результату з цього приладу. Перевірте підключення або розгляньте його виведення з обслуговування.');
        case 'UTL-EQ-LOW': return tr('Завантаженість {0}% (межа {1}%). Розгляньте перенесення показників з інших приладів; найтихіша година для ТО — {2}.', [p.pct, p.limit, p.hour]);
        case 'UTL-EQ-MAINT-PEAK': return tr('ТО/калібрування/ремонт у пікові години ({0}): подій {1}, планів {2}. Перенесіть на {3}.', [p.hours, p.events, p.plans, p.hour]);
        case 'UTL-EQ-LOCKOUT': return tr('Блокувань за ВКЯ: {0}, разом {1} год. Перегляньте причини (калібрування, реагенти, ТО) і заплануйте профілактику.', [p.count, p.hours]);
        case 'UTL-EQ-DOWNTIME': return tr('Прилад був недоступний {0} год за період (доступність {1}%): простої, ТО й блокування за ВКЯ.', [p.hours, p.pct]);
        case 'UTL-SCHEDULE-MAINT': return tr('Найменше навантаження приладів у робочі години — {0}. Плануйте ТО й калібрування на цей час.', [p.hours]);
        case 'UTL-STAFF-SHIFT-HIGH': return tr('Навантаження зміни {0}% (межа {1}%) за {2} співробітників. Додайте співробітника або перенесіть частину дій на іншу зміну.', [p.pct, p.limit, p.employees]);
        case 'UTL-STAFF-SHIFT-LOW': return tr('Навантаження зміни {0}% (межа {1}%). Розгляньте скорочення складу зміни або перенесення дій з пікових змін.', [p.pct, p.limit]);
        case 'UTL-STAFF-PEAK': return tr('Найбільше дій припадає на {0}. Посильте склад у ці години (зсув початку зміни, перерви поза піком).', [p.hours]);
        case 'UTL-STAFF-EMP-HIGH': return tr('Оціночно {0} хв — {1}% зміни.', [p.minutes, p.pct]);
        case 'UTL-CP-PEAK': return tr('Піки забору о {0} ({1} проб за період). Посильте пункт у ці години й не призначайте в них ТО/інвентаризацію.', [p.hours, p.samples]);
        case 'UTL-QUEUE-SLA': return tr('Перевищено норматив очікування в {0}% талонів; найгірші години — {1}. Відкрийте додаткове вікно/кабінет у ці години.', [p.pct, p.hours]);
        case 'UTL-RGT-RUNOUT': return p.days === null || p.days === undefined ? tr('Залишок {0} од. Лот прострочений або вичерпаний.', [p.remaining]) : tr('Залишок {0} од., темп {1} од./добу — вистачить на {2} діб. Рекомендована заявка: {3} од. на {4} діб.', [p.remaining, p.rate, p.days, p.order, p.horizon]);
        case 'UTL-RGT-WASTE': return tr('За поточного темпу {0} од. не встигнуть використати до кінця терміну придатності. Не закуповуйте більше, використайте лот першим (FEFO).', [p.units]);
        default: return r.detail;
      }
    }
  }
};
</script>

<style scoped>
.util-rec--critical { border-left: 4px solid #e53935; }
.util-rec--warning { border-left: 4px solid #fb8c00; }
.util-rec--info { border-left: 4px solid #1e88e5; }
</style>
