<template>
  <div class="culture-card" data-testid="cultureCard">
    <page-header :title="culture ? cultureTitle(culture) : $tr('Картка посіву')" icon="fas fa-bacterium" show-subtitle :subtitle="culture ? [culture.specimenLocus, culture.patientName].filter(Boolean).join(' · ') : ''" :breadcrumbs="[{ label: $tr('Мікробіологія'), to: { name: 'lab-microbiology' } }, { label: $tr('Посів') }]">
      <template v-slot:title-after><status-chip v-if="culture" :value="culture.status" type="culture" icon /></template>
      <q-btn flat dense color="primary" icon="refresh" :loading="loading" @click="load" />
      <q-btn data-guide-id="microbiology-report" outline dense color="primary" icon="description" :label="$tr('Протокол')" :disable="!culture" @click="openReport" />
      <q-btn data-guide-id="microbiology-edit" outline dense color="primary" icon="edit" :label="$tr('Редагувати')" :disable="!culture" @click="editOpen = true" />
      <q-btn unelevated dense color="purple-6" icon="add" :label="$tr('Додати ізолят')" :disable="!culture" data-testid="isolateAdd" @click="openIsolate(null)" />
    </page-header>

    <api-error-banner v-if="apiError && !apiOffline" :message="apiError" @retry="load" />

    <div v-if="culture" class="row q-col-gutter-md">
      <div class="col-12 col-md-4">
        <div class="medlink-card q-pa-md">
          <div class="section-title">{{ $tr('Посів') }}</div>
          <q-markup-table dense flat>
            <tbody>
              <tr><td class="text-grey-7">{{ $tr('Пацієнт') }}</td><td><b>{{ culture.patientName || '—' }}</b></td></tr>
              <tr><td class="text-grey-7">{{ $tr('Замовлення') }}</td><td>{{ culture.orderNumber || '—' }}</td></tr>
              <tr><td class="text-grey-7">{{ $tr('Проба') }}</td><td class="mono">{{ culture.barcode || '—' }}</td></tr>
              <tr><td class="text-grey-7">{{ $tr('Локус') }}</td><td>{{ culture.specimenLocus || '—' }}</td></tr>
              <tr><td class="text-grey-7">{{ $tr('Середовище') }}</td><td>{{ culture.cultureMedium || '—' }}</td></tr>
              <tr><td class="text-grey-7">{{ $tr('Інкубація з') }}</td><td>{{ culture.incubationStart | datetime }}</td></tr>
              <tr><td class="text-grey-7">{{ $tr('Ріст') }}</td><td><q-badge v-if="culture.growthDetected != null" :color="culture.growthDetected ? 'deep-orange-6' : 'positive'" :label="culture.growthDetected ? $tr('є ріст') : $tr('росту немає')" /><span v-else class="text-grey-6">{{ $tr('в інкубації') }}</span> {{ [culture.growthIntensityLabel, culture.cfuPerMl].filter(Boolean).join(' · ') }}</td></tr>
              <tr v-if="culture.preliminaryReport"><td class="text-grey-7">{{ $tr('Попередній висновок') }}</td><td>{{ culture.preliminaryReport }}</td></tr>
            </tbody>
          </q-markup-table>
          <template v-if="transitions.length">
            <div class="section-title q-mt-md">{{ $tr('Статус') }}</div>
            <div class="row q-gutter-xs">
              <q-btn v-for="a in transitions" :key="a.action" dense size="sm" outline :color="statusColor(a.toStatus)" :label="a.label" no-caps :data-testid="`cultureAction-${a.action}`" @click="transition(a)" />
            </div>
          </template>
        </div>
      </div>

      <div class="col-12 col-md-8">
        <div data-guide-id="microbiology-isolate" v-for="iso in isolates" :key="iso.id" class="medlink-card q-mb-md" :data-testid="`isolate-${iso.id}`">
          <div class="medlink-card__title">
            <span><q-icon name="coronavirus" color="purple-6" class="q-mr-xs" /><b>{{ iso.organismName || iso.organismLatin || organismName(iso.organismId) }}</b>
              <i v-if="iso.organismName && iso.organismLatin" class="text-grey-7 q-ml-xs">{{ iso.organismLatin }}</i>
              <span class="text-grey-7 q-ml-sm">{{ iso.quantitativeCount || '' }}</span>
              <q-badge v-for="ph in (iso.phenotypes || [])" :key="ph" color="negative" :label="ph" class="q-ml-xs" />
            </span>
            <span>
              <q-btn data-guide-id="microbiology-susc-add" flat dense round size="sm" icon="add" color="primary" @click="openSusc(iso)"><q-tooltip>{{ $tr('Додати антибіотик') }}</q-tooltip></q-btn>
              <q-btn flat dense round size="sm" icon="edit" color="primary" @click="openIsolate(iso)" />
              <q-btn flat dense round size="sm" icon="delete" color="grey-7" @click="askDeleteIsolate(iso)" />
            </span>
          </div>
          <q-table :data="suscRows(iso)" :columns="suscColumns" dense flat hide-pagination :pagination="{ rowsPerPage: 0 }" row-key="id" :no-data-label="$tr('Антибіотикограма ще не внесена')" :data-testid="`susc-${iso.id}`">
            <template v-slot:body-cell-antibiotic="props"><q-td :props="props">{{ props.row.antibioticName || antibioticName(props.row.antibioticId) }}<span v-if="props.row.group" class="text-caption text-grey-6 q-ml-xs">{{ props.row.group }}</span></q-td></template>
            <template v-slot:body-cell-method="props"><q-td :props="props">{{ methodLabel(props.row) }}</q-td></template>
            <template v-slot:body-cell-value="props"><q-td :props="props" class="text-right">{{ valueText(props.row) }}</q-td></template>
            <template v-slot:body-cell-breakpoints="props"><q-td :props="props" class="text-caption text-grey-7">{{ props.row.ruleComment || '' }}</q-td></template>
            <template v-slot:body-cell-sir="props"><q-td :props="props" class="text-center"><span data-guide-id="microbiology-sir" class="sir-chip" :class="`sir-${props.row.interpretation}`" :data-testid="`sir-${props.row.antibioticId}`">{{ props.row.interpretation || '?' }}<q-tooltip v-if="props.row.interpretationLabel">{{ props.row.interpretationLabel }}</q-tooltip></span></q-td></template>
            <template v-slot:body-cell-actions="props"><q-td :props="props" class="text-right"><q-btn data-guide-id="dicttests-del-confirm" flat dense round size="sm" icon="delete" color="grey-7" @click="deleteSusc(props.row)" /></q-td></template>
          </q-table>
        </div>
        <div v-if="!isolates.length" class="medlink-card"><empty-state :title="$tr('Ізолятів ще немає')" icon="coronavirus" :hint="$tr('Додайте ідентифікований мікроорганізм та внесіть антибіотикограму')" /></div>
      </div>
    </div>
    <div v-else-if="loading" class="text-center q-pa-xl"><q-spinner color="primary" size="40px" /></div>

    <!-- Ізолят -->
    <q-dialog v-model="isolateOpen" persistent>
      <q-card style="min-width: 520px" data-testid="isolateDialog">
        <q-card-section class="row items-center bg-purple-6 text-white q-py-sm"><q-icon name="coronavirus" class="q-mr-sm" /><div class="text-subtitle1 text-weight-bold">{{ isolateForm.id ? $tr('Ізолят') : $tr('Новий ізолят') }}</div><q-space /><q-btn flat round dense icon="close" v-close-popup /></q-card-section>
        <q-card-section class="q-gutter-y-sm">
          <q-select v-model="isolateForm.organismId" outlined dense :label="$tr('Мікроорганізм *')" :options="organismOptions" emit-value map-options use-input input-debounce="0" @filter="filterOrganisms" data-testid="organismSelect" />
          <q-input v-model="isolateForm.quantitativeCount" outlined dense :label="$tr('КУО/мл')" data-testid="isolateCount" />
          <q-input v-model="isolateForm.colonyMorphology" outlined dense :label="$tr('Морфологія колоній')" />
          <q-toggle v-model="isolateForm.isClinicallySignificant" :label="$tr('Клінічно значущий')" color="purple-6" />
          <div v-if="isolateError" class="text-negative">{{ isolateError }}</div>
        </q-card-section>
        <q-card-actions align="right" class="bg-grey-1"><q-btn flat :label="$tr('Скасувати')" v-close-popup /><q-btn color="purple-6" icon="save" :label="$tr('Зберегти')" :loading="saving" :disable="!isolateForm.organismId" data-testid="isolateSave" @click="saveIsolate" /></q-card-actions>
      </q-card>
    </q-dialog>

    <!-- Чутливість -->
    <q-dialog v-model="suscOpen" persistent>
      <q-card style="min-width: 520px" data-testid="suscDialog">
        <q-card-section class="row items-center bg-primary text-white q-py-sm"><q-icon name="science" class="q-mr-sm" /><div class="text-subtitle1 text-weight-bold">{{ $tr('Антибіотикограма — {0}', [activeIsolate && (activeIsolate.organismName || organismName(activeIsolate.organismId))]) }}</div><q-space /><q-btn flat round dense icon="close" v-close-popup /></q-card-section>
        <q-card-section class="q-gutter-y-sm">
          <q-select v-model="suscForm.antibioticId" outlined dense :label="$tr('Антибіотик *')" :options="antibioticOptions" emit-value map-options use-input input-debounce="0" @filter="filterAntibiotics" data-testid="antibioticSelect" />
          <q-btn-toggle data-testid="suscMethodToggle" v-model="suscForm.method" spread no-caps toggle-color="primary" :options="[{ value: 'DISK', label: $tr('Диск-дифузія (зона, мм)') }, { value: 'MIC', label: $tr('МІК (мг/л)') }]" />
          <q-input v-if="suscForm.method === 'DISK'" v-model="suscForm.zoneMm" outlined dense :label="$tr('Зона затримки росту, мм *')" inputmode="decimal" autofocus data-testid="zoneInput" @keyup.enter="saveSusc" />
          <q-input v-else v-model="suscForm.mic" outlined dense :label="$tr('МІК, мг/л *')" inputmode="decimal" autofocus data-testid="micInput" @keyup.enter="saveSusc" />
          <div v-if="suscError" class="text-negative">{{ suscError }}</div>
        </q-card-section>
        <q-card-actions align="right" class="bg-grey-1"><q-btn flat :label="$tr('Скасувати')" v-close-popup /><q-btn color="primary" icon="save" :label="$tr('Інтерпретувати та зберегти')" :loading="saving" :disable="!suscForm.antibioticId || !(suscForm.method === 'DISK' ? suscForm.zoneMm : suscForm.mic)" data-testid="suscSave" @click="saveSusc" /></q-card-actions>
      </q-card>
    </q-dialog>

    <culture-dialog v-model="editOpen" :culture="culture" @saved="load" />
    <html-preview-dialog v-model="reportOpen" :title="$tr('Протокол бактеріологічного дослідження')" :html="reportHtml" :url="culture ? $api.cultureReportUrl(culture.id) : ''" :loading="reportLoading" :error="reportError" @retry="openReport" />
    <confirm-dialog v-model="deleteIsolateOpen" :title="$tr('Видалити ізолят')" :message="$tr('Ізолят разом із антибіотикограмою буде видалено.')" :ok-label="$tr('Видалити')" color="negative" icon="delete" @confirm="doDeleteIsolate" />
  </div>
