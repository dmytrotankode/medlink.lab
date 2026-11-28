<template>
  <div data-testid="batchSigningWithKey">
    <div class="row full-width">
      <div v-if="errorMessage" data-testid="batchSigningKeyError" v-html="errorMessage" />
      <div v-else class="row full-width">
        <div class="col-12 q-mb-sm">
          <q-chip v-if="hasKeyMedia">
            <q-avatar icon="check_circle" color="positive" text-color="white" />
            {{ $tr('Ключ успішно розпізнано') }}
          </q-chip>
          <q-chip v-else>
            <q-avatar icon="error" color="negative" text-color="white" />
            {{ $tr('Ключ відсутній або невалідний') }}
          </q-chip>
        </div>
        <q-select v-model="innerKeyMedia" class="col-12 q-mb-sm" dense :label="$tr('Оберіть ключ *')" clearable option-label="visibleName" option-value="visibleName" :options="keyMedias || []" />
        <q-input ref="password" v-model="innerPassword" :disable="!!innerCertificateInfo" autocomplete="new-password" dense :type="isPasswordMask ? 'password' : 'text'" :label="$tr('Пароль *')" class="col-12 q-mb-xs-md">
          <template v-slot:prepend>
            <q-icon :name="isPasswordMask ? 'visibility_off' : 'visibility'" class="cursor-pointer" style="font-size: 22px" @click="isPasswordMask = !isPasswordMask" />
          </template>
          <template v-slot:after>
            <q-btn v-if="!innerCertificateInfo" :disabled="isPrivateKeyReadButtonDisabled" color="primary" outline :label="privateKeyReadButtonLabel" @click="readPrivateKey" />
            <q-btn v-else color="primary" outline :label="$tr('Очистити')" @click="clearCertificateInfo" />
          </template>
        </q-input>
      </div>
    </div>
    <div v-if="innerCertificateInfo" class="col-12 q-pb-md">
      <signing-certificate class="bg-green-1 q-pa-sm rounded-borders" :data="innerCertificateInfo" />
    </div>
    <sign-data-controls class="col-12" :is-signing-disabled="!canSign" :is-signing="false" @signData="onContinue" @cancel="$emit('cancel')" />
  </div>
</template>

<script>
import { tr as _tr } from '@/i18n';
import SigningCertificate from './SigningCertificate.vue';
import SignDataControls from './SignDataControls.vue';
import { keySigningService } from '../../services/signing/key-signing-service';
import { BATCH_SIGN_METHOD } from '../../services/signing/batch-sign-methods';

export default {
  name: 'BatchSigningWithKey',
  components: { SigningCertificate, SignDataControls },
  data () {
    return {
      isSignInitializing: false,
      errorMessage: '',
      innerCertificateInfo: null,
      innerPassword: null,
      isPasswordMask: true,
      isPrivateKeyReading: false,
      keyMedias: null,
      innerKeyMedia: null
    };
  },
  computed: {
    isPrivateKeyReadButtonDisabled () { return !this.errorMessage && (this.isPrivateKeyReading || !this.innerPassword); },
    privateKeyReadButtonLabel () { return this.isPrivateKeyReading ? _tr('Зчитування...') : _tr('Зчитати'); },
    hasKeyMedia () { return !!(this.keyMedias && this.keyMedias.length); },
    canSign () { return !!this.innerCertificateInfo; }
  },
  async mounted () { await this.initializeTab(); },
  methods: {
    async initializeTab () {
      this.isSignInitializing = true;
      try {
        await keySigningService().initialize();
        this.keyMedias = await keySigningService().getKeyMedias();
      } catch (error) {
        this.errorMessage = error.message;
      } finally {
        this.isSignInitializing = false;
      }
    },
    readPrivateKey () {
      this.isPrivateKeyReading = true;
      keySigningService().readPrivateKey(this.innerKeyMedia, this.innerPassword)
        .then(certificate => { this.innerCertificateInfo = certificate; })
        .catch(error => this.$q.notify({ type: 'negative', message: error.message }))
        .finally(() => { this.isPrivateKeyReading = false; });
    },
    clearCertificateInfo () {
      this.innerPassword = null;
      this.innerCertificateInfo = null;
    },
    onContinue () {
      this.$emit('keyReady', { method: BATCH_SIGN_METHOD.KEY, certificate: this.innerCertificateInfo });
    }
  }
};
</script>
