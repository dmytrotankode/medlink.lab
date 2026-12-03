<template>
  <div data-testid="pathologyCasePage">
    <page-header :title="pageTitle" icon="fas fa-folder-open" show-subtitle :subtitle="subtitle" :breadcrumbs="crumbs">
      <q-btn flat dense color="primary" icon="refresh" :label="$tr('Оновити')" :loading="loading" @click="load(true)" />
    </page-header>
    <api-error-banner v-if="apiError && !apiOffline" :message="apiError" :retryable="apiErrorRetryable" @retry="load" @dismiss="apiError = null" />

    <loading-block v-if="!c && loading" />
    <template v-if="c">
      <div class="medlink-card q-pa-sm q-mb-sm">
        <div class="row items-center q-col-gutter-sm">
          <div class="col-12 col-md">
            <div data-guide-id="pathcase-stages" class="stages row no-wrap" data-testid="caseStages">
              <div v-for="s in c.stages" :key="s.code" class="stage" :class="{ done: s.done, cur: s.current }">{{ s.label }}</div>
            </div>
          </div>
          <div class="col-auto text-right">
            <q-badge v-if="c.cito" color="negative" :label="$tr('Терміново')" class="q-mr-xs" />
            <q-badge data-guide-id="patharchive-status" v-if="c.overdue" color="negative" outline :label="$tr('Прострочено')" class="q-mr-xs" />
            <span v-if="signed" class="text-caption text-grey-7">{{ $tr('Підписано:') }} <b>{{ c.signedAt | datetime }}</b> {{ $tr('· вартість') }} <b>{{ c.price | money }}</b></span>
            <span v-else class="text-caption text-grey-7">{{ $tr('Строк:') }} <b :class="c.overdue ? 'text-negative' : ''">{{ c.slaDueAt | datetime }}</b> {{ $tr('· вартість') }} <b>{{ c.price | money }}</b></span>
          </div>
        </div>
        <div v-if="c.citoTimer" class="row items-center q-mt-sm cito-bar" :class="citoClass" data-testid="citoBar">
          <q-icon :name="c.citoTimer.notifiedAt ? 'check_circle' : 'timer'" size="22px" class="q-mr-sm" />
          <div class="col">
            <template v-if="c.citoTimer.notifiedAt">
              {{ $tr('Повідомлено в операційну') }} <b>{{ c.citoTimer.notifiedAt | datetime }}</b> {{ $tr('— через') }} <b>{{ $tr('{0} хв', [c.citoTimer.minutes]) }}</b> {{ $tr('від надходження (ціль {0} хв)', [c.citoTimer.targetMinutes]) }}<span v-if="citoLate" class="text-deep-orange-9"> {{ $tr('· із запізненням') }}</span>
            </template>
            <template v-else>
              <b>{{ $tr('{0} хв', [c.citoTimer.minutes]) }}</b> {{ $tr('від надходження (ціль {0} хв)', [c.citoTimer.targetMinutes]) }}
            </template>
          </div>
          <span>
            <q-btn unelevated :color="c.citoTimer.notifiedAt ? 'grey-7' : 'negative'" icon="phone_in_talk" :label="c.citoTimer.notifiedAt ? $tr('Повторити повідомлення') : $tr('Повідомити результат в операційну')"
                   :disable="!citoCanNotify" data-testid="citoNoticeBtn" @click="openCito" />
            <q-tooltip v-if="citoHint" max-width="380px" :content-style="{ whiteSpace: 'normal' }">{{ citoHint }}</q-tooltip>
          </span>
        </div>
      </div>

      <q-tabs v-model="tab" dense align="left" active-color="primary" indicator-color="primary" class="text-grey-8 q-mb-sm">
        <q-tab data-guide-id="pathcase-tab-ref" name="ref" icon="description" :label="$tr('Направлення')" />
        <q-tab data-guide-id="pathcase-tab-gross" v-if="!isCyto" name="gross" icon="content_cut" :label="$tr('Вирізка')" data-testid="grossTabBtn" />
        <q-tab v-else name="prep" icon="science" :label="$tr('Приготування')" data-testid="prepTab" />
        <q-tab data-guide-id="pathcase-tab-blocks" name="blocks" icon="view_module" :label="isCyto ? $tr('Скельця ({0})', [c.totals.slides]) : $tr('Блоки і скельця ({0}/{1})', [c.totals.blocks, c.totals.slides])" data-testid="blocksTabBtn" />
        <q-tab data-guide-id="pathcase-tab-report" name="report" icon="biotech" :label="$tr('Опис і висновок')" data-testid="reportTabBtn" />
        <q-tab data-guide-id="pathcase-tab-print" v-if="!isCyto" name="print" icon="print" :label="$tr('Друк 014/о')" data-testid="printTabBtn" />
        <q-tab data-guide-id="pathcase-tab-ext" v-if="extOn" name="ext" icon="view_in_ar" :label="$tr('Цифрові скельця й send-out')" data-testid="extTab" />
        <q-tab data-guide-id="pathcase-tab-events" name="events" icon="history" :label="$tr('Події')" data-testid="eventsTabBtn" />
      </q-tabs>

      <div v-show="tab === 'ref'" class="medlink-card q-pa-md" data-testid="refTab">
        <q-banner v-if="!isCyto && c.priorSignedCases && c.priorSignedCases.length" dense class="bg-amber-1 text-amber-10 q-mb-sm">
          {{ $tr('Направлення позначено «первинна», але в пацієнта вже є підписані справи: {0}. Перевірте вид біопсії.', [c.priorSignedCases.join(', ')]) }}
        </q-banner>
        <q-markup-table dense flat bordered wrap-cells class="kv">
          <tbody>
            <tr v-if="c.referral.form014 && c.referral.form014.facility"><td>{{ $tr('Заклад') }}</td><td>{{ c.referral.form014.facility }}</td></tr>
            <tr><td>{{ $tr('Пацієнт') }}</td><td>{{ c.patient.name }}, {{ c.patient.birthday | date }}</td></tr>
            <tr><td>{{ $tr('Направник') }}</td><td>{{ c.department }} · {{ c.referral.referringDoctor }}<span v-if="c.referral.medicalCardNo"> {{ $tr('· карта {0}', [c.referral.medicalCardNo]) }}</span></td></tr>
            <tr v-if="!isCyto"><td>{{ $tr('Біопсія') }}</td><td>{{ c.referral.biopsyKindLabel }}
              <router-link v-if="c.primaryCaseId" :to="{ name: 'lab-path-case', params: { id: c.primaryCaseId } }"> {{ $tr('· первинна справа {0}', [c.referral.primaryCaseNo]) }}</router-link>
              <span v-else-if="c.referral.primaryCaseNo"> {{ $tr('· первинна справа {0}', [c.referral.primaryCaseNo]) }}</span></td></tr>
            <tr v-if="!isCyto"><td>{{ $tr('Операція / маніпуляція') }}</td><td>{{ c.referral.operationText || '—' }}</td></tr>
            <tr><td>{{ $tr('Маркування') }}</td><td>{{ c.referral.markingText || '—' }}</td></tr>
            <tr v-if="c.cyto"><td>{{ $tr('Вид матеріалу') }}</td><td>{{ c.cyto.materialLabel }}</td></tr>
            <tr v-if="c.referral.gyn"><td>{{ $tr('Гінекологічний анамнез') }}</td><td>
              <span v-if="c.referral.gyn.cycleDay">{{ $tr('день циклу {0}', [c.referral.gyn.cycleDay]) }}</span><span v-if="c.referral.gyn.lastMenstrualDate"> {{ $tr('· останні місячні {0}', [_f('date')(c.referral.gyn.lastMenstrualDate)]) }}</span>
              <span v-if="c.referral.gyn.menopauseState"> · {{ { NONE: 'менопаузи немає', PERI: 'перименопауза', POST: 'постменопауза', AMENORRHEA: 'аменорея' }[c.referral.gyn.menopauseState] }}</span></td></tr>
            <tr><td>{{ $tr('Клінічні дані') }}</td><td>{{ c.referral.clinicalData || '—' }}</td></tr>
            <tr><td>{{ $tr('Клінічний діагноз') }}</td><td>{{ c.referral.clinicalDiagnosis || '—' }}</td></tr>
            <tr v-if="c.ehealthReferral"><td>{{ $tr('Е-направлення ЄСОЗ') }}</td><td>{{ c.ehealthReferral }} · {{ c.ehealthStatus | status }}</td></tr>
            <tr><td>{{ $tr('Прийнято') }}</td><td>{{ c.receivedAt | datetime }}</td></tr>
          </tbody>
        </q-markup-table>
      </div>

      <div v-show="tab === 'gross'" class="medlink-card q-pa-md" data-testid="grossTab">
        <div class="row q-col-gutter-sm q-mb-sm">
          <div class="col-12 col-md-6">
            <q-select data-guide-id="pathcase-gross-template" v-model="gross.templateName" dense outlined emit-value map-options :options="templateOptions" :label="$tr('Шаблон макроопису (орган · вид матеріалу)')" :disable="grossLocked" @input="applyMacroTemplate" />
          </div>
          <div class="col-12 col-md-6 text-right text-caption text-grey-8 self-center">
            {{ $tr('Блоків') }} <b>{{ grossBlocks }}</b> {{ $tr('· шматочків') }} <b>{{ grossPieces }}</b> {{ $tr('· вартість вирізки') }} <b data-testid="grossPrice">{{ grossPrice | money }}</b>
            <div v-if="c.kind === 'CITO'">{{ $tr('надбавка за терміновість {0} + перший блок {1} + кожен наступний {2}', [_f('money')(prices.cito), _f('money')(prices.firstBlock), _f('money')(prices.nextBlock)]) }}</div>
            <div v-else>{{ $tr('перший блок {0} + кожен наступний {1}', [_f('money')(prices.firstBlock), _f('money')(prices.nextBlock)]) }}</div>
          </div>
        </div>
        <div class="row q-col-gutter-sm q-mb-sm">
          <div class="col-12 col-md-6"><q-select v-model="gross.pathologistId" dense outlined emit-value map-options :options="staffOptions('pathologists')" :label="$tr('Лікар-патолог *')" :disable="grossLocked" data-testid="grossPathologist" /></div>
          <div class="col-12 col-md-6"><q-select v-model="gross.assistantId" dense outlined emit-value map-options :options="staffOptions('assistants')" :label="$tr('Вирізку провів (асистент) *')" :disable="grossLocked" data-testid="grossAssistant" /></div>
        </div>
        <q-input data-guide-id="pathcase-gross-macro" v-model="gross.macro" dense outlined type="textarea" autogrow :label="$tr('Макроопис (п. 17) *')" :readonly="grossLocked" input-style="min-height: 6em" class="q-mb-sm" data-testid="grossMacro" />
        <q-banner v-if="macroOpen.length" dense class="bg-amber-1 text-amber-10 q-mb-md" data-testid="macroPlaceholders">
          <q-icon name="warning" /> {{ $tr('Заповніть заготовки у фігурних дужках: {0} — з ними вирізку завершити не можна.', [macroOpen.join(', ')]) }}
        </q-banner>
        <div v-for="o in gross.objects" :key="o.objectId" class="q-mb-sm">
          <div class="row items-center q-mb-xs">
            <b>{{ $tr('Об\'єкт №{0}', [o.mark]) }}</b>&nbsp;<span class="text-grey-7">{{ o.description }}</span>
            <q-space />
            <q-select data-guide-id="pathcase-gross-remainder" v-model="o.remainderState" dense outlined emit-value map-options :options="remainderOptions" :label="$tr('Залишок матеріалу')" style="min-width: 190px" class="q-mr-sm" :disable="grossLocked" />
            <q-input v-if="o.remainderState && o.remainderState !== 'NONE'" v-model="o.remainderNote" dense outlined :label="$tr('Де / примітка')" style="min-width: 180px" class="q-mr-sm" :readonly="grossLocked" />
            <q-btn v-if="grossEditable" flat dense size="sm" color="primary" icon="add" :label="$tr('Додати блок')" no-caps :disable="!canGross" :data-testid="`addBlock-${o.mark}`" @click="o.blocks.push({ pieces: 1, track: 'STANDARD', methods: ['HE'] })" />
          </div>
          <div class="row q-gutter-sm">
            <div data-guide-id="pathcase-gross-chip" v-for="(b, i) in o.blocks" :key="i" class="block-chip">
              <div class="text-weight-bold">{{ o.letter }}{{ i + 1 }}</div>
              <q-input data-guide-id="pathcase-gross-pieces" v-model.number="b.pieces" dense outlined type="number" min="1" style="width: 104px" :label="$tr('Шматочків')" :readonly="grossLocked" />
              <q-toggle data-guide-id="pathcase-gross-decalc" v-model="b.track" true-value="DECALC" false-value="STANDARD" dense :label="$tr('Декальцинація')" :disable="grossLocked" />
              <q-select data-guide-id="pathcase-gross-methods" v-model="b.methods" dense outlined multiple use-chips emit-value map-options :options="gross5Options" :label="$tr('Методики (до {0})', [maxMethods])" style="min-width: 190px; max-width: 260px"
                        :disable="grossLocked" :rules="[v => !v || v.length <= maxMethods || $tr('не більше {0}', [maxMethods])]" />
              <q-btn v-if="grossEditable" flat dense round size="xs" icon="close" :disable="!canGross" @click="o.blocks.splice(i, 1)"><q-tooltip>{{ $tr('Прибрати блок') }}</q-tooltip></q-btn>
            </div>
            <div v-if="!o.blocks.length" class="text-caption text-grey-6">{{ $tr('Блоків немає') }}</div>
          </div>
        </div>
        <div v-if="grossEditable" class="row q-gutter-sm justify-end items-center">
          <span v-if="!canGross" class="text-caption text-grey-7">{{ noRight($tr('Патоморфологія: Вирізка')) }}</span>
          <q-btn data-guide-id="pathcase-gross-save" flat color="primary" icon="save" :label="$tr('Зберегти')" :disable="!canGross" data-testid="saveGross" @click="saveGross(false)" />
          <span>
            <q-btn unelevated color="primary" icon="done_all" :label="$tr('Завершити вирізку')" data-testid="finishGross" :disable="!canFinishGross" @click="saveGross(true)" />
            <q-tooltip v-if="!canFinishGross" max-width="380px" :content-style="{ whiteSpace: 'normal' }">{{ !canGross ? noRight($tr('Патоморфологія: Вирізка')) : $tr('Бракує: {0}', [grossMissing.join(', ')]) }}</q-tooltip>
          </span>
        </div>
        <div v-else class="text-caption text-grey-7">{{ $tr('Вирізку завершено {0} — скельця створено за обраними методиками. Вкладка лише для перегляду. Патолог: {1}; вирізку провів: {2}.', [_f('datetime')(c.grossFinishedAt), c.pathologist && c.pathologist.name, c.assistant && c.assistant.name]) }}</div>
      </div>

      <div v-if="isCyto" v-show="tab === 'prep'" class="medlink-card q-pa-md" data-testid="prepPane">
        <div v-if="!c.cyto.prepared">
          <div class="text-caption text-grey-8 q-mb-sm">{{ $tr('Для кожного контейнера вкажіть скельця й методику (за замовчуванням Папаніколау). Вартість скельця — за довідником методик; разом') }} <b data-testid="prepSum">{{ prepSum | money }}</b>.</div>
          <div v-for="o in prep.objects" :key="o.objectId" class="q-mb-sm">
            <div class="row items-center q-mb-xs"><b>{{ $tr('Контейнер №{0}', [o.mark]) }}</b>&nbsp;<span class="text-grey-7">{{ o.description }}</span><q-space />
              <q-btn data-guide-id="pathcase-prep-add" flat dense size="sm" color="primary" icon="add" :label="$tr('Скельце')" :disable="o.slides.length >= 10 || !canPrepare" :data-testid="`prepAdd-${o.mark}`" @click="o.slides.push({ method: 'PAP' })" /></div>
            <div class="row q-gutter-sm">
              <div data-guide-id="pathcase-gross-chip" v-for="(s, i) in o.slides" :key="i" class="block-chip">
                <div class="text-weight-bold">{{ i + 1 }}</div>
                <q-select data-guide-id="pathcase-gross-methods" v-model="s.method" dense outlined emit-value map-options :options="cytoMethodOptions" style="min-width: 190px" :disable="!canPrepare" />
                <q-btn flat dense round size="xs" icon="close" :disable="!canPrepare" @click="o.slides.splice(i, 1)"><q-tooltip>{{ $tr('Прибрати скельце') }}</q-tooltip></q-btn>
              </div>
              <div v-if="!o.slides.length" class="text-caption text-grey-6">{{ $tr('Скелець немає') }}</div>
            </div>
          </div>
          <q-input data-guide-id="pathcase-prep-note" v-model="prep.note" dense outlined :label="$tr('Примітка до приготування')" class="q-mb-sm" :readonly="!canPrepare" data-testid="prepNote" />
          <div class="row justify-end items-center">
            <span>
              <q-btn unelevated color="primary" icon="done_all" :label="$tr('Приготувати препарати')" data-testid="prepareBtn" :disable="!prepTotal || !canPrepare" @click="prepare" />
              <q-tooltip v-if="!canPrepare">{{ noRight($tr('Цитологія: Приготувати препарати')) }}</q-tooltip>
            </span>
          </div>
        </div>
        <div v-else>
          <q-banner dense class="bg-green-1 text-green-10 q-mb-sm" data-testid="preparedBanner">{{ $tr('Препарати приготовано {0} — скельця: {1}. Далі — вкладка «Скельця» (фарбування, покриття скла).', [_f('datetime')(c.cyto.prepared), c.totals.slides]) }}</q-banner>
          <span v-if="!signed">
            <q-btn outline color="primary" icon="replay" :label="$tr('Повторне приготування')" data-testid="repeatPrepBtn" :disable="!canPrepareRepeat" @click="repeatPrep" />
            <q-tooltip v-if="!canPrepareRepeat">{{ noRight($tr('Цитологія: Повторне приготування')) }}</q-tooltip>
          </span>
        </div>
      </div>

      <pathology-ext-panel v-if="extOn" v-show="tab === 'ext'" :c="c" @changed="load" />

      <div data-guide-id="pathcase-blocks-tab" v-show="tab === 'blocks'" class="medlink-card q-pa-md" data-testid="blocksTab">
        <div class="row items-center q-gutter-sm q-mb-sm">
          <q-input data-guide-id="pathcase-blocks-scan" v-model="scan" dense outlined :placeholder="$tr('Скан касети або скельця')" style="width: 240px" :disable="!canScan" data-testid="blockScan" @keyup.enter="doScan">
            <template v-slot:prepend><q-icon name="qr_code_scanner" /></template>
          </q-input>
          <q-select data-guide-id="pathcase-blocks-performer" v-if="labStage" v-model="performerId" dense outlined emit-value map-options stack-label :options="staffOptions('assistants')" :label="$tr('Виконавець')" :placeholder="performerId ? '' : $tr('Ви (поточний користувач)')" style="width: 220px" :disable="!canAdvance" />
          <q-select data-guide-id="pathcase-blocks-device" v-if="labStage && extOn && devices.length" v-model="device" dense outlined clearable emit-value map-options :options="deviceOptions" :label="$tr('Пристрій')" style="width: 220px" :disable="!canAdvance" data-testid="deviceSelect" />
          <q-input data-guide-id="pathcase-blocks-count" v-if="c.stage === 'SECT'" v-model.number="sectCount" dense outlined type="number" min="1" :label="$tr('Зрізів')" style="width: 90px" :disable="!canAdvance" data-testid="sectCount" />
          <span v-if="labStage">
            <q-btn unelevated color="teal-7" icon="fact_check" :label="advanceLabel" data-testid="advanceAll" :disable="!canAdvance" @click="advance" />
            <q-tooltip v-if="!canAdvance">{{ noRight($tr('Патоморфологія: Етап обробки справи')) }}</q-tooltip>
          </span>
          <q-space />
          <span v-if="!isCyto">
            <q-btn data-guide-id="pathcase-blocks-additional" outline color="purple-6" icon="add_circle_outline" :label="$tr('Додаткові забарвлення / ІГХ')" data-testid="additionalBtn" :disable="!canAdditional || !canOrderAdditional" @click="openAdditional()" />
            <q-tooltip v-if="!canOrderAdditional">{{ noRight($tr('Патоморфологія: Додаткове фарбування або ІГХ')) }}</q-tooltip>
            <q-tooltip v-else-if="!canAdditional">{{ $tr('Дозамовлення стає доступним після завершення вирізки') }}</q-tooltip>
          </span>
        </div>
        <q-markup-table data-guide-id="pathcase-blocks-table" dense flat bordered>
          <thead><tr>
            <th class="text-left">{{ isCyto ? $tr('Препарат') : $tr('Блок') }}</th><th data-guide-id="pathcase-gross-pieces" v-if="!isCyto" class="text-left">{{ $tr('Шматочків') }}</th><th class="text-left">{{ isCyto ? $tr('Етап') : $tr('Етап касети') }}</th><th class="text-left">{{ $tr('Скельця') }}</th><th class="text-left">{{ $tr('Архів') }}</th>
          </tr></thead>
          <tbody>
            <template v-for="o in c.objects">
              <tr v-for="b in o.blocks" :key="b.id">
                <td><b>{{ b.code }}</b> <q-badge v-if="b.isExternal" outline color="indigo-6" :label="$tr('зовнішній')" /><div class="text-caption"><code>{{ b.barcode }}</code></div></td>
                <td v-if="!isCyto">{{ b.pieces || '—' }}</td>
                <td>
                  <template v-if="blockStageInfo(b).label">{{ blockStageInfo(b).label }}</template><template v-else>—</template>
                  <div v-if="blockStageInfo(b).next" class="text-caption text-grey-7">{{ blockStageInfo(b).next }}</div>
                  <div data-guide-id="pathcase-gross-decalc" v-if="b.track === 'DECALC'" class="text-caption text-deep-orange-8">{{ $tr('декальцинація') }}</div>
                </td>
                <td>
                  <div v-for="s in b.slides" :key="s.id" class="row items-center no-wrap q-mb-xs">
                    <q-badge :color="s.status === 'IHC_IN_WORK' ? 'purple-5' : s.status === 'READY' ? 'positive' : 'grey-6'" :label="s.code" class="q-mr-xs" />
                    <span class="text-caption">{{ s.stainMethod }}<span v-if="s.status === 'IHC_IN_WORK'"> {{ $tr('· ІГХ в роботі') }}</span><span v-if="s.orderedFrom && s.orderedFrom !== 'LAB'"> {{ $tr('· з {0}', [orderedFromLabel(s.orderedFrom)]) }}</span></span>
                    <q-btn v-if="s.wsiImageId" flat dense round size="sm" color="primary" icon="biotech" class="q-ml-xs" :to="{ name: 'lab-path-slide-viewer', params: { id: s.id } }" :data-testid="`slideView-${s.code}`"><q-tooltip>{{ $tr('Переглядач скелець') }}</q-tooltip></q-btn>
                    <q-btn v-if="s.status === 'IHC_IN_WORK'" flat dense no-caps size="sm" color="positive" icon="done" :label="$tr('Готове')" class="q-ml-sm" :disable="!canReady" :data-testid="`ready-${s.code}`" @click="slideReady(s)"><q-tooltip>{{ canReady ? $tr('Скельце забарвлено, результат готовий') : noRight($tr('Патоморфологія: Скельце ІГХ готове')) }}</q-tooltip></q-btn>
                    <span v-if="s.status === 'DISPOSED'" class="text-caption text-negative q-ml-xs">{{ $tr('· утилізовано: {0}', [s.disposeReason]) }}</span>
                    <q-icon v-else-if="s.coveredAt" name="layers" size="xs" color="teal-7" class="q-ml-xs"><q-tooltip>{{ $tr('Покрито покривним склом {0}', [_f('datetime')(s.coveredAt)]) }}</q-tooltip></q-icon>
                    <q-btn v-if="s.status === 'IN_WORK' && !s.isIhc && b.stage === 'STAIN' && !slideStained(s)" flat dense no-caps size="sm" color="primary" icon="brush" :label="$tr('Забарвлено')" class="q-ml-sm" :disable="!canReady" @click="slideReady(s)">
                      <q-tooltip>{{ canReady ? $tr('Нове скельце: після фарбування позначте його, потім покрийте склом') : noRight($tr('Патоморфологія: Скельце ІГХ готове')) }}</q-tooltip>
                    </q-btn>
                    <span v-if="s.status !== 'DISPOSED' && b.stage === 'STAIN' && !s.coveredAt" class="q-ml-sm">
                      <q-btn data-guide-id="pathcase-slide-cover" flat dense no-caps size="sm" color="teal-7" icon="layers" :label="$tr('Покрити')" :disable="!canScan || !slideStained(s)" :data-testid="`cover-${s.code}`" @click="coverSlide(s)" />
                      <q-tooltip>{{ !canScan ? noRight($tr('Патоморфологія: Етап обробки за штрихкодом')) : slideStained(s) ? $tr('Покрити покривним склом') : s.isIhc ? $tr('ІГХ ще в роботі: спершу натисніть «Готове», потім покрийте склом') : $tr('Спершу позначте скельце «Забарвлено», потім покрийте склом') }}</q-tooltip>
                    </span>
                    <span v-if="s.reagent" class="text-caption text-grey-8 q-ml-sm" :data-testid="`reagent-${s.code}`"><q-icon name="science" size="xs" /> {{ $tr('лот {0} · до {1}', [s.reagent.lot, _f('date')(s.reagent.expiry)]) }}</span>
                    <q-btn v-else-if="s.status !== 'DISPOSED' && !s.isExternal" data-guide-id="pathcase-slide-reagent" flat dense no-caps size="sm" color="deep-purple-6" icon="science" :label="$tr('Списати реагент')" class="q-ml-sm" :disable="!canReagent" :data-testid="`reagentBtn-${s.code}`" @click="writeOffReagent(s)">
                      <q-tooltip>{{ canReagent ? $tr('Списати антитіло або реагент зі складу: лот із найближчим строком придатності') : noRight($tr('Патоморфологія: Списати антитіло або реагент на скельце')) }}</q-tooltip>
                    </q-btn>
                    <q-btn v-if="s.status !== 'DISPOSED' && !s.isExternal" flat dense no-caps size="sm" color="negative" icon="delete_outline" :label="$tr('Утилізувати')" class="q-ml-md" :disable="!canDispose" :data-testid="`dispose-${s.code}`" @click="disposeSlide(s)">
                      <q-tooltip>{{ canDispose ? $tr('Утилізувати скельце з браком') : noRight($tr('Патоморфологія: Списати скельце')) }}</q-tooltip>
                    </q-btn>
                  </div>
                </td>
                <td class="text-caption">
                  <span v-if="b.status === 'ISSUED'" class="text-orange-9">{{ $tr('Видано: {0}', [b.issue && b.issue.recipient]) }}</span>
                  <span v-else>{{ b.storageLocation || (b.status === 'IN_WORK' ? $tr('у роботі') : '') }}</span>
                </td>
              </tr>
            </template>
          </tbody>
        </q-markup-table>
        <div v-if="isCyto" class="text-caption text-grey-7 q-mt-sm">{{ $tr('Скелець: {0} · методики: {1}', [c.totals.slides, c.totals.stains.join(', ') || '—']) }}</div>
        <div v-else class="text-caption text-grey-7 q-mt-sm">{{ $tr('Шматочків / блоків: {0} / {1} · методики: {2}', [c.totals.pieces, c.totals.blocks, c.totals.stains.join(', ') || '—']) }}</div>
      </div>

      <div v-show="tab === 'report'" class="medlink-card q-pa-md" data-testid="reportTab">
        <q-banner v-for="(r, i) in c.reflex" :key="i" dense class="bg-purple-1 text-purple-10 q-mb-sm" data-testid="reflexBanner">
          <q-icon name="auto_awesome" /> {{ $tr('Рекомендовано ІГХ-панель:') }} <b>{{ r.panel.join(', ') }}</b> — {{ r.why }}
          <template v-slot:action>
            <q-btn v-if="r.missing.length && canAdditional" flat color="purple-8" no-caps :label="$tr('Дозамовити панель')" :disable="!canOrderAdditional" data-testid="reflexOrder" @click="openAdditional(r.missing)">
              <q-tooltip>{{ canOrderAdditional ? $tr('Дозамовити: {0}', [r.missing.join(', ')]) : noRight($tr('Патоморфологія: Додаткове фарбування або ІГХ')) }}</q-tooltip>
            </q-btn>
            <span v-else-if="!r.missing.length" class="text-caption">{{ $tr('панель замовлено') }}</span>
          </template>
        </q-banner>
        <div v-if="isCyto" class="q-mb-md" data-testid="screeningCard">
          <div class="text-weight-bold q-mb-xs">{{ $tr('Оцінка скринінгу') }}</div>
          <q-banner v-if="c.cyto.screening" dense :class="c.cyto.screening.assessment === 'SUSPECT' ? 'bg-orange-1 text-orange-10' : 'bg-green-1 text-green-10'" data-testid="screeningMark">
            {{ c.cyto.screening.assessment === 'SUSPECT' ? $tr('Підозра') : $tr('Норма') }} · {{ c.cyto.screening.by }} · {{ c.cyto.screening.at | datetime }}<span v-if="c.cyto.screening.note"> — {{ c.cyto.screening.note }}</span>
          </q-banner>
          <div v-if="c.stage === 'MICRO'" class="row q-gutter-sm items-center q-mt-xs">
            <q-input data-guide-id="pathcase-screen-note" v-model="screenNote" dense outlined :placeholder="$tr('Примітка лаборанта')" style="min-width: 260px" :readonly="!canScreen" data-testid="screenNote" />
            <span v-if="!c.cyto.screening || c.cyto.screening.assessment !== 'NORMAL'">
              <q-btn unelevated color="positive" :label="c.cyto.screening ? $tr('Змінити на «Норма»') : $tr('Норма')" data-testid="screenNormal" :disable="!canScreen" @click="screen('NORMAL')" />
              <q-tooltip v-if="!canScreen">{{ noRight($tr('Цитологія: Скринінг')) }}</q-tooltip>
            </span>
            <span v-if="!c.cyto.screening || c.cyto.screening.assessment !== 'SUSPECT'">
              <q-btn unelevated color="orange-8" :label="c.cyto.screening ? $tr('Змінити на «Підозра»') : $tr('Підозра')" data-testid="screenSuspect" :disable="!canScreen" @click="screen('SUSPECT')" />
              <q-tooltip v-if="!canScreen">{{ noRight($tr('Цитологія: Скринінг')) }}</q-tooltip>
            </span>
          </div>
          <div v-else-if="!c.cyto.screening" class="text-caption text-grey-7">{{ $tr('Оцінка скринінгу стане доступною після фарбування.') }}</div>
        </div>
        <q-banner v-if="c.preliminary && !signed" dense class="bg-amber-1 text-amber-10 q-mb-sm" data-testid="preliminaryBanner">{{ $tr('Попередній висновок надіслано в МІС {0}: {1}', [_f('datetime')(c.preliminary.at), c.preliminary.conclusionText]) }}</q-banner>

        <div class="row q-col-gutter-sm">
          <div class="col-12 col-md-7">
            <q-select data-guide-id="pathcase-micro-template" v-model="microTemplate" dense outlined emit-value map-options :options="templateOptions" :label="$tr('Шаблон мікроопису')" :disable="signed || !canReportSave" class="q-mb-sm" @input="applyMicroTemplate" />
            <q-input v-model="rep.micro" dense outlined type="textarea" autogrow :label="isCyto ? $tr('Опис препарату *') : $tr('Мікроскопічний опис (п. 17) *')" :readonly="signed || !canReportSave" input-style="min-height: 9em" class="q-mb-sm" data-testid="microText" />
            <q-input v-model="rep.conclusionText" dense outlined type="textarea" autogrow :label="isCyto ? $tr('Цитологічний висновок *') : $tr('Патогістологічний висновок (п. 18) *')" :readonly="signed || !canReportSave" input-style="min-height: 9em" data-testid="conclusionText">
              <template v-slot:after><q-btn data-guide-id="pathcase-compose" v-if="!signed" flat dense color="primary" icon="merge_type" :label="$tr('Зібрати текст')" :loading="composing" :disable="!canReportSave" data-testid="composeBtn" @click="compose" /></template>
            </q-input>
            <q-banner v-if="reportOpen.length && !signed" dense class="bg-amber-1 text-amber-10 q-mt-sm" data-testid="reportPlaceholders">
              <q-icon name="warning" /> {{ $tr('У тексті лишились незаповнені заготовки: {0}. Заповніть їх — інакше підписати не вийде.', [reportOpen.join(', ')]) }}
            </q-banner>
          </div>
          <div class="col-12 col-md-5">
            <div v-if="isCyto" class="row q-col-gutter-xs" data-testid="cytoFields">
              <div class="col-12"><q-select v-model="rep.adequacy" dense outlined emit-value map-options :options="adequacyOptions" :label="$tr('Адекватність матеріалу *')" :readonly="signed || !canReportSave" menu-anchor="bottom left" menu-self="top left" data-testid="adequacy" /></div>
              <div class="col-12"><q-select v-model="rep.cytoCategory" dense outlined clearable emit-value map-options :options="categoryOptions" :label="$tr('Категорія висновку *')" :readonly="signed || !canReportSave" menu-anchor="bottom left" menu-self="top left" :popup-content-style="{ maxHeight: '260px' }" data-testid="cytoCategory" @focus="revealField">
                <template v-slot:option="sc"><q-item v-bind="sc.itemProps" v-on="sc.itemEvents"><q-item-section><q-item-label style="white-space: normal">{{ sc.opt.label }}</q-item-label></q-item-section></q-item></template>
              </q-select></div>
              <div class="col-12"><q-input data-guide-id="pathcase-cyto-reco" v-model="rep.recommendation" dense outlined type="textarea" autogrow :label="$tr('Рекомендації')" :readonly="signed || !canReportSave" /></div>
              <div class="col-12"><q-select data-guide-id="pathcase-icd10" v-model="rep.icd10" dense outlined clearable use-input fill-input hide-selected input-debounce="0" emit-value map-options :options="icd10Shown" :label="$tr('МКХ-10')" :hint="$tr('Оберіть зі списку або введіть код, наприклад N87.0')" :rules="icd10Rules" lazy-rules :readonly="signed || !canReportSave"
                            menu-anchor="bottom left" menu-self="top left" :popup-content-style="{ maxHeight: '220px' }" data-testid="icd10Cyto" @focus="revealField" @filter="icd10Filter" @new-value="icd10New" /></div>
            </div>
            <div v-else class="row q-col-gutter-xs">
              <div class="col-6"><q-select data-guide-id="pathcase-icd10" v-model="rep.icd10" dense outlined clearable use-input fill-input hide-selected input-debounce="0" emit-value map-options :options="icd10Shown" :label="$tr('МКХ-10')" :hint="$tr('Зі списку або код, наприклад C50.4')" :rules="icd10Rules" lazy-rules :readonly="signed || !canReportSave"
                            menu-anchor="bottom left" menu-self="top left" :popup-content-style="{ maxHeight: '220px' }" data-testid="icd10" @focus="revealField" @filter="icd10Filter" @new-value="icd10New" /></div>
              <div class="col-6"><q-select v-model="rep.grade" dense outlined clearable :options="['G1', 'G2', 'G3', 'GX']" :label="$tr('Ступінь диференціювання (G)')" :readonly="signed || !canReportSave" /></div>
              <div class="col-12">
                <q-select v-model="rep.icdoTopo" dense outlined clearable use-input fill-input hide-selected input-debounce="0" emit-value map-options :options="topoShown" :label="$tr('МКХ-О топографія *')" :placeholder="$tr('Код або назва')" :readonly="signed || !canReportSave"
                          menu-anchor="bottom left" menu-self="top left" :popup-content-style="{ maxHeight: '220px' }" data-testid="icdoTopo" @focus="revealField" @filter="(v, update) => update(() => { topoQuery = v; })">
                  <template v-slot:no-option><q-item><q-item-section class="text-grey">{{ $tr('Нічого не знайдено') }}</q-item-section></q-item></template>
                </q-select>
              </div>
              <div class="col-12">
                <q-select v-model="rep.icdoMorph" dense outlined clearable use-input fill-input hide-selected input-debounce="0" emit-value map-options :options="morphShown" :label="$tr('МКХ-О морфологія *')" :placeholder="$tr('Код або назва')" :readonly="signed || !canReportSave"
                          menu-anchor="bottom left" menu-self="top left" :popup-content-style="{ maxHeight: '220px' }" data-testid="icdoMorph" @focus="revealField" @filter="(v, update) => update(() => { morphQuery = v; })">
                  <template v-slot:no-option><q-item><q-item-section class="text-grey">{{ $tr('Нічого не знайдено') }}</q-item-section></q-item></template>
                </q-select>
              </div>
              <div class="col-6"><q-input data-guide-id="pathcase-pt" v-model="rep.pt" dense outlined :label="$tr('pT (первинна пухлина)')" :readonly="signed || !canReportSave" /></div>
              <div class="col-6"><q-input data-guide-id="pathcase-pn" v-model="rep.pn" dense outlined :label="$tr('pN (регіонарні лімфовузли)')" :readonly="signed || !canReportSave" /></div>
              <div class="col-6"><q-input data-guide-id="pathcase-ln-total" v-model.number="rep.lnTotal" dense outlined type="number" min="0" :label="$tr('Лімфовузлів досліджено')" :readonly="signed || !canReportSave" /></div>
              <div class="col-6"><q-input v-model.number="rep.lnPositive" dense outlined type="number" min="0" :label="$tr('Лімфовузлів уражено')" :readonly="signed || !canReportSave" /></div>
              <div class="col-6"><q-select data-guide-id="pathcase-margin" v-model="rep.marginClass" dense outlined clearable :options="['R0', 'R1', 'R2', 'RX']" :label="$tr('Клас R (край резекції)')" :readonly="signed || !canReportSave" /></div>
              <div class="col-6"><q-input v-model="rep.marginMm" dense outlined :label="$tr('Відстань до краю, мм')" :readonly="signed || !canReportSave" /></div>
              <div class="col-6"><q-select data-guide-id="pathcase-lvi" v-model="rep.lvi" dense outlined emit-value map-options clearable :options="yesNo" :label="$tr('Лімфоваскулярна інвазія (LVI)')" :readonly="signed || !canReportSave" /></div>
              <div class="col-6"><q-select v-model="rep.pni" dense outlined emit-value map-options clearable :options="yesNo" :label="$tr('Периневральна інвазія (PNI)')" :readonly="signed || !canReportSave" /></div>
            </div>
          </div>
        </div>

        <div v-if="rep.ihc.length" class="q-mt-md">
          <div data-guide-id="pathcase-ihc-table" class="text-weight-bold q-mb-xs">{{ $tr('Таблиця ІГХ') }}</div>
          <q-markup-table dense flat bordered data-testid="ihcTable">
            <thead><tr><th class="text-left">{{ $tr('Маркер') }}</th><th class="text-left">{{ $tr('Скельце') }}</th><th class="text-left">{{ $tr('Результат') }}</th><th class="text-left">{{ $tr('Оцінка (бал, % клітин)') }}</th></tr></thead>
            <tbody>
              <tr v-for="i in rep.ihc" :key="i.marker">
                <td><b>{{ i.marker }}</b></td>
                <td class="text-caption">{{ slideCode(i.slideId) }}</td>
                <td><q-select v-model="i.resultText" dense outlined clearable emit-value :options="ihcResultOptions(i)" :label="$tr('Результат')" style="min-width: 190px" :readonly="signed || !canReportSave" /></td>
                <td><q-input v-model="i.score" dense outlined :label="$tr('Бал / %')" :readonly="signed || !canReportSave" style="width: 130px" /></td>
              </tr>
            </tbody>
          </q-markup-table>
        </div>

        <div class="row q-gutter-sm justify-end items-center q-mt-md">
          <template v-if="!signed">
            <q-banner data-guide-id="pathcase-double-sign-banner" v-if="awaitingSecond" dense class="bg-amber-1 text-amber-10 col-12" data-testid="doubleSignBanner">
              {{ $tr('Подвійний підпис ({0}): перший підпис КЕП поставив', [c.doubleSign.reasonLabel]) }} <b>{{ c.doubleSign.firstSignedBy }}</b> {{ c.doubleSign.firstSignedAt | datetime }}.
              {{ awaitingMine ? $tr('Другий підпис має поставити інший патоморфолог.') : $tr('Потрібен ваш підпис як другого патоморфолога.') }}
            </q-banner>
            <span v-else-if="doubleSignHint" class="text-caption text-amber-10" data-testid="doubleSignHint">{{ doubleSignHint }}</span>
            <span v-if="!canReportSave" class="text-caption text-grey-7">{{ noRight($tr('Патоморфологія: Зберегти висновок')) }}</span>
            <q-btn data-guide-id="pathcase-gross-save" flat color="primary" icon="save" :label="$tr('Зберегти')" data-testid="saveReport" :disable="!canReportSave" @click="saveReport()" />
            <q-btn data-guide-id="pathcase-prelim-btn" outline color="amber-9" icon="schedule_send" :label="$tr('Попередній у МІС')" data-testid="prelimBtn" :disable="!canPrelim" @click="prelimOpen = true" />
            <span>
              <q-btn data-guide-id="pathcase-sign" unelevated color="primary" icon="draw" :label="signLabel" data-testid="signBtn" :disable="!canSign || awaitingMine" @click="sign" />
              <q-tooltip v-if="!canSign || awaitingMine" max-width="380px" :content-style="{ whiteSpace: 'normal' }">{{ awaitingMine ? $tr('Ви вже поставили перший підпис — потрібен інший патоморфолог') : !canSignRight ? noRight($tr('Патоморфологія: Підписати висновок')) : $tr('Бракує: {0}', [signMissing.join('; ')]) }}</q-tooltip>
            </span>
          </template>
          <template v-else>
            <span>
              <q-btn outline color="teal-7" icon="forward_to_inbox" :label="$tr('Надіслати на пошту')" data-testid="dispatchBtn" :disable="!canDispatch" @click="openDispatch" />
              <q-tooltip v-if="!canDispatch">{{ noRight($tr('Патоморфологія: Надіслати висновок')) }}</q-tooltip>
            </span>
            <span>
              <q-btn unelevated color="primary" icon="post_add" :label="$tr('Доповнення')" data-testid="addendumBtn" :disable="!canAddendum" @click="openAddendum" />
              <q-tooltip v-if="!canAddendum">{{ noRight($tr('Патоморфологія: Доповнення до висновку')) }}</q-tooltip>
            </span>
          </template>
        </div>

        <div v-if="c.versions.length" class="q-mt-md" data-testid="versions">
          <div data-guide-id="pathcase-versions" class="text-weight-bold q-mb-xs">{{ $tr('Версії висновку') }}</div>
          <q-list bordered separator dense>
            <q-item v-for="v in c.versions" :key="v.id">
              <q-item-section avatar><q-badge :color="v.kind === 'MAIN' ? 'primary' : 'teal-6'" :label="`v${v.version}`" /></q-item-section>
              <q-item-section>
                <q-item-label>{{ humanize(v.kindLabel) }}<span v-if="v.addendumType"> · {{ addendumLabel(v.addendumType) }}</span> <q-badge v-if="v.changesDiagnosis" color="negative" :label="$tr('змінює діагноз')" /></q-item-label>
                <q-item-label caption class="text-grey-9">{{ v.conclusionText }}</q-item-label>
                <q-item-label v-if="v.reason" caption>{{ $tr('Обґрунтування: {0}', [v.reason]) }}</q-item-label>
              </q-item-section>
              <q-item-section side class="text-caption">{{ v.signedByName }}<br>{{ $tr('{0} · КЕП', [_f('datetime')(v.signedAt)]) }}</q-item-section>
            </q-item>
          </q-list>
        </div>
      </div>

      <div v-show="tab === 'print'" class="medlink-card q-pa-md" data-testid="printTab">
        <div class="row items-center q-mb-sm">
          <q-toggle data-guide-id="pathcase-print-hl" v-model="highlight" :label="$tr('Підсвітити автозаповнення')" />
          <span v-if="highlight" class="text-caption text-grey-8 q-ml-sm"><span class="legend-hl" /> {{ $tr('жовтим підсвічено поля, заповнені автоматично (сторона 1 — з МІС, сторона 2 — з ЛІС)') }}</span>
          <q-space />
          <q-btn v-if="canLabels" data-guide-id="pathcase-labels" flat color="grey-8" icon="label" :label="$tr('Етикетки')" type="a" :href="$api.pathLabelsUrl(c.id, 'all')" target="_blank" data-testid="labelsBtn"><q-tooltip>{{ $tr('Друк етикеток контейнерів, касет і скелець') }}</q-tooltip></q-btn>
          <q-btn data-guide-id="pathcase-print-s1" flat color="primary" icon="picture_as_pdf" :label="$tr('Сторона 1')" type="a" :href="$api.pathForm014PdfUrl(c.id, '1')" target="_blank" data-testid="printSide1" />
          <q-btn data-guide-id="pathcase-print-s2" flat color="primary" icon="picture_as_pdf" :label="$tr('Сторона 2')" type="a" :href="$api.pathForm014PdfUrl(c.id, '2')" target="_blank" data-testid="printSide2" />
          <q-btn data-guide-id="pathcase-print-both" unelevated color="primary" icon="print" :label="$tr('Обидві сторони (PDF)')" type="a" :href="$api.pathForm014PdfUrl(c.id)" target="_blank" data-testid="printBoth" />
        </div>
        <div v-if="form" class="row q-col-gutter-md">
          <div v-for="side in [{ t: 'Сторона 1 — заклад, що направляє (дані МІС)', f: form.side1, src: 'МІС' }, { t: 'Сторона 2 — патологоанатомічне відділення (ЛІС)', f: form.side2, src: 'ЛІС' }]" :key="side.t" class="col-12 col-md-6">
            <div data-guide-id="pathcase-print-sheet" class="form-sheet" data-testid="formSheet">
              <div class="text-caption text-right">{{ $tr('Форма № 014/о · наказ МОЗ № 435 від 29.05.2013') }}</div>
              <div class="text-weight-bold text-center q-mb-sm">{{ side.t }}</div>
              <div v-for="(v, k) in side.f" :key="k" class="form-row">
                <div class="form-k">{{ k }}</div>
                <div class="form-v" :class="{ hl: highlight && v }" :title="highlight && v ? $tr('Джерело: {0}', [sourceOf(k, side.src)]) : ''">{{ v || ' ' }}<div v-if="highlight && v && form.sources && form.sources[k]" class="text-caption text-grey-7">{{ form.sources[k] }}</div></div>
              </div>
            </div>
          </div>
          <div v-if="form.continuation && form.continuation.length" class="col-12 text-caption text-orange-9" data-testid="continuationNote"><q-icon name="subject" /> {{ $tr('Довгий текст ({0}) на друці переноситься на додаткову сторінку «Продовження п. 17/18».', [form.continuation.join('; ')]) }}</div>
          <div v-if="!form.signed" class="col-12 text-caption text-grey-7" data-testid="formUnsigned">{{ $tr('До підпису висновку п. 18 і підписи в бланку порожні.') }}</div>
        </div>
      </div>

      <div v-show="tab === 'events'" class="row q-col-gutter-md" data-testid="eventsTab">
        <div class="col-12 col-md-6">
          <div class="medlink-card q-pa-sm">
            <div data-guide-id="pathcase-ev-stages" class="text-weight-bold q-mb-xs">{{ $tr('Журнал етапів') }}</div>
            <q-list dense separator>
              <q-item v-for="(l, i) in stageLogGroups" :key="i">
                <q-item-section><q-item-label>{{ l.title }}<span v-if="l.comment" class="text-grey-7"> · {{ l.comment }}</span></q-item-label>
                  <q-item-label caption>{{ l.by }}<span v-if="l.device"> · {{ l.device }}</span></q-item-label></q-item-section>
                <q-item-section side class="text-caption">{{ l.at | datetime }}</q-item-section>
              </q-item>
            </q-list>
          </div>
        </div>
        <div class="col-12 col-md-6">
          <div class="medlink-card q-pa-sm">
            <div data-guide-id="pathcase-ev-mis" class="text-weight-bold q-mb-xs">{{ $tr('Події для МІС') }}</div>
            <q-list dense separator>
              <q-item v-for="(e, i) in misEvents" :key="i">
                <q-item-section>
                  <q-item-label><q-badge :color="eventColor(e.code)" :label="e.title" /></q-item-label>
                  <q-item-label v-if="e.text" caption class="text-grey-9">{{ e.text }}</q-item-label>
                  <q-expansion-item dense dense-toggle :label="$tr('Деталі')" header-class="text-caption text-grey-7 q-pa-none"><pre class="event-json">{{ e.details }}</pre></q-expansion-item>
                </q-item-section>
                <q-item-section side top class="text-caption">{{ e.at | datetime }}</q-item-section>
              </q-item>
            </q-list>
            <div v-if="c.citoNotices.length" class="q-mt-sm">
              <div class="text-weight-bold">{{ $tr('Повідомлення в операційну') }}</div>
              <div v-for="(n, i) in c.citoNotices" :key="i" class="text-caption">{{ $tr('{0} · {1} ({2}{3}) · {4} хв від надходження: {5}', [_f('datetime')(n.at), n.notifiedPerson, citoMethodLabel(n.method), n.readBack ? $tr(', отримувач повторив висновок') : '', n.minutesFromReceipt, n.text]) }}</div>
            </div>
          </div>
        </div>
      </div>
    </template>

    <q-dialog v-model="addOpen">
      <q-card style="min-width: 480px" data-testid="additionalDialog">
        <q-card-section data-guide-id="pathcase-add-dialog" class="text-h6">{{ $tr('Додаткові забарвлення та ІГХ') }}</q-card-section>
        <q-card-section class="q-gutter-sm">
          <q-select data-guide-id="pathcase-gross-add-block" v-model="add.blockId" dense outlined emit-value map-options :options="blockOptions" :label="$tr('Блок *')" />
          <q-select data-guide-id="pathcase-add-methods" v-model="add.methods" dense outlined multiple use-chips emit-value map-options :options="methodOptions" :label="$tr('Методики *')" />
          <q-select data-guide-id="pathcase-add-source" v-model="add.source" dense outlined emit-value map-options :options="[{ label: $tr('Лабораторія'), value: 'LAB' }, { label: $tr('МІС'), value: 'MIS' }, { label: $tr('Мультидисциплінарна комісія'), value: 'MDK' }]" :label="$tr('Джерело дозамовлення')" />
          <div class="text-caption text-grey-7">{{ $tr('ІГХ подовжує строк на {0} роб. дні; вартість перераховується; лікаря-направника буде повідомлено про додаткове дослідження.', [prices.ihcExtraDays]) }}</div>
        </q-card-section>
        <q-card-actions align="right">
          <q-btn flat :label="$tr('Скасувати')" v-close-popup />
          <q-btn data-guide-id="pathcase-add-ok" unelevated color="purple-6" :label="$tr('Дозамовити')" data-testid="additionalOk" :disable="!add.blockId || !add.methods.length" @click="doAdditional" />
        </q-card-actions>
      </q-card>
    </q-dialog>

    <q-dialog v-model="prelimOpen">
      <q-card style="min-width: 460px">
        <q-card-section data-guide-id="pathcase-prelim-dialog" class="text-h6">{{ $tr('Попередній висновок') }}</q-card-section>
        <q-card-section>
          <q-input data-guide-id="pathcase-prelim-text" v-model="prelimText" dense outlined type="textarea" autogrow autofocus :label="$tr('Текст попереднього висновку *')" input-style="min-height: 6em" data-testid="prelimText" />
          <div class="text-caption text-grey-7 q-mt-xs">{{ $tr('Це не остаточний діагноз. Висновок не потрапляє у виписку й не передається на мультидисциплінарну комісію.') }}</div>
        </q-card-section>
        <q-card-actions align="right">
          <q-btn flat :label="$tr('Скасувати')" v-close-popup />
          <q-btn data-guide-id="pathcase-prelim-send" unelevated color="amber-9" :label="$tr('Надіслати в МІС')" data-testid="prelimSend" :disable="!prelimText.trim()" @click="doPreliminary" />
        </q-card-actions>
      </q-card>
    </q-dialog>

    <q-dialog v-model="addendumOpen">
      <q-card style="min-width: 520px">
        <q-card-section data-guide-id="pathcase-ad-dialog" class="text-h6">{{ $tr('Доповнення до висновку (v{0})', [c ? c.versions.length + 1 : '']) }}</q-card-section>
        <q-card-section class="q-gutter-sm">
          <q-select data-guide-id="pathcase-ad-type" v-model="addendum.type" dense outlined emit-value map-options :options="addendumTypeOptions" :label="$tr('Тип доповнення *')" autofocus data-testid="addendumType" />
          <q-input data-guide-id="pathcase-ad-text" v-model="addendum.text" dense outlined type="textarea" autogrow :label="$tr('Текст доповнення *')" data-testid="addendumText" />
          <q-input data-guide-id="pathcase-ad-reason" v-if="addendum.type === 'CORRECTION'" v-model="addendum.reason" dense outlined :label="$tr('Обґрунтування виправлення *')" data-testid="addendumReason" />
          <q-input v-if="addendum.type === 'CONSULT'" v-model="addendum.consultantName" dense outlined :label="$tr('Консультант (ПІБ, заклад) *')" data-testid="consultantName" />
          <q-select v-model="addendum.icdoMorph" dense outlined clearable use-input fill-input hide-selected input-debounce="0" emit-value map-options :options="morphShown" :label="$tr('МКХ-О морфологія (якщо змінюється)')" :placeholder="$tr('Код або назва')"
                    menu-anchor="bottom left" menu-self="top left" :popup-content-style="{ maxHeight: '240px' }" @filter="(v, update) => update(() => { morphQuery = v; })">
            <template v-slot:no-option><q-item><q-item-section class="text-grey">{{ $tr('Нічого не знайдено') }}</q-item-section></q-item></template>
          </q-select>
          <q-checkbox v-model="addendum.changesDiagnosis" data-testid="addendumChangesDx" :label="$tr('Змінює діагноз або стадію (буде сповіщено мультидисциплінарну комісію)')" />
        </q-card-section>
        <q-card-actions align="right">
          <q-btn flat :label="$tr('Скасувати')" v-close-popup />
          <q-btn data-guide-id="pathcase-ad-sign" unelevated color="primary" icon="draw" :label="$tr('Підписати доповнення КЕП')" data-testid="addendumSign" :disable="!addendumValid" @click="doAddendum" />
        </q-card-actions>
      </q-card>
    </q-dialog>

    <q-dialog v-model="citoOpen">
      <q-card style="min-width: 480px">
        <q-card-section data-guide-id="pathcase-cito-dialog" class="text-h6">{{ $tr('Повідомлення результату в операційну') }}</q-card-section>
        <q-card-section class="q-gutter-sm">
          <q-banner v-if="cito.repeat" dense class="bg-orange-1 text-orange-10">{{ $tr('Це повторне повідомлення: у журналі з\'явиться ще один запис.') }}</q-banner>
          <q-input data-guide-id="pathcase-cito-text" v-model="cito.text" dense outlined type="textarea" autogrow autofocus :label="$tr('Інтраопераційний висновок *')" data-testid="citoText" />
          <q-input data-guide-id="pathcase-cito-person" v-model="cito.notifiedPerson" dense outlined :label="$tr('Кому повідомлено *')" :placeholder="$tr('ПІБ, посада')" data-testid="citoPerson" />
          <q-select data-guide-id="pathcase-cito-method" v-model="cito.method" dense outlined emit-value map-options :options="citoMethods" :label="$tr('Спосіб *')" />
          <q-checkbox v-model="cito.readBack" :label="$tr('Отримувач повторив висновок вголос *')" data-testid="readBack" />
        </q-card-section>
        <q-card-actions align="right">
          <q-btn flat :label="$tr('Скасувати')" v-close-popup />
          <q-btn data-guide-id="pathcase-cito-fix" unelevated color="negative" :label="$tr('Зафіксувати повідомлення')" data-testid="citoFix" :disable="!cito.readBack || !cito.text.trim() || !cito.notifiedPerson.trim()" @click="doCito" />
        </q-card-actions>
      </q-card>
    </q-dialog>

    <q-dialog v-model="disposeOpen">
      <q-card style="min-width: 460px" data-testid="disposeDialog">
        <q-card-section class="text-h6">{{ $tr('Утилізувати скельце {0}', [dispose.slide && dispose.slide.code]) }}</q-card-section>
        <q-card-section class="q-gutter-sm">
          <q-input v-model="dispose.reason" dense outlined autofocus :label="$tr('Причина утилізації *')" :placeholder="$tr('Наприклад, брак зрізу')" data-testid="disposeReason" @keyup.enter="doDispose" />
          <q-checkbox v-model="dispose.recreate" :label="$tr('Створити нове скельце тієї ж методики')" data-testid="disposeRecreate" />
        </q-card-section>
        <q-card-actions align="right">
          <q-btn flat :label="$tr('Скасувати')" v-close-popup />
          <q-btn unelevated color="negative" :label="$tr('Утилізувати')" :disable="!dispose.reason.trim()" data-testid="disposeOk" @click="doDispose" />
        </q-card-actions>
      </q-card>
    </q-dialog>

    <q-dialog v-model="repeatOpen">
      <q-card style="min-width: 460px" data-testid="repeatDialog">
        <q-card-section class="text-h6">{{ $tr('Повторне приготування') }}</q-card-section>
        <q-card-section class="q-gutter-sm">
          <q-input v-model="repeat.reason" dense outlined autofocus :label="$tr('Причина *')" :placeholder="$tr('Наприклад, мало клітин або брак мазка')" data-testid="repeatReason" />
          <q-select v-model="repeat.method" dense outlined emit-value map-options :options="cytoMethodOptions" :label="$tr('Методика')" />
          <div class="text-caption text-grey-7">{{ $tr('До справи буде додано одне нове скельце; перші скельця й журнал не змінюються.') }}</div>
        </q-card-section>
        <q-card-actions align="right">
          <q-btn flat :label="$tr('Скасувати')" v-close-popup />
          <q-btn unelevated color="primary" :label="$tr('Додати скельце')" :disable="!repeat.reason.trim()" data-testid="repeatOk" @click="doRepeat" />
        </q-card-actions>
      </q-card>
    </q-dialog>

    <q-dialog v-model="dispatchOpen">
      <q-card style="min-width: 440px" data-testid="dispatchDialog">
        <q-card-section data-guide-id="pathcase-dispatch-dialog" class="text-h6">{{ $tr('Надіслати висновок на пошту') }}</q-card-section>
        <q-card-section>
          <q-input v-model="dispatch.address" dense outlined autofocus type="email" :label="$tr('Адреса електронної пошти *')" placeholder="name@example.org" :rules="[() => !dispatch.address || emailOk || $tr('Вкажіть адресу у форматі name@example.org')]" lazy-rules data-testid="dispatchAddress" @keyup.enter="doDispatch" />
        </q-card-section>
        <q-card-actions align="right">
          <q-btn flat :label="$tr('Скасувати')" v-close-popup />
          <q-btn unelevated color="teal-7" :label="$tr('Надіслати')" :disable="!emailOk" data-testid="dispatchOk" @click="doDispatch" />
        </q-card-actions>
      </q-card>
    </q-dialog>
    <batch-signing-key-dialog :visible-dialog="!!keyRequest" @keyReady="onKeyReady" @closeDialog="onKeyClosed" />
  </div>
