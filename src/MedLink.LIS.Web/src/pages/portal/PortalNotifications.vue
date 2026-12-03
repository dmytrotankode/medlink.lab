<template>
  <div class="portal-notifications" data-testid="portalNotifications">
    <div class="row items-center q-mb-sm">
      <q-btn flat dense icon="arrow_back" :label="$t('Portal.Notifications.Back')" no-caps :to="{ name: 'portal-orders', params: { patientId } }" />
      <q-space />
      <q-btn flat dense color="primary" icon="refresh" :loading="loading" @click="load" />
    </div>
    <api-error-banner v-if="apiError && !apiOffline" :message="apiError" @retry="load" />

    <div v-if="messengers.length" class="medlink-card q-mb-md" data-testid="portalMessengers">
      <div class="medlink-card__title"><span><q-icon name="chat" class="q-mr-xs" />{{ $t('Portal.Notifications.Messengers') }}</span></div>
      <q-list separator>
        <q-item v-for="m in messengers" :key="m.channel">
          <q-item-section avatar><q-avatar :color="channelColor(m.channel)" text-color="white" :icon="channelIcon(m.channel)" /></q-item-section>
          <q-item-section>
            <q-item-label>{{ m.label }}</q-item-label>
            <q-item-label caption>{{ m.linked ? $t('Portal.Notifications.Linked') : $t('Portal.Notifications.NotLinked') }}</q-item-label>
          </q-item-section>
          <q-item-section side>
            <q-btn v-if="m.linked" flat dense no-caps color="negative" :label="$t('Portal.Notifications.Unlink')" :data-testid="'unlink-' + m.channel" @click="unlink(m)" />
            <q-btn v-else-if="m.url" flat dense no-caps color="primary" type="a" :href="m.url" target="_blank" rel="noopener" :label="$t('Portal.Notifications.Link')" :data-testid="'link-' + m.channel" />
          </q-item-section>
        </q-item>
      </q-list>
    </div>

    <div class="medlink-card">
      <div class="medlink-card__title"><span><q-icon name="notifications" class="q-mr-xs" />{{ $t('Portal.Notifications.Title') }}</span></div>
      <q-list v-if="items.length" separator>
        <q-item v-for="n in items" :key="n.id">
          <q-item-section avatar><q-avatar :color="channelColor(n.channel)" text-color="white" :icon="channelIcon(n.channel)" /></q-item-section>
          <q-item-section>
            <q-item-label>{{ n.title }}</q-item-label>
            <q-item-label caption>{{ n.sentAt | datetime }} · {{ n.channelLabel }}</q-item-label>
          </q-item-section>
        </q-item>
      </q-list>
      <div v-else-if="!loaded" class="q-pa-md" data-testid="portalNotificationsSkeleton"><q-skeleton v-for="n in 3" :key="n" type="text" class="q-mb-sm" /></div>
      <empty-state v-else :title="$t('Portal.Notifications.Empty')" icon="notifications_none" />
    </div>
  </div>
</template>

<script>
import apiMixin from '../../mixins/apiMixin';

export default {
  name: 'PortalNotifications',
  mixins: [apiMixin],
  props: { patientId: { type: String, required: true } },
  data () { return { items: [], messengers: [], loaded: false }; },
  created () { this.load(); },
  methods: {
    channelIcon (c) { return { SMS: 'sms', EMAIL: 'email', VIBER: 'chat', TELEGRAM: 'send' }[c] || 'notifications'; },
    channelColor (c) { return { SMS: 'teal-6', EMAIL: 'primary', VIBER: 'purple-6', TELEGRAM: 'light-blue-7' }[c] || 'grey-6'; },
    async load () {
      const res = await this.callApi(() => this.$api.portalNotifications(this.patientId));
      if (res !== undefined) this.items = this.asList(res).sort((a, b) => new Date(b.sentAt) - new Date(a.sentAt));
      const m = await this.callApi(() => this.$api.portalMessengers(this.patientId));
      if (m !== undefined) this.messengers = this.asList(m);
      this.loaded = true;
    },
    async unlink (m) {
      const res = await this.callApi(() => this.$api.portalMessengerUnlink(this.patientId, m.channel));
      if (res !== undefined) this.load();
    }
  }
};
</script>
