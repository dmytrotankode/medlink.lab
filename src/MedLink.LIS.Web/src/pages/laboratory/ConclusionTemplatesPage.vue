<template>
  <div data-testid="conclusionTemplatesPage">
    <page-header :title="$tr('Шаблони висновку')" icon="fas fa-file-medical" :breadcrumbs="[{ label: $tr('Довідники') }, { label: $tr('Шаблони висновку') }]">
      <q-input data-guide-id="concl-tpl-search" v-model="search" dense outlined clearable debounce="300" :placeholder="$tr('Пошук за назвою')" style="min-width: 240px" class="q-mr-sm" data-testid="conclTplSearch" @input="load">
        <template v-slot:prepend><q-icon name="search" /></template>
      </q-input>
      <q-toggle v-model="includeInactive" dense :label="$tr('Разом із вимкненими')" class="q-mr-sm" data-testid="conclTplInactive" @input="load" />
      <q-btn data-guide-id="concl-tpl-new" v-if="canWrite" unelevated dense color="primary" icon="add" :label="$tr('Новий шаблон')" data-testid="conclTplNew" @click="openForm(null)" />
    </page-header>
    <api-error-banner v-if="apiError && !apiOffline" :message="apiError" :retryable="apiErrorRetryable" @retry="load" @dismiss="apiError = null" />
    <q-banner v-if="!canWrite" dense rounded class="bg-blue-1 text-grey-9 q-mb-md" data-testid="conclTplReadOnly">
      <template v-slot:avatar><q-icon name="visibility" color="primary" /></template>
      {{ $tr('Режим перегляду: шаблони змінює адміністратор лабораторії.') }}
    </q-banner>

    <div class="medlink-card">
      <q-markup-table data-guide-id="concl-tpl-table" flat dense>
        <thead><tr><th class="text-left">{{ $tr('Код') }}</th><th class="text-left">{{ $tr('Назва') }}</th><th class="text-left">{{ $tr('Текст') }}</th><th class="text-left">{{ $tr('Профіль') }}</th><th class="text-left">{{ $tr('Стан') }}</th><th></th></tr></thead>
        <tbody>
          <tr v-for="t in items" :key="t.id" :class="{ 'text-grey-6': !t.isActive }" :data-testid="`conclTpl-${t.code}`">
            <td>{{ t.code }}</td>
            <td>{{ t.name }}</td>
            <td style="max-width: 420px; white-space: normal">{{ short(t.text) }}</td>
            <td>{{ t.profileName || t.serviceName || '—' }}</td>
            <td><q-badge :color="t.isActive ? 'positive' : 'grey-6'" :label="t.isActive ? $tr('Діє') : $tr('Вимкнено')" /></td>
            <td class="text-right">
              <q-btn v-if="canWrite" flat dense round size="sm" icon="edit" color="primary" :data-testid="`conclTplEdit-${t.code}`" @click="openForm(t)"><q-tooltip>{{ $tr('Редагувати') }}</q-tooltip></q-btn>
              <q-btn v-if="canDelete" flat dense round size="sm" icon="delete" color="grey-7" :data-testid="`conclTplDelete-${t.code}`" @click="askRemove(t)"><q-tooltip>{{ $tr('Вилучити') }}</q-tooltip></q-btn>
            </td>
          </tr>
          <tr v-if="!items.length && !loading"><td colspan="6" class="text-grey-6">{{ $tr('Шаблонів ще немає{0}', [search ? (' ' + $tr('за цим пошуком')) : '']) }}</td></tr>
        </tbody>
      </q-markup-table>
      <loading-block v-if="loading && !items.length" />
    </div>

    <q-dialog v-model="formOpen" persistent>
      <q-card style="min-width: 560px; max-width: 96vw" data-testid="conclTplForm">
        <q-card-section class="row items-center bg-primary text-white q-py-sm">
          <div class="text-subtitle1 text-weight-bold">{{ form.id ? $tr('Шаблон висновку') : $tr('Новий шаблон висновку') }}</div><q-space /><q-btn flat round dense icon="close" v-close-popup />
        </q-card-section>
        <q-card-section class="q-gutter-y-sm" style="max-height: 70vh; overflow: auto">
          <q-input data-guide-id="concl-tpl-name" v-model="form.name" outlined dense :label="$tr('Назва *')" maxlength="256" data-testid="conclTplName" />
          <q-input v-model="form.code" outlined dense :label="$tr('Код')" :hint="$tr('Якщо порожньо — буде присвоєно автоматично')" maxlength="32" data-testid="conclTplCode" />
          <q-input data-guide-id="concl-tpl-text" v-model="form.text" outlined dense type="textarea" autogrow :label="$tr('Текст висновку *')" maxlength="4000" counter data-testid="conclTplText" />
          <q-select v-model="form.profileId" :options="profileOptions" option-value="id" option-label="name" emit-value map-options clearable outlined dense :label="$tr('Профіль (необов\'язково)')" :hint="$tr('Шаблон пропонується першим для замовлень цього профілю')" data-testid="conclTplProfile" />
          <q-toggle v-model="form.isActive" color="positive" :label="$tr('Діє')" data-testid="conclTplActive" />
          <div v-if="formError" class="text-negative">{{ formError }}</div>
        </q-card-section>
        <q-card-actions align="right" class="bg-grey-1">
          <q-btn flat :label="$tr('Скасувати')" v-close-popup />
          <q-btn data-guide-id="concl-tpl-save" color="primary" icon="save" :label="$tr('Зберегти')" :loading="saving" data-testid="conclTplSave" @click="save" />
        </q-card-actions>
      </q-card>
    </q-dialog>
  </div>