</template>

<script>
import { tr as _tr } from '@/i18n';
import apiMixin from '../../../mixins/apiMixin';
import { getOperationAccessLevel } from '../../../services/securityService';
import PathologyExtPanel from './PathologyExtPanel.vue';
import BatchSigningKeyDialog from '../../../components/signing/BatchSigningKeyDialog.vue';
import { signerOf } from '../../../services/signing/batch-sign-data';
import { signGlobalWidget } from '../../../services/signing/global-sign-widget';

const LAB_STAGES = ['DECALC', 'PROC', 'EMB', 'SECT', 'STAIN'];
const STAGE_LABELS = { RCV: _tr('Прийнято'), GROSS: _tr('Вирізка'), DECALC: _tr('Декальцинація'), COVER: _tr('Покриття скла'), PROC: _tr('Проводка'), EMB: _tr('Заливка'), SECT: _tr('Мікротомія'), STAIN: _tr('Фарбування'), MICRO: _tr('Мікроскопія й опис'), SIGNED: _tr('Підписано') };
const EVENT_TITLES = {
  RECEIVED: _tr('Матеріал прийнято'), REJECTED: _tr('Відмова в прийомі'), QUERY: _tr('Запит направнику'), STAGE_CHANGED: _tr('Етап змінено'), RESULT_PRELIMINARY: _tr('Попередній висновок'),
  RESULT_FINAL: _tr('Підписано висновок'), ADDENDUM: _tr('Доповнення до висновку'), ADDITIONAL_STUDY_ORDERED: _tr('Дозамовлено дослідження'), CRITICAL_RESULT: _tr('Критичний результат')
};
const ADDENDUM_WORDS = { IHC: _tr('результат ІГХ'), REVIEW: _tr('перегляд препаратів'), CORRECTION: _tr('виправлення'), CONSULT: _tr('висновок консультанта') };
const humanize = text => String(text == null ? '' : text)
  .replace(/\((IHC|REVIEW|CORRECTION|CONSULT)\)/g, (m, code) => `(${ADDENDUM_WORDS[code]})`)
  .replace(/\s*\(\s*cito\s*\)/gi, '');
