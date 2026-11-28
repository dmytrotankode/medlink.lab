<template>
  <div class="queue-board" data-testid="queueBoard">
    <div class="row items-center q-px-xl q-py-md board-head">
      <div class="text-h4 text-weight-bold">{{ $tr('Електронна черга') }}</div>
      <q-space />
      <q-btn data-guide-id="queue-board-sound-btn" v-if="!soundOn" flat color="white" icon="volume_up" :label="$tr('Увімкнути голосовий виклик')" @click="enableSound" />
      <div class="text-h5">{{ clock }}</div>
    </div>
    <div v-if="error" class="text-h5 text-center q-pa-xl text-orange-3" data-testid="queueBoardError">{{ error }}</div>
    <div class="row q-pa-lg q-col-gutter-lg">
      <div class="col-12 col-md-8">
        <div class="row board-row board-caption text-h5"><div class="col-6">{{ $tr('Талон') }}</div><div class="col-6">{{ $tr('Кабінет') }}</div></div>
        <div data-guide-id="queue-board-calls-list" v-for="(c, i) in board.calls" :key="c.number + c.calledAt" :class="['row board-row text-h3 text-weight-bold', i === 0 ? 'board-latest' : '']" data-testid="queueBoardCall">
          <div class="col-6">{{ c.number }}</div><div class="col-6">{{ c.room }}</div>
        </div>
        <div v-if="!board.calls.length && !error" class="text-h5 text-grey-5 q-pa-lg">{{ $tr('Очікуйте виклику') }}</div>
      </div>
      <div class="col-12 col-md-4">
        <div class="text-h5 q-mb-md">{{ $tr('Очікують') }}</div>
        <div v-for="w in board.waiting" :key="w.code" class="row text-h5 q-py-sm board-wait">
          <div class="col">{{ w.name }}</div><div class="col-auto text-weight-bold">{{ w.count }}</div>
        </div>
      </div>
    </div>
  </div>
</template>

<script>
import { tr as _tr } from '@/i18n';
export default {
  name: 'QueueBoard',
  props: { tenantId: { type: String, required: true } },
  data () { return { board: { calls: [], waiting: [] }, version: null, error: null, clock: '', soundOn: false }; },
  created () { this.tick(); this.load(); this.timer = setInterval(this.load, 3000); this.clockTimer = setInterval(this.tick, 1000); },
  beforeDestroy () { clearInterval(this.timer); clearInterval(this.clockTimer); },
  methods: {
    tick () { this.clock = new Date().toLocaleTimeString('uk-UA', { hour: '2-digit', minute: '2-digit' }); },
    async load () {
      try {
        const b = await this.$api.queuePublicBoard(this.tenantId);
        this.error = null;
        if (this.version !== null && b.version !== this.version && b.calls.length) this.announce(b.calls[0]);
        this.version = b.version;
        this.board = b;
      } catch (e) {
        this.error = (e.response && e.response.status === 404) ? _tr('Електронну чергу вимкнено в налаштуваннях лабораторії') : _tr('Немає зв\'язку з сервером, повторюємо…');
      }
    },
    enableSound () { this.soundOn = true; this.say(_tr('Голосовий виклик увімкнено')); },
    announce (c) { if (this.soundOn) this.say(_tr('Талон {0}. {1}', [c.number.replace('-', ' '), c.room])); },
    say (text) {
      if (!window.speechSynthesis) return;
      const u = new SpeechSynthesisUtterance(text);
      u.lang = 'uk-UA';
      const v = window.speechSynthesis.getVoices().find(x => /^uk/i.test(x.lang));
      if (v) u.voice = v;
      window.speechSynthesis.speak(u);
    }
  }
};
</script>

<style scoped>
.queue-board { min-height: 100vh; background: #0f2a4a; color: #fff; }
.board-head { background: #0b1f38; }
.board-row { padding: 12px 16px; border-bottom: 1px solid rgba(255,255,255,.12); }
.board-caption { color: #9fb7d4; }
.board-latest { background: #1f6f43; border-radius: 8px; }
.board-wait { border-bottom: 1px solid rgba(255,255,255,.12); }
</style>
