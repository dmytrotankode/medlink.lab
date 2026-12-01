<template>
  <div data-guide-id="biobank-racks" class="biobank-page" data-testid="biobankPage">
    <page-header :title="$tr('Біобанк та кріо-архів')" icon="fas fa-snowflake" :breadcrumbs="[{ label: $tr('Біобанк') }]">
      <q-input v-model="searchBarcode" dense outlined :placeholder="$tr('Пошук за штрихкодом')" style="width: 220px" data-testid="biobankSearch" @keyup.enter="search">
        <template v-slot:prepend><q-icon name="qr_code_scanner" /></template>
      </q-input>
      <q-btn flat dense color="primary" icon="refresh" :loading="loading" @click="loadRacks" />
      <q-btn :disable="!can('BiobankPlace') || !rack" flat dense color="primary" icon="qr_code_scanner" :label="$tr('Сканування')" data-testid="scanMode" @click="openScan" />
      <q-btn :disable="!can('RackCreate')" unelevated dense color="primary" icon="add" :label="$tr('Новий штатив')" data-testid="rackCreate" @click="openRack(null)" />
    </page-header>

    <api-error-banner v-if="apiError && !apiOffline" :message="apiError" @retry="loadRacks" />

    <div class="row q-col-gutter-md">
      <!-- Список штативів -->
      <div class="col-12 col-md-3">
        <div class="medlink-card">
          <div class="medlink-card__title"><span>{{ $tr('Штативи / кріобокси') }}</span><span class="text-caption text-grey-6">{{ racks.length }}</span></div>
          <q-list dense separator>
            <q-item data-guide-id="biobank-rack" v-for="r in racks" :key="r.id" clickable :active="rack && rack.id === r.id" active-class="bg-blue-1 text-primary" @click="selectRack(r)" :data-testid="`rack-${r.code || r.id}`">
              <q-item-section avatar><q-icon name="ac_unit" :color="tempColor(r)" /></q-item-section>
              <q-item-section>
                <q-item-label class="text-weight-bold">{{ rackTitle(r) }}</q-item-label>
                <q-item-label caption>{{ rackCaption(r) }}</q-item-label>
              </q-item-section>
              <q-item-section side>
                <div class="row no-wrap">
                  <q-btn :disable="!can('RackUpdate')" flat dense round size="sm" icon="edit" color="primary" @click.stop="openRack(r)" />
                  <q-btn :disable="!can('RackDelete')" flat dense round size="sm" icon="delete" color="grey-7" @click.stop="askDeleteRack(r)" />
                </div>
              </q-item-section>
            </q-item>
          </q-list>
          <empty-state v-if="!racks.length && !loading" :title="$tr('Штативів немає')" icon="ac_unit" :hint="$tr('Створіть перший кріобокс')" />
        </div>
      </div>

      <!-- Сітка -->
      <div class="col-12 col-md-6">
        <div class="medlink-card q-pa-md" v-if="rack">
          <div class="row items-center justify-between q-mb-sm">
            <div>
              <div class="text-subtitle1 text-weight-bold">{{ rackTitle(rack) }} <span class="text-grey-7">{{ $tr('({0} комірок)', [capacity(rack)]) }}</span></div>
              <div class="text-caption text-grey-7">{{ $tr('Температура зберігання:') }} <b>{{ temp(rack) }}</b> {{ $tr('· Заповнено:') }} <b>{{ cells.filter(c => c.barcode).length }}/{{ capacity(rack) }}</b></div>
            </div>
            <div class="row q-gutter-sm text-caption items-center">
              <span v-for="l in legend" :key="l.label"><span class="legend-dot" :style="{ background: l.color }" /> {{ l.label }}</span>
            </div>
          </div>
          <div class="cryo-grid-8x12" data-testid="cryoGrid">
            <div />
            <div v-for="c in cols" :key="'h' + c" class="cryo-rowlabel">{{ String(c).padStart(2, '0') }}</div>
            <template v-for="r in rowsCount">
              <div :key="'r' + r" class="cryo-rowlabel">{{ rowLetter(r) }}</div>
              <div data-guide-id="biobank-cell"
                v-for="c in cols"
                :key="`${r}-${c}`"
                class="cryo-cell"
                :class="cellClass(r, c)"
                :style="cellStyle(r, c)"
                :data-testid="`cell-${rowLetter(r)}-${String(c).padStart(2, '0')}`"
                @click="selectCell(r, c)"
              >
                {{ rowLetter(r) }}-{{ String(c).padStart(2, '0') }}
                <q-tooltip v-if="cellAt(r, c) && cellAt(r, c).barcode">{{ $tr('{0} · {1} · до {2}', [cellAt(r, c).barcode, cellAt(r, c).biomaterialName || cellAt(r, c).biomaterial || '', _f('date')(cellAt(r, c).expiryAt)]) }}</q-tooltip>
              </div>
            </template>
          </div>
        </div>
        <div v-else class="medlink-card"><empty-state :title="$tr('Оберіть штатив')" icon="grid_on" :hint="$tr('Сітка 8×12 відобразить зайняті комірки за біоматеріалом і терміном')" /></div>
      </div>

      <!-- Паспорт комірки -->
      <div class="col-12 col-md-3">
        <div class="medlink-card" data-testid="cellPassport">
          <div class="medlink-card__title"><span>{{ $tr('Паспорт комірки {0}', [selected ? selected.label : '']) }}</span><q-badge v-if="selectedCell && selectedCell.barcode" color="positive" :label="$tr('зайнята')" /><q-badge v-else-if="selected" color="grey-6" :label="$tr('вільна')" /></div>
          <div v-if="!selected" class="q-pa-md text-grey-6 text-caption">{{ $tr('Клікніть по комірці сітки.') }}</div>
          <div v-else-if="selectedCell && selectedCell.barcode" class="q-pa-md">
            <div class="text-caption text-grey-7">{{ $tr('Штрихкод зразка') }}</div>
            <a href="#" class="mono text-h6 text-primary" @click.prevent="$router.push({ name: 'lab-phlebotomy', query: { barcode: selectedCell.barcode } })">{{ selectedCell.barcode }}</a>
            <div class="q-mt-sm text-body2">
              <div v-if="selectedCell.patientName">{{ $tr('Пацієнт:') }} <b>{{ selectedCell.patientName }}</b></div>
              <div>{{ $tr('Біоматеріал:') }} <b>{{ selectedCell.biomaterialName || selectedCell.biomaterial || '—' }}</b></div>
              <div>{{ $tr('Розміщено: {0}', [_f('datetime')(selectedCell.placedAt || selectedCell.createdOn)]) }}</div>
              <div :class="expired(selectedCell) ? 'text-negative text-weight-bold' : ''">{{ $tr('Придатний до: {0}', [_f('date')(selectedCell.expiryAt)]) }}</div>
              <div v-if="selectedCell.orderNumber">{{ $tr('Замовлення:') }} <router-link v-if="selectedCell.orderId" :to="{ name: 'lab-order-card', params: { id: selectedCell.orderId } }">{{ selectedCell.orderNumber }}</router-link><span v-else>{{ selectedCell.orderNumber }}</span></div>
            </div>
            <div class="column q-gutter-sm q-mt-md">
              <q-btn :disable="!can('BiobankCellUpdate')" color="primary" icon="edit" :label="$tr('Редагувати')" no-caps @click="openEditCell" />
              <q-btn :disable="!can('BiobankRemove')" outline color="negative" icon="eject" :label="$tr('Вилучити / утилізувати')" no-caps data-testid="cellRemove" @click="removeOpen = true" />
            </div>
          </div>
          <div v-else class="q-pa-md">
            <div class="text-caption text-grey-7 q-mb-sm">{{ $tr('Комірка вільна — розмістіть зразок') }}</div>
            <q-btn :disable="!can('BiobankPlace')" color="primary" icon="add_location_alt" :label="$tr('Розмістити зразок')" no-caps class="full-width" data-testid="cellPlace" @click="openPlace" />
          </div>
        </div>
        <div v-if="searchResult" class="medlink-card q-mt-md q-pa-md" data-testid="searchResult">
          <div class="section-title">{{ $tr('Результат пошуку') }}</div>
          <div class="mono text-weight-bold">{{ searchResult.barcode }}</div>
          <div class="text-body2">{{ searchResult.rackName || searchResult.rackCode }} · {{ searchResult.position || (searchResult.row + '-' + searchResult.col) }}</div>
          <q-btn flat dense color="primary" :label="$tr('Показати')" @click="gotoSearchResult" />
        </div>
      </div>
    </div>

    <!-- Діалог штатива -->
    <q-dialog v-model="rackOpen" persistent>
      <q-card style="min-width: 520px" data-testid="rackDialog">
        <q-card-section class="row items-center bg-primary text-white q-py-sm"><q-icon name="ac_unit" class="q-mr-sm" /><div class="text-subtitle1 text-weight-bold">{{ rackForm.id ? $tr('Штатив / кріобокс') : $tr('Новий штатив') }}</div><q-space /><q-btn flat round dense icon="close" v-close-popup /></q-card-section>
        <q-card-section class="q-gutter-y-sm">
          <div class="row q-col-gutter-sm">
            <div class="col-6"><q-input v-model="rackForm.code" outlined dense :label="$tr('Код *')" data-testid="rackCode" :error="rackTouched && !rackForm.code" hide-bottom-space /></div>
            <div class="col-6"><q-input v-model="rackForm.name" outlined dense :label="$tr('Назва')" data-testid="rackName" /></div>
            <div class="col-6"><q-input data-guide-id="biobank-rack-loc" v-model="rackForm.freezerName" outlined dense :label="$tr('Морозильник')" /></div>
            <div class="col-6"><q-input v-model="rackForm.shelfNumber" outlined dense :label="$tr('Полиця')" /></div>
            <div class="col-4"><q-input v-model="rackForm.temperatureCelsius" outlined dense inputmode="decimal" :label="$tr('Температура, °C')" /></div>
            <div class="col-4"><q-input v-model.number="rackForm.rowsCount" outlined dense type="number" min="1" max="26" :label="$tr('Рядків')" /></div>
            <div class="col-4"><q-input v-model.number="rackForm.colsCount" outlined dense type="number" min="1" max="50" :label="$tr('Стовпців')" /></div>
          </div>
          <div v-if="rackError" class="text-negative">{{ rackError }}</div>
        </q-card-section>
        <q-card-actions align="right" class="bg-grey-1"><q-btn flat :label="$tr('Скасувати')" v-close-popup /><q-btn color="primary" icon="save" :label="$tr('Зберегти')" :loading="saving" data-testid="rackSave" @click="saveRack" /></q-card-actions>
      </q-card>
    </q-dialog>

    <!-- Розміщення / редагування комірки -->
    <q-dialog v-model="placeOpen" persistent>
      <q-card style="min-width: 460px" data-testid="placeDialog">
        <q-card-section class="row items-center bg-primary text-white q-py-sm"><q-icon name="add_location_alt" class="q-mr-sm" /><div class="text-subtitle1 text-weight-bold">{{ placeForm.id ? $tr('Комірка') : $tr('Розміщення зразка') }} {{ selected && selected.label }}</div><q-space /><q-btn flat round dense icon="close" v-close-popup /></q-card-section>
        <q-card-section class="q-gutter-y-sm">
          <q-input v-model="placeForm.barcode" outlined dense :label="$tr('Штрихкод зразка *')" autofocus data-testid="placeBarcode" @keyup.enter="savePlace" />
          <q-input v-model="placeForm.expiryAt" outlined dense type="date" stack-label :label="$tr('Придатний до *')" data-testid="placeExpiry" />
          <q-input v-model="placeForm.note" outlined dense :label="$tr('Примітка')" />
          <div v-if="placeError" class="text-negative">{{ placeError }}</div>
        </q-card-section>
        <q-card-actions align="right" class="bg-grey-1"><q-btn flat :label="$tr('Скасувати')" v-close-popup /><q-btn color="primary" icon="save" :label="$tr('Зберегти')" :loading="saving" :disable="!placeForm.barcode || !placeForm.expiryAt" data-testid="placeSave" @click="savePlace" /></q-card-actions>
      </q-card>
    </q-dialog>

    <!-- Масове розміщення сканером: кожна проба йде у наступну вільну комірку штатива -->
    <q-dialog v-model="scanOpen" persistent>
      <q-card style="min-width: 460px" data-testid="scanDialog">
        <q-card-section class="row items-center bg-primary text-white q-py-sm"><q-icon name="qr_code_scanner" class="q-mr-sm" /><div class="text-subtitle1 text-weight-bold">{{ $tr('Розміщення сканером') }} {{ rack && rackTitle(rack) }}</div><q-space /><q-btn flat round dense icon="close" v-close-popup /></q-card-section>
        <q-card-section>
          <barcode-scanner @scan="addScan" />
          <q-list v-if="scanList.length" dense separator class="q-mt-sm scan-list">
            <q-item v-for="(b, i) in scanList" :key="b.barcode">
              <q-item-section><q-item-label class="mono">{{ b.barcode }}</q-item-label><q-item-label v-if="b.message" caption :class="b.ok ? 'text-positive' : 'text-negative'">{{ b.message }}</q-item-label></q-item-section>
              <q-item-section side><q-btn v-if="b.ok === undefined" flat dense round size="sm" icon="close" @click="scanList.splice(i, 1)" /><q-icon v-else :name="b.ok ? 'check_circle' : 'error'" :color="b.ok ? 'positive' : 'negative'" /></q-item-section>
            </q-item>
          </q-list>
        </q-card-section>
        <q-card-actions align="right" class="bg-grey-1"><q-btn flat :label="$tr('Закрити')" v-close-popup /><q-btn color="primary" icon="input" :label="$tr('Розмістити ({0})', [pendingScans])" :loading="saving" :disable="!pendingScans" data-testid="scanPlace" @click="placeScans" /></q-card-actions>
      </q-card>
    </q-dialog>

    <confirm-dialog v-model="removeOpen" :title="$tr('Вилучити зразок із комірки')" :message="$tr('Зразок {0} буде вилучено з {1}. Вкажіть причину (повторний аналіз / утилізація).', [selectedCell && selectedCell.barcode, selected && selected.label])" :ok-label="$tr('Вилучити')" color="negative" icon="eject" with-reason reason-required @confirm="doRemove" />
    <confirm-dialog v-model="deleteRackOpen" :title="$tr('Видалити штатив')" :message="$tr('Штатив буде видалено (лише порожній).')" :ok-label="$tr('Видалити')" color="negative" icon="delete" @confirm="doDeleteRack" />
  </div>
