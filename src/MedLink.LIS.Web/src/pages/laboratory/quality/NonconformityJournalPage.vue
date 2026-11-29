<template>
  <div class="nc-page" data-testid="nonconformityPage">
    <page-header :title="$tr('Журнал невідповідностей')" icon="fas fa-exclamation-triangle" :subtitle="$tr('Невідповідна робота і коригувальні дії (CAPA) за ISO 15189 §7.5, §8.7: відбраковка зразків і блокування ВКЯ реєструються автоматично')" :breadcrumbs="[{ label: $tr('Журнал невідповідностей') }]">
      <q-btn flat dense color="primary" icon="assignment_ind" :label="$tr('Мої дії{0}', [badge.myOpenActions ? ' (' + badge.myOpenActions + ')' : ''])" data-guide-id="nc-my-actions-btn" data-testid="ncMyActions" @click="openMy" />
      <q-btn-dropdown flat dense color="primary" icon="download" :label="$tr('Звіт для аналізу керівництвом')" data-guide-id="nc-review-report">
        <q-list dense><q-item v-for="f in ['xlsx', 'pdf']" :key="f" clickable v-close-popup @click="reviewReport(f)"><q-item-section>{{ f.toUpperCase() }}</q-item-section></q-item></q-list>
      </q-btn-dropdown>
      <q-btn v-if="canSettings" flat dense color="primary" icon="settings" data-guide-id="nc-settings-btn" @click="openSettings"><q-tooltip>{{ $tr('Налаштування CAPA') }}</q-tooltip></q-btn>
      <q-btn flat dense color="primary" icon="refresh" :label="$tr('Оновити')" :loading="loading" data-guide-id="nc-refresh" @click="load" />
      <q-btn v-if="canCreate" unelevated dense color="primary" icon="add" :label="$tr('Зареєструвати')" data-guide-id="nc-create" data-testid="ncCreate" @click="openCreate" />
    </page-header>

    <!-- Лічильники -->
    <div class="row q-gutter-sm q-mb-sm" data-guide-id="nc-counters">
      <q-chip clickable square color="orange-1" text-color="orange-10" icon="pending_actions" data-guide-id="nc-counter-open" @click="quickFilter('open')">
        {{ $tr('Відкриті:') }} <b class="q-ml-xs">{{ summary.open || 0 }}</b>
      </q-chip>
      <q-chip clickable square :color="summary.overdue ? 'red-1' : 'grey-2'" :text-color="summary.overdue ? 'red-9' : 'grey-8'" icon="alarm" data-guide-id="nc-counter-overdue" @click="quickFilter('overdue')">
        {{ $tr('Прострочені:') }} <b class="q-ml-xs">{{ summary.overdue || 0 }}</b>
      </q-chip>
      <q-chip v-for="(n, code) in (summary.bySource || {})" :key="code" clickable dense square color="blue-grey-1" text-color="blue-grey-9" data-guide-id="nc-counter-source" @click="quickFilter('source', code)">
        {{ sourceLabels[code] || code }}: <b class="q-ml-xs">{{ n }}</b>
      </q-chip>
    </div>

    <!-- Фільтри -->
    <div class="medlink-card q-pa-sm q-mb-sm row q-col-gutter-sm items-center">
      <div class="col-12 col-md-2"><q-select v-model="filter.status" :options="statusOptions" emit-value map-options multiple use-chips clearable dense outlined :label="$tr('Стан')" data-guide-id="nc-filter-status" @input="reload" /></div>
      <div class="col-6 col-md-2"><q-select v-model="filter.source" :options="sourceOptions" emit-value map-options clearable dense outlined :label="$tr('Джерело')" data-guide-id="nc-filter-source" @input="reload" /></div>
      <div class="col-6 col-md-2"><q-select v-model="filter.stage" :options="stageOptions" emit-value map-options clearable dense outlined :label="$tr('Етап')" data-guide-id="nc-filter-stage" @input="reload" /></div>
      <div class="col-6 col-md-1"><q-select v-model="filter.severity" :options="severityOptions" emit-value map-options clearable dense outlined :label="$tr('Тяжкість')" data-guide-id="nc-filter-severity" @input="reload" /></div>
      <div class="col-6 col-md-1"><q-input v-model="filter.from" type="date" dense outlined :label="$tr('З')" stack-label data-guide-id="nc-filter-from" @input="reload" /></div>
      <div class="col-6 col-md-1"><q-input v-model="filter.to" type="date" dense outlined :label="$tr('По')" stack-label data-guide-id="nc-filter-to" @input="reload" /></div>
      <div class="col-6 col-md-2"><q-input v-model="filter.search" dense outlined clearable debounce="400" :label="$tr('Пошук: номер, опис, штрихкод')" data-guide-id="nc-filter-search" @input="reload"><template v-slot:prepend><q-icon name="search" /></template></q-input></div>
      <div class="col-12 col-md-1"><q-toggle v-model="filter.overdue" dense :label="$tr('Прострочені')" color="negative" data-guide-id="nc-filter-overdue" @input="reload" /></div>
    </div>

    <div class="medlink-card">
      <q-table :data="items" :columns="columns" row-key="id" dense flat :loading="loading" :pagination.sync="pagination" :rows-per-page-options="[25, 50, 100]" :no-data-label="$tr('Невідповідностей не знайдено')" data-guide-id="nc-table" data-testid="ncTable" @request="onRequest">
        <template v-slot:body="props">
          <q-tr :props="props" class="cursor-pointer" data-guide-id="nc-row" data-testid="ncRow" @click="openDetail(props.row)">
            <q-td key="number" :props="props"><b>{{ props.row.number }}</b><q-icon v-if="props.row.isAutomatic" name="smart_toy" size="xs" color="grey-6" class="q-ml-xs"><q-tooltip>{{ $tr('Зареєстровано автоматично') }}</q-tooltip></q-icon></q-td>
            <q-td key="detectedAt" :props="props">{{ formatDateTime(props.row.detectedAt) }}</q-td>
            <q-td key="source" :props="props">{{ props.row.sourceLabel }}</q-td>
            <q-td key="stage" :props="props">{{ props.row.stageLabel }}</q-td>
            <q-td key="severity" :props="props"><q-chip dense square :color="severityColor(props.row.severity)">{{ props.row.severityLabel }}</q-chip></q-td>
            <q-td key="description" :props="props" class="nc-desc">{{ props.row.description }}</q-td>
            <q-td key="links" :props="props" @click.stop>
              <router-link v-if="props.row.orderId" :to="{ name: 'lab-order-card', params: { id: props.row.orderId } }" data-guide-id="nc-row-order">{{ props.row.orderNumber || $tr('Направлення') }}</router-link>
              <span v-if="props.row.sampleBarcode" class="text-grey-7 q-ml-xs">· {{ props.row.sampleBarcode }}</span>
              <router-link v-if="props.row.analyzerId" :to="{ name: 'lab-analyzers', query: { id: props.row.analyzerId } }" class="q-ml-xs" data-guide-id="nc-row-analyzer">{{ props.row.analyzerName || props.row.analyzerCode || $tr('Прилад') }}</router-link>
              <span v-if="props.row.testCode" class="text-grey-7 q-ml-xs">· {{ props.row.testCode }}</span>
            </q-td>
            <q-td key="responsible" :props="props">{{ props.row.responsibleName || '—' }}</q-td>
            <q-td key="dueDate" :props="props" :class="props.row.isOverdue ? 'text-negative text-weight-bold' : ''">{{ props.row.dueDate ? formatDate(props.row.dueDate) : '—' }}<q-icon v-if="props.row.isOverdue" name="alarm" class="q-ml-xs"><q-tooltip>{{ $tr('Строк минув') }}</q-tooltip></q-icon></q-td>
            <q-td key="status" :props="props"><q-chip dense square :color="statusColor(props.row.status)" data-guide-id="nc-row-status">{{ props.row.statusLabel }}</q-chip></q-td>
          </q-tr>
        </template>
      </q-table>
    </div>

    <!-- Картка невідповідності -->
    <q-dialog v-model="detailOpen">
      <q-card style="min-width: 640px; max-width: 900px" data-guide-id="nc-detail">
        <q-card-section class="row items-center">
          <div class="text-h6">{{ detail.item && detail.item.number }}</div>
          <q-chip v-if="detail.item" dense square class="q-ml-sm" :color="statusColor(detail.item.status)">{{ detail.item.statusLabel }}</q-chip>
          <q-space />
          <q-btn v-if="canManage && detail.item && !isClosed(detail.item.status)" flat dense color="primary" icon="edit" :label="$tr('Редагувати')" data-guide-id="nc-edit" data-testid="ncEdit" @click="openEdit(detail.item)" />
          <q-btn flat round dense icon="close" v-close-popup />
        </q-card-section>
        <q-card-section v-if="detail.item" class="q-pt-none">
          <div class="row q-col-gutter-sm text-body2">
            <div class="col-6"><span class="text-grey-7">{{ $tr('Виявлено:') }}</span> {{ formatDateTime(detail.item.detectedAt) }} · {{ detail.item.detectedByName || $tr('система') }}</div>
            <div class="col-6"><span class="text-grey-7">{{ $tr('Джерело / етап:') }}</span> {{ detail.item.sourceLabel }} · {{ detail.item.stageLabel }}</div>
            <div class="col-6"><span class="text-grey-7">{{ $tr('Тяжкість:') }}</span> {{ detail.item.severityLabel }}</div>
            <div class="col-6"><span class="text-grey-7">{{ $tr('Відповідальний / строк:') }}</span> {{ detail.item.responsibleName || '—' }} · <span :class="detail.item.isOverdue ? 'text-negative text-weight-bold' : ''">{{ detail.item.dueDate ? formatDate(detail.item.dueDate) : '—' }}</span></div>
            <div v-if="detail.item.orderId || detail.item.analyzerId" class="col-12">
              <span class="text-grey-7">{{ $tr('Пов\'язано:') }}</span>
              <router-link v-if="detail.item.orderId" :to="{ name: 'lab-order-card', params: { id: detail.item.orderId } }" class="q-ml-xs" data-guide-id="nc-link-order">{{ $tr('направлення {0}', [detail.item.orderNumber]) }}</router-link>
              <span v-if="detail.item.sampleBarcode" class="q-ml-xs">{{ $tr('пробірка {0}', [detail.item.sampleBarcode]) }}</span>
              <router-link v-if="detail.item.analyzerId" :to="{ name: 'lab-analyzers', query: { id: detail.item.analyzerId } }" class="q-ml-xs" data-guide-id="nc-link-analyzer">{{ $tr('прилад {0}', [detail.item.analyzerName || detail.item.analyzerCode]) }}</router-link>
              <span v-if="detail.item.testCode" class="q-ml-xs">{{ $tr('показник {0}', [detail.item.testCode]) }}</span>
            </div>
          </div>
          <q-list dense bordered separator class="q-mt-sm rounded-borders">
            <q-item v-for="f in detailFields" :key="f.key"><q-item-section><q-item-label caption>{{ f.label }}</q-item-label><q-item-label class="nc-pre">{{ detail.item[f.key] || '—' }}</q-item-label></q-item-section></q-item>
          </q-list>
          <div class="q-mt-md" data-guide-id="nc-actions" data-testid="ncActions">
            <div class="row items-center">
              <div class="text-subtitle2">{{ $tr('Коригувальні дії') }}</div><q-space />
              <q-btn v-if="canManage && !isClosed(detail.item.status)" flat dense color="primary" icon="add" :label="$tr('Додати дію')" data-guide-id="nc-action-add" data-testid="ncActionAdd" @click="openAction" />
            </div>
            <q-list dense bordered separator class="rounded-borders">
              <q-item v-for="a in (detail.actions || [])" :key="a.id" :data-testid="`ncAction-${a.no}`">
                <q-item-section avatar><q-icon :name="a.status === 'DONE' ? 'check_circle' : a.status === 'CANCELLED' ? 'cancel' : 'pending'" :color="a.status === 'DONE' ? 'positive' : a.isOverdue ? 'negative' : 'grey-7'" /></q-item-section>
                <q-item-section>
                  <q-item-label>{{ a.no }}. {{ a.description }}</q-item-label>
                  <q-item-label caption>{{ $tr('{0} · строк {1} · {2}', [a.responsibleName || $tr('без відповідального'), a.dueDate ? formatDate(a.dueDate) : '—', a.statusLabel]) }}<span v-if="a.comment"> · {{ a.comment }}</span></q-item-label>
                </q-item-section>
                <q-item-section side>
                  <div class="row q-gutter-xs">
                    <q-btn v-if="a.hasEvidence" flat dense icon="attach_file" color="primary" type="a" :href="a.evidenceUrl" target="_blank"><q-tooltip>{{ a.evidenceFileName }}</q-tooltip></q-btn>
                    <q-btn v-if="isActionOpen(a) && (canManage || a.responsibleId === myId)" flat dense color="positive" icon="done" :label="$tr('Виконано')" data-guide-id="nc-action-done" @click="actionDone(a)" />
                    <q-btn v-if="isActionOpen(a) && canManage" flat dense color="negative" icon="block" @click="actionCancel(a)"><q-tooltip>{{ $tr('Скасувати дію') }}</q-tooltip></q-btn>
                  </div>
                </q-item-section>
              </q-item>
              <q-item v-if="!(detail.actions || []).length"><q-item-section class="text-grey-6">{{ $tr('Дій ще не заплановано. Статус «Дію виконано» можливий лише коли всі дії виконані або скасовані.') }}</q-item-section></q-item>
            </q-list>
          </div>
          <div v-if="canTransition && detail.allowedTransitions && detail.allowedTransitions.length" class="q-mt-md row q-gutter-sm" data-guide-id="nc-transitions">
            <q-btn v-for="t in detail.allowedTransitions" :key="t.status" unelevated dense :color="transitionColor(t.status)" :icon="transitionIcon(t.status)" :label="transitionLabel(t.status)" :data-guide-id="`nc-transition-${t.status.toLowerCase().replace(/_/g, '-')}`" @click="openTransition(t.status)" />
          </div>
          <div class="q-mt-md">
            <div class="text-subtitle2">{{ $tr('Історія') }}</div>
            <q-timeline dense color="primary" layout="dense" data-guide-id="nc-history">
              <q-timeline-entry v-for="(h, i) in detail.history" :key="i" :subtitle="`${formatDateTime(h.at)} · ${h.userName || 'система'}`" :title="historyTitle(h)">
                <div v-if="h.comment" class="text-caption">{{ h.comment }}</div>
              </q-timeline-entry>
            </q-timeline>
          </div>
        </q-card-section>
      </q-card>
    </q-dialog>

    <!-- Нова коригувальна дія -->
    <q-dialog v-model="actionOpen">
      <q-card style="min-width: 460px" data-guide-id="nc-action-dialog">
        <q-card-section class="text-h6">{{ $tr('Нова коригувальна дія') }}</q-card-section>
        <q-card-section class="q-gutter-sm">
          <q-input v-model="actionForm.description" dense outlined autogrow :label="$tr('Що зробити *')" data-testid="ncActionDescription" />
          <q-select v-model="actionForm.responsibleId" :options="employeeOptions" option-value="id" option-label="label" emit-value map-options clearable dense outlined :label="$tr('Відповідальний')" />
          <q-input v-model="actionForm.dueDate" type="date" dense outlined stack-label :label="$tr('Строк')" />
        </q-card-section>
        <q-card-actions align="right"><q-btn flat :label="$tr('Скасувати')" v-close-popup /><q-btn unelevated color="primary" :label="$tr('Додати')" :disable="!actionForm.description" data-testid="ncActionSave" @click="saveAction" /></q-card-actions>
      </q-card>
    </q-dialog>

    <!-- Мої дії -->
    <q-dialog v-model="myOpen">
      <q-card style="min-width: 560px" data-guide-id="nc-my-actions">
        <q-card-section class="text-h6">{{ $tr('Мої коригувальні дії') }}</q-card-section>
        <q-list separator dense>
          <q-item v-for="a in myActions" :key="a.id" clickable v-close-popup @click="openDetail({ id: a.nonconformityId })">
            <q-item-section><q-item-label>{{ a.nonconformityNumber }}: {{ a.description }}</q-item-label><q-item-label caption>{{ $tr('строк {0}', [a.dueDate ? formatDate(a.dueDate) : '—']) }}<span v-if="a.isOverdue" class="text-negative"> {{ $tr('· прострочено') }}</span></q-item-label></q-item-section>
          </q-item>
          <q-item v-if="!myActions.length"><q-item-section class="text-grey-6">{{ $tr('Відкритих дій немає') }}</q-item-section></q-item>
        </q-list>
        <q-card-actions align="right"><q-btn flat :label="$tr('Закрити')" v-close-popup /></q-card-actions>
      </q-card>
    </q-dialog>

    <!-- Налаштування CAPA -->
    <q-dialog v-model="settingsOpen">
      <q-card style="min-width: 480px" data-guide-id="nc-settings">
        <q-card-section class="text-h6">{{ $tr('Налаштування CAPA') }}</q-card-section>
        <q-card-section class="q-gutter-sm">
          <q-select v-model="settings.qualityManagerId" :options="employeeOptions" option-value="id" option-label="label" emit-value map-options clearable dense outlined :label="$tr('Відповідальний за якість (може закривати записи)')" data-testid="ncQualityManager" />
          <div class="text-caption text-grey-7">{{ $tr('Закрити запис перевіркою результативності можуть завідувач (право «Закриття невідповідностей») і призначений відповідальний за якість.') }}</div>
        </q-card-section>
        <q-card-actions align="right"><q-btn flat :label="$tr('Скасувати')" v-close-popup /><q-btn unelevated color="primary" :label="$tr('Зберегти')" @click="saveSettings" /></q-card-actions>
      </q-card>
    </q-dialog>

    <!-- Реєстрація / редагування -->
    <q-dialog v-model="editOpen">
      <q-card style="min-width: 560px; max-width: 760px">
        <q-card-section class="text-h6">{{ form.id ? $tr('Невідповідність {0}', [form.number]) : $tr('Нова невідповідність') }}</q-card-section>
        <q-card-section class="q-gutter-sm">
          <div class="row q-col-gutter-sm">
            <div class="col-4"><q-select v-model="form.source" :options="manualSourceOptions" emit-value map-options dense outlined :label="$tr('Джерело')" :disable="form.isAutomatic" data-guide-id="nc-dlg-source" /></div>
            <div class="col-4"><q-select v-model="form.stage" :options="stageOptions" emit-value map-options dense outlined :label="$tr('Етап процесу *')" data-guide-id="nc-dlg-stage" /></div>
            <div class="col-4"><q-select v-model="form.severity" :options="severityOptions" emit-value map-options dense outlined :label="$tr('Тяжкість')" data-guide-id="nc-dlg-severity" /></div>
          </div>
          <q-input v-model="form.description" dense outlined autogrow :label="$tr('Що виявлено *')" data-guide-id="nc-dlg-description" data-testid="ncDescription" />
          <q-input v-model="form.immediateCorrection" dense outlined autogrow :label="$tr('Негайна корекція (що зроблено одразу)')" data-guide-id="nc-dlg-correction" />
          <div class="row q-col-gutter-sm">
            <div class="col-4"><q-input v-model="form.sampleId" dense outlined :label="$tr('Штрихкод пробірки')" :disable="form.isAutomatic" data-guide-id="nc-dlg-sample" /></div>
            <div class="col-4"><q-input v-model="form.orderId" dense outlined :label="$tr('Номер направлення')" :disable="form.isAutomatic" data-guide-id="nc-dlg-order" /></div>
            <div class="col-4"><q-select v-model="form.analyzerId" :options="analyzerOptions" emit-value map-options clearable dense outlined :label="$tr('Прилад')" :disable="form.isAutomatic" data-guide-id="nc-dlg-analyzer" /></div>
          </div>
          <template v-if="form.id || canManage">
            <q-input v-model="form.rootCause" dense outlined autogrow :label="$tr('Першопричина')" data-guide-id="nc-dlg-root-cause" />
            <q-input v-model="form.correctiveAction" dense outlined autogrow :label="$tr('Коригувальна дія (CAPA)')" data-guide-id="nc-dlg-capa" />
            <div class="row q-col-gutter-sm">
              <div class="col-8"><q-select v-model="form.responsibleId" :options="employeeOptions" option-value="id" option-label="label" emit-value map-options clearable dense outlined :label="$tr('Відповідальний')" data-guide-id="nc-dlg-responsible" /></div>
              <div class="col-4"><q-input v-model="form.dueDate" type="date" dense outlined stack-label :label="$tr('Строк')" :hint="$tr('Порожньо — за тяжкістю')" data-guide-id="nc-dlg-due" /></div>
            </div>
          </template>
        </q-card-section>
        <q-card-actions align="right">
          <q-btn flat :label="$tr('Скасувати')" v-close-popup />
          <q-btn unelevated color="primary" :label="$tr('Зберегти')" :loading="saving" :disable="!form.description || !form.stage" data-guide-id="nc-dlg-save" data-testid="ncSave" @click="save" />
        </q-card-actions>
      </q-card>
    </q-dialog>

    <!-- Зміна стану -->
    <q-dialog v-model="transitionOpen">
      <q-card style="min-width: 480px">
        <q-card-section class="text-h6">{{ transitionLabel(transition.to) }}</q-card-section>
        <q-card-section class="q-gutter-sm">
          <q-input v-if="transition.to === 'ACTION_TAKEN'" v-model="transition.correctiveAction" dense outlined autogrow :label="$tr('Коригувальна дія (CAPA) *')" data-guide-id="nc-tr-capa" />
          <q-input v-if="needsNote(transition.to)" v-model="transition.effectivenessNote" dense outlined autogrow :label="$tr('Висновок перевірки результативності *')" data-guide-id="nc-tr-effectiveness" />
          <q-input v-model="transition.comment" dense outlined autogrow :label="needsComment(transition.to) ? $tr('Причина / коментар *') : $tr('Коментар')" data-guide-id="nc-tr-comment" />
        </q-card-section>
        <q-card-actions align="right">
          <q-btn flat :label="$tr('Скасувати')" v-close-popup />
          <q-btn unelevated :color="transitionColor(transition.to)" :label="$tr('Підтвердити')" :loading="saving" :disable="!transitionValid" data-guide-id="nc-tr-confirm" data-testid="ncTransitionConfirm" @click="doTransition" />
        </q-card-actions>
      </q-card>
    </q-dialog>
  </div>
