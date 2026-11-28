<!--
  «Службові інструменти» адміністратора (пакет 3.9):
  кошик і відновлення (FR-TND-003), нумератори з перевіркою маски й кольори статусів (FR-TND-013).
-->
<template>
  <div data-testid="adminToolsPage">
    <page-header :title="$tr('Службові інструменти')" icon="fas fa-tools" :breadcrumbs="[{ label: $tr('Адміністрування') }, { label: $tr('Службові інструменти') }]" />
    <api-error-banner v-if="apiError && !apiOffline" :message="apiError" @retry="loadTab" />
    <q-tabs v-model="tab" dense align="left" class="text-primary" active-color="primary" data-guide-id="admin-tools-tabs" @input="loadTab">
      <q-tab v-if="canBin" name="bin" icon="delete_sweep" :label="$tr('Кошик')" data-guide-id="admin-tools-tab-bin" data-testid="toolsTabBin" />
      <q-tab name="numerators" icon="pin" :label="$tr('Нумератори й кольори')" data-guide-id="admin-tools-tab-numerators" data-testid="toolsTabNumerators" />
    </q-tabs>
    <q-separator />
    <q-tab-panels v-model="tab" animated class="bg-transparent">
      <!-- ============ Кошик ============ -->
      <q-tab-panel name="bin" class="q-pa-none q-pt-md">
        <div class="row q-col-gutter-sm items-end q-mb-sm">
          <div class="col-12 col-sm-4">
            <q-select v-model="bin.entity" :options="bin.kinds" option-value="entity" option-label="title" emit-value map-options outlined dense :label="$tr('Що відновлюємо')" data-guide-id="recycle-entity-select" data-testid="binEntity" @input="loadBin" />
          </div>
          <div class="col-12 col-sm-4"><q-input v-model="bin.search" outlined dense clearable :label="$tr('Пошук')" data-testid="binSearch" @keyup.enter="loadBin" @clear="loadBin" /></div>
          <div class="col-auto"><table-export-button :columns="bin.columns" :rows="bin.items" :title="$tr('Кошик')" /></div>
        </div>
        <q-table :data="bin.items" :columns="bin.columns" row-key="id" dense flat bordered :loading="loading" :no-data-label="$tr('Кошик порожній')" data-guide-id="recycle-table" data-testid="binTable">
          <template v-slot:body-cell-actions="p">
            <q-td :props="p" class="text-right">
              <q-btn flat dense size="sm" color="primary" icon="restore_from_trash" :label="$tr('Відновити')" data-guide-id="recycle-restore-btn" :data-testid="`binRestore-${p.row.code || p.row.id}`" @click="restore(p.row)" />
              <q-btn v-if="canPurge" flat dense size="sm" color="negative" icon="delete_forever" :label="$tr('Видалити остаточно')" data-guide-id="recycle-purge-btn" :data-testid="`binPurge-${p.row.code || p.row.id}`" @click="purge(p.row)" />
            </q-td>
          </template>
        </q-table>
      </q-tab-panel>

      <!-- ============ Нумератори й кольори ============ -->
      <q-tab-panel name="numerators" class="q-pa-none q-pt-md">
        <div class="text-subtitle1 q-mb-xs">{{ $tr('Маски нумераторів') }}</div>
        <q-table :data="num.items" :columns="num.columns" row-key="code" dense flat bordered hide-bottom data-guide-id="numerators-table" data-testid="numeratorsTable">
          <template v-slot:body-cell-mask="p">
            <q-td :props="p">
              <q-input v-model="p.row.mask" dense outlined style="min-width: 220px" :readonly="!canNumerator" data-guide-id="numerator-mask-input" @input="previewMask(p.row)" />
              <div class="text-caption text-grey-7">{{ $tr('Приклад наступного номера: {0}', [p.row.example]) }}</div>
            </q-td>
          </template>
          <template v-slot:body-cell-actions="p">
            <q-td :props="p" class="text-right"><q-btn v-if="canNumerator" flat dense color="primary" icon="save" :label="$tr('Зберегти')" data-guide-id="numerator-save-btn" :data-testid="`numeratorSave-${p.row.code}`" @click="saveMask(p.row)" /></q-td>
          </template>
        </q-table>
        <q-banner dense class="bg-blue-1 text-blue-10 q-mt-sm">{{ $tr('Маска має містити один лічильник {000000} (2–9 нулів); доступні {yy}, {yyyy}, {yyMM}, {yyMMdd}. Зміна діє для нових номерів.') }}</q-banner>

        <div class="text-subtitle1 q-mt-lg q-mb-xs">{{ $tr('Кольори статусів') }}</div>
        <div class="row q-col-gutter-sm" data-guide-id="status-colors">
          <div v-for="c in colors.items" :key="c.code" class="col-12 col-sm-4 col-md-3">
            <q-input v-model="colors.values[c.code]" dense outlined :label="c.title" :hint="($tr('Типово') + ' ') + c.defaultColor" :readonly="!canColors" :data-testid="`statusColor-${c.code}`">
              <template v-slot:prepend><span class="status-swatch" :style="{ background: colors.values[c.code] || c.defaultColor }"></span></template>
            </q-input>
          </div>
        </div>
        <q-btn v-if="canColors" color="primary" class="q-mt-sm" icon="palette" :label="$tr('Зберегти кольори')" data-guide-id="status-colors-save" data-testid="statusColorsSave" @click="saveColors" />
      </q-tab-panel>
    </q-tab-panels>
  </div>
</template>

