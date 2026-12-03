<template>
  <div class="work-racks-page" data-testid="workRacksPage">
    <page-header :title="$tr('Робочі штативи')" icon="fas fa-vials" :breadcrumbs="[{ label: $tr('Робочі штативи') }]">
      <q-btn flat dense color="primary" icon="refresh" :label="$tr('Оновити')" :loading="loading" @click="reload" />
    </page-header>

    <div class="row q-col-gutter-sm">
      <div class="col-12 col-md-5">
        <div class="medlink-card q-pa-sm q-mb-sm">
          <div class="text-subtitle2 q-mb-sm">{{ $tr('Новий штатив') }}</div>
          <div class="row q-col-gutter-sm">
            <div class="col-6"><q-input v-model="form.code" dense outlined :label="$tr('Код')" data-guide-id="rack-code" data-testid="rackCode" /></div>
            <div class="col-6"><q-input v-model.number="form.positionsCount" type="number" dense outlined :label="$tr('Позицій')" data-guide-id="rack-size" data-testid="rackSize" /></div>
            <div class="col-12"><q-input v-model="form.name" dense outlined :label="$tr('Назва')" data-guide-id="rack-name" /></div>
            <div class="col-12"><q-select v-model="form.kind" :options="kinds" emit-value map-options dense outlined :label="$tr('Тип')" data-guide-id="rack-kind" /></div>
            <div v-if="form.kind === 'ANALYZER'" class="col-12"><q-select v-model="form.analyzerId" :options="analyzers" option-value="id" option-label="name" emit-value map-options dense outlined :label="$tr('Аналізатор')" data-testid="rackAnalyzer" /></div>
            <div class="col-12 text-right"><q-btn unelevated color="primary" icon="add" :label="$tr('Створити')" :disable="!canManage || !form.code || !form.name" data-guide-id="rack-create" data-testid="rackCreate" @click="create" /></div>
          </div>
        </div>
        <div class="medlink-card">
          <q-table :data="racks" :columns="columns" row-key="id" dense flat hide-bottom :pagination="{ rowsPerPage: 0 }" :no-data-label="$tr('Штативів ще немає')" data-testid="racksTable" @row-click="(e, r) => select(r)">
            <template v-slot:body-cell-fill="props"><q-td :props="props">{{ props.row.used }} / {{ props.row.positionsCount }}</q-td></template>
          </q-table>
        </div>
        <div class="medlink-card q-pa-sm q-mt-sm">
          <div class="text-subtitle2 q-mb-sm">{{ $tr('Де проба?') }}</div>
          <q-input v-model="lookupBarcode" dense outlined :label="$tr('Штрихкод проби')" data-guide-id="rack-lookup" data-testid="rackLookup" @keyup.enter="lookup">
            <template v-slot:append><q-btn flat dense round icon="search" :aria-label="$tr('Знайти')" @click="lookup" /></template>
          </q-input>
          <div v-if="found" class="q-mt-sm" data-testid="lookupResult">{{ $tr('Штатив') }} <b>{{ found.rackCode }}</b>{{ $tr(', позиція') }} <b>{{ found.position }}</b></div>
        </div>
      </div>

      <div class="col-12 col-md-7">
        <div v-if="current" class="medlink-card q-pa-sm" data-testid="rackDetail">
          <div class="row items-center q-mb-sm">
            <div class="col text-subtitle2">{{ current.rack.code }} — {{ current.rack.name }} <span class="text-caption text-grey-7">{{ $tr('вільно {0}', [current.rack.free]) }}</span></div>
            <q-btn flat dense color="primary" icon="print" :label="$tr('Карта')" data-guide-id="rack-map" @click="openMap" />
            <q-btn flat dense color="negative" icon="lock_open" :label="$tr('Звільнити штатив')" :disable="!canManage || !current.positions.length" data-guide-id="rack-release-all" @click="releaseAll" />
          </div>
          <div class="row q-col-gutter-sm items-end q-mb-sm">
            <div class="col-12 col-md-5"><q-input v-model="place.barcode" dense outlined :label="$tr('Штрихкод проби')" data-guide-id="rack-place-barcode" data-testid="placeBarcode" @keyup.enter="doPlace" /></div>
            <div class="col-6 col-md-3"><q-input v-model.number="place.position" type="number" dense outlined :label="$tr('Позиція (авто, якщо порожньо)')" data-guide-id="rack-place-position" /></div>
            <div class="col-6 col-md-4 text-right"><q-btn unelevated color="primary" icon="input" :label="$tr('Розмістити')" :disable="!canManage || !place.barcode" data-guide-id="rack-place" data-testid="placeBtn" @click="doPlace" /></div>
          </div>
          <div class="rack-grid" data-testid="rackGrid">
            <div v-for="n in current.rack.positionsCount" :key="n" class="rack-cell" :class="{ occupied: bySlot[n] }" :title="bySlot[n] ? bySlot[n].barcode : $tr('вільно')">
              <div class="text-caption text-grey-7">{{ n }}</div>
              <div v-if="bySlot[n]" class="text-weight-medium">{{ bySlot[n].barcode }}
                <q-btn flat dense round size="xs" icon="close" :aria-label="$tr('Звільнити позицію')" :disable="!canManage" @click="releaseOne(bySlot[n])" />
              </div>
            </div>
          </div>
          <div v-if="worklist && worklist.analyzer" class="q-mt-md" data-testid="rackWorklist">
            <div class="text-subtitle2">{{ worklist.analyzer.name }} · {{ $tr('очікують виконання: {0}', [worklist.pendingTests]) }}</div>
            <q-markup-table dense flat bordered class="q-mt-xs">
              <thead><tr><th class="text-left">{{ $tr('Позиція') }}</th><th class="text-left">{{ $tr('Проба') }}</th><th class="text-left">{{ $tr('Дослідження') }}</th></tr></thead>
              <tbody>
                <tr v-for="r in worklist.positions" :key="r.position">
                  <td>{{ r.position }}</td><td>{{ r.barcode }}</td>
                  <td>{{ r.tests.map(t => testTitle(t)).join(', ') || '—' }}</td>
                </tr>
              </tbody>
            </q-markup-table>
          </div>
        </div>
        <div v-else class="medlink-card q-pa-md text-grey-7">{{ $tr('Оберіть штатив зі списку') }}</div>
      </div>
    </div>
  </div>
