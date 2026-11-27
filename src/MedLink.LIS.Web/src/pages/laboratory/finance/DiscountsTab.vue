<template>
  <div data-testid="discountsTab">
    <div class="medlink-card">
      <div class="row items-center q-pa-sm">
        <div class="section-title">Знижки й промокоди</div>
        <q-toggle v-model="showArchive" dense class="q-ml-md" label="Показувати архівні" color="primary" @input="load" />
        <q-space />
        <q-btn data-guide-id="finance-discount-add" unelevated dense color="primary" icon="add" label="Додати знижку" data-testid="discountCreate" @click="open(null)" />
      </div>
      <q-table data-guide-id="finance-discounts" :data="rows" :columns="columns" row-key="id" dense flat :loading="loading" :pagination="{ rowsPerPage: 25 }" no-data-label="Знижок ще немає">
        <template v-slot:body-cell-name="props"><q-td :props="props">{{ props.row.name }} <q-badge v-if="!props.row.isActive" color="grey-6" label="архів" class="q-ml-xs" /> <q-badge v-else-if="!props.row.validNow" color="orange-7" label="не діє" class="q-ml-xs" /></q-td></template>
        <template v-slot:body-cell-actions="props">
          <q-td :props="props" class="text-right no-wrap">
            <q-btn flat dense round size="sm" icon="edit" color="primary" :data-testid="`discountEdit-${props.row.code}`" @click="open(props.row)"><q-tooltip>Редагувати</q-tooltip></q-btn>
            <q-btn v-if="props.row.isActive" flat dense round size="sm" icon="archive" color="grey-7" @click="archive(props.row)"><q-tooltip>В архів</q-tooltip></q-btn>
          </q-td>
        </template>
      </q-table>
    </div>

    <q-dialog v-model="formOpen" persistent>
      <q-card style="min-width: 560px; max-width: 96vw" data-testid="discountForm">
        <q-card-section class="text-h6">{{ form.id ? 'Знижка' : 'Нова знижка' }}</q-card-section>
        <q-card-section class="row q-col-gutter-sm">
          <div class="col-4"><q-input data-guide-id="finance-discount-dlg-code" v-model="form.code" outlined dense label="Код *" data-testid="df-code" /></div>
          <div class="col-8"><q-input data-guide-id="finance-discount-dlg-name" v-model="form.name" outlined dense label="Назва *" data-testid="df-name" /></div>
          <div class="col-6"><q-select data-guide-id="finance-discount-dlg-kind" v-model="form.kind" outlined dense emit-value map-options label="Вид *" :options="kindOptions" /></div>
          <div class="col-6"><q-input data-guide-id="finance-discount-dlg-percent" v-model.number="form.percent" outlined dense type="number" min="0" max="100" suffix="%" label="Знижка *" data-testid="df-percent" /></div>
          <div v-if="form.kind === 'PROMOCODE'" class="col-6"><q-input v-model="form.promoCode" outlined dense label="Промокод *" data-testid="df-promo" /></div>
          <div v-if="form.kind === 'PROMOCODE'" class="col-6"><q-input v-model.number="form.maxUses" outlined dense type="number" min="1" label="Ліміт використань" hint="Порожньо — без обмеження" /></div>
          <div class="col-6"><q-input v-model="form.validFrom" outlined dense type="date" label="Діє з" /></div>
          <div class="col-6"><q-input v-model="form.validTo" outlined dense type="date" label="Діє до" /></div>
          <div v-if="form.kind === 'SOCIAL'" class="col-12"><q-toggle v-model="form.requiresDocument" label="Вимагати номер підтвердного документа" color="positive" /></div>
          <div class="col-12"><q-input v-model="form.note" outlined dense label="Примітка" /></div>
          <div v-if="formError" class="col-12 text-negative" data-testid="discountFormError">{{ formError }}</div>
        </q-card-section>
        <q-card-actions align="right">
          <q-btn flat label="Скасувати" v-close-popup />
          <q-btn data-guide-id="finance-discount-dlg-save" unelevated color="primary" icon="save" label="Зберегти" :loading="saving" data-testid="discountSave" @click="save" />
        </q-card-actions>
      </q-card>
    </q-dialog>
  </div>
</template>

<script>
import apiMixin from '../../../mixins/apiMixin';
import { formatDate } from '../../../utils/format';

const KINDS = { SOCIAL: 'Соціальна категорія', PROMO: 'Акція', PROMOCODE: 'Промокод' };
const day = v => (v ? String(v).slice(0, 10) : null);

export default {
  name: 'DiscountsTab',
  mixins: [apiMixin],
  data () {
    return {
      rows: [], showArchive: false, formOpen: false, form: {}, formError: '', saving: false,
      kindOptions: Object.entries(KINDS).map(([value, label]) => ({ value, label })),
      columns: [
        { name: 'code', label: 'Код', field: 'code', align: 'left', sortable: true },
        { name: 'name', label: 'Назва', field: 'name', align: 'left' },
        { name: 'kind', label: 'Вид', field: r => KINDS[r.kind] || r.kind, align: 'left' },
        { name: 'percent', label: 'Знижка, %', field: 'percent', align: 'right' },
        { name: 'promo', label: 'Промокод', field: r => r.promoCode || '—', align: 'left' },
        { name: 'period', label: 'Період', field: r => (r.validFrom || r.validTo) ? `${r.validFrom ? formatDate(r.validFrom) : '…'} — ${r.validTo ? formatDate(r.validTo) : '…'}` : 'безстроково', align: 'left' },
        { name: 'uses', label: 'Використань', field: r => r.maxUses == null ? String(r.usedCount) : `${r.usedCount} з ${r.maxUses}`, align: 'right' },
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
      if (!f.code || !f.name) { this.formError = 'Вкажіть код і назву знижки'; return; }
      this.saving = true; this.formError = '';
      try {
        const body = { code: f.code, name: f.name, kind: f.kind, percent: f.percent, promoCode: f.promoCode || null, validFrom: f.validFrom || null, validTo: f.validTo || null, maxUses: f.maxUses || null, requiresDocument: !!f.requiresDocument, isActive: f.isActive !== false, note: f.note || null };
        await this.$api.saveDiscount(f.id, body);
        this.$q.notify({ type: 'positive', message: f.id ? 'Знижку оновлено' : 'Знижку створено' });
        this.formOpen = false; this.load();
      } catch (e) { this.formError = e.userMessage || 'Помилка збереження'; } finally { this.saving = false; }
    },
    async archive (row) {
      const r = await this.callApi(() => this.$api.deleteDiscount(row.id), { success: 'Знижку переведено в архів', loading: false });
      if (r !== undefined) this.load();
    }
  }
};
</script>