<script>
import { tr as _tr } from '@/i18n';
import apiMixin from '../../mixins/apiMixin';
import TableExportButton from '../../components/common/TableExportButton.vue';
import { allows } from '../../utils/resultRules';

const fmt = v => (v ? new Date(v).toLocaleString('uk-UA') : '—');

export default {
  name: 'DictionaryToolsPage',
  mixins: [apiMixin],
  components: { TableExportButton },
  data () {
    return {
      tab: 'numerators',
      bin: {
        entity: null, search: '', kinds: [], items: [],
        columns: [
          { name: 'code', label: _tr('Код'), field: 'code', align: 'left', sortable: true },
          { name: 'name', label: _tr('Назва'), field: 'name', align: 'left', sortable: true },
          { name: 'deletedAt', label: _tr('Видалено'), field: 'deletedAt', format: fmt, align: 'left', sortable: true },
          { name: 'actions', label: '', field: 'id', align: 'right' }
        ]
      },
      num: {
        items: [],
        columns: [
          { name: 'title', label: _tr('Нумератор'), field: r => r.title || r.code, align: 'left' },
          { name: 'currentValue', label: _tr('Лічильник'), field: 'currentValue', align: 'right' },
          { name: 'mask', label: _tr('Маска'), field: 'mask', align: 'left' },
          { name: 'actions', label: '', field: 'code', align: 'right' }
        ]
      },
      colors: { items: [], values: {} }
    };
  },
  computed: {
    rights () { return this.$store.state.context.rights; },
    canBin () { return allows(this.rights, 'RecycleBinManage'); },
    canPurge () { return allows(this.rights, 'RecycleBinPurge'); },
    canNumerator () { return allows(this.rights, 'NumeratorUpdate'); },
    canColors () { return allows(this.rights, 'LabSettingsUpdate'); }
  },
  created () {
    this.tab = this.canBin ? 'bin' : 'numerators';
    this.loadTab();
  },
  methods: {
    async loadTab () {
      if (this.tab === 'bin') {
        if (!this.bin.kinds.length) {
          const kinds = await this.callApi(() => this.$api.recycleKinds());
          this.bin.kinds = (kinds || []).map(k => ({ entity: k.entity, title: `${k.title || k.entity} (${k.deleted})` }));
          // одразу показуємо перший тип, де є видалені записи (порожній кошик першого типу плутає)
          const firstFilled = (kinds || []).find(k => k.deleted > 0);
          this.bin.entity = firstFilled ? firstFilled.entity : (this.bin.kinds.length ? this.bin.kinds[0].entity : null);
        }
        await this.loadBin();
      } else await this.loadNumerators();
    },
    async loadBin () {
      if (!this.bin.entity) { this.bin.items = []; return; }
      const res = await this.callApi(() => this.$api.recycleBin({ entity: this.bin.entity, search: this.bin.search }));
      this.bin.items = (res && res.items) || [];
    },
    async refreshKinds () {
      const kinds = await this.callApi(() => this.$api.recycleKinds(), { silent: true });
      this.bin.kinds = (kinds || []).map(k => ({ entity: k.entity, title: `${k.title || k.entity} (${k.deleted})` }));
    },
    restore (row) {
      this.$q.dialog({ title: _tr('Відновити запис?'), message: _tr('«{0}» знову з\'явиться у списках.', [row.name || row.code]), cancel: true, ok: { label: _tr('Відновити') } })
        .onOk(async () => {
          const r = await this.callApi(() => this.$api.recycleRestore(this.bin.entity, row.id), { success: _tr('Запис відновлено') });
          if (r) { await this.loadBin(); await this.refreshKinds(); this.$store.dispatch('dictionaries/reset'); }
        });
    },
    purge (row) {
      this.$q.dialog({ title: _tr('Видалити остаточно?'), message: _tr('Дію неможливо скасувати.'), cancel: true, ok: { label: _tr('Видалити'), color: 'negative' } })
        .onOk(async () => {
          const r = await this.callApi(() => this.$api.recyclePurge(this.bin.entity, row.id), { success: _tr('Видалено остаточно') });
          if (r) { await this.loadBin(); await this.refreshKinds(); }
        });
    },

    async loadNumerators () {
      const [nums, colors] = await Promise.all([this.callApi(() => this.$api.numeratorsOverview()), this.callApi(() => this.$api.statusColors())]);
      this.num.items = (nums || []).map(n => ({ ...n, example: n.nextExample || n.example || '' }));
      this.colors.items = (colors && colors.items) || [];
      this.colors.values = {};
      this.colors.items.forEach(c => { this.$set(this.colors.values, c.code, c.custom ? c.color : ''); });
    },
    async previewMask (row) {
      const r = await this.callApi(() => this.$api.numeratorMaskPreview(row.mask), { silent: true, loading: false });
      if (r) row.example = r.example;
    },
    async saveMask (row) {
      const r = await this.callApi(() => this.$api.saveNumeratorMask(row.code, row.mask), { success: _tr('Маску збережено') });
      if (r) await this.loadNumerators();
    },
    async saveColors () {
      const payload = {};
      this.colors.items.forEach(c => { payload[c.code] = this.colors.values[c.code] || null; });
      const r = await this.callApi(() => this.$api.saveStatusColors(payload), { success: _tr('Кольори збережено') });
      if (r) await this.loadNumerators();
    }
  }
};
</script>

<style scoped>
.status-swatch { display: inline-block; width: 16px; height: 16px; border-radius: 3px; border: 1px solid #bbb; }
</style>
