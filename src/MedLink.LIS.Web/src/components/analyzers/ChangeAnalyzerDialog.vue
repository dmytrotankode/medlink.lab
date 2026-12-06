<template>
  <q-dialog :value="value" @input="$emit('input', $event)">
    <q-card style="width: 520px; max-width: 96vw" data-testid="changeAnalyzerDialog">
      <q-card-section class="row items-center q-py-sm">
        <div class="text-subtitle1 text-weight-bold">{{ $tr('Змінити прилад') }}</div>
        <q-space /><q-btn flat round dense icon="close" v-close-popup />
      </q-card-section>
      <q-separator />
      <q-card-section class="q-gutter-y-sm">
        <div v-if="row" class="text-body2">
          <b>{{ row.testName || row.testCode }}</b>
          <span class="text-grey-7"> · {{ $tr('зараз: {0}', [row.analyzerName || $tr('не призначено')]) }}</span>
        </div>
        <div v-if="info && info.inWork" class="text-caption text-orange-9" data-testid="changeAnalyzerInWork">{{ $tr('Показник уже передано на прилад, результату ще немає. Після зміни він повернеться в чергу нового приладу.') }}</div>
        <div v-if="info && !info.movable" class="text-negative" data-testid="changeAnalyzerBlocked">{{ $tr('Показник уже має результат або завершений — змінити прилад неможливо') }}</div>
        <q-select v-model="analyzerId" outlined dense emit-value map-options :options="options" :loading="loading" :disable="!info || !info.movable" :label="$tr('Прилад *')" data-testid="changeAnalyzerSelect" />
        <q-input v-model="reason" outlined dense autogrow :disable="!info || !info.movable" :label="$tr('Причина *')" data-testid="changeAnalyzerReason" />
        <div v-if="error" class="text-negative" data-testid="changeAnalyzerError">{{ error }}</div>
      </q-card-section>
      <q-card-actions align="right">
        <q-btn flat :label="$tr('Скасувати')" v-close-popup />
        <q-btn unelevated color="primary" :label="$tr('Змінити прилад')" :loading="saving" :disable="!canSave" data-testid="changeAnalyzerSave" @click="save" />
      </q-card-actions>
    </q-card>
  </q-dialog>
</template>

<script>
import { tr as _tr } from '@/i18n';
import regNumberApi from '../../services/regNumberApi';

/** Зміна приладу показника, зокрема вже переданого на прилад без результату (E1, API_CONTRACT §35.3): причина обов'язкова, аудит на сервері. */
export default {
  name: 'ChangeAnalyzerDialog',
  props: {
    value: Boolean,
    /** Рядок показника: orderTestId або id, testName, testCode, analyzerName. */
    row: { type: Object, default: null }
  },
  data () { return { info: null, analyzerId: null, reason: '', loading: false, saving: false, error: '' }; },
  computed: {
    orderTestId () { return this.row && (this.row.orderTestId || this.row.id); },
    options () {
      const i = this.info;
      if (!i) return [];
      const cands = (i.candidates || []).filter(c => !c.current).map(c => ({
        value: c.analyzerId, allowAny: false, disable: !c.available,
        label: _tr('{0} · черга {1}{2}', [c.name, c.queue, c.available ? '' : (' ' + _tr('· недоступний:') + ' ') + c.reason])
      }));
      const others = (i.others || []).filter(a => !a.current).map(a => ({ value: a.analyzerId, allowAny: true, label: _tr('{0} · поза картою маршрутизації', [a.name]) }));
      return [...cands, ...others];
    },
    canSave () { return !!(this.info && this.info.movable && this.analyzerId && this.reason.trim()); }
  },
  watch: {
    value (v) { if (v) this.load(); }
  },
  methods: {
    async load () {
      this.info = null; this.analyzerId = null; this.reason = ''; this.error = '';
      if (!this.orderTestId) return;
      this.loading = true;
      try { this.info = await regNumberApi.testCandidates(this.orderTestId); } catch (e) { this.error = e.userMessage || _tr('Не вдалося завантажити прилади'); } finally { this.loading = false; }
    },
    async save () {
      const opt = this.options.find(o => o.value === this.analyzerId);
      this.saving = true; this.error = '';
      try {
        await regNumberApi.reassignTest(this.orderTestId, { analyzerId: this.analyzerId, reason: this.reason.trim(), allowAny: !!(opt && opt.allowAny) });
        this.$q.notify({ type: 'positive', message: _tr('Прилад змінено') });
        this.$emit('done', this.row);
        this.$emit('input', false);
      } catch (e) {
        this.error = e.userMessage || _tr('Не вдалося змінити прилад');
      } finally { this.saving = false; }
    }
  }
};
</script>