</template>

<script>
import { tr as _tr } from '@/i18n';
import apiMixin from '../../mixins/apiMixin';
import canMixin from '../../mixins/canMixin';
import { parseDecimal } from '../../utils/format';

const COLORS = { serum: '#d04f45', plasma: '#7c3aed', edta: '#4274A7', urine: '#f2c037', other: '#318F94' };

export default {
  name: 'BiobankArchive',
  mixins: [apiMixin, canMixin],
  data () {
    return {
      rackTouched: false, racks: [], rack: null, cells: [],
      selected: null, searchBarcode: '', searchResult: null,
      scanOpen: false, scanList: [], rackOpen: false, placeOpen: false, removeOpen: false, deleteRackOpen: false,
      rackForm: {}, rackError: '', placeForm: {}, placeError: '', saving: false, activeRack: null,
      legend: [
        { label: _tr('Сироватка'), color: COLORS.serum }, { label: _tr('Плазма'), color: COLORS.plasma }, { label: _tr('ЕДТА / кров'), color: COLORS.edta },
        { label: _tr('Сеча / інше'), color: COLORS.urine }, { label: _tr('Термін ≤ 30 дн'), color: '#ff9800' }, { label: _tr('Прострочено'), color: '#212121' }
      ]
    };
  },
  computed: {
    rowsCount () { return Number(this.rack && this.rack.rowsCount) || 8; },
    cols () { const n = Number(this.rack && this.rack.colsCount) || 12; return Array.from({ length: n }, (_, i) => i + 1); },
    pendingScans () { return this.scanList.filter(b => b.ok === undefined).length; },
    selectedCell () { return this.selected ? this.cellAt(this.selected.row, this.selected.col) : null; }
  },
  created () { this.loadRacks(); },
  methods: {
    rowLetter (r) { return String.fromCharCode(64 + r); },
    capacity (r) { return r.capacity || (Number(r.rowsCount) || 8) * (Number(r.colsCount) || 12); },
    occupied (r) { return r.id === (this.rack && this.rack.id) && this.cells.length ? this.cells.filter(c => c.barcode).length : (Number(r.occupied) || 0); },
    temp (r) { const t = Number(r.temperatureCelsius); return isNaN(t) ? '—' : `${String(t).replace('-', '−')} °C`; },
    rackTitle (r) { return String(r.name || r.code || '').replace(/,\s*[-−+]?\d+\s*°\s*C(?=\))/i, ''); },
    rackCaption (r) { return [[r.freezerName, r.shelfNumber].filter(Boolean).join(' / '), this.temp(r), `${this.occupied(r)}/${this.capacity(r)}`].filter(Boolean).join(' · '); },
    tempColor (r) { const t = Number(r.temperatureCelsius); if (isNaN(t)) return 'light-blue-4'; return t <= -70 ? 'light-blue-8' : (t <= -15 ? 'light-blue-5' : 'teal-5'); },
    cellAt (r, c) {
      return this.cells.find(x => {
        const row = typeof x.row === 'string' ? x.row.toUpperCase().charCodeAt(0) - 64 : Number(x.row);
        return row === r && Number(x.col) === c;
      }) || null;
    },
    expired (cell) { return cell.expiryAt && new Date(cell.expiryAt) < new Date(); },
    soon (cell) { if (!cell.expiryAt) return false; const d = (new Date(cell.expiryAt) - new Date()) / 86400000; return d >= 0 && d <= 30; },
    cellColor (cell) {
      if (!cell || !cell.barcode) return null;
      if (this.expired(cell)) return '#212121';
      if (this.soon(cell)) return '#ff9800';
      const b = (cell.biomaterialCode || cell.biomaterialName || cell.biomaterial || '').toString().toLowerCase();
      if (b.includes('серов') || b.includes('serum') || b.includes('сир')) return COLORS.serum;
      if (b.includes('плазм') || b.includes('plasma')) return COLORS.plasma;
      if (b.includes('кров') || b.includes('edta') || b.includes('едта') || b.includes('blood')) return COLORS.edta;
      if (b.includes('сеч') || b.includes('urine')) return COLORS.urine;
      return COLORS.other;
    },
    cellClass (r, c) {
      const cell = this.cellAt(r, c);
      const cls = [];
      if (!cell || !cell.barcode) cls.push('cryo-cell--empty');
      if (this.selected && this.selected.row === r && this.selected.col === c) cls.push('cryo-cell--selected');
      return cls;
    },
    cellStyle (r, c) { const color = this.cellColor(this.cellAt(r, c)); return color ? { background: color, color: color === '#f2c037' ? '#333' : '#fff' } : {}; },
    async loadRacks () {
      const res = await this.callApi(() => this.$api.racks());
      if (res === undefined) return;
      this.racks = this.asList(res);
      if (this.rack) { const fresh = this.racks.find(r => r.id === this.rack.id); if (fresh) this.rack = fresh; }
      else if (this.racks.length) this.selectRack(this.racks[0]);
      if (this.rack) this.loadCells();
    },
    async selectRack (r) { this.rack = r; this.selected = null; await this.loadCells(); },
    async loadCells () {
      if (!this.rack) return;
      try { const res = await this.$api.rackCells(this.rack.id); this.cells = this.asList(res.cells ? res.cells : res); } catch (e) { this.cells = []; this.notifyError(e); }
    },
    selectCell (r, c) { this.selected = { row: r, col: c, label: `${this.rowLetter(r)}-${String(c).padStart(2, '0')}` }; },
    openRack (r) {
      this.activeRack = r;
      this.rackForm = r ? { id: r.id, code: r.code, name: r.name, freezerName: r.freezerName || '', shelfNumber: r.shelfNumber || '', roomNumber: r.roomNumber || '', temperatureCelsius: String(r.temperatureCelsius), rowsCount: r.rowsCount || 8, colsCount: r.colsCount || 12 } : { id: null, code: '', name: '', freezerName: '', shelfNumber: '', roomNumber: '', temperatureCelsius: '-80', rowsCount: 8, colsCount: 12 };
      this.rackError = ''; this.rackTouched = false; this.rackOpen = true;
    },
    async saveRack () {
      this.rackTouched = true; this.rackError = '';
      if (!this.rackForm.code) { this.rackError = _tr('Вкажіть код штатива'); return; }
      const t = parseDecimal(this.rackForm.temperatureCelsius);
      if (t === null) { this.rackError = _tr('Вкажіть температуру зберігання, наприклад −80'); return; }
      this.saving = true;
      const f = this.rackForm;
      const body = { code: f.code, name: f.name || f.code, roomNumber: f.roomNumber || null, freezerName: f.freezerName || null, shelfNumber: f.shelfNumber || null, temperatureCelsius: t, rowsCount: Number(f.rowsCount) || 8, colsCount: Number(f.colsCount) || 12 };
      try {
        const res = this.rackForm.id ? await this.$api.updateRack(this.rackForm.id, body) : await this.$api.createRack(body);
        this.notifyOk(_tr('Штатив збережено')); this.rackOpen = false;
        await this.loadRacks();
        if (res && res.id) { const r = this.racks.find(x => x.id === res.id); if (r) this.selectRack(r); }
      } catch (e) { this.rackError = e.userMessage || _tr('Помилка'); } finally { this.saving = false; }
    },
    askDeleteRack (r) { this.activeRack = r; this.deleteRackOpen = true; },
    async doDeleteRack () { try { await this.$api.deleteRack(this.activeRack.id); this.notifyOk(_tr('Штатив видалено')); if (this.rack && this.rack.id === this.activeRack.id) { this.rack = null; this.cells = []; } this.loadRacks(); } catch (e) { this.notifyError(e); } },
    openPlace () { this.placeForm = { id: null, barcode: this.searchBarcode || '', expiryAt: '', note: '' }; this.placeError = ''; this.placeOpen = true; },
    openEditCell () { const c = this.selectedCell; this.placeForm = { id: c.id, barcode: c.barcode, expiryAt: (c.expiryAt || '').slice(0, 10), note: c.note || '' }; this.placeError = ''; this.placeOpen = true; },
    async savePlace () {
      this.saving = true; this.placeError = '';
      const body = { rackId: this.rack.id, row: this.rowLetter(this.selected.row), col: this.selected.col, barcode: this.placeForm.barcode.trim(), expiryAt: this.placeForm.expiryAt, note: this.placeForm.note || null };
      try {
        if (this.placeForm.id) await this.$api.updateCell(this.placeForm.id, body); else await this.$api.placeCell(body);
        this.notifyOk(_tr('Зразок розміщено у {0}', [this.selected.label])); this.placeOpen = false; this.loadCells(); this.loadRacks();
      } catch (e) { this.placeError = e.userMessage || _tr('Помилка'); } finally { this.saving = false; }
    },
    openScan () { this.scanList = []; this.scanOpen = true; },
    addScan (code) { if (!this.scanList.some(b => b.barcode === code)) this.scanList.push({ barcode: code }); },
    async placeScans () {
      const todo = this.scanList.filter(b => b.ok === undefined).map(b => b.barcode);
      this.saving = true;
      const res = await this.callApi(() => this.$api.placeCellsBatch({ rackId: this.rack.id, barcodes: todo }), { loading: false });
      this.saving = false;
      if (!res) return;
      const by = {}; (res.results || []).forEach(r => { by[r.barcode] = r; });
      this.scanList = this.scanList.map(b => (by[b.barcode] ? { barcode: b.barcode, ok: by[b.barcode].ok, message: by[b.barcode].ok ? by[b.barcode].coordinate : by[b.barcode].message } : b));
      this.notifyOk(_tr('Розміщено: {0} з {1}', [res.placed, res.total]));
      this.loadCells(); this.loadRacks();
    },
    async doRemove (reason) { try { await this.$api.removeCell(this.selectedCell.id, reason); this.notifyOk(_tr('Зразок вилучено')); this.loadCells(); this.loadRacks(); } catch (e) { this.notifyError(e); } },
    async search () {
      const code = (this.searchBarcode || '').trim(); if (!code) return;
      this.searchResult = null;
      try {
        const res = await this.$api.biobankSearch(code);
        const hit = Array.isArray(res) ? res[0] : res;
        if (!hit || !(hit.rackId || hit.rack)) { this.$q.notify({ type: 'warning', message: _tr('Зразок {0} не знайдено в архіві', [code]) }); return; }
        this.searchResult = { ...hit, barcode: code };
        this.gotoSearchResult();
      } catch (e) { if (e.apiStatus === 404) this.$q.notify({ type: 'warning', message: _tr('Зразок {0} не знайдено в архіві', [code]) }); else this.notifyError(e); }
    },
    async gotoSearchResult () {
      const hit = this.searchResult; if (!hit) return;
      const rackId = hit.rackId || (hit.rack && hit.rack.id);
      const r = this.racks.find(x => x.id === rackId);
      if (r) await this.selectRack(r);
      const row = typeof hit.row === 'string' ? hit.row.toUpperCase().charCodeAt(0) - 64 : Number(hit.row);
      if (row && hit.col) this.selectCell(row, Number(hit.col));
    }
  }
};
</script>

<style scoped>
.legend-dot { display: inline-block; width: 10px; height: 10px; border-radius: 2px; vertical-align: middle; margin-right: 3px; }
</style>
