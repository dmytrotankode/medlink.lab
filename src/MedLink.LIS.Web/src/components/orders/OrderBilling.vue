<template>
  <div class="medlink-card q-mb-md" data-testid="orderBilling">
    <div class="medlink-card__title">
      <span><q-icon name="payments" class="q-mr-xs" />Оплата</span>
      <span v-if="b" class="text-caption">
        <q-badge :color="b.payerKind === 'PATIENT' ? 'grey-7' : b.payerKind === 'NSZU' ? 'teal-6' : 'purple-5'" :label="b.payerName" />
        <span v-if="b.insurancePolicyNumber" class="q-ml-xs">поліс {{ b.insurancePolicyNumber }}</span>
        <span v-if="b.authorizationNumber" class="q-ml-xs">ГЛ {{ b.authorizationNumber }}</span>
      </span>
    </div>
    <div v-if="b" class="q-pa-sm">
      <q-markup-table dense flat bordered>
        <thead><tr><th class="text-left">Послуга</th><th class="text-right">Вартість</th><th class="text-right">Платник</th><th class="text-right">Пацієнт</th><th></th></tr></thead>
        <tbody>
          <tr v-for="c in b.charges" :key="c.id">
            <td><b>{{ c.code }}</b> {{ c.name }}
              <q-badge v-if="c.isPackage" color="primary" label="пакет" class="q-ml-xs" />
              <q-badge v-if="c.isNotCovered" color="deep-orange-5" label="не покривається" class="q-ml-xs" />
              <q-badge v-if="c.isPatientChoice" color="grey-6" label="сплачує сам" class="q-ml-xs" />
            </td>
            <td class="text-right">{{ c.amount | money }}</td>
            <td class="text-right">{{ c.payerAmount | money }}</td>
            <td class="text-right">{{ c.patientAmount | money }}</td>
            <td class="text-right">
              <q-btn data-guide-id="orders-choice" v-if="canChoice && b.payerKind !== 'PATIENT' && !c.isPackage && !c.isNotCovered" flat dense round size="sm" :icon="c.isPatientChoice ? 'undo' : 'person'" @click="toggleChoice(c)">
                <q-tooltip>{{ c.isPatientChoice ? 'Повернути на платника' : 'Пацієнт сплачує сам' }}</q-tooltip>
              </q-btn>
            </td>
          </tr>
          <tr v-if="b.limitExcessAmount > 0" data-testid="limitExcessRow"><td colspan="3" class="text-grey-8">Понад ліміт програми (сплачує пацієнт, враховано в рядках)</td><td class="text-right">{{ b.limitExcessAmount | money }}</td><td></td></tr>
          <tr v-if="b.discountAmount > 0 && b.discount" data-testid="discountRow">
            <td colspan="3" class="text-positive">Знижка: {{ b.discount.name }}<span v-if="b.discount.percent != null"> ({{ b.discount.percent }}%)</span><span v-if="b.discount.reason" class="text-grey-7"> · {{ b.discount.reason }}</span></td>
            <td class="text-right text-positive">−{{ b.discountAmount | money }}</td>
            <td class="text-right"><q-btn v-if="canDiscount" flat dense round size="sm" icon="close" data-testid="discountRemove" @click="removeDiscount"><q-tooltip>Зняти знижку</q-tooltip></q-btn></td>
          </tr>
          <tr class="text-weight-bold"><td>Разом</td><td class="text-right">{{ b.total | money }}</td><td class="text-right">{{ b.payerAmount | money }}</td><td class="text-right">{{ b.patientAmount | money }}</td><td></td></tr>
        </tbody>
      </q-markup-table>
      <div class="row items-center q-mt-sm q-gutter-sm">
        <div class="text-subtitle2">Сплачено {{ b.paidAmount | money }} · <span v-if="b.refundDue > 0" class="text-deep-orange-8">до повернення {{ b.refundDue | money }}</span><span v-else :class="b.due > 0 ? 'text-negative' : 'text-positive'">до сплати {{ b.due | money }}</span></div>
        <q-space />
        <q-btn v-if="canTakePayment && b.due > 0" dense unelevated color="positive" icon="point_of_sale" label="Прийняти оплату" data-testid="payBtn" @click="pay" />
        <q-btn data-guide-id="orders-refund" v-if="canTakePayment && b.refundDue > 0" dense unelevated color="deep-orange-6" icon="undo" label="Повернення коштів" @click="refund" />
        <q-btn data-guide-id="orders-receipt" dense outline color="primary" icon="receipt_long" label="Квитанція" @click="$openApiFile($api.receiptUrl(orderId))" />
        <q-btn data-guide-id="orders-invoice" v-if="canInvoice && b.payerKind !== 'PATIENT' && !b.invoices.length && b.payerAmount > 0" dense outline color="purple-6" icon="request_quote" label="Рахунок платнику" @click="invoice" />
        <q-btn v-for="i in b.invoices" :key="i.id" dense flat color="purple-6" icon="print" :label="i.number" @click="$openApiFile($api.invoicePrintUrl(i.id))" />
        <q-btn data-guide-id="orders-discount" v-if="canDiscount && b.patientAmount + b.discountAmount > 0" dense outline color="positive" icon="local_offer" :label="b.discountAmount > 0 ? 'Змінити знижку' : 'Знижка'" data-testid="discountBtn" @click="openDiscount" />
        <q-btn data-guide-id="orders-changepayer" v-if="canChangePayer" dense flat color="grey-8" icon="swap_horiz" label="Змінити платника" @click="changePayer" />
      </div>
      <div v-if="!canTakePayment" class="text-caption text-grey-7 q-mt-xs" data-testid="payNoRight">Оплату приймає реєстратор або медсестра пункту забору.</div>
      <q-dialog v-model="discountOpen">
        <q-card style="min-width: 460px" data-testid="discountDialog">
          <q-card-section class="text-h6">Знижка на замовлення</q-card-section>
          <q-card-section class="q-gutter-sm">
            <q-btn-toggle v-model="dMode" no-caps unelevated toggle-color="primary" :options="modeOptions" />
            <q-select v-if="dMode === 'LIST'" data-guide-id="orders-discount-list" v-model="dDiscount" :options="discountOptions" emit-value map-options outlined dense label="Знижка з довідника" data-testid="discountSelect" />
            <q-input v-if="dMode === 'LIST' && selectedDiscount && selectedDiscount.requiresDocument" v-model="dDocument" outlined dense label="Номер підтвердного документа *" />
            <q-input v-if="dMode === 'PROMO'" data-guide-id="orders-discount-promo" v-model="dPromo" outlined dense label="Промокод" data-testid="discountPromo" />
            <template v-if="dMode === 'MANUAL'">
              <q-input v-model.number="dPercent" outlined dense type="number" min="0" max="100" suffix="%" label="Відсоток знижки" />
              <q-input v-model.number="dAmount" outlined dense type="number" min="0" suffix="грн" label="або сума знижки" />
              <q-input v-model="dReason" outlined dense label="Причина *" data-testid="discountReason" />
            </template>
            <div v-if="dError" class="text-negative" data-testid="discountError">{{ dError }}</div>
          </q-card-section>
          <q-card-actions align="right">
            <q-btn flat label="Скасувати" v-close-popup />
            <q-btn data-guide-id="orders-discount-apply" unelevated color="primary" label="Застосувати" :loading="dSaving" data-testid="discountApply" @click="applyDiscount" />
          </q-card-actions>
        </q-card>
      </q-dialog>
      <div v-if="b.payments.length" class="text-caption text-grey-7 q-mt-xs">Оплати: <span v-for="p in b.payments" :key="p.id" class="q-mr-sm">{{ p.receiptNumber }} — {{ p.amount | money }} ({{ p.method }})</span></div>
    </div>
  </div>
