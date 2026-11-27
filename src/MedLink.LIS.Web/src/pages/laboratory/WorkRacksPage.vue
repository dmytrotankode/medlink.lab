<template>
  <div class="work-racks-page" data-testid="workRacksPage">
    <page-header title="Робочі штативи" icon="fas fa-vials" subtitle="Штативи відділення й аналізатора: розміщення проб за позиціями, карта штатива, звільнення" :breadcrumbs="[{ label: 'Робочі штативи' }]">
      <q-btn flat dense color="primary" icon="refresh" label="Оновити" :loading="loading" @click="reload" />
    </page-header>

    <div class="row q-col-gutter-sm">
      <div class="col-12 col-md-5">
        <div class="medlink-card q-pa-sm q-mb-sm">
          <div class="text-subtitle2 q-mb-sm">Новий штатив</div>
          <div class="row q-col-gutter-sm">
            <div class="col-6"><q-input v-model="form.code" dense outlined label="Код" data-guide-id="rack-code" data-testid="rackCode" /></div>
            <div class="col-6"><q-input v-model.number="form.positionsCount" type="number" dense outlined label="Позицій" data-guide-id="rack-size" data-testid="rackSize" /></div>
            <div class="col-12"><q-input v-model="form.name" dense outlined label="Назва" data-guide-id="rack-name" /></div>
            <div class="col-12"><q-select v-model="form.kind" :options="kinds" emit-value map-options dense outlined label="Тип" data-guide-id="rack-kind" /></div>
            <div v-if="form.kind === 'ANALYZER'" class="col-12"><q-input v-model="form.analyzerId" dense outlined label="ID аналізатора" /></div>
            <div class="col-12 text-right"><q-btn unelevated color="primary" icon="add" label="Створити" :disable="!canManage || !form.code || !form.name" data-guide-id="rack-create" data-testid="rackCreate" @click="create" /></div>
          </div>
        </div>
        <div class="medlink-card">
          <q-table :data="racks" :columns="columns" row-key="id" dense flat hide-bottom :pagination="{ rowsPerPage: 0 }" no-data-label="Штативів ще немає" data-testid="racksTable" @row-click="(e, r) => select(r)">
            <template v-slot:body-cell-fill="props"><q-td :props="props">{{ props.row.used }} / {{ props.row.positionsCount }}</q-td></template>
          </q-table>
        </div>
        <div class="medlink-card q-pa-sm q-mt-sm">
          <div class="text-subtitle2 q-mb-sm">Де проба?</div>
          <q-input v-model="lookupBarcode" dense outlined label="Штрихкод проби" data-guide-id="rack-lookup" data-testid="rackLookup" @keyup.enter="lookup">
            <template v-slot:append><q-btn flat dense round icon="search" aria-label="Знайти" @click="lookup" /></template>
          </q-input>
          <div v-if="found" class="q-mt-sm" data-testid="lookupResult">Штатив <b>{{ found.rackCode }}</b>, позиція <b>{{ found.position }}</b></div>
        </div>
      </div>

      <div class="col-12 col-md-7">
        <div v-if="current" class="medlink-card q-pa-sm" data-testid="rackDetail">
          <div class="row items-center q-mb-sm">
            <div class="col text-subtitle2">{{ current.rack.code }} — {{ current.rack.name }} <span class="text-caption text-grey-7">{{ `вільно ${current.rack.free}` }}</span></div>
            <q-btn flat dense color="primary" icon="print" label="Карта" data-guide-id="rack-map" @click="openMap" />
            <q-btn flat dense color="negative" icon="lock_open" label="Звільнити штатив" :disable="!canManage || !current.positions.length" data-guide-id="rack-release-all" @click="releaseAll" />
          </div>
          <div class="row q-col-gutter-sm items-end q-mb-sm">
            <div class="col-12 col-md-5"><q-input v-model="place.barcode" dense outlined label="Штрихкод проби" data-guide-id="rack-place-barcode" data-testid="placeBarcode" @keyup.enter="doPlace" /></div>
            <div class="col-6 col-md-3"><q-input v-model.number="place.position" type="number" dense outlined label="Позиція (авто, якщо порожньо)" data-guide-id="rack-place-position" /></div>
            <div class="col-6 col-md-4 text-right"><q-btn unelevated color="primary" icon="input" label="Розмістити" :disable="!canManage || !place.barcode" data-guide-id="rack-place" data-testid="placeBtn" @click="doPlace" /></div>
          </div>
          <div class="rack-grid" data-testid="rackGrid">
            <div v-for="n in current.rack.positionsCount" :key="n" class="rack-cell" :class="{ occupied: bySlot[n] }" :title="bySlot[n] ? bySlot[n].barcode : 'вільно'">
              <div class="text-caption text-grey-7">{{ n }}</div>
              <div v-if="bySlot[n]" class="text-weight-medium">{{ bySlot[n].barcode }}
                <q-btn flat dense round size="xs" icon="close" aria-label="Звільнити позицію" :disable="!canManage" @click="releaseOne(bySlot[n])" />
              </div>
            </div>
          </div>
        </div>
        <div v-else class="medlink-card q-pa-md text-grey-7">Оберіть штатив зі списку.</div>
      </div>
    </div>
  </div>
