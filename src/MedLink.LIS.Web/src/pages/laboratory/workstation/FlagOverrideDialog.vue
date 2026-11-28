<!--
  FR-TND-028: ручна валідація референтного прапорця. Лікар-лаборант змінює автоматичний прапорець (норма, відхилення, критичне)
  з обов'язковим коментарем; зміна аудитується, на бланку з'являється позначка «оцінено лікарем».
-->
<template>
  <q-dialog :value="value" persistent @input="$emit('input', $event)" @show="onShow">
    <q-card style="min-width: 460px; max-width: 96vw" data-testid="flagOverrideDialog">
      <q-card-section class="row items-center bg-primary text-white q-py-sm">
        <div class="text-subtitle1 text-weight-bold">{{ $tr('Прапорець результату{0}', [row ? ' — ' + row.testCode : '']) }}</div>
        <q-space /><q-btn flat round dense icon="close" :aria-label="$tr('Закрити')" v-close-popup />
      </q-card-section>
      <q-card-section class="q-gutter-y-sm">
        <div class="text-caption text-grey-7">{{ $tr('Автоматичний прапорець:') }} <b>{{ row ? row.flagLabel || row.flag : '' }}</b>{{ $tr('. Після видачі зміна створить виправлений бланк.') }}</div>
        <q-select v-model="flag" :options="options" emit-value map-options outlined dense :label="$tr('Новий прапорець')" data-guide-id="flag-override-select" data-testid="flagOverrideSelect" />
        <q-input v-model="comment" outlined dense autogrow :label="$tr('Коментар (обов\'язково)')" maxlength="480" counter data-guide-id="flag-override-comment" data-testid="flagOverrideComment" />
        <div v-if="error" class="text-negative" data-testid="flagOverrideError">{{ error }}</div>
      </q-card-section>
      <q-card-actions align="right" class="bg-grey-1">
        <q-btn flat :label="$tr('Скасувати')" v-close-popup />
        <q-btn color="primary" icon="save" :label="$tr('Змінити прапорець')" :loading="saving" :disable="!flag || comment.trim().length < 5" data-guide-id="flag-override-save" data-testid="flagOverrideSave" @click="save" />
      </q-card-actions>
    </q-card>
  </q-dialog>
</template>

<script>
import { tr as _tr } from '@/i18n';
export default {
  name: 'FlagOverrideDialog',
  props: { value: Boolean, row: { type: Object, default: null } },
  data () {
    return {
      flag: null, comment: '', saving: false, error: '',
      options: [
        { value: 'NORMAL', label: _tr('У межах норми') }, { value: 'LOW', label: _tr('Знижено') }, { value: 'HIGH', label: _tr('Підвищено') },
        { value: 'CRIT_LOW', label: _tr('Критично низько') }, { value: 'CRIT_HIGH', label: _tr('Критично високо') }, { value: 'ABNORMAL', label: _tr('Відхилення') }
      ]
    };
  },
  methods: {
    onShow () { this.flag = null; this.comment = ''; this.error = ''; },
    async save () {
      this.saving = true; this.error = '';
      try {
        const res = await this.$api.overrideFlag(this.row.orderTestId, { flag: this.flag, comment: this.comment.trim() });
        this.$q.notify({ type: 'positive', message: _tr('Прапорець змінено — на бланку позначка «оцінено лікарем»') });
        this.$emit('saved', res);
        this.$emit('input', false);
      } catch (e) { this.error = e.userMessage || _tr('Не вдалося змінити прапорець'); } finally { this.saving = false; }
    }
  }
};
</script>
