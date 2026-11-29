<template>
  <div>
    <q-banner dense rounded class="bg-blue-1 text-grey-9 q-mb-sm">
      {{ $tr('Автовідправка готових бланків: окремо для кожного лікаря чи організації — коли надсилати (одразу, раз на N годин або у задану годину), як (кабінет, посилання або ZIP на пошту, вебхук) і в якому вигляді (окремо чи одним файлом). Конфіденційні результати не надсилаються без дозволу платника.') }}
    </q-banner>
    <div class="medlink-card q-mb-sm">
      <div class="medlink-card__title">
        <span>{{ $tr('Налаштування відправки') }}</span>
        <span>
          <q-btn dense outline color="primary" icon="play_arrow" :label="$tr('Запустити зараз')" class="q-mr-xs" data-guide-id="ds-run" @click="run" />
          <q-btn dense unelevated color="primary" icon="add" :label="$tr('Додати')" data-guide-id="ds-add" data-testid="dsAdd" @click="open(null)" />
        </span>
      </div>
      <q-markup-table flat dense>
        <thead><tr><th class="text-left">{{ $tr('Одержувач') }}</th><th class="text-left">{{ $tr('Канал') }}</th><th class="text-left">{{ $tr('Режим') }}</th><th class="text-left">{{ $tr('Вигляд') }}</th><th class="text-left">{{ $tr('Адреса') }}</th><th class="text-left">{{ $tr('Активно') }}</th><th /></tr></thead>
        <tbody>
          <tr v-for="s in items" :key="s.id">
            <td>{{ s.targetType === 'DOCTOR' ? $tr('Лікар') : $tr('Організація') }} · {{ s.targetName || s.targetId }}</td><td>{{ channelLabel(s.channel) }}</td><td>{{ modeText(s) }}</td><td>{{ s.format === 'COMBINED' ? $tr('одним файлом') : $tr('окремо') }}</td><td>{{ s.email || s.webhookUrl || '—' }}</td><td><q-icon :name="s.isActive ? 'check' : 'close'" /></td>
            <td class="text-right"><q-btn flat dense icon="edit" @click="open(s)" /><q-btn flat dense icon="delete" color="negative" @click="remove(s)" /></td>
          </tr>
          <tr v-if="!items.length"><td colspan="7" class="text-grey-6">{{ $tr('Налаштувань ще немає') }}</td></tr>
        </tbody>
      </q-markup-table>
    </div>
    <div class="medlink-card">
      <div class="medlink-card__title"><span>{{ $tr('Журнал доставки') }}</span><q-select v-model="status" :options="statuses" clearable dense outlined :label="$tr('Стан')" style="min-width: 160px" @input="loadLog" /></div>
      <q-markup-table flat dense>
        <thead><tr><th class="text-left">{{ $tr('Час') }}</th><th class="text-left">{{ $tr('Направлення') }}</th><th class="text-left">{{ $tr('Канал') }}</th><th class="text-left">{{ $tr('Одержувач') }}</th><th class="text-left">{{ $tr('Стан') }}</th><th class="text-left">{{ $tr('Помилка') }}</th></tr></thead>
        <tbody><tr v-for="d in log" :key="d.id"><td>{{ dt(d.sentAt || d.createdOn) }}</td><td>{{ d.orderNumber }}</td><td>{{ channelLabel(d.channel) }}</td><td>{{ d.recipientMasked }}</td><td>{{ d.status }}</td><td>{{ d.error }}</td></tr></tbody>
      </q-markup-table>
    </div>
    <q-dialog v-model="dlg">
      <q-card style="min-width: 520px" data-guide-id="ds-dialog">
        <q-card-section class="text-h6">{{ form.id ? $tr('Налаштування відправки') : $tr('Нове налаштування') }}</q-card-section>
        <q-card-section class="q-gutter-sm">
          <q-select v-model="form.targetType" :options="[{ label: $tr('Організація (клієнт)'), value: 'CLIENT' }, { label: $tr('Лікар'), value: 'DOCTOR' }]" emit-value map-options dense outlined :label="$tr('Кому')" :disable="!!form.id" />
          <q-select v-model="form.targetId" :options="targets" emit-value map-options dense outlined :label="$tr('Одержувач *')" :disable="!!form.id" />
          <q-select v-model="form.channel" :options="channels" emit-value map-options dense outlined :label="$tr('Канал')" />
          <q-select v-model="form.mode" :options="modes" emit-value map-options dense outlined :label="$tr('Коли')" />
          <q-input v-if="form.mode === 'EVERY_N_HOURS'" v-model.number="form.everyHours" type="number" dense outlined :label="$tr('Раз на (годин)')" />
          <q-input v-if="form.mode === 'AT_TIME'" v-model="form.atTime" dense outlined mask="##:##" :label="$tr('О котрій (ГГ:ХХ)')" />
          <q-select v-model="form.format" :options="[{ label: $tr('Окремий файл для кожного'), value: 'SEPARATE' }, { label: $tr('Усі в одному файлі'), value: 'COMBINED' }]" emit-value map-options dense outlined :label="$tr('Вигляд')" />
          <q-input v-if="form.channel.startsWith('EMAIL')" v-model="form.email" dense outlined label="E-mail *" />
          <q-input v-if="form.channel === 'WEBHOOK'" v-model="form.webhookUrl" dense outlined :label="$tr('Адреса вебхука (https) *')" />
          <q-toggle v-model="form.isActive" :label="$tr('Активно')" />
        </q-card-section>
        <q-card-actions align="right"><q-btn flat :label="$tr('Скасувати')" v-close-popup /><q-btn unelevated color="primary" :label="$tr('Зберегти')" data-testid="dsSave" @click="save" /></q-card-actions>
      </q-card>
    </q-dialog>
  </div>
