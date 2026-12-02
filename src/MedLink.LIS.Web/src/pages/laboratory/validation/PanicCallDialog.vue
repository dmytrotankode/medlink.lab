<template>
  <q-dialog :value="value" @input="$emit('input', $event)" persistent>
    <q-card style="min-width: 560px; max-width: 96vw" data-testid="panicCallDialog">
      <q-card-section class="row items-center bg-negative text-white q-py-sm">
        <q-icon name="call" class="q-mr-sm" />
        <div class="text-subtitle1 text-weight-bold">{{ form.id ? $tr('Редагування запису дзвінка') : $tr('Реєстрація CITO-дзвінка про критичне значення') }}</div>
        <q-space /><q-btn flat round dense icon="close" v-close-popup />
      </q-card-section>
      <q-card-section class="q-gutter-y-sm">
        <q-banner v-if="result" dense rounded class="bg-red-1 text-grey-9">
          <div class="row items-center justify-between">
            <div>
              <div class="text-weight-bold">{{ result.patientName }}</div>
              <div class="text-caption">{{ $tr('{0} · замовлення {1} · {2}', [result.testName || result.testCode, result.orderNumber, result.barcode]) }}</div>
            </div>
            <div class="text-h5 val-critical">{{ result.value | num }} <span class="text-caption">{{ result.unit | unit }}</span></div>
          </div>
        </q-banner>
        <div class="medlink-card q-pa-sm" data-testid="panicDutyCard">
          <template v-if="!editing && form.doctorName">
            <div class="row items-center no-wrap">
              <div class="col">
                <div class="text-caption text-grey-7">{{ duty && duty.departmentName ? $tr('Черговий лікар · {0}', [duty.departmentName]) : $tr('Лікар, якому повідомлено') }}</div>
                <div class="text-subtitle2 text-weight-bold" data-testid="panicDoctorName">{{ form.doctorName }}</div>
                <div class="text-body2" data-testid="panicDoctorPhone">{{ form.phone || '—' }}</div>
                <div v-if="startedAt" class="text-caption text-grey-7" data-testid="panicCallStarted">{{ $tr('Дзвінок розпочато {0}', [_f('datetime')(startedAt)]) }}</div>
              </div>
              <div class="column q-gutter-xs">
                <q-btn outline dense no-caps color="primary" icon="swap_horiz" :label="$tr('Змінити')" data-testid="panicChangeDoctor" data-guide-id="validation-call-change" @click="editing = true" />
              </div>
            </div>
            <div class="row q-gutter-xs q-mt-sm">
              <q-btn type="a" :href="telUri" unelevated dense no-caps color="negative" icon="call" :label="$tr('Зателефонувати')" :disable="!form.phone" data-testid="panicDialTel" data-guide-id="validation-call-dial" @click="dial('TEL')" />
              <q-btn v-if="!mobile" outline dense no-caps color="negative" icon="dialpad" :label="$tr('Через АТС')" :disable="!form.phone" :loading="dialing" data-testid="panicDialPbx" @click="dial('PBX')" />
            </div>
          </template>
          <div v-else class="row q-col-gutter-sm">
            <div class="col-12">
              <q-select v-model="picked" outlined dense use-input input-debounce="0" :label="$tr('Обрати лікаря / співробітника')" :options="pickOptions" option-value="employeeId" option-label="fullName" @filter="filterPick" @input="pick" data-testid="panicPick">
                <template v-slot:option="scope">
                  <q-item v-bind="scope.itemProps" v-on="scope.itemEvents">
                    <q-item-section><q-item-label>{{ scope.opt.fullName }}</q-item-label><q-item-label caption>{{ [scope.opt.position, scope.opt.phone].filter(Boolean).join(' · ') }}</q-item-label></q-item-section>
                  </q-item>
                </template>
              </q-select>
            </div>
            <div class="col-7"><q-input v-model="form.doctorName" outlined dense :label="$tr('Лікар, якому повідомлено (ПІБ) *')" data-testid="panicDoctor" /></div>
            <div class="col-5"><q-input v-model="form.phone" outlined dense :label="$tr('Телефон *')" data-testid="panicPhone" /></div>
            <div v-if="form.doctorName" class="col-12 text-right"><q-btn flat dense no-caps color="primary" :label="$tr('Готово')" data-testid="panicChangeDone" @click="editing = false" /></div>
          </div>
        </div>
        <div class="row q-col-gutter-sm">
          <div class="col-12"><q-select data-guide-id="validation-call-dept" v-model="form.department" outlined dense clearable :label="$tr('Відділення')" :options="departmentNames" use-input new-value-mode="add-unique" /></div>
          <div class="col-12"><q-input v-model="form.comments" outlined dense autogrow :label="$tr('Коментар (що саме повідомлено, рекомендації)')" /></div>
        </div>
        <q-item tag="label" class="bg-grey-1 rounded-borders" v-ripple>
          <q-item-section avatar><q-checkbox v-model="form.readbackConfirmed" color="negative" data-testid="panicReadback" /></q-item-section>
          <q-item-section>
            <q-item-label class="text-weight-bold">{{ $tr('Read-back підтверджено') }}</q-item-label>
            <q-item-label caption>{{ $tr('Лікар повторив уголос ПІБ пацієнта, показник та значення (вимога ISO 15189 / CLSI)') }}</q-item-label>
          </q-item-section>
        </q-item>
        <div v-if="error" class="text-negative">{{ error }}</div>
      </q-card-section>
      <q-card-actions align="right" class="bg-grey-1">
        <q-btn flat :label="$tr('Скасувати')" v-close-popup />
        <q-btn color="negative" icon="task_alt" :label="form.id ? $tr('Зберегти') : $tr('Зареєструвати дзвінок')" :loading="saving" :disable="!canSave" data-testid="panicSave" @click="save" />
      </q-card-actions>
    </q-card>
  </q-dialog>
