<template>
  <q-dialog :value="value" @input="$emit('input', $event)" @keyup.enter="onEnter">
    <q-card style="min-width: 560px; max-width: 96vw" data-testid="criticalNoticeDialog">
      <q-card-section class="row items-center q-py-sm">
        <div class="text-subtitle1 text-weight-bold">{{ form.id ? $tr('Редагування запису сповіщення') : $tr('Сповіщення про критичне значення') }}</div>
        <q-space /><q-btn flat round dense icon="close" v-close-popup />
      </q-card-section>
      <q-separator />
      <q-card-section class="q-gutter-y-sm">
        <div v-if="result" class="row items-center justify-between" data-testid="criticalNoticeResult">
          <div>
            <div class="text-weight-bold">{{ result.patientName }}</div>
            <div class="text-caption text-grey-8">{{ [result.testName || result.testCode, result.orderNumber].filter(Boolean).join(' · ') }}</div>
          </div>
          <div class="text-h6 val-critical">{{ result.value | num }} <span class="text-caption">{{ result.unit | unit }}</span></div>
        </div>
        <div v-if="!form.id">
          <div class="text-caption text-grey-7">{{ $tr('Спосіб *') }}</div>
          <div class="row q-gutter-xs" data-testid="criticalNoticeMethods">
            <q-chip v-for="m in methodOptions" :key="m.value" clickable dense :outline="form.method !== m.value" :color="form.method === m.value ? 'primary' : 'grey-7'" :text-color="form.method === m.value ? 'white' : 'grey-9'" :data-testid="'criticalMethod_' + m.value" @click="form.method = m.value">{{ m.label }}</q-chip>
          </div>
        </div>
        <div class="row q-col-gutter-sm">
          <div class="col-12">
            <q-select v-model="picked" outlined dense use-input input-debounce="0" clearable :label="$tr('Обрати зі співробітників')" :options="pickOptions" option-value="employeeId" option-label="fullName" @filter="filterPick" @input="pick" data-testid="criticalNoticePick" />
          </div>
          <div class="col-7"><q-input v-model="form.recipientName" outlined dense :label="$tr('Кому повідомлено *')" data-testid="criticalNoticeRecipient" /></div>
          <div class="col-5"><q-select v-model="form.recipientRole" :options="roleOptions" emit-value map-options outlined dense :label="$tr('Роль')" /></div>
          <div class="col-6"><q-input v-model="form.notifiedAtLocal" type="datetime-local" outlined dense stack-label :label="$tr('Час *')" data-testid="criticalNoticeTime" /></div>
          <div class="col-6"><q-input v-model="form.phone" outlined dense :label="phoneRequired && form.method === 'PHONE' ? $tr('Телефон *') : $tr('Телефон')" data-testid="criticalNoticePhone" /></div>
          <div class="col-12"><q-input v-model="form.comment" outlined dense autogrow :label="$tr('Коментар')" /></div>
        </div>
        <q-checkbox v-if="form.method === 'PHONE'" v-model="form.readback" :label="$tr('Лікар повторив значення (read-back)')" data-testid="criticalNoticeReadback" />
        <div v-if="error" class="text-negative" data-testid="criticalNoticeError">{{ error }}</div>
      </q-card-section>
      <q-card-actions align="right">
        <q-btn flat :label="$tr('Скасувати')" v-close-popup />
        <q-btn unelevated color="primary" :label="$tr('Зберегти сповіщення')" :loading="saving" :disable="!canSave" data-testid="criticalNoticeSave" @click="save" />
      </q-card-actions>
    </q-card>
  </q-dialog>
</template>

<script>
import { tr as _tr } from '@/i18n';
import criticalApi from '../../services/criticalApi';
import { criticalMethodOptions, recipientRoleOptions } from './criticalMethods';

function localNow () {
  const d = new Date();
  const p = n => String(n).padStart(2, '0');
  return `${d.getFullYear()}-${p(d.getMonth() + 1)}-${p(d.getDate())}T${p(d.getHours())}:${p(d.getMinutes())}`;
}