</template>

<script>
import { tr as _tr } from '@/i18n';
import apiMixin from '../../../mixins/apiMixin';
import { formatDateTime } from '../../../utils/format';


const CHANNELS = [{ label: _tr('Кабінет партнера'), value: 'PORTAL' }, { label: _tr('E-mail: посилання'), value: 'EMAIL_LINK' }, { label: _tr('E-mail: ZIP-вкладення'), value: 'EMAIL_ZIP' }, { label: _tr('Вебхук'), value: 'WEBHOOK' }];
export default {
  name: 'DeliverySettingsPanel',
  mixins: [apiMixin],
  data () {
    return {
      items: [], log: [], status: null, dlg: false, form: this.blank(), clients: [], doctors: [], channels: CHANNELS,
      modes: [{ label: _tr('Одразу після верифікації'), value: 'EACH' }, { label: _tr('Раз на N годин'), value: 'EVERY_N_HOURS' }, { label: _tr('У задану годину'), value: 'AT_TIME' }],
      statuses: ['SENT', 'FAILED', 'SKIPPED', 'NOT_CONFIGURED', 'QUEUED', 'PRINTED']
    };
  },
  computed: { targets () { return this.form.targetType === 'DOCTOR' ? this.doctors : this.clients; } },
  created () { this.load(); this.loadLog(); this.loadTargets(); },
  methods: {
    dt: formatDateTime,
    blank () { return { id: null, targetType: 'CLIENT', targetId: null, channel: 'PORTAL', mode: 'EACH', everyHours: 4, atTime: '18:00', format: 'SEPARATE', email: '', webhookUrl: '', isActive: true }; },
    channelLabel (c) { return (CHANNELS.find(x => x.value === c) || { label: c === 'PRINTED' ? _tr('Друк') : c }).label; },
    modeText (s) { return s.mode === 'EVERY_N_HOURS' ? _tr('раз на {0} год', [s.everyHours]) : s.mode === 'AT_TIME' ? _tr('о {0}', [s.atTime]) : _tr('одразу'); },
    async load () { this.items = (await this.callApi(() => this.$api.deliverySettings())) || []; },
    async loadLog () { this.log = (await this.callApi(() => this.$api.reportDeliveries({ status: this.status }), { loading: false, silent: true })) || []; },
    async loadTargets () {
      try { const r = await this.$api.getClients(); this.clients = (r.items || r || []).map(p => ({ label: p.name, value: p.id })); } catch (e) { this.clients = []; }
      try { const r = await this.$api.getEmployees(); this.doctors = (r.items || r || []).map(p => ({ label: p.caption || p.name, value: p.id })); } catch (e) { this.doctors = []; }
    },
    open (s) { this.form = s ? { ...this.blank(), ...s } : this.blank(); this.dlg = true; },
    async save () {
      const r = await this.callApi(() => this.$api.saveDeliverySetting(this.form.id, this.form), { success: _tr('Збережено') });
      if (r) { this.dlg = false; this.load(); }
    },
    remove (s) { this.$q.dialog({ title: _tr('Видалити налаштування?'), cancel: true }).onOk(async () => { await this.callApi(() => this.$api.deleteDeliverySetting(s.id)); this.load(); }); },
    async run () { const r = await this.callApi(() => this.$api.runDeliveries()); if (r) { this.$q.notify({ type: 'info', message: _tr('Оброблено бланків: {0}', [r.processed]) }); this.loadLog(); } }
  }
};
</script>
