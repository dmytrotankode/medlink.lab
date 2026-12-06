<template>
  <div class="order-card" data-testid="orderCard">
    <page-header
      :title="order ? $tr('Замовлення {0}', [order.orderNumber]) : $tr('Картка замовлення')"
      icon="fas fa-file-medical-alt"
      show-subtitle :subtitle="order ? $tr('створено {0}', [formatDateTime(order.orderDatetime)]) : ''"
      :breadcrumbs="[{ label: $tr('Замовлення'), to: { name: 'lab-orders' } }, { label: order ? order.orderNumber : '…' }]"
    >
      <template v-slot:title-after>
        <status-chip v-if="order" :value="order.status" type="order" icon data-testid="orderStatus" />
        <q-chip v-for="r in registrations" :key="r.id" dense outline color="primary" icon="menu_book" data-testid="orderRegNumber" :label="$tr('Реєстр. №') + ' ' + r.regNumber"><q-tooltip>{{ r.journalName }}</q-tooltip></q-chip>
        <cito-countdown v-if="order && order.isUrgentCito" :due-at="order.citoDueAt" :overdue="order.citoOverdue" />
      </template>
      <q-btn flat dense color="primary" icon="refresh" :loading="loading" @click="load"><q-tooltip>{{ $tr('Оновити') }}</q-tooltip></q-btn>
      <span data-guide-id="order-card-open-mis" v-if="misLink && misLink.enabled" class="inline-block">
        <q-btn outline dense color="primary" icon="open_in_new" :label="$tr('Відкрити в МІС')" :disable="!misLink.available" data-testid="orderOpenMis" @click="openInMis" />
        <q-tooltip v-if="!misLink.available">{{ misLink.reason || $tr('Немає даних для відкриття в МІС') }}</q-tooltip>
      </span>
      <duty-call-button v-if="order && canCallDuty" :order-id="order.id" :flat="false" :round="false" :dense="true" size="md" :label="$tr('Черговому')" testid="orderQuickCall" />
      <q-btn outline dense color="primary" icon="label" :label="$tr('Етикетки')" :disable="!order" @click="openLabels" />
      <q-btn unelevated dense color="primary" icon="print" :label="$tr('Друк етикетки')" :disable="!order" data-testid="printLabelsAgent" @click="printOrderLabels(order.id, { patientName, orderNumber: order.orderNumber })" />
      <q-btn-dropdown v-if="canReadResults" outline dense color="primary" icon="description" :label="$tr('Бланк: {0}', [variantLabel])" :disable="!order" data-testid="reportVariant">
        <q-list dense>
          <q-item v-for="v in reportVariants" :key="v.value" clickable v-close-popup :active="reportVariant === v.value" @click="reportVariant = v.value; openReport()">
            <q-item-section avatar><q-icon :name="v.icon" /></q-item-section>
            <q-item-section><q-item-label>{{ v.label }}</q-item-label><q-item-label caption>{{ v.caption }}</q-item-label></q-item-section>
          </q-item>
          <q-separator />
          <q-item v-for="l in reportLangs" :key="l.value" clickable v-close-popup :active="reportLang === l.value" :data-testid="'reportLang-' + l.value" @click="reportLang = l.value; openReport()">
            <q-item-section avatar><q-icon name="translate" /></q-item-section>
            <q-item-section><q-item-label>{{ $tr('Мова: {0}', [l.label]) }}</q-item-label></q-item-section>
          </q-item>
          <q-separator />
          <q-item v-if="order && order.hasConfidential && canReadConfidential" clickable v-close-popup data-testid="reportConfidential" @click="openReport(true)">
            <q-item-section avatar><q-icon name="lock_open" color="purple-9" /></q-item-section>
            <q-item-section><q-item-label>{{ $tr('Бланк з конфіденційними результатами') }}</q-item-label><q-item-label caption>{{ $tr('для видачі особисто; друк фіксується в журналі доступу') }}</q-item-label></q-item-section>
          </q-item>
          <q-item v-if="order && order.status === 'RELEASED'" clickable v-close-popup data-testid="reportArchive" @click="openArchive">
            <q-item-section avatar><q-icon name="inventory_2" /></q-item-section>
            <q-item-section><q-item-label>{{ $tr('Архів виданих бланків') }}</q-item-label><q-item-label caption>{{ $tr('версії, дублікати, перевірка хешу') }}</q-item-label></q-item-section>
          </q-item>
        </q-list>
      </q-btn-dropdown>
      <q-btn v-if="canReadResults" outline dense color="primary" icon="picture_as_pdf" label="PDF" :disable="!order" @click="$openApiFile($api.orderReportPdfUrl(order.id, reportVariant, reportLang))" />
      <q-btn outline dense color="primary" icon="assignment" :label="$tr('Направлення')" :disable="!order" @click="$openApiFile($api.orderReferralPdfUrl(order.id))" />
      <q-btn v-if="canReadResults && canEnterResults" outline dense color="deep-purple-6" icon="calculate" :label="$tr('Підрахунок формули')" :disable="!order" data-guide-id="order-card-counter" data-testid="orderCounterOpen" @click="counterOpen = true" />
      <q-btn-dropdown data-guide-id="order-card-more" outline dense color="grey-8" icon="more_horiz" :disable="!order">
        <q-list dense>
          <q-item clickable v-close-popup @click="$openApiFile($api.orderBarcodesPdfUrl(order.id))"><q-item-section avatar><q-icon name="qr_code" /></q-item-section><q-item-section>{{ $tr('Аркуш штрихкодів (PDF A4)') }}</q-item-section></q-item>
          <q-item clickable v-close-popup data-testid="orderReferralSheet" @click="printSheet"><q-item-section avatar><q-icon name="qr_code_2" /></q-item-section><q-item-section>{{ $tr('Лист направлення зі штрихкодами') }}</q-item-section></q-item>
          <q-item clickable v-close-popup @click="editOpen = true" data-testid="orderEdit"><q-item-section avatar><q-icon name="edit" /></q-item-section><q-item-section>{{ $tr('Редагувати замовлення') }}</q-item-section></q-item>
          <q-item v-if="canReroute && movableTests.length" clickable v-close-popup @click="openAnalyzerReroute(null)" data-testid="orderReroute"><q-item-section avatar><q-icon name="alt_route" color="purple-6" /></q-item-section><q-item-section>{{ $tr('Перенаправити на інший прилад') }}</q-item-section></q-item>
          <q-item v-if="canReadResults" clickable v-close-popup @click="goWorkstation"><q-item-section avatar><q-icon name="fas fa-microscope" /></q-item-section><q-item-section>{{ $tr('Відкрити на робочому столі') }}</q-item-section></q-item>
          <q-item v-if="canReadResults" clickable v-close-popup @click="goPortal" :disable="!order || !order.patientId"><q-item-section avatar><q-icon name="person" /></q-item-section><q-item-section>{{ $tr('Кабінет пацієнта') }}</q-item-section></q-item>
          <q-item data-guide-id="order-portal-link-copy" v-if="canIssuePortalLink" clickable v-close-popup @click="copyPortalLink" :disable="!order || !order.patientId" data-testid="orderPortalLink"><q-item-section avatar><q-icon name="link" /></q-item-section><q-item-section>{{ $tr('Скопіювати посилання на кабінет для пацієнта') }}</q-item-section></q-item>
          <q-separator />
          <q-item clickable v-close-popup class="text-negative" @click="deleteOpen = true" data-testid="orderDelete"><q-item-section avatar><q-icon name="delete" color="negative" /></q-item-section><q-item-section>{{ $tr('Видалити замовлення') }}</q-item-section></q-item>
        </q-list>
      </q-btn-dropdown>
    </page-header>

    <api-error-banner v-if="apiError && !apiOffline" :message="apiError" @retry="load" />

    <div v-if="order">
      <q-banner v-if="debt > 0 && order.status !== 'CANCELLED'" dense rounded class="bg-orange-2 text-deep-orange-10 q-mb-md" data-testid="orderDebtBanner" data-guide-id="order-debt-banner">
        <template v-slot:avatar><q-icon name="warning" color="deep-orange-7" /></template>
        <span v-if="order.releasedWithDebt"><b>{{ $tr('Результати видано з боргом: {0}.', [_f('money')(debt)]) }}</b> {{ $tr('Нагадайте пацієнту про оплату.') }}</span>
        <span v-else><b>{{ $tr('У пацієнта борг {0}.', [_f('money')(debt)]) }}</b> {{ $tr('Видача результатів не блокується — попередьте пацієнта й з\'ясуйте оплату.') }}</span>
      </q-banner>
      <!-- Пацієнт -->
      <div class="medlink-card q-pa-sm q-mb-md" style="border-left: 4px solid #4274A7">
        <div class="row items-center q-col-gutter-md">
          <div class="col-12 col-md-4">
            <div class="text-caption text-grey-7">{{ $tr('Пацієнт') }}</div>
            <div class="text-subtitle1 text-weight-bold">{{ patientName }}</div>
            <div v-if="patientLatin" class="text-caption text-grey-7" :title="$tr('Транслітерація (обчислюється сервером, лише читання)')"><q-icon name="translate" size="12px" /> {{ patientLatin }}</div>
            <div class="text-caption">{{ patientMeta }}</div>
          </div>
          <div class="col-6 col-md-2">
            <div class="text-caption text-grey-7">{{ $tr('Лікар') }}</div>
            <div>{{ employeeName(order.doctorId) }}</div>
          </div>
          <div class="col-6 col-md-2">
            <div class="text-caption text-grey-7">{{ $tr('Відділення') }}</div>
            <div>{{ departmentName(order.departmentId) }}</div>
          </div>
          <div class="col-6 col-md-2">
            <div class="text-caption text-grey-7">{{ $tr('Сума') }}</div>
            <div class="text-weight-bold">{{ order.totalPrice | money }}</div>
          </div>
          <div class="col-6 col-md-2">
            <div class="text-caption text-grey-7">{{ $tr('Направлення') }}</div>
            <div data-testid="orderReferral"><b>{{ order.referralTypeName || $tr('Самозвернення') }}</b> <span v-if="order.referralNumber" class="mono">№ {{ order.referralNumber }}</span></div>
            <div v-if="order.referralStatus || order.referrerOrganizationName" class="text-caption text-grey-7">{{ [order.referralStatus, order.referrerOrganizationName, order.referrerDoctorName].filter(Boolean).join(' · ') }}</div>
          </div>
          <div v-if="order.clinicalNotes" class="col-12 text-caption"><q-icon name="notes" /> {{ order.clinicalNotes }}</div>
        </div>
      </div>

      <!-- Бланки зовнішніх лабораторій -->
      <div v-if="canReadResults && attachments.length" class="medlink-card q-mb-md" data-testid="attachments">
        <div class="medlink-card__title"><span><q-icon name="attach_file" class="q-mr-xs" />{{ $tr('Бланки та файли ({0})', [attachments.length]) }}</span></div>
        <q-list dense separator>
          <q-item v-for="a in attachments" :key="a.id" clickable @click="$openApiFile($api.attachmentUrl(a.id))">
            <q-item-section avatar><q-icon name="picture_as_pdf" color="red-6" /></q-item-section>
            <q-item-section><q-item-label>{{ a.fileName }}</q-item-label><q-item-label caption>{{ a.performerName || $tr('Файл') }} · {{ formatDateTime(a.uploadedAt) }} · SHA-256 {{ a.sha256.slice(0, 12) }}…</q-item-label></q-item-section>
          </q-item>
        </q-list>
      </div>

      <order-items-panel v-if="order.items && order.items.length" :order="order" />
      <ehealth-submit-panel v-if="canSeeEhealth && (order.status === 'RELEASED' || (order.ehealthStatus && order.ehealthStatus !== 'NOT_SENT'))" :key="`eh-${order.id}-${order.status}`" :order-id="order.id" />

      <!-- Оплата -->
      <order-billing :order-id="order.id" @changed="refreshOrder" />
      <order-consents-panel :order-id="order.id" />

      <!-- Процес + дії -->
      <div class="medlink-card q-mb-md">
        <div class="medlink-card__title">
          <span data-guide-id="order-card-stepper"><q-icon name="route" class="q-mr-xs" />{{ $tr('Процес замовлення') }}</span>
          <span class="text-caption text-grey-6">{{ $tr('роль: {0}', [roleLabel]) }}</span>
        </div>
        <div class="q-pa-sm">
          <order-stepper :order="order" :audit="audit" />
          <q-separator class="q-my-sm" />
          <order-actions-bar :allowed="actions" :source="actionsSource" :status="order.status" :busy="acting" @action="onAction" />
        </div>
      </div>

      <q-tabs v-model="tab" dense align="left" class="text-grey-8 bg-white medlink-card" active-color="primary" indicator-color="primary" narrow-indicator>
        <q-tab name="samples" icon="science" :label="$tr('Проби ({0})', [samples.length])" data-testid="tab-samples" />
        <q-tab name="tests" icon="biotech" :label="$tr('Показники ({0})', [tests.length])" data-testid="tab-tests" />
        <q-tab name="journal" icon="book" :label="$tr('Журнал ({0})', [journalEntries.length])" data-testid="tab-journal" />
        <q-tab v-if="canReadAudit" name="process" icon="history" :label="$tr('Історія ({0})', [audit.length])" data-testid="tab-process" />
      </q-tabs>

      <q-tab-panels v-model="tab" animated class="bg-transparent q-mt-sm">
        <!-- Проби -->
        <q-tab-panel name="samples" class="q-pa-none">
          <div class="medlink-card">
            <q-table :data="samples" :columns="sampleColumns" row-key="id" dense flat hide-pagination :pagination="{ rowsPerPage: 0 }" :no-data-label="$tr('Проб немає')">
              <template v-slot:body-cell-barcode="props">
                <q-td :props="props">
                  <span class="mono text-weight-bold">{{ props.row.barcode }}</span>
                </q-td>
              </template>
              <template v-slot:body-cell-tube="props">
                <q-td :props="props">
                  <div class="row items-center no-wrap q-gutter-xs">
                    <div :style="{ background: tubeColor(props.row), width: '12px', height: '20px', borderRadius: '2px 2px 6px 6px', border: '1px solid #999' }" />
                    <span>{{ tubeName(props.row) }}</span>
                  </div>
                </q-td>
              </template>
              <template v-slot:body-cell-status="props">
                <q-td :props="props"><status-chip :value="props.row.status" type="sample" icon /></q-td>
              </template>
              <template v-slot:body-cell-quality="props">
                <q-td :props="props">
                  <q-badge data-guide-id="order-rcv-hemolysis" v-if="props.row.isHemolyzed" color="negative" :label="$tr('Гемоліз')" class="q-mr-xs" />
                  <q-badge v-if="props.row.isLipemic" color="warning" text-color="dark" :label="$tr('Ліпемія')" class="q-mr-xs" />
                  <q-badge v-if="props.row.isIcteric" color="warning" text-color="dark" :label="$tr('Іктер.')" class="q-mr-xs" />
                  <q-badge v-if="props.row.isClotted" color="negative" :label="$tr('Згусток')" class="q-mr-xs" />
                  <q-badge v-if="props.row.isInsufficientVolume" color="negative" :label="$tr('Мало')" class="q-mr-xs" />
                  <q-badge v-if="props.row.isColdChainViolated" color="light-blue-8" icon="ac_unit" :label="$tr('Холод. ланцюг')" class="q-mr-xs" data-testid="coldChainMark"><q-tooltip>{{ props.row.coldChainNote || $tr('Порушення холодового ланцюга') }}<template v-if="props.row.receiptTemperatureC != null"> {{ $tr('· прийом {0} °C', [props.row.receiptTemperatureC]) }}</template></q-tooltip></q-badge>
                  <span v-if="props.row.rejectReason" class="text-negative text-caption">{{ props.row.rejectReason }}</span>
                </q-td>
              </template>
              <template v-slot:body-cell-actions="props">
                <q-td data-guide-id="order-card-sample-more" :props="props" class="text-right no-wrap">
                  <q-btn flat dense round size="sm" icon="label" color="grey-8" @click="previewLabel(props.row)"><q-tooltip>{{ $tr('Етикетка (перегляд)') }}</q-tooltip></q-btn>
                  <q-btn flat dense round size="sm" icon="print" color="primary" @click="printSampleLabel(props.row.barcode, { patientName, orderNumber: order.orderNumber })"><q-tooltip>{{ $tr('Друк етикетки') }}</q-tooltip></q-btn>
                  <q-btn flat dense round size="sm" icon="colorize" color="teal-6" :disable="props.row.status !== 'PENDING'" @click="collectSample(props.row)"><q-tooltip>{{ $tr('Забір') }}</q-tooltip></q-btn>
                  <q-btn data-guide-id="order-card-sample-row-receive" flat dense round size="sm" icon="inbox" color="cyan-7" :disable="!['COLLECTED', 'IN_TRANSIT'].includes(props.row.status)" @click="receiveSamples([props.row])"><q-tooltip>{{ $tr('Прийняти') }}</q-tooltip></q-btn>
                  <q-btn data-guide-id="order-card-sample-row-reject" flat dense round size="sm" icon="block" color="negative" :disable="['REJECTED', 'DISPOSED'].includes(props.row.status)" @click="rejectSamples([props.row])"><q-tooltip>{{ $tr('Відхилити') }}</q-tooltip></q-btn>
                  <q-btn flat dense round size="sm" icon="biotech" color="teal-7" :to="{ name: 'lab-sample-processing', params: { barcode: props.row.barcode } }"><q-tooltip>{{ $tr('Обробка зразка (аліквоти, етапи)') }}</q-tooltip></q-btn>
                  <q-btn flat dense round size="sm" icon="edit" color="primary" @click="editSample(props.row)"><q-tooltip>{{ $tr('Картка проби') }}</q-tooltip></q-btn>
                  <q-btn flat dense round size="sm" icon="delete" color="grey-7" @click="askDeleteSample(props.row)"><q-tooltip>{{ $tr('Видалити пробу') }}</q-tooltip></q-btn>
                </q-td>
              </template>
            </q-table>
          </div>
        </q-tab-panel>

        <!-- Показники -->
        <q-tab-panel name="tests" class="q-pa-none">
          <div class="medlink-card">
            <div v-if="canReadResults" class="row items-center q-pa-sm q-gutter-sm">
              <q-btn dense outline color="green-8" icon="done_all" :label="$tr('Верифікувати всі з результатом')" :disable="!resultedIds.length" @click="verifyBatch" data-testid="verifyBatch" />
              <q-btn dense outline color="teal-7" icon="verified" :label="$tr('Автоверифікація')" :disable="!resultedIds.length" @click="autoverify" />
              <q-btn v-if="canEnterResults" dense unelevated color="primary" icon="keyboard" :label="$tr('Ввести результати')" :disable="!firstInlineTest" data-testid="enterAllInline" @click="startInline(firstInlineTest)">
                <q-tooltip>{{ firstInlineTest ? $tr('Введення по черзі в рядках: Enter — зберегти, Tab — зберегти й перейти до наступного показника') : $tr('Немає показників, що очікують результату') }}</q-tooltip>
              </q-btn>
              <q-space />
              <span class="text-caption text-grey-7">{{ $tr('Подвійний клік або ✎ — введення в рядку; Enter — зберегти; Tab — наступний; Esc — скасувати') }}</span>
            </div>
            <q-table :data="tests" :columns="visibleTestColumns" row-key="id" dense flat hide-pagination :pagination="{ rowsPerPage: 0 }" :no-data-label="$tr('Показників немає')">
              <template v-slot:body="props">
                <q-tr :props="props" :class="{ 'bg-red-1': isCritical(resultOf(props.row).flag) }" @dblclick="onTestDblClick(props.row)" :data-testid="`test-row-${props.row.testCode}`">
                  <q-td key="testName" :props="props"><span class="text-weight-bold">{{ props.row.testName || props.row.testCode }}</span><q-tooltip v-if="props.row.testName">{{ props.row.testCode }}</q-tooltip>
                    <q-badge v-if="props.row.isReflex" color="purple-5" label="reflex" class="q-ml-xs" /> <q-badge v-if="props.row.performerName" color="purple-5" :label="`→ ${props.row.performerName}`" data-testid="performerBadge"><q-tooltip>{{ $tr('Виконує зовнішня лабораторія (send-out)') }}</q-tooltip></q-badge></q-td>
                  <q-td key="sample" :props="props" class="mono">{{ sampleBarcode(props.row.sampleId) }}</q-td>
                  <q-td v-if="canReadResults" key="value" :props="props" class="text-right" @dblclick.stop="onTestDblClick(props.row)">
                    <inline-result-input
                      v-if="editingTestId === props.row.id"
                      :key="'inline-' + props.row.id"
                      :order-test-id="props.row.id"
                      :initial="inlineInitial(props.row)"
                      :dropdown="inlineKind(props.row) === 'DROPDOWN'"
                      :text="inlineKind(props.row) === 'TEXT'"
                      :options="inlineOptions(props.row)"
                      :unit="inlineUnit(props.row)"
                      :test-code="props.row.testCode"
                      @saved="onInlineSaved(props.row, $event)"
                      @cancel="editingTestId = null"
                    />
                    <template v-else>
                      <span :class="flagCss(resultOf(props.row).flag)" class="text-weight-bold">{{ valueOf(props.row) }}</span>
                      <span class="text-caption text-grey-7 q-ml-xs">{{ resultOf(props.row).unit | unit }}</span>
                      <corrected-badge v-if="resultOf(props.row).isCorrected" :instrument-value="resultOf(props.row).instrumentValue" />
                    </template>
                  </q-td>
                  <q-td v-if="canReadResults" key="reference" :props="props">{{ referenceDisplay(resultOf(props.row)) || '—' }}</q-td>
                  <q-td v-if="canReadResults" key="flag" :props="props" class="text-center"><flag-marker :flag="resultOf(props.row).flag || 'NONE'" /></q-td>
                  <q-td v-if="canReadResults" key="delta" :props="props" class="text-right" :class="resultOf(props.row).deltaAlert ? 'text-orange-9 text-weight-bold' : ''">{{ resultOf(props.row).deltaPercent | pct }}</q-td>
                  <q-td key="status" :props="props"><status-chip :value="props.row.status" type="test" /></q-td>
                  <q-td key="plannedReadyAt" :props="props" class="text-no-wrap" data-testid="plannedReadyAt">{{ props.row.plannedReadyAt ? formatDateTime(props.row.plannedReadyAt) : '—' }}</q-td>
                  <q-td v-if="canReadResults" key="actions" :props="props" class="text-right no-wrap">
                    <q-btn flat dense round size="sm" icon="edit_note" color="primary" data-testid="inlineEdit" @click="canInline(props.row) ? startInline(props.row) : editResult(props.row)"><q-tooltip>{{ $tr('Ввести / змінити результат у рядку') }}</q-tooltip></q-btn>
                    <q-btn flat dense round size="sm" icon="tune" color="primary" data-testid="editResultDialog" @click="editResult(props.row)"><q-tooltip>{{ $tr('Розширене введення (коментар, розведення, одиниці)') }}</q-tooltip></q-btn>
                    <q-btn flat dense round size="sm" icon="how_to_reg" color="green-8" :disable="!['RESULTED', 'NEEDS_REVIEW'].includes(props.row.status)" @click="verifyResult(props.row)"><q-tooltip>{{ $tr('Верифікувати') }}</q-tooltip></q-btn>
                    <q-btn v-if="canReroute && ['PENDING', 'RERUN'].includes(props.row.status)" flat dense round size="sm" icon="alt_route" color="purple-6" data-testid="rerouteTest" @click="openAnalyzerReroute(props.row)"><q-tooltip>{{ $tr('Перенаправити на інший прилад') }}</q-tooltip></q-btn>
                    <q-btn v-if="canChangeAnalyzerInWork(props.row)" flat dense round size="sm" icon="swap_horiz" color="purple-6" data-testid="changeAnalyzerTest" @click="openChangeAnalyzer(props.row)"><q-tooltip>{{ $tr('Змінити прилад (показник у роботі, без результату)') }}</q-tooltip></q-btn>
                    <q-btn flat dense round size="sm" icon="replay" color="purple-6" @click="rerun(props.row)"><q-tooltip>{{ $tr('Повтор (rerun)') }}</q-tooltip></q-btn>
                    <q-btn flat dense round size="sm" icon="block" color="negative" @click="rejectResult(props.row)"><q-tooltip>{{ $tr('Відхилити результат') }}</q-tooltip></q-btn>
                    <q-btn flat dense round size="sm" icon="history" color="grey-8" @click="showHistory(props.row)"><q-tooltip>{{ $tr('Історія версій') }}</q-tooltip></q-btn>
                    <q-btn flat dense round size="sm" icon="delete" color="grey-7" @click="askDeleteResult(props.row)"><q-tooltip>{{ $tr('Видалити результат') }}</q-tooltip></q-btn>
                  </q-td>
                </q-tr>
              </template>
            </q-table>
          </div>
        </q-tab-panel>

        <!-- Журнальні записи по підрозділах -->
        <q-tab-panel name="journal" class="q-pa-none">
          <div class="medlink-card">
            <q-table :data="journalEntries" :columns="journalColumns" row-key="id" dense flat hide-pagination :pagination="{ rowsPerPage: 0 }" :no-data-label="$tr('Журнальних записів немає (ендпоінт /orders/{id}/journal-entries)')" data-testid="journalEntries">
              <template v-slot:body-cell-journalNumber="props"><q-td :props="props"><b class="mono">{{ props.row.journalNumber }}</b></q-td></template>
              <template v-slot:body-cell-registeredAt="props"><q-td :props="props">{{ props.row.registeredAt || props.row.createdOn || props.row.at | datetime }}</q-td></template>
              <template v-slot:body-cell-section="props"><q-td :props="props"><router-link :to="{ name: 'lab-section-journal', query: { sectionId: props.row.sectionId } }" class="text-primary">{{ props.row.sectionName || props.row.sectionCode || props.row.sectionId }}</router-link></q-td></template>
              <template v-slot:body-cell-tests="props"><q-td :props="props" class="text-caption">{{ (props.row.tests || props.row.testCodes || []).map(t => t.testName || orderTestName(t.testCode || t)).join(', ') }}</q-td></template>
              <template v-slot:body-cell-status="props"><q-td :props="props"><status-chip :value="props.row.status" type="test" /></q-td></template>
            </q-table>
          </div>
        </q-tab-panel>

        <!-- Історія -->
        <q-tab-panel name="process" class="q-pa-none">
          <div class="medlink-card q-pa-sm">
            <audit-timeline :events="audit" :loading="auditLoading" />
          </div>
        </q-tab-panel>
      </q-tab-panels>
    </div>
    <div v-else-if="loading" class="text-center q-pa-xl"><q-spinner color="primary" size="40px" /></div>
    <empty-state v-else :title="$tr('Замовлення не знайдено')" icon="search_off" />

    <!-- Діалоги -->
    <labels-dialog v-model="labelsOpen" :labels="labels" :loading="labelsLoading" :order-id="order ? order.id : null" />
    <q-dialog v-model="archiveOpen">
      <q-card style="width: 760px; max-width: 96vw" data-testid="archiveDialog">
        <q-card-section class="row items-center bg-blue-grey-7 text-white q-py-sm">
          <div class="text-subtitle1">{{ $tr('Архів виданих бланків {0}', [order && order.orderNumber]) }}</div><q-space /><q-btn flat round dense icon="close" v-close-popup />
        </q-card-section>
        <q-card-section>
          <q-table :data="archiveRows" :columns="archiveColumns" row-key="id" dense flat hide-pagination :pagination="{ rowsPerPage: 0 }" :loading="archiveLoading" :no-data-label="$tr('Копій ще немає')">
            <template v-slot:body-cell-kind="props"><q-td :props="props"><q-badge :color="props.row.kind === 'AMENDED' ? 'orange-8' : 'positive'" :label="props.row.kind === 'AMENDED' ? $tr('Виправлений') : $tr('Перша видача')" /></q-td></template>
            <template v-slot:body-cell-issuedAt="props"><q-td :props="props">{{ formatDateTime(props.row.issuedAt) }}</q-td></template>
            <template v-slot:body-cell-hash="props"><q-td :props="props"><span class="text-caption">{{ String(props.row.contentHash).slice(0, 12) }}…</span></q-td></template>
            <template v-slot:body-cell-actions="props">
              <q-td :props="props" class="text-right no-wrap">
                <q-btn data-guide-id="reports-pdf" v-if="props.row.hasPdf" flat dense size="sm" icon="picture_as_pdf" label="PDF" @click="$openApiFile($api.reportArchivePdfUrl(order.id, props.row.versionNo))" />
                <q-btn flat dense size="sm" icon="content_copy" :label="$tr('Дублікат')" @click="$openApiFile($api.reportDuplicateUrl(order.id, props.row.versionNo))" />
              </q-td>
            </template>
          </q-table>
        </q-card-section>
      </q-card>
    </q-dialog>
    <html-preview-dialog v-model="reportOpen" :title="order ? $tr('Бланк результатів {0} — {1}', [order.orderNumber, variantLabel]) : $tr('Бланк')" :html="reportHtml" :url="order ? $api.orderReportUrl(order.id, reportVariant, reportLang) : ''" :pdf-url="order ? $api.orderReportPdfUrl(order.id, reportVariant, reportLang) : ''" :loading="reportLoading" :error="reportError" @retry="openReport" />
    <collect-sample-dialog v-model="collectOpen" :sample="activeSample" :patient-name="patientName" @collected="load" />
    <receive-sample-dialog v-model="receiveOpen" :samples="dialogSamples" @received="load" />
    <reject-sample-dialog v-model="rejectOpen" :samples="dialogSamples" @rejected="load" />
    <sample-edit-dialog v-model="sampleEditOpen" :sample="activeSample || {}" @saved="load" />
    <result-editor-dialog v-model="resultOpen" :row="activeRow" @saved="load" />
    <differential-counter-dialog v-if="order" v-model="counterOpen" :order-id="order.id" :order-number="order.orderNumber" @saved="load" />
    <verify-result-dialog v-model="verifyOpen" :row="activeRow" @verified="load" />
    <rerun-dialog v-model="rerunOpen" :row="activeRow" @done="afterRerun" @failed="notifyError" />
    <edit-order-dialog v-model="editOpen" :order="order || {}" @saved="load" />
    <confirm-dialog v-model="cancelOpen" :title="$tr('Скасувати замовлення')" :message="$tr('Замовлення {0} буде скасовано. Вкажіть причину.', [order && order.orderNumber])" :ok-label="$tr('Скасувати замовлення')" color="grey-8" icon="cancel" with-reason reason-required :reason-options="cancelReasonNames" @confirm="doCancel" />
    <confirm-dialog v-model="deleteOpen" :title="$tr('Видалити замовлення')" :message="$tr('Замовлення буде видалено (soft delete з аудитом). Дію неможливо скасувати через UI.')" :ok-label="$tr('Видалити')" color="negative" icon="delete_forever" @confirm="doDelete" />
    <confirm-dialog v-model="deleteSampleOpen" :title="$tr('Видалити пробу')" :message="$tr('Пробу {0} буде видалено.', [activeSample && activeSample.barcode])" :ok-label="$tr('Видалити')" color="negative" icon="delete" @confirm="doDeleteSample" />
    <confirm-dialog v-model="rejectResultOpen" :title="$tr('Відхилити результат')" :message="$tr('Результат {0} буде відхилено.', [activeRow.testName || activeRow.testCode])" :ok-label="$tr('Відхилити')" color="negative" icon="block" with-reason reason-required :reason-options="rejectionReasonNames" @confirm="doRejectResult" />
    <confirm-dialog v-model="releaseOpen" :title="$tr('Видати результати')" :message="$tr('Усі показники мають бути верифіковані (вручну або автоматично). Пацієнт отримає сповіщення, бланк отримає QR верифікації.')" :ok-label="$tr('Видати')" color="positive" icon="verified" @confirm="doRelease">
      <q-banner v-if="debt > 0" dense rounded class="bg-orange-2 text-deep-orange-10 q-mt-sm" data-testid="releaseDebtWarning">
        <template v-slot:avatar><q-icon name="warning" color="deep-orange-7" /></template>
        {{ $tr('У пацієнта борг {0}. Видача не блокується, але пацієнта слід попередити.', [_f('money')(debt)]) }}
      </q-banner>
    </confirm-dialog>

    <q-dialog v-model="arOpen">
      <q-card style="width: 480px; max-width: 96vw" data-testid="rerouteDialog">
        <q-card-section class="row items-center bg-purple-6 text-white q-py-sm">
          <div class="text-subtitle1">{{ $tr('Перенаправити на інший прилад') }}</div><q-space /><q-btn flat round dense icon="close" v-close-popup />
        </q-card-section>
        <q-card-section class="q-gutter-sm">
          <div class="text-caption text-grey-7">{{ arTest ? $tr('Показник: {0}', [arTest.testName || arTest.testCode]) : $tr('Усі показники направлення, що чекають на виконання') }}</div>
          <q-select v-model="arAnalyzerId" outlined dense emit-value map-options :options="arOptions" :label="$tr('Прилад *')" :loading="arLoading" data-testid="rerouteAnalyzer" />
          <q-input data-guide-id="order-cancel-reason" v-model="arReason" outlined dense autogrow :label="$tr('Причина *')" data-testid="rerouteReason" />
        </q-card-section>
        <q-card-actions align="right">
          <q-btn flat :label="$tr('Скасувати')" v-close-popup />
          <q-btn unelevated color="primary" :label="$tr('Перенаправити')" :loading="acting" :disable="!arAnalyzerId || !arReason.trim()" data-testid="rerouteSave" @click="doAnalyzerReroute" />
        </q-card-actions>
      </q-card>
    </q-dialog>

    <change-analyzer-dialog v-model="caOpen" :row="caRow" @done="load" />

    <q-dialog v-model="historyOpen">
      <q-card style="min-width: 640px; max-width: 96vw">
        <q-card-section class="row items-center bg-grey-8 text-white q-py-sm">
          <div class="text-subtitle1">{{ $tr('Історія версій результату {0}', [activeRow.testName || activeRow.testCode]) }}</div><q-space /><q-btn flat round dense icon="close" v-close-popup />
        </q-card-section>
        <q-card-section>
          <div v-if="activeRow.analysisStartedAt" class="text-body2 q-mb-sm" data-guide-id="analysis-start-line">{{ $tr('Початок аналітичного процесу:') }} <b>{{ activeRow.analysisStartedAt | datetime }}</b> <span class="text-grey-7">({{ activeRow.analysisStartSource === 'INSTRUMENT' ? $tr('за повідомленням приладу') : $tr('момент передачі завдання приладу') }})</span></div>
          <result-history-table :items="history" />
        </q-card-section>
      </q-card>
    </q-dialog>
  </div>
