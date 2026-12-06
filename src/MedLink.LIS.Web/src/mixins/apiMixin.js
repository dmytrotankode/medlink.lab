import { tr as _tr } from '@/i18n';
/**
 * Міксин для сторінок: стан завантаження/помилки, обгортка викликів API, сповіщення.
 * Використання: await this.callApi(() => this.$api.getOrders(params), { silent: true })
 */
import { describeApiError } from '../services/http';

export default {
  data () {
    return {
      loading: false,
      apiError: null,
      apiErrorStatus: 0
    };
  },
  computed: {
    apiOffline () {
      return this.$store.state.laboratory.apiOffline;
    },
    apiErrorRetryable () {
      const s = this.apiErrorStatus;
      return s === 0 || s === 408 || s >= 500;
    }
  },
  methods: {
    async callApi (fn, options = {}) {
      const { silent = false, loading = true, rethrow = false, success = null } = options;
      if (loading) this.loading = true;
      if (!silent) this.apiError = null;
      try {
        const result = await fn();
        if (success) this.$q.notify({ type: 'positive', message: success });
        return result;
      } catch (e) {
        if (e && e.isSessionLost) return undefined; // сеанс завершено: перехід на вхід уже виконується, без сповіщень
        if (e && e.cancelled) return undefined; // користувач закрив діалог причини (services/resultReason.js) — дію скасовано без помилки
        const info = describeApiError(e);
        this.apiErrorStatus = info.status;
        const actionError = !info.offline && info.status >= 400 && info.status < 500 && info.status !== 404 && info.status !== 408;
        if (!silent) this.apiError = actionError ? null : info.message;
        if (!info.offline && !silent) {
          this.notifyProblem(info);
        }
        if (rethrow) throw e;
        return undefined;
      } finally {
        if (loading) this.loading = false;
      }
    },
    notifyError (e) {
      if (e && e.cancelled) return;
      this.notifyProblem(describeApiError(e));
    },
    notifyProblem (info) {
      const code = info && info.raw && info.raw.code;
      const target = {
        PANIC_CALL_REQUIRED: ['lab-validation', _tr('Журнал викликів')], CALIBRATION_EXPIRED: ['lab-calibration', _tr('Журнал калібрувань')],
        COMPETENCY_EXPIRED: ['lab-quality', _tr('Допуски персоналу')], COMPETENCY_REQUIRED: ['lab-quality', _tr('Допуски персоналу')]
      }[code];
      if (!target) { this.$q.notify({ type: 'negative', message: info.message, timeout: 4000 }); return; }
      this.$q.notify({
        type: 'negative', message: info.message, timeout: 12000, multiLine: true,
        actions: [{ label: target[1], color: 'white', handler: () => { if (this.$router) this.$router.push({ name: target[0] }); } }, { icon: 'close', color: 'white', round: true, dense: true }]
      });
    },
    notifyOk (message) {
      this.$q.notify({ type: 'positive', message });
    },
    /** Нормалізує відповідь списку (масив або {items,total}) */
    asList (res) {
      if (Array.isArray(res)) return res;
      if (res && Array.isArray(res.items)) return res.items;
      return [];
    },
    asTotal (res, fallback) {
      if (res && typeof res.total === 'number') return res.total;
      return fallback;
    }
  }
};
