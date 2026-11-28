<template>
  <div data-guide-id="sendout-send-out-page" data-testid="sendOutPage">
    <page-header :title="$tr('Зовнішні лабораторії')" icon="fas fa-share-square" :subtitle="$tr('Тести, які виконують партнерські лабораторії: черга → реєстр → відправка → приймання → результати (ручний ввід, файл, PDF-бланк) → верифікація')" :breadcrumbs="[{ label: $tr('Зовнішні лабораторії') }]">
      <q-select data-guide-id="sendout-performer" v-model="performerId" dense outlined clearable emit-value map-options :options="performerOptions" :label="$tr('Лабораторія')" style="min-width: 260px" class="q-mr-sm" />
      <q-btn flat dense color="primary" icon="refresh" :label="$tr('Оновити')" :loading="loading" @click="loadAll" />
    </page-header>
    <api-error-banner v-if="apiError && !apiOffline" :message="apiError" @retry="loadAll" />

    <div class="medlink-card">
      <q-tabs v-model="tab" dense align="left" active-color="primary" indicator-color="primary" class="text-grey-8">
        <q-tab data-guide-id="sendout-tab-queue" name="queue" icon="playlist_add" :label="$tr('До відправки ({0})', [queue.length])" />
        <q-tab data-guide-id="sendout-tab-batches" name="batches" icon="local_shipping" :label="$tr('Реєстри ({0})', [openBatches])" />
        <q-tab data-guide-id="sendout-tab-performers" name="performers" icon="apartment" :label="$tr('Лабораторії ({0})', [performers.length])" />
      </q-tabs>
      <q-separator />

      <!-- Черга -->
      <div v-show="tab === 'queue'" class="q-pa-sm">
        <div class="row items-center q-gutter-sm q-mb-sm">
          <q-btn unelevated color="primary" icon="post_add" :label="$tr('Сформувати реєстр')" :disable="!canCreateBatch" data-testid="createBatch" @click="createBatch" />
          <span v-if="selected.length && !sameLab" class="text-negative text-caption">{{ $tr('Оберіть тести однієї лабораторії') }}</span>
          <span v-else-if="selected.some(r => !r.sampleReady)" class="text-negative text-caption">{{ $tr('Є проби, ще не прийняті в лабораторії') }}</span>
          <span v-else class="text-grey-7 text-caption">{{ $tr('Тести потрапляють у чергу за маршрутом довідника або після ручного перенаправлення в картці замовлення') }}</span>
        </div>
        <q-table data-guide-id="sendout-queue-table" :data="queue" :columns="queueColumns" row-key="orderTestId" dense flat selection="multiple" :selected.sync="selected" :pagination="{ rowsPerPage: 30 }" :no-data-label="$tr('Черга порожня')">
          <template v-slot:body-cell-order="props">
            <q-td :props="props"><router-link :to="{ name: 'lab-order-card', params: { id: props.row.orderId } }" class="text-primary">{{ props.row.orderNumber }}</router-link> <q-badge v-if="props.row.isCito" color="deep-orange-6" label="CITO" /></q-td>
          </template>
          <template v-slot:body-cell-sample="props">
            <q-td :props="props"><span class="mono">{{ props.row.barcode || '—' }}</span> <q-icon :name="props.row.sampleReady ? 'check_circle' : 'hourglass_empty'" :color="props.row.sampleReady ? 'positive' : 'grey-6'"><q-tooltip>{{ props.row.sampleReady ? $tr('Проба в лабораторії') : $tr('Проба ще не прийнята') }}</q-tooltip></q-icon></q-td>
          </template>
        </q-table>
      </div>

      <!-- Реєстри -->
      <div v-show="tab === 'batches'" class="q-pa-sm">
        <q-list separator>
          <q-expansion-item data-guide-id="sendout-expansion-batches" v-for="b in batches" :key="b.id" group="batches" :data-testid="`batch-${b.number}`" @show="current = b.id">
            <template v-slot:header>
              <q-item-section avatar><q-icon name="local_shipping" :color="b.itemsOverdue ? 'negative' : 'primary'" /></q-item-section>
              <q-item-section>
                <q-item-label><b class="mono">{{ b.number }}</b> · {{ b.performerName }} <span v-if="b.externalBatchNumber" class="text-grey-7">· № {{ b.externalBatchNumber }}</span></q-item-label>
                <q-item-label caption>{{ $tr('{0} · позицій {1}, отримано {2}', [fmt(b.createdAt), b.itemsTotal, b.itemsResulted]) }}<span v-if="b.itemsOverdue" class="text-negative"> {{ $tr('· прострочено {0}', [b.itemsOverdue]) }}</span></q-item-label>
              </q-item-section>
              <q-item-section side><q-badge :color="statusColor(b.status)" :label="statusLabel(b.status)" /></q-item-section>
            </template>
            <div class="q-pa-sm bg-grey-1">
              <div class="row q-gutter-sm q-mb-sm">
                <q-btn data-guide-id="sendout-dispatch" v-if="b.status === 'CREATED'" dense unelevated color="primary" icon="send" :label="$tr('Відправити')" @click="dispatch(b)" />
                <q-btn v-if="b.status === 'CREATED'" dense flat color="negative" icon="cancel" :label="$tr('Скасувати')" @click="cancelBatch(b)" />
                <q-btn data-guide-id="sendout-accept" v-if="b.status === 'DISPATCHED'" dense unelevated color="teal-6" icon="how_to_reg" :label="$tr('Прийнято лабораторією')" @click="accept(b)" />
                <q-btn data-guide-id="sendout-import" v-if="['DISPATCHED', 'ACCEPTED', 'PARTIAL'].includes(b.status)" dense outline color="primary" icon="upload_file" :label="$tr('Імпорт файлу результатів')" @click="pickImport(b)" />
                <q-btn data-guide-id="sendout-print" dense flat color="grey-8" icon="print" :label="$tr('Друк реєстру')" @click="printBatch(b)" />
              </div>
              <q-markup-table dense flat bordered>
                <thead><tr><th class="text-left">{{ $tr('Замовлення') }}</th><th class="text-left">{{ $tr('Пацієнт') }}</th><th class="text-left">{{ $tr('Проба') }}</th><th class="text-left">{{ $tr('Тест') }}</th><th class="text-left">{{ $tr('Код у лабораторії') }}</th><th class="text-left">{{ $tr('№ у лабораторії') }}</th><th class="text-left">{{ $tr('Термін') }}</th><th class="text-left">{{ $tr('Результат') }}</th><th class="text-left">{{ $tr('Статус') }}</th><th></th></tr></thead>
                <tbody>
                  <tr v-for="i in b.items" :key="i.id" :class="i.isOverdue ? 'bg-red-1' : ''">
                    <td><router-link :to="{ name: 'lab-order-card', params: { id: i.orderId } }" class="text-primary">{{ i.orderNumber }}</router-link></td>
                    <td>{{ i.patientName }}</td>
                    <td class="mono">{{ i.barcode }}</td>
                    <td><b>{{ i.testCode }}</b> <span class="text-grey-7">{{ i.testName }}</span></td>
                    <td>{{ i.externalCode || '—' }}</td>
                    <td>{{ i.externalOrderNumber || '—' }}</td>
                    <td>{{ fmt(i.dueAt) }}</td>
                    <td>{{ resultText(i) }}</td>
                    <td><q-badge :color="itemColor(i.status)" :label="itemLabel(i.status)" /><div v-if="i.rejectReason" class="text-caption text-negative">{{ i.rejectReason }}</div></td>
                    <td class="text-right no-wrap">
                      <q-btn data-guide-id="sendout-item-result" v-if="['SENT', 'ACCEPTED'].includes(i.status)" flat dense round size="sm" icon="edit_note" color="primary" @click="openResult(b, i)"><q-tooltip>{{ $tr('Внести результат') }}</q-tooltip></q-btn>
                      <q-btn data-guide-id="sendout-item-reject" v-if="['SENT', 'ACCEPTED'].includes(i.status)" flat dense round size="sm" icon="report" color="negative" @click="rejectItem(i)"><q-tooltip>{{ $tr('Відмова лабораторії') }}</q-tooltip></q-btn>
                      <q-btn data-guide-id="sendout-item-pdf" flat dense round size="sm" icon="attach_file" color="grey-8" @click="pickPdf(b, i)"><q-tooltip>{{ $tr('Завантажити PDF-бланк') }}</q-tooltip></q-btn>
                    </td>
                  </tr>
                </tbody>
              </q-markup-table>
            </div>
          </q-expansion-item>
        </q-list>
        <loading-block v-if="loading && !batches.length" />
        <empty-state v-else-if="!batches.length" :title="$tr('Реєстрів немає')" :hint="$tr('Сформуйте реєстр на вкладці «До відправки»')" icon="local_shipping" />
      </div>

      <!-- Лабораторії -->
      <div v-show="tab === 'performers'" class="q-pa-sm">
        <q-list separator>
          <q-expansion-item data-guide-id="sendout-performer-item" v-for="p in performers" :key="p.id" group="perf">
            <template v-slot:header>
              <q-item-section avatar><q-icon :name="p.kind === 'INTERNAL' ? 'home' : 'apartment'" :color="p.kind === 'INTERNAL' ? 'positive' : 'primary'" /></q-item-section>
              <q-item-section>
                <q-item-label><b>{{ p.name }}</b> <span class="text-grey-7">({{ p.code }})</span></q-item-label>
                <q-item-label caption>{{ $tr('{0} · обмін: {1} · TAT {2} год', [p.kind === 'INTERNAL' ? $tr('Власна лабораторія') : $tr('Зовнішня лабораторія'), modeLabel(p.exchangeMode), p.defaultTatHours]) }}<span v-if="p.contractNumber"> {{ $tr('· договір {0}', [p.contractNumber]) }}</span></q-item-label>
              </q-item-section>
              <q-item-section side><q-badge v-if="p.medlinkProvider" color="purple-6" :label="$tr('інтеграція MedLink: {0}', [p.medlinkProvider])" /></q-item-section>
            </template>
            <div class="q-pa-sm bg-grey-1">
              <div v-if="p.reportNote" class="text-caption q-mb-sm"><q-icon name="info" /> {{ $tr('На бланку: {0}', [p.reportNote]) }}</div>
              <q-markup-table v-if="p.tests.length" dense flat bordered>
                <thead><tr><th class="text-left">{{ $tr('Показник') }}</th><th class="text-left">{{ $tr('Код / назва в прайсі') }}</th><th class="text-right">{{ $tr('Вартість') }}</th><th class="text-right">{{ $tr('TAT, год') }}</th><th class="text-left">{{ $tr('Маршрут') }}</th><th class="text-left">{{ $tr('Вимоги до зразка') }}</th></tr></thead>
                <tbody>
                  <tr v-for="t in p.tests" :key="t.id">
                    <td><b>{{ t.testCode }}</b> {{ t.testName }}</td>
                    <td>{{ t.externalCode }} {{ t.externalName }}</td>
                    <td class="text-right">{{ t.cost | money }}</td>
                    <td class="text-right">{{ t.tatHours || p.defaultTatHours }}</td>
                    <td><q-badge :color="t.isDefaultRoute ? 'primary' : 'grey-5'" :label="t.isDefaultRoute ? $tr('за замовчуванням') : $tr('вручну')" /></td>
                    <td class="text-caption">{{ t.specimenRequirements }}</td>
                  </tr>
                </tbody>
              </q-markup-table>
              <div v-else class="text-caption text-grey-7">{{ p.medlinkProvider ? $tr('Направлення оформлюються в МІС MedLink; ЛІС лише фіксує виконавця.') : $tr('Прайс не заповнено') }}</div>
            </div>
          </q-expansion-item>
        </q-list>
      </div>
    </div>

    <!-- Результат зовнішньої лабораторії -->
    <q-dialog v-model="resultOpen">
      <q-card style="width: 460px">
        <q-card-section class="text-subtitle1 text-weight-bold">{{ $tr('Результат: {0} · {1}', [resultItem && resultItem.testCode, resultItem && resultItem.patientName]) }}</q-card-section>
        <q-card-section class="q-gutter-sm">
          <q-input v-model="resultForm.value" outlined dense :label="$tr('Значення *')" autofocus data-testid="extValue" />
          <q-input v-model="resultForm.unit" outlined dense :label="$tr('Одиниці (як у бланку)')" />
          <q-input data-guide-id="sendout-ext-ref" v-model="resultForm.referenceText" outlined dense :label="$tr('Референс зовнішньої лабораторії')" :hint="$tr('Використовується, якщо в ЛІС немає норм для показника')" />
          <q-input data-guide-id="sendout-ext-num" v-model="resultForm.externalReference" outlined dense :label="$tr('№ бланка / замовлення в лабораторії')" />
          <q-input v-model="resultForm.comment" outlined dense autogrow :label="$tr('Коментар')" />
          <div class="text-caption text-grey-7"><q-icon name="info" /> {{ $tr('Результат зовнішньої лабораторії не автоверифікується — його переглядає й верифікує лікар-лаборант.') }}</div>
        </q-card-section>
        <q-card-actions align="right">
          <q-btn flat :label="$tr('Скасувати')" v-close-popup />
          <q-btn data-guide-id="sendout-ext-save" unelevated color="primary" :label="$tr('Зберегти')" :disable="!resultForm.value" @click="saveResult" />
        </q-card-actions>
      </q-card>
    </q-dialog>

    <input ref="importFile" type="file" accept=".csv,.xlsx,.xml" style="display:none" @change="doImport">
    <input ref="pdfFile" type="file" accept=".pdf,image/*" style="display:none" @change="doPdf">
  </div>
