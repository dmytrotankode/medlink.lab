<template>
  <div data-testid="discountsTab">
    <div class="medlink-card">
      <div class="row items-center q-pa-sm">
        <div class="section-title">{{ $tr('Знижки й промокоди') }}</div>
        <q-toggle v-model="showArchive" dense class="q-ml-md" :label="$tr('Показувати архівні')" color="primary" @input="load" />
        <q-space />
        <q-btn data-guide-id="finance-discount-add" unelevated dense color="primary" icon="add" :label="$tr('Додати знижку')" data-testid="discountCreate" @click="open(null)" />
      </div>
      <q-table data-guide-id="finance-discounts" :data="rows" :columns="columns" row-key="id" dense flat :loading="loading" :pagination="{ rowsPerPage: 25 }" :no-data-label="$tr('Знижок ще немає')">
        <template v-slot:body-cell-name="props"><q-td :props="props">{{ props.row.name }} <q-badge v-if="!props.row.isActive" color="grey-6" :label="$tr('архів')" class="q-ml-xs" /> <q-badge v-else-if="!props.row.validNow" color="orange-7" :label="$tr('не діє')" class="q-ml-xs" /></q-td></template>
        <template v-slot:body-cell-actions="props">
          <q-td :props="props" class="text-right no-wrap">
            <q-btn flat dense round size="sm" icon="edit" color="primary" :data-testid="`discountEdit-${props.row.code}`" @click="open(props.row)"><q-tooltip>{{ $tr('Редагувати') }}</q-tooltip></q-btn>
            <q-btn v-if="props.row.isActive" flat dense round size="sm" icon="archive" color="grey-7" @click="archive(props.row)"><q-tooltip>{{ $tr('В архів') }}</q-tooltip></q-btn>
          </q-td>
        </template>
      </q-table>
    </div>

    <q-dialog v-model="formOpen" persistent>
      <q-card style="min-width: 560px; max-width: 96vw" data-testid="discountForm">
        <q-card-section class="text-h6">{{ form.id ? $tr('Знижка') : $tr('Нова знижка') }}</q-card-section>
        <q-card-section class="row q-col-gutter-sm">
          <div class="col-4"><q-input data-guide-id="finance-discount-dlg-code" v-model="form.code" outlined dense :label="$tr('Код *')" data-testid="df-code" /></div>
          <div class="col-8"><q-input data-guide-id="finance-discount-dlg-name" v-model="form.name" outlined dense :label="$tr('Назва *')" data-testid="df-name" /></div>
          <div class="col-6"><q-select data-guide-id="finance-discount-dlg-kind" v-model="form.kind" outlined dense emit-value map-options :label="$tr('Вид *')" :options="kindOptions" /></div>
          <div class="col-6"><q-input data-guide-id="finance-discount-dlg-percent" v-model.number="form.percent" outlined dense type="number" min="0" max="100" suffix="%" :label="$tr('Знижка *')" data-testid="df-percent" /></div>
          <div v-if="form.kind === 'PROMOCODE'" class="col-6"><q-input v-model="form.promoCode" outlined dense :label="$tr('Промокод *')" data-testid="df-promo" /></div>
          <div v-if="form.kind === 'PROMOCODE'" class="col-6"><q-input v-model.number="form.maxUses" outlined dense type="number" min="1" :label="$tr('Ліміт використань')" :hint="$tr('Порожньо — без обмеження')" /></div>
          <div class="col-6"><q-input v-model="form.validFrom" outlined dense type="date" :label="$tr('Діє з')" /></div>
          <div class="col-6"><q-input v-model="form.validTo" outlined dense type="date" :label="$tr('Діє до')" /></div>
          <div v-if="form.kind === 'SOCIAL'" class="col-12"><q-toggle v-model="form.requiresDocument" :label="$tr('Вимагати номер підтвердного документа')" color="positive" /></div>
          <div class="col-12"><q-input v-model="form.note" outlined dense :label="$tr('Примітка')" /></div>
          <div v-if="formError" class="col-12 text-negative" data-testid="discountFormError">{{ formError }}</div>
        </q-card-section>
        <q-card-actions align="right">
          <q-btn flat :label="$tr('Скасувати')" v-close-popup />
          <q-btn data-guide-id="finance-discount-dlg-save" unelevated color="primary" icon="save" :label="$tr('Зберегти')" :loading="saving" data-testid="discountSave" @click="save" />
        </q-card-actions>
      </q-card>
    </q-dialog>
  </div>
