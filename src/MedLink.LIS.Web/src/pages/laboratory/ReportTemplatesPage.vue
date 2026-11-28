<template>
  <div data-testid="reportTemplatesPage">
    <page-header :title="$tr('Шаблони бланків результатів')" icon="fas fa-file-alt" :breadcrumbs="[{ label: $tr('Довідники') }, { label: $tr('Шаблони бланків') }]">
      <q-btn flat dense color="primary" icon="refresh" :label="$tr('Оновити')" :loading="loading" @click="load" />
    </page-header>
    <api-error-banner v-if="apiError && !apiOffline" :message="apiError" :retryable="apiErrorRetryable" @retry="load" @dismiss="apiError = null" />
    <q-banner v-if="!canCreate && !canUpdate && !canActivate && !canDelete" dense rounded class="bg-blue-1 text-grey-9 q-mb-md" data-testid="tplReadOnly">
      <template v-slot:avatar><q-icon name="visibility" color="primary" /></template>
      {{ $tr('Режим перегляду: бланки змінює адміністратор лабораторії.') }}
    </q-banner>

    <div v-for="g in groups" :key="g.variant" class="medlink-card q-mb-md" :data-testid="`tplGroup-${g.variant}`">
      <div class="medlink-card__title">
        <span><q-icon name="description" class="q-mr-xs" />{{ g.label }}</span>
        <span>
          <q-btn v-if="canCreate" dense unelevated color="primary" icon="add" :label="$tr('Нова версія')" :data-testid="`tplNew-${g.variant}`" @click="openForm(null, g.variant)" />
        </span>
      </div>
      <q-markup-table flat dense>
        <thead><tr><th class="text-left">{{ $tr('Версія') }}</th><th class="text-left">{{ $tr('Назва') }}</th><th class="text-left">{{ $tr('Заголовок') }}</th><th class="text-left">{{ $tr('Мови') }}</th><th class="text-left">{{ $tr('Статус') }}</th><th class="text-right">{{ $tr('Дії') }}</th></tr></thead>
        <tbody>
          <tr v-for="t in g.items" :key="t.id" :class="{ 'text-grey-6': !t.isActive }">
            <td>{{ t.version }}</td>
            <td>{{ t.name }}</td>
            <td>{{ t.title || $tr('за замовчуванням') }}</td>
            <td>{{ langLabel(t.languages) }}</td>
            <td><q-badge :color="t.isActive ? 'positive' : 'grey-6'" :label="t.isActive ? $tr('Діє') : $tr('Неактивна')" /></td>
            <td class="text-right">
              <q-btn v-if="canUpdate" flat dense round size="sm" icon="edit" color="primary" :data-testid="`tplEdit-${t.id}`" @click="openForm(t)"><q-tooltip>{{ $tr('Реквізити') }}</q-tooltip></q-btn>
              <q-btn v-if="!t.isActive && canActivate" flat dense round size="sm" icon="check_circle" color="positive" :data-testid="`tplActivate-${t.id}`" @click="activate(t)"><q-tooltip>{{ $tr('Зробити діючою') }}</q-tooltip></q-btn>
              <q-btn v-if="!t.isActive && canDelete" flat dense round size="sm" icon="delete" color="grey-7" :data-testid="`tplDelete-${t.id}`" @click="askRemove(t)"><q-tooltip>{{ $tr('Вилучити версію') }}</q-tooltip></q-btn>
            </td>
          </tr>
          <tr v-if="!g.items.length"><td colspan="6" class="text-grey-6">{{ $tr('Версій ще немає') }}</td></tr>
        </tbody>
      </q-markup-table>
    </div>

    <q-dialog v-model="formOpen" persistent>
      <q-card style="min-width: 560px; max-width: 96vw" data-testid="tplForm">
        <q-card-section class="row items-center bg-primary text-white q-py-sm">
          <div class="text-subtitle1 text-weight-bold">{{ form.id ? $tr('Реквізити бланка') : $tr('Нова версія бланка') }}</div><q-space /><q-btn flat round dense icon="close" v-close-popup />
        </q-card-section>
        <q-card-section class="q-gutter-y-sm" style="max-height: 70vh; overflow: auto">
          <q-input v-model="form.name" outlined dense :label="$tr('Назва версії')" data-testid="tplName" />
          <q-input v-model="form.title" outlined dense :label="$tr('Заголовок бланка')" :hint="$tr('Якщо порожньо — стандартний заголовок')" data-testid="tplTitle" />
          <q-input v-model="form.headerNote" outlined dense type="textarea" autogrow :label="$tr('Примітка в шапці (адреса, ліцензія тощо)')" data-testid="tplHeader" />
          <q-input v-model="form.footerText" outlined dense type="textarea" autogrow :label="$tr('Підвал бланка')" data-testid="tplFooter" />
          <div>
            <div class="text-caption text-grey-8">{{ $tr('Мови бланка') }}</div>
            <q-option-group v-model="form.langs" type="checkbox" inline :options="langOptions" />
          </div>
          <q-input v-model="form.note" outlined dense :label="$tr('Примітка до версії (внутрішня)')" />
          <q-toggle v-if="!form.id && canActivate" v-model="form.activate" :label="$tr('Одразу зробити діючою')" color="positive" />
          <div v-if="formError" class="text-negative">{{ formError }}</div>
        </q-card-section>
        <q-card-actions align="right" class="bg-grey-1">
          <q-btn flat :label="$tr('Скасувати')" v-close-popup />
          <q-btn color="primary" icon="save" :label="$tr('Зберегти')" :loading="saving" data-testid="tplSave" @click="save" />
        </q-card-actions>
      </q-card>
    </q-dialog>
  </div>
