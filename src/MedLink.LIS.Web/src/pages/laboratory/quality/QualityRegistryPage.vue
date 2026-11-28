<template>
  <div class="quality-page" data-testid="qualityPage">
    <page-header :title="$tr('Якість і персонал')" icon="fas fa-user-shield" :subtitle="$tr('Допуски співробітників до показників і приладів, стандартні операційні процедури, об\'єднання карток пацієнта')" :breadcrumbs="[{ label: $tr('Якість і персонал') }]">
      <q-btn flat dense color="primary" icon="refresh" :label="$tr('Оновити')" :loading="loading" @click="load" />
      <sop-button screen="quality" />
    </page-header>

    <q-tabs v-model="tab" dense align="left" class="text-grey-8 medlink-card bg-white" active-color="primary" indicator-color="primary">
      <q-tab data-guide-id="quality-tab-competencies" name="competencies" icon="verified_user" :label="$tr('Допуски персоналу')" data-testid="tab-competencies" />
      <q-tab data-guide-id="quality-tab-sops" name="sops" icon="menu_book" :label="$tr('СОП')" data-testid="tab-sops" />
      <q-tab data-guide-id="quality-tab-merge" v-if="canMerge" name="merge" icon="call_merge" :label="$tr('Об\'єднання карток')" data-testid="tab-merge" />
    </q-tabs>

    <q-tab-panels v-model="tab" animated class="bg-transparent q-mt-sm">
      <q-tab-panel name="competencies" class="q-pa-none">
        <div class="medlink-card q-pa-sm q-mb-sm row q-col-gutter-sm items-center">
          <div class="col-12 col-md-4"><q-select data-guide-id="quality-comp-f-employee" v-model="compFilter.employeeId" :options="employeeOptions" option-value="id" option-label="label" emit-value map-options clearable dense outlined :label="$tr('Співробітник')" @input="loadCompetencies" /></div>
          <div class="col-12 col-md-5 text-caption text-grey-7">{{ $tr('Режим перевірки при верифікації:') }} <b>{{ competencyModeLabel }}</b> {{ $tr('(змінює адміністратор у «Налаштування лабораторії»).') }}</div>
          <div class="col-12 col-md-3 text-right">
            <span class="inline-block">
              <q-btn data-guide-id="quality-comp-add" unelevated dense color="primary" icon="add" :label="$tr('Надати допуск')" :disable="!canManage" data-testid="competencyAdd" @click="openGrant" />
              <q-tooltip v-if="!canManage">{{ noRightHint }}</q-tooltip>
            </span>
          </div>
        </div>
        <div class="medlink-card">
          <q-table :data="competencies" :columns="compColumns" row-key="id" dense flat :loading="loading" :pagination="{ rowsPerPage: 25 }" :no-data-label="$tr('Допусків ще не зареєстровано')" data-testid="competencyTable">
            <template v-slot:body-cell-validUntil="props"><q-td :props="props">{{ props.row.validUntil ? formatDate(props.row.validUntil) : $tr('безстроково') }}</q-td></template>
            <template v-slot:body-cell-state="props">
              <q-td :props="props">
                <q-chip data-guide-id="quality-comp-state" dense square :color="props.row.isValid ? 'green-1' : 'red-1'" :text-color="props.row.isValid ? 'green-9' : 'red-9'">{{ compState(props.row) }}</q-chip>
              </q-td>
            </template>
            <template v-slot:body-cell-actions="props">
              <q-td :props="props" class="text-right no-wrap">
                <q-btn data-guide-id="quality-comp-renew" flat dense round size="sm" icon="update" color="primary" :aria-label="$tr('Поновити допуск')" :disable="!canManage" @click="openGrant(props.row)"><q-tooltip>{{ canManage ? $tr('Поновити / змінити строк') : noRightHint }}</q-tooltip></q-btn>
                <q-btn data-guide-id="quality-comp-revoke" v-if="props.row.isActive" flat dense round size="sm" icon="block" color="negative" :aria-label="$tr('Скасувати допуск')" :disable="!canRevoke" @click="askRevoke(props.row)"><q-tooltip>{{ canRevoke ? $tr('Скасувати допуск') : noRightHint }}</q-tooltip></q-btn>
              </q-td>
            </template>
          </q-table>
        </div>
      </q-tab-panel>

      <q-tab-panel name="sops" class="q-pa-none">
        <div class="medlink-card q-pa-sm q-mb-sm row items-center">
          <div class="col text-caption text-grey-7">{{ $tr('Чинна (затверджена) версія СОП з\'являється на прив\'язаному екрані під кнопкою «СОП»; кожну нову версію співробітник підтверджує окремо.') }}</div>
          <span class="inline-block">
            <q-btn data-guide-id="quality-sop-add" unelevated dense color="primary" icon="add" :label="$tr('Нова СОП / версія')" :disable="!canSop" data-testid="sopAdd" @click="openSop" />
            <q-tooltip v-if="!canSop">{{ noRightHint }}</q-tooltip>
          </span>
        </div>
        <div class="medlink-card">
          <q-table :data="sops" :columns="sopColumns" row-key="id" dense flat :loading="loading" :pagination="{ rowsPerPage: 25 }" :no-data-label="$tr('СОП ще не зареєстровано')" data-testid="sopTable">
            <template v-slot:body-cell-status="props"><q-td :props="props"><q-chip dense square :color="sopColor(props.row.status)">{{ sopStatus(props.row.status) }}</q-chip><q-icon v-if="props.row.reviewOverdue" name="warning" color="orange-8"><q-tooltip>{{ $tr('Строк перегляду минув') }}</q-tooltip></q-icon></q-td></template>
            <template v-slot:body-cell-target="props"><q-td :props="props">{{ props.row.targetKind ? `${targetKinds[props.row.targetKind] || props.row.targetKind}: ${props.row.targetCode}` : '—' }}</q-td></template>
            <template v-slot:body-cell-actions="props">
              <q-td :props="props" class="text-right no-wrap">
                <q-btn v-if="props.row.documentUrl" flat dense round size="sm" icon="open_in_new" color="primary" type="a" :href="props.row.documentUrl" target="_blank" rel="noopener" :aria-label="$tr('Відкрити документ')"><q-tooltip>{{ $tr('Відкрити документ') }}</q-tooltip></q-btn>
                <q-btn data-guide-id="quality-sop-activate" v-if="props.row.status === 'DRAFT'" flat dense round size="sm" icon="task_alt" color="green-8" :aria-label="$tr('Затвердити')" :disable="!canActivate" :data-testid="`sopActivate-${props.row.version}`" @click="activateSop(props.row)"><q-tooltip>{{ canActivate ? $tr('Затвердити (попередня версія піде в архів)') : noRightHint }}</q-tooltip></q-btn>
                <q-btn data-guide-id="quality-sop-acks" v-if="props.row.status === 'ACTIVE'" flat dense round size="sm" icon="groups" color="grey-8" :aria-label="$tr('Хто ознайомився')" :disable="!canAcks" @click="showAcks(props.row)"><q-tooltip>{{ canAcks ? $tr('Хто ознайомився') : noRightHint }}</q-tooltip></q-btn>
              </q-td>
            </template>
          </q-table>
        </div>
      </q-tab-panel>

      <q-tab-panel v-if="canMerge" name="merge" class="q-pa-none">
        <div class="medlink-card q-pa-md q-mb-sm">
          <div class="text-caption text-grey-8 q-mb-sm">{{ $tr('Історія дубліката (замовлення, результати, згоди, сповіщення, направлення) переноситься в основну картку; дублікат прибирається.') }} <b>{{ $tr('Скасувати об\'єднання неможливо.') }}</b></div>
          <div class="row q-col-gutter-sm items-start">
            <div class="col-12 col-md-5"><q-select data-guide-id="quality-merge-source" v-model="merge.source" :options="patientOptions" option-label="label" use-input input-debounce="300" clearable dense outlined :label="$tr('Дублікат (картку буде прибрано)')" data-testid="mergeSource" @filter="searchPatients" @input="preview = null" /></div>
            <div class="col-12 col-md-5"><q-select data-guide-id="quality-merge-target" v-model="merge.target" :options="patientOptions" option-label="label" use-input input-debounce="300" clearable dense outlined :label="$tr('Основна картка (залишиться)')" data-testid="mergeTarget" @filter="searchPatients" @input="preview = null" /></div>
            <div class="col-12 col-md-2"><q-btn data-guide-id="quality-merge-preview" outline color="primary" icon="preview" :label="$tr('Перевірити')" class="full-width" :disable="!merge.source || !merge.target" data-testid="mergePreview" @click="loadPreview" /></div>
          </div>
          <div v-if="preview" class="q-mt-md" data-testid="mergePreviewBox">
            <div class="text-subtitle2">{{ $tr('Буде перенесено:') }}</div>
            <div class="row q-gutter-sm q-mt-xs">
              <q-chip v-for="(n, k) in preview.moves" :key="k" dense square>{{ moveLabels[k] || k }}: <b class="q-ml-xs">{{ n }}</b></q-chip>
            </div>
            <q-banner v-for="w in preview.warnings" :key="w" dense class="bg-orange-1 text-orange-10 q-mt-xs" rounded><template v-slot:avatar><q-icon name="warning" /></template>{{ w }}</q-banner>
            <q-input data-guide-id="quality-merge-reason" v-model="merge.reason" dense outlined class="q-mt-sm" :label="$tr('Причина об\'єднання *')" data-testid="mergeReason" />
            <q-checkbox data-guide-id="quality-merge-ipn-confirm" v-if="preview.ipnDiffers" v-model="merge.confirmDifferentIpn" color="negative" :label="$tr('Документи перевірено: це та сама особа попри різні ІПН')" data-testid="mergeIpnConfirm" />
            <q-checkbox data-guide-id="quality-merge-confirm" v-model="merge.confirm" color="negative" :label="$tr('Розумію: об\'єднання незворотне, відкат неможливий')" data-testid="mergeConfirm" />
            <div class="q-mt-sm"><q-btn data-guide-id="quality-merge-run" unelevated color="negative" icon="call_merge" :label="$tr('Об\'єднати картки')" :loading="merging" :disable="!merge.confirm || !merge.reason || (preview.ipnDiffers && !merge.confirmDifferentIpn)" data-testid="mergeRun" @click="doMerge" /></div>
          </div>
        </div>
        <div class="medlink-card">
          <div class="section-title q-pa-sm">{{ $tr('Журнал об\'єднань') }}</div>
          <q-table data-guide-id="quality-merge-journal" :data="merges" :columns="mergeColumns" row-key="id" dense flat :pagination="{ rowsPerPage: 25 }" :no-data-label="$tr('Картки ще не об\'єднувались')" data-testid="mergeJournal">
            <template v-slot:body-cell-mergedAt="props"><q-td :props="props">{{ formatDateTime(props.row.mergedAt) }}</q-td></template>
          </q-table>
        </div>
      </q-tab-panel>
    </q-tab-panels>

    <q-dialog v-model="grantOpen">
      <q-card style="min-width: 460px">
        <q-card-section class="text-h6">{{ grant.id ? $tr('Поновити допуск') : $tr('Надати допуск') }}</q-card-section>
        <q-card-section class="q-gutter-sm">
          <q-select data-guide-id="quality-comp-dlg-employee" v-model="grant.employeeId" :options="employeeOptions" option-value="id" option-label="label" emit-value map-options dense outlined :label="$tr('Співробітник *')" :disable="!!grant.id" data-testid="competencyEmployee" />
          <q-select data-guide-id="quality-comp-dlg-kind" v-model="grant.kind" :options="kindOptions" emit-value map-options dense outlined :label="$tr('До чого допуск *')" :disable="!!grant.id" />
          <q-input data-guide-id="quality-comp-dlg-target" v-model="grant.targetCode" dense outlined :label="targetHint(grant.kind)" :disable="!!grant.id" data-testid="competencyTarget" />
          <q-input data-guide-id="quality-comp-dlg-assessed" v-model="grant.assessedAt" dense outlined type="date" :label="$tr('Дата оцінки компетентності')" />
          <q-input data-guide-id="quality-comp-dlg-valid" v-model="grant.validUntil" dense outlined type="date" :label="$tr('Діє до (порожньо — безстроково)')" data-testid="competencyValidUntil" />
          <q-input v-model="grant.note" dense outlined :label="$tr('Примітка')" />
        </q-card-section>
        <q-card-actions align="right">
          <q-btn flat :label="$tr('Скасувати')" v-close-popup />
          <q-btn data-guide-id="quality-comp-dlg-save" unelevated color="primary" :label="$tr('Зберегти')" :disable="!grant.employeeId || !grant.targetCode" data-testid="competencySave" @click="saveGrant" />
        </q-card-actions>
      </q-card>
    </q-dialog>

    <q-dialog v-model="sopOpen">
      <q-card style="min-width: 520px">
        <q-card-section class="text-h6">{{ $tr('Нова СОП або нова версія') }}</q-card-section>
        <q-card-section class="q-gutter-sm">
          <div class="row q-col-gutter-sm">
            <div class="col-6"><q-input data-guide-id="quality-sop-dlg-code" v-model="sop.code" dense outlined :label="$tr('Код *')" :hint="$tr('Той самий код — нова версія')" data-testid="sopCode" /></div>
            <div class="col-6"><q-input data-guide-id="quality-sop-dlg-version" v-model="sop.version" dense outlined :label="$tr('Версія')" data-testid="sopVersion" /></div>
          </div>
          <q-input data-guide-id="quality-sop-dlg-title" v-model="sop.title" dense outlined :label="$tr('Назва *')" data-testid="sopTitle" />
          <div class="row q-col-gutter-sm">
            <div class="col-6"><q-select data-guide-id="quality-sop-dlg-kind" v-model="sop.targetKind" :options="sopTargetOptions" emit-value map-options clearable dense outlined :label="$tr('Де показувати')" /></div>
            <div class="col-6"><q-select data-guide-id="quality-sop-dlg-screen" v-if="sop.targetKind === 'SCREEN'" v-model="sop.targetCode" :options="screenOptions" emit-value map-options dense outlined :label="$tr('Екран')" /><q-input v-else v-model="sop.targetCode" dense outlined :disable="!sop.targetKind" :label="targetHint(sop.targetKind)" /></div>
          </div>
          <q-input data-guide-id="quality-sop-dlg-url" v-model="sop.documentUrl" dense outlined :label="$tr('Посилання на документ СОП')" />
          <q-input v-model="sop.reviewDueAt" dense outlined type="date" :label="$tr('Переглянути до')" />
          <q-input v-model="sop.description" dense outlined autogrow :label="$tr('Короткий опис')" />
        </q-card-section>
        <q-card-actions align="right">
          <q-btn flat :label="$tr('Скасувати')" v-close-popup />
          <q-btn data-guide-id="quality-sop-dlg-save" unelevated color="primary" :label="$tr('Зберегти чернетку')" :disable="!sop.code || !sop.title" data-testid="sopSave" @click="saveSop" />
        </q-card-actions>
      </q-card>
    </q-dialog>

    <q-dialog v-model="acksOpen">
      <q-card style="min-width: 420px">
        <q-card-section class="text-h6">{{ $tr('Ознайомлення з {0} (версія {1})', [acks.code, acks.version]) }}</q-card-section>
        <q-card-section>
          <div v-if="!acks.items || !acks.items.length" class="text-grey-7">{{ $tr('Ще ніхто не ознайомився.') }}</div>
          <q-list v-else dense separator><q-item v-for="a in acks.items" :key="a.employeeId"><q-item-section>{{ a.employeeName || '—' }}</q-item-section><q-item-section side>{{ formatDateTime(a.acknowledgedAt) }}</q-item-section></q-item></q-list>
        </q-card-section>
        <q-card-actions align="right"><q-btn flat :label="$tr('Закрити')" v-close-popup /></q-card-actions>
      </q-card>
    </q-dialog>

    <confirm-dialog v-model="revokeOpen" :title="$tr('Скасувати допуск')" :message="$tr('Допуск {0} до {1} буде скасовано.', [activeComp.employeeName || '', activeComp.targetCode || ''])" :ok-label="$tr('Скасувати допуск')" color="negative" icon="block" with-reason reason-required @confirm="doRevoke" />
  </div>