</template>

<script>
import apiMixin from '../../mixins/apiMixin';
import { allows } from '../../utils/resultRules';

export default {
  name: 'WorkRacksPage',
  mixins: [apiMixin],
  data () {
    return {
      racks: [], current: null, found: null, lookupBarcode: '', place: { barcode: '', position: null },
      form: { code: '', name: '', kind: 'DEPARTMENT', positionsCount: 50, analyzerId: '' },
      kinds: [{ label: 'Відділення', value: 'DEPARTMENT' }, { label: 'Аналізатор', value: 'ANALYZER' }],
      columns: [
        { name: 'code', label: 'Код', field: 'code', align: 'left', sortable: true },
        { name: 'name', label: 'Назва', field: 'name', align: 'left' },
        { name: 'kind', label: 'Тип', field: r => (r.kind === 'ANALYZER' ? 'Аналізатор' : 'Відділення'), align: 'left' },
        { name: 'fill', label: 'Заповнено', align: 'left' }
      ]
    };
  },
  computed: {
    canManage () { return allows(this.$store.state.context.rights, 'WorkRackManage'); },
    bySlot () { const m = {}; ((this.current && this.current.positions) || []).forEach(p => { m[p.position] = p; }); return m; }
  },
  created () { this.reload(); },
  methods: {
    async reload () {
      this.racks = (await this.callApi(() => this.$api.workRacks())) || [];
      if (this.current) await this.select({ id: this.current.rack.id });
    },
    async select (r) { this.current = await this.callApi(() => this.$api.workRack(r.id)); },
    async create () {
      const body = { ...this.form, analyzerId: this.form.kind === 'ANALYZER' ? this.form.analyzerId : undefined };
      const created = await this.callApi(() => this.$api.createWorkRack(body), { success: 'Штатив створено' });
      if (created) { this.form = { code: '', name: '', kind: 'DEPARTMENT', positionsCount: 50, analyzerId: '' }; await this.reload(); await this.select({ id: created.id }); }
    },
    async doPlace () {
      const res = await this.callApi(() => this.$api.placeInWorkRack(this.current.rack.id, { barcode: this.place.barcode.trim(), position: this.place.position || undefined }));
      if (res) { this.$q.notify({ type: 'positive', message: `Позиція ${res.position}` }); this.place = { barcode: '', position: null }; this.reload(); }
    },
    async releaseOne (p) { await this.callApi(() => this.$api.releaseWorkRack(this.current.rack.id, { position: p.position })); this.reload(); },
    releaseAll () {
      this.$q.dialog({ title: 'Звільнити штатив', message: 'Усі проби буде знято зі штатива. Продовжити?', cancel: true }).onOk(async () => {
        await this.callApi(() => this.$api.releaseWorkRack(this.current.rack.id, {}), { success: 'Штатив звільнено' });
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
