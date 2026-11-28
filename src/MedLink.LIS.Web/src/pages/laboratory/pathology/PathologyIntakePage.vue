<template>
  <div data-testid="pathologyIntakePage">
    <page-header :title="$tr('Прийом матеріалу')" icon="fas fa-box-open" :breadcrumbs="[{ label: $tr('Патоморфологія') }, { label: $tr('Прийом матеріалу') }]">
      <q-btn-toggle v-model="kindFilter" dense unelevated no-caps toggle-color="primary" color="white" text-color="grey-9" class="q-mr-sm kind-toggle" data-testid="intakeKind"
                    :options="[{ label: $tr('Усі'), value: 'all' }, { label: $tr('Патогістологія'), value: 'histo' }, { label: $tr('Цитологія'), value: 'cyto' }]" />
      <q-btn flat dense color="primary" icon="refresh" :label="$tr('Оновити')" :loading="loading" @click="load" />
    </page-header>
    <api-error-banner v-if="apiError && !apiOffline" :message="apiError" :retryable="apiErrorRetryable" @retry="load" @dismiss="apiError = null" />

    <div class="row q-col-gutter-md">
      <div class="col-12 col-md-4">
        <div class="medlink-card">
          <q-list separator dense>
            <q-item data-guide-id="pathintake-queue" v-for="r in shownList" :key="r.id" clickable :active="current && current.id === r.id" active-class="bg-blue-1" :data-testid="`incoming-${r.orderNumber}`" @click="select(r)">
              <q-item-section avatar><q-icon :name="sourceIcon(r.source)" :color="r.cito ? 'negative' : 'primary'"><q-tooltip>{{ r.sourceLabel }}</q-tooltip></q-icon></q-item-section>
              <q-item-section>
                <q-item-label><b>{{ r.patient }}</b> <q-badge v-if="r.cito" color="negative" :label="$tr('Терміново')" /></q-item-label>
                <q-item-label caption>{{ kindText(r.kindLabel) }} · {{ r.sourceLabel }}</q-item-label>
                <q-item-label caption>{{ r.department }}<span v-if="r.doctor"> · {{ r.doctor }}</span></q-item-label>
              </q-item-section>
              <q-item-section side>
                <div class="text-caption">{{ r.createdAt | datetime }}</div>
                <q-badge :color="r.unlabeled ? 'negative' : 'grey-6'" :label="$tr('контейнерів {0}', [r.containers])" />
              </q-item-section>
            </q-item>
          </q-list>
          <empty-state v-if="!shownList.length && !loading" :title="list.length ? $tr('За вибраним видом направлень немає') : $tr('Черга прийому порожня')" :hint="list.length ? $tr('Оберіть «Усі» у фільтрі вгорі') : $tr('Направлення з\'являються після підпису в МІС')" icon="inbox" />
        </div>
      </div>

      <div class="col-12 col-md-8">
        <div v-if="current" class="medlink-card q-pa-md" data-testid="intakePanel">
          <div class="row items-center q-mb-sm">
            <div class="col">
              <div class="text-subtitle1 text-weight-bold">{{ current.patient }} <span class="text-grey-7 text-body2">{{ current.birthday | date }}</span></div>
              <div class="text-caption text-grey-7">{{ kindText(current.kindLabel) }} · {{ current.sourceLabel }}<span v-if="current.ehealthReferral"> {{ $tr('· е-направлення {0}', [current.ehealthReferral]) }}</span> · {{ current.orderNumber }}</div>
            </div>
            <q-badge color="blue-grey-6" :label="isCyto ? $tr('Дані направлення — лише перегляд') : $tr('Лицьова сторона 014/о — лише перегляд')" />
          </div>

          <q-banner v-if="current.priorCases && current.priorCases.length" dense class="bg-amber-1 text-amber-10 q-mb-sm" data-testid="priorCases">
            <q-icon name="history" /> {{ $tr('У пацієнта вже є прийняті справи — перевірте, чи це не повторне направлення:') }}
            <template v-for="(p, i) in current.priorCases"><span :key="p.id"><span v-if="i">, </span><router-link :to="{ name: 'lab-path-case', params: { id: p.id } }" class="text-amber-10 text-weight-bold">{{ p.caseNo }}</router-link> ({{ kindText(p.kindLabel).toLowerCase() }}, {{ p.stageLabel.toLowerCase() }})</span></template>.
          </q-banner>
          <q-markup-table data-guide-id="pathintake-form014" dense flat bordered wrap-cells class="q-mb-md form014">
            <tbody>
              <tr v-if="facility"><td>{{ $tr('Заклад') }}</td><td>{{ facility }}</td></tr>
              <tr><td>{{ $tr('Відділення / направник') }}</td><td>{{ current.department }}<span v-if="ref.ward"> · {{ ref.ward }}</span> · {{ ref.referringDoctor }}<span v-if="ref.medicalCardNo"> {{ $tr('· карта {0}', [ref.medicalCardNo]) }}</span></td></tr>
              <tr v-if="isCyto"><td>{{ $tr('Вид матеріалу') }}</td><td>{{ current.materialLabel || '—' }}</td></tr>
              <tr v-if="!isCyto"><td>{{ $tr('Біопсія') }}</td><td>{{ ref.biopsyKindLabel }}<span v-if="ref.primaryCaseNo"> {{ $tr('(первинна справа {0})', [ref.primaryCaseNo]) }}</span></td></tr>
              <tr v-if="!isCyto"><td>{{ $tr('Операція / маніпуляція') }}</td><td>{{ ref.operationText || '—' }}</td></tr>
              <tr><td>{{ $tr('Маркування') }}</td><td>{{ ref.markingText || '—' }}</td></tr>
              <tr><td>{{ $tr('Клінічні дані') }}</td><td>{{ ref.clinicalData || '—' }}</td></tr>
              <tr><td>{{ $tr('Клінічний діагноз') }}</td><td>{{ ref.clinicalDiagnosis || '—' }}</td></tr>
              <tr v-if="ref.gyn"><td>{{ $tr('Гінекологічний анамнез') }}</td><td>
                <span v-if="ref.gyn.cycleDay">{{ $tr('день циклу {0}', [ref.gyn.cycleDay]) }}</span><span v-if="ref.gyn.lastMenstrualDate"> {{ $tr('· останні місячні {0}', [_f('date')(ref.gyn.lastMenstrualDate)]) }}</span>
                <span v-if="ref.gyn.menopauseState"> · {{ { NONE: 'менопаузи немає', PERI: 'перименопауза', POST: 'постменопауза', AMENORRHEA: 'аменорея' }[ref.gyn.menopauseState] || ref.gyn.menopauseState }}</span></td></tr>
              <tr v-if="ref.resultEmail"><td>{{ $tr('Розсилка висновку') }}</td><td>{{ ref.resultEmail }}</td></tr>
              <tr v-if="ref.external"><td>{{ $tr('Зовнішні препарати') }}</td><td>{{ $tr('{0} № {1}: скелець {2}, блоків {3}', [ref.external.institution, ref.external.number, ref.external.slides, ref.external.blocks]) }}</td></tr>
            </tbody>
          </q-markup-table>

          <div class="row items-center q-mb-xs">
            <div class="text-weight-bold">{{ $tr('Контейнери ({0} з {1} відскановано)', [scannedCount, current.objects.length]) }}</div>
            <q-space />
            <q-input v-model="scan" dense outlined autofocus :placeholder="$tr('Скануйте штрихкод контейнера')" style="width: 260px" data-testid="containerScan" @keyup.enter="doScan">
              <template v-slot:prepend><q-icon name="qr_code_scanner" /></template>
            </q-input>
          </div>
          <q-markup-table dense flat bordered class="q-mb-md">
            <thead><tr><th class="text-left">№</th><th class="text-left">{{ $tr('Матеріал') }}</th><th class="text-left">{{ $tr('Фіксатор · фіксація') }}</th><th class="text-left">{{ $tr('Штрихкод') }}</th><th class="text-left">{{ $tr('Стан') }}</th></tr></thead>
            <tbody>
              <tr v-for="(o, oi) in current.objects" :key="o.id" :class="!o.labeled ? 'bg-red-1' : scanned[o.barcode] ? 'bg-green-1' : ''">
                <td><b>{{ o.mark && o.mark !== '?' ? o.mark : oi + 1 }}</b></td>
                <td>{{ o.description }}</td>
                <td class="text-caption">{{ o.fixative || '—' }}<span v-if="o.fixationHours !== null"> {{ $tr('· {0} год', [String(o.fixationHours).replace('.', ',')]) }}</span>
                  <div v-if="o.fixationWarning" class="text-orange-9" data-testid="fixationWarning"><q-icon name="warning" /> {{ o.fixationWarning }}</div>
                </td>
                <td><code>{{ o.barcode }}</code></td>
                <td>
                  <q-badge v-if="!o.labeled" color="negative" :label="o.problem" />
                  <q-badge v-else-if="scanned[o.barcode]" color="positive" icon="check" :label="$tr('Відскановано')" />
                  <q-btn data-guide-id="pathintake-scan-btn" v-else flat dense size="sm" color="primary" icon="qr_code_scanner" :label="$tr('Сканувати')" :data-testid="`scan-${o.mark}`" @click="markScanned(o.barcode)" />
                </td>
              </tr>
            </tbody>
          </q-markup-table>

          <q-banner v-if="unlabeled" dense class="bg-red-1 text-negative q-mb-sm"><q-icon name="block" /> {{ $tr('Контейнери без маркування — прийом заблоковано. Відмовте з причиною або надішліть запит направнику.') }}</q-banner>
          <div class="row q-gutter-sm justify-end items-center">
            <span v-if="!canIntake" class="text-caption text-grey-7">{{ noRightHint }}</span>
            <q-btn data-guide-id="pathintake-query" flat color="grey-8" icon="help_outline" :label="$tr('Запит направнику')" :disable="!canQuery" @click="queryOpen = true" />
            <q-btn data-guide-id="pathintake-query-answer" flat color="grey-8" icon="reply" :label="$tr('Відповідь направника')" data-testid="queryAnswerBtn" :disable="!canAnswer" @click="answerOpen = true">
              <q-tooltip v-if="!canAnswer">{{ noRight($tr('Патоморфологія: Записати відповідь направника на запит')) }}</q-tooltip>
            </q-btn>
            <q-btn outline color="negative" icon="block" :label="$tr('Відмовити')" data-testid="rejectBtn" :disable="!canReject" @click="rejectOpen = true" />
            <span>
              <q-btn unelevated color="primary" icon="assignment_turned_in" :label="$tr('Прийняти й присвоїти №')" data-testid="acceptBtn" :disable="!canAccept" @click="accept" />
              <q-tooltip v-if="!canAccept">{{ acceptHint }}</q-tooltip>
            </span>
          </div>
        </div>
        <empty-state v-else :title="$tr('Оберіть направлення')" :hint="$tr('Ліворуч — черга направлень; праворуч — дані направлення та контейнери')" icon="fas fa-box-open" />
      </div>
    </div>

    <q-dialog v-model="rejectOpen">
      <q-card style="min-width: 460px">
        <q-card-section data-guide-id="pathintake-reject-dialog" class="text-h6">{{ $tr('Відмова в прийомі: {0}', [currentTitle]) }}</q-card-section>
        <q-card-section class="q-gutter-sm">
          <q-select v-model="reject.reason" dense outlined autofocus emit-value map-options :options="reasons" :label="$tr('Причина *')" data-testid="rejectReason" />
          <q-input data-guide-id="pathintake-reject-comment" v-model="reject.comment" dense outlined type="textarea" autogrow :label="$tr('Коментар')" :placeholder="$tr('Необов\'язково: що саме не так з матеріалом')" />
          <div class="text-caption text-grey-7">{{ $tr('Лікаря-направника буде повідомлено про відмову; е-направлення ЄСОЗ не погашається.') }}</div>
        </q-card-section>
        <q-card-actions align="right">
          <q-btn flat :label="$tr('Скасувати')" v-close-popup />
          <q-btn unelevated color="negative" :label="$tr('Відмовити')" :disable="!reject.reason" @click="doReject" />
        </q-card-actions>
      </q-card>
    </q-dialog>
    <q-dialog v-model="answerOpen">
      <q-card style="min-width: 460px">
        <q-card-section class="text-h6">{{ $tr('Відповідь направника: {0}', [currentTitle]) }}</q-card-section>
        <q-card-section class="q-gutter-sm">
          <q-input v-model="answerText" dense outlined type="textarea" autogrow autofocus :label="$tr('Що відповів лікар *')" data-testid="answerText" />
          <q-input v-model="answerAuthor" dense outlined :label="$tr('Хто відповів')" :placeholder="current && current.doctor" />
          <div class="text-caption text-grey-7">{{ $tr('Відповідь потрапляє в події справи; в МІС вона не надсилається (вхідна подія). Записати можна лише після запиту направнику.') }}</div>
        </q-card-section>
        <q-card-actions align="right">
          <q-btn flat :label="$tr('Скасувати')" v-close-popup />
          <q-btn unelevated color="primary" :label="$tr('Записати відповідь')" :disable="!answerText.trim()" data-testid="answerSave" @click="doAnswer" />
        </q-card-actions>
      </q-card>
    </q-dialog>
    <q-dialog v-model="queryOpen">
      <q-card style="min-width: 460px">
        <q-card-section class="text-h6">{{ $tr('Запит направнику: {0}', [currentTitle]) }}</q-card-section>
        <q-card-section><q-input data-guide-id="pathintake-query-text" v-model="queryText" dense outlined type="textarea" autogrow autofocus :label="$tr('Що уточнити *')" /></q-card-section>
        <q-card-actions align="right">
          <q-btn flat :label="$tr('Скасувати')" v-close-popup />
          <q-btn data-guide-id="pathintake-query-send" unelevated color="primary" :label="$tr('Надіслати')" :disable="!queryText" @click="doQuery" />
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
  name: 'PathologyIntakePage',
  mixins: [apiMixin],
  data () {
    return { kindFilter: this.$route.query.kind === 'cyto' ? 'cyto' : 'all', list: [], current: null, scanned: {}, scan: '', reasons: [], rejectOpen: false, reject: { reason: null, comment: '' }, queryOpen: false, queryText: '', answerOpen: false, answerText: '', answerAuthor: '' };
  },
  computed: {
    rights () { return this.$store.state.context.rights; },
    ref () { return (this.current && this.current.referral) || {}; },
    isCyto () { return !!this.current && this.current.kind === 'CYTO'; },
    shownList () { return this.list.filter(r => this.kindFilter === 'all' || (this.kindFilter === 'cyto') === (r.kind === 'CYTO')); },
    currentTitle () { return this.current ? `${this.current.patient} · ${this.current.orderNumber}` : ''; },
    canIntake () { return this.can('PathologyIntakeAccept'); },
    canReject () { return this.can('PathologyIntakeReject'); },
    canQuery () { return this.can('PathologyIntakeQuery'); },
    canAnswer () { return this.can('PathologyQueryAnswer'); },
    noRightHint () { return _tr('Немає права «Патоморфологія: Прийняти матеріал»'); },
    facility () { return this.ref.form014 && this.ref.form014.facility; },
    scannedCount () { return this.current ? this.current.objects.filter(o => this.scanned[o.barcode]).length : 0; },
    unlabeled () { return this.current && this.current.unlabeled > 0; },
    toScan () { return this.current ? this.current.objects.filter(o => !o.isExternal).length : 0; },
    canAccept () { return !!this.current && this.canIntake && !this.unlabeled && this.scannedCount === this.toScan; },
    acceptHint () {
      if (!this.canIntake) return this.noRightHint;
      if (this.unlabeled) return _tr('Є контейнери без маркування — відмовте або надішліть запит направнику');
      return _tr('Відскановано {0} з {1} контейнерів', [this.scannedCount, this.toScan]);
    }
  },
  watch: {
    '$route.query.kind' (v) { this.kindFilter = v === 'cyto' ? 'cyto' : 'all'; }
  },
  created () {
    this.load();
    this.$api.pathDictionaries().then(d => { this.reasons = d.rejectReasons.map(r => ({ label: r.name, value: r.code })); }).catch(() => {});
  },
  methods: {
    can (operation) { return getOperationAccessLevel(this.rights, operation) > 0; },
    noRight (name) { return _tr('Немає права «{0}»', [name]); },
    kindText (s) { return String(s || '').replace(/\s*\(\s*cito\s*\)/i, ''); },
    sourceIcon (s) { return { INPATIENT: 'fas fa-procedures', POLYCLINIC: 'fas fa-clinic-medical', EHEALTH: 'fas fa-globe', PARTNER: 'fas fa-handshake' }[s] || 'description'; },
    async load () {
      const res = await this.callApi(() => this.$api.pathIncoming());
      if (res) {
        this.list = res;
        if (this.current) this.current = res.find(r => r.id === this.current.id) || null;
        if (!this.current && res.length) this.select(res[0]);
      }
    },
    select (r) { this.current = r; this.scanned = {}; this.scan = ''; },
    markScanned (code) { this.$set(this.scanned, code, true); },
    doScan () {
      const code = (this.scan || '').trim();
      const o = this.current && this.current.objects.find(x => x.barcode === code || x.mark === code);
      if (o) this.markScanned(o.barcode); else this.$q.notify({ type: 'warning', message: _tr('Контейнер {0} не належить цьому направленню', [code]) });
      this.scan = '';
    },
    async accept () {
      const c = await this.callApi(() => this.$api.pathAccept(this.current.id, Object.keys(this.scanned)));
      if (c) {
        this.$q.notify({
          type: 'positive', message: _tr('Прийнято: справа {0}, строк до {1}', [c.caseNo, this.$options.filters.datetime(c.slaDueAt)]), timeout: 8000,
          actions: [{ label: _tr('Відкрити справу'), color: 'white', handler: () => this.$router.push({ name: 'lab-path-case', params: { id: c.id } }) }]
        });
        this.current = null;
        await this.load();
        this.$store.dispatch('laboratory/refreshStatus').catch(() => {});
      }
    },
    async doReject () {
      const r = await this.callApi(() => this.$api.pathReject(this.current.id, this.reject), { success: _tr('Відмову зафіксовано, направника повідомлено') });
      if (r) { this.rejectOpen = false; this.reject = { reason: null, comment: '' }; this.current = null; await this.load(); }
    },
    async doAnswer () {
      const r = await this.callApi(() => this.$api.pathQueryAnswer(this.current.id, this.answerText.trim(), this.answerAuthor.trim() || undefined), { success: _tr('Відповідь направника записано') });
      if (r) { this.answerOpen = false; this.answerText = ''; this.answerAuthor = ''; }
    },
    async doQuery () {
      const r = await this.callApi(() => this.$api.pathQuery(this.current.id, this.queryText), { success: _tr('Запит надіслано направнику') });
      if (r) { this.queryOpen = false; this.queryText = ''; }
    }
  }
};
</script>

<style scoped>
.kind-toggle { border: 1px solid #c5ccd6; }
.form014 td:first-child { width: 190px; color: #5f6b7a; white-space: nowrap; }
.q-btn.disabled { opacity: 0.45 !important; filter: grayscale(0.85); cursor: not-allowed; }
</style>
