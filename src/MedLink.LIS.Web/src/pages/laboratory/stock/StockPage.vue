<template>
  <div class="stock-page" data-testid="stockPage">
    <page-header title="Склад і собівартість" icon="fas fa-warehouse" subtitle="Витратні матеріали: залишки, рух, інвентаризація, заявки на закупівлю, нормативи витрат і собівартість дослідження" :breadcrumbs="[{ label: 'Склад' }]">
      <q-btn flat dense color="primary" icon="refresh" label="Оновити" :loading="loading" data-guide-id="stock-refresh" @click="loadAll" />
    </page-header>

    <div v-if="alerts.length" class="q-mb-sm" data-guide-id="stock-alerts">
      <q-banner dense class="bg-orange-2" data-testid="stockAlerts">
        <q-icon name="warning" /> Нижче мінімуму: <b>{{ alerts.length }}</b> поз.
        <span v-for="a in alerts.slice(0, 4)" :key="a.itemId + (a.divisionId || '')" class="q-ml-sm">{{ a.itemName }} ({{ a.balance }} {{ a.unit }})</span>
      </q-banner>
    </div>

    <q-tabs v-model="tab" dense align="left" class="text-primary" data-guide-id="stock-tabs">
      <q-tab name="balances" label="Залишки" data-guide-id="stock-tab-balances" />
      <q-tab name="items" label="Номенклатура" data-guide-id="stock-tab-items" />
      <q-tab name="movements" label="Рух" data-guide-id="stock-tab-movements" />
      <q-tab name="inventory" label="Інвентаризація" data-guide-id="stock-tab-inventory" />
      <q-tab name="purchase" label="Заявки" data-guide-id="stock-tab-purchase" />
      <q-tab name="cost" label="Собівартість" data-guide-id="stock-tab-cost" />
    </q-tabs>
    <q-separator />

    <q-tab-panels v-model="tab" animated class="bg-transparent">
      <!-- Залишки -->
      <q-tab-panel name="balances">
        <q-table :data="balances" :columns="[{ name: 'itemName', label: 'Позиція', field: 'itemName', align: 'left' }, { name: 'divisionName', label: 'Склад', field: 'divisionName', align: 'left' }, { name: 'qty', label: 'Залишок', field: 'qty', align: 'right' }, { name: 'lots', label: 'Лоти', align: 'left' }]" row-key="itemId" dense flat :rows-per-page-options="[25, 100]" no-data-label="Залишків немає" data-guide-id="stock-balances-table">
          <template v-slot:body="props">
            <q-tr :props="props">
              <q-td key="itemName" :props="props">{{ props.row.itemName }}</q-td>
              <q-td key="divisionName" :props="props">{{ props.row.divisionName }}</q-td>
              <q-td key="qty" :props="props"><b>{{ props.row.qty }}</b> {{ props.row.unit }}</q-td>
              <q-td key="lots" :props="props"><q-chip v-for="l in props.row.lots" :key="l.lotNumber" dense square :color="l.expired ? 'red-2' : 'grey-3'">{{ l.lotNumber || 'без лота' }}: {{ l.qty }}</q-chip></q-td>
            </q-tr>
          </template>
        </q-table>
      </q-tab-panel>

      <!-- Номенклатура -->
      <q-tab-panel name="items">
        <div class="row items-center q-mb-sm"><q-btn v-if="canManage" unelevated dense color="primary" icon="add" label="Нова позиція" data-guide-id="stock-item-add" @click="openItem()" /></div>
        <q-table :data="items" :columns="itemColumns" row-key="id" dense flat :rows-per-page-options="[25, 100]" no-data-label="Номенклатура порожня" data-guide-id="stock-items-table">
          <template v-slot:body="props">
            <q-tr :props="props" :class="canManage ? 'cursor-pointer' : ''" @click="canManage && openItem(props.row)">
              <q-td key="code" :props="props">{{ props.row.code }}</q-td>
              <q-td key="name" :props="props">{{ props.row.name }}</q-td>
              <q-td key="category" :props="props">{{ props.row.categoryLabel }}</q-td>
              <q-td key="unit" :props="props">{{ props.row.unit }} <span v-if="props.row.packSize" class="text-grey-7">(упак. {{ props.row.packSize }})</span></q-td>
              <q-td key="packPrice" :props="props">{{ props.row.packPrice != null ? props.row.packPrice : '—' }}</q-td>
              <q-td key="unitValue" :props="props">{{ props.row.unitValue != null ? props.row.unitValue : '—' }}</q-td>
            </q-tr>
          </template>
        </q-table>
      </q-tab-panel>

      <!-- Рух -->
      <q-tab-panel name="movements">
        <div class="row q-gutter-sm q-mb-sm">
          <q-btn v-if="canMove" unelevated dense color="primary" icon="add_box" label="Надходження" data-guide-id="stock-receipt" @click="openMove('receipt')" />
          <q-btn v-if="canMove" unelevated dense color="primary" icon="compare_arrows" label="Переміщення" data-guide-id="stock-transfer" @click="openMove('transfer')" />
          <q-btn v-if="canMove" unelevated dense color="negative" icon="remove_circle" label="Списання" data-guide-id="stock-writeoff" @click="openMove('writeoff')" />
          <q-btn v-if="canMove" flat dense color="primary" icon="calculate" label="Списати за нормами" data-guide-id="stock-autoconsume" @click="autoConsume" />
        </div>
        <q-table :data="movements" :columns="[{ name: 'at', label: 'Коли', field: 'at', align: 'left' }, { name: 'itemName', label: 'Позиція', field: 'itemName', align: 'left' }, { name: 'kind', label: 'Вид', field: 'kindLabel', align: 'left' }, { name: 'qty', label: 'Кількість', field: 'qty', align: 'right' }, { name: 'lot', label: 'Лот', field: 'lotNumber', align: 'left' }, { name: 'doc', label: 'Документ', field: 'documentNumber', align: 'left' }]" row-key="id" dense flat :rows-per-page-options="[25, 100]" no-data-label="Рухів немає" data-guide-id="stock-movements-table" />
      </q-tab-panel>

      <!-- Інвентаризація -->
      <q-tab-panel name="inventory">
        <div class="row q-gutter-sm q-mb-sm items-center">
          <q-btn v-if="canMove" unelevated dense color="primary" icon="fact_check" label="Почати інвентаризацію" data-guide-id="stock-inventory-start" @click="startInventory" />
          <q-select v-model="inventoryId" :options="inventories" option-value="id" option-label="number" emit-value map-options dense outlined label="Акт" style="min-width: 220px" @input="loadInventory" />
        </div>
        <div v-if="inventory" data-guide-id="stock-inventory-act">
          <div class="q-mb-sm">№ {{ inventory.number }} · {{ inventory.status === 'POSTED' ? 'проведено' : 'відкрита' }} · розбіжностей: {{ inventory.discrepancies }} · на суму {{ inventory.discrepancyValue }}</div>
          <q-markup-table dense flat>
            <thead><tr><th class="text-left">Позиція</th><th>Облікова</th><th>Фактична</th><th>Різниця</th></tr></thead>
            <tbody>
              <tr v-for="l in inventory.lines" :key="l.id">
                <td>{{ l.itemName }}</td><td class="text-right">{{ l.expectedQty }}</td>
                <td class="text-right"><q-input v-if="inventory.status !== 'POSTED'" v-model.number="l.countedQty" type="number" dense outlined style="max-width: 120px" @blur="saveCount(l)" /><span v-else>{{ l.countedQty }}</span></td>
                <td class="text-right" :class="l.difference ? 'text-negative' : ''">{{ l.difference }}</td>
              </tr>
            </tbody>
          </q-markup-table>
          <q-btn v-if="canMove && inventory.status !== 'POSTED'" class="q-mt-sm" unelevated color="primary" icon="done_all" label="Провести коригування" data-guide-id="stock-inventory-post" @click="postInventory" />
        </div>
      </q-tab-panel>

      <!-- Заявки -->
      <q-tab-panel name="purchase">
        <q-list bordered separator data-guide-id="stock-purchase-list">
          <q-item v-for="r in requests" :key="r.id">
            <q-item-section>
              <q-item-label>{{ r.number }} · {{ r.divisionName || 'Склад лабораторії' }} <q-chip dense square :color="r.status === 'DRAFT' ? 'amber-2' : 'green-2'">{{ r.status === 'DRAFT' ? 'Чернетка' : 'Відправлено' }}</q-chip></q-item-label>
              <q-item-label caption><span v-for="l in r.lines" :key="l.id" class="q-mr-sm">{{ l.itemName }} — {{ l.qty }}</span></q-item-label>
            </q-item-section>
            <q-item-section side>
              <div class="row q-gutter-xs">
                <q-btn dense flat icon="download" label="CSV" @click="$openApiFile(exportUrl(r.id), { download: true })" data-guide-id="stock-purchase-export" />
                <q-btn v-if="r.status === 'DRAFT' && canManage" dense unelevated color="primary" icon="send" label="Відправити" data-guide-id="stock-purchase-send" @click="sendRequest(r)" />
              </div>
            </q-item-section>
          </q-item>
          <q-item v-if="!requests.length"><q-item-section class="text-grey-7">Заявок немає — чернетка формується автоматично, коли залишок опускається нижче мінімуму</q-item-section></q-item>
        </q-list>
      </q-tab-panel>

      <!-- Собівартість -->
      <q-tab-panel name="cost">
        <div class="row q-gutter-sm items-end q-mb-sm">
          <q-input v-model="cost.from" type="date" dense outlined stack-label label="З" />
          <q-input v-model="cost.to" type="date" dense outlined stack-label label="По" />
          <q-btn unelevated color="primary" icon="calculate" label="Розрахувати" data-guide-id="stock-cost-run" @click="loadCost" />
          <q-space />
          <q-input v-model="norm.testCode" dense outlined label="Код показника для норми" style="width: 200px" data-guide-id="stock-norm-test" />
          <q-select v-model="norm.itemId" :options="itemOptions" emit-value map-options dense outlined label="Матеріал" style="min-width: 220px" />
          <q-input v-model.number="norm.qty" type="number" dense outlined label="На 1 тест" style="width: 110px" />
          <q-btn v-if="canManage" unelevated color="primary" icon="save" label="Зберегти норму" :disable="!norm.testCode || !norm.itemId || !norm.qty" data-guide-id="stock-norm-save" @click="saveNorm" />
        </div>
        <q-table v-if="costReport" :data="costReport.rows" :columns="costColumns" row-key="testCode" dense flat :rows-per-page-options="[25, 100]" no-data-label="Норм витрат ще не задано" data-guide-id="stock-cost-table">
          <template v-slot:bottom><span class="q-ml-md">Разом витрат: <b>{{ costReport.totalCost }}</b></span></template>
        </q-table>
      </q-tab-panel>
    </q-tab-panels>

    <!-- Позиція -->
    <q-dialog v-model="itemOpen">
      <q-card style="min-width: 480px" data-guide-id="stock-item-dialog">
        <q-card-section class="text-h6">{{ itemForm.id ? 'Позиція номенклатури' : 'Нова позиція' }}</q-card-section>
        <q-card-section class="q-gutter-sm">
          <q-input v-model="itemForm.code" dense outlined label="Код" />
          <q-input v-model="itemForm.name" dense outlined label="Назва" />
          <q-select v-model="itemForm.category" :options="categories" emit-value map-options dense outlined label="Категорія" />
          <div class="row q-col-gutter-sm">
            <div class="col-4"><q-input v-model="itemForm.unit" dense outlined label="Одиниця" /></div>
            <div class="col-4"><q-input v-model.number="itemForm.packSize" type="number" dense outlined label="В упаковці" /></div>
            <div class="col-4"><q-input v-model.number="itemForm.packPrice" type="number" dense outlined label="Ціна упаковки" /></div>
          </div>
          <q-input v-model="itemForm.supplier" dense outlined label="Постачальник" />
          <q-input v-model="itemForm.catalogNumber" dense outlined label="Каталожний номер" />
        </q-card-section>
        <q-card-actions align="right"><q-btn flat label="Скасувати" v-close-popup /><q-btn unelevated color="primary" label="Зберегти" :loading="saving" @click="saveItem" /></q-card-actions>
      </q-card>
    </q-dialog>

    <!-- Рух -->
    <q-dialog v-model="moveOpen">
      <q-card style="min-width: 520px" data-guide-id="stock-move-dialog">
        <q-card-section class="text-h6">{{ { receipt: 'Надходження', transfer: 'Переміщення', writeoff: 'Списання' }[move.kind] }}</q-card-section>
        <q-card-section class="q-gutter-sm">
          <q-input v-if="move.kind === 'receipt'" v-model="move.documentNumber" dense outlined label="Номер накладної" />
          <q-select v-if="move.kind === 'writeoff'" v-model="move.reason" :options="[{ value: 'DEFECT', label: 'Брак' }, { value: 'EXPIRED', label: 'Термін придатності' }, { value: 'OTHER', label: 'Інше' }]" emit-value map-options dense outlined label="Причина" />
          <q-select v-if="move.kind === 'transfer'" v-model="move.toDivisionId" :options="divisionOptions" emit-value map-options dense outlined label="Куди (підрозділ)" />
          <q-select v-model="move.itemId" :options="itemOptions" emit-value map-options dense outlined label="Позиція" />
          <div class="row q-col-gutter-sm">
            <div class="col-4"><q-input v-model.number="move.qty" type="number" dense outlined label="Кількість" /></div>
            <div class="col-4"><q-input v-model="move.lotNumber" dense outlined label="Лот" /></div>
            <div class="col-4"><q-input v-model="move.expiryDate" type="date" dense outlined stack-label label="Придатний до" /></div>
          </div>
          <q-input v-if="move.kind !== 'receipt'" v-model="move.comment" dense outlined label="Коментар" />
        </q-card-section>
        <q-card-actions align="right"><q-btn flat label="Скасувати" v-close-popup /><q-btn unelevated color="primary" label="Провести" :loading="saving" :disable="!move.itemId || !move.qty" @click="doMove" /></q-card-actions>
      </q-card>
    </q-dialog>
  </div>