const CITO_METHODS = { PHONE: _tr('телефоном'), INTERCOM: _tr('через інтерком'), IN_PERSON: _tr('особисто') };
const PLACEHOLDER_RE = /\{[^{}\r\n]{1,30}\}/g;
const IHC_RESULTS = [_tr('позитивний'), _tr('слабопозитивний'), _tr('негативний'), _tr('сумнівний')];
const trim = v => String(v === null || v === undefined ? '' : v).trim();
const placeholdersOf = text => Array.from(new Set(trim(text).match(PLACEHOLDER_RE) || []));

export default {
  name: 'PathologyCasePage',
  components: { PathologyExtPanel, BatchSigningKeyDialog },
  mixins: [apiMixin],
  props: { id: { type: String, required: true } },
  data () {
    return {
      c: null, tab: this.$route.query.tab || 'ref', dict: { templates: [], topo: [], morph: [], stains: [], icd10: [], prices: {} }, form: null, highlight: true,
      gross: { macro: '', templateName: null, objects: [] }, prep: { objects: [], note: '' }, screenNote: '', scan: '', rep: this.emptyReport(), microTemplate: null, composing: false,
      disposeOpen: false, dispose: { slide: null, reason: '', recreate: false }, repeatOpen: false, repeat: { reason: '', method: 'PAP' }, dispatchOpen: false, dispatch: { address: '' },
      topoQuery: '', morphQuery: '', icd10Query: '', repSnapshot: '', prelimOpen: false, prelimText: '', keyRequest: null,
      addendumOpen: false, addendum: { type: null, text: '', reason: '', consultantName: '', icdoMorph: null, changesDiagnosis: false },
      citoOpen: false, cito: { text: '', notifiedPerson: '', method: 'PHONE', readBack: false, repeat: false },
      citoMethods: [{ label: _tr('Телефон'), value: 'PHONE' }, { label: _tr('Інтерком'), value: 'INTERCOM' }, { label: _tr('Особисто'), value: 'IN_PERSON' }],
      yesNo: [{ label: _tr('виявлено'), value: true }, { label: _tr('не виявлено'), value: false }],
      addendumTypes: [{ label: _tr('ІГХ / молекулярні дослідження'), value: 'IHC' }, { label: _tr('Перегляд препаратів'), value: 'REVIEW' }, { label: _tr('Виправлення з обґрунтуванням'), value: 'CORRECTION' }, { label: _tr('Висновок зовнішнього консультанта'), value: 'CONSULT' }],
      icd10Rules: [v => !v || /^[A-Z]\d{2}(\.\d{1,2})?$/i.test(String(v).trim()) || _tr('Код у форматі C50.4')], addOpen: false, add: { blockId: null, methods: [], source: 'LAB' },
      staff: { pathologists: [], assistants: [], current: null }, performerId: null, sectCount: null, device: null, devices: [],
      remainderOptions: [{ label: _tr('Залишку немає'), value: 'NONE' }, { label: _tr('Залишок збережено'), value: 'KEPT' }, { label: _tr('Залишок утилізовано'), value: 'DISCARDED' }]
    };
  },
  computed: {
    rights () { return this.$store.state.context.rights; },
    canGross () { return this.can('PathologyGrossSave'); },
    canScan () { return this.can('PathologyStageScan'); },
    canAdvance () { return this.can('PathologyStageAdvance'); },
    canOrderAdditional () { return this.can('PathologyAdditionalStudy'); },
    canReady () { return this.can('PathologySlideReady'); },
    canReportSave () { return this.can('PathologyReportSave'); },
    canPrelim () { return this.can('PathologyReportPreliminary'); },
    canSignRight () { return this.can('PathologyReportSign'); },
    canAddendum () { return this.can('PathologyAddendum'); },
    canCito () { return this.can('PathologyCitoNotice'); },
    canPrepare () { return this.can('CytologyPrepare'); },
    canPrepareRepeat () { return this.can('CytologyPrepareRepeat'); },
    canScreen () { return this.can('CytologyScreening'); },
    canDispose () { return this.can('PathologySlideDispose'); },
    canReagent () { return this.can('PathologyReagentWriteOff'); },
    canLabels () { return this.can('PathologyLabelsPrint'); },
    canDispatch () { return this.can('PathologyReportDispatch'); },
    extOn () { const m = this.$store.getters['context/modules']; return (!m || m.pathology_ext !== false) && this.can('PathologyJournalRead'); },
    deviceOptions () { const need = { PROC: 'PROCESSOR', EMB: 'EMBEDDER', SECT: 'MICROTOME', STAIN: 'STAINER' }[this.c && this.c.stage]; return this.devices.filter(d => !need || d.kind === need || d.kind === 'OTHER').map(d => ({ label: d.name, value: d.code })); },
    cytoPrice () { return this.cytoDict.slidePrice; },
    cytoMethodOptions () { return this.dict.stains.filter(s => !s.isIhc).map(s => ({ label: s.name, value: s.code })).concat(this.dict.stains.some(s => s.code === 'PAP') ? [] : [{ label: _tr('Папаніколау'), value: 'PAP' }]); },
    prepSum () { return this.prep.objects.reduce((n, o) => n + o.slides.reduce((m, s) => m + ((this.dict.stains.find(x => x.code === s.method) || {}).price || this.cytoPrice), 0), 0); },
    prepTotal () { return this.prep.objects.reduce((n, o) => n + o.slides.length, 0); },
    emailOk () { return /^[^@\s]+@[^@\s]+\.[^@\s]+$/.test(trim(this.dispatch.address)); },
    citoHasResult () { return !!(this.c && (this.c.preliminary || trim(this.rep.conclusionText) || trim(this.c.report && this.c.report.conclusionText) || ['MICRO', 'SIGNED'].includes(this.c.stage))); },
    citoCanNotify () { return this.canCito && this.citoHasResult; },
    citoHint () {
      if (!this.canCito) return this.noRight(_tr('Патоморфологія: Повідомлення CITO'));
      if (!this.citoHasResult) return _tr('Спершу внесіть висновок на вкладці «Опис і висновок» або надішліть попередній висновок');
      return '';
    },
    cytoDict () { return this.dict.cytology || { materials: [], adequacy: [], categories: [], slidePrice: 0 }; },
    adequacyOptions () { return this.cytoDict.adequacy.map(a => ({ label: a.name, value: a.code })); },
    categoryOptions () { return this.cytoDict.categories.filter(a => !a.materials || !this.c || !this.c.cyto || a.materials.includes(this.c.cyto.material) || a.code === this.rep.cytoCategory).map(a => ({ label: `${a.name} (${a.code})${a.high ? ' — критично' : ''}`, value: a.code })); },
    reportOpen () { return Array.from(new Set(placeholdersOf(this.rep.micro).concat(placeholdersOf(this.rep.conclusionText)))); },
    ihcPending () { return this.rep.ihc.filter(i => !trim(i.resultText)).map(i => i.marker); },
    signMissing () {
      const m = [];
      if (this.isCyto) {
        if (!this.rep.adequacy) m.push(_tr('адекватність матеріалу'));
        else if (this.rep.adequacy !== 'UNSATISFACTORY' && !this.rep.cytoCategory) m.push(_tr('категорія висновку'));
      } else {
        if (!this.rep.icdoTopo) m.push(_tr('топографія МКХ-О'));
        if (!this.rep.icdoMorph) m.push(_tr('морфологія МКХ-О'));
      }
      if (!trim(this.rep.micro)) m.push(this.isCyto ? _tr('опис препарату') : _tr('мікроскопічний опис'));
      if (!trim(this.rep.conclusionText)) m.push(_tr('висновок'));
      if (this.reportOpen.length) m.push(_tr('заготовки в тексті ({0})', [this.reportOpen.join(', ')]));
      if (this.rep.ihc.length && this.ihcPending.length === this.rep.ihc.length) m.push(_tr('результати ІГХ ({0})', [this.ihcPending.join(', ')]));
      return m;
    },
    canSign () { return this.canSignRight && !this.signMissing.length; },
    awaitingSecond () { return !!(this.c && this.c.doubleSign && this.c.doubleSign.awaitingSecondSignature); },
    awaitingMine () { return this.awaitingSecond && !!this.staff.current && this.c.doubleSign.firstSignedById === this.staff.current; },
    signLabel () { return this.awaitingSecond ? _tr('Поставити другий підпис КЕП') : _tr('Підписати КЕП'); },
    doubleSignHint () { const d = this.c && this.c.doubleSign; return d && d.enabled && !this.awaitingSecond ? _tr('Для типів «{0}» потрібні два підписи патоморфологів', [d.types.map(t => t.label).join('», «')]) : ''; },
    topoOptions () { return this.dict.topo.map(t => ({ label: `${t.code} ${t.name}`, value: t.code })); },
    morphOptions () { return this.dict.morph.map(t => ({ label: `${t.code} ${t.name}`, value: t.code })); },
    icd10Options () { return (this.dict.icd10 || []).map(t => ({ label: `${t.code} ${t.name}`, value: t.code })); },
    icd10Shown () { return this.filterOptions(this.icd10Options, this.icd10Query); },
    topoShown () { return this.filterOptions(this.topoOptions, this.topoQuery); },
    morphShown () { return this.filterOptions(this.morphOptions, this.morphQuery); },
    addendumTypeOptions () { return this.isCyto ? this.addendumTypes.filter(t => t.value !== 'IHC') : this.addendumTypes; },
    addendumValid () {
      const a = this.addendum;
      return !!a.type && !!trim(a.text) && !(a.type === 'CORRECTION' && !trim(a.reason)) && !(a.type === 'CONSULT' && !trim(a.consultantName));
    },
    prices () { return this.dict.prices || {}; },
    labStage () { return this.c && LAB_STAGES.includes(this.c.stage); },
    grossEditable () { return this.c && ['RCV', 'GROSS'].includes(this.c.stage) && this.c.intakeStatus === 'ACCEPTED' && this.c.kind !== 'CONSULT'; },
    grossLocked () { return !this.grossEditable || !this.canGross; },
    grossBlocks () { return this.gross.objects.reduce((n, o) => n + o.blocks.length, 0); },
    grossPieces () { return this.gross.objects.reduce((n, o) => n + o.blocks.reduce((m, b) => m + (Number(b.pieces) || 0), 0), 0); },
    grossPrice () { const n = this.grossBlocks; return (this.c && this.c.kind === 'CITO' ? this.prices.cito : 0) + (n ? this.prices.firstBlock + this.prices.nextBlock * (n - 1) : 0); },
    macroOpen () { return placeholdersOf(this.gross.macro); },
    grossMissing () {
      const m = [];
      if (!this.grossBlocks) m.push(_tr('хоча б один блок'));
      if (!this.gross.pathologistId) m.push(_tr('лікар-патолог'));
      if (!this.gross.assistantId) m.push(_tr('асистент'));
      if (!trim(this.gross.macro)) m.push(_tr('макроопис'));
      if (this.macroOpen.length) m.push(_tr('заготовки в макрописі ({0})', [this.macroOpen.join(', ')]));
      return m;
    },
    canFinishGross () { return this.canGross && !this.grossMissing.length; },
    canAdditional () { return this.c && !['RCV', 'GROSS'].includes(this.c.stage); },
    advanceLabel () { return this.isCyto ? _tr('{0} виконано', [this.stageLabel(this.c.stage)]) : _tr('{0}: виконано для всіх касет', [this.stageLabel(this.c.stage)]); },
    templateOptions () { return this.dict.templates.map(t => ({ label: t.name, value: t.name })); },
    blockOptions () { return this.c ? this.c.objects.flatMap(o => o.blocks.map(b => ({ label: `${b.code}${o.description ? ' — ' + o.description : ''}${b.status === 'ISSUED' ? ' (видано)' : ''}`, value: b.id, disable: b.status === 'ISSUED' }))) : []; },
    maxMethods () { return this.dict.maxMethodsPerBlock || 5; },
    gross5Options () { return this.dict.stains.map(s => ({ label: s.isIhc ? _tr('ІГХ {0}', [s.code]) : s.name, value: s.code })); },
    methodOptions () { return this.dict.stains.filter(s => s.code !== 'HE').map(s => ({ label: s.isIhc ? _tr('ІГХ {0} — {1}', [s.code, s.name]) : s.name, value: s.code })); },
    pageTitle () { return this.c ? `${this.isCyto ? 'Справа цитології' : 'Справа'} ${this.c.caseNo || this.c.orderNumber}` : (this.isCyto ? _tr('Справа цитології') : _tr('Справа ПГД')); },
    subtitle () {
      if (!this.c) return '';
      const parts = [this.c.patient.name, humanize(this.c.kindLabel), this.c.sourceLabel].concat(String(this.c.department || '').split('·')).map(trim);
      return parts.filter((v, i, a) => v && a.indexOf(v) === i).join(' · ');
    },
    crumbs () {
      const cyto = this.c ? this.isCyto : this.$route.query.kind === 'cyto';
      return [{ label: cyto ? _tr('Цитологія') : _tr('Патоморфологія') }, cyto ? { label: _tr('Журнал цитології'), to: { name: 'lab-cyto-cases' } } : { label: _tr('Журнал справ'), to: { name: 'lab-path-cases' } }, { label: this.c ? this.c.caseNo || '' : '' }];
    },
    signed () { return this.c && this.c.stage === 'SIGNED'; },
    citoTarget () { return this.c && this.c.citoTimer ? this.c.citoTimer.targetMinutes : 0; },
    citoLate () { return !!(this.c && this.c.citoTimer && this.c.citoTimer.minutes > this.citoTarget); },
    citoClass () { return this.c.citoTimer.notifiedAt ? 'done' : (this.citoLate ? 'late' : ''); },
    isCyto () { return !!this.c && this.c.kind === 'CYTO'; },
    stageLogGroups () {
      if (!this.c) return [];
      const blockCode = {}; const slideCode = {};
      this.c.objects.forEach(o => o.blocks.forEach(b => { blockCode[b.id] = b.code; b.slides.forEach(s => { slideCode[s.id] = s.code; }); }));
      const groups = [];
      (this.c.stageLog || []).forEach(l => {
        const t = new Date(l.performedAt).getTime();
        let comment = l.comment || '';
        if (l.stage === 'RCV') comment = comment.replace(/^Прийнято\s+/i, '');
        comment = comment.replace(/Дозамовлено \(LAB\)/, _tr('Дозамовлено лабораторією')).replace(/Дозамовлено \(MIS\)/, _tr('Дозамовлено від МІС'))
          .replace(/Дозамовлено \(MDK\)/, _tr('Дозамовлено від мультидисциплінарної комісії')).replace(/Дозамовлено \(лабораторією\)/, _tr('Дозамовлено лабораторією'))
          .replace(/Дозамовлено \(від ([^)]+)\)/, _tr('Дозамовлено від $1')).replace(/^Підписано КЕП:/i, _tr('КЕП:'));
        comment = humanize(comment);
        const target = l.slideId && slideCode[l.slideId] ? { text: slideCode[l.slideId], slide: true } : l.blockId && blockCode[l.blockId] ? { text: blockCode[l.blockId], slide: false } : null;
        const last = groups[groups.length - 1];
        if (target && last && last.stage === l.stage && last.by === l.performedByName && last.comment === comment && last.slide === target.slide && Math.abs(t - last.t) < 120000) {
          if (!last.targets.includes(target.text)) last.targets.push(target.text);
          return;
        }
        groups.push({ stage: l.stage, label: l.stageLabel, comment, by: l.performedByName, device: l.device, at: l.performedAt, t, slide: target ? target.slide : false, targets: target ? [target.text] : [] });
      });
      return groups.map(g => ({ ...g, title: g.targets.length ? `${g.label} · ${g.slide ? 'скельця' : this.isCyto ? 'препарати' : 'блоки'} ${g.targets.join(', ')}` : g.label }));
    },
    misEvents () { return ((this.c && this.c.events) || []).map(e => this.eventView(e)); }
  },
  watch: {
    id () { this.repSnapshot = ''; this.load(true); },
    tab (v) {
      if (v === 'print') this.loadForm();
      this.apiError = null;
      this.regrow();
    }
  },
  async created () {
    this.dict = await this.$api.pathDictionaries().catch(() => this.dict);
    this.staff = await this.$api.pathStaff().catch(() => this.staff);
    this.performerId = this.defaultStaff('assistants');
    if (this.extOn) this.devices = (await this.$api.pathDevices(false).catch(() => [])) || [];
    await this.load();
    if (this.tab === 'ref' && this.c && this.c.kind === 'CYTO') this.tab = this.c.stage === 'RCV' ? 'prep' : this.c.stage === 'STAIN' ? 'blocks' : this.c.stage === 'MICRO' ? 'report' : 'ref';
    else if (this.tab === 'ref' && this.c) this.tab = this.c.stage === 'RCV' || this.c.stage === 'GROSS' ? 'gross' : LAB_STAGES.includes(this.c.stage) ? 'blocks' : this.c.stage === 'MICRO' ? 'report' : 'ref';
    if (this.tab === 'print') this.loadForm();
  },
  methods: {
    emptyReport () { return { adequacy: null, cytoCategory: null, recommendation: '', micro: '', conclusionText: '', icd10: '', icdoTopo: null, icdoMorph: null, grade: null, pt: '', pn: '', lnTotal: null, lnPositive: null, margin: '', marginClass: null, marginMm: '', lvi: null, pni: null, ihc: [] }; },
    addendumLabel (t) { return (this.addendumTypes.find(x => x.value === t) || { label: t }).label; },
    icd10Filter (v, update) { update(() => { this.icd10Query = v; }); },
    icd10New (v, done) {
      const code = trim(v).toUpperCase();
      if (/^[A-Z]\d{2}(\.\d{1,2})?$/.test(code)) done(code, 'add-unique');
      else this.$q.notify({ type: 'warning', message: _tr('Код у форматі C50.4') });
    },
    revealField (e) {
      const el = e && e.target && e.target.closest ? e.target.closest('.q-field') : null;
      if (el && el.scrollIntoView) el.scrollIntoView({ block: 'center' });
    },
    slideCode (id) { const s = this.c && this.c.objects.flatMap(o => o.blocks).flatMap(b => b.slides).find(x => x.id === id); return s ? s.code : '—'; },
    filterOptions (options, query) {
      const q = trim(query).toLowerCase();
      return q ? options.filter(o => o.label.toLowerCase().includes(q)) : options;
    },
    ihcResultOptions (row) {
      const cur = trim(row.resultText);
      return cur && !IHC_RESULTS.includes(cur) ? IHC_RESULTS.concat(cur) : IHC_RESULTS;
    },
    parseMargin (m) {
      const s = trim(m);
      if (!s) return { marginClass: null, marginMm: '' };
      const cls = (s.match(/\bR[0-2X]\b/i) || [])[0];
      const mm = (s.match(/(\d+(?:[.,]\d+)?)\s*мм/i) || [])[1];
      if (!cls && !mm) return { marginClass: null, marginMm: s };
      return { marginClass: cls ? cls.toUpperCase() : null, marginMm: mm || '' };
    },
    marginText () {
      const mm = trim(this.rep.marginMm);
      const part = !mm ? '' : /^\d+([.,]\d+)?$/.test(mm) ? _tr('{0} мм', [mm]) : mm;
      return [this.rep.marginClass, part].filter(Boolean).join(', ');
    },
    apply (c, force) {
      const keepRep = !force && this.repSnapshot !== '' && JSON.stringify(this.rep) !== this.repSnapshot;
      const keptRep = keepRep ? this.rep : null;
      this.applyCase(c);
      if (keptRep) {
        this.rep.ihc.filter(i => !keptRep.ihc.some(k => k.marker === i.marker)).forEach(i => keptRep.ihc.push(i));
        this.rep = keptRep;
      }
      if (!keptRep) this.repSnapshot = JSON.stringify(this.rep);
    },
    applyMicroTemplate (name) {
      const t = this.dict.templates.find(x => x.name === name);
      if (!t) return;
      this.rep.micro = t.micro;
      if (placeholdersOf(t.micro).length) this.$q.notify({ type: 'info', message: _tr('Заповніть заготовки у фігурних дужках — з ними висновок не підписати'), timeout: 5000 });
      this.regrow();
    },
    reportBody () {
      const { marginClass, marginMm, ...rest } = this.rep;
      return { ...rest, margin: this.marginText(), ihc: this.rep.ihc.map(i => ({ marker: i.marker, slideId: i.slideId, resultText: i.resultText || '', score: i.score || '' })) };
    },
    async saveReport (silent) {
      const c = await this.callApi(() => this.$api.pathSaveReport(this.c.id, this.reportBody()), { success: silent ? null : _tr('Висновок збережено') });
      if (c) this.apply(c, true);
      return c;
    },
    async compose () {
      this.composing = true;
      try {
        const c = await this.saveReport(true);
        if (!c) return;
        if (c.composedText) { this.rep.conclusionText = c.composedText; this.regrow(); this.$q.notify({ type: 'positive', message: _tr('Текст висновку зібрано з введених полів — перегляньте й за потреби відредагуйте') }); }
        else this.$q.notify({ type: 'warning', message: _tr('Нема з чого зібрати текст: заповніть опис і класифікацію') });
      } finally { this.composing = false; }
    },
    async doPreliminary () {
      const c = await this.callApi(() => this.$api.pathPreliminary(this.c.id, this.prelimText.trim()), { success: _tr('Попередній висновок надіслано в МІС') });
      if (c) { this.prelimOpen = false; this.prelimText = ''; this.apply(c); }
    },
    // Підписувач: на демо-стенді й у режимах імітації — демонстраційний сертифікат сервера; інакше — особистий ключ КЕП
    // у браузері (файл, апаратний ключ або віджет ІІТ), як для звітів ЄСОЗ. null — користувач закрив вибір ключа.
    async signer () {
      let s = null;
      try { s = await this.$api.ehealthSession(); } catch (e) { s = null; }
      if (s && s.testCertificate) return s.testCertificate;
      return new Promise(resolve => { this.keyRequest = { resolve }; });
    },
    onKeyReady ({ certificate }) {
      const req = this.keyRequest;
      this.keyRequest = null;
      signGlobalWidget.disappearingSignWidgetFrame(true);
      if (req) req.resolve(signerOf(certificate));
    },
    onKeyClosed () {
      const req = this.keyRequest;
      this.keyRequest = null;
      if (req) req.resolve(null);
    },
    async sign () {
      if (!this.canSign) return;
      if (!(await this.saveReport(true))) return;
      const cert = await this.signer();
      if (!cert) return;
      const pending = this.ihcPending;
      const message = _tr('Підписати висновок справи {0} сертифікатом {1} ({2})?', [this.c.caseNo, cert.name, cert.certSerial])
        + (pending.length ? (' ' + _tr('Результатів ІГХ немає для: {0} — їх буде оформлено доповненням.', [pending.join(', ')])) : '');
      this.$q.dialog({ title: _tr('Підпис КЕП'), message, cancel: { label: _tr('Скасувати'), flat: true }, ok: { label: _tr('Підписати'), color: 'primary' }, persistent: true }).onOk(async () => {
        const r = await this.callApi(() => this.$api.pathSign(this.c.id, cert, { acknowledgePendingIhc: pending.length > 0 }), { success: _tr('Висновок підписано й передано в МІС') });
        if (r) { (r.warnings || []).forEach(w => this.$q.notify({ type: 'warning', message: w, timeout: 6000 })); this.apply(r.case); if (r.awaitingSecondSignature) this.$q.notify({ type: 'info', message: _tr('Перший підпис поставлено. Висновок чекає на другого патоморфолога'), timeout: 6000 }); }
      });
    },
    openAddendum () { this.addendum = { type: null, text: '', reason: '', consultantName: '', icdoMorph: null, changesDiagnosis: false }; this.addendumOpen = true; },
    async doAddendum () {
      const cert = await this.signer();
      if (!cert) return;
      const body = { ...this.addendum, icdoMorph: this.addendum.icdoMorph || null, ihc: this.addendum.type === 'IHC' ? this.reportBody().ihc.filter(i => i.resultText) : null, signer: cert };
      const c = await this.callApi(() => this.$api.pathAddendum(this.c.id, body), { success: _tr('Доповнення підписано й передано в МІС') });
      if (c) { this.addendumOpen = false; this.apply(c); }
    },
    async openCito () {
      const t = this.c.citoTimer;
      let repeat = false;
      if (t && t.notifiedAt) {
        const ok = await new Promise(resolve => this.$q.dialog({
          title: _tr('Повторити повідомлення?'), message: _tr('Результат уже повідомлено в операційну {0}. Зафіксувати ще одне повідомлення?', [this.$options.filters.datetime(t.notifiedAt)]),
          cancel: { label: _tr('Скасувати'), flat: true }, ok: { label: _tr('Повторити'), color: 'negative' }, persistent: true
        }).onOk(() => resolve(true)).onCancel(() => resolve(false)).onDismiss(() => resolve(false)));
        if (!ok) return;
        repeat = true;
      }
      const text = trim(this.rep.conclusionText) || trim(this.c.preliminary && this.c.preliminary.conclusionText) || this.cito.text || '';
      this.cito = { text, notifiedPerson: '', method: 'PHONE', readBack: false, repeat };
      this.citoOpen = true;
    },
    async doCito () {
      const body = { text: this.cito.text.trim(), notifiedPerson: this.cito.notifiedPerson.trim(), method: this.cito.method, readBack: this.cito.readBack, repeat: this.cito.repeat };
      const c = await this.callApi(() => this.$api.pathCitoNotice(this.c.id, body), { success: _tr('Повідомлення зафіксовано, критичний результат передано в МІС') });
      if (c) { this.citoOpen = false; this.apply(c); }
    },
    can (operation) { return getOperationAccessLevel(this.rights, operation) > 0; },
    noRight (name) { return _tr('Немає права «{0}»', [name]); },
    staffOptions (kind) { return (this.staff[kind] || []).map(e => ({ label: e.name, value: e.id })); },
    defaultStaff (kind) { const e = (this.staff[kind] || []).find(x => x.id === this.staff.current); return e ? e.id : null; },
    methodCode (name) { const m = this.dict.stains.find(s => s.name === name); return m ? m.code : null; },
    slideStained (s) {
      return s.status === 'READY' || (s.status === 'IN_WORK' && !s.isIhc && !s.replacesSlideId && !s.orderedFrom && !!this.c && this.c.stage === 'STAIN');
    },
    regrow () {
      this.$nextTick(() => {
        if (!this.$el || !this.$el.querySelectorAll) return;
        this.$el.querySelectorAll('.q-textarea--autogrow textarea').forEach(el => {
          if (el.offsetParent === null) return;
          el.style.height = '1px';
          el.style.height = `${el.scrollHeight}px`;
        });
      });
    },
    applyMacroTemplate (name) {
      const t = this.dict.templates.find(x => x.name === name);
      if (t) { this.gross.macro = t.macro; this.regrow(); }
    },
    async saveGross (finish) {
      const body = {
        macro: this.gross.macro, templateName: this.gross.templateName, finish, pathologistId: this.gross.pathologistId, assistantId: this.gross.assistantId,
        objects: this.gross.objects.map(o => ({
          objectId: o.objectId, remainderState: o.remainderState, remainderNote: o.remainderNote || null,
          blocks: o.blocks.map(b => ({ pieces: Number(b.pieces) || 1, track: b.track || 'STANDARD', methods: (b.methods && b.methods.length ? b.methods : ['HE']) }))
        }))
      };
      const c = await this.callApi(() => this.$api.pathGross(this.c.id, body), { success: finish ? _tr('Вирізку завершено: скельця створено за методиками, вартість перераховано') : _tr('Збережено') });
      if (c) { this.apply(c); if (finish) this.tab = 'blocks'; }
    },
    async doScan () {
      const code = (this.scan || '').trim();
      if (!code) return;
      const r = await this.callApi(() => this.$api.pathScan({ barcode: code, device: this.device || null }));
      this.scan = '';
      if (r) { this.$q.notify({ type: 'positive', message: `${r.blockCode}: ${r.stageLabel}` }); await this.load(); }
    },
    async advance () {
      const body = { stage: this.c.stage, performerId: this.performerId || null, device: this.device || null, count: this.c.stage === 'SECT' && this.sectCount ? this.sectCount : null };
      const c = await this.callApi(() => this.$api.pathAdvance(this.c.id, body), { success: _tr('{0}: виконано', [this.stageLabel(this.c.stage)]) });
      if (c) this.apply(c);
    },
    async coverSlide (s) {
      const r = await this.callApi(() => this.$api.pathScan({ barcode: s.barcode, stage: 'COVER', performerId: this.performerId || null }), { success: _tr('Скельце {0}: покрито', [s.code]) });
      if (r) await this.load();
    },
    sourceOf (k, fallback) { return (this.form && this.form.sources && this.form.sources[k]) || fallback; },
    async writeOffReagent (s) {
      const r = await this.callApi(() => this.$api.pathSlideReagent(s.id), { success: _tr('Реагент для скельця {0} списано зі складу', [s.code]) });
      if (r) {
        if (r.warning) this.$q.notify({ type: 'warning', message: r.warning, timeout: 8000 });
        await this.load();
      }
    },
    async slideReady (s) { if (await this.callApi(() => this.$api.pathSlideReady(s.id))) await this.load(); },
    async loadForm () { this.form = await this.callApi(() => this.$api.pathForm014(this.c.id), { silent: true }); },
    async prepare () {
      const body = { note: this.prep.note || null, objects: this.prep.objects.filter(o => o.slides.length).map(o => ({ objectId: o.objectId, slides: o.slides.map(s => ({ method: s.method })) })) };
      const c = await this.callApi(() => this.$api.pathPrepare(this.c.id, body), { success: _tr('Препарати приготовано, справа передана на фарбування') });
      if (c) { this.apply(c); this.tab = 'blocks'; }
    },
    repeatPrep () { this.repeat = { reason: '', method: 'PAP' }; this.repeatOpen = true; },
    async doRepeat () {
      const before = new Set(this.c.objects.flatMap(o => o.blocks).flatMap(b => b.slides).map(s => s.code));
      const c = await this.callApi(() => this.$api.pathPrepareRepeat(this.c.id, { reason: this.repeat.reason.trim(), method: this.repeat.method || 'PAP' }));
      if (!c) return;
      this.repeatOpen = false;
      this.apply(c);
      const added = c.objects.flatMap(o => o.blocks).flatMap(b => b.slides).map(s => s.code).filter(code => !before.has(code));
      this.$q.notify({ type: 'positive', message: added.length ? _tr('Додано скельце {0}', [added.join(', ')]) : _tr('Скельце додано') });
    },
    async screen (assessment) {
      const prev = this.c.cyto && this.c.cyto.screening;
      if (prev && prev.assessment !== assessment) {
        const ok = await new Promise(resolve => this.$q.dialog({ title: _tr('Змінити оцінку скринінгу?'), message: _tr('Збережено: «{0}» ({1}). Замінити оцінку?', [prev.assessment === 'SUSPECT' ? _tr('Підозра') : _tr('Норма'), prev.by]), cancel: { label: _tr('Скасувати'), flat: true }, ok: { label: _tr('Замінити'), color: 'primary' }, persistent: true }).onOk(() => resolve(true)).onCancel(() => resolve(false)).onDismiss(() => resolve(false)));
        if (!ok) return;
      }
      const c = await this.callApi(() => this.$api.pathScreening(this.c.id, { assessment, note: this.screenNote || null }), { success: _tr('Оцінку скринінгу збережено') });
      if (c) { this.screenNote = ''; this.apply(c); }
    },
    disposeSlide (s) { this.dispose = { slide: s, reason: '', recreate: false }; this.disposeOpen = true; },
    async doDispose () {
      const d = this.dispose;
      if (!d.slide || !trim(d.reason)) return;
      const r = await this.callApi(() => this.$api.pathDisposeSlide(d.slide.id, { reason: d.reason.trim(), recreate: d.recreate }), { success: d.recreate ? _tr('Скельце утилізовано, створено нове') : _tr('Скельце утилізовано') });
      if (r) { this.disposeOpen = false; await this.load(); }
    },
    openDispatch () {
      this.dispatch = { address: (this.c.referral && this.c.referral.resultEmail) || this.c.resultEmail || '' };
      this.dispatchOpen = true;
    },
    async doDispatch () {
      if (!this.emailOk) return;
      const r = await this.callApi(() => this.$api.pathDispatch(this.c.id, { address: trim(this.dispatch.address) }), { success: _tr('Висновок поставлено в розсилку') });
      if (r) { this.dispatchOpen = false; await this.load(); }
    },
    openAdditional (markers) {
      const blocks = this.blockOptions.filter(b => !b.disable);
      this.add = { blockId: blocks.length ? blocks[0].value : null, methods: markers ? [...markers] : [], source: 'LAB' };
      this.addOpen = true;
    },
    async doAdditional () {
      const c = await this.callApi(() => this.$api.pathAdditional(this.c.id, this.add), { success: _tr('Дозамовлено; строк і вартість перераховано') });
      if (c) { this.addOpen = false; this.apply(c); }
    },
    stageLabel (s) { return STAGE_LABELS[s] || s; },
    humanize,
    orderedFromLabel (s) { return { MIS: _tr('МІС'), MDK: _tr('мультидисциплінарної комісії'), LAB: _tr('лабораторії') }[s] || s; },
    citoMethodLabel (m) { const t = CITO_METHODS[m] || m; return t.charAt(0).toUpperCase() + t.slice(1); },
    eventColor (e) { return { RECEIVED: 'primary', REJECTED: 'negative', CRITICAL_RESULT: 'negative', RESULT_FINAL: 'positive', ADDENDUM: 'teal-6', RESULT_PRELIMINARY: 'amber-9', ADDITIONAL_STUDY_ORDERED: 'purple-5' }[e] || 'grey-7'; },
    blockStageInfo (b) {
      if (!this.c || ['RCV', 'GROSS'].includes(this.c.stage)) return { label: '', next: '' };
      const seq = this.isCyto ? ['STAIN'] : b.track === 'DECALC' ? ['DECALC', 'PROC', 'EMB', 'SECT', 'STAIN'] : ['PROC', 'EMB', 'SECT', 'STAIN'];
      const idx = b.stage ? seq.indexOf(b.stage) : -1;
      const next = seq[idx + 1];
      if (!b.stage) return { label: _tr('Очікує: {0}', [this.stageLabel(seq[0])]), next: '' };
      return { label: _tr('Виконано: {0}', [this.stageLabel(b.stage)]), next: next ? _tr('Далі: {0}', [this.stageLabel(next)]) : _tr('Далі: мікроскопія й опис') };
    },
    eventView (e) {
      let p = {};
      try { p = JSON.parse(e.payload || '{}') || {}; } catch (x) { p = {}; }
      const fmt = d => (d ? this.$options.filters.datetime(d) : '');
      const short = t => { const s = trim(t); return s.length > 160 ? s.slice(0, 157) + '…' : s; };
      let title = EVENT_TITLES[e.event] || _tr('Подія');
      let text = '';
      switch (e.event) {
        case 'RECEIVED': text = `Справа ${p.caseNo || ''}${p.slaDueAt ? `, строк до ${fmt(p.slaDueAt)}` : ''}`; break;
        case 'REJECTED': text = [p.reason, p.comment].filter(Boolean).join(' — '); break;
        case 'QUERY': text = short(p.text); break;
        case 'STAGE_CHANGED': title = _tr('Етап змінено: {0}', [p.stageLabel || this.stageLabel(p.stage)]); break;
        case 'RESULT_PRELIMINARY': text = short(p.text); break;
        case 'RESULT_FINAL': title = _tr('Підписано висновок v{0}', [p.version || 1]); text = short(p.conclusionText); break;
        case 'ADDENDUM': {
          const a = p.payload || {};
          title = _tr('Доповнення v{0}', [a.version || '']).trim();
          text = [a.changesDiagnosis ? _tr('змінює діагноз — мультидисциплінарну комісію сповіщено') : '', short(a.conclusionText)].filter(Boolean).join('. ');
          break;
        }
        case 'ADDITIONAL_STUDY_ORDERED': text = _tr('Блок {0}: {1}', [p.block || '', (p.methods || []).join(', ')]); break;
        case 'CRITICAL_RESULT':
          if (p.cito) { title = _tr('Результат повідомлено в операційну'); text = short(p.text); }
          else if (p.reason === 'unexpected-malignancy') {
            title = _tr('Критична знахідка: злоякісна пухлина');
            text = `Клінічний діагноз у направленні${p.clinicalDiagnosis ? ` (${trim(p.clinicalDiagnosis).split(' ')[0]})` : ''} не передбачав злоякісного новоутворення. Направнику потрібно підтвердити ознайомлення. ${short(String(p.text || '').replace(/^(Неочікувана злоякісність|Виявлено злоякісну пухлину[^:]*):\s*/i, ''))}`.trim();
          } else if (p.reason === 'cytology-high-grade') { title = _tr('Критична знахідка: високий ступінь підозри'); text = short(String(p.text || '').replace(/^Цитологія:\s*/i, '')); }
          else text = short(p.text);
          break;
        default: break;
      }
      let details = '';
      try { details = JSON.stringify(p, null, 1); } catch (x) { details = String(e.payload || ''); }
      return { code: e.event, title, text, details, at: e.at };
    },
    async load (force) {
      const c = await this.callApi(() => this.$api.pathCase(this.id));
      if (c) this.apply(c, force === true);
    },
    applyCase (c) {
      this.c = c;
      const caseTitle = c.kind === 'CYTO' ? _tr('Справа цитології') : _tr('Справа ПГД');
      document.title = `${caseTitle} ${c.caseNo || c.orderNumber} — MedLink LIS`;
      this.prep = { note: '', objects: c.objects.map(o => ({ objectId: o.id, mark: o.mark, description: o.description, slides: c.kind === 'CYTO' && !(c.cyto && c.cyto.prepared) ? [{ method: 'PAP' }] : [] })) };
      let macro = c.macro || '';
      if (!trim(macro) && c.templateName) { const t = this.dict.templates.find(x => x.name === c.templateName); if (t) macro = t.macro || ''; }
      this.gross = {
        macro, templateName: c.templateName,
        pathologistId: (c.pathologist && c.pathologist.id) || this.defaultStaff('pathologists'), assistantId: (c.assistant && c.assistant.id) || null,
        objects: c.objects.map(o => ({
          objectId: o.id, mark: o.mark, letter: o.letter, description: o.description, remainderState: o.remainderState || 'NONE', remainderNote: o.remainderNote || '',
          blocks: o.blocks.filter(b => !b.isExternal).map(b => ({ pieces: b.pieces, track: b.track || 'STANDARD', methods: b.slides && b.slides.length ? b.slides.filter(x => x.status !== 'DISPOSED' && !x.isIhc).map(x => this.methodCode(x.stainMethod)).filter(Boolean).slice(0, 5) : ['HE'] }))
        }))
      };
      const r = c.report || {};
      const rep = this.emptyReport();
      Object.keys(rep).forEach(k => { if (r[k] !== undefined && r[k] !== null) rep[k] = r[k]; });
      Object.assign(rep, this.parseMargin(r.margin));
      const ihc = (r.ihc || []).map(i => ({ ...i }));
      c.objects.flatMap(o => o.blocks).flatMap(b => b.slides).filter(s => s.isIhc && s.marker && s.status !== 'DISPOSED').forEach(s => {
        if (!ihc.some(i => i.marker === s.marker)) ihc.push({ marker: s.marker, slideId: s.id, resultText: '', score: '' });
      });
      rep.ihc = ihc;
      this.rep = rep;
      if (this.tab === 'print') this.loadForm();
      this.regrow();
    }
  }
};
</script>

