<template>
  <q-dialog :value="value" persistent @input="v => $emit('input', v)" @show="load">
    <q-card style="min-width: 640px; max-width: 96vw" data-testid="conclusionDialog">
      <q-card-section class="row items-center bg-primary text-white q-py-sm">
        <div class="text-subtitle1 text-weight-bold">{{ $tr('Висновок діагностичного звіту') }}</div><q-space /><q-btn flat round dense icon="close" @click="$emit('input', false)" />
      </q-card-section>
      <q-card-section v-if="state" class="q-gutter-y-sm" style="max-height: 72vh; overflow: auto">
        <q-banner v-if="state.locked" dense rounded class="bg-orange-1 text-grey-9" data-testid="conclusionLocked">{{ $tr('Звіт уже відправлено в ЄСОЗ — висновок змінити не можна. Для виправлення анулюйте звіт.') }}</q-banner>

        <template v-if="state.enabled">
          <div class="row items-center q-gutter-sm">
            <q-btn-dropdown data-guide-id="concl-pick-template" outline dense color="primary" icon="description" :label="$tr('Шаблон висновку')" :disable="state.locked" data-testid="conclusionPickTemplate">
              <q-list dense style="min-width: 320px">
                <q-item class="q-pa-xs"><q-input v-model="tplSearch" dense outlined clearable :placeholder="$tr('Пошук за назвою')" style="width: 100%" data-testid="conclusionTplSearch" @click.stop /></q-item>
                <q-item v-for="t in shownTemplates" :key="t.id" v-close-popup clickable :data-testid="`conclusionTpl-${t.code}`" @click="useTemplate(t)">
                  <q-item-section><q-item-label>{{ t.name }}</q-item-label><q-item-label caption>{{ short(t.text) }}</q-item-label></q-item-section>
                </q-item>
                <q-item v-if="!shownTemplates.length"><q-item-section class="text-grey-6">{{ $tr('Шаблонів немає') }}</q-item-section></q-item>
              </q-list>
            </q-btn-dropdown>
            <q-btn data-guide-id="concl-add-indicators" outline dense color="primary" icon="checklist" :label="$tr('Додати результати показників')" :disable="state.locked" data-testid="conclusionAddIndicators" @click="indicatorsOpen = !indicatorsOpen" />
            <q-btn data-guide-id="concl-reset-auto" flat dense color="grey-8" icon="auto_fix_high" :label="$tr('Автоформування')" :disable="state.locked" data-testid="conclusionResetAuto" @click="resetAuto" />
            <q-badge :color="source === 'AUTO' ? 'grey-6' : 'primary'" :label="sourceLabel" data-testid="conclusionSource" />
          </div>

          <div v-if="indicatorsOpen" class="q-pa-sm bg-grey-1 rounded-borders" data-testid="conclusionIndicators">
            <div class="text-caption text-grey-8 q-mb-xs">{{ $tr('Оберіть показники — їх результати будуть додані текстом у висновок') }}</div>
            <div v-for="i in state.indicators" :key="i.code" class="row items-center">
              <q-checkbox v-model="picked" :val="i.code" dense :disable="!i.hasResult" :label="i.name" :data-testid="`conclusionInd-${i.code}`" />
              <span class="text-caption text-grey-7 q-ml-sm">{{ i.hasResult ? i.line : $tr('ще без результату') }}</span>
            </div>
            <div class="q-mt-sm"><q-btn dense unelevated color="primary" icon="playlist_add" :label="$tr('Додати до висновку')" :disable="!picked.length" :loading="busy" data-testid="conclusionInsertIndicators" @click="insertIndicators" /></div>
          </div>

          <q-input data-guide-id="concl-text" v-model="text" outlined dense type="textarea" autogrow maxlength="4000" counter :label="$tr('Висновок')" :readonly="state.locked"
            :placeholder="state.autoText || ''" :hint="$tr('Порожньо — у звіт іде автоматичний висновок з результатів')" data-testid="conclusionText" @input="onType" />
        </template>
        <template v-else>
          <q-banner dense rounded class="bg-blue-1 text-grey-9" data-testid="conclusionAutoOnly">{{ $tr('Ручний висновок вимкнено в налаштуваннях клініки. У звіт іде автоматичний висновок:') }}</q-banner>
          <div class="q-pa-sm bg-grey-1 rounded-borders" data-testid="conclusionAutoText">{{ state.autoText || '—' }}</div>
        </template>

        <div class="row q-col-gutter-sm">
          <div class="col-12 col-md-6">
            <q-select data-guide-id="concl-performer" v-model="performerId" :options="employeeOptions" option-value="id" option-label="label" emit-value map-options clearable outlined dense :disable="state.locked || !employees.length"
              :label="$tr('Виконавець діагностики')" :hint="performerHint" data-testid="conclusionPerformer" />
          </div>
          <div class="col-12 col-md-6">
            <q-select data-guide-id="concl-interpreter" v-model="interpreterId" :options="employeeOptions" option-value="id" option-label="label" emit-value map-options clearable outlined dense :disable="state.locked || !employees.length"
              :label="$tr('Інтерпретатор результатів')" :hint="interpreterHint" data-testid="conclusionInterpreter" />
          </div>
        </div>
        <div v-if="error" class="text-negative" data-testid="conclusionError">{{ error }}</div>
      </q-card-section>
      <q-card-section v-else class="text-grey-7">{{ $tr('Завантаження…') }}</q-card-section>
      <q-card-actions align="right" class="bg-grey-1">
        <q-btn flat :label="$tr('Закрити')" @click="$emit('input', false)" />
        <q-btn data-guide-id="concl-save" v-if="canSave" color="primary" icon="save" :label="$tr('Зберегти')" :disable="!state || state.locked" :loading="busy" data-testid="conclusionSave" @click="save" />
      </q-card-actions>
    </q-card>
  </q-dialog>