</template>

<script>
import { tr as _tr } from '@/i18n';
import { copyToClipboard } from 'quasar';
import OrderBilling from '../../../components/orders/OrderBilling.vue';
import OrderConsentsPanel from '../../../components/orders/OrderConsentsPanel.vue';
import OrderItemsPanel from '../../../components/orders/OrderItemsPanel.vue';
import EhealthSubmitPanel from '../../../components/orders/EhealthSubmitPanel.vue';
import apiMixin from '../../../mixins/apiMixin';
import LabelsDialog from '../../../components/common/LabelsDialog.vue';
import HtmlPreviewDialog from '../../../components/common/HtmlPreviewDialog.vue';
import OrderStepper from '../../../components/orders/OrderStepper.vue';
import OrderActionsBar from '../../../components/orders/OrderActionsBar.vue';
import AuditTimeline from '../../../components/orders/AuditTimeline.vue';
import CollectSampleDialog from '../../../components/samples/CollectSampleDialog.vue';
import ReceiveSampleDialog from '../../../components/samples/ReceiveSampleDialog.vue';
import CitoCountdown from '../../../components/cito/CitoCountdown.vue';
import RejectSampleDialog from '../../../components/samples/RejectSampleDialog.vue';
import SampleEditDialog from '../../../components/samples/SampleEditDialog.vue';
import ResultEditorDialog from '../../../components/results/ResultEditorDialog.vue';
import VerifyResultDialog from '../../../components/results/VerifyResultDialog.vue';
import DifferentialCounterDialog from '../../../components/results/DifferentialCounterDialog.vue';
import InlineResultInput from '../../../components/results/InlineResultInput.vue';
import EditOrderDialog from './EditOrderDialog.vue';
import labelPrintMixin from '../../../mixins/labelPrintMixin';
import reasonsMixin from '../../../mixins/reasonsMixin';
import { printReferralSheet } from '../../../services/printAgentService';
import { resolveActions, askReason } from '../../../utils/orderActions';
import { getOperationAccessLevel } from '../../../services/securityService';
import { allows, enterBlockReason, ENTER_OPERATION, EDIT_OPERATION, CALL_OPERATION } from '../../../utils/resultRules';
import DutyCallButton from '../../../components/results/DutyCallButton.vue';
import { isCritical, flagMeta } from '../../../utils/statuses';
import { verifyGroup } from '../../../services/resultReason';
import ResultHistoryTable from '../../../components/results/ResultHistoryTable.vue';
import CorrectedBadge from '../../../components/results/CorrectedBadge.vue';
import ChangeAnalyzerDialog from '../../../components/analyzers/ChangeAnalyzerDialog.vue';
import { formatDateTime, formatNumber, patientDisplay, genderLabel, ageFromBirthDate, referenceDisplay } from '../../../utils/format';

