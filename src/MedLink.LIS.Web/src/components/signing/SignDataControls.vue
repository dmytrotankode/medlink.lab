<template>
  <div class="row items-center q-mt-md">
    <q-space />
    <q-btn class="q-mr-md" outline color="negative" label="Відмінити" data-testid="batchSigningCancel" @click="$emit('cancel')" />
    <q-btn class="q-px-md" glossy unelevated color="primary" label="Підписати" :loading="isSigning" :disabled="isSigningDisabled" data-testid="batchSigningContinue" @click="$emit('signData')">
      <template v-slot:loading>
        <q-spinner-gears class="on-left" />Підпис...
      </template>
    </q-btn>
  </div>
</template>

<script>
export default {
  name: 'SignDataControls',
  props: {
    isSigning: Boolean,
    isSigningDisabled: { type: Boolean, default: false }
  }
};
</script>
