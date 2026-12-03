<template>
  <div class="partner-portal q-pa-md" data-testid="partnerPortal">
    <div class="row items-center q-mb-md">
      <q-icon name="fas fa-hospital-user" color="primary" size="28px" class="q-mr-sm" />
      <div>
        <div class="text-h6 text-weight-bold">{{ me ? me.kindLabel + ': ' + me.subjectName : $tr('Портал лікаря / клініки') }}</div>
        <div class="text-caption text-grey-7">{{ $tr('MedLink LIS · результати лабораторії') }}</div>
      </div>
      <q-space />
      <q-btn flat no-caps icon="open_in_new" label="MedLink - MedDoctor" type="a" href="https://med-one.avowiz.com/doctor-app" target="_blank" rel="noopener" data-testid="openMedDoctor"><q-tooltip>{{ $tr('Веб-версія MedDoctor (нова вкладка)') }}</q-tooltip></q-btn>
      <q-btn data-guide-id="partner-logout-btn" v-if="me" flat no-caps icon="logout" :label="$tr('Вийти')" @click="logout" />
    </div>

    <div v-if="!me" class="medlink-card q-pa-lg q-mx-auto" style="max-width: 480px">
      <div class="text-subtitle1 q-mb-sm">{{ $tr('Введіть ключ доступу, який видала лабораторія') }}</div>
      <q-input data-guide-id="partner-login-key-input" v-model="key" outlined type="password" :label="$tr('Ключ доступу')" data-testid="partnerKey" @keyup.enter="login" />
      <div v-if="error" class="text-negative q-mt-sm">{{ error }}</div>
      <q-btn data-guide-id="partner-login-btn" color="primary" class="full-width q-mt-md" icon="login" :label="$tr('Увійти')" :disable="!key" :loading="busy" data-testid="partnerLogin" @click="login" />
    </div>

    <template v-else>
      <q-tabs v-model="tab" dense align="left" class="text-primary q-mb-sm" active-color="primary" indicator-color="primary">
        <q-tab data-guide-id="partner-tab-orders" name="orders" :label="$tr('Замовлення')" />
        <q-tab data-guide-id="partner-tab-critical" name="critical" :label="$tr('Критичні значення') + (critical.length ? ' (' + critical.length + ')' : '')" />
        <q-tab data-guide-id="partner-tab-new" v-if="me.canCreateOrders" name="new" :label="$tr('Нове замовлення')" data-testid="partnerTabNew" />
        <q-tab data-guide-id="partner-tab-invoices" v-if="me.canSeeInvoices" name="invoices" :label="$tr('Акти й рахунки')" />
      </q-tabs>
      <div v-if="error" class="text-negative q-mb-sm">{{ error }}</div>

      <div v-show="tab === 'orders'">
        <div class="row q-col-gutter-sm q-mb-sm">
          <div class="col-12 col-md-4"><q-input data-guide-id="partner-orders-search" v-model="search" outlined dense clearable :label="$tr('ПІБ, номер замовлення або направлення')" @keyup.enter="loadOrders" @clear="loadOrders" /></div>
          <div class="col-auto"><q-btn color="primary" icon="search" :label="$tr('Знайти')" @click="loadOrders" /></div>
        </div>
        <q-table data-guide-id="partner-orders-table" data-testid="partnerOrders" :data="orders" :columns="columns" row-key="id" dense flat bordered :loading="busy" :pagination="{ rowsPerPage: 25 }" :no-data-label="$tr('Замовлень немає')" @row-click="(e, row) => openOrder(row)">
          <template v-slot:body-cell-flags="p">
            <q-td :props="p"><q-icon v-if="p.row.hasCritical" name="warning" color="negative"><q-tooltip>{{ $tr('Є критичне значення') }}</q-tooltip></q-icon><q-badge v-if="p.row.isUrgentCito" color="red" label="CITO" class="q-ml-xs" /></q-td>
          </template>
        </q-table>
      </div>

      <div v-show="tab === 'critical'">
        <q-list bordered separator data-testid="partnerCritical">
          <q-item v-for="c in critical" :key="c.id" clickable @click="openOrder({ id: c.orderId })">
            <q-item-section avatar><q-icon name="warning" color="negative" /></q-item-section>
            <q-item-section><q-item-label>{{ c.patientName }} · {{ c.testName }} — <b>{{ c.flagLabel }}</b></q-item-label><q-item-label caption>{{ $tr('Замовлення {0} · {1} · {2}', [c.orderNumber, fmt(c.detectedAt), c.statusLabel]) }}</q-item-label></q-item-section>
          </q-item>
          <q-item v-if="!critical.length"><q-item-section class="text-grey-7">{{ $tr('За останні 7 діб критичних значень немає') }}</q-item-section></q-item>
        </q-list>
        <div class="text-caption text-grey-7 q-mt-sm">{{ $tr('Значення показника з\'явиться після видачі результату лабораторією.') }}</div>
      </div>

      <div v-show="tab === 'new'" v-if="me.canCreateOrders" class="medlink-card q-pa-md" style="max-width: 760px">
        <div class="row q-col-gutter-sm">
          <div class="col-12 col-md-4"><q-input data-guide-id="partner-new-lastname" v-model="form.lastName" outlined dense :label="$tr('Прізвище *')" data-testid="partnerLastName" /></div>
          <div class="col-12 col-md-4"><q-input v-model="form.firstName" outlined dense :label="$tr('Ім\'я *')" data-testid="partnerFirstName" /></div>
          <div class="col-12 col-md-4"><q-input v-model="form.middleName" outlined dense :label="$tr('По батькові')" /></div>
          <div class="col-6 col-md-4"><q-input v-model="form.birthDate" type="date" outlined dense :label="$tr('Дата народження *')" stack-label data-testid="partnerBirthDate" /></div>
          <div class="col-6 col-md-4"><q-select v-model="form.gender" :options="[{ label: $tr('Чоловіча'), value: 'M' }, { label: $tr('Жіноча'), value: 'F' }]" emit-value map-options outlined dense :label="$tr('Стать')" /></div>
          <div class="col-12 col-md-4"><q-input v-model="form.phone" outlined dense :label="$tr('Телефон')" /></div>
          <div class="col-6"><q-input v-model="form.clinicNumber" outlined dense :label="$tr('Номер направлення в клініці')" /></div>
          <div class="col-6"><q-input v-model="form.doctorName" outlined dense :label="$tr('Лікар клініки')" /></div>
          <div class="col-12"><q-select data-guide-id="partner-new-codes-select" v-model="form.codes" :options="catalogOptions" emit-value map-options multiple use-chips use-input outlined dense :label="$tr('Дослідження *')" data-testid="partnerCodes" @filter="filterCatalog" /></div>
          <div class="col-12"><q-toggle v-model="form.isCito" :label="$tr('CITO (терміново)')" /></div>
        </div>
        <q-btn data-guide-id="partner-new-save-btn" color="primary" icon="send" :label="$tr('Створити замовлення')" class="q-mt-md" :loading="busy" data-testid="partnerCreate" @click="createOrder" />
      </div>

      <div v-show="tab === 'invoices'" v-if="me.canSeeInvoices">
        <q-list data-guide-id="partner-critical-list" bordered separator>
          <q-item v-for="i in invoices" :key="i.id" clickable @click="openInvoice(i)">
            <q-item-section><q-item-label>{{ $tr('{0} · {1} грн', [i.number, i.amount]) }}</q-item-label><q-item-label caption>{{ fmt(i.issuedAt) }} · {{ i.status | status }}</q-item-label></q-item-section>
            <q-item-section side><q-icon name="print" /></q-item-section>
          </q-item>
          <q-item v-if="!invoices.length"><q-item-section class="text-grey-7">{{ $tr('Актів і рахунків ще немає') }}</q-item-section></q-item>
        </q-list>
      </div>
    </template>

    <q-dialog v-model="orderDialog">
      <q-card v-if="order" style="min-width: 560px; max-width: 900px">
        <q-card-section class="row items-center">
          <div><div class="text-h6">{{ $tr('Замовлення {0}', [order.orderNumber]) }}</div><div class="text-caption">{{ order.patientName }} <span v-if="order.clinicNumber">{{ $tr('· направлення {0}', [order.clinicNumber]) }}</span></div></div>
          <q-space />
          <q-btn data-guide-id="partner-order-labels-btn" v-if="me && me.canPrintLabels" flat color="primary" icon="qr_code" :label="$tr('Етикетки')" @click="loadLabels" />
          <q-btn data-guide-id="partner-order-report-btn" flat color="primary" icon="picture_as_pdf" :label="$tr('Бланк')" @click="openReport" />
        </q-card-section>
        <q-card-section>
          <q-markup-table dense flat bordered>
            <thead><tr><th class="text-left">{{ $tr('Показник') }}</th><th class="text-left">{{ $tr('Результат') }}</th><th class="text-left">{{ $tr('Норма') }}</th><th class="text-left">{{ $tr('Стан') }}</th></tr></thead>
            <tbody>
              <tr v-for="t in (order.tests || [])" :key="t.id">
                <td>{{ t.testName || t.testCode }}</td>
                <td :class="t.isAbnormal ? 'text-negative' : ''"><b>{{ t.value == null ? '—' : t.value }}</b> {{ t.unit || '' }} <span v-if="t.flag">{{ t.flag }}</span></td>
                <td>{{ t.referenceDisplay || '' }}</td>
                <td>{{ $tr('Видано') }}</td>
              </tr>
              <tr v-for="t in (order.pendingTests || [])" :key="'p' + t.id" class="text-grey-7">
                <td>{{ t.testName || t.testCode }}</td><td>—</td><td /><td>{{ $tr('Виконується') }}</td>
              </tr>
            </tbody>
          </q-markup-table>
        </q-card-section>
        <q-card-section v-if="labels.length" class="row q-gutter-sm">
          <div v-for="l in labels" :key="l.barcode" class="label-box" v-html="l.svg" />
          <q-btn flat icon="print" :label="$tr('Друкувати')" @click="printLabels" />
        </q-card-section>
        <q-card-actions align="right"><q-btn flat :label="$tr('Закрити')" v-close-popup /></q-card-actions>
      </q-card>
    </q-dialog>
  </div>
