<template>
  <div data-testid="pathologyArchivePage">
    <page-header :title="$tr('Архів блоків і скелець')" icon="fas fa-archive" :breadcrumbs="[{ label: $tr('Патоморфологія') }, { label: $tr('Архів') }]">
      <q-input data-guide-id="patharchive-search" v-model="q" dense outlined clearable debounce="300" :placeholder="$tr('№ справи, ПІБ, штрихкод')" style="min-width: 220px" class="q-mr-sm" data-testid="archiveSearch" />
      <q-btn-toggle v-model="status" dense unelevated no-caps toggle-color="primary" color="white" text-color="grey-9" class="q-mr-sm status-toggle" data-testid="archiveStatus"
        :options="[{ label: $tr('Усі'), value: 'all' }, { label: $tr('В архіві'), value: 'ARCHIVED' }, { label: $tr('Видано'), value: 'ISSUED' }, { label: $tr('Прострочено'), value: 'overdue' }]" />
      <q-btn flat dense color="primary" icon="refresh" :label="$tr('Оновити')" :loading="loading" @click="load" />
    </page-header>
    <api-error-banner v-if="apiError && !apiOffline" :message="apiError" :retryable="apiErrorRetryable" @retry="load" @dismiss="apiError = null" />

    <div v-if="tasks.length" class="medlink-card q-pa-sm q-mb-md" data-testid="archiveTasks" data-guide-id="patharchive-tasks">
      <div class="text-subtitle2 text-negative q-mb-xs"><q-icon name="assignment_late" /> {{ $tr('Задачі завідувачу: прострочене повернення ({0})', [tasks.length]) }}</div>
      <q-list dense separator>
        <q-item v-for="t in tasks" :key="t.id" :data-testid="`task-${t.caseNo}`">
          <q-item-section>
            <q-item-label>{{ t.text }}</q-item-label>
            <q-item-label caption><router-link :to="{ name: 'lab-path-case', params: { id: t.caseId } }">{{ t.caseNo }}</router-link> · {{ t.patient }}</q-item-label>
          </q-item-section>
          <q-item-section side>
            <q-btn flat dense no-caps color="primary" icon="task_alt" :label="$tr('Закрити задачу')" :disable="!canCloseTask" :data-testid="`taskCloseBtn-${t.caseNo}`" @click="openTask(t)"><q-tooltip v-if="!canCloseTask">{{ noRight($tr('Патоморфологія: Закрити задачу завідувача архіву')) }}</q-tooltip></q-btn>
          </q-item-section>
        </q-item>
      </q-list>
    </div>
    <q-dialog v-model="taskOpen">
      <q-card style="min-width: 440px">
        <q-card-section class="text-h6">{{ $tr('Закрити задачу') }}</q-card-section>
        <q-card-section class="q-gutter-sm">
          <div class="text-caption">{{ taskRow && taskRow.text }}</div>
          <q-input v-model="taskNote" dense outlined autofocus type="textarea" autogrow :label="$tr('Вжиті заходи *')" data-testid="taskNote" />
        </q-card-section>
        <q-card-actions align="right">
          <q-btn flat :label="$tr('Скасувати')" v-close-popup />
          <q-btn unelevated color="primary" :label="$tr('Закрити')" :disable="!taskNote.trim()" data-testid="taskClose" @click="closeTask" />
        </q-card-actions>
      </q-card>
    </q-dialog>

    <div class="medlink-card">
      <q-table data-guide-id="patharchive-table" :data="rows" :columns="columns" row-key="id" flat dense class="archive-table" :pagination="{ rowsPerPage: 50 }" :loading="loading" :no-data-label="$tr('Блоків в архіві немає')" data-testid="archiveTable"
        :row-class="r => r.issue && r.issue.overdue ? 'bg-red-1' : ''">
        <template v-slot:body-cell-caseNo="p">
          <q-td :props="p"><router-link :to="{ name: 'lab-path-case', params: { id: p.row.caseId } }" class="text-primary text-weight-bold">{{ p.row.caseNo }}</router-link></q-td>
        </template>
        <template v-slot:body-cell-code="p">
          <q-td :props="p"><b>{{ p.row.code }}</b> <q-badge v-if="p.row.isExternal" outline color="indigo-6" :label="$tr('зовнішній')" /><span v-if="p.row.kind === 'CYTO'" class="text-caption text-grey-7"> {{ $tr('препарат') }}</span><div class="text-caption"><code>{{ p.row.barcode }}</code></div></q-td>
        </template>
        <template v-slot:body-cell-status="p">
          <q-td :props="p" class="status-cell">
            <q-badge :color="p.row.status === 'ISSUED' ? 'orange-8' : 'positive'" :label="p.row.statusLabel" />
            <div v-if="p.row.issue" class="text-caption"><q-badge v-if="p.row.issue.scope === 'INTERNAL'" outline color="teal-7" :label="$tr('внутрішня · {0}', [p.row.issue.recipientUnit])" class="q-mr-xs" />{{ p.row.issue.recipient }} · {{ p.row.issue.purpose }}<br>{{ $tr('видано {0}, повернути до', [_f('date')(p.row.issue.issuedAt)]) }}
              <b :class="p.row.issue.overdue ? 'text-negative' : ''">{{ p.row.issue.dueBack | date }}</b></div>
            <div v-else-if="p.row.returnedAt" class="text-caption text-grey-7">{{ $tr('повернено {0}', [_f('datetime')(p.row.returnedAt)]) }}</div>
          </q-td>
        </template>
        <template v-slot:body-cell-actions="p">
          <q-td :props="p">
            <q-btn data-guide-id="patharchive-place" v-if="p.row.status === 'ARCHIVED'" flat dense no-caps size="sm" color="grey-8" icon="place" :label="$tr('Місце')" :disable="!canPlace" :data-testid="`place-${p.row.code}`" @click="openPlace(p.row)"><q-tooltip>{{ canPlace ? $tr('Місце зберігання') : noRight($tr('Патоморфологія: Місце зберігання блока')) }}</q-tooltip></q-btn>
            <q-btn data-guide-id="patharchive-issue" v-if="p.row.status === 'ARCHIVED'" flat dense no-caps size="sm" color="primary" icon="outbox" :label="$tr('Видати')" :disable="!canIssue" :data-testid="`issue-${p.row.code}`" @click="openIssue(p.row)"><q-tooltip v-if="!canIssue">{{ noRight($tr('Патоморфологія: Видати блоки або скельця')) }}</q-tooltip></q-btn>
            <q-btn v-if="p.row.status === 'ISSUED' && p.row.issue" flat dense no-caps size="sm" color="grey-8" icon="print" :label="$tr('Акт')" type="a" :href="$api.pathIssueActUrl(p.row.issue.id)" target="_blank" :data-testid="`act-${p.row.code}`"><q-tooltip>{{ $tr('Друкувати акт видачі') }}</q-tooltip></q-btn>
            <q-btn data-guide-id="patharchive-return" v-if="p.row.status !== 'ARCHIVED'" flat dense no-caps size="sm" color="positive" icon="move_to_inbox" :label="$tr('Прийняти назад')" :disable="!canReturn" :data-testid="`return-${p.row.code}`" @click="ret(p.row)"><q-tooltip>{{ canReturn ? $tr('Повернути блок в архів') : noRight($tr('Патоморфологія: Повернення блоків або скелець')) }}</q-tooltip></q-btn>
          </q-td>
        </template>
      </q-table>
    </div>

    <q-dialog v-model="issueOpen">
      <q-card style="min-width: 460px" data-testid="archiveIssueDialog">
        <q-card-section class="text-h6">{{ $tr('Видача {0} {1} ({2})', [issueRow && issueRow.kind === 'CYTO' ? $tr('препарата') : $tr('блока'), issueRow && issueRow.code, issueRow && issueRow.caseNo]) }}</q-card-section>
        <q-card-section class="q-gutter-sm">
          <q-btn-toggle v-model="issue.scope" data-testid="archiveIssueScope" dense unelevated toggle-color="primary" color="grey-2" text-color="grey-9" :options="[{ label: $tr('Зовнішня'), value: 'EXTERNAL' }, { label: $tr('Внутрішня (підрозділ)'), value: 'INTERNAL' }]" />
          <q-input v-if="issue.scope === 'INTERNAL'" v-model="issue.recipientUnit" dense outlined autofocus :label="$tr('Підрозділ закладу *')" data-testid="issueUnit" />
          <q-input data-guide-id="patharchive-recipient" v-model="issue.recipient" dense outlined :autofocus="issue.scope !== 'INTERNAL'" :label="$tr('Отримувач (ПІБ / заклад) *')" data-testid="issueRecipient" @keyup.enter="issueValid && doIssue()" />
          <q-input data-guide-id="patharchive-document" v-model="issue.document" dense outlined :label="$tr('Документ (акт, довіреність)')" data-testid="issueDocument" />
          <q-select data-guide-id="patharchive-purpose" v-model="issue.purpose" dense outlined :options="purposes" :label="$tr('Мета *')" data-testid="issuePurpose" />
          <q-input data-guide-id="patharchive-due" v-model="issue.dueBack" dense outlined type="date" :label="$tr('Плановий строк повернення')" stack-label data-testid="issueDue" />
        </q-card-section>
        <q-card-actions align="right">
          <q-btn flat :label="$tr('Скасувати')" v-close-popup />
          <q-btn data-guide-id="patharchive-issue" unelevated color="primary" :label="$tr('Видати')" :disable="!issueValid" data-testid="issueOk" @click="doIssue" />
        </q-card-actions>
      </q-card>
    </q-dialog>

    <q-dialog v-model="placeOpen">
      <q-card style="min-width: 400px" data-testid="archivePlaceDialog">
        <q-card-section class="text-h6">{{ $tr('Місце зберігання {0} {1} ({2})', [placeRow && placeRow.kind === 'CYTO' ? $tr('препарата') : $tr('блока'), placeRow && placeRow.code, placeRow && placeRow.caseNo]) }}</q-card-section>
        <q-card-section class="q-gutter-sm">
          <q-select data-guide-id="patharchive-room" v-model="place.roomId" dense outlined clearable emit-value map-options :options="roomOptions" :label="$tr('Приміщення')" data-testid="placeRoom" />
          <q-input data-guide-id="patharchive-location" v-model="place.location" dense outlined autofocus :label="$tr('Шафа / полиця / комірка')" :hint="$tr('Наприклад, шафа 2, полиця 2, комірка 0001')" data-testid="placeLocation" @keyup.enter="doPlace" />
        </q-card-section>
        <q-card-actions align="right">
          <q-btn flat :label="$tr('Скасувати')" v-close-popup />
          <q-btn data-guide-id="patharchive-place-ok" unelevated color="primary" :label="$tr('Зберегти')" data-testid="placeOk" @click="doPlace" />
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
  name: 'PathologyArchivePage',
  mixins: [apiMixin],
  data () {
    return {
      rows: [], tasks: [], taskOpen: false, taskRow: null, taskNote: '', q: '', status: 'all', issueOpen: false, issueRow: null, issue: {}, rooms: [], placeOpen: false, placeRow: null, place: {},
      purposes: [_tr('Консультація'), _tr('Друга думка'), _tr('Молекулярне дослідження'), _tr('Клінічне дослідження')],
      columns: [
        { name: 'caseNo', label: _tr('№ справи'), field: 'caseNo', align: 'left', sortable: true },
        { name: 'patient', label: _tr('Пацієнт'), field: 'patient', align: 'left' },
        { name: 'code', label: _tr('Блок / препарат'), field: 'code', align: 'left' },
        { name: 'slides', label: _tr('Скелець'), field: 'slides', align: 'center' },
        { name: 'location', label: _tr('Місце зберігання'), field: r => [r.roomName, r.storageLocation].filter(Boolean).join(' · '), align: 'left', classes: 'text-caption' },
        { name: 'status', label: _tr('Стан'), field: 'status', align: 'left' },
        { name: 'actions', label: '', field: 'id', align: 'right' }
      ]
    };
  },
  watch: { q () { this.load(); }, status () { this.load(); } },
  computed: {
    rights () { return this.$store.state.context.rights; },
    canIssue () { return this.can('PathologyBlockIssue'); },
    canReturn () { return this.can('PathologyBlockReturn'); },
    canPlace () { return this.can('PathologyBlockStorageSet'); },
    canCloseTask () { return this.can('PathologyArchiveTaskClose'); },
    roomOptions () { return this.rooms.map(r => ({ label: r.name, value: r.id })); },
    issueValid () { return !!(this.issue.recipient && this.issue.recipient.trim() && this.issue.purpose && (this.issue.scope !== 'INTERNAL' || (this.issue.recipientUnit && this.issue.recipientUnit.trim()))); }
  },
  async created () { this.rooms = await this.$api.pathRooms().catch(() => []); this.load(); },
  methods: {
    can (operation) { return getOperationAccessLevel(this.rights, operation) > 0; },
    noRight (name) { return _tr('Немає права «{0}»', [name]); },
    async load () {
      const r = await this.callApi(() => this.$api.pathArchive({ q: this.q, status: this.status }));
      if (r) this.rows = r;
      this.tasks = (await this.$api.pathArchiveTasks().catch(() => [])) || [];
    },
    openTask (t) { this.taskRow = t; this.taskNote = ''; this.taskOpen = true; },
    async closeTask () {
      if (await this.callApi(() => this.$api.pathCloseArchiveTask(this.taskRow.id, this.taskNote.trim()), { success: _tr('Задачу закрито') })) { this.taskOpen = false; await this.load(); }
    },
    openIssue (row) {
      const due = new Date(Date.now() + 14 * 86400000).toISOString().slice(0, 10);
      this.issueRow = row; this.issue = { scope: 'EXTERNAL', recipientUnit: '', recipient: '', document: '', purpose: _tr('Консультація'), dueBack: due }; this.issueOpen = true;
    },
    async doIssue () {
      const r = await this.callApi(() => this.$api.pathIssue(this.issueRow.id, { ...this.issue, dueBack: this.issue.dueBack || null }), { success: _tr('{0} {1} видано: {2}', [this.issueRow.kind === 'CYTO' ? _tr('Препарат') : _tr('Блок'), this.issueRow.code, this.issue.recipient.trim()]) });
      if (r) {
        this.issueOpen = false;
        this.$q.notify({ type: 'info', message: _tr('Акт видачі № {0}', [r.actNo]), timeout: 12000, actions: [{ label: _tr('Друкувати акт'), color: 'white', handler: () => window.open(this.$api.pathIssueActUrl(r.issueId), '_blank') }, { icon: 'close', color: 'white' }] });
        await this.load();
      }
    },
    openPlace (row) { this.placeRow = row; this.place = { roomId: row.roomId || null, location: row.storageLocation || '' }; this.placeOpen = true; },
    async doPlace () {
      if (!this.canPlace) return;
      if (await this.callApi(() => this.$api.pathSetStorage(this.placeRow.id, this.place), { success: _tr('Місце зберігання збережено') })) { this.placeOpen = false; await this.load(); }
    },
    async ret (row) {
      const what = row.kind === 'CYTO' ? _tr('препарат') : _tr('блок');
      const ok = await new Promise(resolve => this.$q.dialog({
        title: _tr('Прийняти назад?'), message: _tr('Повернути {0} {1} ({2}) в архів? Видачу буде закрито.', [what, row.code, row.caseNo]),
        cancel: { label: _tr('Скасувати'), flat: true }, ok: { label: _tr('Прийняти назад'), color: 'positive' }, persistent: true
      }).onOk(() => resolve(true)).onCancel(() => resolve(false)).onDismiss(() => resolve(false)));
      if (!ok) return;
      if (await this.callApi(() => this.$api.pathReturn(row.id), { success: _tr('{0} {1} повернено в архів', [what.charAt(0).toUpperCase() + what.slice(1), row.code]) })) await this.load();
    }
  }
};
</script>

<style scoped>
.status-cell { white-space: normal !important; min-width: 220px; max-width: 360px; }
.status-toggle { border: 1px solid #c5ccd6; }
.archive-table >>> th:last-child, .archive-table >>> td:last-child { white-space: nowrap; min-width: 210px; padding-right: 12px; position: sticky; right: 0; background: #fff; box-shadow: -4px 0 4px -4px rgba(0, 0, 0, 0.15); }
.archive-table >>> tr.bg-red-1 td:last-child { background: #ffebee; }
.q-btn.disabled { opacity: 0.45 !important; filter: grayscale(0.85); cursor: not-allowed; }
</style>
