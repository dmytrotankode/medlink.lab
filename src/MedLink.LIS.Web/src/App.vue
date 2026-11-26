<template>
  <div id="q-app" style="position: relative">
    <router-view />
    <div data-testid="sign-widget" :style="widgetStyle" id="sign-global-widget" />
  </div>
</template>

<script>
import { WIDGET_INITIAL_STYLES } from './services/signing/global-sign-widget';

export default {
  name: 'App',
  data () {
    return { widgetStyle: WIDGET_INITIAL_STYLES };
  }
};
</script>
