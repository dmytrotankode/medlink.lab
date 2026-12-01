<template>
  <div class="medlink-card q-pa-md" data-testid="pathExtPanel">
    <div data-guide-id="pathext-wsi" class="text-weight-bold q-mb-xs">{{ $tr('Цифрові скельця (WSI)') }}</div>
    <div class="text-caption text-grey-7 q-mb-sm">{{ $tr('Повне цифрове скельце зберігається у сховищі сканера або переглядачі — тут фіксуються посилання та метадані. Знімок або файл скельця (JPEG, PNG, TIFF, WebP, DICOM до 20 МБ) можна завантажити в ЛІС: він зберігається з контрольною сумою SHA-256.') }}</div>
    <input ref="imageInput" type="file" accept="image/jpeg,image/png,image/tiff,image/webp,application/dicom,.svs,.ndpi,.mrxs,.dcm" class="hidden" data-testid="wsiFileInput" @change="onImagePicked">
    <q-markup-table dense flat bordered class="q-mb-md">
      <thead><tr><th class="text-left">{{ $tr('Скельце') }}</th><th class="text-left">{{ $tr('Методика') }}</th><th class="text-left">{{ $tr('Цифрове зображення') }}</th><th class="text-left">{{ $tr('Контроль ІГХ') }}</th><th class="text-left">{{ $tr('Дії') }}</th></tr></thead>
      <tbody>
        <tr v-for="s in slides" :key="s.id" :data-testid="`extSlide-${s.code}`">
          <td><b>{{ s.code }}</b> <span class="text-caption text-grey-7">{{ $tr('блок {0}', [s.blockCode]) }}</span></td>
          <td class="text-caption">{{ s.stainMethod }}</td>
          <td>
            <template v-if="s.wsi">
              <a data-guide-id="pathext-wsi-open" :href="s.wsi.url" target="_blank" rel="noopener noreferrer" :data-testid="`wsiOpen-${s.code}`"><q-icon name="open_in_new" size="xs" /> {{ $tr('Відкрити у переглядачі') }}</a>
              <div class="text-caption text-grey-7">{{ [s.wsi.format, s.wsi.magnification ? s.wsi.magnification + '×' : null, s.wsi.scanner].filter(Boolean).join(' · ') }}<span v-if="s.wsi.scannedAt"> · {{ s.wsi.scannedAt | datetime }}</span></div>
            </template>
            <span v-else-if="!s.wsiImageId" class="text-grey-6">—</span>
            <div v-if="s.wsiImageId" class="text-caption" :data-testid="`wsiImage-${s.code}`"><q-icon name="image" size="xs" /> <a :href="$api.pathWsiImageUrl(s.id)" target="_blank" rel="noopener noreferrer">{{ $tr('Файл зображення в ЛІС') }}</a></div>
            <q-btn v-if="s.wsiImageId" flat dense no-caps size="sm" color="primary" icon="biotech" :label="$tr('Переглядач скелець')" :to="{ name: 'lab-path-slide-viewer', params: { id: s.id } }" :data-testid="`wsiView-${s.code}`" />
          </td>
          <td>
            <template v-if="s.isIhc">
              <q-badge v-if="s.controlResult" :color="s.controlResult === 'PASS' ? 'positive' : 'negative'" :label="s.controlResult === 'PASS' ? $tr('пройдено') : $tr('не пройдено')" class="q-mr-xs" />
              <q-btn data-guide-id="pathext-control-pass" flat dense no-caps size="sm" color="positive" :label="$tr('Пройдено')" :disable="!canControl" :data-testid="`controlPass-${s.code}`" @click="setControl(s, 'PASS')" />
              <q-btn data-guide-id="pathext-control-fail" flat dense no-caps size="sm" color="negative" :label="$tr('Не пройдено')" :disable="!canControl" :data-testid="`controlFail-${s.code}`" @click="setControl(s, 'FAIL')" />
              <q-btn v-if="s.controlResult" flat dense round size="xs" icon="close" :disable="!canControl" @click="setControl(s, '')"><q-tooltip>{{ $tr('Зняти позначку') }}</q-tooltip></q-btn>
            </template>
            <span v-else class="text-grey-6">—</span>
          </td>
          <td>
            <q-btn data-guide-id="pathext-wsi-edit" flat dense no-caps size="sm" color="primary" icon="link" :label="s.wsi ? $tr('Змінити') : $tr('Прикріпити')" :disable="!canAttach || s.status === 'DISPOSED'" :data-testid="`wsiEdit-${s.code}`" @click="openWsi(s)"><q-tooltip v-if="!canAttach">{{ noRight($tr('Патоморфологія: Прикріпити цифрове скельце')) }}</q-tooltip></q-btn>
            <q-btn v-if="s.wsi" flat dense no-caps size="sm" color="negative" icon="link_off" :label="$tr('Відкріпити')" :disable="!canDetach" :data-testid="`wsiRemove-${s.code}`" @click="removeWsi(s)" />
            <q-btn data-guide-id="pathext-wsi-upload" flat dense no-caps size="sm" color="primary" icon="upload_file" :label="s.wsiImageId ? $tr('Замінити файл') : $tr('Завантажити файл')" :disable="!canAttach || s.status === 'DISPOSED'" :data-testid="`wsiUpload-${s.code}`" @click="pickImage(s)" />
            <q-btn v-if="s.wsiImageId" flat dense no-caps size="sm" color="negative" icon="delete" :label="$tr('Видалити файл')" :disable="!canDetach" :data-testid="`wsiImageDelete-${s.code}`" @click="removeImage(s)" />
          </td>
        </tr>
        <tr v-if="!slides.length"><td colspan="5" class="text-grey-6">{{ $tr('Скелець немає') }}</td></tr>
      </tbody>
    </q-markup-table>

    <div data-guide-id="pathext-sendout" class="text-weight-bold q-mb-xs">{{ $tr('Направлення блоків у зовнішню лабораторію') }}</div>
    <q-markup-table dense flat bordered class="q-mb-md">
      <thead><tr><th class="text-left">{{ $tr('Блок') }}</th><th class="text-left">{{ $tr('Лабораторія') }}</th><th class="text-left">{{ $tr('Мета') }}</th><th class="text-left">{{ $tr('Стан') }}</th><th class="text-left">{{ $tr('Дії') }}</th></tr></thead>
      <tbody>
        <tr v-for="b in blocks" :key="'b' + b.id">
          <td><b>{{ b.code }}</b></td>
          <td colspan="3" class="text-caption text-grey-7">
            <span v-for="x in sendOutsOf(b.id)" :key="x.id" class="q-mr-md" :data-testid="`sendOut-${b.code}`">
              {{ x.performer }} · {{ x.purpose }} · <b :class="x.status === 'SENT' ? 'text-orange-9' : x.status === 'RETURNED' ? 'text-positive' : 'text-grey-7'">{{ x.statusLabel }}</b><span v-if="x.overdue" class="text-negative"> {{ $tr('(прострочено)') }}</span>
              <q-btn data-guide-id="pathext-sendout-return" v-if="x.status === 'SENT'" flat dense no-caps size="sm" color="primary" :label="$tr('Повернути результат')" :disable="!canReturn" :data-testid="`sendOutReturn-${b.code}`" @click="openReturn(x)" />
              <q-btn v-if="x.status === 'SENT'" flat dense no-caps size="sm" color="negative" :label="$tr('Скасувати')" :disable="!canCancel" :data-testid="`sendOutCancel-${b.code}`" @click="cancelSendOut(x)" />
              <span v-if="x.addendumVersion"> {{ $tr('· доповнення v{0}', [x.addendumVersion]) }}</span>
            </span>
            <span v-if="!sendOutsOf(b.id).length">{{ $tr('не направлявся') }}</span>
          </td>
          <td>
            <q-btn data-guide-id="pathext-sendout-add" flat dense no-caps size="sm" color="primary" icon="outbox" :label="$tr('Направити')" :disable="!canSendOut || b.isExternal || !!openSendOut(b.id)" :data-testid="`sendOutBtn-${b.code}`" @click="openSend(b)" />
          </td>
        </tr>
      </tbody>
    </q-markup-table>

    <div data-guide-id="pathext-history" class="row items-center q-gutter-sm q-mb-xs">
      <div class="text-weight-bold">{{ $tr('Історія блока') }}</div>
      <q-select v-model="historyBlock" dense outlined emit-value map-options :options="blocks.map(b => ({ label: b.code, value: b.id }))" :label="$tr('Блок')" style="min-width: 140px" data-testid="historyBlock" @input="loadHistory" />
    </div>
    <q-markup-table v-if="history.length" dense flat bordered class="q-mb-md" data-testid="blockHistory">
      <thead><tr><th class="text-left">{{ $tr('Етап') }}</th><th class="text-left">{{ $tr('Виконавець') }}</th><th class="text-left">{{ $tr('Пристрій') }}</th><th class="text-left">{{ $tr('Час') }}</th><th class="text-left">{{ $tr('Примітка') }}</th></tr></thead>
      <tbody><tr v-for="(h, i) in history" :key="i"><td>{{ h.stageLabel }}</td><td>{{ h.executor || '—' }}</td><td>{{ h.device || '—' }}</td><td>{{ h.performedAt | datetime }}</td><td class="text-caption">{{ h.comment }}</td></tr></tbody>
    </q-markup-table>

    <div data-guide-id="pathext-discrepancy" v-if="c.kind === 'CITO' && c.stage === 'SIGNED'" class="q-mb-md" data-testid="citoDiscrepancy">
      <div class="text-weight-bold q-mb-xs">{{ $tr('Розбіжність терміновий / плановий висновок') }}</div>
      <div v-if="c.citoDiscrepancy" class="text-caption">{{ $tr('Зафіксовано:') }} <b>{{ levelLabel(c.citoDiscrepancy.level) }}</b><span v-if="c.citoDiscrepancy.note"> — {{ c.citoDiscrepancy.note }}</span></div>
      <div class="row items-center q-gutter-sm q-mt-xs">
        <q-select v-model="disc.level" dense outlined emit-value map-options :options="discLevels" :label="$tr('Рівень')" style="min-width: 190px" data-testid="discLevel" />
        <q-input v-model="disc.note" dense outlined :label="$tr('Опис розбіжності')" style="min-width: 320px" data-testid="discNote" />
        <q-btn unelevated color="primary" :label="$tr('Зберегти')" :disable="!canDiscrepancy || !disc.level || (disc.level !== 'NONE' && !disc.note.trim())" data-testid="discSave" @click="saveDiscrepancy" />
      </div>
    </div>

    <q-dialog v-model="wsiOpen">
      <q-card style="min-width: 480px" data-testid="wsiDialog">
        <q-card-section class="text-h6">{{ $tr('Цифрове скельце {0}', [wsi.slide && wsi.slide.code]) }}</q-card-section>
        <q-card-section class="q-gutter-sm">
          <q-input data-guide-id="pathext-wsi-url" v-model="wsi.url" dense outlined autofocus :label="$tr('Посилання на переглядач *')" placeholder="https://…" data-testid="wsiUrl" />
          <div class="row q-col-gutter-sm">
            <div class="col-6"><q-select v-model="wsi.format" dense outlined clearable :options="['SVS', 'NDPI', 'MRXS', 'TIFF', 'DICOM', 'OTHER']" :label="$tr('Формат')" /></div>
            <div class="col-6"><q-input v-model.number="wsi.magnification" dense outlined type="number" min="5" max="100" :label="$tr('Збільшення, ×')" data-testid="wsiMagnification" /></div>
            <div class="col-12"><q-input v-model="wsi.scanner" dense outlined :label="$tr('Сканер')" data-testid="wsiScanner" /></div>
            <div class="col-12"><q-input v-model="wsi.note" dense outlined :label="$tr('Примітка')" /></div>
          </div>
        </q-card-section>
        <q-card-actions align="right">
          <q-btn flat :label="$tr('Скасувати')" v-close-popup />
          <q-btn unelevated color="primary" :label="$tr('Зберегти')" :disable="!wsi.url.trim()" data-testid="wsiSave" @click="saveWsi" />
        </q-card-actions>
      </q-card>
    </q-dialog>

    <q-dialog v-model="sendOpen">
      <q-card style="min-width: 480px" data-testid="sendOutDialog">
        <q-card-section class="text-h6">{{ $tr('Направити блок {0}', [send.block && send.block.code]) }}</q-card-section>
        <q-card-section class="q-gutter-sm">
          <q-select data-guide-id="pathext-sendout-lab" v-model="send.performerId" dense outlined emit-value map-options :options="performerOptions" :label="$tr('Зовнішня лабораторія *')" data-testid="sendOutPerformer" />
          <q-input v-model="send.purpose" dense outlined :label="$tr('Мета *')" :placeholder="$tr('Наприклад, молекулярне дослідження')" data-testid="sendOutPurpose" />
          <q-input v-model="send.externalNumber" dense outlined :label="$tr('Номер у зовнішній лабораторії')" />
          <q-input v-model="send.note" dense outlined :label="$tr('Примітка')" />
        </q-card-section>
        <q-card-actions align="right">
          <q-btn flat :label="$tr('Скасувати')" v-close-popup />
          <q-btn unelevated color="primary" :label="$tr('Направити')" :disable="!send.performerId || !send.purpose.trim()" data-testid="sendOutOk" @click="doSend" />
        </q-card-actions>
      </q-card>
    </q-dialog>

    <q-dialog v-model="returnOpen">
      <q-card style="min-width: 520px" data-testid="sendOutReturnDialog">
        <q-card-section class="text-h6">{{ $tr('Результат від зовнішньої лабораторії') }}</q-card-section>
        <q-card-section class="q-gutter-sm">
          <q-banner dense class="bg-blue-1 text-blue-10">{{ c.stage === 'SIGNED' ? $tr('Справу підписано — результат буде оформлено доповненням (молекулярне дослідження) і підписано КЕП.') : $tr('Справу ще не підписано — результат збережеться в направленні; внесіть його у висновок.') }}</q-banner>
          <q-input v-model="ret.resultText" dense outlined type="textarea" autogrow autofocus :label="$tr('Результат *')" data-testid="sendOutResult" />
          <q-checkbox v-if="c.stage === 'SIGNED'" v-model="ret.changesDiagnosis" :label="$tr('Змінює діагноз / стадію')" />
          <q-input v-if="c.stage === 'SIGNED' && ret.changesDiagnosis" v-model="ret.reason" dense outlined :label="$tr('Обґрунтування')" />
        </q-card-section>
        <q-card-actions align="right">
          <q-btn flat :label="$tr('Скасувати')" v-close-popup />
          <q-btn unelevated color="primary" :label="$tr('Зберегти результат')" :disable="!ret.resultText.trim()" data-testid="sendOutResultOk" @click="doReturn" />
        </q-card-actions>
      </q-card>
    </q-dialog>
  </div>
