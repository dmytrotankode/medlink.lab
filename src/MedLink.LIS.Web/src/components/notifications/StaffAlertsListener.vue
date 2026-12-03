<template>
  <span class="staff-alerts" data-testid="staffAlerts" :data-live="live ? '1' : '0'" style="display: none" />
</template>

<script>
import { tr as _tr } from '@/i18n';
import { API_BASE, getAccessToken } from '../../services/http';
import { registerPwa } from '../../utils/pwa';
import { beep } from '../../utils/alertSound';

/**
 * Сповіщення в системі про критичні значення й ескалацію: сервер надсилає подію criticalAlert через SignalR-хаб (той самий, що табло),
 * екран показує спливаюче вікно зі звуком із кнопкою переходу до замовлення і, якщо дозволено, системне сповіщення браузера (Notification API
 * через service worker). Повідомлення адресоване співробітникам (recipients); порожній список — усім підключеним.
 */
export default {
  name: 'StaffAlertsListener',
  data () { return { live: false, hub: null, destroyed: false, lastKey: '' }; },
  computed: {
    myId () { const me = this.$store.getters['context/currentEmployee']; return me ? me.id : null; }
  },
  created () {
    this.$root.$on('staff-alert', this.show); // той самий показ можна викликати з коду (перевірка екрана)
    registerPwa();
    this.connect();
    window.addEventListener('click', this.askPermission, { once: true });
  },
  beforeDestroy () {
    this.destroyed = true;
    this.$root.$off('staff-alert', this.show);
    window.removeEventListener('click', this.askPermission);
    if (this.hub) { this.hub.stop(); this.hub = null; }
  },
  methods: {
    askPermission () {
      try { if ('Notification' in window && Notification.permission === 'default') Notification.requestPermission(); } catch (e) { /* дозвіл необов'язковий */ }
    },
    async connect () {
      try {
        const signalR = await import('@microsoft/signalr');
        const conn = new signalR.HubConnectionBuilder()
          .withUrl(API_BASE + '/hubs/dispatch', { accessTokenFactory: () => getAccessToken() || '' })
          .withAutomaticReconnect()
          .build();
        conn.on('criticalAlert', m => this.show(m));
        conn.onclose(() => { this.live = false; });
        conn.onreconnected(() => { this.live = true; });
        await conn.start();
        if (this.destroyed) { conn.stop(); return; }
        this.hub = conn;
        this.live = true;
      } catch (e) { this.live = false; /* без SignalR сповіщення приходять листом/SMS і через дзвіночок за опитуванням */ }
    },
    forMe (m) {
      const list = (m && (m.recipients || m.Recipients)) || [];
      return !list.length || (this.myId && list.includes(this.myId));
    },
    show (raw) {
      const m = raw && (raw.alertId || raw.AlertId) ? raw : null;
      if (!m) return;
      const msg = { kind: m.kind || m.Kind, alertId: m.alertId || m.AlertId, orderId: m.orderId || m.OrderId, orderNumber: m.orderNumber || m.OrderNumber, text: m.text || m.Text, recipients: m.recipients || m.Recipients || [] };
      if (!this.forMe(msg)) return;
      const key = msg.kind + ':' + msg.alertId;
      if (key === this.lastKey) return;
      this.lastKey = key;
      beep(msg.kind === 'ESCALATION' ? 3 : 2);
      const open = () => { if (msg.orderId) this.$router.push({ name: 'lab-order-card', params: { id: msg.orderId } }).catch(() => {}); };
      const title = msg.kind === 'ESCALATION' ? _tr('Ескалація: критичне значення') : _tr('Критичне значення');
      this.$q.notify({
        type: 'negative', icon: 'notification_important', position: 'top-right', timeout: 0, multiLine: true,
        message: title, caption: msg.text,
        classes: 'staff-alert-toast', attrs: { 'data-testid': 'staffAlertToast' },
        actions: [
          { label: _tr('Відкрити замовлення'), color: 'white', attrs: { 'data-testid': 'staffAlertOpen' }, handler: open },
          { icon: 'close', color: 'white', round: true, dense: true }
        ]
      });
      this.$root.$emit('critical-alerts-changed');
      this.systemNotify(title, msg, open);
    },
    /** Системне сповіщення браузера (працює й коли вкладка у фоні): через service worker, інакше напряму; клік повертає до замовлення. */
    async systemNotify (title, msg, open) {
      try {
        if (!('Notification' in window) || Notification.permission !== 'granted') return;
        const url = msg.orderId ? window.location.origin + this.$router.resolve({ name: 'lab-order-card', params: { id: msg.orderId } }).href : undefined;
        const options = { body: msg.text, tag: 'critical:' + msg.alertId, requireInteraction: true, data: { url } };
        const reg = 'serviceWorker' in navigator ? await navigator.serviceWorker.getRegistration() : null;
        if (reg && reg.showNotification) { await reg.showNotification(title, options); return; }
        const n = new Notification(title, options);
        n.onclick = () => { window.focus(); open(); n.close(); };
      } catch (e) { /* системне сповіщення необов'язкове */ }
    }
  }
};
</script>
