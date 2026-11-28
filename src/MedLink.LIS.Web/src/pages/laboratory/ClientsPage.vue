<template>
  <div data-testid="clientsPage">
    <page-header :title="$tr('Клієнти (клініки-партнери)')" icon="fas fa-handshake" :subtitle="$tr('Лабораторія як виконавець для інших клінік: договірний прайс, реєстри замовлень, результати клієнту, акти та рахунки за період')" :breadcrumbs="[{ label: $tr('Клієнти') }]">
      <span><q-btn unelevated dense color="primary" icon="add" :label="$tr('Додати клініку')" class="q-mr-sm" :disable="!canEdit" data-testid="clientCreate" @click="openForm(null)"><q-tooltip v-if="!canEdit">{{ noRightHint }}</q-tooltip></q-btn></span>
      <q-btn flat dense color="primary" icon="refresh" :label="$tr('Оновити')" :loading="loading" @click="load" />
    </page-header>
    <api-error-banner v-if="apiError && !apiOffline" :message="apiError" @retry="load" />

    <div class="row q-col-gutter-md">
      <div class="col-12 col-lg-5">
        <div class="medlink-card">
          <div class="medlink-card__title"><span><q-icon name="business" class="q-mr-xs" />{{ $tr('Клініки') }}</span><q-toggle v-model="showArchive" dense :label="$tr('Показувати архівні')" color="primary" data-testid="clientArchiveToggle" /></div>
          <q-list data-guide-id="clients-list" separator>
            <q-item data-guide-id="clients-item" v-for="c in visibleClients" :key="c.id" clickable :active="current && current.id === c.id" active-class="bg-blue-1" @click="select(c)">
              <q-item-section>
                <q-item-label><b>{{ c.name }}</b> <q-badge v-if="c.isActive === false" color="grey-6" :label="$tr('архів')" class="q-ml-xs" /></q-item-label>
                <q-item-label caption>{{ $tr('{0} · ЄДРПОУ {1} · договір {2} · {3}', [c.organizationName, c.edrpou, c.contractNumber || '—', c.priceListName]) }}</q-item-label>
              </q-item-section>
              <q-item-section side class="text-right">
                <div class="text-caption">{{ $tr('замовлень {0} (в роботі {1})', [c.orders, c.openOrders]) }}</div>
                <div class="text-caption">{{ $tr('не виставлено') }} <b :class="c.notInvoiced > 0 ? 'text-deep-orange-8' : ''">{{ c.notInvoiced | money }}</b></div>
              </q-item-section>
            </q-item>
          </q-list>
          <empty-state v-if="!visibleClients.length" :title="$tr('Клієнтів ще немає')" :hint="$tr('Натисніть «Додати клініку» вгорі сторінки')" icon="inbox" />
        </div>
      </div>

      <div v-if="!current && clients.length" class="col-12 col-lg-7">
        <div class="medlink-card"><empty-state :title="$tr('Оберіть клініку зліва')" :hint="$tr('Тут з’являться її направлення, імпорт реєстру та акти за період')" icon="inbox" /></div>
      </div>
      <div v-if="current" class="col-12 col-lg-7">
        <div class="medlink-card q-mb-md q-pa-sm">
          <div class="row items-center q-gutter-sm">
            <div class="text-subtitle1 text-weight-bold">{{ current.name }}</div>
            <q-space />
            <span><q-btn dense flat color="primary" icon="edit" :label="$tr('Реквізити')" :disable="!canEdit" data-testid="clientEdit" @click="openForm(current)"><q-tooltip v-if="!canEdit">{{ noRightHint }}</q-tooltip></q-btn></span>
            <span><q-btn v-if="current.isActive === false" dense flat color="positive" icon="restore_from_trash" :label="$tr('З архіву')" :disable="!canEdit" @click="restore(current)" /><q-btn v-else dense flat color="grey-8" icon="delete" :label="$tr('Прибрати')" :disable="!canDelete" data-testid="clientDelete" @click="askRemove(current)" /></span>
            <q-btn data-guide-id="clients-import" dense unelevated color="primary" icon="upload_file" :label="$tr('Імпорт реєстру клініки')" @click="$refs.file.click()" />
            <q-btn data-guide-id="clients-act" dense outline color="purple-6" icon="request_quote" :label="$tr('Акт / рахунок за період')" :disable="!orders.length" data-testid="clientAct" @click="act"><q-tooltip v-if="!orders.length">{{ $tr('За вибраний період немає направлень — змініть дати') }}</q-tooltip></q-btn>
          </div>
          <div class="text-caption text-grey-7 q-mt-xs">{{ $tr('Реєстр CSV/XLSX: lastName; firstName; middleName; birthDate; gender; phone; clinicNumber; doctor; tests (коди через кому); cito.') }} <a class="text-primary cursor-pointer" data-testid="registrySample" @click="downloadSample">{{ $tr('Завантажити зразок файлу') }}</a></div>
          <div class="row q-col-gutter-sm q-mt-xs">
            <div class="col-6 col-md-3"><q-input data-guide-id="clients-from" v-model="from" dense outlined type="date" stack-label :label="$tr('З')" /></div>
            <div class="col-6 col-md-3"><q-input data-guide-id="clients-to" v-model="to" dense outlined type="date" stack-label :label="$tr('По')" /></div>
          </div>
        </div>

        <div v-if="importResult" class="medlink-card q-mb-md q-pa-sm">
          <div class="text-subtitle2">{{ $tr('{0}: рядків {1}, коректних {2}, помилок {3}', [importResult.dryRun ? $tr('Перевірка реєстру') : $tr('Реєстр імпортовано'), importResult.total, importResult.ok, importResult.errors]) }}</div>
          <q-markup-table dense flat bordered class="q-mt-xs">
            <thead><tr><th>{{ $tr('Рядок') }}</th><th class="text-left">{{ $tr('Пацієнт') }}</th><th class="text-left">{{ $tr('№ клініки') }}</th><th class="text-left">{{ $tr('Дослідження') }}</th><th class="text-left">{{ $tr('Статус') }}</th></tr></thead>
            <tbody>
              <tr v-for="r in importResult.rows" :key="r.line">
                <td>{{ r.line }}</td>
                <td>{{ r.lastName }} {{ r.firstName }} <q-badge v-if="r.newPatient" color="teal-5" :label="$tr('новий')" /></td>
                <td>{{ r.clinicNumber }}</td>
                <td>{{ r.codes.join(', ') }}</td>
                <td>
                  <span v-if="r.status === 'ERROR'" class="text-negative">{{ r.message }}</span>
                  <router-link v-else-if="r.orderId" :to="{ name: 'lab-order-card', params: { id: r.orderId } }" class="text-primary">{{ r.orderNumber }}</router-link>
                  <span v-else class="text-positive">{{ $tr('готово до створення') }}</span>
                </td>
              </tr>
            </tbody>
          </q-markup-table>
          <q-btn v-if="importResult.dryRun && importResult.ok" class="q-mt-sm" unelevated color="primary" icon="check" :label="$tr('Створити {0} замовлень', [importResult.ok])" @click="importFile(false)" />
        </div>

        <div class="medlink-card q-pa-sm">
          <q-table data-guide-id="clients-orders" :data="orders" :columns="columns" row-key="id" dense flat :pagination="{ rowsPerPage: 20 }" :no-data-label="$tr('Замовлень за період немає')" :title="$tr('Замовлення клієнта')">
            <template v-slot:body-cell-order="props"><q-td :props="props"><router-link :to="{ name: 'lab-order-card', params: { id: props.row.id } }" class="text-primary">{{ props.row.orderNumber }}</router-link></q-td></template>
            <template v-slot:body-cell-ready="props"><q-td :props="props">{{ props.row.testsReady }}/{{ props.row.testsTotal }} <q-icon v-if="props.row.reportUrl" name="picture_as_pdf" color="red-6" /></q-td></template>
          </q-table>
          <div v-if="invoices.length" class="q-mt-sm text-caption">{{ $tr('Рахунки/акти:') }}
            <a v-for="i in invoices" :key="i.id" href="#" class="q-mr-md text-primary" @click.prevent="$openApiFile(i.printUrl)">{{ i.number }} — {{ i.amount | money }}</a>
          </div>
        </div>
      </div>
    </div>
    <input ref="file" type="file" accept=".csv,.xlsx" style="display:none" @change="onFile">

    <q-dialog v-model="formOpen" persistent>
      <q-card style="min-width: 600px; max-width: 96vw" data-testid="clientForm">
        <q-card-section class="row items-center bg-primary text-white q-py-sm"><div class="text-subtitle1 text-weight-bold">{{ form.id ? $tr('Клініка-клієнт') : $tr('Нова клініка-клієнт') }}</div><q-space /><q-btn flat round dense icon="close" v-close-popup /></q-card-section>
        <q-card-section class="row q-col-gutter-sm" style="max-height: 70vh; overflow: auto">
          <div class="col-4"><q-input v-model="form.code" outlined dense :label="$tr('Код *')" data-testid="cf-code" /></div>
          <div class="col-8"><q-input v-model="form.name" outlined dense :label="$tr('Назва клініки *')" data-testid="cf-name" /></div>
          <div class="col-8"><q-input v-model="form.organizationName" outlined dense :label="$tr('Юридична особа')" /></div>
          <div class="col-4"><q-input v-model="form.edrpou" outlined dense :label="$tr('ЄДРПОУ')" /></div>
          <div class="col-4"><q-input v-model="form.contractNumber" outlined dense :label="$tr('Номер договору')" /></div>
          <div class="col-4"><q-input v-model="form.contractDate" outlined dense type="date" :label="$tr('Дата договору')" /></div>
          <div class="col-4"><q-input v-model="form.contractValidTo" outlined dense type="date" :label="$tr('Договір діє до')" /></div>
          <div class="col-12"><q-select v-model="form.priceListId" outlined dense emit-value map-options clearable :label="$tr('Прайс-лист клініки')" :options="listOptions" /></div>
          <div class="col-4"><q-input v-model="form.contactPerson" outlined dense :label="$tr('Контактна особа')" /></div>
          <div class="col-4"><q-input v-model="form.phone" outlined dense :label="$tr('Телефон')" /></div>
          <div class="col-4"><q-input v-model="form.email" outlined dense label="E-mail" /></div>
          <div class="col-12"><q-toggle v-model="form.isActive" :label="$tr('Активний')" color="positive" /></div>
          <div v-if="formError" class="col-12 text-negative">{{ formError }}</div>
        </q-card-section>
        <q-card-actions align="right" class="bg-grey-1"><q-btn flat :label="$tr('Скасувати')" v-close-popup /><q-btn color="primary" icon="save" :label="$tr('Зберегти')" :loading="saving" data-testid="clientSave" @click="save" /></q-card-actions>
      </q-card>
    </q-dialog>
  </div>
