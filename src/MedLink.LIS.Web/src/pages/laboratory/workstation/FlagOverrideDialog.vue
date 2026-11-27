<!--
  FR-TND-028: ручна валідація референтного прапорця. Лікар-лаборант змінює автоматичний прапорець (норма, відхилення, критичне)
  з обов'язковим коментарем; зміна аудитується, на бланку з'являється позначка «оцінено лікарем».
-->
<template>
  <q-dialog :value="value" persistent @input="$emit('input', $event)" @show="onShow">
    <q-card style="min-width: 460px; max-width: 96vw" data-testid="flagOverrideDialog">
      <q-card-section class="row items-center bg-primary text-white q-py-sm">
        <div class="text-subtitle1 text-weight-bold">Прапорець результату{{ row ? ' — ' + row.testCode : '' }}</div>
        <q-space /><q-btn flat round dense icon="close" aria-label="Закрити" v-close-popup />
      </q-card-section>
      <q-card-section class="q-gutter-y-sm">
        <div class="text-caption text-grey-7">Автоматичний прапорець: <b>{{ row ? row.flagLabel || row.flag : '' }}</b>. Після видачі зміна створить виправлений бланк.</div>
        <q-select v-model="flag" :options="options" emit-value map-options outlined dense label="Новий прапорець" data-guide-id="flag-override-select" data-testid="flagOverrideSelect" />
        <q-input v-model="comment" outlined dense autogrow label="Коментар (обов'язково)" maxlength="480" counter data-guide-id="flag-override-comment" data-testid="flagOverrideComment" />
        <div v-if="error" class="text-negative" data-testid="flagOverrideError">{{ error }}</div>
      </q-card-section>
      <q-card-actions align="right" class="bg-grey-1">
        <q-btn flat label="Скасувати" v-close-popup />
        <q-btn color="primary" icon="save" label="Змінити прапорець" :loading="saving" :disable="!flag || comment.trim().length < 5" data-guide-id="flag-override-save" data-testid="flagOverrideSave" @click="save" />
      </q-card-actions>
    </q-card>
  </q-dialog>
</template>

<script>
export default {
  name: 'FlagOverrideDialog',
  props: { value: Boolean, row: { type: Object, default: null } },
  data () {
    return {
      flag: null, comment: '', saving: false, error: '',
      options: [
        { value: 'NORMAL', label: 'У межах норми' }, { value: 'LOW', label: 'Знижено' }, { value: 'HIGH', label: 'Підвищено' },
        { value: 'CRIT_LOW', label: 'Критично низько' }, { value: 'CRIT_HIGH', label: 'Критично високо' }, { value: 'ABNORMAL', label: 'Відхилення' }
      ]
    };
  },
  methods: {
    onShow () { this.flag = null; this.comment = ''; this.error = ''; },
    async save () {
      this.saving = true; this.error = '';
      try {
        const res = await this.$api.overrideFlag(this.row.orderTestId, { flag: this.flag, comment: this.comment.trim() });
        this.$q.notify({ type: 'positive', message: 'Прапорець змінено — на бланку позначка «оцінено лікарем»' });
        this.$emit('saved', res);
        this.$emit('input', false);
      } catch (e) { this.error = e.userMessage || 'Не вдалося змінити прапорець'; } finally { this.saving = false; }
    }
  }
};
</script>
