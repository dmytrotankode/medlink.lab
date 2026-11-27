<template>
  <div class="eq-page" data-testid="equipmentPage">
    <page-header title="Обладнання" icon="fas fa-microscope" subtitle="Паспорт приладу, журнал подій (ТО, ремонт, інциденти), план ТО, статус і повернення в роботу після ремонту" :breadcrumbs="[{ label: 'Обладнання' }]">
      <q-btn flat dense color="primary" icon="refresh" label="Оновити" :loading="loading" data-guide-id="eq-refresh" @click="load" />
    </page-header>

    <div class="medlink-card">
      <q-table :data="items" :columns="columns" row-key="id" dense flat :loading="loading" :rows-per-page-options="[25, 50, 0]" no-data-label="Приладів не знайдено" data-guide-id="eq-table" data-testid="eqTable">
        <template v-slot:body="props">
          <q-tr :props="props" class="cursor-pointer" data-guide-id="eq-row" @click="open(props.row)">
            <q-td key="name" :props="props"><b>{{ props.row.name }}</b> <span class="text-grey-7">{{ props.row.code }}</span></q-td>
            <q-td key="model" :props="props">{{ props.row.model || '—' }}</q-td>
            <q-td key="inventory" :props="props">{{ props.row.inventoryNumber || '—' }}<span v-if="props.row.serialNumber" class="text-grey-7"> · {{ props.row.serialNumber }}</span></q-td>
            <q-td key="status" :props="props"><q-chip dense square :color="statusColor(props.row.serviceStatus)" data-guide-id="eq-row-status">{{ props.row.serviceStatusLabel }}</q-chip></q-td>
            <q-td key="tech" :props="props"><q-chip dense square :color="techColor(props.row.techState)" data-guide-id="eq-row-tech">{{ props.row.techStateLabel }}<q-tooltip v-if="props.row.techStateMessage">{{ props.row.techStateMessage }}</q-tooltip></q-chip></q-td>
            <q-td key="maintenance" :props="props">
              <q-badge v-if="props.row.maintenanceBadge && props.row.maintenanceBadge !== 'NONE'" :color="badgeColor(props.row.maintenanceBadge)" :label="badgeText(props.row.maintenanceBadge)" data-guide-id="eq-row-maintenance" />
              <span v-else class="text-grey-6">—</span>
            </q-td>
            <q-td key="warranty" :props="props">{{ props.row.warrantyUntil ? formatDate(props.row.warrantyUntil) : '—' }}</q-td>
          </q-tr>
        </template>
      </q-table>
    </div>

    <q-dialog v-model="cardOpen" maximized>
      <q-card v-if="card" data-guide-id="eq-card" data-testid="eqCard">
        <q-card-section class="row items-center q-pb-none">
          <div class="text-h6">{{ card.analyzer.name }} <q-chip dense square :color="statusColor(card.analyzer.serviceStatus)">{{ card.analyzer.serviceStatusLabel }}</q-chip></div>
          <q-space />
          <q-btn flat round dense icon="close" v-close-popup />
        </q-card-section>
        <q-banner v-if="card.downtime" dense class="bg-orange-2 q-mx-md" data-guide-id="eq-downtime-banner">
          Простій з {{ formatDateTime(card.downtime.startedAt) }} ({{ card.downtime.minutes }} хв): {{ card.downtime.reason }}
        </q-banner>
        <q-tabs v-model="tab" dense align="left" class="text-primary" data-guide-id="eq-tabs">
          <q-tab name="passport" label="Паспорт" data-guide-id="eq-tab-passport" />
          <q-tab name="journal" label="Журнал подій" data-guide-id="eq-tab-journal" />
          <q-tab name="plans" label="План ТО" data-guide-id="eq-tab-plans" />
          <q-tab name="status" label="Статус і повернення" data-guide-id="eq-tab-status" />
          <q-tab name="docs" label="Документи" data-guide-id="eq-tab-docs" />
          <q-tab name="state" label="Стан приладу" data-guide-id="eq-tab-state" />
        </q-tabs>
        <q-separator />
        <q-tab-panels v-model="tab" animated>
          <!-- Паспорт -->
          <q-tab-panel name="passport">
            <div class="row q-col-gutter-sm" style="max-width: 900px">
              <div class="col-6 col-md-4"><q-input v-model="passport.inventoryNumber" dense outlined label="Інвентарний номер" data-guide-id="eq-passport-inventory" /></div>
              <div class="col-6 col-md-4"><q-input v-model="passport.serialNumber" dense outlined label="Серійний номер" /></div>
              <div class="col-6 col-md-4"><q-input v-model="passport.manufacturer" dense outlined label="Виробник" /></div>
              <div class="col-6 col-md-4"><q-input v-model="passport.model" dense outlined label="Модель" /></div>
              <div class="col-6 col-md-4"><q-input v-model.number="passport.manufactureYear" type="number" dense outlined label="Рік випуску" /></div>
              <div class="col-6 col-md-4"><q-input v-model="passport.supplier" dense outlined label="Постачальник" /></div>
              <div class="col-6 col-md-6"><q-input v-model="passport.serviceOrganization" dense outlined label="Сервісна організація" /></div>
              <div class="col-6 col-md-6"><q-input v-model="passport.serviceContacts" dense outlined label="Контакти сервісу" /></div>
              <div class="col-6 col-md-4"><q-input v-model="passport.commissionedOn" type="date" dense outlined stack-label label="Введено в експлуатацію" /></div>
              <div class="col-6 col-md-4"><q-input v-model="passport.warrantyUntil" type="date" dense outlined stack-label label="Гарантія до" :error="warrantyExpired" error-message="Гарантія завершилась" /></div>
              <div class="col-12"><q-input v-model="passport.note" dense outlined type="textarea" autogrow label="Примітка" /></div>
            </div>
            <q-btn v-if="canManage" class="q-mt-sm" unelevated color="primary" icon="save" label="Зберегти паспорт" :loading="saving" data-guide-id="eq-passport-save" @click="savePassport" />
          </q-tab-panel>

          <!-- Журнал -->
          <q-tab-panel name="journal">
            <div class="row items-center q-mb-sm">
              <q-btn v-if="canEvent" unelevated dense color="primary" icon="add" label="Додати запис" data-guide-id="eq-event-add" data-testid="eqEventAdd" @click="openEvent()" />
              <q-space />
              <span class="text-caption text-grey-7">Записи не видаляються: виправлення — лише з причиною (версії зберігаються)</span>
            </div>
            <q-table :data="events" :columns="eventColumns" row-key="id" dense flat :rows-per-page-options="[15, 50]" no-data-label="Подій немає" data-guide-id="eq-events-table">
              <template v-slot:body="props">
                <q-tr :props="props" class="cursor-pointer" @click="openEventDetail(props.row)">
                  <q-td key="startedAt" :props="props">{{ formatDateTime(props.row.startedAt) }}</q-td>
                  <q-td key="kind" :props="props">{{ props.row.kindLabel }}<q-icon v-if="props.row.affectsResults" name="warning" color="negative" size="xs" class="q-ml-xs"><q-tooltip>Вплив на результати</q-tooltip></q-icon></q-td>
                  <q-td key="description" :props="props" class="eq-desc">{{ props.row.description }}</q-td>
                  <q-td key="performer" :props="props">{{ props.row.performerName || props.row.performerExternal || '—' }}</q-td>
                  <q-td key="sign" :props="props"><q-icon v-if="props.row.signedAt" name="verified" color="positive"><q-tooltip>{{ props.row.signedByName }} · {{ formatDateTime(props.row.signedAt) }}</q-tooltip></q-icon><span v-else class="text-grey-6">—</span></q-td>
                  <q-td key="rev" :props="props">{{ props.row.revision }}</q-td>
                </q-tr>
              </template>
            </q-table>
          </q-tab-panel>

          <!-- План ТО -->
          <q-tab-panel name="plans">
            <div class="row items-center q-mb-sm">
              <q-btn v-if="canManage" unelevated dense color="primary" icon="add" label="Новий регламент" data-guide-id="eq-plan-add" @click="openPlan()" />
            </div>
            <q-list bordered separator data-guide-id="eq-plans-list">
              <q-item v-for="m in card.maintenance" :key="m.planId">
                <q-item-section>
                  <q-item-label>{{ m.planName }} <q-badge :color="badgeColor(m.badge)" :label="m.badgeLabel" /></q-item-label>
                  <q-item-label caption>{{ m.kindLabel }} · кожні {{ m.periodDays }} д. · до {{ m.dueTime }} · наступне {{ m.nextDueDate }} · востаннє {{ m.lastDoneAt ? formatDateTime(m.lastDoneAt) : 'не виконувалось' }}</q-item-label>
                </q-item-section>
                <q-item-section side>
                  <div class="row q-gutter-xs">
                    <q-btn v-if="canEvent" dense unelevated color="primary" icon="done_all" label="Виконано" data-guide-id="eq-plan-complete" @click="openComplete(m)" />
                    <q-btn v-if="canManage" dense flat color="negative" icon="delete" @click="deletePlan(m)" />
                  </div>
                </q-item-section>
              </q-item>
              <q-item v-if="!card.maintenance.length"><q-item-section class="text-grey-7">Регламентів ТО для приладу не задано</q-item-section></q-item>
            </q-list>
          </q-tab-panel>

          <!-- Статус -->
          <q-tab-panel name="status">
            <div class="q-mb-sm">Поточний статус: <b>{{ card.analyzer.serviceStatusLabel }}</b></div>
            <div v-if="returnCheck && returnCheck.qcRequired" class="q-mb-md" data-guide-id="eq-return-check">
              <q-banner dense :class="returnCheck.canReturn ? 'bg-green-2' : 'bg-orange-2'">
                Повернення в роботу потребує успішної серії ВКЯ на всіх рівнях після початку простою.
                <span v-if="returnCheck.canReturn"> Умову виконано.</span>
              </q-banner>
              <ul class="q-mt-xs"><li v-for="(m, i) in returnCheck.missing" :key="i" class="text-negative">{{ m }}</li></ul>
            </div>
            <div class="row q-gutter-sm items-end" style="max-width: 900px">
              <q-select v-model="statusForm.to" :options="statusOptions" emit-value map-options dense outlined label="Новий статус" style="min-width: 220px" data-guide-id="eq-status-to" />
              <q-input v-model="statusForm.reason" dense outlined label="Причина" style="min-width: 300px" data-guide-id="eq-status-reason" />
              <q-input v-if="statusForm.to === 'ACTIVE' && returnCheck && returnCheck.qcRequired && !returnCheck.canReturn" v-model="statusForm.justification" dense outlined label="Обґрунтування лікаря (повернення без ВКЯ)" style="min-width: 360px" data-guide-id="eq-status-justification" />
              <q-btn v-if="canManage" unelevated color="primary" icon="swap_horiz" label="Змінити статус" :disable="!statusForm.to" :loading="saving" data-guide-id="eq-status-apply" @click="changeStatus" />
            </div>
          </q-tab-panel>

          <!-- Документи -->
          <q-tab-panel name="docs">
            <div class="row q-gutter-sm items-end q-mb-sm" style="max-width: 800px">
              <q-select v-model="docForm.kind" :options="docKinds" emit-value map-options dense outlined label="Вид" style="min-width: 200px" />
              <q-file v-model="docForm.file" dense outlined label="Файл (до 10 МБ)" style="min-width: 260px" data-guide-id="eq-doc-file" />
              <q-btn v-if="canManage" unelevated color="primary" icon="upload" label="Додати" :disable="!docForm.file" data-guide-id="eq-doc-add" @click="addDocument" />
            </div>
            <q-list bordered separator>
              <q-item v-for="d in card.documents" :key="d.id">
                <q-item-section><q-item-label><a href="#" @click.prevent="$openApiFile(docUrl(d.id))">{{ d.fileName }}</a></q-item-label><q-item-label caption>{{ d.kind }} · {{ Math.round(d.sizeBytes / 1024) }} КБ · {{ formatDateTime(d.uploadedAt) }}</q-item-label></q-item-section>
                <q-item-section side><q-btn v-if="canManage" dense flat color="negative" icon="delete" @click="deleteDocument(d)" /></q-item-section>
              </q-item>
              <q-item v-if="!card.documents.length"><q-item-section class="text-grey-7">Документів немає</q-item-section></q-item>
            </q-list>
          </q-tab-panel>

          <!-- Технічний стан -->
          <q-tab-panel name="state">
            <div>Стан: <q-chip dense square :color="techColor(card.techState.state)">{{ card.techState.label }}</q-chip>
              <span v-if="card.techState.at" class="text-grey-7">{{ formatDateTime(card.techState.at) }}</span></div>
            <div v-if="card.techState.message" class="q-mt-xs">{{ card.techState.code }} {{ card.techState.message }}</div>
            <div class="q-mt-md text-subtitle2">Рівні реагентів</div>
            <q-list dense>
              <q-item v-for="(l, i) in card.techState.reagentLevels" :key="i"><q-item-section>{{ l.name }}</q-item-section><q-item-section side>{{ l.percent != null ? l.percent + ' %' : l.remaining }}</q-item-section></q-item>
              <q-item v-if="!card.techState.reagentLevels.length"><q-item-section class="text-grey-7">Прилад не передавав рівні реагентів</q-item-section></q-item>
            </q-list>
          </q-tab-panel>
        </q-tab-panels>
      </q-card>
    </q-dialog>

    <!-- Запис журналу -->
    <q-dialog v-model="eventOpen">
      <q-card style="min-width: 560px" data-guide-id="eq-event-dialog">
        <q-card-section class="text-h6">{{ eventForm.id ? 'Виправлення запису журналу' : 'Новий запис журналу' }}</q-card-section>
        <q-card-section class="q-gutter-sm">
          <q-select v-model="eventForm.kind" :options="eventKinds" emit-value map-options dense outlined label="Тип події" :disable="!!eventForm.id" data-guide-id="eq-event-kind" />
          <q-input v-model="eventForm.startedAt" type="datetime-local" dense outlined stack-label label="Початок" />
          <q-input v-model="eventForm.endedAt" type="datetime-local" dense outlined stack-label label="Кінець" />
          <q-input v-model="eventForm.description" dense outlined type="textarea" autogrow label="Що зроблено" data-guide-id="eq-event-description" />
          <q-input v-model="eventForm.replacedParts" dense outlined label="Замінені деталі" />
          <q-input v-model="eventForm.performerExternal" dense outlined label="Виконавець (сервісний інженер), якщо не співробітник" />
          <q-toggle v-model="eventForm.affectsResults" label="Вплив на результати (створить НК і список look-back)" color="negative" data-guide-id="eq-event-affects" />
          <q-toggle v-if="!eventForm.id" v-model="eventForm.sign" label="Підписати запис" />
          <q-input v-if="eventForm.id" v-model="eventForm.correctionReason" dense outlined label="Причина виправлення (обов'язково)" data-guide-id="eq-event-reason" />
        </q-card-section>
        <q-card-actions align="right">
          <q-btn flat label="Скасувати" v-close-popup />
          <q-btn unelevated color="primary" label="Зберегти" :loading="saving" :disable="!eventForm.description || (eventForm.id && !eventForm.correctionReason)" data-guide-id="eq-event-save" @click="saveEvent" />
        </q-card-actions>
      </q-card>
    </q-dialog>

    <!-- Картка події з look-back -->
    <q-dialog v-model="detailOpen">
      <q-card v-if="detail" style="min-width: 720px; max-width: 900px" data-guide-id="eq-event-detail">
        <q-card-section class="row items-center">
          <div class="text-h6">{{ detail.item.kindLabel }} · {{ formatDateTime(detail.item.startedAt) }}</div><q-space /><q-btn flat round dense icon="close" v-close-popup />
        </q-card-section>
        <q-card-section>
          <div>{{ detail.item.description }}</div>
          <div v-if="detail.item.nonconformityId" class="q-mt-xs">НК: <router-link :to="{ name: 'lab-nonconformities', query: { id: detail.item.nonconformityId } }">відкрити в журналі невідповідностей</router-link></div>
          <div class="q-mt-sm row q-gutter-sm">
            <q-btn v-if="canEvent && !detail.item.signedAt" dense unelevated color="primary" icon="draw" label="Підписати" @click="signEvent" />
            <q-btn v-if="canEvent" dense flat color="primary" icon="edit" label="Виправити з причиною" @click="openEvent(detail.item)" />
          </div>
        </q-card-section>
        <q-card-section v-if="lookback.length" data-guide-id="eq-lookback">
          <div class="text-subtitle2">Look-back: результати з прилада до події ({{ lookback.length }})</div>
          <q-table :data="lookback" :columns="lookbackColumns" row-key="id" dense flat :rows-per-page-options="[10, 30]">
            <template v-slot:body="props">
              <q-tr :props="props">
                <q-td key="order" :props="props"><router-link :to="{ name: 'lab-order-card', params: { id: props.row.orderId } }">{{ props.row.orderNumber }}</router-link></q-td>
                <q-td key="test" :props="props">{{ props.row.testCode }}</q-td>
                <q-td key="value" :props="props">{{ props.row.value }} {{ props.row.unit }}</q-td>
                <q-td key="status" :props="props"><q-chip dense square :color="props.row.status === 'PENDING' ? 'orange-2' : 'green-2'">{{ props.row.statusLabel || props.row.status }}</q-chip></q-td>
                <q-td key="act" :props="props">
                  <q-btn v-if="canEvent" dense flat color="positive" label="Перевірено" @click="reviewLookback(props.row, 'REVIEWED')" />
                  <q-btn v-if="canEvent" dense flat color="negative" label="Виправлено" @click="reviewLookback(props.row, 'CORRECTED')" />
                </q-td>
              </q-tr>
            </template>
          </q-table>
        </q-card-section>
        <q-card-section v-if="detail.history && detail.history.length">
          <div class="text-subtitle2">Історія змін</div>
          <div v-for="(h, i) in detail.history" :key="i" class="text-caption">{{ formatDateTime(h.at) }} · {{ h.userName }} · {{ h.action }}<span v-if="h.comment"> — {{ h.comment }}</span></div>
        </q-card-section>
      </q-card>
    </q-dialog>

    <!-- Регламент ТО -->
    <q-dialog v-model="planOpen">
      <q-card style="min-width: 520px" data-guide-id="eq-plan-dialog">
        <q-card-section class="text-h6">Регламент ТО</q-card-section>
        <q-card-section class="q-gutter-sm">
          <q-input v-model="planForm.name" dense outlined label="Назва" />
          <q-select v-model="planForm.kind" :options="planKinds" emit-value map-options dense outlined label="Тип" />
          <q-input v-model.number="planForm.periodDays" type="number" dense outlined label="Періодичність, діб" />
          <q-input v-model="planForm.dueTime" dense outlined label="Виконати до (ГГ:ХХ)" />
          <q-input v-model="planForm.checklistText" dense outlined type="textarea" autogrow label="Чек-лист (по одному пункту в рядку)" />
        </q-card-section>
        <q-card-actions align="right"><q-btn flat label="Скасувати" v-close-popup /><q-btn unelevated color="primary" label="Зберегти" :loading="saving" @click="savePlan" /></q-card-actions>
      </q-card>
    </q-dialog>

    <!-- Виконання ТО -->
    <q-dialog v-model="completeOpen">
      <q-card style="min-width: 520px" data-guide-id="eq-complete-dialog">
        <q-card-section class="text-h6">{{ complete.plan && complete.plan.planName }}: чек-лист</q-card-section>
        <q-card-section>
          <q-checkbox v-for="(c, i) in complete.marks" :key="i" v-model="c.done" :label="c.item" class="block" />
          <q-input v-model="complete.note" dense outlined label="Примітка" class="q-mt-sm" />
        </q-card-section>
        <q-card-actions align="right"><q-btn flat label="Скасувати" v-close-popup /><q-btn unelevated color="primary" label="Підтвердити ТО" :disable="!allChecked" :loading="saving" @click="doComplete" /></q-card-actions>
      </q-card>
    </q-dialog>
  </div>