</template>

<script>
import { tr as _tr } from '@/i18n';
import apiMixin from '../../../mixins/apiMixin';
import { formatDate } from '../../../utils/format';

const KINDS = { SOCIAL: _tr('Соціальна категорія'), PROMO: _tr('Акція'), PROMOCODE: _tr('Промокод') };
const day = v => (v ? String(v).slice(0, 10) : null);

export default {
  name: 'DiscountsTab',
  mixins: [apiMixin],
  data () {
    return {
      rows: [], showArchive: false, formOpen: false, form: {}, formError: '', saving: false,
      kindOptions: Object.entries(KINDS).map(([value, label]) => ({ value, label })),
      columns: [
        { name: 'code', label: _tr('Код'), field: 'code', align: 'left', sortable: true },
        { name: 'name', label: _tr('Назва'), field: 'name', align: 'left' },
        { name: 'kind', label: _tr('Вид'), field: r => KINDS[r.kind] || r.kind, align: 'left' },
        { name: 'percent', label: _tr('Знижка, %'), field: 'percent', align: 'right' },
        { name: 'promo', label: _tr('Промокод'), field: r => r.promoCode || '—', align: 'left' },
        { name: 'period', label: _tr('Період'), field: r => (r.validFrom || r.validTo) ? `${r.validFrom ? formatDate(r.validFrom) : '…'} — ${r.validTo ? formatDate(r.validTo) : '…'}` : _tr('безстроково'), align: 'left' },
        { name: 'uses', label: _tr('Використань'), field: r => r.maxUses == null ? String(r.usedCount) : _tr('{0} з {1}', [r.usedCount, r.maxUses]), align: 'right' },
        { name: 'actions', label: '', align: 'right' }
      ]
    };
  },
  created () { this.load(); },
  methods: {
    async load () { const r = await this.callApi(() => this.$api.discounts(this.showArchive)); if (r !== undefined) this.rows = this.asList(r); },
    open (row) {
      this.formError = '';
      this.form = row ? { ...row, validFrom: day(row.validFrom), validTo: day(row.validTo) } : { id: null, code: '', name: '', kind: 'PROMO', percent: 10, promoCode: '', validFrom: null, validTo: null, maxUses: null, requiresDocument: false, isActive: true, note: '' };
      this.formOpen = true;
    },
    async save () {
      const f = this.form;
      if (!f.code || !f.name) { this.formError = _tr('Вкажіть код і назву знижки'); return; }
      this.saving = true; this.formError = '';
      try {
        const body = { code: f.code, name: f.name, kind: f.kind, percent: f.percent, promoCode: f.promoCode || null, validFrom: f.validFrom || null, validTo: f.validTo || null, maxUses: f.maxUses || null, requiresDocument: !!f.requiresDocument, isActive: f.isActive !== false, note: f.note || null };
        await this.$api.saveDiscount(f.id, body);
        this.$q.notify({ type: 'positive', message: f.id ? _tr('Знижку оновлено') : _tr('Знижку створено') });
        this.formOpen = false; this.load();
      } catch (e) { this.formError = e.userMessage || _tr('Помилка збереження'); } finally { this.saving = false; }
    },
    async archive (row) {
      const r = await this.callApi(() => this.$api.deleteDiscount(row.id), { success: _tr('Знижку переведено в архів'), loading: false });
      if (r !== undefined) this.load();
    }
  }
};
</script>