</template>

<script>
import { tr as _tr } from '@/i18n';
import apiMixin from '../../mixins/apiMixin';
import testNamesMixin from '../../mixins/testNamesMixin';
import { allows } from '../../utils/resultRules';

export default {
  name: 'WorkRacksPage',
  mixins: [apiMixin, testNamesMixin],
  data () {
    return {
      racks: [], analyzers: [], worklist: null, current: null, found: null, lookupBarcode: '', place: { barcode: '', position: null },
      form: { code: '', name: '', kind: 'DEPARTMENT', positionsCount: 50, analyzerId: '' },
      kinds: [{ label: _tr('Відділення'), value: 'DEPARTMENT' }, { label: _tr('Аналізатор'), value: 'ANALYZER' }],
      columns: [
        { name: 'code', label: _tr('Код'), field: 'code', align: 'left', sortable: true },
        { name: 'name', label: _tr('Назва'), field: 'name', align: 'left' },
        { name: 'kind', label: _tr('Тип'), field: r => (r.kind === 'ANALYZER' ? _tr('Аналізатор') : _tr('Відділення')), align: 'left' },
        { name: 'fill', label: _tr('Заповнено'), align: 'left' }
      ]
    };
  },
  computed: {
    canManage () { return allows(this.$store.state.context.rights, 'WorkRackManage'); },
    bySlot () { const m = {}; ((this.current && this.current.positions) || []).forEach(p => { m[p.position] = p; }); return m; }
  },
  async created () {
    this.reload();
    this.analyzers = ((await this.callApi(() => this.$api.getAnalyzers(), { silent: true })) || []).map(a => ({ id: a.id, name: a.name }));
  },
  methods: {
    async reload () {
      this.racks = (await this.callApi(() => this.$api.workRacks())) || [];
      if (this.current) await this.select({ id: this.current.rack.id });
    },
    async select (r) {
      this.current = await this.callApi(() => this.$api.workRack(r.id));
      this.worklist = this.current && this.current.rack.kind === 'ANALYZER' ? await this.callApi(() => this.$api.workRackWorklist(r.id), { silent: true }) : null;
    },
    async create () {
      const body = { ...this.form, analyzerId: this.form.kind === 'ANALYZER' ? this.form.analyzerId : undefined };
      const created = await this.callApi(() => this.$api.createWorkRack(body), { success: _tr('Штатив створено') });
      if (created) { this.form = { code: '', name: '', kind: 'DEPARTMENT', positionsCount: 50, analyzerId: '' }; await this.reload(); await this.select({ id: created.id }); }
    },
    async doPlace () {
      const res = await this.callApi(() => this.$api.placeInWorkRack(this.current.rack.id, { barcode: this.place.barcode.trim(), position: this.place.position || undefined }));
      if (res) { this.$q.notify({ type: 'positive', message: res.assignedTests && res.assignedTests.length ? _tr('Позиція {0}, на аналізатор: {1}', [res.position, res.assignedTests.join(', ')]) : _tr('Позиція {0}', [res.position]) }); this.place = { barcode: '', position: null }; this.reload(); }
    },
    async releaseOne (p) { await this.callApi(() => this.$api.releaseWorkRack(this.current.rack.id, { position: p.position })); this.reload(); },
    releaseAll () {
      this.$q.dialog({ title: _tr('Звільнити штатив'), message: _tr('Усі проби буде знято зі штатива. Продовжити?'), cancel: true }).onOk(async () => {
        await this.callApi(() => this.$api.releaseWorkRack(this.current.rack.id, {}), { success: _tr('Штатив звільнено') });
        this.reload();
      });
    },
    openMap () { window.open(this.$api.absoluteUrl(`/work-racks/${this.current.rack.id}/map`), '_blank'); },
    async lookup () { this.found = await this.callApi(() => this.$api.lookupWorkRack({ barcode: this.lookupBarcode.trim() })); }
  }
};
</script>

<style scoped>
.rack-grid { display: grid; grid-template-columns: repeat(auto-fill, minmax(110px, 1fr)); gap: 6px; }
.rack-cell { border: 1px solid #cfd8dc; border-radius: 4px; padding: 4px 6px; min-height: 48px; }
.rack-cell.occupied { background: #e3f2fd; border-color: #64b5f6; }
</style>