</template>

<script>
import apiMixin from '../../../mixins/apiMixin';
import { allows } from '../../../utils/resultRules';
import { formatDateTime, formatDate } from '../../../utils/format';

const EVENT_KINDS = [
  { value: 'MAINT_DAILY', label: 'Щоденне ТО' }, { value: 'MAINT_WEEKLY', label: 'Тижневе ТО' }, { value: 'MAINT_MONTHLY', label: 'Місячне ТО' },
  { value: 'MAINT_SERVICE', label: 'Планове сервісне ТО' }, { value: 'CALIBRATION', label: 'Калібрування' }, { value: 'REPAIR', label: 'Ремонт' },
  { value: 'INCIDENT', label: 'Інцидент' }, { value: 'SOFTWARE', label: 'Оновлення ПЗ' }, { value: 'RELOCATION', label: 'Переміщення' }, { value: 'VERIFICATION', label: 'Повірка' }
];
const toLocalInput = d => (d ? String(d).substring(0, 16) : '');

export default {
  name: 'EquipmentPage',
  mixins: [apiMixin],
  data () {
    return {
      items: [], card: null, cardOpen: false, tab: 'passport', passport: {}, events: [], returnCheck: null, saving: false,
      statusForm: { to: null, reason: '', justification: '' },
      docForm: { kind: 'OTHER', file: null },
      docKinds: [{ value: 'COMMISSIONING', label: 'Акт введення' }, { value: 'VERIFICATION', label: 'Протокол верифікації' }, { value: 'MANUAL', label: 'Інструкція' }, { value: 'OTHER', label: 'Інше' }],
      eventOpen: false, eventForm: {}, eventKinds: EVENT_KINDS, detailOpen: false, detail: null, lookback: [],
      planOpen: false, planForm: {}, planKinds: EVENT_KINDS.filter(k => k.value.startsWith('MAINT')),
      completeOpen: false, complete: { plan: null, marks: [], note: '' },
      columns: [
        { name: 'name', label: 'Прилад', field: 'name', align: 'left' }, { name: 'model', label: 'Модель', field: 'model', align: 'left' },
        { name: 'inventory', label: 'Інв. / серійний №', align: 'left' }, { name: 'status', label: 'Статус', field: 'serviceStatusLabel', align: 'left' },
        { name: 'tech', label: 'Стан приладу', field: 'techStateLabel', align: 'left' }, { name: 'maintenance', label: 'ТО', align: 'left' }, { name: 'warranty', label: 'Гарантія до', align: 'left' }
      ],
      eventColumns: [
        { name: 'startedAt', label: 'Коли', align: 'left' }, { name: 'kind', label: 'Тип', align: 'left' }, { name: 'description', label: 'Опис', align: 'left' },
        { name: 'performer', label: 'Виконавець', align: 'left' }, { name: 'sign', label: 'Підпис', align: 'left' }, { name: 'rev', label: 'Версія', align: 'left' }
      ],
      lookbackColumns: [
        { name: 'order', label: 'Направлення', align: 'left' }, { name: 'test', label: 'Показник', align: 'left' }, { name: 'value', label: 'Результат', align: 'left' },
        { name: 'status', label: 'Стан', align: 'left' }, { name: 'act', label: '', align: 'left' }
      ]
    };
  },
  computed: {
    rights () { return this.$store.state.context.rights; },
    /** Паспорт, документи, статус, регламенти ТО — EquipmentManage; записи журналу, відмітка ТО, look-back — EquipmentEventCreate */
    canManage () { return allows(this.rights, 'EquipmentManage'); },
    canEvent () { return allows(this.rights, 'EquipmentEventCreate'); },
    warrantyExpired () { return !!(this.card && this.card.passport && this.card.passport.warrantyExpired); },
    statusOptions () { return (this.card ? this.card.allowedStatuses : []).map(s => ({ value: s.status, label: s.label })); },
    allChecked () { return this.complete.marks.length > 0 && this.complete.marks.every(m => m.done); }
  },
  created () { this.load(); if (this.$route.query.id) this.open({ id: this.$route.query.id }); },
  methods: {
    formatDateTime, formatDate,
    statusColor (s) { return ({ ACTIVE: 'green-2', MAINTENANCE: 'amber-2', REPAIR: 'orange-3', RETIRED: 'grey-4', WRITTEN_OFF: 'grey-5' })[s] || 'grey-3'; },
    techColor (s) { return ({ OK: 'green-2', WARNING: 'amber-2', ERROR: 'red-3' })[s] || 'grey-3'; },
    badgeColor (b) { return ({ RED: 'negative', YELLOW: 'warning', DUE: 'primary' })[b] || 'grey-5'; },
    badgeText (b) { return ({ RED: 'ТО прострочене', YELLOW: 'ТО не відмічене', DUE: 'ТО сьогодні' })[b] || ''; },
    docUrl (id) { return this.$api.equipmentDocumentUrl(id); },
    async load () {
      const res = await this.callApi(() => this.$api.equipmentList());
      this.items = this.asList(res);
    },
    async open (row) {
      const card = await this.callApi(() => this.$api.equipmentCard(row.id), { loading: false });
      if (!card) return;
      this.card = card;
      this.passport = Object.assign({}, card.passport || {}, {
        commissionedOn: card.passport && card.passport.commissionedOn ? String(card.passport.commissionedOn).substring(0, 10) : '',
        warrantyUntil: card.passport && card.passport.warrantyUntil ? String(card.passport.warrantyUntil).substring(0, 10) : ''
      });
      this.statusForm = { to: null, reason: '', justification: '' };
      this.returnCheck = null;
      this.cardOpen = true;
      const [events, check] = await Promise.all([
        this.callApi(() => this.$api.equipmentEvents({ analyzerId: row.id, pageSize: 200 }), { loading: false, silent: true }),
        card.analyzer.serviceStatus !== 'ACTIVE' ? this.callApi(() => this.$api.equipmentReturnCheck(row.id), { loading: false, silent: true }) : Promise.resolve(null)
      ]);
      this.events = this.asList(events);
      this.returnCheck = check || null;
    },
    async refreshCard () { await this.open({ id: this.card.analyzer.id }); this.load(); },
    async savePassport () {
      const p = this.passport;
      const body = {
        inventoryNumber: p.inventoryNumber, serialNumber: p.serialNumber, manufacturer: p.manufacturer, model: p.model, manufactureYear: p.manufactureYear || null,
        supplier: p.supplier, serviceOrganization: p.serviceOrganization, serviceContacts: p.serviceContacts, commissionedOn: p.commissionedOn || null, warrantyUntil: p.warrantyUntil || null, note: p.note
      };
      this.saving = true;
      const res = await this.callApi(() => this.$api.equipmentSavePassport(this.card.analyzer.id, body), { loading: false, success: 'Паспорт збережено' });
      this.saving = false;
      if (res) this.refreshCard();
    },
    openEvent (item) {
      this.eventForm = item
        ? { id: item.id, analyzerId: item.analyzerId, kind: item.kind, startedAt: toLocalInput(item.startedAt), endedAt: toLocalInput(item.endedAt), description: item.description, replacedParts: item.replacedParts, performerExternal: item.performerExternal, affectsResults: item.affectsResults, correctionReason: '' }
        : { analyzerId: this.card.analyzer.id, kind: 'MAINT_DAILY', startedAt: toLocalInput(new Date().toISOString()), endedAt: '', description: '', replacedParts: '', performerExternal: '', affectsResults: false, sign: false };
      this.eventOpen = true;
    },
    async saveEvent () {
      const f = this.eventForm;
      const body = {
        analyzerId: f.analyzerId, kind: f.kind, startedAt: f.startedAt ? new Date(f.startedAt).toISOString() : null, endedAt: f.endedAt ? new Date(f.endedAt).toISOString() : null,
        description: f.description, replacedParts: f.replacedParts, performerExternal: f.performerExternal, affectsResults: f.affectsResults, sign: !!f.sign, correctionReason: f.correctionReason
      };
      this.saving = true;
      const res = await this.callApi(() => (f.id ? this.$api.equipmentCorrectEvent(f.id, body) : this.$api.equipmentCreateEvent(body)), { loading: false, success: f.id ? 'Запис виправлено' : 'Запис додано' });
      this.saving = false;
      if (res) { this.eventOpen = false; this.detailOpen = false; this.refreshCard(); }
    },
    async openEventDetail (row) {
      const res = await this.callApi(() => this.$api.equipmentEvent(row.id), { loading: false });
      if (!res) return;
      this.detail = res; this.lookback = [];
      this.detailOpen = true;
      if (row.affectsResults) {
        const lb = await this.callApi(() => this.$api.equipmentLookback(row.id), { loading: false, silent: true });
        this.lookback = this.asList(lb);
      }
    },
    async signEvent () {
      const res = await this.callApi(() => this.$api.equipmentSignEvent(this.detail.item.id), { loading: false, success: 'Запис підписано' });
      if (res) { this.detailOpen = false; this.refreshCard(); }
    },
    async reviewLookback (row, status) {
      let note = null;
      if (status === 'CORRECTED') {
        note = window.prompt('Що виправлено (обов\'язково):');
        if (!note) return;
      }
      const res = await this.callApi(() => this.$api.equipmentReviewLookback(row.id, { status, note }), { loading: false, success: 'Позначено' });
      if (res) { const lb = await this.$api.equipmentLookback(this.detail.item.id); this.lookback = this.asList(lb); }
    },
    openPlan () { this.planForm = { analyzerId: this.card.analyzer.id, name: '', kind: 'MAINT_DAILY', periodDays: 1, dueTime: '10:00', checklistText: '' }; this.planOpen = true; },
    async savePlan () {
      const f = this.planForm;
      const body = { analyzerId: f.analyzerId, name: f.name, kind: f.kind, periodDays: f.periodDays, dueTime: f.dueTime, checklist: (f.checklistText || '').split('\n').map(x => x.trim()).filter(Boolean) };
      this.saving = true;
      const res = await this.callApi(() => this.$api.maintenanceSavePlan(null, body), { loading: false, success: 'Регламент збережено' });
      this.saving = false;
      if (res) { this.planOpen = false; this.refreshCard(); }
    },
    async deletePlan (m) {
      const res = await this.callApi(() => this.$api.maintenanceDeletePlan(m.planId), { loading: false, success: 'Регламент видалено' });
      if (res !== undefined) this.refreshCard();
    },
    openComplete (m) { this.complete = { plan: m, marks: (m.checklist || []).map(item => ({ item, done: false })), note: '' }; this.completeOpen = true; },
    async doComplete () {
      this.saving = true;
      const res = await this.callApi(() => this.$api.maintenanceComplete(this.complete.plan.planId, { analyzerId: this.card.analyzer.id, checklist: this.complete.marks, note: this.complete.note }), { loading: false, success: 'ТО зафіксовано' });
      this.saving = false;
      if (res) { this.completeOpen = false; this.refreshCard(); }
    },
    async changeStatus () {
      this.saving = true;
      const res = await this.callApi(() => this.$api.equipmentChangeStatus(this.card.analyzer.id, this.statusForm), { loading: false, success: 'Статус змінено' });
      this.saving = false;
      if (res) this.refreshCard();
    },
    async addDocument () {
      const file = this.docForm.file;
      const base64 = await new Promise((resolve, reject) => { const r = new FileReader(); r.onload = () => resolve(String(r.result).split(',')[1]); r.onerror = reject; r.readAsDataURL(file); });
      const res = await this.callApi(() => this.$api.equipmentAddDocument(this.card.analyzer.id, { kind: this.docForm.kind, fileName: file.name, contentType: file.type, contentBase64: base64 }), { loading: false, success: 'Документ додано' });
      if (res) { this.docForm.file = null; this.refreshCard(); }
    },
    async deleteDocument (d) {
      const res = await this.callApi(() => this.$api.equipmentDeleteDocument(d.id), { loading: false, success: 'Документ видалено' });
      if (res !== undefined) this.refreshCard();
    }
  }
};
</script>

<style scoped>
.eq-desc { max-width: 420px; white-space: normal; }
</style>
