<template>
  <span class="inline-block">
    <q-btn data-guide-id="sop-btn-open" flat dense color="indigo-7" icon="menu_book" label="СОП" :loading="loading" data-testid="sopButton" @click="open">
      <q-badge v-if="notAcknowledged > 0" color="orange-8" floating>{{ notAcknowledged }}</q-badge>
      <q-tooltip>{{ items.length ? `Чинні СОП цього екрана: ${items.length}${notAcknowledged ? `, не ознайомлено: ${notAcknowledged}` : ''}` : 'Стандартні операційні процедури цього екрана' }}</q-tooltip>
    </q-btn>
    <q-dialog v-model="dialog">
      <q-card style="min-width: 520px; max-width: 760px" data-testid="sopDialog">
        <q-card-section class="row items-center q-pb-none">
          <div class="text-h6">Стандартні операційні процедури</div>
          <q-space />
          <q-btn flat round dense icon="close" aria-label="Закрити" v-close-popup />
        </q-card-section>
        <q-card-section>
          <div v-if="!items.length" class="text-grey-7">Для цього екрана чинних СОП немає. Зареєструвати й затвердити СОП можна на екрані «Якість і персонал».</div>
          <q-list v-else separator>
            <q-item data-guide-id="sop-dlg-item" v-for="s in items" :key="s.id">
              <q-item-section>
                <q-item-label><b>{{ s.code }}</b> · {{ s.title }} <q-badge color="grey-6" class="q-ml-xs">версія {{ s.version }}</q-badge></q-item-label>
                <q-item-label caption>{{ targetLabel(s) }}<span v-if="s.effectiveFrom"> · діє з {{ s.effectiveFrom | date }}</span><span v-if="s.reviewOverdue" class="text-orange-9"> · строк перегляду минув</span></q-item-label>
                <q-item-label v-if="s.description" caption class="q-mt-xs">{{ s.description }}</q-item-label>
              </q-item-section>
              <q-item-section side class="no-wrap">
                <div class="row q-gutter-xs items-center no-wrap">
                  <q-btn data-guide-id="sop-dlg-doc-open" v-if="s.documentUrl" flat dense color="primary" icon="open_in_new" label="Документ" type="a" :href="s.documentUrl" target="_blank" rel="noopener" />
                  <q-chip v-if="s.acknowledged" dense color="green-1" text-color="green-9" icon="check">Ознайомлено {{ s.acknowledgedAt | date }}</q-chip>
                  <q-btn data-guide-id="sop-dlg-ack" v-else unelevated dense color="green-8" icon="done" label="Ознайомлений(а)" :loading="acking === s.id" :data-testid="`sopAck-${s.code}`" @click="ack(s)" />
                </div>
              </q-item-section>
            </q-item>
          </q-list>
        </q-card-section>
      </q-card>
    </q-dialog>
  </span>
</template>

<script>
const KINDS = { SCREEN: 'Екран', TEST: 'Показник', ANALYZER: 'Прилад', SECTION: 'Розділ', PROCESS: 'Процес' };

export default {
  name: 'SopButton',
  props: {
    screen: { type: String, required: true },
    testCode: { type: String, default: null }
  },
  data () { return { items: [], loading: false, dialog: false, acking: null }; },
  computed: { notAcknowledged () { return this.items.filter(i => !i.acknowledged).length; } },
  watch: { testCode () { this.load(); } },
  created () { this.load(); },
  methods: {
    targetLabel (s) { return `${KINDS[s.targetKind] || s.targetKind}: ${s.targetCode}`; },
    async load () {
      this.loading = true;
      try { const res = await this.$api.sopsForScreen(this.screen, { testCode: this.testCode }); this.items = (res && res.items) || []; } catch (e) { this.items = []; } finally { this.loading = false; }
    },
    async open () { await this.load(); this.dialog = true; },
    async ack (s) {
      this.acking = s.id;
      try { await this.$api.acknowledgeSop(s.id); this.$q.notify({ type: 'positive', message: `Ознайомлення з ${s.code} (версія ${s.version}) зафіксовано` }); await this.load(); } catch (e) { this.$q.notify({ type: 'negative', message: e.userMessage || 'Не вдалося зафіксувати ознайомлення' }); } finally { this.acking = null; }
    }
  }
};
</script>
