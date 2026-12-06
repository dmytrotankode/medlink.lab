<template>
  <q-dialog :value="value" @input="$emit('input', $event)" persistent>
    <q-card style="min-width: 520px; max-width: 96vw" data-testid="verifyDialog">
      <q-card-section class="row items-center text-white q-py-sm" :class="critical ? 'bg-negative' : 'bg-green-8'">
        <q-icon :name="critical ? 'warning' : 'how_to_reg'" class="q-mr-sm" />
        <div class="text-subtitle1 text-weight-bold">{{ critical ? $tr('Верифікація критичного результату') : $tr('Медична верифікація') }}</div>
        <q-space />
        <q-btn flat round dense icon="close" v-close-popup />
      </q-card-section>
      <q-card-section>
        <div class="row q-col-gutter-sm q-mb-sm">
          <div class="col-7">
            <div class="text-caption text-grey-7">{{ $tr('Показник') }}</div>
            <div class="text-weight-bold">{{ row.testName || row.testCode }}</div>
            <div class="text-caption text-grey-7 q-mt-xs">{{ $tr('Пацієнт') }}</div>
            <div>{{ row.patientName || '—' }} <span class="text-grey-7">{{ row.patientAgeGender }}</span></div>
          </div>
          <div class="col-5 text-right">
            <div class="text-caption text-grey-7">{{ $tr('Значення') }}</div>
            <div class="text-h5" :class="flagCss"><span>{{ displayValue }}</span> <span class="text-caption">{{ row.unit | unit }}</span></div>
            <div class="text-caption">{{ $tr('норма {0}', [reference]) }}</div>
            <flag-marker :flag="row.flag" show-label class="q-mt-xs" />
          </div>
        </div>
        <q-banner v-if="row.deltaAlert" dense rounded class="bg-orange-1 text-orange-9 q-mb-sm">
          <q-icon name="trending_up" /> {{ $tr('Delta-check: зміна {0} відносно попереднього {1} ({2})', [_f('pct')(row.deltaPercent), _f('num')(row.previousValue), _f('datetime')(row.previousAt)]) }}
        </q-banner>
        <q-banner v-if="lockedOut" dense rounded class="bg-purple-1 text-purple-9 q-mb-sm">
          <q-icon name="lock" /> {{ $tr('Аналізатор заблоковано за ВКЯ: верифікація можлива лише зі зняттям блокування під вашу відповідальність.') }}
        </q-banner>
        <q-input
          v-model="comment"
          outlined dense autogrow
          :label="critical ? $tr('Коментар лікаря (обов’язково для критичних значень) *') : $tr('Коментар лікаря')"
          :rules="critical ? [v => !!(v && v.trim()) || $tr('Для критичного значення коментар обов’язковий')] : []"
          data-testid="verifyComment"
          autofocus
        />
        <q-toggle data-guide-id="validation-verify-override" v-if="lockedOut" v-model="override" color="purple-6" :label="$tr('Зняти блокування ВКЯ (підтверджую відповідальність)')" />
        <div v-if="error" class="text-negative q-mt-sm">{{ error }}</div>
      </q-card-section>
      <q-card-actions align="right" class="bg-grey-1">
        <q-btn flat :label="$tr('Скасувати')" v-close-popup />
        <q-btn data-guide-id="workstation-detail-verify" :color="critical ? 'negative' : 'green-8'" icon="how_to_reg" :label="$tr('Верифікувати')" :loading="saving" :disable="!canSave" data-testid="verifyConfirm" @click="confirm">
          <q-tooltip v-if="!canSave">{{ blockReason }}</q-tooltip>
        </q-btn>
      </q-card-actions>
    </q-card>
  </q-dialog>
</template>

<script>
import { tr as _tr } from '@/i18n';
import { isCritical, flagMeta } from '../../utils/statuses';
import { referenceDisplay, formatNumber } from '../../utils/format';
import { verifyBlockReason, resultRulesContext } from '../../utils/resultRules';

export default {
  name: 'VerifyResultDialog',
  props: {
    value: Boolean,
    row: { type: Object, default: () => ({}) }
  },
  data () {
    return { comment: '', override: false, saving: false, error: '', lockoutReported: false };
  },
  computed: {
    lockedOut () { return !!this.row.isLockedOut || this.lockoutReported; },
    critical () { return isCritical(this.row.flag); },
    flagCss () { return flagMeta(this.row.flag).css; },
    reference () { return referenceDisplay(this.row) || '—'; },
    displayValue () {
      const v = this.row.value !== undefined ? this.row.value : (this.row.numericValue !== undefined && this.row.numericValue !== null ? this.row.numericValue : this.row.stringValue);
      return isNaN(Number(v)) || v === null || v === '' ? (v || '—') : formatNumber(v);
    },
    canSave () { return !this.blockReason; },
    blockReason () {
      const rules = resultRulesContext(this.$store);
      const byRight = verifyBlockReason(rules.rights, rules.roles, rules.clinic);
      if (byRight) return byRight;
      if (this.critical && !(this.comment && this.comment.trim())) return _tr('Для критичного значення потрібен коментар лікаря');
      if (this.lockedOut && !this.override) return _tr('Аналізатор заблоковано: увімкніть підтвердження винятку');
      if (this.lockedOut && !(this.comment && this.comment.trim())) return _tr('Для зняття блокування ВКЯ потрібен коментар');
      return '';
    }
  },
  watch: {
    value (v) { if (v) { this.comment = ''; this.override = false; this.error = ''; this.lockoutReported = false; } }
  },
  methods: {
    async confirm () {
      this.saving = true;
      this.error = '';
      try {
        const res = await this.$api.verifyResult(this.row.orderTestId || this.row.id, { comment: this.comment || null, override: this.override || undefined });
        this.$q.notify({ type: 'positive', message: _tr('Результат верифіковано') });
        this.$emit('verified', res);
        this.$emit('input', false);
      } catch (e) {
        // сервер повідомив про блокування ВКЯ, якого рядок не знав, — показуємо перемикач зняття блокування
        if (e.apiStatus === 409 && /ВКЯ/.test(e.userMessage || '')) this.lockoutReported = true;
        this.error = e.userMessage || _tr('Не вдалося верифікувати');
      } finally {
        this.saving = false;
      }
    }
  }
};
</script>
