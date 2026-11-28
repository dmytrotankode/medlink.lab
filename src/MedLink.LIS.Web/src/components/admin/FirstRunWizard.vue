<template>
  <div v-if="visible" class="medlink-card q-mb-md" data-guide-id="firstrun-wizard" data-testid="firstRunWizard">
    <div class="medlink-card__title">
      <span><q-icon name="rocket_launch" color="primary" class="q-mr-xs" />{{ $tr('Майстер першого запуску: {0} з {1} кроків', [status.completed, status.total]) }}</span>
      <q-btn flat dense size="sm" color="grey-7" icon="close" :label="$tr('Сховати')" data-testid="firstRunHide" @click="hide" />
    </div>
    <q-list separator>
      <q-item v-for="(s, i) in status.steps" :key="s.code" :data-testid="`firstRunStep-${s.code}`">
        <q-item-section avatar>
          <q-icon :name="s.done ? 'check_circle' : 'radio_button_unchecked'" :color="s.done ? 'positive' : 'grey-6'" size="sm" />
        </q-item-section>
        <q-item-section>
          <q-item-label>{{ i + 1 }}. {{ s.title }}</q-item-label>
          <q-item-label caption>{{ s.hint }}</q-item-label>
        </q-item-section>
        <q-item-section side>
          <q-btn v-if="s.code === 'dictionaries'" data-guide-id="firstrun-copy" unelevated dense no-caps color="primary" icon="library_add" :label="s.done ? $tr('Довантажити відсутні') : $tr('Завантажити шаблон')" :loading="busy" data-testid="firstRunCopy" @click="copy" />
          <q-btn v-else data-guide-id="firstrun-step-link" outline dense no-caps color="primary" :label="s.done ? $tr('Переглянути') : $tr('Перейти')" :to="s.route" />
        </q-item-section>
      </q-item>
    </q-list>
  </div>
</template>

<script>
import { tr as _tr } from '@/i18n';
import { allows } from '../../utils/resultRules';

const HIDE_KEY = 'lab-firstrun-hidden';

/** Майстер першого запуску (FR-ADM-007): три кроки на дашборді адміністратора, доки немає першого замовлення. */
export default {
  name: 'FirstRunWizard',
  data () { return { status: null, busy: false, hidden: false }; },
  computed: {
    canSetup () { return allows(this.$store.state.context.rights, 'FirstRunSetup'); },
    visible () { return !!this.status && this.status.isFirstRun && !this.hidden; }
  },
  created () {
    try { this.hidden = window.localStorage.getItem(HIDE_KEY) === '1'; } catch (e) { /* сховище недоступне */ }
    this.load();
  },
  methods: {
    async load () {
      if (!this.canSetup || !this.$store.state.context.rights) return;
      try { this.status = await this.$api.firstRunStatus(); } catch (e) { this.status = null; }
    },
    hide () {
      this.hidden = true;
      try { window.localStorage.setItem(HIDE_KEY, '1'); } catch (e) { /* сховище недоступне */ }
    },
    async copy () {
      this.busy = true;
      try {
        const res = await this.$api.firstRunCopyDictionaries();
        const n = Object.values(res.copied || {}).reduce((a, b) => a + b, 0);
        this.$q.notify({ type: 'positive', message: n ? _tr('Завантажено записів довідників: {0}', [n]) : _tr('Довідники вже заповнені — нічого не додано') });
        this.status = res.status;
        this.$store.dispatch('dictionaries/reset');
      } catch (e) {
        this.$q.notify({ type: 'negative', message: (e && e.userMessage) || _tr('Не вдалося завантажити шаблон довідників') });
      } finally { this.busy = false; }
    }
  }
};
</script>
