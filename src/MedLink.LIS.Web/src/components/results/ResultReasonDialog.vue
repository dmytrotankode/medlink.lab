<template>
  <q-dialog ref="dialog" persistent @hide="onDialogHide">
    <q-card style="min-width: 420px; max-width: 95vw">
      <q-card-section class="row items-center q-pb-none">
        <q-icon :name="kind === 'delete' ? 'delete' : 'edit'" :color="kind === 'delete' ? 'negative' : 'primary'" size="28px" class="q-mr-sm" />
        <div class="text-subtitle1 text-weight-bold">{{ kind === 'delete' ? $t('Results.Reason.DeleteTitle') : $t('Results.Reason.Title') }}</div>
      </q-card-section>
      <q-card-section>
        <q-select
          v-model="code"
          outlined
          dense
          emit-value
          map-options
          option-value="code"
          option-label="name"
          :options="options"
          :label="$t('Results.Reason.Select')"
          :loading="loading"
          data-testid="resultReasonSelect"
        />
        <q-input
          v-model="text"
          type="textarea"
          outlined
          dense
          autogrow
          class="q-mt-sm"
          :label="needsText ? $t('Results.Reason.TextRequired') : $t('Results.Reason.Text')"
          data-testid="resultReasonText"
        />
      </q-card-section>
      <q-card-actions align="right" class="bg-grey-1">
        <q-btn flat :label="$t('common.cancel')" @click="hide" />
        <q-btn :color="kind === 'delete' ? 'negative' : 'primary'" :label="$t('Results.Reason.Confirm')" :disable="!canConfirm" data-testid="resultReasonConfirm" @click="confirm" />
      </q-card-actions>
    </q-card>
  </q-dialog>
</template>

<script>
/** Причина виправлення або видалення результату: код зі списку сервера + текст («Інше» — текст обов'язковий). Відкривається через Dialog.create (services/resultReason.js). */
export default {
  name: 'ResultReasonDialog',
  props: { kind: { type: String, default: 'correct' } },
  data () { return { options: [], code: null, text: '', loading: false }; },
  computed: {
    current () { return this.options.find(o => o.code === this.code) || null; },
    needsText () { return !!(this.current && this.current.requiresText); },
    canConfirm () { return !!this.code && (!this.needsText || this.text.trim().length >= 3); }
  },
  async mounted () {
    this.loading = true;
    try { this.options = await this.$api.correctionReasons(); } catch (e) { this.options = []; } finally { this.loading = false; }
  },
  methods: {
    show () { this.$refs.dialog.show(); },
    hide () { this.$refs.dialog.hide(); },
    onDialogHide () { this.$emit('hide'); },
    confirm () {
      if (!this.canConfirm) return;
      this.$emit('ok', { reasonCode: this.code, reasonText: this.text.trim() || null });
      this.hide();
    }
  }
};
</script>