</template>

<script>
import { tr as _tr } from '@/i18n';
import apiMixin from '../../mixins/apiMixin';
import { formatDateTime, parseDecimal } from '../../utils/format';

const SO_STATUS = { CREATED: [_tr('Сформовано'), 'grey-7'], DISPATCHED: [_tr('Відправлено'), 'primary'], ACCEPTED: [_tr('Прийнято лабораторією'), 'teal-6'], PARTIAL: [_tr('Частково отримано'), 'orange-7'], COMPLETED: [_tr('Завершено'), 'positive'], CANCELLED: [_tr('Скасовано'), 'grey-5'] };
const ITEM_STATUS = { QUEUED: [_tr('У реєстрі'), 'grey-7'], SENT: [_tr('Відправлено'), 'primary'], ACCEPTED: [_tr('Прийнято'), 'teal-6'], RESULTED: [_tr('Результат'), 'positive'], REJECTED: [_tr('Відмова'), 'negative'], RECALLED: [_tr('Відкликано'), 'grey-5'] };

export default {
  name: 'SendOutPage',
  mixins: [apiMixin],
  data () {
    return {
      tab: 'queue', performerId: null, performers: [], queue: [], batches: [], selected: [], current: null,
      resultOpen: false, resultItem: null, resultForm: {}, importBatch: null, pdfTarget: null,
      queueColumns: [
        { name: 'order', label: _tr('№ замовлення'), field: 'orderNumber', align: 'left', sortable: true },
        { name: 'patient', label: _tr('Пацієнт'), field: 'patientName', align: 'left' },
        { name: 'test', label: _tr('Тест'), field: r => `${r.testCode} — ${r.testName}`, align: 'left' },
        { name: 'performer', label: _tr('Лабораторія'), field: 'performerName', align: 'left' },
        { name: 'ext', label: _tr('Код у прайсі'), field: r => r.externalCode || '—', align: 'left' },
        { name: 'sample', label: _tr('Проба'), field: 'barcode', align: 'left' },
        { name: 'req', label: _tr('Вимоги до зразка'), field: r => r.specimenRequirements || '', align: 'left', classes: 'text-caption' },
        { name: 'tat', label: _tr('TAT, год'), field: 'tatHours', align: 'right' }
      ]
    };
  },
  computed: {
    performerOptions () { return this.performers.filter(p => p.kind === 'EXTERNAL').map(p => ({ value: p.id, label: p.name })); },
    sameLab () { return new Set(this.selected.map(r => r.performerId)).size === 1; },
    canCreateBatch () { return this.selected.length > 0 && this.sameLab && this.selected.every(r => r.sampleReady); },
    openBatches () { return this.batches.filter(b => !['COMPLETED', 'CANCELLED'].includes(b.status)).length; }
  },
  watch: { performerId () { this.loadAll(); } },
  created () { this.loadAll(); },
  methods: {
    fmt: formatDateTime,
    statusLabel (s) { return (SO_STATUS[s] || [s])[0]; },
    statusColor (s) { return (SO_STATUS[s] || [s, 'grey'])[1]; },
    itemLabel (s) { return (ITEM_STATUS[s] || [s])[0]; },
    itemColor (s) { return (ITEM_STATUS[s] || [s, 'grey'])[1]; },
    modeLabel (m) { return { MANUAL: _tr('ручний'), FILE: _tr('файл результатів'), API: _tr('електронний') }[m] || m; },
    resultText (i) { if (!i.result) return '—'; const v = i.result.numericValue != null ? i.result.numericValue : i.result.stringValue; return `${v} ${i.result.unit || ''}`.trim(); },
    async loadAll () {
      await this.callApi(async () => {
        const [p, q, b] = await Promise.all([this.$api.performers(), this.$api.sendOutQueue(this.performerId), this.$api.sendOuts(null, this.performerId)]);
        this.performers = p; this.queue = q; this.batches = b; this.selected = [];
      }, { silent: false });
    },
    async createBatch () {
      const so = await this.callApi(() => this.$api.createSendOut({ performerId: this.selected[0].performerId, orderTestIds: this.selected.map(r => r.orderTestId) }), { success: _tr('Реєстр сформовано') });
      if (so) { this.tab = 'batches'; await this.loadAll(); }
    },
    async dispatch (b) {
      this.$q.dialog({ title: _tr('Відправка {0}', [b.number]), message: _tr('Температура при відправці, °C (необов’язково)'), prompt: { model: '', type: 'text' }, cancel: true })
        .onOk(async t => { await this.callApi(() => this.$api.dispatchSendOut(b.id, { temperature: parseDecimal(t) }), { success: _tr('Відправлено') }); this.loadAll(); });
    },
    accept (b) {
      this.$q.dialog({ title: _tr('Приймання {0}', [b.number]), message: _tr('Номер замовлення / накладної в зовнішній лабораторії'), prompt: { model: b.externalBatchNumber || '', type: 'text' }, cancel: true })
        .onOk(async n => { await this.callApi(() => this.$api.acceptSendOut(b.id, { externalBatchNumber: n || null }), { success: _tr('Приймання підтверджено') }); this.loadAll(); });
    },
    cancelBatch (b) {
      this.$q.dialog({ title: _tr('Скасувати {0}?', [b.number]), prompt: { model: '', type: 'text', label: _tr('Причина') }, cancel: true })
        .onOk(async r => { await this.callApi(() => this.$api.cancelSendOut(b.id, r), { success: _tr('Реєстр скасовано') }); this.loadAll(); });
    },
    rejectItem (i) {
      this.$q.dialog({ title: _tr('Відмова лабораторії: {0}', [i.testCode]), prompt: { model: '', type: 'text', label: _tr('Причина (гемоліз, недостатній об’єм…)') }, cancel: true })
        .onOk(async r => { if (!r) return; await this.callApi(() => this.$api.sendOutRejectItem(i.id, r, true), { success: _tr('Тест повернуто в чергу') }); this.loadAll(); });
    },
    openResult (b, i) { this.resultItem = i; this.resultForm = { value: '', unit: '', referenceText: '', externalReference: i.externalOrderNumber || '', comment: '' }; this.resultOpen = true; },
    async saveResult () {
      const f = this.resultForm; const num = parseDecimal(f.value);
      const body = { numericValue: num, stringValue: num == null ? f.value : null, unit: f.unit || null, referenceText: f.referenceText || null, externalReference: f.externalReference || null, comment: f.comment || null };
      const r = await this.callApi(() => this.$api.sendOutResult(this.resultItem.id, body), { success: _tr('Результат збережено — очікує верифікації') });
      if (r) { this.resultOpen = false; this.loadAll(); }
    },
    pickImport (b) { this.importBatch = b; this.$refs.importFile.value = ''; this.$refs.importFile.click(); },
    async doImport (e) {
      const file = e.target.files[0]; if (!file) return;
      const fd = () => { const f = new FormData(); f.append('file', file); return f; };
      const dry = await this.callApi(() => this.$api.sendOutImport(this.importBatch.id, fd(), true));
      if (!dry) return;
      this.$q.dialog({ title: _tr('Імпорт результатів'), message: _tr('Рядків: {0}, зіставлено: {1}, помилок: {2}. Застосувати?', [dry.total, dry.matched, dry.errors]), cancel: true })
        .onOk(async () => { const res = await this.callApi(() => this.$api.sendOutImport(this.importBatch.id, fd(), false)); if (res) { this.$q.notify({ type: 'positive', message: _tr('Застосовано: {0}', [res.applied]) }); this.loadAll(); } });
    },
    pickPdf (b, i) { this.pdfTarget = { batch: b, item: i }; this.$refs.pdfFile.value = ''; this.$refs.pdfFile.click(); },
    async doPdf (e) {
      const file = e.target.files[0]; if (!file) return;
      const f = new FormData(); f.append('file', file);
      await this.callApi(() => this.$api.uploadAttachment(this.pdfTarget.item.orderId, f, this.pdfTarget.batch.id), { success: _tr('Бланк завантажено до замовлення') });
    },
    printBatch (b) {
      const rows = b.items.map((i, n) => `<tr><td>${n + 1}</td><td>${i.orderNumber}</td><td>${i.patientName || ''}</td><td>${i.barcode || ''}</td><td>${i.externalCode || ''}</td><td>${i.testCode} ${i.testName}</td></tr>`).join('');
      const w = window.open('', '_blank');
      if (!w) return;
      w.document.write(_tr('<html><head><meta charset="utf-8"><title>{0}</title><style>body{font-family:sans-serif;font-size:12px}table{border-collapse:collapse;width:100%}td,th{border:1px solid #999;padding:4px}</style></head><body><h3>Реєстр відправки {1}</h3><p>Виконавець: <b>{2}</b> · сформовано {3}{4}</p><table><tr><th>№</th><th>Замовлення</th><th>Пацієнт</th><th>Штрихкод</th><th>Код</th><th>Дослідження</th></tr>{5}</table><p>Передав: __________________ &nbsp;&nbsp; Прийняв: __________________</p></body></html>', [b.number, b.number, b.performerName, this.fmt(b.createdAt), b.dispatchedAt ? ' · відправлено ' + this.fmt(b.dispatchedAt) : '', rows]));
      w.document.close(); w.print();
    }
  }
};
</script>