</template>

<script>
import { tr as _tr } from '@/i18n';
import { getOperationAccessLevel } from '../../services/securityService';

export default {
  name: 'ConclusionDialog',
  props: { value: { type: Boolean, default: false }, orderId: { type: String, required: true } },
  data () {
    return { state: null, text: '', source: 'AUTO', templateId: null, indicatorCodes: [], picked: [], indicatorsOpen: false, tplSearch: '', performerId: null, interpreterId: null, employees: [], busy: false, error: '' };
  },
  computed: {
    canSave () { return getOperationAccessLevel(this.$store.state.context.rights, 'OrderConclusionSave') > 0; },
    shownTemplates () {
      const q = (this.tplSearch || '').trim().toLowerCase();
      return ((this.state && this.state.templates) || []).filter(t => !q || t.name.toLowerCase().includes(q) || t.code.toLowerCase().includes(q));
    },
    sourceLabel () { return { AUTO: _tr('Автоформування'), MANUAL: _tr('Вільний текст'), TEMPLATE: _tr('Шаблон'), INDICATORS: _tr('Показники') }[this.source] || this.source; },
    employeeOptions () { return this.employees.map(e => ({ id: e.id, label: `${e.fullName}${e.position ? ' · ' + e.position : ''}` })); },
    performerHint () { return this.performerId ? '' : _tr('Не вказано — той, хто вводив результати'); },
    interpreterHint () { const d = this.state && this.state.defaultInterpreter; return this.interpreterId ? '' : _tr('Не вказано — поточний користувач{0}', [d && d.name ? ': ' + d.name : '']); }
  },
  watch: { orderId () { this.state = null; } },
  methods: {
    short (t) { return t && t.length > 90 ? `${t.slice(0, 90)}…` : t; },
    async load () {
      this.error = ''; this.picked = []; this.indicatorsOpen = false;
      try {
        const s = await this.$api.orderConclusion(this.orderId);
        this.state = s;
        this.source = s.source; this.text = s.text || ''; this.templateId = s.templateId; this.indicatorCodes = s.indicatorCodes || [];
        this.performerId = s.performer && s.performer.id; this.interpreterId = s.interpreter && s.interpreter.id;
      } catch (e) { this.error = e.userMessage || _tr('Не вдалося завантажити висновок'); }
      try { this.employees = (await this.$api.getEmployees()) || []; } catch (e) { this.employees = []; }
    },
    onType () { if (this.source === 'AUTO' || this.source === 'TEMPLATE' || this.source === 'INDICATORS') this.source = 'MANUAL'; },
    useTemplate (t) { this.text = t.text; this.source = 'TEMPLATE'; this.templateId = t.id; this.indicatorCodes = []; },
    async insertIndicators () {
      this.busy = true; this.error = '';
      try {
        const r = await this.$api.conclusionIndicatorsText(this.orderId, this.picked);
        this.text = this.text && this.text.trim() ? `${this.text.trim()}\n${r.text}` : r.text;
        this.source = 'INDICATORS'; this.indicatorCodes = [...this.picked]; this.templateId = null; this.indicatorsOpen = false;
      } catch (e) { this.error = e.userMessage || _tr('Не вдалося сформувати текст'); } finally { this.busy = false; }
    },
    resetAuto () { this.text = ''; this.source = 'AUTO'; this.templateId = null; this.indicatorCodes = []; },
    async save () {
      this.busy = true; this.error = '';
      const body = { performerEmployeeId: this.performerId || '', interpreterEmployeeId: this.interpreterId || '' };
      if (this.state.enabled) {
        const hasText = this.text && this.text.trim();
        body.source = hasText ? this.source : 'AUTO';
        if (hasText) {
          body.text = this.text;
          if (this.source === 'TEMPLATE') body.templateId = this.templateId;
          if (this.source === 'INDICATORS') body.indicatorCodes = this.indicatorCodes;
        }
      }
      try {
        this.state = await this.$api.saveOrderConclusion(this.orderId, body);
        this.$q.notify({ type: 'positive', message: _tr('Висновок збережено') });
        this.$emit('saved', this.state);
        this.$emit('input', false);
      } catch (e) { this.error = e.userMessage || _tr('Не вдалося зберегти висновок'); } finally { this.busy = false; }
    }
  }
};
</script>