</template>

<script>
import { tr as _tr } from '@/i18n';
import apiMixin from '../../../mixins/apiMixin';
import SopButton from '../../../components/quality/SopButton.vue';
import { getOperationAccessLevel } from '../../../services/securityService';
import { formatDateTime, formatDate } from '../../../utils/format';

const KIND_LABELS = { TEST: _tr('Показник'), ANALYZER: _tr('Прилад'), SECTION: _tr('Розділ'), PROCEDURE: _tr('Процедура') };

export default {
  name: 'QualityRegistryPage',
  mixins: [apiMixin],
  components: { SopButton },
  data () {
    return {
      tab: 'competencies',
      competencies: [], sops: [], merges: [], settings: {},
      compFilter: { employeeId: null },
      grantOpen: false, grant: {}, revokeOpen: false, activeComp: {},
      sopOpen: false, sop: {}, acksOpen: false, acks: {},
      merge: { source: null, target: null, reason: '', confirm: false, confirmDifferentIpn: false }, preview: null, merging: false, patientOptions: [],
      noRightHint: _tr('Недоступно для вашого профілю'),
      kindOptions: Object.entries(KIND_LABELS).map(([value, label]) => ({ value, label })),
      targetKinds: { SCREEN: _tr('Екран'), TEST: _tr('Показник'), ANALYZER: _tr('Прилад'), SECTION: _tr('Розділ'), PROCESS: _tr('Процес') },
      sopTargetOptions: [
        { value: 'SCREEN', label: _tr('Екран ЛІС') }, { value: 'TEST', label: _tr('Показник') }, { value: 'ANALYZER', label: _tr('Прилад') },
        { value: 'SECTION', label: _tr('Розділ') }, { value: 'PROCESS', label: _tr('Процес') }
      ],
      screenOptions: [
        { value: 'validation', label: _tr('Валідація та критичні значення') },
        { value: 'quality', label: _tr('Якість і персонал') }
      ],
      moveLabels: { orders: _tr('Замовлень'), results: _tr('Результатів'), notifications: _tr('Сповіщень'), consents: _tr('Згод'), insurances: _tr('Полісів'), referrals: _tr('Е-направлень'), paperReferrals: _tr('Паперових направлень'), diagnosticReports: _tr('Висновків'), criticalAlerts: _tr('Критичних (журнал)') },
      compColumns: [
        { name: 'employee', label: _tr('Співробітник'), field: 'employeeName', align: 'left', sortable: true },
        { name: 'kind', label: _tr('До чого'), field: r => KIND_LABELS[r.kind] || r.kind, align: 'left' },
        { name: 'targetCode', label: _tr('Код'), field: 'targetCode', align: 'left', sortable: true },
        { name: 'assessedAt', label: _tr('Оцінено'), field: r => formatDate(r.assessedAt), align: 'left' },
        { name: 'validUntil', label: _tr('Діє до'), align: 'left' },
        { name: 'state', label: _tr('Стан'), align: 'left' },
        { name: 'actions', label: '', align: 'right' }
      ],
      sopColumns: [
        { name: 'code', label: _tr('Код'), field: 'code', align: 'left', sortable: true },
        { name: 'title', label: _tr('Назва'), field: 'title', align: 'left' },
        { name: 'version', label: _tr('Версія'), field: 'version', align: 'left' },
        { name: 'status', label: _tr('Стан'), align: 'left' },
        { name: 'target', label: _tr('Де показується'), align: 'left' },
        { name: 'effectiveFrom', label: _tr('Діє з'), field: r => r.effectiveFrom ? formatDate(r.effectiveFrom) : '—', align: 'left' },
        { name: 'actions', label: '', align: 'right' }
      ],
      mergeColumns: [
        { name: 'mergedAt', label: _tr('Коли'), align: 'left' },
        { name: 'source', label: _tr('Дублікат'), field: 'sourceCaption', align: 'left' },
        { name: 'target', label: _tr('Основна картка'), field: 'targetCaption', align: 'left' },
        { name: 'reason', label: _tr('Причина'), field: 'reason', align: 'left' },
        { name: 'ipn', label: _tr('Різні ІПН'), field: r => (r.differentIpnConfirmed ? _tr('так (підтверджено)') : '—'), align: 'left' },
        { name: 'by', label: _tr('Хто'), field: 'mergedBy', align: 'left' }
      ]
    };
  },
  computed: {
    rights () { return this.$store.state.context.rights; },
    canMerge () { return getOperationAccessLevel(this.rights, 'PatientMerge') > 0; },
    canManage () { return getOperationAccessLevel(this.rights, 'CompetencyGrant') > 0; },
    canRevoke () { return getOperationAccessLevel(this.rights, 'CompetencyRevoke') > 0; },
    canSop () { return getOperationAccessLevel(this.rights, 'SopCreate') > 0; },
    canActivate () { return getOperationAccessLevel(this.rights, 'SopActivate') > 0; },
    canAcks () { return getOperationAccessLevel(this.rights, 'SopAcknowledgementsRead') > 0; },
    employeeOptions () { return (this.$store.state.context.employees || []).map(e => ({ id: e.id, label: e.fullName || e.name || e.caption })); },
    competencyModeLabel () { return ({ OFF: _tr('не перевіряти'), EXPIRED: _tr('блокувати прострочені й скасовані'), STRICT: _tr('лише з чинним допуском') })[this.settings.competencyCheckMode || 'OFF']; }
  },
  created () {
    if (['competencies', 'sops', 'merge'].includes(this.$route.query.tab)) this.tab = this.$route.query.tab;
    this.load();
  },
  watch: { tab (t) { this.$router.replace({ query: { ...this.$route.query, tab: t } }).catch(() => {}); } },
  methods: {
    formatDateTime, formatDate,
    async load () {
      this.loading = true;
      await Promise.allSettled([this.loadCompetencies(), this.loadSops(), this.canMerge ? this.loadMerges() : null, this.loadSettings(), this.$store.dispatch('context/loadEmployees')]);
      this.loading = false;
    },
    async loadSettings () { try { this.settings = (await this.$api.labSettings()) || {}; } catch (e) { this.settings = {}; } },
    async loadCompetencies () { try { this.competencies = this.asList(await this.$api.competencies({ employeeId: this.compFilter.employeeId })); } catch (e) { this.notifyError(e); } },
    async loadSops () { try { this.sops = this.asList(await this.$api.sops()); } catch (e) { this.notifyError(e); } },
    async loadMerges () { try { this.merges = this.asList(await this.$api.patientMerges()); } catch (e) { this.merges = []; } },
    compState (r) {
      if (!r.isActive) return _tr('Скасовано');
      return r.isValid ? _tr('Чинний') : _tr('Прострочений');
    },
    targetHint (kind) { return ({ TEST: _tr('Код показника (напр. GLU)'), ANALYZER: _tr('Код приладу'), SECTION: _tr('Код розділу'), PROCEDURE: _tr('Код процедури'), PROCESS: _tr('Код процесу'), SCREEN: _tr('Код екрана') })[kind] || _tr('Код'); },
    sopStatus (s) { return ({ DRAFT: _tr('Чернетка'), ACTIVE: _tr('Чинна'), ARCHIVED: _tr('Архів') })[s] || s; },
    sopColor (s) { return ({ DRAFT: 'grey-3', ACTIVE: 'green-2', ARCHIVED: 'blue-grey-1' })[s] || 'grey-3'; },
    toDate (v) { return v ? String(v).substring(0, 10) : ''; },
    openGrant (row) {
      this.grant = row && row.id
        ? { id: row.id, employeeId: row.employeeId, kind: row.kind, targetCode: row.targetCode, assessedAt: new Date().toISOString().substring(0, 10), validUntil: this.toDate(row.validUntil), note: row.note }
        : { employeeId: this.compFilter.employeeId, kind: 'TEST', targetCode: '', assessedAt: new Date().toISOString().substring(0, 10), validUntil: '', note: '' };
      this.grantOpen = true;
    },
    async saveGrant () {
      const g = this.grant;
      const ok = await this.callApi(() => this.$api.grantCompetency({ employeeId: g.employeeId, kind: g.kind, targetCode: g.targetCode.trim(), assessedAt: g.assessedAt || null, validUntil: g.validUntil || null, note: g.note }), { success: _tr('Допуск збережено'), loading: false });
      if (ok) { this.grantOpen = false; this.loadCompetencies(); }
    },
    askRevoke (row) { this.activeComp = row; this.revokeOpen = true; },
    async doRevoke (reason) { await this.callApi(() => this.$api.revokeCompetency(this.activeComp.id, reason), { success: _tr('Допуск скасовано'), loading: false }); this.loadCompetencies(); },
    openSop () { this.sop = { code: '', title: '', version: '1.0', targetKind: 'SCREEN', targetCode: 'validation', documentUrl: '', description: '', reviewDueAt: '' }; this.sopOpen = true; },
    async saveSop () {
      const s = this.sop;
      const ok = await this.callApi(() => this.$api.createSop({ ...s, reviewDueAt: s.reviewDueAt || null }), { success: _tr('Чернетку СОП збережено — затвердіть її, щоб вона з’явилась на екрані'), loading: false });
      if (ok) { this.sopOpen = false; this.loadSops(); }
    },
    async activateSop (row) { await this.callApi(() => this.$api.activateSop(row.id), { success: _tr('СОП {0} версії {1} затверджено', [row.code, row.version]), loading: false }); this.loadSops(); },
    async showAcks (row) { const res = await this.callApi(() => this.$api.sopAcknowledgements(row.id), { loading: false }); if (res) { this.acks = res; this.acksOpen = true; } },
    async searchPatients (val, update) {
      if (!val || val.length < 2) { update(() => {}); return; }
      try {
        const list = this.asList(await this.$api.searchPatients(val));
        update(() => { this.patientOptions = list.map(p => ({ id: p.id, label: `${p.fullName || p.caption || p.name} · ${p.birthDate ? formatDate(p.birthDate) : '—'}` })); });
      } catch (e) { update(() => { this.patientOptions = []; }); }
    },
    async loadPreview () {
      this.merge.confirm = false; this.merge.confirmDifferentIpn = false;
      this.preview = await this.callApi(() => this.$api.patientMergePreview(this.merge.source.id, this.merge.target.id), { loading: false }) || null;
    },
    async doMerge () {
      this.merging = true;
      try {
        const m = this.merge;
        await this.$api.mergePatient(m.source.id, { targetId: m.target.id, reason: m.reason, confirm: m.confirm, confirmDifferentIpn: m.confirmDifferentIpn });
        this.notifyOk(_tr('Картки об’єднано'));
        this.merge = { source: null, target: null, reason: '', confirm: false, confirmDifferentIpn: false }; this.preview = null;
        this.loadMerges();
      } catch (e) { this.notifyError(e); } finally { this.merging = false; }
    }
  }
};
</script>
