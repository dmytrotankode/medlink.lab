<template>
  <div class="medlink-card q-mb-md" data-testid="orderBilling">
    <div class="medlink-card__title">
      <span><q-icon name="payments" class="q-mr-xs" />{{ $tr('Оплата') }}</span>
      <span v-if="b" class="text-caption">
        <q-badge :color="b.payerKind === 'PATIENT' ? 'grey-7' : b.payerKind === 'NSZU' ? 'teal-6' : 'purple-5'" :label="b.payerName" />
        <span v-if="b.insurancePolicyNumber" class="q-ml-xs">{{ $tr('поліс {0}', [b.insurancePolicyNumber]) }}</span>
        <span v-if="b.authorizationNumber" class="q-ml-xs">{{ $tr('ГЛ {0}', [b.authorizationNumber]) }}</span>
      </span>
    </div>
    <div v-if="b" class="q-pa-sm">
      <q-markup-table dense flat bordered>
        <thead><tr><th class="text-left">{{ $tr('Послуга') }}</th><th class="text-right">{{ $tr('Вартість') }}</th><th class="text-right">{{ $tr('Платник') }}</th><th class="text-right">{{ $tr('Пацієнт') }}</th><th></th></tr></thead>
        <tbody>
          <tr v-for="c in b.charges" :key="c.id">
            <td><b>{{ c.code }}</b> {{ c.name }}
              <q-badge v-if="c.isPackage" color="primary" :label="$tr('пакет')" class="q-ml-xs" />
              <q-badge v-if="c.isNotCovered" color="deep-orange-5" :label="$tr('не покривається')" class="q-ml-xs" />
              <q-badge v-if="c.isPatientChoice" color="grey-6" :label="$tr('сплачує сам')" class="q-ml-xs" />
            </td>
            <td class="text-right">{{ c.amount | money }}</td>
            <td class="text-right">{{ c.payerAmount | money }}</td>
            <td class="text-right">{{ c.patientAmount | money }}</td>
            <td class="text-right">
              <q-btn data-guide-id="orders-choice" v-if="canChoice && b.payerKind !== 'PATIENT' && !c.isPackage && !c.isNotCovered" flat dense round size="sm" :icon="c.isPatientChoice ? 'undo' : 'person'" @click="toggleChoice(c)">
                <q-tooltip>{{ c.isPatientChoice ? $tr('Повернути на платника') : $tr('Пацієнт сплачує сам') }}</q-tooltip>
              </q-btn>
            </td>
          </tr>
          <tr v-if="b.limitExcessAmount > 0" data-testid="limitExcessRow"><td colspan="3" class="text-grey-8">{{ $tr('Понад ліміт програми (сплачує пацієнт, враховано в рядках)') }}</td><td class="text-right">{{ b.limitExcessAmount | money }}</td><td></td></tr>
          <tr v-if="b.discountAmount > 0 && b.discount" data-testid="discountRow">
            <td colspan="3" class="text-positive">{{ $tr('Знижка: {0}', [b.discount.name]) }}<span v-if="b.discount.percent != null"> ({{ b.discount.percent }}%)</span><span v-if="b.discount.reason" class="text-grey-7"> · {{ b.discount.reason }}</span></td>
            <td class="text-right text-positive">−{{ b.discountAmount | money }}</td>
            <td class="text-right"><q-btn v-if="canDiscount" flat dense round size="sm" icon="close" data-testid="discountRemove" @click="removeDiscount"><q-tooltip>{{ $tr('Зняти знижку') }}</q-tooltip></q-btn></td>
          </tr>
          <tr class="text-weight-bold"><td>{{ $tr('Разом') }}</td><td class="text-right">{{ b.total | money }}</td><td class="text-right">{{ b.payerAmount | money }}</td><td class="text-right">{{ b.patientAmount | money }}</td><td></td></tr>
        </tbody>
      </q-markup-table>
      <div class="row items-center q-mt-sm q-gutter-sm">
        <div class="text-subtitle2">{{ $tr('Сплачено {0} ·', [_f('money')(b.paidAmount)]) }} <span v-if="b.refundDue > 0" class="text-deep-orange-8">{{ $tr('до повернення {0}', [_f('money')(b.refundDue)]) }}</span><span v-else :class="b.due > 0 ? 'text-negative' : 'text-positive'">{{ $tr('до сплати {0}', [_f('money')(b.due)]) }}</span></div>
        <q-space />
        <q-btn v-if="canTakePayment && b.due > 0" dense unelevated color="positive" icon="point_of_sale" :label="$tr('Прийняти оплату')" data-testid="payBtn" @click="pay" />
        <q-btn data-guide-id="orders-refund" v-if="canTakePayment && b.refundDue > 0" dense unelevated color="deep-orange-6" icon="undo" :label="$tr('Повернення коштів')" @click="refund" />
        <q-btn data-guide-id="orders-receipt" dense outline color="primary" icon="receipt_long" :label="$tr('Квитанція')" @click="$openApiFile($api.receiptUrl(orderId))" />
        <q-btn data-guide-id="orders-invoice" v-if="canInvoice && b.payerKind !== 'PATIENT' && !b.invoices.length && b.payerAmount > 0" dense outline color="purple-6" icon="request_quote" :label="$tr('Рахунок платнику')" @click="invoice" />
        <q-btn v-for="i in b.invoices" :key="i.id" dense flat color="purple-6" icon="print" :label="i.number" @click="$openApiFile($api.invoicePrintUrl(i.id))" />
        <q-btn data-guide-id="orders-discount" v-if="canDiscount && b.patientAmount + b.discountAmount > 0" dense outline color="positive" icon="local_offer" :label="b.discountAmount > 0 ? $tr('Змінити знижку') : $tr('Знижка')" data-testid="discountBtn" @click="openDiscount" />
        <q-btn data-guide-id="orders-changepayer" v-if="canChangePayer" dense flat color="grey-8" icon="swap_horiz" :label="$tr('Змінити платника')" @click="changePayer" />
      </div>
      <div v-if="!canTakePayment" class="text-caption text-grey-7 q-mt-xs" data-testid="payNoRight">{{ $tr('Оплату приймає реєстратор або медсестра пункту забору.') }}</div>
      <q-dialog v-model="discountOpen">
        <q-card style="min-width: 460px" data-testid="discountDialog">
          <q-card-section class="text-h6">{{ $tr('Знижка на замовлення') }}</q-card-section>
          <q-card-section class="q-gutter-sm">
            <q-btn-toggle v-model="dMode" no-caps unelevated toggle-color="primary" :options="modeOptions" />
            <q-select v-if="dMode === 'LIST'" data-guide-id="orders-discount-list" v-model="dDiscount" :options="discountOptions" emit-value map-options outlined dense :label="$tr('Знижка з довідника')" data-testid="discountSelect" />
            <q-input v-if="dMode === 'LIST' && selectedDiscount && selectedDiscount.requiresDocument" v-model="dDocument" outlined dense :label="$tr('Номер підтвердного документа *')" />
            <q-input v-if="dMode === 'PROMO'" data-guide-id="orders-discount-promo" v-model="dPromo" outlined dense :label="$tr('Промокод')" data-testid="discountPromo" />
            <template v-if="dMode === 'MANUAL'">
              <q-input v-model.number="dPercent" outlined dense type="number" min="0" max="100" suffix="%" :label="$tr('Відсоток знижки')" />
              <q-input v-model.number="dAmount" outlined dense type="number" min="0" :suffix="$tr('грн')" :label="$tr('або сума знижки')" />
              <q-input v-model="dReason" outlined dense :label="$tr('Причина *')" data-testid="discountReason" />
            </template>
            <div v-if="dError" class="text-negative" data-testid="discountError">{{ dError }}</div>
          </q-card-section>
          <q-card-actions align="right">
            <q-btn flat :label="$tr('Скасувати')" v-close-popup />
            <q-btn data-guide-id="orders-discount-apply" unelevated color="primary" :label="$tr('Застосувати')" :loading="dSaving" data-testid="discountApply" @click="applyDiscount" />
          </q-card-actions>
        </q-card>
      </q-dialog>
      <q-dialog v-model="payOpen">
        <q-card style="min-width: 440px; max-width: 96vw" data-testid="payDialog">
          <q-card-section class="text-h6">{{ pf.refund ? $tr('Повернення коштів') : $tr('Прийняти оплату') }}</q-card-section>
          <q-card-section class="q-gutter-sm">
            <q-select v-if="registerOptions.length" v-model="pf.registerId" :options="registerOptions" emit-value map-options outlined dense :label="$tr('Каса')" data-testid="payRegister" />
            <q-btn-toggle v-model="pf.method" spread no-caps unelevated toggle-color="primary" color="white" text-color="grey-8" :options="pf.refund ? refundMethodOptions : methodOptions" data-testid="payMethod" />
            <q-input v-model="pf.amount" outlined dense :suffix="$tr('грн')" :label="pf.refund ? $tr('Сума повернення') : $tr('Сума оплати')" data-testid="payAmount" />
            <template v-if="pf.method === 'CASH' && !pf.refund">
              <q-input v-model="pf.cashReceived" outlined dense :suffix="$tr('грн')" :label="$tr('Отримано від пацієнта')" data-testid="payCashReceived" />
              <div v-if="change > 0" class="text-subtitle2" data-testid="payChange">{{ $tr('Решта: {0}', [_f('money')(change)]) }}</div>
            </template>
            <div v-if="pf.method === 'CARD' && pf.registerId && terminal.configured" class="text-grey-8" data-testid="payViaTerminal">{{ $tr('Оплата пройде через термінал {0}', [terminal.caption || '']) }}</div>
            <template v-if="pf.method === 'CARD' && pf.registerId && !terminal.configured">
              <q-input v-model="pf.terminalAuthCode" outlined dense maxlength="16" :label="$tr('Код авторизації з чека термінала *')" data-testid="payAuthCode" />
              <div class="row q-col-gutter-sm">
                <div class="col-6"><q-input v-model="pf.terminalRrn" outlined dense maxlength="32" :label="$tr('RRN')" /></div>
                <div class="col-6"><q-input v-model="pf.cardMask" outlined dense maxlength="24" :label="$tr('Картка (маска)')" placeholder="4441 **** **** 1234" /></div>
              </div>
            </template>
            <div v-if="pf.error" class="text-negative" data-testid="payError">{{ pf.error }}</div>
          </q-card-section>
          <q-card-actions align="right">
            <q-btn flat :label="$tr('Скасувати')" v-close-popup />
            <q-btn unelevated :color="pf.refund ? 'deep-orange-6' : 'positive'" :label="pf.refund ? $tr('Повернути') : $tr('Прийняти')" :loading="pf.saving" data-testid="paySubmit" @click="submitPay" />
          </q-card-actions>
        </q-card>
      </q-dialog>
      <div v-if="b.payments.length" class="text-caption text-grey-7 q-mt-xs">{{ $tr('Оплати:') }} <span v-for="p in b.payments" :key="p.id" class="q-mr-sm">{{ p.receiptNumber }} — {{ p.amount | money }} ({{ methodLabel(p.method) }}<span v-if="p.cardMask"> {{ p.cardMask }}</span><span v-if="p.terminalAuthCode"> · {{ $tr('код {0}', [p.terminalAuthCode]) }}</span>)</span></div>
    </div>
  </div>