</template>

<script>
import { tr as _tr } from '@/i18n';
import apiMixin from '../../mixins/apiMixin';
import { formatDateTime, formatMoney, daysAgoIso, todayIso } from '../../utils/format';
import { http } from '../../services/http';
import { getOperationAccessLevel } from '../../services/securityService';

export default {
  name: 'ClientsPage',
  mixins: [apiMixin],
  data () {
    return {
      clients: [], priceLists: [], showArchive: false, formOpen: false, form: {}, formError: '', saving: false, noRightHint: _tr('Недоступно для вашого профілю'), current: null, orders: [], invoices: [], importResult: null, file: null, from: daysAgoIso(30), to: todayIso(),
      columns: [
        { name: 'date', label: _tr('Дата'), field: r => formatDateTime(r.orderDatetime), align: 'left' },
        { name: 'order', label: '№', field: 'orderNumber', align: 'left' },
        { name: 'patient', label: _tr('Пацієнт'), field: 'patientName', align: 'left' },
        { name: 'clinic', label: _tr('№ клініки'), field: r => r.clinicNumber || '—', align: 'left' },
        { name: 'status', label: _tr('Статус'), field: 'status', align: 'left' },
        { name: 'ready', label: _tr('Готово'), field: 'testsReady', align: 'left' },
        { name: 'sum', label: _tr('Клініці'), field: 'payerAmount', align: 'right', format: v => formatMoney(v) }
      ]
    };
  },
  computed: {
    rights () { return this.$store.state.context.rights; },
    canEdit () { return getOperationAccessLevel(this.rights, 'PayersEdit') > 0; },
    canDelete () { return getOperationAccessLevel(this.rights, 'PayerDelete') > 0; },
    visibleClients () { return this.clients.filter(c => this.showArchive || c.isActive !== false); },
    listOptions () { return this.priceLists.filter(l => l.isActive !== false).map(l => ({ value: l.id, label: l.name })); }
  },
  watch: { from () { this.loadOrders(); }, to () { this.loadOrders(); } },
  created () { this.load(); },
  methods: {
    async load () {
      const res = await this.callApi(() => http.get('/clients').then(r => r.data));
      if (res) {
        this.clients = res;
        const visible = res.filter(c => this.showArchive || c.isActive !== false);
        if (this.current) this.current = res.find(c => c.id === this.current.id) || null;
        if (!this.current && visible.length) this.select(visible[0]);
      }
      this.$api.priceLists().then(l => { this.priceLists = l; }).catch(() => {});
    },
    openForm (c) {
      this.formError = '';
      const d = v => (v ? String(v).slice(0, 10) : null);
      this.form = c ? { id: c.id, code: c.code, name: c.name, organizationName: c.organizationName, edrpou: c.edrpou, contractNumber: c.contractNumber, contractDate: d(c.contractDate), contractValidTo: d(c.contractValidTo), priceListId: c.priceListId || null, coveragePct: c.coveragePct, franchiseAmount: c.franchiseAmount, contactPerson: c.contactPerson, phone: c.phone, email: c.email, isActive: c.isActive !== false }
        : { id: null, code: '', name: '', isActive: true };
      this.formOpen = true;
    },
    async save () {
      const f = this.form;
      if (!f.code || !f.name) { this.formError = _tr('Вкажіть код і назву клініки'); return; }
      this.saving = true; this.formError = '';
      try {
        const body = { ...f }; const id = body.id; delete body.id;
        const res = await this.$api.saveClient(id, body);
        this.$q.notify({ type: 'positive', message: id ? _tr('Клініку оновлено') : _tr('Клініку додано') });
        this.formOpen = false; this.current = res && res.id ? { ...(this.current || {}), id: res.id } : this.current; this.load();
      } catch (e) { this.formError = e.userMessage || _tr('Помилка збереження'); } finally { this.saving = false; }
    },
    async restore (c) {
      const res = await this.callApi(() => this.$api.saveClient(c.id, { code: c.code, name: c.name, isActive: true, organizationName: c.organizationName, edrpou: c.edrpou, contractNumber: c.contractNumber, contractDate: c.contractDate, contractValidTo: c.contractValidTo, priceListId: c.priceListId, coveragePct: c.coveragePct, franchiseAmount: c.franchiseAmount, contactPerson: c.contactPerson, phone: c.phone, email: c.email }), { success: _tr('Клініку повернуто з архіву') });
      if (res !== undefined) this.load();
    },
    askRemove (c) {
      this.$q.dialog({ title: _tr('Прибрати клініку?'), message: _tr('«{0}»: якщо за нею є направлення чи рахунки, вона піде в архів; інакше буде вилучена остаточно.', [c.name]), cancel: _tr('Скасувати'), ok: _tr('Підтвердити') })
        .onOk(async () => {
          try { const res = await this.$api.deleteClient(c.id); this.$q.notify({ type: 'positive', message: res.message || _tr('Клініку вилучено') }); this.current = null; this.load(); } catch (e) { this.notifyError(e); }
        });
    },
    downloadSample () {
      const head = '\ufeffПрізвище;Ім’я;По батькові;Дата народження;Стать;Телефон;Номер у клініки;Лікар;Дослідження;Терміново';
      const row = _tr('Шевченко;Олена;Петрівна;15.03.1985;Ж;+380501234567;К-0001;Коваль І.М.;GLU,HGB;ні');
      const csv = head + '\r\n' + row + '\r\n';
      const a = document.createElement('a');
      a.href = URL.createObjectURL(new Blob([csv], { type: 'text/csv;charset=utf-8' }));
      a.download = _tr('зразок_реєстру_клініки.csv');
      a.click();
      setTimeout(() => URL.revokeObjectURL(a.href), 2000);
    },
    async select (c) { this.current = c; this.importResult = null; await this.loadOrders(); },
    async loadOrders () {
      if (!this.current) return;
      const [o, i] = await Promise.all([
        http.get(`/clients/${this.current.id}/orders`, { params: { from: this.from, to: this.to + 'T23:59:59' } }).then(r => r.data),
        http.get(`/payers/${this.current.id}/invoices`).then(r => r.data)
      ]);
      this.orders = o.items; this.invoices = i;
    },
    onFile (e) { this.file = e.target.files[0]; e.target.value = ''; if (this.file) this.importFile(true); },
    async importFile (dryRun) {
      const fd = new FormData(); fd.append('file', this.file);
      const res = await this.callApi(() => http.post(`/clients/${this.current.id}/registry`, fd, { params: { dryRun }, headers: { 'Content-Type': 'multipart/form-data' } }).then(r => r.data));
      if (res) { this.importResult = res; if (!dryRun) { this.load(); this.loadOrders(); } }
    },
    async act () {
      const res = await this.callApi(() => http.post(`/payers/${this.current.id}/invoices/period`, { from: this.from, to: this.to }).then(r => r.data), { success: _tr('Акт сформовано') });
      if (res) { this.$openApiFile(res.printUrl); this.load(); this.loadOrders(); }
    }
  }
};
</script>
