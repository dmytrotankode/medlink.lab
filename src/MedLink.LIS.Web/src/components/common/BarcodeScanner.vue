<template>
  <div class="barcode-scanner" data-testid="barcodeScanner">
    <q-input v-model="manual" dense outlined :label="label || $tr('Штрихкод')" autofocus data-testid="scannerInput" @keyup.enter="submitManual">
      <template v-slot:prepend><q-icon name="qr_code_scanner" /></template>
      <template v-slot:append>
        <q-btn v-if="supported" flat dense round :icon="camera ? 'videocam_off' : 'photo_camera'" :aria-label="$tr('Камера')" data-testid="scannerCamera" @click="toggleCamera" />
        <q-btn flat dense round icon="keyboard_return" :aria-label="$tr('Додати')" @click="submitManual" />
      </template>
    </q-input>
    <video v-show="camera" ref="video" class="scanner-video q-mt-sm" playsinline muted />
  </div>
</template>

<script>
const FORMATS = ['code_128', 'code_39', 'ean_13', 'ean_8', 'itf', 'codabar', 'qr_code', 'data_matrix'];

/**
 * Введення штрихкоду: сканер-«клавіатура» і ручне введення завжди доступні; камера (BarcodeDetector) — коли браузер її підтримує
 * і сторінка відкрита по HTTPS. Подія scan(code) надсилається для кожного нового коду; повтор того самого коду підряд ігнорується 2 с.
 */
export default {
  name: 'BarcodeScanner',
  props: { label: { type: String, default: '' } },
  data () { return { manual: '', camera: false, stream: null, timer: null, last: '', lastAt: 0, supported: typeof window !== 'undefined' && 'BarcodeDetector' in window && !!(navigator.mediaDevices && navigator.mediaDevices.getUserMedia) }; },
  beforeDestroy () { this.stop(); },
  methods: {
    emitCode (code) {
      const c = (code || '').trim();
      if (!c) return;
      const now = Date.now();
      if (c === this.last && now - this.lastAt < 2000) return;
      this.last = c; this.lastAt = now;
      this.$emit('scan', c);
    },
    submitManual () { this.emitCode(this.manual); this.manual = ''; },
    async toggleCamera () {
      if (this.camera) { this.stop(); return; }
      try {
        this.stream = await navigator.mediaDevices.getUserMedia({ video: { facingMode: 'environment' }, audio: false });
        const video = this.$refs.video;
        video.srcObject = this.stream;
        await video.play();
        this.camera = true;
        const detector = new window.BarcodeDetector({ formats: FORMATS });
        this.timer = setInterval(async () => {
          try {
            const found = await detector.detect(video);
            if (found.length) this.emitCode(found[0].rawValue);
          } catch (e) { /* кадр ще не готовий */ }
        }, 300);
      } catch (e) {
        this.stop();
        this.$q.notify({ type: 'warning', message: this.$tr('Камера недоступна — введіть код вручну') });
      }
    },
    stop () {
      if (this.timer) { clearInterval(this.timer); this.timer = null; }
      if (this.stream) { this.stream.getTracks().forEach(t => t.stop()); this.stream = null; }
      this.camera = false;
    }
  }
};
</script>

<style scoped>
.scanner-video { width: 100%; max-height: 240px; border-radius: 4px; background: #000; }
</style>