</template>

<script>
import { tr as _tr } from '@/i18n';
import apiMixin from '../../mixins/apiMixin';
import { getOperationAccessLevel } from '../../services/securityService';

export default {
  name: 'ConclusionTemplatesPage',
  mixins: [apiMixin],
  data () {
    return { items: [], loading: false, search: '', includeInactive: false, formOpen: false, form: {}, formError: '', saving: false, profileOptions: [] };
  },
  computed: {
    rights () { return this.$store.state.context.rights; },
    canWrite () { return getOperationAccessLevel(this.rights, 'ConclusionTemplateEdit') > 0; },
    canDelete () { return getOperationAccessLevel(this.rights, 'ConclusionTemplateDelete') > 0; }
  },
  created () { this.load(); this.loadProfiles(); },
  methods: {
    async load () {
      this.loading = true;
      const res = await this.callApi(() => this.$api.conclusionTemplates({ search: this.search || undefined, includeInactive: this.includeInactive || undefined }));
      if (res) this.items = this.asList(res);
      this.loading = false;
    },
    async loadProfiles () {
      try { this.profileOptions = this.asList(await this.$api.dictList('profiles', { pageSize: 500 })).map(p => ({ id: p.id, name: p.name || p.code })); } catch (e) { this.profileOptions = []; }
    },
    short (t) { return t && t.length > 160 ? `${t.slice(0, 160)}…` : t; },
    openForm (t) {
      this.formError = '';
      this.form = t
        ? { id: t.id, name: t.name, code: t.code, text: t.text, profileId: t.profileId || null, isActive: t.isActive }
        : { id: null, name: '', code: '', text: '', profileId: null, isActive: true };
      this.formOpen = true;
    },
    async save () {
      const f = this.form;
      if (!f.name || !f.name.trim()) { this.formError = _tr('Вкажіть назву шаблону'); return; }
      if (!f.text || !f.text.trim()) { this.formError = _tr('Вкажіть текст висновку'); return; }
      this.saving = true; this.formError = '';
      try {
        await this.$api.saveConclusionTemplate(f.id, { name: f.name, code: f.code || null, text: f.text, profileId: f.profileId || '', isActive: f.isActive });
        this.notifyOk(f.id ? _tr('Шаблон збережено') : _tr('Шаблон створено'));
        this.formOpen = false; this.load();
      } catch (e) { this.formError = e.userMessage || _tr('Помилка збереження'); } finally { this.saving = false; }
    },
    askRemove (t) {
      this.$q.dialog({ title: _tr('Вилучити шаблон висновку?'), message: _tr('Шаблон «{0}» буде вилучено зі списку. Раніше збережені висновки не змінюються.', [t.name]), cancel: _tr('Скасувати'), ok: _tr('Вилучити') })
        .onOk(async () => { try { await this.$api.deleteConclusionTemplate(t.id); this.notifyOk(_tr('Шаблон вилучено')); this.load(); } catch (e) { this.notifyError(e); } });
    }
  }
};
</script>
