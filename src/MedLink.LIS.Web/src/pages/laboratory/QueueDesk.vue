<template>
  <div data-testid="queueDesk">
    <page-header :title="$tr('Електронна черга')" icon="fas fa-people-arrows" :breadcrumbs="[{ label: $tr('Електронна черга') }]">
      <q-btn data-guide-id="queue-desk-board-open" flat dense color="primary" icon="tv" :label="$tr('Табло')" class="q-mr-sm" :disable="!tenantId" data-testid="queueOpenBoard" @click="openPublic('board')" />
      <q-btn data-guide-id="queue-desk-kiosk-open" flat dense color="primary" icon="touch_app" :label="$tr('Кіоск')" class="q-mr-sm" :disable="!tenantId" data-testid="queueOpenKiosk" @click="openPublic('kiosk')" />
      <q-btn flat dense color="primary" icon="refresh" :label="$tr('Оновити')" :loading="loading" @click="loadTickets" />
    </page-header>
    <api-error-banner v-if="apiError && !apiOffline" :message="apiError" @retry="loadAll" />

    <q-tabs v-model="tab" dense align="left" class="text-primary q-mb-sm" active-color="primary" indicator-color="primary">
      <q-tab data-guide-id="queue-desk-tab-desk" v-if="canDesk || canIssue" name="desk" :label="$tr('Робоче місце')" />
      <q-tab data-guide-id="queue-desk-tab-report" v-if="canSetupRead" name="report" :label="$tr('Звіт')" data-testid="queueTabReport" />
      <q-tab data-guide-id="queue-desk-tab-setup" v-if="canSetup" name="setup" :label="$tr('Налаштування')" data-testid="queueTabSetup" />
    </q-tabs>

    <div v-show="tab === 'desk'">
      <div v-if="canDesk || canIssue" class="medlink-card q-pa-md q-mb-md row q-col-gutter-sm items-center">
        <div v-if="canCallNext" class="col-12 col-md-3">
          <q-select data-guide-id="queue-desk-room-select" v-model="roomId" :options="rooms.filter(r => r.isActive)" option-value="id" option-label="name" emit-value map-options outlined dense :label="$tr('Мій кабінет')" data-testid="queueRoom" @input="rememberRoom" />
        </div>
        <div v-if="canCallNext" class="col-12 col-md-3">
          <q-btn data-guide-id="queue-desk-call-next" color="positive" icon="campaign" :label="$tr('Викликати наступного')" class="full-width" :disable="!roomId" :loading="calling" data-testid="queueCallNext" @click="callNext" />
        </div>
        <div v-if="canDesk" class="col-12 col-md-3">
          <q-input data-guide-id="queue-desk-search-input" v-model="search" outlined dense clearable :label="$tr('Пошук за номером талона')" data-testid="queueSearch" @keyup.enter="loadTickets" @clear="loadTickets">
            <template v-slot:append><q-icon name="search" class="cursor-pointer" @click="loadTickets" /></template>
          </q-input>
        </div>
        <div v-if="canIssue" class="col-12 col-md-3">
          <q-btn data-guide-id="queue-desk-issue-btn" outline color="primary" icon="confirmation_number" :label="$tr('Видати талон')" class="full-width" data-testid="queueIssueOpen" @click="issueDialog = true" />
        </div>
      </div>

      <div data-guide-id="queue-desk-current-card" v-if="current" class="medlink-card q-pa-md q-mb-md row items-center q-gutter-md" data-testid="queueCurrent">
        <div class="text-h4 text-weight-bold">{{ current.number }}</div>
        <div><div>{{ current.serviceName }} · {{ current.priorityLabel }}</div><div class="text-caption text-grey-7">{{ current.statusLabel }} · {{ current.roomName }}</div></div>
        <q-space />
        <q-btn v-if="current.status === 'CALLED' && can('QueueTicketRecall')" flat color="primary" icon="replay" :label="$tr('Повторити виклик')" @click="act(current, 'recall')" />
        <q-btn data-guide-id="queue-desk-start-btn" v-if="current.status === 'CALLED' && can('QueueTicketStart')" color="primary" icon="play_arrow" :label="$tr('Почати')" @click="act(current, 'start')" />
        <q-btn data-guide-id="queue-desk-done-btn" v-if="['CALLED','SERVING'].includes(current.status) && can('QueueTicketDone')" color="positive" icon="done" :label="$tr('Обслуговано')" data-testid="queueCurrentDone" @click="act(current, 'done')" />
        <q-btn data-guide-id="queue-desk-noshow-btn" v-if="current.status === 'CALLED' && can('QueueTicketNoShow')" flat color="negative" icon="person_off" :label="$tr('Не з\'явився')" @click="act(current, 'no-show')" />
        <q-btn v-if="['CALLED','SERVING'].includes(current.status) && can('QueueTicketLinkOrder')" flat color="primary" icon="link" :label="$tr('До замовлення')" @click="openLink(current)" />
      </div>

      <q-table v-if="canDesk" data-guide-id="queue-desk-tickets-table" :data="tickets" :columns="columns" row-key="id" dense flat bordered :pagination="{ rowsPerPage: 50 }" :loading="loading" :no-data-label="$tr('Талонів за сьогодні немає')" data-testid="queueTickets">
        <template v-slot:body-cell-status="p">
          <q-td :props="p"><q-chip dense :color="statusColor(p.row)" text-color="white">{{ p.row.statusLabel }}</q-chip><q-icon v-if="p.row.slaBreached" name="schedule" color="negative"><q-tooltip>{{ $tr('Перевищено норматив очікування') }}</q-tooltip></q-icon></q-td>
        </template>
        <template v-slot:body-cell-actions="p">
          <q-td :props="p" class="text-right">
            <q-btn data-guide-id="queue-desk-return-btn" v-if="['CALLED','NO_SHOW'].includes(p.row.status) && can('QueueTicketReturn')" flat dense size="sm" color="primary" icon="undo" :label="$tr('Повернути в чергу')" @click="act(p.row, 'return')" />
            <q-btn v-if="['CALLED','SERVING'].includes(p.row.status) && can('QueueTicketDone')" flat dense size="sm" color="positive" icon="done" @click="act(p.row, 'done')"><q-tooltip>{{ $tr('Обслуговано') }}</q-tooltip></q-btn>
            <q-btn v-if="can('QueueTicketLinkOrder')" flat dense size="sm" color="primary" icon="link" @click="openLink(p.row)"><q-tooltip>{{ $tr('Прив\'язати до замовлення') }}</q-tooltip></q-btn>
            <q-btn v-if="['BOOKED','WAITING','CALLED'].includes(p.row.status) && can('QueueTicketCancel')" flat dense size="sm" color="negative" icon="close" @click="act(p.row, 'cancel')"><q-tooltip>{{ $tr('Скасувати талон') }}</q-tooltip></q-btn>
          </q-td>
        </template>
      </q-table>
    </div>

    <div v-show="tab === 'report'" class="medlink-card q-pa-md">
      <div class="row q-col-gutter-sm items-center q-mb-md">
        <div class="col-6 col-md-3"><q-input v-model="reportFrom" type="date" outlined dense :label="$tr('З')" /></div>
        <div class="col-6 col-md-3"><q-input v-model="reportTo" type="date" outlined dense :label="$tr('По')" /></div>
        <div class="col-12 col-md-3"><q-btn data-guide-id="queue-report-run-btn" color="primary" icon="assessment" :label="$tr('Сформувати')" data-testid="queueReportRun" @click="loadReport" /></div>
      </div>
      <template v-if="report">
        <div class="section-title">{{ $tr('За послугами (всього талонів: {0})', [report.total]) }}</div>
        <q-table data-guide-id="queue-report-table" :data="report.byService" :columns="reportColumns" row-key="key" dense flat bordered hide-bottom :pagination="{ rowsPerPage: 0 }" class="q-mb-md" data-testid="queueReport" />
        <div class="section-title">{{ $tr('За пріоритетами') }}</div>
        <q-table :data="report.byPriority" :columns="reportColumns.filter(c => c.name !== 'sla')" row-key="key" dense flat bordered hide-bottom :pagination="{ rowsPerPage: 0 }" />
      </template>
    </div>

    <div v-show="tab === 'setup'" class="row q-col-gutter-md">
      <div class="col-12 col-md-6">
        <div class="medlink-card q-pa-md">
          <div class="row items-center q-mb-sm"><div class="section-title">{{ $tr('Послуги черги') }}</div><q-space /><q-btn data-guide-id="queue-setup-service-add" v-if="can('QueueServiceEdit')" flat dense color="primary" icon="add" :label="$tr('Додати')" data-testid="queueServiceAdd" @click="editService({ code: '', name: '', kind: 'BLOOD', slaMinutes: 15, isActive: true })" /></div>
          <q-list bordered separator>
            <q-item v-for="s in services" :key="s.id" clickable @click="editService(s)">
              <q-item-section avatar><q-avatar color="primary" text-color="white">{{ s.code }}</q-avatar></q-item-section>
              <q-item-section><q-item-label>{{ s.name }}</q-item-label><q-item-label caption>{{ $tr('Норматив очікування: {0} хв{1}', [s.slaMinutes, s.isActive ? '' : (' ' + $tr('· вимкнено'))]) }}</q-item-label></q-item-section>
            </q-item>
          </q-list>
        </div>
      </div>
      <div class="col-12 col-md-6">
        <div class="medlink-card q-pa-md">
          <div class="row items-center q-mb-sm"><div class="section-title">{{ $tr('Кабінети виклику') }}</div><q-space /><q-btn data-guide-id="queue-setup-room-add" v-if="can('QueueRoomEdit')" flat dense color="primary" icon="add" :label="$tr('Додати')" data-testid="queueRoomAdd" @click="editRoom({ code: '', name: '', serviceCodes: [], isActive: true })" /></div>
          <q-list bordered separator>
            <q-item v-for="r in rooms" :key="r.id" clickable @click="editRoom({ ...r, serviceCodes: r.serviceCodes ? r.serviceCodes.split(',') : [] })">
              <q-item-section><q-item-label>{{ r.name }}</q-item-label><q-item-label caption>{{ $tr('Послуги: {0}{1}', [r.serviceCodes || '—', r.isActive ? '' : (' ' + $tr('· вимкнено'))]) }}</q-item-label></q-item-section>
              <q-item-section side><q-btn flat dense round icon="tv" :disable="!tenantId" @click.stop="openPublic('room/' + r.id)"><q-tooltip>{{ $tr('Мале табло кабінету') }}</q-tooltip></q-btn></q-item-section>
            </q-item>
          </q-list>
        </div>
      </div>
    </div>

    <q-dialog v-model="issueDialog">
      <q-card style="min-width: 380px">
        <q-card-section class="text-h6">{{ $tr('Видати талон') }}</q-card-section>
        <q-card-section class="q-gutter-sm">
          <q-select data-guide-id="queue-issue-service-select" v-model="issue.service" :options="services.filter(s => s.isActive)" option-value="code" option-label="name" emit-value map-options outlined dense :label="$tr('Послуга')" data-testid="queueIssueService" />
          <q-select data-guide-id="queue-issue-priority-select" v-model="issue.priority" :options="priorityOptions" emit-value map-options outlined dense :label="$tr('Пріоритет')" />
          <q-input v-if="issue.priority === 'APPOINTMENT'" v-model="issue.appointmentAt" type="datetime-local" outlined dense :label="$tr('Час запису')" :hint="$tr('Пацієнт отримає код для підтвердження на кіоску')" />
        </q-card-section>
        <q-card-section v-if="issued" class="text-center">
          <div class="text-h4 text-weight-bold" data-testid="queueIssuedNumber">{{ issued.number }}</div>
          <div v-if="issued.checkInCode">{{ $tr('Код для кіоску:') }} <b class="text-h6">{{ issued.checkInCode }}</b></div>
        </q-card-section>
        <q-card-actions align="right">
          <q-btn flat :label="$tr('Закрити')" v-close-popup @click="issued = null" />
          <q-btn data-guide-id="queue-issue-save-btn" color="primary" :label="$tr('Видати')" :disable="!issue.service" data-testid="queueIssueSave" @click="doIssue" />
        </q-card-actions>
      </q-card>
    </q-dialog>

    <q-dialog v-model="linkDialog">
      <q-card style="min-width: 360px">
        <q-card-section class="text-h6">{{ $tr('Талон {0} → замовлення', [linkTicket && linkTicket.number]) }}</q-card-section>
        <q-card-section><q-input data-guide-id="queue-link-order-input" v-model="linkOrder" outlined dense autofocus :label="$tr('Номер замовлення або штрихкод пробірки')" @keyup.enter="doLink" /></q-card-section>
        <q-card-actions align="right"><q-btn flat :label="$tr('Скасувати')" v-close-popup /><q-btn data-guide-id="queue-link-order-save" color="primary" :label="$tr('Прив\'язати')" :disable="!linkOrder" @click="doLink" /></q-card-actions>
      </q-card>
    </q-dialog>

    <q-dialog v-model="serviceDialog">
      <q-card v-if="svc" style="min-width: 380px">
        <q-card-section class="text-h6">{{ svc.id ? $tr('Послуга черги') : $tr('Нова послуга черги') }}</q-card-section>
        <q-card-section class="q-gutter-sm">
          <q-input v-model="svc.code" outlined dense :label="$tr('Літера талона (1–3 символи)')" maxlength="3" data-testid="queueServiceCode" />
          <q-input v-model="svc.name" outlined dense :label="$tr('Назва (як на кіоску)')" data-testid="queueServiceName" />
          <q-select v-model="svc.kind" :options="kindOptions" emit-value map-options outlined dense :label="$tr('Тип')" />
          <q-input v-model.number="svc.slaMinutes" type="number" outlined dense :label="$tr('Норматив очікування, хв')" />
          <q-toggle v-model="svc.isActive" :label="$tr('Активна')" />
        </q-card-section>
        <q-card-actions align="right"><q-btn flat :label="$tr('Скасувати')" v-close-popup /><q-btn color="primary" :label="$tr('Зберегти')" :disable="!can('QueueServiceEdit')" data-testid="queueServiceSave" @click="saveService" /></q-card-actions>
      </q-card>
    </q-dialog>
    <q-dialog v-model="roomDialog">
      <q-card v-if="room" style="min-width: 380px">
        <q-card-section class="text-h6">{{ room.id ? $tr('Кабінет') : $tr('Новий кабінет') }}</q-card-section>
        <q-card-section class="q-gutter-sm">
          <q-input v-model="room.code" outlined dense :label="$tr('Код')" />
          <q-input v-model="room.name" outlined dense :label="$tr('Назва на табло (напр. «Кабінет 3»)')" />
          <q-select v-model="room.serviceCodes" :options="services.map(s => ({ label: s.code + ' — ' + s.name, value: s.code }))" emit-value map-options multiple use-chips outlined dense :label="$tr('Послуги, які обслуговує')" />
          <q-toggle v-model="room.isActive" :label="$tr('Активний')" />
        </q-card-section>
        <q-card-actions align="right"><q-btn flat :label="$tr('Скасувати')" v-close-popup /><q-btn color="primary" :label="$tr('Зберегти')" :disable="!can('QueueRoomEdit')" @click="saveRoom" /></q-card-actions>
      </q-card>
    </q-dialog>
  </div>