</template>

<script>
import { tr as _tr } from '@/i18n';
import apiMixin from '../../../mixins/apiMixin';
import { allows } from '../../../utils/resultRules';
import { formatDateTime, formatDate, downloadBlob } from '../../../utils/format';

const SOURCES = { MANUAL: _tr('Вручну'), SAMPLE_REJECTION: _tr('Відбраковка зразка'), QC_LOCKOUT: _tr('Блокування за ВКЯ'), COMPLAINT: _tr('Скарга'), EQA: _tr('Зовнішня оцінка якості (EQA)'), EQUIPMENT: _tr('Обладнання'), OTHER: _tr('Інше') };
const STAGES = { PREANALYTICAL: _tr('Преаналітичний'), ANALYTICAL: _tr('Аналітичний'), POSTANALYTICAL: _tr('Постаналітичний'), MANAGEMENT: _tr('Система менеджменту') };
const SEVERITIES = { LOW: _tr('Низька'), MEDIUM: _tr('Середня'), HIGH: _tr('Висока'), CRITICAL: _tr('Критична') };
const STATUSES = { OPEN: _tr('Відкрита'), IN_PROGRESS: _tr('В роботі'), ACTION_TAKEN: _tr('Дію виконано'), VERIFIED_EFFECTIVE: _tr('Результативна (закрита)'), CLOSED_INEFFECTIVE: _tr('Нерезультативна'), CANCELLED: _tr('Скасована') };
const ACTIVE = ['OPEN', 'IN_PROGRESS', 'ACTION_TAKEN'];
const CLOSED = ['VERIFIED_EFFECTIVE', 'CLOSED_INEFFECTIVE', 'CANCELLED'];
const AUTOMATIC = ['SAMPLE_REJECTION', 'QC_LOCKOUT'];
const options = map => Object.entries(map).map(([value, label]) => ({ value, label }));