</template>

<script>
import { tr as _tr } from '@/i18n';
import { getOperationAccessLevel } from '../../services/securityService';

export default {
  name: 'OrderBilling',
  props: { orderId: { type: String, required: true } },
  data () {
    return {
      b: null, payers: [], discountOpen: false, dMode: 'LIST', dDiscounts: [], dDiscount: null, dDocument: '', dPromo: '', dPercent: null, dAmount: null, dReason: '', dError: '', dSaving: false,
      payOpen: false, registers: [], pf: {}, terminal: { configured: false },
      methodOptions: [{ label: _tr('Готівка'), value: 'CASH' }, { label: _tr('Картка'), value: 'CARD' }, { label: _tr('Переказ'), value: 'TRANSFER' }],
      refundMethodOptions: [{ label: _tr('Готівкою'), value: 'CASH' }, { label: _tr('На картку'), value: 'CARD' }]
    };
  },
  computed: {
    rights () { return this.$store.state.context.rights; },
    canTakePayment () { return getOperationAccessLevel(this.rights, 'PaymentAdd') > 0; },
    canChangePayer () { return getOperationAccessLevel(this.rights, 'OrderPayerChange') > 0; },
    canChoice () { return getOperationAccessLevel(this.rights, 'ChargePatientChoiceChange') > 0; },
    canInvoice () { return getOperationAccessLevel(this.rights, 'InvoiceIssue') > 0; },
    canDiscount () { return getOperationAccessLevel(this.rights, 'OrderDiscountApply') > 0; },
    canManualDiscount () { return getOperationAccessLevel(this.rights, 'OrderDiscountManual') > 0; },
    modeOptions () {
      const o = [{ label: _tr('З довідника'), value: 'LIST' }, { label: _tr('Промокод'), value: 'PROMO' }];
      if (this.canManualDiscount) o.push({ label: _tr('Ручна'), value: 'MANUAL' });
      return o;
    },
    discountOptions () { return this.dDiscounts.filter(d => d.kind !== 'PROMOCODE' && d.validNow).map(d => ({ label: `${d.name} · ${d.percent}%`, value: d.id })); },
    selectedDiscount () { return this.dDiscounts.find(d => d.id === this.dDiscount) || null; },
    registerOptions () {
      const open = this.registers.filter(r => r.isActive && r.openShift).map(r => ({ label: `${r.name} · ${r.openShift.number}`, value: r.id }));
      return open.length ? open.concat([{ label: _tr('Без каси'), value: null }]) : [];
    },
    change () {
      const got = this.num(this.pf.cashReceived); const amount = this.num(this.pf.amount);
      return got > 0 && amount > 0 && got > amount ? Math.round((got - amount) * 100) / 100 : 0;
    }
  },
  watch: { orderId: { immediate: true, handler () { this.load(); } } },
  methods: {
    async load () { try { this.b = await this.$api.orderBilling(this.orderId); } catch (e) { this.b = null; } },
    async run (fn, msg) {
      try { this.b = await fn(); if (msg) this.$q.notify({ type: 'positive', message: msg }); this.$emit('changed'); } catch (e) { this.$q.notify({ type: 'negative', message: e.userMessage || _tr('Помилка') }); }
    },
    num (v) { const n = Number(String(v === null || v === undefined ? '' : v).replace(',', '.').replace(/\s/g, '')); return isFinite(n) ? n : 0; },
    methodLabel (m) { return ({ CASH: _tr('готівка'), CARD: _tr('картка'), TRANSFER: _tr('переказ'), REFUND: _tr('повернення') })[m] || m; },
    async loadRegisters () {
      try { this.registers = await this.$api.cashRegisters(false) || []; } catch (e) { this.registers = []; }
      try { this.terminal = await this.$api.cashPaymentTerminal() || { configured: false }; } catch (e) { this.terminal = { configured: false }; }
    },
    async openPay (refund) {
      await this.loadRegisters();
      const first = this.registerOptions.length ? this.registerOptions[0].value : null;
      this.pf = { refund, registerId: first, method: 'CASH', amount: String(refund ? this.b.refundDue : this.b.due), cashReceived: '', terminalAuthCode: '', terminalRrn: '', cardMask: '', error: '', saving: false };
      this.payOpen = true;
    },
    pay () { this.openPay(false); },
    refund () { this.openPay(true); },
    async submitPay () {
      const f = this.pf;
      const amount = this.num(f.amount);
      if (!(amount > 0)) { f.error = _tr('Вкажіть суму'); return; }
      const card = f.method === 'CARD' && !!f.registerId;
      if (card && !this.terminal.configured && !(f.terminalAuthCode || '').trim()) { f.error = _tr('Вкажіть код авторизації з чека термінала'); return; }
      const body = {
        amount, method: f.refund ? 'REFUND' : f.method, refundMethod: f.refund ? f.method : null, registerId: f.registerId || null,
        cashReceived: !f.refund && f.method === 'CASH' && this.num(f.cashReceived) > 0 ? this.num(f.cashReceived) : null,
        terminalAuthCode: card && (f.terminalAuthCode || '').trim() ? f.terminalAuthCode.trim() : null, terminalRrn: card ? (f.terminalRrn || null) : null, cardMask: card ? (f.cardMask || null) : null
      };
      f.error = ''; f.saving = true;
      try {
        this.b = await this.$api.addPayment(this.orderId, body);
        this.payOpen = false;
        this.$q.notify({ type: 'positive', message: f.refund ? _tr('Повернення проведено') : _tr('Оплату прийнято') });
        this.$emit('changed');
      } catch (e) { f.error = e.userMessage || _tr('Не вдалося провести оплату'); } finally { f.saving = false; }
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
        this.discountOpen = false; this.$q.notify({ type: 'positive', message: _tr('Знижку застосовано') }); this.$emit('changed');
      } catch (e) { this.dError = e.userMessage || _tr('Не вдалося застосувати знижку'); } finally { this.dSaving = false; }
    },
    removeDiscount () { this.run(() => this.$api.removeOrderDiscount(this.orderId), _tr('Знижку знято')); },
    toggleChoice (c) { this.run(() => this.$api.setChargePatientChoice(this.orderId, c.id, !c.isPatientChoice)); },
    async invoice () {
      try { const inv = await this.$api.issueInvoice(this.orderId); this.$q.notify({ type: 'positive', message: _tr('Рахунок {0} на {1} грн', [inv.number, inv.amount]) }); this.load(); } catch (e) { this.$q.notify({ type: 'negative', message: e.userMessage || _tr('Помилка') }); }
    },
    async changePayer () {
      if (!this.payers.length) this.payers = await this.$api.payers();
      this.$q.dialog({
        title: _tr('Платник замовлення'), options: { type: 'radio', model: this.b.payerId, items: this.payers.filter(p => p.isActive).map(p => ({ label: `${p.name} · ${p.kindName}`, value: p.id })) }, cancel: true
      }).onOk(id => {
        const p = this.payers.find(x => x.id === id);
        const ask = p && p.requiresAuthorization
          ? new Promise(resolve => this.$q.dialog({ title: _tr('Гарантійний лист'), prompt: { model: '', type: 'text' }, cancel: true }).onOk(resolve))
          : Promise.resolve(null);
        ask.then(auth => this.run(() => this.$api.setOrderPayer(this.orderId, { payerId: id, authorizationNumber: auth }), _tr('Платника змінено')));
      });
    }
  }
};
</script>