</template>

<script>
import { tr as _tr } from '@/i18n';
import apiMixin from '../../../mixins/apiMixin';
import { getOperationAccessLevel } from '../../../services/securityService';

export default {
  name: 'PathologyExtPanel',
  mixins: [apiMixin],
  props: { c: { type: Object, required: true } },
  data () {
    return {
      sendOuts: [], performers: [], history: [], historyBlock: null,
      imageSlide: null, wsiOpen: false, wsi: { slide: null, url: '', format: null, magnification: null, scanner: '', note: '' },
      sendOpen: false, send: { block: null, performerId: null, purpose: '', externalNumber: '', note: '' },
      returnOpen: false, ret: { target: null, resultText: '', changesDiagnosis: false, reason: '' },
      disc: { level: null, note: '' },
      discLevels: [{ label: _tr('Розбіжності немає'), value: 'NONE' }, { label: _tr('Незначна'), value: 'MINOR' }, { label: _tr('Значна'), value: 'MAJOR' }]
    };
  },
  computed: {
    rights () { return this.$store.state.context.rights; },
    blocks () { return this.c.objects.flatMap(o => o.blocks); },
    slides () { return this.c.objects.flatMap(o => o.blocks.flatMap(b => b.slides.map(s => ({ ...s, blockCode: b.code })))); },
    canAttach () { return this.can('PathologyWsiAttach'); },
    canDetach () { return this.can('PathologyWsiDetach'); },
    canControl () { return this.can('PathologyIhcControlSet'); },
    canSendOut () { return this.can('PathologyBlockSendOut'); },
    canCancel () { return this.can('PathologySendOutCancel'); },
    canReturn () { return this.can('PathologySendOutReturn'); },
    canDiscrepancy () { return this.can('PathologyCitoDiscrepancySet'); },
    performerOptions () { return this.performers.filter(p => p.isActive !== false && p.kind === 'EXTERNAL').map(p => ({ label: p.name, value: p.id })); }
  },
  watch: {
    'c.id': { immediate: true, handler () { this.reload(); } }
  },
  methods: {
    can (operation) { return getOperationAccessLevel(this.rights, operation) > 0; },
    noRight (name) { return _tr('Немає права «{0}»', [name]); },
    async reload () {
      const list = await this.callApi(() => this.$api.pathSendOuts({ caseId: this.c.id }));
      this.sendOuts = list || [];
      if (!this.historyBlock && this.blocks.length) { this.historyBlock = this.blocks[0].id; }
      if (this.historyBlock) await this.loadHistory();
    },
    async loadHistory () {
      if (!this.historyBlock) return;
      const h = await this.callApi(() => this.$api.pathBlockHistory(this.historyBlock));
      this.history = h ? h.history : [];
    },
    sendOutsOf (blockId) { return this.sendOuts.filter(x => x.blockId === blockId && x.status !== 'CANCELLED'); },
    openSendOut (blockId) { return this.sendOuts.find(x => x.blockId === blockId && x.status === 'SENT'); },
    levelLabel (l) { return (this.discLevels.find(x => x.value === l) || {}).label || l; },
    openWsi (s) { const w = s.wsi || {}; this.wsi = { slide: s, url: w.url || '', format: w.format || null, magnification: w.magnification || null, scanner: w.scanner || '', note: w.note || '' }; this.wsiOpen = true; },
    async saveWsi () {
      const w = this.wsi;
      const r = await this.callApi(() => this.$api.pathWsiAttach(w.slide.id, { url: w.url.trim(), format: w.format, magnification: w.magnification || null, scanner: w.scanner || null, note: w.note || null }), { success: _tr('Цифрове скельце прикріплено') });
      if (r) { this.wsiOpen = false; this.$emit('changed'); }
    },
    pickImage (s) { this.imageSlide = s; this.$refs.imageInput.value = ''; this.$refs.imageInput.click(); },
    async onImagePicked (e) {
      const file = e.target.files && e.target.files[0];
      if (!file || !this.imageSlide) return;
      if (await this.callApi(() => this.$api.pathWsiImageUpload(this.imageSlide.id, file), { success: _tr('Файл «{0}» збережено в ЛІС', [file.name]) })) this.$emit('changed');
    },
    removeImage (s) {
      this.$q.dialog({ title: _tr('Видалити файл зображення?'), message: _tr('Файл зображення скельця {0} буде видалено з ЛІС.', [s.code]), cancel: { label: _tr('Скасувати'), flat: true }, ok: { label: _tr('Видалити'), color: 'negative' }, persistent: true })
        .onOk(async () => { if (await this.callApi(() => this.$api.pathWsiImageDelete(s.id), { success: _tr('Файл видалено') })) this.$emit('changed'); });
    },
    removeWsi (s) {
      this.$q.dialog({ title: _tr('Відкріпити цифрове скельце?'), message: _tr('Посилання на зображення скельця {0} буде видалено з картки.', [s.code]), cancel: { label: _tr('Скасувати'), flat: true }, ok: { label: _tr('Відкріпити'), color: 'negative' }, persistent: true })
        .onOk(async () => { if (await this.callApi(() => this.$api.pathWsiDetach(s.id), { success: _tr('Посилання видалено') })) this.$emit('changed'); });
    },
    async setControl (s, result) {
      if (await this.callApi(() => this.$api.pathSlideControl(s.id, result), { success: result ? _tr('Контроль ІГХ зафіксовано') : _tr('Позначку знято') })) this.$emit('changed');
    },
    async openSend (b) {
      if (!this.performers.length) this.performers = (await this.callApi(() => this.$api.performers(false))) || [];
      this.send = { block: b, performerId: null, purpose: '', externalNumber: '', note: '' }; this.sendOpen = true;
    },
    async doSend () {
      const s = this.send;
      const r = await this.callApi(() => this.$api.pathSendOut(s.block.id, { performerId: s.performerId, purpose: s.purpose.trim(), externalNumber: s.externalNumber || null, note: s.note || null }), { success: _tr('Блок направлено') });
      if (r) { this.sendOpen = false; await this.reload(); this.$emit('changed'); }
    },
    openReturn (x) { this.ret = { target: x, resultText: '', changesDiagnosis: false, reason: '' }; this.returnOpen = true; },
    async doReturn () {
      const t = this.ret.target;
      const body = { resultText: this.ret.resultText.trim(), changesDiagnosis: this.ret.changesDiagnosis, reason: this.ret.reason || null };
      if (this.c.stage === 'SIGNED') {
        const s = await this.$api.ehealthSession();
        body.signer = s && s.testCertificate;
        if (!body.signer) { this.$q.notify({ type: 'negative', message: _tr('Сертифікат КЕП недоступний — підписати доповнення неможливо') }); return; }
      }
      const r = await this.callApi(() => this.$api.pathSendOutReturn(t.id, body), { success: _tr('Результат повернуто в справу') });
      if (r) { this.returnOpen = false; await this.reload(); this.$emit('changed'); }
    },
    cancelSendOut (x) {
      this.$q.dialog({ title: _tr('Скасувати направлення?'), message: `${x.performer}: ${x.purpose}`, cancel: { label: _tr('Ні'), flat: true }, ok: { label: _tr('Скасувати направлення'), color: 'negative' }, persistent: true })
        .onOk(async () => { if (await this.callApi(() => this.$api.pathSendOutCancel(x.id), { success: _tr('Направлення скасовано') })) { await this.reload(); this.$emit('changed'); } });
    },
    async saveDiscrepancy () {
      const r = await this.callApi(() => this.$api.pathCitoDiscrepancy(this.c.id, { level: this.disc.level, note: this.disc.note || null }), { success: _tr('Розбіжність зафіксовано') });
      if (r) { this.disc = { level: null, note: '' }; this.$emit('changed'); }
    }
  }
};
</script>