export default {
  name: 'CriticalNoticeDialog',
  props: {
    value: Boolean,
    /** Рядок критичного результату (resultId або id, patientName, testName, orderNumber, value, unit). */
    result: { type: Object, default: null },
    /** Наявний запис (lab_panic_call) — редагування. */
    call: { type: Object, default: null }
  },
  data () {
    return { form: this.empty(), saving: false, error: '', picked: null, pickOptions: [], duty: null, settings: null };
  },
  computed: {
    methodOptions () { return criticalMethodOptions(this.settings && this.settings.methods); },
    roleOptions () { return recipientRoleOptions(); },
    phoneRequired () { return !!(this.settings && this.settings.phoneRequired); },
    readbackRequired () { return !this.settings || this.settings.readbackRequired !== false; },
    allPeople () {
      const seen = new Set();
      const dept = ((this.duty && this.duty.doctors) || []);
      const rest = this.$store.getters['dictionaries/items']('employees').filter(e => e.isDoctor).map(e => ({ employeeId: e.id, fullName: e.fullName, phone: e.phone, position: e.position }));
      return [...dept, ...rest].filter(p => !seen.has(p.employeeId) && seen.add(p.employeeId));
    },
    canSave () {
      const f = this.form;
      if (!f.recipientName || !f.notifiedAtLocal) return false;
      if (f.id) return true;
      if (!f.method) return false;
      if (f.method === 'PHONE' && this.readbackRequired && !f.readback) return false;
      if (f.method === 'PHONE' && this.phoneRequired && !f.phone) return false;
      return true;
    }
  },
  watch: {
    value (v) {
      if (!v) return;
      this.error = ''; this.picked = null; this.duty = null;
      this.form = this.call
        ? { ...this.empty(), id: this.call.id, recipientName: this.call.doctorNotifiedName || '', phone: this.call.phone || '', readback: !!this.call.readbackConfirmed, comment: this.call.comments || '', method: this.call.method || 'PHONE' }
        : this.empty();
      this.$store.dispatch('dictionaries/load', 'employees');
      this.loadSettings();
      if (!this.call) this.loadDuty();
    }
  },
  methods: {
    empty () { return { id: null, method: 'PHONE', recipientName: '', recipientEmployeeId: null, recipientRole: 'ORDERING_DOCTOR', notifiedAtLocal: localNow(), phone: '', readback: false, comment: '', department: null }; },
    resultId () { return this.result && (this.result.resultId || this.result.id); },
    async loadSettings () {
      try { this.settings = await criticalApi.getCriticalSettings(); } catch (e) { this.settings = null; }
    },
    /** Лікар-ініціатор або черговий лікар відділення підставляється за замовчуванням. */
    async loadDuty () {
      try {
        this.duty = await this.$api.dutyCurrent({ resultId: this.resultId() });
        const d = this.duty && this.duty.onDuty;
        if (d && !this.form.recipientName) {
          this.form.recipientName = d.fullName; this.form.recipientEmployeeId = d.employeeId; this.form.phone = d.phone || '';
          this.form.recipientRole = 'DUTY_DOCTOR'; this.form.department = this.duty.departmentName || null;
        }
      } catch (e) { this.duty = null; }
    },
    filterPick (val, update) {
      const f = (val || '').toLowerCase();
      update(() => { this.pickOptions = this.allPeople.filter(p => !f || (p.fullName || '').toLowerCase().includes(f)); });
    },
    pick (p) {
      if (!p) return;
      this.form.recipientName = p.fullName; this.form.recipientEmployeeId = p.employeeId;
      if (p.phone) this.form.phone = p.phone;
    },
    onEnter () { if (this.canSave && !this.saving) this.save(); },
    async save () {
      this.saving = true; this.error = '';
      const f = this.form;
      try {
        if (f.id) {
          await this.$api.updatePanicCall(f.id, { doctorName: f.recipientName, phone: f.phone || null, readbackConfirmed: f.readback, comments: f.comment || null });
        } else {
          await criticalApi.recordNotice({
            resultIds: [this.resultId()], method: f.method, recipientName: f.recipientName, recipientEmployeeId: f.recipientEmployeeId,
            recipientRole: f.recipientRole, notifiedAt: new Date(f.notifiedAtLocal).toISOString(), readback: f.method === 'PHONE' ? f.readback : false,
            phone: f.phone || null, department: f.department, comment: f.comment || null
          });
        }
        this.$q.notify({ type: 'positive', message: _tr('Сповіщення записано') });
        this.$emit('saved');
        this.$emit('input', false);
      } catch (e) { this.error = e.userMessage || _tr('Не вдалося зберегти'); } finally { this.saving = false; }
    }
  }
};
</script>
