<template>
  <div v-if="isSignInitializing" class="q-my-xl" data-testid="batchSigningWithFile">
    <q-inner-loading :showing="isSignInitializing">
      <q-spinner-gears size="50px" color="primary" />
    </q-inner-loading>
  </div>
  <div v-else class="row" data-testid="batchSigningWithFile">
    <div class="col-12">
      <input id="batchAddKeyFile" ref="inputFile" type="file" accept=".dat, .pfx, .cnt, .pk8, Key-6.dat, .jks, .zs2, .pck" class="hidden" data-testid="batchSigningKeyFile" @change="loadFileData" />
      <q-input v-model="keyText" :disable="!!innerCertificateInfo" dense autogrow class="q-mb-xs-md" :rules="[val => !!val || $tr('Обов\'язкове поле')]" :label="$tr('Оберіть ключ *')" @click="$refs.inputFile.click()">
        <template v-slot:append>
          <q-icon name="attach_file" class="text-grey-7 cursor-pointer" style="font-size: 24px" />
        </template>
      </q-input>
    </div>
    <div class="col-12">
      <input id="batchAddCertFile" ref="inputCertFile" type="file" accept=".cer, .crt" multiple class="hidden" @change="loadCertFileData" />
      <q-input v-model="certText" :disable="!!innerCertificateInfo" dense autogrow class="q-mb-xs-md" :label="$tr('Сертифікати (*.cer) — для Key-6.dat, якщо не зчитується')" @click="$refs.inputCertFile.click()">
        <template v-slot:append>
          <q-icon name="attach_file" class="text-grey-7 cursor-pointer" style="font-size: 24px" />
        </template>
      </q-input>
    </div>
    <div class="col-12">
      <q-input ref="password" v-model="innerPassword" :disable="!!innerCertificateInfo" autocomplete="new-password" dense :type="isPasswordMask ? 'password' : 'text'" :label="$tr('Пароль *')" class="q-mb-xs-md" data-testid="batchSigningPassword">
        <template v-slot:prepend>
          <q-icon :name="isPasswordMask ? 'visibility_off' : 'visibility'" class="cursor-pointer" style="font-size: 22px" @click="isPasswordMask = !isPasswordMask" />
        </template>
        <template v-slot:after>
          <q-btn v-if="!innerCertificateInfo" :disabled="isPrivateKeyReadButtonDisabled" color="primary" outline :label="privateKeyReadButtonLabel" data-testid="batchSigningReadKey" @click="readPrivateKey" />
          <q-btn v-else color="primary" outline :label="$tr('Очистити')" @click="clearCertificateInfo" />
        </template>
      </q-input>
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
import { fileSigningService } from '../../services/signing/file-signing-service';
import { BATCH_SIGN_METHOD } from '../../services/signing/batch-sign-methods';

export default {
  name: 'BatchSigningWithFile',
  components: { SigningCertificate, SignDataControls },
  data () {
    return {
      innerPassword: null,
      innerCertificateInfo: null,
      isPasswordMask: true,
      keyText: '',
      keyFiles: [],
      certText: '',
      certFiles: [],
      isPrivateKeyReading: false,
      isSignInitializing: false
    };
  },
  computed: {
    isPrivateKeyReadButtonDisabled () { return this.isPrivateKeyReading || !this.innerPassword || !this.keyText; },
    privateKeyReadButtonLabel () { return this.isPrivateKeyReading ? _tr('Зчитування...') : _tr('Зчитати'); },
    canSign () { return !!this.innerCertificateInfo; }
  },
  mounted () { this.initializeTab(); },
  methods: {
    notify (type, message) { this.$q.notify({ type, message }); },
    async initializeTab () {
      this.isSignInitializing = true;
      try {
        await fileSigningService().initialize();
      } catch (error) {
        this.notify('negative', (error && error.message) || _tr('Помилка ініціалізації підпису'));
      } finally {
        this.isSignInitializing = false;
      }
    },
    clearCertificateInfo () {
      this.innerPassword = null;
      this.keyFiles = [];
      this.keyText = '';
      this.certFiles = [];
      this.certText = '';
      this.innerCertificateInfo = null;
      if (this.$refs.inputFile) this.$refs.inputFile.value = '';
      if (this.$refs.inputCertFile) this.$refs.inputCertFile.value = '';
    },
    loadFileData (event) {
      this.keyFiles = event.target.files;
      this.keyText = [...this.keyFiles].map(file => file.name).join(', ');
    },
    loadCertFileData (event) {
      this.certFiles = event.target.files;
      this.certText = [...this.certFiles].map(file => file.name).join(', ');
    },
    validateInputFields () {
      if (!this.keyFiles || this.keyFiles.length === 0) {
        this.notify('negative', _tr('Необхідно обрати ключ'));
        return false;
      }
      if (!this.innerPassword) {
        this.notify('negative', _tr('Не вказано пароль доступу до особистого ключа'));
        return false;
      }
      return true;
    },
    readPrivateKey () {
      if (!this.validateInputFields()) return;
      this.isPrivateKeyReading = true;
      fileSigningService().readPrivateKey(this.keyFiles[0], this.innerPassword, [...this.certFiles])
        .then(certificate => { this.innerCertificateInfo = certificate; })
        .catch(error => this.notify('negative', error.message))
        .finally(() => { this.isPrivateKeyReading = false; });
    },
    onContinue () {
      this.$emit('keyReady', { method: BATCH_SIGN_METHOD.FILE, certificate: this.innerCertificateInfo });
    }
  }
};
</script>