</template>

<script>
import { tr as _tr } from '@/i18n';
import partnerApi, { partnerKey, rememberPartnerKey } from '../../services/partnerApi';
import { describeApiError } from '../../services/http';

const STATUS_LABELS = {
  REGISTERED: _tr('Зареєстровано'), IN_PROGRESS: _tr('Виконується'), PARTIALLY_COMPLETED: _tr('Частково готово'), COMPLETED: _tr('Готово'), RELEASED: _tr('Видано'), CANCELLED: _tr('Скасовано'), REJECTED: _tr('Відхилено')
};

export default {
  name: 'PartnerPortal',
  data () {
    return {
      key: '', me: null, error: null, busy: false, tab: 'orders', search: '', orders: [], critical: [], invoices: [],
      catalog: [], catalogOptions: [], order: null, orderDialog: false, labels: [],
      form: { lastName: '', firstName: '', middleName: '', birthDate: '', gender: 'F', phone: '', clinicNumber: '', doctorName: '', codes: [], isCito: false },
      columns: [
        { name: 'number', label: _tr('Замовлення'), field: 'orderNumber', align: 'left' },
        { name: 'date', label: _tr('Дата'), field: r => this.fmt(r.orderDatetime), align: 'left' },
        { name: 'patient', label: _tr('Пацієнт'), field: 'patientName', align: 'left' },
        { name: 'clinicNumber', label: _tr('Направлення'), field: 'clinicNumber', align: 'left' },
        { name: 'status', label: _tr('Стан'), field: r => STATUS_LABELS[r.portalStatus] || r.portalStatus, align: 'left' },
        { name: 'flags', label: '', field: 'id' }
      ]
    };
  },
  created () { if (partnerKey()) this.enter(); },
  methods: {
    fmt (v) { return v ? new Date(v).toLocaleString('uk-UA', { dateStyle: 'short', timeStyle: 'short' }) : ''; },
    fail (e) { this.error = describeApiError(e).message; },
    async login () { rememberPartnerKey(this.key); this.key = ''; await this.enter(); },
    async enter () {
      this.busy = true; this.error = null;
      try {
        this.me = await partnerApi.me();
        await Promise.all([this.loadOrders(), this.loadCritical()]);
        if (this.me.canCreateOrders) { const c = await partnerApi.catalog(); this.catalog = [...c.profiles, ...c.tests].map(x => ({ label: (x.name || x.code), value: x.code })); this.catalogOptions = this.catalog; }
        if (this.me.canSeeInvoices) this.invoices = await partnerApi.invoices();
      } catch (e) { this.fail(e); if (!this.me) rememberPartnerKey(null); } finally { this.busy = false; }
    },
    logout () { rememberPartnerKey(null); this.me = null; this.orders = []; this.critical = []; this.invoices = []; },
    async loadOrders () { try { this.orders = await partnerApi.orders({ search: this.search || undefined }); } catch (e) { this.fail(e); } },
    async loadCritical () { try { this.critical = await partnerApi.critical(7); } catch (e) { this.fail(e); } },
    async openOrder (row) {
      this.labels = [];
      try { this.order = await partnerApi.order(row.id); this.orderDialog = true; } catch (e) { this.fail(e); }
    },
    async openReport () { try { await partnerApi.openReport(this.order.id, this.order.orderNumber); } catch (e) { this.$q.notify({ type: 'warning', message: e.response && e.response.status === 409 ? _tr('Результати ще не видано') : describeApiError(e).message }); } },
    async loadLabels () { try { this.labels = await partnerApi.labels(this.order.id); } catch (e) { this.fail(e); } },
    printLabels () { window.print(); },
    async openInvoice (i) { try { await partnerApi.openInvoice(i.id, i.number); } catch (e) { this.fail(e); } },
    filterCatalog (val, update) { update(() => { const v = (val || '').toLowerCase(); this.catalogOptions = this.catalog.filter(c => `${c.label} ${c.value}`.toLowerCase().includes(v)); }); },
    async createOrder () {
      this.busy = true; this.error = null;
      try {
        const r = await partnerApi.createOrder({ ...this.form, birthDate: this.form.birthDate || null });
        this.$q.notify({ type: 'positive', message: _tr('Замовлення {0} створено', [r.orderNumber]) });
        this.form = { ...this.form, lastName: '', firstName: '', middleName: '', birthDate: '', phone: '', clinicNumber: '', codes: [], isCito: false };
        this.tab = 'orders';
        await this.loadOrders();
        await this.openOrder({ id: r.id });
      } catch (e) { this.fail(e); } finally { this.busy = false; }
    }
  }
};
</script>

<style scoped>
.partner-portal { max-width: 1200px; margin: 0 auto; }
.label-box { border: 1px dashed #bbb; padding: 4px; background: #fff; }
</style>
