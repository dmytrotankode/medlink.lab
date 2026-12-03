<template>
  <div class="micro-page" data-testid="microPage">
    <page-header :title="$tr('Мікробіологія')" icon="fas fa-bacterium" :subtitle="$tr('Посіви, ідентифікація мікроорганізмів, антибіотикограма S/I/R за EUCAST, фенотипи резистентності (MRSA, ESBL, CRE)')" :breadcrumbs="[{ label: $tr('Мікробіологія') }]">
      <q-btn flat dense color="primary" icon="refresh" :loading="loading" @click="load" />
      <q-btn unelevated dense color="primary" icon="add" :label="$tr('Новий посів')" data-testid="cultureCreate" @click="openDialog(null)" />
    </page-header>

    <api-error-banner v-if="apiError && !apiOffline" :message="apiError" @retry="load" />

    <div class="medlink-card q-pa-sm q-mb-sm row q-col-gutter-sm items-center">
      <div class="col-12 col-md-4"><q-input data-guide-id="microbiology-search" v-model="search" dense outlined clearable :placeholder="$tr('Пацієнт, штрихкод, локус, мікроорганізм')" debounce="400" @input="load" @keyup.enter="load"><template v-slot:prepend><q-icon name="search" /></template></q-input></div>
      <div class="col-6 col-md-3"><q-select data-guide-id="microbiology-status-title" v-model="status" dense outlined clearable :label="$tr('Статус')" :options="statusOptions" emit-value map-options @input="load" /></div>
    </div>

    <div class="medlink-card">
      <q-table data-guide-id="microbiology-cultures-table" :data="rows" :columns="columns" row-key="id" dense flat :loading="loading" :pagination="{ rowsPerPage: 25 }" :no-data-label="$tr('Посівів немає')" data-testid="culturesTable" @row-click="(e, row) => open(row)" class="cursor-pointer">
        <template v-slot:body-cell-status="props"><q-td :props="props"><status-chip :value="props.row.status" type="culture" /></q-td></template>
        <template v-slot:body-cell-growth="props"><q-td :props="props"><q-badge v-if="props.row.growthDetected" color="deep-orange-6" :label="$tr('ріст')" /><q-badge v-else-if="props.row.growthDetected === false" color="positive" :label="$tr('немає')" /><span v-else class="text-grey-5">—</span></q-td></template>
        <template v-slot:body-cell-isolates="props"><q-td :props="props"><q-chip v-for="iso in (props.row.isolates || [])" :key="iso.id" dense size="sm" color="purple-1" text-color="purple-9">{{ iso.organismName || iso.organismLatin }}<q-badge v-for="ph in (iso.phenotypes || [])" :key="ph" color="negative" :label="ph" class="q-ml-xs" /></q-chip><span v-if="!(props.row.isolates || []).length" class="text-grey-5">—</span></q-td></template>
        <template v-slot:body-cell-registeredAt="props"><q-td :props="props">{{ props.row.createdOn | datetime }}</q-td></template>
        <template v-slot:body-cell-actions="props">
          <q-td :props="props" class="text-right no-wrap" @click.stop>
            <q-btn flat dense round size="sm" icon="open_in_new" color="primary" @click="open(props.row)" />
            <q-btn flat dense round size="sm" icon="edit" color="primary" @click="openDialog(props.row)" />
            <q-btn flat dense round size="sm" icon="delete" color="grey-7" @click="askDelete(props.row)" />
          </q-td>
        </template>
      </q-table>
    </div>

    <culture-dialog v-model="dialogOpen" :culture="active" @saved="onSaved" />
    <confirm-dialog v-model="deleteOpen" :title="$tr('Видалити посів')" :message="$tr('Посів разом з ізолятами та антибіотикограмою буде видалено.')" :ok-label="$tr('Видалити')" color="negative" icon="delete" @confirm="doDelete" />
  </div>
</template>

<script>
import { tr as _tr } from '@/i18n';
import apiMixin from '../../../mixins/apiMixin';
import CultureDialog from './CultureDialog.vue';
import { CULTURE_STATUS, toOptions } from '../../../utils/statuses';

export default {
  name: 'MicrobiologyCultures',
  mixins: [apiMixin],
  components: { CultureDialog },
  data () {
    return {
      rows: [], search: '', status: null, statusOptions: toOptions(CULTURE_STATUS),
      dialogOpen: false, deleteOpen: false, active: null,
      columns: [
        { name: 'registeredAt', label: _tr('Зареєстровано'), align: 'left', sortable: true },
        { name: 'orderNumber', label: _tr('Замовлення'), field: 'orderNumber', align: 'left' },
        { name: 'patient', label: _tr('Пацієнт'), field: r => r.patientName || '—', align: 'left' },
        { name: 'barcode', label: _tr('Штрихкод'), field: 'barcode', align: 'left' },
        { name: 'specimen', label: _tr('Локус'), field: 'specimenLocus', align: 'left' },
        { name: 'growth', label: _tr('Ріст'), align: 'center' },
        { name: 'isolates', label: _tr('Ізоляти / фенотипи'), align: 'left' },
        { name: 'status', label: _tr('Статус'), align: 'left' },
        { name: 'actions', label: '', align: 'right' }
      ]
    };
  },
  created () { this.load(); },
  methods: {
    async load () { const res = await this.callApi(() => this.$api.cultures({ search: this.search, status: this.status })); if (res !== undefined) this.rows = this.asList(res); },
    open (row) { this.$router.push({ name: 'lab-culture-card', params: { id: row.id } }); },
    openDialog (c) { this.active = c; this.dialogOpen = true; },
    onSaved (res) { this.load(); if (res && res.id && !(this.active && this.active.id)) this.$router.push({ name: 'lab-culture-card', params: { id: res.id } }); },
    askDelete (c) { this.active = c; this.deleteOpen = true; },
    async doDelete () { try { await this.$api.deleteCulture(this.active.id); this.notifyOk(_tr('Посів видалено')); this.load(); } catch (e) { this.notifyError(e); } }
  }
};
</script>
