<template>
  <q-btn flat dense round icon="notification_important" :color="items.length ? 'negative' : 'grey-7'" data-testid="criticalBell">
    <q-badge v-if="items.length" color="negative" floating :label="items.length" />
    <q-menu anchor="bottom right" self="top right" @show="load">
      <q-list style="min-width: 320px; max-width: 420px">
        <q-item-label header>{{ $t('CriticalBell.Title') }}</q-item-label>
        <q-item v-if="!items.length"><q-item-section class="text-grey-7">{{ $t('CriticalBell.Empty') }}</q-item-section></q-item>
        <q-item v-for="a in items" :key="a.id" :data-testid="'criticalBell-' + a.id">
          <q-item-section>
            <q-item-label>{{ a.testName }} · {{ a.orderNumber }}</q-item-label>
            <q-item-label caption>{{ (a.resultAt || a.detectedAt) | datetime }} · {{ a.statusLabel }}</q-item-label>
          </q-item-section>
          <q-item-section side>
            <div class="row no-wrap">
              <q-btn flat dense round icon="open_in_new" :to="a.screen" v-close-popup />
              <q-btn flat dense no-caps color="primary" :label="$t('CriticalBell.Ack')" @click="ack(a)" />
            </div>
          </q-item-section>
        </q-item>
        <template v-if="messengers.length">
          <q-separator />
          <q-item-label header>{{ $t('CriticalBell.Messengers') }}</q-item-label>
          <q-item v-for="m in messengers" :key="m.channel">
            <q-item-section>{{ m.label }}</q-item-section>
            <q-item-section side>
              <q-btn v-if="m.linked" flat dense no-caps color="negative" :label="$t('CriticalBell.Unlink')" @click="unlink(m)" />
              <q-btn v-else flat dense no-caps color="primary" type="a" :href="m.url" target="_blank" rel="noopener" :label="$t('CriticalBell.Link')" />
            </q-item-section>
          </q-item>
        </template>
      </q-list>
    </q-menu>
  </q-btn>
</template>

<script>
export default {
  name: 'CriticalAlertsBell',
  data () { return { items: [], messengers: [], timer: null }; },
  created () {
    this.load();
    this.timer = setInterval(this.load, 60000);
    this.$root.$on('critical-alerts-changed', this.load);
  },
  beforeDestroy () { if (this.timer) clearInterval(this.timer); this.$root.$off('critical-alerts-changed', this.load); },
  methods: {
    async load () {
      try {
        const res = await this.$api.criticalAlertsMine();
        this.items = (res && res.items) || [];
      } catch (e) { this.items = []; }
      try { this.messengers = (await this.$api.criticalAlertsMyMessengers()) || []; } catch (e) { this.messengers = []; }
    },
    async ack (a) {
      try { await this.$api.criticalAlertAck(a.id); } catch (e) { return; }
      this.load();
    },
    async unlink (m) {
      try { await this.$api.criticalAlertsMyMessengerUnlink(m.channel); } catch (e) { return; }
      this.load();
    }
  }
};
</script>
