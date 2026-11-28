<template>
  <q-list dense data-testid="signingCertificate">
    <q-item>
      <q-item-section>
        <q-item-label>{{ $tr('Власник -') }} <b>{{ data.subjCN }}</b></q-item-label>
        <q-item-label class="q-pl-xs" caption>{{ $tr('РНОКПП -') }} <b>{{ data.subjDRFOCode }}</b></q-item-label>
      </q-item-section>
    </q-item>
    <q-item>
      <q-item-section>
        <q-item-label>{{ $tr('Серійний номер -') }} <b>{{ data.serial }}</b></q-item-label>
        <q-item-label class="q-pl-xs" caption>{{ $tr('ЦСК -') }} <b>{{ data.issuerCN }}</b></q-item-label>
      </q-item-section>
    </q-item>
  </q-list>
</template>

<script>
export default {
  name: 'SigningCertificate',
  props: { data: { type: Object, required: true } }
};
</script>