</template>

<script>
import { getOperationAccessLevel } from '../../services/securityService';

export default {
  name: 'OrderBilling',
  props: { orderId: { type: String, required: true } },
  data () { return { b: null, payers: [], discountOpen: false, dMode: 'LIST', dDiscounts: [], dDiscount: null, dDocument: '', dPromo: '', dPercent: null, dAmount: null, dReason: '', dError: '', dSaving: false }; },
  computed: {
    rights () { return this.$store.state.context.rights; },
    canTakePayment () { return getOperationAccessLevel(this.rights, 'PaymentAdd') > 0; },
    canChangePayer () { return getOperationAccessLevel(this.rights, 'OrderPayerChange') > 0; },
    canChoice () { return getOperationAccessLevel(this.rights, 'ChargePatientChoiceChange') > 0; },
    canInvoice () { return getOperationAccessLevel(this.rights, 'InvoiceIssue') > 0; },
    canDiscount () { return getOperationAccessLevel(this.rights, 'OrderDiscountApply') > 0; },
    canManualDiscount () { return getOperationAccessLevel(this.rights, 'OrderDiscountManual') > 0; },
    modeOptions () {
      const o = [{ label: 'З довідника', value: 'LIST' }, { label: 'Промокод', value: 'PROMO' }];
      if (this.canManualDiscount) o.push({ label: 'Ручна', value: 'MANUAL' });
      return o;
    },
    discountOptions () { return this.dDiscounts.filter(d => d.kind !== 'PROMOCODE' && d.validNow).map(d => ({ label: `${d.name} · ${d.percent}%`, value: d.id })); },
    selectedDiscount () { return this.dDiscounts.find(d => d.id === this.dDiscount) || null; }
  },
  watch: { orderId: { immediate: true, handler () { this.load(); } } },
  methods: {
    async load () { try { this.b = await this.$api.orderBilling(this.orderId); } catch (e) { this.b = null; } },
    async run (fn, msg) {
      try { this.b = await fn(); if (msg) this.$q.notify({ type: 'positive', message: msg }); this.$emit('changed'); } catch (e) { this.$q.notify({ type: 'negative', message: e.userMessage || 'Помилка' }); }
    },
    pay () {
      this.$q.dialog({ title: 'Спосіб оплати', options: { type: 'radio', model: 'CASH', items: [{ label: 'Готівка', value: 'CASH' }, { label: 'Картка', value: 'CARD' }, { label: 'Переказ', value: 'TRANSFER' }] }, cancel: true })
        .onOk(method => {
          this.$q.dialog({ title: 'Сума оплати, грн', message: `До сплати: ${this.b.due}`, prompt: { model: String(this.b.due), type: 'text' }, cancel: true })
            .onOk(v => this.run(() => this.$api.addPayment(this.orderId, { amount: Number(String(v).replace(',', '.')), method }), 'Оплату прийнято'));
        });
    },
    refund () {
      this.$q.dialog({ title: 'Повернення коштів', message: `До повернення: ${this.b.refundDue} грн`, prompt: { model: String(this.b.refundDue), type: 'text' }, cancel: true })
        .onOk(v => this.run(() => this.$api.addPayment(this.orderId, { amount: Number(String(v).replace(',', '.')), method: 'REFUND' }), 'Повернення проведено'));
    },
    async openDiscount () {
      this.dError = ''; this.dMode = 'LIST'; this.dDiscount = null; this.dDocument = ''; this.dPromo = ''; this.dPercent = null; this.dAmount = null; this.dReason = '';
      try { this.dDiscounts = await this.$api.discounts(false); } catch (e) { this.dDiscounts = []; }
      this.discountOpen = true;
    },
    async applyDiscount () {
      this.dError = ''; this.dSaving = true;
      const body = this.dMode === 'LIST' ? { discountId: this.dDiscount, documentNumber: this.dDocument || null }
        : this.dMode === 'PROMO' ? { promoCode: this.dPromo }
          : { percent: this.dPercent || null, amount: this.dAmount || null, reason: this.dReason };
      try {
        this.b = await this.$api.applyOrderDiscount(this.orderId, body);
        this.discountOpen = false; this.$q.notify({ type: 'positive', message: 'Знижку застосовано' }); this.$emit('changed');
      } catch (e) { this.dError = e.userMessage || 'Не вдалося застосувати знижку'; } finally { this.dSaving = false; }
    },
    removeDiscount () { this.run(() => this.$api.removeOrderDiscount(this.orderId), 'Знижку знято'); },
    toggleChoice (c) { this.run(() => this.$api.setChargePatientChoice(this.orderId, c.id, !c.isPatientChoice)); },
    async invoice () {
      try { const inv = await this.$api.issueInvoice(this.orderId); this.$q.notify({ type: 'positive', message: `Рахунок ${inv.number} на ${inv.amount} грн` }); this.load(); } catch (e) { this.$q.notify({ type: 'negative', message: e.userMessage || 'Помилка' }); }
    },
    async changePayer () {
      if (!this.payers.length) this.payers = await this.$api.payers();
      this.$q.dialog({
        title: 'Платник замовлення', options: { type: 'radio', model: this.b.payerId, items: this.payers.filter(p => p.isActive).map(p => ({ label: `${p.name} · ${p.kindName}`, value: p.id })) }, cancel: true
      }).onOk(id => {
        const p = this.payers.find(x => x.id === id);
        const ask = p && p.requiresAuthorization
          ? new Promise(resolve => this.$q.dialog({ title: 'Гарантійний лист', prompt: { model: '', type: 'text' }, cancel: true }).onOk(resolve))
          : Promise.resolve(null);
        ask.then(auth => this.run(() => this.$api.setOrderPayer(this.orderId, { payerId: id, authorizationNumber: auth }), 'Платника змінено'));
      });
    }
  }
};
</script>