</template>

<script>
import { tr as _tr } from '@/i18n';
import apiMixin from '../../mixins/apiMixin';
import { getOperationAccessLevel } from '../../services/securityService';

const ROOM_KEY = 'medlink.lis.queueRoom';
const fmtTime = v => (v ? new Date(v).toLocaleTimeString('uk-UA', { hour: '2-digit', minute: '2-digit' }) : '');
const today = () => new Date().toISOString().slice(0, 10);

export default {
  name: 'QueueDesk',
  mixins: [apiMixin],
  data () {
    let saved = null;
    try { saved = window.localStorage.getItem(ROOM_KEY); } catch (e) { saved = null; }
    return {
      tab: 'desk', rooms: [], services: [], tickets: [], roomId: saved, search: '', current: null, calling: false,
      issueDialog: false, issue: { service: null, priority: 'NORMAL', appointmentAt: null }, issued: null,
      linkDialog: false, linkTicket: null, linkOrder: '',
      serviceDialog: false, svc: null, roomDialog: false, room: null,
      report: null, reportFrom: today(), reportTo: today(),
      priorityOptions: [
        { label: _tr('Загальна черга'), value: 'NORMAL' }, { label: 'CITO', value: 'CITO' }, { label: _tr('Пільгова категорія'), value: 'BENEFIT' },
        { label: _tr('Дитина'), value: 'CHILD' }, { label: _tr('Запис на час'), value: 'APPOINTMENT' }
      ],
      kindOptions: [{ label: _tr('Забір крові'), value: 'BLOOD' }, { label: _tr('Здача матеріалу'), value: 'MATERIAL' }, { label: _tr('Видача результатів'), value: 'RESULTS' }, { label: _tr('Інше'), value: 'OTHER' }],
      columns: [
        { name: 'number', label: _tr('Талон'), field: 'number', align: 'left' },
        { name: 'service', label: _tr('Послуга'), field: 'serviceName', align: 'left' },
        { name: 'priority', label: _tr('Пріоритет'), field: 'priorityLabel', align: 'left' },
        { name: 'status', label: _tr('Стан'), field: 'statusLabel', align: 'left' },
        { name: 'issued', label: _tr('Видано'), field: r => fmtTime(r.issuedAt) + (r.appointmentAt ? (' ' + _tr('(запис') + ' ') + fmtTime(r.appointmentAt) + ')' : ''), align: 'left' },
        { name: 'wait', label: _tr('Очікування, хв'), field: 'waitedMinutes', align: 'right' },
        { name: 'room', label: _tr('Кабінет'), field: 'roomName', align: 'left' },
        { name: 'order', label: _tr('Замовлення'), field: 'orderNumber', align: 'left' },
        { name: 'actions', label: '', field: 'id' }
      ],
      reportColumns: [
        { name: 'label', label: _tr('Розріз'), field: 'label', align: 'left' },
        { name: 'issued', label: _tr('Видано'), field: 'issued' },
        { name: 'served', label: _tr('Обслуговано'), field: 'served' },
        { name: 'noShow', label: _tr('Не з\'явились'), field: 'noShow' },
        { name: 'avg', label: _tr('Сер. очікування, хв'), field: 'avgWaitMinutes' },
        { name: 'p90', label: _tr('P90, хв'), field: 'p90WaitMinutes' },
        { name: 'sla', label: _tr('Норматив, хв'), field: 'slaMinutes' },
        { name: 'breaches', label: _tr('Порушень нормативу'), field: 'slaBreaches' }
      ]
    };
  },
  computed: {
    rights () { return this.$store.state.context.rights; },
    tenantId () { const o = this.$store.state.context.organization; return (o && o.id) || null; },
    canSetupRead () { return this.can('QueueSetupRead'); },
    canSetup () { return this.can('QueueServiceEdit') || this.can('QueueRoomEdit'); },
    canDesk () { return this.can('QueueTicketsRead'); },
    canCallNext () { return this.can('QueueCallNext'); },
    canIssue () { return this.can('QueueTicketIssue'); }
  },
  created () {
    // без прав робочого місця (напр. лікар-лаборант) — одразу звіт черги
    if (!this.canDesk && !this.canIssue && this.canSetupRead) this.tab = 'report';
    this.loadAll(); this.timer = setInterval(() => this.loadTickets(true), 10000);
  },
  beforeDestroy () { clearInterval(this.timer); },
  methods: {
    can (operation) { return getOperationAccessLevel(this.rights, operation) > 0; },
    async loadAll () {
      if (this.canSetupRead) {
        const [svc, rooms] = await Promise.all([this.callApi(() => this.$api.queueServices()), this.callApi(() => this.$api.queueRooms())]);
        if (svc) this.services = svc;
        if (rooms) this.rooms = rooms;
      }
      if (this.canDesk) await this.loadTickets();
    },
    async loadTickets (silent) {
      if (!this.canDesk) return;
      const res = await this.callApi(() => this.$api.queueTickets({ number: this.search }), { silent: !!silent, loading: !silent });
      if (!res) return;
      this.tickets = res;
      if (this.current) this.current = res.find(t => t.id === this.current.id) || null;
      if (this.current && ['DONE', 'NO_SHOW', 'CANCELLED', 'WAITING'].includes(this.current.status)) this.current = null;
    },
    rememberRoom (id) { try { window.localStorage.setItem(ROOM_KEY, id || ''); } catch (e) { this.roomId = id; } },
    async callNext () {
      this.calling = true;
      const t = await this.callApi(() => this.$api.queueCallNext(this.roomId), { loading: false });
      this.calling = false;
      if (t) { this.current = t; await this.loadTickets(true); }
    },
    async act (t, action) {
      const r = await this.callApi(() => this.$api.queueAction(t.id, action));
      if (!r) return;
      this.current = ['CALLED', 'SERVING'].includes(r.status) ? r : (this.current && this.current.id === r.id ? null : this.current);
      await this.loadTickets(true);
    },
    openLink (t) { this.linkTicket = t; this.linkOrder = ''; this.linkDialog = true; },
    async doLink () {
      const r = await this.callApi(() => this.$api.queueLinkOrder(this.linkTicket.id, this.linkOrder), { success: _tr('Талон прив\'язано до замовлення') });
      if (r) { this.linkDialog = false; await this.loadTickets(true); }
    },
    async doIssue () {
      const body = { service: this.issue.service, priority: this.issue.priority, appointmentAt: this.issue.priority === 'APPOINTMENT' && this.issue.appointmentAt ? new Date(this.issue.appointmentAt).toISOString() : null };
      const r = await this.callApi(() => this.$api.queueIssue(body));
      if (r) { this.issued = r; await this.loadTickets(true); }
    },
    editService (s) { this.svc = { ...s }; this.serviceDialog = true; },
    async saveService () {
      const r = await this.callApi(() => this.$api.queueSaveService(this.svc.id, this.svc), { success: _tr('Збережено') });
      if (r) { this.serviceDialog = false; await this.loadAll(); }
    },
    editRoom (r) { this.room = { ...r }; this.roomDialog = true; },
    async saveRoom () {
      const r = await this.callApi(() => this.$api.queueSaveRoom(this.room.id, this.room), { success: _tr('Збережено') });
      if (r) { this.roomDialog = false; await this.loadAll(); }
    },
    async loadReport () {
      const r = await this.callApi(() => this.$api.queueReport({ from: this.reportFrom, to: this.reportTo }));
      if (r) this.report = r;
    },
    openPublic (path) { window.open(this.$router.resolve(`/queue/${this.tenantId}/${path}`).href, '_blank'); },
    statusColor (t) { return { WAITING: 'blue', CALLED: 'orange', SERVING: 'teal', DONE: 'positive', NO_SHOW: 'negative', BOOKED: 'purple', CANCELLED: 'grey' }[t.status] || 'grey'; }
  }
};
</script>
