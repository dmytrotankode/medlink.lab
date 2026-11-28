<!--
  «Ресурси послуги» (FR-RES-001…012, ТЗ розд. 40): персонал (посада/допуск, хвилини на етапі), обладнання (прилад або тип, хвилини, позицій у серії),
  приміщення й умови; матеріали беруться з норм витрат складу (FR-REA-005…008). Ставки години посад, приладів і приміщень, собівартість складових
  (входить у звіт «Склад і собівартість»), перевірка допусків персоналу (FR-GAP-040).
-->
<template>
  <div data-testid="serviceResourcesPage">
    <page-header :title="$tr('Ресурси послуги')" icon="fas fa-people-carry" :subtitle="$tr('Персонал, обладнання, приміщення й матеріали на одне виконання показника; собівартість і допуски')" :breadcrumbs="[{ label: $tr('Склад і собівартість'), to: { name: 'lab-stock' } }, { label: $tr('Ресурси послуги') }]">
      <q-btn flat dense color="primary" icon="refresh" :label="$tr('Оновити')" :loading="loading" data-guide-id="res-refresh" @click="loadAll" />
    </page-header>
    <api-error-banner v-if="apiError && !apiOffline" :message="apiError" @retry="loadAll" />

    <q-tabs v-model="tab" dense align="left" class="text-primary" data-guide-id="res-tabs">
      <q-tab name="services" icon="science" :label="$tr('Послуги')" data-guide-id="res-tab-services" />
      <q-tab name="rates" icon="payments" :label="$tr('Ставки')" data-guide-id="res-tab-rates" />
    </q-tabs>
    <q-separator />

    <q-tab-panels v-model="tab" animated class="bg-transparent">
      <q-tab-panel name="services" class="q-pa-none q-pt-md">
        <div class="row q-col-gutter-sm items-center q-mb-sm">
          <div class="col-12 col-sm-4"><q-input v-model="search" dense outlined clearable :label="$tr('Пошук показника')" data-guide-id="res-search" @input="loadList" /></div>
          <div class="col-auto"><q-toggle v-model="onlyConfigured" :label="$tr('Лише з налаштованими ресурсами')" data-guide-id="res-only-configured" @input="loadList" /></div>
        </div>
        <q-table :data="services" :columns="serviceColumns" row-key="testCode" dense flat bordered :loading="loading" :rows-per-page-options="[25, 100]" :no-data-label="$tr('Показників немає')" data-guide-id="res-services-table">
          <template v-slot:body="p">
            <q-tr :props="p" class="cursor-pointer" @click="openCard(p.row)">
              <q-td key="testCode" :props="p"><b>{{ p.row.testCode }}</b></q-td>
              <q-td key="testName" :props="p">{{ p.row.testName }}</q-td>
              <q-td key="resources" :props="p">{{ p.row.resources || '—' }}</q-td>
              <q-td key="minutes" :props="p">{{ p.row.resources ? p.row.minutes : '—' }}</q-td>
              <q-td key="personnelCost" :props="p">{{ p.row.resources ? p.row.personnelCost : '—' }}</q-td>
              <q-td key="equipmentCost" :props="p">{{ p.row.resources ? p.row.equipmentCost : '—' }}</q-td>
              <q-td key="resourceCost" :props="p"><b>{{ p.row.resources ? p.row.resourceCost : '—' }}</b></q-td>
            </q-tr>
          </template>
        </q-table>
      </q-tab-panel>

      <q-tab-panel name="rates" class="q-pa-none q-pt-md">
        <div class="row q-gutter-sm q-mb-sm">
          <q-btn v-if="canManage" unelevated dense color="primary" icon="add" :label="$tr('Нова ставка')" data-guide-id="res-rate-add" @click="openRate()" />
          <q-select v-model="rateKind" :options="rateKindOptions" emit-value map-options dense outlined clearable style="min-width: 220px" :label="$tr('Вид')" @input="loadRates" />
        </div>
        <q-table :data="rates" :columns="rateColumns" row-key="id" dense flat bordered :rows-per-page-options="[25, 100]" :no-data-label="$tr('Ставок ще немає')" data-guide-id="res-rates-table">
          <template v-slot:body="p">
            <q-tr :props="p" :class="canManage ? 'cursor-pointer' : ''" @click="canManage && openRate(p.row)">
              <q-td key="kind" :props="p">{{ kindLabel(p.row.kind) }}</q-td>
              <q-td key="code" :props="p">{{ p.row.code }}</q-td>
              <q-td key="name" :props="p">{{ p.row.name }}</q-td>
              <q-td key="hourlyRate" :props="p"><b>{{ p.row.hourlyRate }}</b></q-td>
              <q-td key="isActive" :props="p"><q-icon :name="p.row.isActive ? 'check' : 'block'" :color="p.row.isActive ? 'positive' : 'grey'" /></q-td>
            </q-tr>
          </template>
        </q-table>
      </q-tab-panel>
    </q-tab-panels>

    <!-- Ставка -->
    <q-dialog v-model="rateOpen">
      <q-card style="min-width: 460px" data-guide-id="res-rate-dialog">
        <q-card-section class="text-h6">{{ rateForm.id ? $tr('Ставка') : $tr('Нова ставка') }}</q-card-section>
        <q-card-section class="q-gutter-sm">
          <q-select v-model="rateForm.kind" :options="rateKindOptions" emit-value map-options dense outlined :disable="!!rateForm.id" :label="$tr('Вид')" />
          <q-input v-model="rateForm.code" dense outlined :disable="!!rateForm.id" :label="$tr('Код (посада, тип приладу, тип приміщення)')" data-guide-id="res-rate-code" />
          <q-input v-model="rateForm.name" dense outlined :label="$tr('Назва')" />
          <q-input v-model.number="rateForm.hourlyRate" type="number" min="0" dense outlined :label="$tr('Ставка за годину, грн')" data-guide-id="res-rate-value" />
          <q-toggle v-model="rateForm.isActive" :label="$tr('Діюча')" />
        </q-card-section>
        <q-card-actions align="right">
          <q-btn v-if="rateForm.id" flat color="negative" icon="delete" :label="$tr('Видалити')" @click="removeRate" />
          <q-btn flat :label="$tr('Скасувати')" v-close-popup />
          <q-btn unelevated color="primary" :label="$tr('Зберегти')" :loading="saving" :disable="!rateForm.code || !rateForm.name" data-guide-id="res-rate-save" @click="saveRate" />
        </q-card-actions>
      </q-card>
    </q-dialog>

    <!-- Картка ресурсів показника -->
    <q-dialog v-model="cardOpen" maximized>
      <q-card v-if="card" data-guide-id="res-card">
        <q-card-section class="row items-center q-pb-none">
          <div class="text-h6">{{ card.testCode }} · {{ card.testName }}</div>
          <q-space />
          <q-btn flat round dense icon="close" v-close-popup />
        </q-card-section>
        <q-card-section>
          <div class="row q-gutter-md q-mb-md" data-guide-id="res-card-cost">
            <q-chip square color="blue-1">{{ $tr('Персонал:') }} <b class="q-ml-xs">{{ card.personnelPerTest }}</b></q-chip>
            <q-chip square color="blue-1">{{ $tr('Обладнання:') }} <b class="q-ml-xs">{{ card.equipmentPerTest }}</b></q-chip>
            <q-chip square color="blue-1">{{ $tr('Приміщення:') }} <b class="q-ml-xs">{{ card.roomPerTest }}</b></q-chip>
            <q-chip square color="green-1">{{ $tr('Матеріали:') }} <b class="q-ml-xs">{{ card.materialsPerTest }}</b></q-chip>
            <q-chip square color="amber-2">{{ $tr('Разом на 1 виконання:') }} <b class="q-ml-xs">{{ card.totalPerTest }}</b></q-chip>
            <q-chip square outline>{{ $tr('Хвилини персоналу:') }} <b class="q-ml-xs">{{ card.minutes }}</b></q-chip>
          </div>
          <q-banner v-if="card.missingRates && card.missingRates.length" dense class="bg-orange-2 q-mb-sm" data-guide-id="res-missing-rates">
            {{ $tr('Немає ставки для: {0}', [card.missingRates.join(', ')]) }}
          </q-banner>

          <div class="text-subtitle2 q-mb-xs">{{ $tr('Персонал, обладнання, приміщення') }}</div>
          <q-markup-table dense flat bordered data-guide-id="res-card-table">
            <thead>
              <tr>
                <th class="text-left">{{ $tr('Вид') }}</th><th class="text-left">{{ $tr('Етап') }}</th><th class="text-left">{{ $tr('Посада / тип') }}</th><th class="text-left">{{ $tr('Прилад') }}</th>
                <th class="text-left">{{ $tr('Допуск') }}</th><th class="text-right">{{ $tr('Хвилин') }}</th><th class="text-right">{{ $tr('Позицій у серії') }}</th><th class="text-left">{{ $tr('Умови') }}</th>
                <th class="text-right">{{ $tr('Вартість') }}</th><th />
              </tr>
            </thead>
            <tbody>
              <tr v-for="(r, i) in rows" :key="i">
                <td><q-select v-model="r.kind" :options="kindOptions" emit-value map-options dense borderless :disable="!canManage" style="min-width: 130px" /></td>
                <td><q-select v-model="r.stage" :options="stageOptions" emit-value map-options dense borderless :disable="!canManage" style="min-width: 130px" /></td>
                <td><q-select v-model="r.resourceCode" :options="codeOptions(r.kind)" emit-value map-options use-input new-value-mode="add-unique" dense borderless :disable="!canManage" style="min-width: 160px" @new-value="v => { r.resourceCode = v; }" /></td>
                <td><q-select v-if="r.kind === 'EQUIPMENT'" v-model="r.analyzerId" :options="analyzerOptions" emit-value map-options clearable dense borderless :disable="!canManage" style="min-width: 150px" /></td>
                <td>
                  <div v-if="r.kind === 'PERSONNEL'" class="row no-wrap items-center">
                    <q-select v-model="r.competencyKind" :options="competencyKinds" clearable dense borderless :disable="!canManage" style="min-width: 90px" />
                    <q-input v-if="r.competencyKind" v-model="r.competencyCode" dense borderless :disable="!canManage" style="width: 90px" />
                  </div>
                </td>
                <td><q-input v-model.number="r.minutes" type="number" min="0" step="0.5" dense borderless :disable="!canManage" input-class="text-right" style="width: 80px" data-guide-id="res-row-minutes" /></td>
                <td><q-input v-if="r.kind === 'EQUIPMENT'" v-model.number="r.positionsPerSeries" type="number" min="1" dense borderless :disable="!canManage" input-class="text-right" style="width: 70px" /></td>
                <td><q-input v-if="r.kind === 'ROOM'" v-model="r.conditions" dense borderless :disable="!canManage" style="min-width: 160px" /></td>
                <td class="text-right">{{ rowCost(r) }}</td>
                <td><q-btn v-if="canManage" flat dense round size="sm" color="negative" icon="delete" @click="rows.splice(i, 1)" /></td>
              </tr>
              <tr v-if="!rows.length"><td colspan="10" class="text-grey-7">{{ $tr('Ресурси ще не задано') }}</td></tr>
            </tbody>
          </q-markup-table>
          <div v-if="canManage" class="row q-gutter-sm q-mt-sm">
            <q-btn flat dense color="primary" icon="person" :label="$tr('Персонал')" data-guide-id="res-add-personnel" @click="addRow('PERSONNEL')" />
            <q-btn flat dense color="primary" icon="precision_manufacturing" :label="$tr('Обладнання')" data-guide-id="res-add-equipment" @click="addRow('EQUIPMENT')" />
            <q-btn flat dense color="primary" icon="meeting_room" :label="$tr('Приміщення')" data-guide-id="res-add-room" @click="addRow('ROOM')" />
            <q-space />
            <q-btn unelevated color="primary" icon="save" :label="$tr('Зберегти ресурси')" :loading="saving" data-guide-id="res-save" @click="saveCard" />
          </div>

          <div class="text-subtitle2 q-mt-lg q-mb-xs">{{ $tr('Матеріали й реагенти (норми витрат складу)') }}</div>
          <q-markup-table dense flat bordered data-guide-id="res-card-materials">
            <thead><tr><th class="text-left">{{ $tr('Позиція') }}</th><th class="text-right">{{ $tr('На 1 тест') }}</th><th class="text-right">{{ $tr('Ціна одиниці') }}</th><th class="text-right">{{ $tr('Вартість') }}</th></tr></thead>
            <tbody>
              <tr v-for="m in card.materials" :key="m.itemId"><td>{{ m.itemName }}</td><td class="text-right">{{ m.qtyPerTest }} {{ m.unit }}</td><td class="text-right">{{ m.unitValue }}</td><td class="text-right">{{ m.costPerTest }}</td></tr>
              <tr v-if="!card.materials.length"><td colspan="4" class="text-grey-7">{{ $tr('Норм витрат немає — задаються на екрані «Склад і собівартість» → «Собівартість»') }}</td></tr>
            </tbody>
          </q-markup-table>

          <div class="text-subtitle2 q-mt-lg q-mb-xs">{{ $tr('Перевірка допусків персоналу') }}</div>
          <div class="row q-col-gutter-sm items-center" data-guide-id="res-competency">
            <div class="col-12 col-sm-4"><q-select v-model="employeeId" :options="employeeOptions" emit-value map-options clearable dense outlined :label="$tr('Співробітник')" @input="checkCompetency" /></div>
          </div>
          <div v-if="competency" class="q-mt-sm">
            <div v-if="!competency.checks.length" class="text-grey-7">{{ $tr('Для персоналу цієї послуги вимог допуску не задано') }}</div>
            <q-list v-else dense bordered separator>
              <q-item v-for="(c, i) in competency.checks" :key="i">
                <q-item-section avatar><q-icon :name="c.allowed === null ? 'help_outline' : c.allowed ? 'check_circle' : 'cancel'" :color="c.allowed === null ? 'grey' : c.allowed ? 'positive' : 'negative'" /></q-item-section>
                <q-item-section>
                  <q-item-label>{{ c.position }} · {{ c.competencyKind }} {{ c.competencyCode }}</q-item-label>
                  <q-item-label caption>
                    <span v-if="c.reason">{{ reasonLabel(c.reason) }}</span>
                    <span v-else-if="c.allowed === null">{{ $tr('Мають чинний допуск: {0}', [c.eligibleCount]) }}<span v-for="e in (c.eligible || [])" :key="e.employeeId" class="q-ml-sm">{{ e.name }}</span></span>
                    <span v-else>{{ $tr('Допуск чинний') }}</span>
                  </q-item-label>
                </q-item-section>
              </q-item>
            </q-list>
          </div>
        </q-card-section>
      </q-card>
    </q-dialog>
  </div>
