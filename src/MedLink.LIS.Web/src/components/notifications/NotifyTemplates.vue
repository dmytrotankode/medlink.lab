<template>
  <div class="medlink-card" data-testid="notifyTemplates">
    <api-error-banner v-if="apiError && !apiOffline" :message="apiError" @retry="load" />
    <q-table :data="rows" :columns="columns" :row-key="r => r.code + r.kind" dense flat :loading="loading" :pagination="{ rowsPerPage: 0 }" hide-pagination>
      <template v-slot:body-cell-text="props">
        <q-td :props="props" style="max-width: 520px; white-space: normal">
          <div v-if="props.row.subject" class="text-weight-medium">{{ props.row.subject }}</div>
          <div class="text-caption text-grey-8 ellipsis-3-lines" style="white-space: pre-line">{{ props.row.body }}</div>
        </q-td>
      </template>
      <template v-slot:body-cell-actions="props">
        <q-td :props="props" class="text-right">
          <q-badge v-if="props.row.isCustom" color="primary" outline :label="$t('NotifyTemplates.Custom')" class="q-mr-sm" />
          <q-btn v-if="canEdit" flat dense round icon="edit" color="primary" :data-testid="`tplEdit-${props.row.code}-${props.row.kind}`" @click="edit(props.row)" />
        </q-td>
      </template>
    </q-table>

    <q-dialog v-model="dialog">
      <q-card v-if="current" style="width: 640px; max-width: 95vw">
        <q-card-section class="text-h6">{{ current.label }} · {{ current.kindLabel }}</q-card-section>
        <q-card-section class="q-gutter-sm">
          <q-input v-if="current.kind === 'EMAIL'" v-model="form.subject" outlined dense :label="$t('NotifyTemplates.Subject')" maxlength="256" />
          <q-input v-model="form.body" outlined type="textarea" autogrow :label="$t('NotifyTemplates.Body')" maxlength="4000" data-testid="tplBody" />
          <div class="row q-gutter-xs">
            <q-chip v-for="p in current.placeholders" :key="p" dense clickable icon="add" @click="form.body = (form.body || '') + ' ' + p">{{ p }}</q-chip>
          </div>
          <q-toggle v-if="current.supportsAttachment" v-model="form.attachReport" :label="$t('NotifyTemplates.AttachReport')" />
          <q-toggle v-model="form.isActive" :label="$t('NotifyTemplates.Active')" />
        </q-card-section>
        <q-card-actions align="right">
          <q-btn v-if="current.isCustom" flat no-caps color="negative" :label="$t('NotifyTemplates.Reset')" @click="reset" />
          <q-space />
          <q-btn flat no-caps :label="$t('NotifyTemplates.Cancel')" v-close-popup />
          <q-btn color="primary" no-caps :label="$t('NotifyTemplates.Save')" :loading="saving" data-testid="tplSave" @click="save" />
        </q-card-actions>
      </q-card>
    </q-dialog>
  </div>
</template>

<script>
import apiMixin from '../../mixins/apiMixin';

export default {
  name: 'NotifyTemplates',
  mixins: [apiMixin],
  props: { canEdit: { type: Boolean, default: false } },
  data () { return { rows: [], dialog: false, current: null, form: {}, saving: false }; },
  computed: {
    columns () {
      return [
        { name: 'label', label: this.$t('NotifyTemplates.Message'), field: 'label', align: 'left' },
        { name: 'kind', label: this.$t('NotifyTemplates.Kind'), field: 'kindLabel', align: 'left' },
        { name: 'text', label: this.$t('NotifyTemplates.Text'), field: 'body', align: 'left' },
        { name: 'actions', label: '', field: 'code' }
      ];
    }
  },
  created () { this.load(); },
  methods: {
    async load () {
      const res = await this.callApi(() => this.$api.notificationTemplates());
      if (res !== undefined) this.rows = this.asList(res);
    },
    edit (row) {
      this.current = row;
      this.form = { subject: row.subject, body: row.body, attachReport: row.attachReport, isActive: row.isActive };
      this.dialog = true;
    },
    async save () {
      this.saving = true;
      try {
        const res = await this.callApi(() => this.$api.notificationTemplateSave(this.current.code, this.current.kind, this.form));
        if (res !== undefined) { this.dialog = false; this.$q.notify({ type: 'positive', message: this.$t('NotifyTemplates.Saved') }); this.load(); }
      } finally { this.saving = false; }
    },
    async reset () {
      const res = await this.callApi(() => this.$api.notificationTemplateReset(this.current.code, this.current.kind));
      if (res !== undefined) { this.dialog = false; this.load(); }
    }
  }
};
</script>