</template>

<script>
import { tr as _tr } from '@/i18n';
import apiMixin from '../../../mixins/apiMixin';
import CultureDialog from './CultureDialog.vue';
import HtmlPreviewDialog from '../../../components/common/HtmlPreviewDialog.vue';
import { CULTURE_STATUS } from '../../../utils/statuses';
import { formatNumber, parseDecimal } from '../../../utils/format';
import { cultureRef, suscRows } from '../../../utils/displayNames';

export default {
  name: 'CultureCard',
  mixins: [apiMixin],
  components: { CultureDialog, HtmlPreviewDialog },
  props: { id: { type: String, required: true } },
  data () {
    return {
      culture: null,
      isolateOpen: false, suscOpen: false, editOpen: false, reportOpen: false, deleteIsolateOpen: false,
      isolateForm: {}, isolateError: '', suscForm: {}, suscError: '', saving: false, activeIsolate: null,
      organismFilter: '', antibioticFilter: '',
      reportHtml: '', reportLoading: false, reportError: '',
      suscColumns: [
        { name: 'antibiotic', label: _tr('Антибіотик'), align: 'left' },
        { name: 'method', label: _tr('Метод'), align: 'left' },
        { name: 'value', label: _tr('Значення'), align: 'right' },
        { name: 'breakpoints', label: _tr('Примітка'), align: 'left' },
        { name: 'sir', label: 'S/I/R', align: 'center' },
        { name: 'actions', label: '', align: 'right' }
      ]
    };
  },
  computed: {
    isolates () { return (this.culture && this.culture.isolates) || []; },
    // переходи статусу з машини станів сервера (лише ті, що дозволені ролі)
    transitions () { return ((this.culture && this.culture.allowedActions) || []).filter(a => a.toStatus); },
    organisms () { return this.$store.getters['dictionaries/items']('organisms'); },
    antibiotics () { return this.$store.getters['dictionaries/items']('antibiotics'); },
    organismOptions () { const f = this.organismFilter.toLowerCase(); return this.organisms.filter(o => !f || `${o.name} ${o.code || ''}`.toLowerCase().includes(f)).map(o => ({ value: o.id, label: o.name })); },
    antibioticOptions () { const f = this.antibioticFilter.toLowerCase(); return this.antibiotics.filter(a => !f || `${a.name} ${a.code || ''}`.toLowerCase().includes(f)).map(a => ({ value: a.id, label: `${a.name}${a.code ? ' (' + a.code + ')' : ''}` })); }
  },
  created () { this.$store.dispatch('dictionaries/loadMany', ['organisms', 'antibiotics']); this.load(); },
  methods: {
    formatNumber,
    suscRows,
    cultureTitle (c) { const ref = cultureRef(c); return ref ? this.$tr('Посів {0}', [ref]) : this.$tr('Посів'); },
    statusLabel (s) { return (CULTURE_STATUS[s] || {}).label || s; },
    statusColor (s) { return (CULTURE_STATUS[s] || {}).color || 'grey'; },
    organismName (id) { const o = this.organisms.find(x => String(x.id) === String(id)); return o ? o.name : '—'; },
    antibioticName (id) { const a = this.antibiotics.find(x => String(x.id) === String(id)); return a ? a.name : '—'; },
    methodLabel (r) { return r.inferred ? _tr('за правилом') : r.method === 'MIC' ? _tr('МІК') : _tr('Диск-дифузія'); },
    valueText (r) {
      if (r.micValueMgL != null) return `${formatNumber(r.micValueMgL)} ${_tr('мг/л')}`;
      if (r.zoneDiameterMm != null) return `${formatNumber(r.zoneDiameterMm)} ${_tr('мм')}`;
      return '—';
    },
    async load () { const res = await this.callApi(() => this.$api.culture(this.id)); if (res) this.culture = res; },
    async transition (a) { try { await this.$api.cultureTransition(this.culture.id, { status: a.action }); this.notifyOk(a.label); this.load(); } catch (e) { this.notifyError(e); } },
    filterOrganisms (val, update) { update(() => { this.organismFilter = val || ''; }); },
    filterAntibiotics (val, update) { update(() => { this.antibioticFilter = val || ''; }); },
    openIsolate (iso) { this.activeIsolate = iso; this.isolateForm = iso ? { id: iso.id, organismId: iso.organismId, quantitativeCount: iso.quantitativeCount || '', colonyMorphology: iso.colonyMorphology || '', isClinicallySignificant: iso.isClinicallySignificant !== false } : { id: null, organismId: null, quantitativeCount: '', colonyMorphology: '', isClinicallySignificant: true }; this.isolateError = ''; this.isolateOpen = true; },
    async saveIsolate () {
      this.saving = true; this.isolateError = '';
      const body = { ...this.isolateForm }; delete body.id;
      try {
        if (this.isolateForm.id) await this.$api.updateIsolate(this.isolateForm.id, body); else await this.$api.addIsolate(this.culture.id, body);
        this.notifyOk(_tr('Ізолят збережено')); this.isolateOpen = false; this.load();
      } catch (e) { this.isolateError = e.userMessage || _tr('Помилка'); } finally { this.saving = false; }
    },
    askDeleteIsolate (iso) { this.activeIsolate = iso; this.deleteIsolateOpen = true; },
    async doDeleteIsolate () { try { await this.$api.deleteIsolate(this.activeIsolate.id); this.notifyOk(_tr('Ізолят видалено')); this.load(); } catch (e) { this.notifyError(e); } },
    openSusc (iso) { this.activeIsolate = iso; this.suscForm = { antibioticId: null, method: 'DISK', zoneMm: '', mic: '' }; this.suscError = ''; this.suscOpen = true; },
    async saveSusc () {
      this.saving = true; this.suscError = '';
      const body = { antibioticId: this.suscForm.antibioticId, method: this.suscForm.method === 'MIC' ? 'MIC' : 'DISK_DIFFUSION', zoneMm: this.suscForm.method === 'DISK' ? parseDecimal(this.suscForm.zoneMm) : null, mic: this.suscForm.method === 'MIC' ? parseDecimal(this.suscForm.mic) : null };
      try {
        const res = await this.$api.addSusceptibility(this.activeIsolate.id, body);
        const sir = res && (res.interpretation || res.sir);
        this.$q.notify({ type: sir === 'R' ? 'warning' : 'positive', message: `${this.antibioticName(body.antibioticId)}: ${sir || _tr('збережено')}${res && (res.phenotypes || []).length ? ' · ' + _tr('фенотип {0}', [res.phenotypes.join(', ')]) : ''}` });
        this.suscForm = { ...this.suscForm, antibioticId: null, zoneMm: '', mic: '' };
        this.load();
      } catch (e) { this.suscError = e.userMessage || _tr('Помилка'); } finally { this.saving = false; }
    },
    async deleteSusc (row) { try { await this.$api.deleteSusceptibility(row.id); this.notifyOk(_tr('Запис видалено')); this.load(); } catch (e) { this.notifyError(e); } },
    async openReport () {
      this.reportOpen = true; this.reportLoading = true; this.reportError = ''; this.reportHtml = '';
      try { this.reportHtml = await this.$api.cultureReport(this.culture.id); } catch (e) { this.reportError = e.userMessage || _tr('Не вдалося отримати протокол'); } finally { this.reportLoading = false; }
    }
  }
};
</script>