<style scoped>
.q-btn.disabled { opacity: 0.45 !important; filter: grayscale(0.85); cursor: not-allowed; }
.stages { gap: 3px; overflow-x: auto; }
.stage { flex: 1; min-width: 86px; text-align: center; font-size: 11px; padding: 5px 4px; border-radius: 4px; background: #eef1f5; color: #6b7785; white-space: nowrap; }
.stage.done { background: #e3f2e5; color: #2e7d32; }
.stage.cur { background: #fff3e0; color: #e65100; font-weight: 700; }
.cito-bar { background: #fff3e0; border-radius: 6px; padding: 6px 10px; color: #bf360c; }
.cito-bar.late { background: #ffebee; color: #c62828; }
.cito-bar.done { background: #e8f5e9; color: #2e7d32; }
.block-chip { display: flex; align-items: center; gap: 6px; border: 1px solid #dde3ea; border-radius: 6px; padding: 4px 6px; }
.kv td:first-child { width: 190px; color: #5f6b7a; white-space: nowrap; }
.form-sheet { border: 1px solid #9aa8b8; border-radius: 4px; padding: 10px 12px; background: #fff; font-size: 12px; }
.form-row { display: flex; border-bottom: 1px solid #dde3ea; padding: 3px 0; }
.form-k { width: 42%; color: #5f6b7a; padding-right: 6px; }
.form-v { flex: 1; white-space: pre-wrap; }
.form-v.hl { background: #fff8c4; }
.legend-hl { display: inline-block; width: 12px; height: 12px; background: #fff8c4; border: 1px solid #e0d17a; vertical-align: middle; }
.event-json { margin: 0; padding: 4px 6px; font-size: 11px; white-space: pre-wrap; word-break: break-word; background: #f6f8fa; border-radius: 4px; }
</style>