export default {
  name: 'NonconformityJournalPage',
  mixins: [apiMixin],
  data () {
    return {
      items: [], summary: {}, analyzers: [],
      filter: { status: [], source: null, stage: null, severity: null, from: '', to: '', search: '', overdue: false },
      pagination: { page: 1, rowsPerPage: 25, rowsNumber: 0 },
      detailOpen: false, detail: {},
      editOpen: false, form: {}, saving: false,
      transitionOpen: false, transition: {},
      actionOpen: false, actionForm: {}, myOpen: false, myActions: [], badge: {}, settingsOpen: false, settings: {},
      sourceLabels: SOURCES,
      statusOptions: options(STATUSES), sourceOptions: options(SOURCES), stageOptions: options(STAGES), severityOptions: options(SEVERITIES),
      manualSourceOptions: options(SOURCES).filter(o => !AUTOMATIC.includes(o.value)),
      detailFields: [
        { key: 'description', label: _tr('Що виявлено') }, { key: 'immediateCorrection', label: _tr('Негайна корекція') }, { key: 'rootCause', label: _tr('Першопричина') },
        { key: 'correctiveAction', label: _tr('Коригувальна дія (CAPA)') }, { key: 'effectivenessNote', label: _tr('Перевірка результативності') }
      ],
      columns: [
        { name: 'number', label: _tr('Номер'), field: 'number', align: 'left' },
        { name: 'detectedAt', label: _tr('Виявлено'), field: 'detectedAt', align: 'left' },
        { name: 'source', label: _tr('Джерело'), field: 'sourceLabel', align: 'left' },
        { name: 'stage', label: _tr('Етап'), field: 'stageLabel', align: 'left' },
        { name: 'severity', label: _tr('Тяжкість'), field: 'severityLabel', align: 'left' },
        { name: 'description', label: _tr('Опис'), field: 'description', align: 'left' },
        { name: 'links', label: _tr('Пов\'язано'), align: 'left' },
        { name: 'responsible', label: _tr('Відповідальний'), field: 'responsibleName', align: 'left' },
        { name: 'dueDate', label: _tr('Строк'), field: 'dueDate', align: 'left' },
        { name: 'status', label: _tr('Стан'), field: 'statusLabel', align: 'left' }
      ]
    };
  },
  computed: {
    myId () { return this.$store.state.context.employeeId; },
    rights () { return this.$store.state.context.rights; },
    /** Права з security.json: реєстрація — NonconformityCreate, аналіз і дії — NonconformityUpdate, стан — NonconformityTransition, налаштування — NonconformityClose */
    canCreate () { return allows(this.rights, 'NonconformityCreate'); },
    canManage () { return allows(this.rights, 'NonconformityUpdate'); },
    canTransition () { return allows(this.rights, 'NonconformityTransition'); },
    canSettings () { return allows(this.rights, 'NonconformityClose'); },
    employeeOptions () { return (this.$store.state.context.employees || []).map(e => ({ id: e.id, label: e.fullName || e.name || e.caption })); },
    analyzerOptions () { return this.analyzers.map(a => ({ value: a.id, label: a.code ? `${a.name} (${a.code})` : a.name })); },
    transitionValid () {
      const t = this.transition;
      if (!t.to) return false;
      if (t.to === 'ACTION_TAKEN' && !(t.correctiveAction || '').trim()) return false;
      if (this.needsNote(t.to) && !(t.effectivenessNote || '').trim()) return false;
      if (this.needsComment(t.to) && !(t.comment || '').trim()) return false;
      return true;
    }
  },
  created () {
    const q = this.$route.query;
    if (q.status) this.filter.status = String(q.status).split(',');
    if (q.source) this.filter.source = q.source;
    if (q.overdue === 'true') this.filter.overdue = true;
    this.load();
    this.loadBadge();
    this.loadAnalyzers();
    if (q.id) this.openDetail({ id: q.id });
  },
  methods: {
    formatDateTime, formatDate,
    isClosed (s) { return CLOSED.includes(s); },
    severityColor (s) { return ({ LOW: 'grey-3', MEDIUM: 'amber-2', HIGH: 'orange-3', CRITICAL: 'red-3' })[s] || 'grey-3'; },
    statusColor (s) { return ({ OPEN: 'orange-2', IN_PROGRESS: 'blue-2', ACTION_TAKEN: 'teal-2', VERIFIED_EFFECTIVE: 'green-2', CLOSED_INEFFECTIVE: 'red-2', CANCELLED: 'grey-3' })[s] || 'grey-3'; },
    transitionLabel (s) {
      if (s === 'IN_PROGRESS' && this.detail.item && this.detail.item.status === 'CLOSED_INEFFECTIVE') return _tr('Відкрити повторно');
      if (s === 'IN_PROGRESS' && this.detail.item && this.detail.item.status === 'ACTION_TAKEN') return _tr('Повернути в роботу');
      return ({ IN_PROGRESS: _tr('Взяти в роботу'), ACTION_TAKEN: _tr('Дію виконано'), VERIFIED_EFFECTIVE: _tr('Результативна — закрити'), CLOSED_INEFFECTIVE: _tr('Нерезультативна'), CANCELLED: _tr('Скасувати запис') })[s] || STATUSES[s] || s;
    },
    transitionColor (s) { return ({ VERIFIED_EFFECTIVE: 'positive', CLOSED_INEFFECTIVE: 'deep-orange', CANCELLED: 'grey-7' })[s] || 'primary'; },
    transitionIcon (s) { return ({ IN_PROGRESS: 'play_arrow', ACTION_TAKEN: 'build', VERIFIED_EFFECTIVE: 'task_alt', CLOSED_INEFFECTIVE: 'report', CANCELLED: 'block' })[s] || 'arrow_forward'; },
    needsNote (s) { return s === 'VERIFIED_EFFECTIVE' || s === 'CLOSED_INEFFECTIVE'; },
    needsComment (s) { return s === 'CANCELLED' || (s === 'IN_PROGRESS' && this.detail.item && this.detail.item.status === 'CLOSED_INEFFECTIVE'); },
    historyTitle (h) {
      if (h.action === 'NC_TRANSITION') {
        try { const to = JSON.parse(h.after || '{}').status; return _tr('Стан: {0}', [STATUSES[to] || to]); } catch (e) { return h.actionLabel; }
      }
      return h.actionLabel;
    },
    params () {
      const f = this.filter;
      return {
        status: (f.status || []).join(','), source: f.source, stage: f.stage, severity: f.severity, from: f.from, to: f.to,
        overdue: f.overdue ? true : null, search: f.search, page: this.pagination.page, pageSize: this.pagination.rowsPerPage
      };
    },
    async load () {
      this.loading = true;
      await Promise.allSettled([this.loadList(), this.loadSummary()]);
      this.loading = false;
    },
    reload () { this.pagination.page = 1; this.load(); },
    async loadList () {
      try {
        const res = await this.$api.nonconformities(this.params());
        this.items = this.asList(res);
        this.pagination.rowsNumber = this.asTotal(res, this.items.length);
      } catch (e) { this.notifyError(e); }
    },
    isActionOpen (a) { return a.status !== 'DONE' && a.status !== 'CANCELLED'; },
    openAction () { this.actionForm = { description: '', responsibleId: null, dueDate: '' }; this.actionOpen = true; },
    async saveAction () {
      const r = await this.callApi(() => this.$api.ncAddAction(this.detail.item.id, { ...this.actionForm, dueDate: this.actionForm.dueDate || null }), { loading: false, success: _tr('Дію додано') });
      if (r) { this.actionOpen = false; this.openDetail({ id: this.detail.item.id }); this.load(); }
    },
    actionDone (a) {
      this.$q.dialog({ title: _tr('Дію виконано'), message: _tr('Коментар (за потреби)'), prompt: { model: '', type: 'text' }, cancel: true }).onOk(async comment => {
        await this.callApi(() => this.$api.ncUpdateAction(this.detail.item.id, a.id, { status: 'DONE', comment }), { loading: false, success: _tr('Дію позначено виконаною') });
        this.openDetail({ id: this.detail.item.id }); this.loadBadge();
      });
    },
    actionCancel (a) {
      this.$q.dialog({ title: _tr('Скасувати дію'), message: _tr('Причина скасування *'), prompt: { model: '', type: 'text', isValid: v => !!v }, cancel: true }).onOk(async comment => {
        await this.callApi(() => this.$api.ncUpdateAction(this.detail.item.id, a.id, { status: 'CANCELLED', comment }), { loading: false });
        this.openDetail({ id: this.detail.item.id }); this.loadBadge();
      });
    },
    async loadBadge () { try { this.badge = (await this.$api.ncBadge()) || {}; } catch (e) { this.badge = {}; } },
    async openMy () { const r = await this.callApi(() => this.$api.ncMyActions(), { loading: false }); this.myActions = (r && r.items) || []; this.myOpen = true; },
    async openSettings () { this.settings = (await this.callApi(() => this.$api.ncSettings(), { loading: false })) || {}; this.settingsOpen = true; },
    async saveSettings () { await this.callApi(() => this.$api.ncSaveSettings({ qualityManagerId: this.settings.qualityManagerId || '' }), { loading: false, success: _tr('Збережено') }); this.settingsOpen = false; },
    async reviewReport (f) { downloadBlob(await this.$api.ncReviewReport({}, f), `capa-review.${f}`); },
    async loadSummary () { try { this.summary = (await this.$api.nonconformitySummary()) || {}; } catch (e) { this.summary = {}; } },
    async loadAnalyzers () { try { this.analyzers = this.asList(await this.$api.getAnalyzers()); } catch (e) { this.analyzers = []; } },
    onRequest ({ pagination }) { this.pagination.page = pagination.page; this.pagination.rowsPerPage = pagination.rowsPerPage; this.load(); },
    quickFilter (kind, value) {
      this.filter = { status: [], source: null, stage: null, severity: null, from: '', to: '', search: '', overdue: false };
      if (kind === 'open') this.filter.status = ACTIVE.slice();
      if (kind === 'overdue') this.filter.overdue = true;
      if (kind === 'source') { this.filter.source = value; this.filter.status = ACTIVE.slice(); }
      this.reload();
    },
    async openDetail (row) {
      const res = await this.callApi(() => this.$api.nonconformity(row.id), { loading: false });
      if (res) { this.detail = res; this.detailOpen = true; }
    },
    openCreate () {
      this.form = { source: 'MANUAL', stage: 'ANALYTICAL', severity: 'MEDIUM', description: '', immediateCorrection: '', sampleId: '', orderId: '', analyzerId: null, rootCause: '', correctiveAction: '', responsibleId: null, dueDate: '' };
      this.editOpen = true;
    },
    openEdit (item) {
      this.form = {
        id: item.id, number: item.number, isAutomatic: item.isAutomatic, source: item.source, stage: item.stage, severity: item.severity, description: item.description,
        immediateCorrection: item.immediateCorrection || '', sampleId: item.sampleBarcode || '', orderId: item.orderNumber || '', analyzerId: item.analyzerId,
        rootCause: item.rootCause || '', correctiveAction: item.correctiveAction || '', responsibleId: item.responsibleId, dueDate: item.dueDate ? String(item.dueDate).substring(0, 10) : ''
      };
      this.editOpen = true;
    },
    async save () {
      const f = this.form;
      const body = {
        stage: f.stage, severity: f.severity, description: f.description, immediateCorrection: f.immediateCorrection,
        rootCause: f.rootCause, correctiveAction: f.correctiveAction, responsibleId: f.responsibleId || '', dueDate: f.dueDate || null
      };
      if (!f.isAutomatic) Object.assign(body, { source: f.source, sampleId: f.sampleId || '', orderId: f.orderId || '', analyzerId: f.analyzerId || '' });
      if (!f.id) { ['rootCause', 'correctiveAction'].forEach(k => { if (!body[k]) delete body[k]; }); if (!body.responsibleId) delete body.responsibleId; }
      this.saving = true;
      const res = await this.callApi(() => (f.id ? this.$api.updateNonconformity(f.id, body) : this.$api.createNonconformity(body)), { loading: false, success: f.id ? _tr('Зміни збережено') : _tr('Невідповідність зареєстровано') });
      this.saving = false;
      if (res) {
        this.editOpen = false;
        this.load();
        if (this.detailOpen || f.id) { this.detail = res; this.detailOpen = true; }
      }
    },
    openTransition (to) {
      const item = this.detail.item || {};
      this.transition = { to, comment: '', correctiveAction: item.correctiveAction || '', effectivenessNote: '' };
      this.transitionOpen = true;
    },
    async doTransition () {
      const t = this.transition;
      this.saving = true;
      const res = await this.callApi(() => this.$api.transitionNonconformity(this.detail.item.id, {
        to: t.to, comment: t.comment || null,
        correctiveAction: t.to === 'ACTION_TAKEN' ? t.correctiveAction : null,
        effectivenessNote: this.needsNote(t.to) ? t.effectivenessNote : null
      }), { loading: false, success: _tr('Стан змінено') });
      this.saving = false;
      if (res) { this.transitionOpen = false; this.detail = res; this.load(); }
    }
  }
};
</script>

<style scoped>
.nc-desc { max-width: 360px; white-space: normal; }
.nc-pre { white-space: pre-wrap; }
</style>