</template>

<script>
import { tr as _tr } from '@/i18n';
import apiMixin from '../../../mixins/apiMixin';
import { allows } from '../../../utils/resultRules';

const KINDS = [{ value: 'PERSONNEL', label: _tr('Персонал') }, { value: 'EQUIPMENT', label: _tr('Обладнання') }, { value: 'ROOM', label: _tr('Приміщення') }];
const RATE_KIND_OPTIONS = [{ value: 'POSITION', label: _tr('Посада') }, { value: 'EQUIPMENT', label: _tr('Обладнання') }, { value: 'ROOM', label: _tr('Приміщення') }];
const STAGES = [
  { value: 'COLLECTION', label: _tr('Забір') }, { value: 'PREPARATION', label: _tr('Підготовка') }, { value: 'ANALYSIS', label: _tr('Аналіз') },
  { value: 'VERIFICATION', label: _tr('Верифікація') }, { value: 'OTHER', label: _tr('Інше') }
];

export default {
  name: 'ServiceResourcesPage',
  mixins: [apiMixin],
  data () {
    return {
      tab: 'services', search: '', onlyConfigured: false, services: [], rates: [], allRates: [], rateKind: null, analyzers: [], employees: [],
      card: null, cardOpen: false, rows: [], saving: false, competency: null, employeeId: null,
      rateOpen: false, rateForm: {},
      kindOptions: KINDS, rateKindOptions: RATE_KIND_OPTIONS, stageOptions: STAGES, competencyKinds: ['TEST', 'ANALYZER', 'SECTION', 'PROCEDURE'],
      serviceColumns: [
        { name: 'testCode', label: _tr('Код'), field: 'testCode', align: 'left' }, { name: 'testName', label: _tr('Показник'), field: 'testName', align: 'left' },
        { name: 'resources', label: _tr('Ресурсів'), field: 'resources', align: 'right' }, { name: 'minutes', label: _tr('Хв персоналу'), field: 'minutes', align: 'right' },
        { name: 'personnelCost', label: _tr('Персонал'), field: 'personnelCost', align: 'right' }, { name: 'equipmentCost', label: _tr('Обладнання'), field: 'equipmentCost', align: 'right' },
        { name: 'resourceCost', label: _tr('Вартість ресурсів'), field: 'resourceCost', align: 'right' }
      ],
      rateColumns: [
        { name: 'kind', label: _tr('Вид'), field: 'kind', align: 'left' }, { name: 'code', label: _tr('Код'), field: 'code', align: 'left' }, { name: 'name', label: _tr('Назва'), field: 'name', align: 'left' },
        { name: 'hourlyRate', label: _tr('Ставка за годину'), field: 'hourlyRate', align: 'right' }, { name: 'isActive', label: _tr('Діюча'), field: 'isActive', align: 'center' }
      ]
    };
  },
  computed: {
    rights () { return this.$store.state.context.rights; },
    canManage () { return allows(this.rights, 'ServiceResourceManage'); },
    analyzerOptions () { return this.analyzers.map(a => ({ value: a.id, label: a.name })); },
    employeeOptions () { return this.employees.map(e => ({ value: e.id, label: e.caption || e.name || e.id })); }
  },
  created () { this.loadAll(); },
  methods: {
    kindLabel (k) { const o = RATE_KIND_OPTIONS.find(x => x.value === k); return o ? o.label : k; },
    reasonLabel (r) { return { NO_COMPETENCY: _tr('Допуску немає'), EXPIRED: _tr('Допуск прострочено'), REVOKED: _tr('Допуск скасовано') }[r] || r; },
    async loadAll () {
      await Promise.all([this.loadList(), this.loadRates()]);
      const [an, emp, all] = await Promise.all([this.$api.getAnalyzers().catch(() => []), this.$api.getEmployees().catch(() => []), this.$api.serviceResourceRates().catch(() => [])]);
      this.analyzers = this.asList(an); this.employees = this.asList(emp); this.allRates = this.asList(all);
    },
    async loadList () { const r = await this.callApi(() => this.$api.serviceResources({ search: this.search, onlyConfigured: this.onlyConfigured || undefined })); this.services = this.asList(r); },
    async loadRates () { const r = await this.callApi(() => this.$api.serviceResourceRates(this.rateKind)); this.rates = this.asList(r); },
    codeOptions (kind) {
      const rk = { PERSONNEL: 'POSITION', EQUIPMENT: 'EQUIPMENT', ROOM: 'ROOM' }[kind];
      return this.allRates.filter(r => r.kind === rk && r.isActive).map(r => ({ value: r.code, label: `${r.name} (${r.code})` }));
    },
    rowCost (r) {
      const rk = { PERSONNEL: 'POSITION', EQUIPMENT: 'EQUIPMENT', ROOM: 'ROOM' }[r.kind];
      const rate = this.allRates.find(x => x.kind === rk && x.code === r.resourceCode && x.isActive);
      if (!rate || !r.minutes) return '—';
      const cost = (r.minutes / 60) * rate.hourlyRate / (r.kind === 'EQUIPMENT' ? Math.max(1, r.positionsPerSeries || 1) : 1);
      return Math.round(cost * 100) / 100;
    },
    async openCard (row) {
      this.competency = null; this.employeeId = null;
      const c = await this.callApi(() => this.$api.serviceResourceCard(row.testCode));
      if (!c) return;
      this.card = c; this.rows = c.resources.map(r => ({ kind: r.kind, stage: r.stage, resourceCode: r.resourceCode, analyzerId: r.analyzerId, competencyKind: r.competencyKind, competencyCode: r.competencyCode, minutes: r.minutes, positionsPerSeries: r.positionsPerSeries, conditions: r.conditions }));
      this.cardOpen = true;
    },
    addRow (kind) { this.rows.push({ kind, stage: kind === 'ROOM' ? 'COLLECTION' : 'ANALYSIS', resourceCode: '', analyzerId: null, competencyKind: null, competencyCode: '', minutes: 0, positionsPerSeries: 1, conditions: '' }); },
    async saveCard () {
      const body = this.rows.map(r => ({
        kind: r.kind, stage: r.stage, resourceCode: r.resourceCode, analyzerId: r.kind === 'EQUIPMENT' ? r.analyzerId || null : null,
        competencyKind: r.kind === 'PERSONNEL' ? r.competencyKind || null : null, competencyCode: r.kind === 'PERSONNEL' && r.competencyKind ? r.competencyCode : null,
        minutes: r.minutes || 0, positionsPerSeries: r.kind === 'EQUIPMENT' ? r.positionsPerSeries || 1 : 1, conditions: r.kind === 'ROOM' ? r.conditions : null
      }));
      this.saving = true;
      const res = await this.callApi(() => this.$api.serviceResourceSave(this.card.testCode, body), { loading: false, success: _tr('Ресурси збережено') });
      this.saving = false;
      if (res) { this.card = res; this.loadList(); }
    },
    async checkCompetency () { this.competency = await this.callApi(() => this.$api.serviceResourceCompetency(this.card.testCode, this.employeeId || undefined), { loading: false }); },
    openRate (row) { this.rateForm = row ? Object.assign({}, row) : { kind: 'POSITION', code: '', name: '', hourlyRate: 0, isActive: true }; this.rateOpen = true; },
    async saveRate () {
      const f = this.rateForm;
      this.saving = true;
      const res = await this.callApi(() => this.$api.serviceResourceSaveRate({ kind: f.kind, code: f.code, name: f.name, hourlyRate: f.hourlyRate || 0, isActive: f.isActive, note: f.note }), { loading: false, success: _tr('Ставку збережено') });
      this.saving = false;
      if (res) { this.rateOpen = false; this.loadAll(); }
    },
    async removeRate () {
      const res = await this.callApi(() => this.$api.serviceResourceDeleteRate(this.rateForm.id), { success: _tr('Ставку видалено') });
      if (res !== undefined) { this.rateOpen = false; this.loadAll(); }
    }
  }
};
</script>