</template>

<script>
import { tr as _tr } from '@/i18n';
import apiMixin from '../../mixins/apiMixin';
import { getOperationAccessLevel } from '../../services/securityService';

const VARIANTS = [
  { variant: 'final', label: _tr('Основний бланк') },
  { variant: 'preliminary', label: _tr('Попередній бланк') },
  { variant: 'cito', label: _tr('Терміновий бланк') }
];

export default {
  name: 'ReportTemplatesPage',
  mixins: [apiMixin],
  data () {
    return {
      items: [], loading: false, formOpen: false, form: {}, formError: '', saving: false,
      langOptions: [{ label: _tr('Українська'), value: 'uk' }, { label: _tr('Англійська'), value: 'en' }]
    };
  },
  computed: {
    rights () { return this.$store.state.context.rights; },
    canCreate () { return getOperationAccessLevel(this.rights, 'ReportTemplateCreate') > 0; },
    canUpdate () { return getOperationAccessLevel(this.rights, 'ReportTemplateUpdate') > 0; },
    canActivate () { return getOperationAccessLevel(this.rights, 'ReportTemplateActivate') > 0; },
    canDelete () { return getOperationAccessLevel(this.rights, 'ReportTemplateDelete') > 0; },
    groups () { return VARIANTS.map(v => ({ ...v, items: this.items.filter(t => t.variant === v.variant) })); }
  },
  created () { this.load(); },
  methods: {
    async load () {
      this.loading = true;
      const res = await this.callApi(() => this.$api.reportTemplates());
      if (res) this.items = this.asList(res);
      this.loading = false;
    },
    langLabel (l) { const a = String(l || 'uk').split(',').map(x => x.trim()); return a.map(x => (x === 'en' ? _tr('англ.') : _tr('укр.'))).join(' + '); },
    openForm (t, variant) {
      this.formError = '';
      this.form = t
        ? { id: t.id, variant: t.variant, name: t.name, title: t.title || '', headerNote: t.headerNote || '', footerText: t.footerText || '', langs: String(t.languages || 'uk').split(',').map(x => x.trim()).filter(Boolean), note: t.note || '' }
        : { id: null, variant, name: '', title: '', headerNote: '', footerText: '', langs: ['uk'], note: '', activate: false };
      this.formOpen = true;
    },
    async save () {
      const f = this.form;
      if (!f.langs || !f.langs.length) { this.formError = _tr('Оберіть хоча б одну мову'); return; }
      this.saving = true; this.formError = '';
      try {
        const body = { variant: f.variant, name: f.name || null, title: f.title || null, headerNote: f.headerNote || null, footerText: f.footerText || null, languages: f.langs.join(','), note: f.note || null, activate: !!f.activate };
        await this.$api.saveReportTemplate(f.id, body);
        this.notifyOk(f.id ? _tr('Реквізити бланка збережено') : _tr('Нову версію бланка створено'));
        this.formOpen = false; this.load();
      } catch (e) { this.formError = e.userMessage || _tr('Помилка збереження'); } finally { this.saving = false; }
    },
    async activate (t) {
      try { await this.$api.activateReportTemplate(t.id); this.notifyOk(_tr('Версію {0} зроблено діючою', [t.version])); this.load(); } catch (e) { this.notifyError(e); }
    },
    askRemove (t) {
      this.$q.dialog({ title: _tr('Вилучити версію бланка?'), message: _tr('Версія {0} «{1}» буде вилучена остаточно.', [t.version, t.name]), cancel: _tr('Скасувати'), ok: _tr('Вилучити') })
        .onOk(async () => { try { await this.$api.deleteReportTemplate(t.id); this.notifyOk(_tr('Версію вилучено')); this.load(); } catch (e) { this.notifyError(e); } });
    }
  }
};
</script>
