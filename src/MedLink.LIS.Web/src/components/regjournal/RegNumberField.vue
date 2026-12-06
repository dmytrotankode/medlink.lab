<template>
  <div class="reg-number-field q-py-xs" :data-testid="`regNumberField-${journal.journalId}`">
    <div class="row items-center no-wrap">
      <div class="col">
        <span class="text-weight-medium">{{ journal.journalName }}</span>
        <span v-if="journal.number" class="q-ml-sm mono">— {{ journal.number }}</span>
        <span v-else-if="!manual" class="q-ml-sm mono text-grey-8">— {{ journal.nextNumber }} <span class="text-grey-6">({{ $tr('автоматично') }})</span></span>
      </div>
      <q-toggle v-if="!journal.number && journal.allowManual !== false" v-model="manual" dense :label="$tr('Ввести вручну')" data-testid="regManualToggle" @input="emit" />
    </div>
    <div v-if="manual && !journal.number" class="row q-col-gutter-sm q-mt-xs">
      <div class="col-12 col-sm-4">
        <q-input v-model="number" outlined dense :label="$tr('Номер')" data-testid="regManualNumber" @input="onNumber">
          <template v-slot:hint><span v-if="check" :class="stateClass" data-testid="regManualState">{{ stateText }}</span></template>
        </q-input>
      </div>
      <div class="col-12 col-sm-4"><q-input v-model="registeredAt" outlined dense type="datetime-local" stack-label :label="$tr('Фактичний час реєстрації')" data-testid="regManualTime" @input="emit" /></div>
      <div v-if="backdated" class="col-12 col-sm-4"><q-input v-model="backdateReason" outlined dense :label="$tr('Причина') + ' *'" data-testid="regManualReason" @input="emit" /></div>
      <div v-if="check && check.state === 'FREED' && check.reuseFreed !== 'NEVER'" class="col-12"><q-checkbox v-model="confirmFreed" dense :label="$tr('Використати звільнений номер')" @input="emit" /></div>
    </div>
  </div>
</template>

<script>
import { tr as _tr } from '@/i18n';
import regNumberApi from '../../services/regNumberApi';

const pad = n => String(n).padStart(2, '0');
const localNow = () => { const d = new Date(); return `${d.getFullYear()}-${pad(d.getMonth() + 1)}-${pad(d.getDate())}T${pad(d.getHours())}:${pad(d.getMinutes())}`; };

/** Рядок «Реєстраційний номер» журналу: автоматичний номер або ручний з фактичним часом (запис після простою). */
export default {
  name: 'RegNumberField',
  props: { journal: { type: Object, required: true } },
  data () { return { manual: false, number: '', registeredAt: localNow(), backdateReason: _tr('Простій ЛІС / відключення світла'), confirmFreed: false, check: null, timer: null }; },
  computed: {
    backdated () { return this.registeredAt && (Date.now() - new Date(this.registeredAt).getTime()) > 15 * 60000; },
    stateClass () { return { FREE: 'text-positive', TAKEN: 'text-negative', FORMAT: 'text-negative', FREED: 'text-orange-9' }[this.check.state]; },
    stateText () {
      const c = this.check;
      if (c.state === 'FREE') return _tr('вільний');
      if (c.state === 'TAKEN') return _tr('зайнятий: {0}', [[c.ownerOrderNumber, c.ownerPatientName].filter(Boolean).join(' ')]);
      if (c.state === 'FORMAT') return c.formatError;
      return _tr('звільнений — використати?');
    }
  },
  beforeDestroy () { clearTimeout(this.timer); },
  methods: {
    onNumber () {
      this.emit(); clearTimeout(this.timer); this.check = null; this.confirmFreed = false;
      if (!this.number) return;
      this.timer = setTimeout(async () => {
        try { this.check = await regNumberApi.checkNumber(this.journal.journalId, { number: this.number, at: this.registeredAt ? new Date(this.registeredAt).toISOString() : undefined }); } catch (e) { this.check = null; }
      }, 300);
    },
    emit () {
      if (!this.manual) { this.$emit('input', null); return; }
      this.$emit('input', {
        journalId: this.journal.journalId, number: this.number || null,
        registeredAt: this.registeredAt ? new Date(this.registeredAt).toISOString() : null,
        backdateReason: this.backdated ? this.backdateReason : null, confirmFreed: this.confirmFreed
      });
    }
  }
};
</script>
