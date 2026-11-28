<template>
  <div class="batch-signing-with-widget" data-testid="batchSigningWithWidget">
    <div class="batch-signing-with-widget__toolbar">
      <q-btn v-if="isShownButton" class="close-btn" round outline dense flat icon="close" @click="hideWidgetOverlay" />
    </div>
    <div :id="widgetParentId" class="batch-sign-widget-parent" />
  </div>
</template>

<script>
import { tr as _tr } from '@/i18n';
import { signGlobalWidget, initializeSignWidgetFrame } from '../../services/signing/global-sign-widget';
import { BATCH_SIGN_METHOD } from '../../services/signing/batch-sign-methods';

const WIDGET_PARENT_ID = 'batch-sign-widget-parent';

export default {
  name: 'BatchSigningWithWidget',
  data () {
    return { frame: null, isShownButton: false, keyHandedOff: false, widgetParentId: WIDGET_PARENT_ID, appearTimer: null };
  },
  created () { this.initializeSignFrame(); },
  mounted () {
    window.scrollTo(0, 0);
    this.appearTimer = setTimeout(() => {
      this.appearTimer = null;
      signGlobalWidget.appearingSignWidgetFrame(WIDGET_PARENT_ID);
      this.isShownButton = true;
    }, 1000);
  },
  beforeDestroy () { this.hideWidgetOnLeave(true); },
  methods: {
    hideWidgetOnLeave (resetKey = true) {
      if (this.appearTimer) {
        clearTimeout(this.appearTimer);
        this.appearTimer = null;
      }
      if (this.keyHandedOff) return;
      signGlobalWidget.disappearingSignWidgetFrame(resetKey);
    },
    initializeSignFrame () {
      initializeSignWidgetFrame();
      this.$nextTick(() => {
        this.frame = signGlobalWidget.signWidget();
        if (!this.frame) {
          this.$q.notify({ type: 'negative', message: _tr('Віджет КЕП не завантажено') });
          return;
        }
        this.frame.ReadPrivateKey()
          .then(certificate => {
            this.keyHandedOff = true;
            this.$emit('keyReady', { method: BATCH_SIGN_METHOD.WIDGET, certificate });
          })
          .catch(err => {
            this.$q.notify({ type: 'negative', message: _tr('Виникла помилка при зчитуванні ос. ключа. Опис помилки: {0}', [(err && err.message) || err]) });
          });
      });
    },
    hideWidgetOverlay () {
      signGlobalWidget.disappearingSignWidgetFrame(true);
      this.$emit('cancel');
    }
  }
};
</script>

<style scoped>
.batch-signing-with-widget { position: relative; }
.batch-signing-with-widget__toolbar { display: flex; justify-content: flex-end; min-height: 36px; margin-bottom: 4px; }
.batch-sign-widget-parent { height: 450px; }
.close-btn { cursor: pointer; }
</style>