</template>

<script>
import apiMixin from '../../../mixins/apiMixin';
import { allows } from '../../../utils/resultRules';

const CATEGORIES = [
  { value: 'REAGENT', label: 'Реагент' }, { value: 'TUBE', label: 'Пробірка' }, { value: 'TIP', label: 'Наконечник' }, { value: 'CUVETTE', label: 'Кювета' },
  { value: 'CONTROL', label: 'Контрольний матеріал' }, { value: 'CALIBRATOR', label: 'Калібратор' }, { value: 'PPE', label: 'Засоби захисту' }, { value: 'OTHER', label: 'Інше' }
];
const today = () => new Date().toISOString().substring(0, 10);

export default {
  name: 'StockPage',
  mixins: [apiMixin],
  data () {
    return {
      tab: 'balances', alerts: [], balances: [], items: [], movements: [], inventories: [], inventoryId: null, inventory: null, requests: [], costReport: null, saving: false,
      categories: CATEGORIES,
      itemOpen: false, itemForm: {}, moveOpen: false, move: {}, divisionOptions: [],
      cost: { from: new Date(Date.now() - 30 * 86400000).toISOString().substring(0, 10), to: today() },
      norm: { testCode: '', itemId: null, qty: null },
      itemColumns: [
        { name: 'code', label: 'Код', field: 'code', align: 'left' }, { name: 'name', label: 'Назва', field: 'name', align: 'left' }, { name: 'category', label: 'Категорія', align: 'left' },
        { name: 'unit', label: 'Одиниця', align: 'left' }, { name: 'packPrice', label: 'Ціна упаковки', align: 'right' }, { name: 'unitValue', label: 'Ціна одиниці', align: 'right' }
      ],
      costColumns: [
        { name: 'testCode', label: 'Показник', field: 'testCode', align: 'left' }, { name: 'patientTests', label: 'Тестів', field: 'patientTests', align: 'right' },
        { name: 'rerunPct', label: 'Повтори, %', field: 'rerunPct', align: 'right' }, { name: 'materialsPerTest', label: 'Матеріали/тест', field: 'materialsPerTest', align: 'right' },
        { name: 'qcSharePerTest', label: 'ВКЯ/калібр. на тест', field: 'qcSharePerTest', align: 'right' }, { name: 'costPerTest', label: 'Собівартість', field: 'costPerTest', align: 'right' },
        { name: 'price', label: 'Ціна', field: 'price', align: 'right' }, { name: 'marginPct', label: 'Маржа, %', field: 'marginPct', align: 'right' }
      ]
    };
  },
  computed: {
    rights () { return this.$store.state.context.rights; },
    /** Номенклатура, мінімуми, норми витрат, заявки — StockManage; надходження, переміщення, списання, інвентаризація — StockMovement */
    canManage () { return allows(this.rights, 'StockManage'); },
    canMove () { return allows(this.rights, 'StockMovement'); },
    itemOptions () { return this.items.map(i => ({ value: i.id, label: `${i.name} (${i.code})` })); }
  },
  created () { this.loadAll(); },
  methods: {
    exportUrl (id) { return this.$api.stockPurchaseExportUrl(id); },
    async loadAll () {
      this.loading = true;
      const [alerts, balances, items, movements, inventories, requests] = await Promise.all([
        this.$api.stockAlerts().catch(() => []), this.$api.stockBalances().catch(() => []), this.$api.stockItems().catch(() => []),
        this.$api.stockMovements().catch(() => []), this.$api.stockInventories().catch(() => []), this.$api.stockPurchaseRequests().catch(() => [])
      ]);
      this.alerts = this.asList(alerts); this.balances = this.asList(balances); this.items = this.asList(items); this.movements = this.asList(movements);
      this.inventories = this.asList(inventories); this.requests = this.asList(requests);
      this.divisionOptions = ((this.$store.state.context && this.$store.state.context.divisions) || []).map(d => ({ value: d.id, label: d.name }));
      this.loading = false;
    },
    openItem (row) { this.itemForm = row ? Object.assign({}, row) : { category: 'TUBE', unit: 'шт' }; this.itemOpen = true; },
    async saveItem () {
      const f = this.itemForm;
      const body = { code: f.code, name: f.name, category: f.category, unit: f.unit, packSize: f.packSize || null, packPrice: f.packPrice != null ? f.packPrice : null, supplier: f.supplier, catalogNumber: f.catalogNumber };
      this.saving = true;
      const res = await this.callApi(() => this.$api.stockSaveItem(f.id, body), { loading: false, success: 'Позицію збережено' });
      this.saving = false;
      if (res) { this.itemOpen = false; this.loadAll(); }
    },
    openMove (kind) { this.move = { kind, documentNumber: '', reason: 'DEFECT', itemId: null, qty: null, lotNumber: '', expiryDate: '', toDivisionId: null, comment: '' }; this.moveOpen = true; },
    async doMove () {
      const m = this.move;
      const line = { itemId: m.itemId, qty: m.qty, lotNumber: m.lotNumber || null, expiryDate: m.expiryDate || null };
      const call = m.kind === 'receipt' ? () => this.$api.stockReceipt({ documentNumber: m.documentNumber, lines: [line] })
        : m.kind === 'transfer' ? () => this.$api.stockTransfer({ toDivisionId: m.toDivisionId, comment: m.comment, lines: [line] })
          : () => this.$api.stockWriteOff({ reason: m.reason, comment: m.comment, lines: [line] });
      this.saving = true;
      const res = await this.callApi(call, { loading: false, success: 'Проведено' });
      this.saving = false;
      if (res) { this.moveOpen = false; this.loadAll(); }
    },
    async autoConsume () {
      const res = await this.callApi(() => this.$api.stockAutoConsume({ from: this.cost.from, to: this.cost.to }), { success: 'Списання за нормами виконано' });
      if (res) this.loadAll();
    },
    async startInventory () {
      const res = await this.callApi(() => this.$api.stockStartInventory({}), { success: 'Інвентаризацію розпочато' });
      if (res) { await this.loadAll(); this.inventoryId = res.id; this.inventory = res; }
    },
    async loadInventory (id) { this.inventory = await this.callApi(() => this.$api.stockInventory(id)); },
    async saveCount (l) { if (l.countedQty != null && l.countedQty !== '') { await this.callApi(() => this.$api.stockInventoryCounts(this.inventoryId, [{ itemId: l.itemId, countedQty: l.countedQty, note: l.note }]), { loading: false }); this.loadInventory(this.inventoryId); } },
    async postInventory () {
      const res = await this.callApi(() => this.$api.stockPostInventory(this.inventoryId), { success: 'Коригування проведено' });
      if (res) { this.inventory = res; this.loadAll(); }
    },
    async sendRequest (r) {
      const res = await this.callApi(() => this.$api.stockSendPurchaseRequest(r.id), { success: 'Заявку відправлено' });
      if (res) this.loadAll();
    },
    async saveNorm () {
      const existing = this.asList(await this.$api.stockCostNorms(this.norm.testCode).catch(() => [])).filter(n => n.itemId !== this.norm.itemId).map(n => ({ itemId: n.itemId, qtyPerTest: n.qtyPerTest }));
      const res = await this.callApi(() => this.$api.stockSaveCostNorms(this.norm.testCode, [...existing, { itemId: this.norm.itemId, qtyPerTest: this.norm.qty }]), { success: 'Норму збережено' });
      if (res) this.loadCost();
    },
    async loadCost () { this.costReport = await this.callApi(() => this.$api.stockCostReport(this.cost)); }
  }
};
</script>