</template>

<script>
import { tr as _tr } from '@/i18n';
export default {
  name: 'PanicCallDialog',
  props: {
    value: Boolean,
    result: { type: Object, default: null },
    call: { type: Object, default: null }
  },
  data () {
    return { form: this.empty(), saving: false, error: '', duty: null, editing: false, picked: null, pickOptions: [], startedAt: null, dialing: false };
  },
  computed: {
    departmentNames () { return this.$store.getters['dictionaries/items']('departments').map(d => d.name); },
    mobile () { return !!(this.$q.platform.is.mobile || this.$q.platform.is.ipad); },
    telUri () { return this.form.phone ? 'tel:' + String(this.form.phone).replace(/[^\d+]/g, '') : undefined; },
    allPeople () {
      const seen = new Set();
      const dept = ((this.duty && this.duty.doctors) || []);
      const rest = this.$store.getters['dictionaries/items']('employees').filter(e => e.isDoctor).map(e => ({ employeeId: e.id, fullName: e.fullName, phone: e.phone, position: e.position }));
      return [...dept, ...rest].filter(p => !seen.has(p.employeeId) && seen.add(p.employeeId));
    },
    canSave () { return !!(this.form.doctorName && this.form.phone && this.form.readbackConfirmed); }
  },
  watch: {
    value (v) {
      if (v) {
        this.error = ''; this.duty = null; this.editing = false; this.picked = null; this.startedAt = null;
        this.form = this.call ? { id: this.call.id, doctorName: this.call.doctorNotifiedName || this.call.doctorName, phone: this.call.phone, department: this.call.department, readbackConfirmed: !!this.call.readbackConfirmed, comments: this.call.comments } : { ...this.empty(), phone: this.panicPhone() };
        this.$store.dispatch('dictionaries/load', 'departments');
        this.$store.dispatch('dictionaries/load', 'employees');
        if (this.call) this.editing = !this.form.doctorName;
        else this.loadDuty();
      }
    }
  },
  methods: {
    /** Черговий лікар відділення, звідки замовлення: підставляється за замовчуванням, змінюється кнопкою «Змінити». */
    async loadDuty () {
      const id = this.result && (this.result.resultId || this.result.id);
      try {
        this.duty = await this.$api.dutyCurrent({ resultId: id });
        const d = this.duty && this.duty.onDuty;
        if (d) { this.form.doctorName = d.fullName; this.form.phone = d.phone || this.form.phone; this.form.employeeId = d.employeeId; if (!this.form.department) this.form.department = this.duty.departmentName || null; }
        else this.editing = true;
      } catch (e) { this.editing = true; }
    },
    filterPick (val, update) {
      const f = (val || '').toLowerCase();
      update(() => { this.pickOptions = this.allPeople.filter(p => !f || (p.fullName || '').toLowerCase().includes(f)); });
    },
    pick (p) {
      if (!p) return;
      this.form.doctorName = p.fullName; this.form.employeeId = p.employeeId;
      if (p.phone) this.form.phone = p.phone;
      this.startedAt = null;
    },
    /** Початок дзвінка: час записується в журнал; TEL — набір з пристрою (посилання tel:), PBX — набір через АТС. */
    async dial (method) {
      this.dialing = true;
      const id = this.result && (this.result.resultId || this.result.id);
      try {
        const res = await this.$api.dialDuty({ resultId: id, employeeId: this.form.employeeId || null, name: this.form.doctorName, phone: this.form.phone, method });
        this.startedAt = res.startedAt;
        if (method === 'PBX') this.$q.notify({ type: res.error ? 'warning' : 'positive', message: res.error || _tr('Дзвінок через АТС розпочато') });
      } catch (e) { this.error = e.userMessage || _tr('Не вдалося записати початок дзвінка'); } finally { this.dialing = false; }
    },
    empty () { return { id: null, employeeId: null, doctorName: '', phone: '', department: null, readbackConfirmed: false, comments: '' }; },
    panicPhone () { const lab = this.$store.state.context.lab; return (lab && lab.panicPhone) || ''; },
    async save () {
      this.saving = true; this.error = '';
      const body = { doctorName: this.form.doctorName, phone: this.form.phone, department: this.form.department || null, readbackConfirmed: this.form.readbackConfirmed, comments: this.form.comments || null };
      try {
        if (this.form.id) await this.$api.updatePanicCall(this.form.id, body);
        else await this.$api.createPanicCall({ resultId: this.result && (this.result.resultId || this.result.id), ...body });
        this.$q.notify({ type: 'positive', message: _tr('Дзвінок зафіксовано в журналі') });
        this.$emit('saved');
        this.$emit('input', false);
      } catch (e) { this.error = e.userMessage || _tr('Не вдалося зберегти'); } finally { this.saving = false; }
    }
  }
};
</script>