const ORDER_TABS = ['samples', 'tests', 'journal', 'process'];
const CLOSED_TEST = ['VERIFIED', 'AUTO_VERIFIED', 'REJECTED', 'CANCELLED'];

export default {
  name: 'OrderCard',
  mixins: [apiMixin, labelPrintMixin, reasonsMixin],
  components: { ResultHistoryTable, CorrectedBadge, ChangeAnalyzerDialog, DutyCallButton, LabelsDialog, HtmlPreviewDialog, OrderStepper, OrderActionsBar, AuditTimeline, CollectSampleDialog, ReceiveSampleDialog, RejectSampleDialog, SampleEditDialog, ResultEditorDialog, VerifyResultDialog, InlineResultInput, DifferentialCounterDialog, EditOrderDialog, OrderBilling, OrderConsentsPanel, OrderItemsPanel, EhealthSubmitPanel, CitoCountdown },
  props: { id: { type: String, required: true } },
  data () {
    return {
      order: null,
      counterOpen: false,
      editingTestId: null,
      misLink: null,
      attachments: [],
      transitions: null,
      reportLang: '',
      reportLangs: [{ value: '', label: _tr('за замовчуванням') }, { value: 'uk', label: _tr('українська') }, { value: 'en', label: _tr('англійська') }, { value: 'both', label: _tr('двомовна') }],
      archiveOpen: false, archiveLoading: false, archiveRows: [],
      archiveColumns: [
        { name: 'versionNo', label: _tr('Версія'), field: 'versionNo', align: 'left' },
        { name: 'kind', label: _tr('Тип'), field: 'kind', align: 'left' },
        { name: 'issuedAt', label: _tr('Видано'), field: 'issuedAt', align: 'left' },
        { name: 'issuedBy', label: _tr('Ким'), field: r => r.issuedBy || '—', align: 'left' },
        { name: 'amendReason', label: _tr('Причина виправлення'), field: r => r.amendReason || '—', align: 'left' },
        { name: 'hash', label: _tr('Хеш'), align: 'left' },
        { name: 'actions', label: '', align: 'right' }
      ],
      reportVariant: 'final',
      reportVariants: [
        { value: 'final', label: _tr('Остаточний'), caption: _tr('підписаний бланк із QR верифікації'), icon: 'verified' },
        { value: 'preliminary', label: _tr('Попередній'), caption: _tr('з водяним знаком «ПОПЕРЕДНІЙ»'), icon: 'hourglass_top' },
        { value: 'cito', label: 'CITO', caption: _tr('термінова форма'), icon: 'bolt' }
      ],
      audit: [],
      auditLoading: false,
      journalEntries: [], registrations: [],
      journalColumns: [
        { name: 'journalNumber', label: _tr('№ журналу'), field: 'journalNumber', align: 'left' },
        { name: 'dayNumber', label: _tr('№ за день'), field: r => r.dayNumber || r.daySeq || '—', align: 'center' },
        { name: 'section', label: _tr('Підрозділ'), align: 'left' },
        { name: 'registeredAt', label: _tr('Зареєстровано'), align: 'left' },
        { name: 'barcode', label: _tr('Проба'), field: 'barcode', align: 'left' },
        { name: 'tests', label: _tr('Дослідження'), align: 'left' },
        { name: 'status', label: _tr('Статус'), field: 'status', align: 'left' }
      ],
      tab: ORDER_TABS.includes(this.$route.query.tab) ? this.$route.query.tab : 'tests',
      acting: false,
      caOpen: false, caRow: null,
      arOpen: false, arTest: null, arAnalyzerId: null, arReason: '', arOptions: [], arLoading: false,
      labelsOpen: false, labels: [], labelsLoading: false,
      reportOpen: false, reportHtml: '', reportLoading: false, reportError: '',
      collectOpen: false, receiveOpen: false, rejectOpen: false, sampleEditOpen: false,
      resultOpen: false, verifyOpen: false, rerunOpen: false, editOpen: false, cancelOpen: false, deleteOpen: false,
      deleteSampleOpen: false, rejectResultOpen: false, releaseOpen: false,
      historyOpen: false, history: [],
      activeSample: null, activeRow: {}, dialogSamples: [],
      sampleColumns: [
        { name: 'barcode', label: _tr('Штрихкод'), field: 'barcode', align: 'left' },
        { name: 'tube', label: _tr('Пробірка'), align: 'left' },
        { name: 'biomaterial', label: _tr('Біоматеріал'), field: r => this.biomaterialName(r), align: 'left' },
        { name: 'status', label: _tr('Статус'), field: 'status', align: 'left' },
        { name: 'collectedAt', label: _tr('Забрано'), field: r => formatDateTime(r.collectedAt), align: 'left' },
        { name: 'receivedAt', label: _tr('Прийнято'), field: r => formatDateTime(r.receivedAt), align: 'left' },
        { name: 'quality', label: _tr('Якість'), align: 'left' },
        { name: 'actions', label: '', align: 'right' }
      ],
      testColumns: [
        { name: 'testName', label: _tr('Показник'), align: 'left' },
        { name: 'sample', label: _tr('Проба'), align: 'left' },
        { name: 'value', label: _tr('Результат'), align: 'right' },
        { name: 'reference', label: _tr('Норма'), align: 'left' },
        { name: 'flag', label: _tr('Прапорець'), align: 'center' },
        { name: 'delta', label: 'Δ%', align: 'right' },
        { name: 'status', label: _tr('Статус'), align: 'left' },
        { name: 'plannedReadyAt', label: _tr('Готовність (план)'), align: 'left' },
        { name: 'actions', label: '', align: 'right' }
      ]
    };
  },
  computed: {
    debt () { return this.order ? Number(this.order.patientDebt) || 0 : 0; },
    samples () { return (this.order && this.order.samples) || []; },
    tests () { return (this.order && this.order.tests) || []; },
    patientName () { return this.order ? (patientDisplay(this.order.patient) !== '—' ? patientDisplay(this.order.patient) : (this.order.patientName || '—')) : ''; },
    patientLatin () { const p = (this.order && this.order.patient) || {}; return [p.lastNameLatin, p.firstNameLatin].filter(Boolean).join(' '); },
    variantLabel () { return (this.reportVariants.find(v => v.value === this.reportVariant) || {}).label; },
    patientMeta () {
      const p = (this.order && this.order.patient) || {};
      const age = ageFromBirthDate(p.birthDate);
      return [p.birthDate ? `${formatDateTime(p.birthDate).slice(0, 10)}` : null, age !== null ? _tr('{0} р.', [age]) : null, genderLabel(p.gender) !== '—' ? genderLabel(p.gender) : null, p.phone, p.taxId ? _tr('ІПН {0}', [p.taxId]) : null].filter(Boolean).join(' · ');
    },
    actionsResolved () { return resolveActions(this.order, this.transitions); },
    actions () { return this.actionsResolved.actions; },
    actionsSource () { return this.actionsResolved.source; },
    roleLabel () { return this.$store.getters['context/currentRoleLabel'] || _tr('не визначено'); },
    resultedIds () { return this.tests.filter(t => ['RESULTED', 'NEEDS_REVIEW'].includes(t.status)).map(t => t.id); },
    currentEmployeeId () { return this.$store.state.context.employeeId; },
    canCallDuty () { return allows(this.$store.state.context.rights, CALL_OPERATION); },
    canReadResults () { return getOperationAccessLevel(this.$store.state.context.rights, 'ResultsRead') > 0; },
    /** FR-GAP-004: значення конфіденційних тестів і бланк із ними — право ConfidentialResultsRead */
    canReadConfidential () { return allows(this.$store.state.context.rights, 'ConfidentialResultsRead'); },
    /** Журнал аудиту (вкладка «Історія») — право ReportsRead; без нього запит не виконується */
    canReadAudit () { return allows(this.$store.state.context.rights, 'ReportsRead'); },
    canIssuePortalLink () { return getOperationAccessLevel(this.$store.state.context.rights, 'PortalLinkIssue') > 0; },
    canSeeEhealth () { return getOperationAccessLevel(this.$store.state.context.rights, 'EhealthRead') > 0; },
    canChangeAnalyzer () { return getOperationAccessLevel(this.$store.state.context.rights, 'OrderTestReroute') > 0; },
    canReroute () { return getOperationAccessLevel(this.$store.state.context.rights, 'OrderReroute') > 0; },
    canEnterResults () { return allows(this.$store.state.context.rights, ENTER_OPERATION) || allows(this.$store.state.context.rights, EDIT_OPERATION); },
    /** Перший показник без результату, який можна ввести в рядку (кнопка «Ввести результати») */
    firstInlineTest () { return this.tests.find(t => this.canInline(t) && !this.hasResult(t)) || null; },
    movableTests () { return this.tests.filter(t => ['PENDING', 'RERUN'].includes(t.status) && !t.performerId); },
    visibleTestColumns () { return this.canReadResults ? this.testColumns : this.testColumns.filter(c => !['value', 'reference', 'flag', 'delta', 'actions'].includes(c.name)); }
  },
  watch: {
    currentEmployeeId () { this.loadTransitions(); },
    '$store.state.context.clinic' () { this.loadMisLink(); }
  },
  created () {
    if (this.tab === 'process' && !this.canReadAudit) this.tab = 'tests';
    this.$store.dispatch('dictionaries/loadMany', ['tube-types', 'biomaterials', 'employees', 'departments', 'tests']);
    this.load().then(() => {
      if (this.$route.query.labels) this.openLabels();
    });
  },
  methods: {
    formatDateTime, isCritical, referenceDisplay,
    orderTestName (code) { const t = (this.tests || []).find(x => x.testCode === code); return (t && t.testName) || this.$store.getters['dictionaries/testName'](code); },
    flagCss (flag) { return flagMeta(flag || 'NONE').css; },
    async load () {
      const res = await this.callApi(() => this.$api.getOrder(this.id));
      if (res) this.order = res;
      this.loadMisLink();
      this.loadTransitions();
      this.loadAudit();
      this.loadJournal();
      this.loadAttachments();
    },
    /** Після оплати/знижки/зміни платника — свіжі суми замовлення (банер боргу) без перезавантаження вкладок */
    async refreshOrder () {
      try { const res = await this.$api.getOrder(this.id); if (res) this.order = res; } catch (e) { /* банер оновиться при наступному відкритті */ }
    },
    async loadMisLink () {
      this.misLink = null;
      const clinic = this.$store.state.context.clinic;
      if (!this.order || !clinic || !clinic.misOpenEnabled) return;
      try { this.misLink = await this.$api.orderMisLink(this.order.id); } catch (e) { this.misLink = null; }
    },
    openInMis () {
      const url = this.misLink && this.misLink.available ? this.misLink.url : null;
      if (!url || !/^https?:\/\//i.test(url)) return;
      window.open(url, '_blank', 'noopener,noreferrer');
    },
    async loadAttachments () {
      if (!this.order || !this.canReadResults) return;
      try { this.attachments = await this.$api.orderAttachments(this.order.id); } catch (e) { this.attachments = []; }
    },
    async loadJournal () {
      if (!this.order) return;
      try { this.journalEntries = this.asList(await this.$api.orderJournalEntries(this.order.id)); } catch (e) { this.journalEntries = []; }
      try { this.registrations = this.asList(await this.$api.orderRegistrations(this.order.id)); } catch (e) { this.registrations = []; }
    },
    async loadTransitions () {
      if (!this.order) return;
      try {
        this.transitions = await this.$api.orderTransitions(this.order.id);
      } catch (e) {
        this.transitions = null; // ендпоінт може бути відсутнім — fallback на allowedActions DTO / локальні правила
      }
    },
    async loadAudit () {
      if (!this.order || !this.canReadAudit) return;
      this.auditLoading = true;
      try {
        const res = await this.$api.audit({ entity: 'lab_order', entityId: this.order.id, pageSize: 200 });
        this.audit = this.asList(res).sort((a, b) => new Date(b.at) - new Date(a.at));
      } catch (e) {
        this.audit = [];
      } finally {
        this.auditLoading = false;
      }
    },
    resultOf (t) { return t.result || t.lastResult || (t.results && t.results[0]) || {}; },
    valueOf (t) {
      const r = this.resultOf(t);
      if (t.resultMasked) return r.displayValue || _tr('конфіденційно');
      if (r.numericValue !== null && r.numericValue !== undefined) return formatNumber(r.numericValue);
      if (r.stringValue) return r.stringValue;
      if (r.value !== undefined && r.value !== null) return isNaN(Number(r.value)) ? r.value : formatNumber(r.value);
      return '—';
    },
    rowForTest (t) {
      const r = this.resultOf(t);
      return { ...r, analysisStartedAt: t.analysisStartedAt, analysisStartSource: t.analysisStartSource, orderTestId: t.id, testCode: t.testCode, testName: t.testName, status: t.status, patientName: this.patientName, barcode: this.sampleBarcode(t.sampleId), value: r.numericValue !== undefined && r.numericValue !== null ? r.numericValue : r.stringValue };
    },
    sampleBarcode (sampleId) {
      const s = this.samples.find(x => x.id === sampleId);
      return s ? s.barcode : '—';
    },
    tube (s) { return (s.tube && typeof s.tube === 'object') ? s.tube : this.$store.getters['dictionaries/byId']('tube-types', s.tubeTypeId); },
    tubeName (s) { const t = this.tube(s); return (t && t.name) || s.tubeName || '—'; },
    tubeColor (s) { const t = this.tube(s); return (t && t.colorCode) || '#bbb'; },
    biomaterialName (s) { const b = (s.biomaterial && typeof s.biomaterial === 'object') ? s.biomaterial : this.$store.getters['dictionaries/byId']('biomaterials', s.biomaterialTypeId); return (b && b.name) || s.biomaterialName || '—'; },
    employeeName (id) { const e = this.$store.getters['dictionaries/byId']('employees', id); return e ? (e.fullName || e.name) : (id ? String(id).slice(0, 8) : '—'); },
    departmentName (id) { const d = this.$store.getters['dictionaries/byId']('departments', id); return d ? d.name : (id || '—'); },

    // ----- дії процесу -----
    async onAction (code) {
      const pending = this.samples.filter(s => s.status === 'PENDING');
      switch (code) {
        case 'COLLECT':
          if (pending.length) this.collectSample(pending[0]);
          else this.$q.notify({ type: 'info', message: _tr('Немає проб у статусі PENDING') });
          break;
        case 'RECEIVE':
          this.receiveSamples(this.samples.filter(s => ['COLLECTED', 'IN_TRANSIT'].includes(s.status)));
          break;
        case 'ENTER_RESULT':
          this.goWorkstation();
          break;
        case 'VERIFY':
          this.verifyBatch();
          break;
        case 'REJECT':
          this.rejectSamples(this.samples.filter(s => !['REJECTED', 'DISPOSED'].includes(s.status)));
          break;
        case 'RERUN': {
          const t = this.tests.find(x => ['RESULTED', 'NEEDS_REVIEW', 'VERIFIED', 'AUTO_VERIFIED'].includes(x.status)) || this.tests[0];
          if (t) this.rerun(t);
          break;
        }
        case 'RELEASE':
          this.releaseOpen = true;
          break;
        case 'CANCEL':
          this.cancelOpen = true;
          break;
        case 'REOPEN': {
          const reason = await askReason(this.$q, _tr('Повернути замовлення в роботу?'), _tr('Причина повернення фіксується в журналі аудиту.'));
          if (!reason) break;
          await this.runAction(async () => {
            try { await this.$api.reopenOrder(this.order.id, reason); } catch (e) {
              if (e.apiStatus === 404 || e.apiStatus === 405) await this.$api.orderTransition(this.order.id, 'REOPEN', { reason });
              else throw e;
            }
          }, _tr('Замовлення повернуто в роботу'));
          break;
        }
        default:
          await this.runAction(() => this.$api.orderTransition(this.order.id, code), _tr('Дію {0} виконано', [code]));
      }
    },
    /** E1: показник уже передано на прилад (IN_ANALYSIS), результату ще немає — прилад можна змінити з причиною. */
    canChangeAnalyzerInWork (t) {
      if (!this.canChangeAnalyzer || t.status !== 'IN_ANALYSIS') return false;
      const r = this.resultOf(t);
      return (r.numericValue === null || r.numericValue === undefined) && !r.stringValue && (r.value === null || r.value === undefined || r.value === '');
    },
    openChangeAnalyzer (t) {
      this.caRow = { orderTestId: t.id, testName: t.testName, testCode: t.testCode, analyzerName: t.analyzerName || t.assignedAnalyzerName || null };
      this.caOpen = true;
    },
    async openAnalyzerReroute (t) {
      this.arTest = t; this.arAnalyzerId = null; this.arReason = ''; this.arOptions = []; this.arOpen = true; this.arLoading = true;
      try {
        const probe = t || this.movableTests[0];
        const res = await this.$api.analyzerCandidates(probe.id);
        this.arOptions = ((res && res.candidates) || []).filter(c => !c.current).map(c => ({ value: c.analyzerId, label: _tr('{0} · черга {1}{2}', [c.name, c.queue, c.available ? '' : (' ' + _tr('· недоступний:') + ' ') + c.reason]), disable: !c.available }));
      } catch (e) { this.notifyError(e); } finally { this.arLoading = false; }
    },
    async doAnalyzerReroute () {
      const ids = this.arTest ? [this.arTest.id] : null;
      await this.runAction(async () => {
        const res = await this.$api.rerouteOrder(this.order.id, this.arAnalyzerId, this.arReason.trim(), ids);
        const sk = (res && res.skipped) || [];
        if (sk.length) this.$q.notify({ type: 'warning', message: _tr('Перенаправлено: {0}; не перенесено: {1}', [(res.moved || []).length, sk.map(s => (s.testName || orderTestName(s.testCode)) + ' — ' + s.reason).join('; ')]), timeout: 7000 });
        else this.notifyOk(_tr('Перенаправлено на {0}: {1}', [res.analyzer, (res.moved || []).length]));
      });
      this.arOpen = false;
    },
    async runAction (fn, successMessage) {
      this.acting = true;
      try {
        await fn();
        if (successMessage) this.notifyOk(successMessage);
        await this.load();
      } catch (e) {
        this.notifyError(e);
      } finally {
        this.acting = false;
      }
    },
    collectSample (s) { this.activeSample = s; this.collectOpen = true; },
    receiveSamples (list) {
      if (!list.length) { this.$q.notify({ type: 'info', message: _tr('Немає проб для прийому') }); return; }
      this.dialogSamples = list; this.receiveOpen = true;
    },
    rejectSamples (list) {
      if (!list.length) { this.$q.notify({ type: 'info', message: _tr('Немає проб для відхилення') }); return; }
      this.dialogSamples = list; this.rejectOpen = true;
    },
    editSample (s) { this.activeSample = s; this.sampleEditOpen = true; },
    askDeleteSample (s) { this.activeSample = s; this.deleteSampleOpen = true; },
    doDeleteSample () { this.runAction(() => this.$api.deleteSample(this.activeSample.barcode), _tr('Пробу видалено')); },
    async previewLabel (s) {
      this.labelsOpen = true; this.labelsLoading = true; this.labels = [];
      try {
        const l = await this.$api.sampleLabel(s.barcode);
        this.labels = [{ patientName: this.patientName, orderNumber: this.order.orderNumber, ...l }];
      } catch (e) { this.notifyError(e); } finally { this.labelsLoading = false; }
    },
    async openLabels () {
      this.labelsOpen = true; this.labelsLoading = true; this.labels = [];
      try {
        const res = await this.$api.orderLabels(this.order.id);
        this.labels = this.asList(res).map(l => ({ patientName: this.patientName, orderNumber: this.order.orderNumber, ...l }));
      } catch (e) { this.notifyError(e); } finally { this.labelsLoading = false; }
    },
    async openArchive () {
      this.archiveOpen = true; this.archiveLoading = true;
      try { this.archiveRows = this.asList(await this.$api.reportArchive(this.order.id)); } catch (e) { this.notifyError(e); } finally { this.archiveLoading = false; }
    },
    async openReport (includeConfidential) {
      this.reportOpen = true; this.reportLoading = true; this.reportError = ''; this.reportHtml = '';
      try {
        this.reportHtml = includeConfidential === true
          ? await this.$api.orderReportHtmlConfidential(this.order.id, this.reportVariant, this.reportLang)
          : await this.$api.orderReportHtml(this.order.id, this.reportVariant, this.reportLang);
      } catch (e) { this.reportError = e.userMessage || _tr('Не вдалося отримати бланк'); } finally { this.reportLoading = false; }
    },
    editResult (t) { this.activeRow = this.rowForTest(t); this.resultOpen = true; },
    async verifyResult (t) {
      this.activeRow = this.rowForTest(t);
      // стан блокування ВКЯ аналізатора — з рядка робочого списку (у картці замовлення його немає)
      try {
        const row = await this.$api.getResult(t.id);
        if (row) this.activeRow = { ...this.activeRow, isLockedOut: !!row.isLockedOut };
      } catch (e) { /* діалог однаково відкриється; про блокування повідомить сервер */ }
      this.verifyOpen = true;
    },
    rejectResult (t) { this.activeRow = this.rowForTest(t); this.rejectResultOpen = true; },
    doRejectResult (reason) { this.runAction(() => this.$api.rejectResult(this.activeRow.orderTestId, reason), _tr('Результат відхилено')); },
    rerun (t) { if (this.rerunOpen) return; this.activeRow = this.rowForTest(t); this.rerunOpen = true; },
    afterRerun ({ row, factor }) { this.notifyOk(_tr('Показник {0} поставлено на повтор{1}', [row.testName || row.testCode, factor ? (' ' + _tr('з розведенням 1:')) + factor : ''])); this.load(); },
    askDeleteResult (t) { this.activeRow = this.rowForTest(t); this.doDeleteResult(); },
    doDeleteResult () { this.runAction(() => this.$api.deleteResult(this.activeRow.orderTestId), _tr('Результат видалено')); },
    async showHistory (t) {
      this.activeRow = this.rowForTest(t); this.historyOpen = true; this.history = [];
      try { this.history = this.asList(await this.$api.resultHistory(t.id)); } catch (e) { this.notifyError(e); }
    },
    async verifyBatch () {
      if (!this.resultedIds.length) return;
      await this.runAction(async () => {
        const items = this.tests.filter(t => this.resultedIds.includes(t.id)).map(t => ({ id: t.id, label: t.testName || t.testCode, value: this.valueOf(t), flag: this.resultOf(t).flag }));
        await verifyGroup(this.$api, items);
      });
    },
    async autoverify () {
      await this.runAction(async () => {
        const res = await this.$api.autoverify(this.resultedIds);
        const blocked = (res && res.blocked) || [];
        this.$q.notify({ type: blocked.length ? 'warning' : 'positive', message: _tr('Автоверифіковано: {0}; заблоковано: {1}', [(res && res.verified) || 0, blocked.length]) });
      });
    },
    doCancel (reason) { this.runAction(() => this.$api.cancelOrder(this.order.id, reason), _tr('Замовлення скасовано')); },
    doRelease () { this.runAction(() => this.$api.releaseOrder(this.order.id), _tr('Результати видано')); },
    async doDelete () {
      this.acting = true;
      try {
        await this.$api.deleteOrder(this.order.id);
        this.notifyOk(_tr('Замовлення видалено'));
        this.$router.push({ name: 'lab-orders' });
      } catch (e) { this.notifyError(e); } finally { this.acting = false; }
    },
    async printSheet () {
      try {
        const sheet = await this.$api.referralSheet(this.order.id);
        if (!printReferralSheet(sheet)) this.$q.notify({ type: 'warning', message: _tr('Дозвольте спливаючі вікна для друку') });
      } catch (e) { this.$q.notify({ type: 'negative', message: e.userMessage || _tr('Не вдалося сформувати лист направлення') }); }
    },
    goWorkstation () { this.$router.push({ name: 'lab-workstation', query: { orderId: this.order.id, orderNumber: this.order.orderNumber } }); },
    // ---- введення результатів у рядку вкладки «Показники»
    testDef (t) { return (this.$store.getters['dictionaries/items']('tests') || []).find(d => d.code === t.testCode) || null; },
    hasResult (t) { const r = this.resultOf(t); return (r.numericValue !== null && r.numericValue !== undefined) || !!r.stringValue || (r.value !== null && r.value !== undefined && r.value !== ''); },
    /** У рядку вводимо, якщо профіль має право введення/зміни, направлення прийняте, показник не розрахунковий і не закритий */
    canInline (t) {
      if (!this.canReadResults || !t || t.isCalculated || CLOSED_TEST.includes(t.status)) return false;
      return !enterBlockReason({ ...t, orderStatus: this.order && this.order.status, orderNumber: this.order && this.order.orderNumber }, this.$store.state.context.rights);
    },
    inlineKind (t) { const d = this.testDef(t); return t.resultType || (d && d.resultType) || 'NUMERIC'; },
    inlineOptions (t) { const d = this.testDef(t); return t.dropdownOptions || (d && d.dropdownOptions) || [_tr('Позитивний'), _tr('Негативний'), _tr('Сумнівний')]; },
    inlineUnit (t) { const d = this.testDef(t); return this.resultOf(t).unit || (d && (d.unit || d.unitName)) || ''; },
    inlineInitial (t) { const r = this.resultOf(t); return r.numericValue !== null && r.numericValue !== undefined ? r.numericValue : (r.stringValue || ''); },
    startInline (t) {
      if (!t) return;
      if (!this.canInline(t)) { this.editResult(t); return; }
      this.tab = 'tests';
      this.editingTestId = t.id;
    },
    onTestDblClick (t) {
      if (!this.canReadResults) return;
      if (this.canInline(t)) this.startInline(t);
      else this.editResult(t);
    },
    /** Після збереження — свіжий стан направлення (статуси, прапорці, рефлекси); Tab — наступний показник, що чекає введення */
    async onInlineSaved (t, { result, next }) {
      this.editingTestId = null;
      if (result && (result.flag === 'CRIT_LOW' || result.flag === 'CRIT_HIGH')) {
        this.$q.notify({ type: 'negative', icon: 'warning', message: _tr('КРИТИЧНЕ ЗНАЧЕННЯ: {0} — потрібен дзвінок лікарю', [t.testName || t.testCode]), timeout: 8000 });
      }
      await this.refreshOrder();
      if (!next) return;
      const list = this.tests;
      const idx = list.findIndex(x => x.id === t.id);
      const after = list.slice(idx + 1).concat(list.slice(0, Math.max(idx, 0)));
      const nxt = after.find(x => this.canInline(x) && !this.hasResult(x));
      if (nxt) this.startInline(nxt);
      else this.$q.notify({ type: 'positive', message: _tr('Усі показники направлення мають результат') });
    },
    /** Лише направлення (без журналу, вкладень і аудиту) — швидке оновлення між введеннями */
    async refreshOrder () {
      try { const res = await this.$api.getOrder(this.id); if (res) this.order = res; } catch (e) { this.notifyError(e); }
    },
    async copyPortalLink () {
      const link = await this.callApi(() => this.$api.portalLink(this.order.patientId), { silent: true, loading: false });
      if (!link) { this.$q.notify({ type: 'negative', message: _tr('Не вдалося отримати посилання') }); return; }
      await copyToClipboard(link.url).catch(() => null);
      this.$q.notify({ type: 'positive', message: _tr('Посилання на кабінет скопійовано (діє до {0})', [new Date(link.expiresAt).toLocaleDateString('uk-UA')]) });
    },
    goPortal () { this.$router.push({ name: 'portal-orders', params: { patientId: this.order.patientId } }); }
  }
};
</script>
