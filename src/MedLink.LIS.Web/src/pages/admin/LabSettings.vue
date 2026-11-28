<template>
  <div class="settings-page" data-testid="settingsPage">
    <page-header :title="$tr('Налаштування лабораторії')" icon="fas fa-cog" :subtitle="$tr('Реквізити, логотип, нумератори, принтер етикеток, бланки, телефон паніки, retention')" :breadcrumbs="[{ label: $tr('Адміністрування') }, { label: $tr('Налаштування') }]">
      <q-btn flat dense color="primary" icon="refresh" :loading="loading" @click="load" />
      <q-btn data-guide-id="settings-save" unelevated dense color="primary" icon="save" :label="$tr('Зберегти')" :loading="saving" data-testid="settingsSave" @click="save" />
    </page-header>

    <api-error-banner v-if="apiError && !apiOffline" :message="apiError" @retry="load" />

    <div class="row q-col-gutter-md">
      <div class="col-12 col-lg-6">
        <div class="medlink-card q-pa-md q-mb-md">
          <div class="section-title">{{ $tr('Реквізити') }}</div>
          <div class="row q-col-gutter-sm">
            <div class="col-12"><q-input v-model="form.name" outlined dense :label="$tr('Назва лабораторії *')" data-testid="labName" /></div>
            <div class="col-4"><q-input v-model="form.edrpou" outlined dense :label="$tr('ЄДРПОУ')" /></div>
            <div class="col-8"><q-input v-model="form.licenseNumber" outlined dense :label="$tr('Ліцензія')" /></div>
            <div class="col-12"><q-input v-model="form.address" outlined dense :label="$tr('Адреса')" /></div>
            <div class="col-6"><q-input v-model="form.phone" outlined dense :label="$tr('Телефон')" /></div>
            <div class="col-6"><q-input v-model="form.email" outlined dense label="E-mail" /></div>
            <div class="col-6"><q-input v-model="form.directorName" outlined dense :label="$tr('Керівник / завідувач')" /></div>
            <div class="col-6"><q-input v-model="form.workingHours" outlined dense :label="$tr('Графік роботи')" /></div>
            <div data-testid="settingsPanicPhone" class="col-12"><q-input v-model="form.panicPhone" outlined dense :label="$tr('Телефон для панічних сповіщень (черговий лікар)')" data-testid="panicPhone"><template v-slot:prepend><q-icon name="call" color="negative" /></template></q-input></div>
            <div class="col-12 col-md-8"><q-toggle v-model="form.blockOnExpiredCalibration" color="warning" :label="$tr('Забороняти введення та верифікацію результатів при простроченому калібруванні приладу')" data-testid="settingsBlockCalibration" /><div class="text-caption text-grey-7">{{ $tr('Якщо вимкнено — лише попередження біля результату, автоверифікація вимикається.') }}</div></div>
            <div class="col-12 col-md-4"><q-input v-model.number="form.calibrationWarnDays" outlined dense type="number" min="0" max="90" :label="$tr('Нагадувати про калібрування за, діб')" data-testid="settingsCalibWarnDays" /></div>
          </div>
        </div>

        <div class="medlink-card q-pa-md q-mb-md">
          <div class="section-title">{{ $tr('Логотип бланка') }}</div>
          <div class="row items-center q-col-gutter-md">
            <div class="col-auto">
              <div style="width: 160px; height: 80px; border: 1px dashed #bbb; border-radius: 4px; display: flex; align-items: center; justify-content: center; background: #fff">
                <img v-if="form.logoBase64" :src="logoSrc" style="max-width: 100%; max-height: 100%" :alt="$tr('логотип')">
                <span v-else class="text-grey-5 text-caption">{{ $tr('немає') }}</span>
              </div>
            </div>
            <div class="col">
              <q-file data-testid="settingsLogoFile" v-model="logoFile" outlined dense :label="$tr('PNG / SVG / JPG до 300 КБ')" accept="image/*" @input="readLogo" />
              <q-btn v-if="form.logoBase64" flat dense color="negative" :label="$tr('Прибрати')" class="q-mt-xs" @click="form.logoBase64 = null" />
            </div>
          </div>
        </div>

        <div class="medlink-card q-pa-md q-mb-md">
          <div class="section-title">{{ $tr('Нумерація та штрихкоди') }}</div>
          <div class="row q-col-gutter-sm">
            <div class="col-6"><q-input data-guide-id="settings-mask" v-model="form.orderNumberMask" outlined dense :label="$tr('Маска номера замовлення')" hint="{yyMM}-{000000}" /></div>
            <div class="col-6"><q-input data-guide-id="settings-prefix" v-model="form.barcodePrefix" outlined dense :label="$tr('Префікс штрихкоду')" /></div>
            <div class="col-6">
              <q-select v-model="form.barcodeSymbology" :options="symbologyOptions" emit-value map-options outlined dense :label="$tr('Символіка штрихкоду проб')" :hint="$tr('Code128 (10 знаків mod-10) — стандарт')" />
            </div>
            <div class="col-6">
              <q-select v-model="form.defaultLabelSize" :options="labelSizeOptions" emit-value map-options outlined dense :label="$tr('Розмір етикетки за замовчуванням')" :hint="$tr('30×20 мм або 50×25 мм')" />
            </div>
          </div>
          <div v-if="numerators" class="q-mt-sm">
            <div class="text-caption text-grey-7">{{ $tr('Нумератори (/settings/numerators)') }}</div>
            <q-markup-table dense flat bordered>
              <thead><tr><th class="text-left">{{ $tr('Лічильник') }}</th><th>{{ $tr('Поточне значення') }}</th></tr></thead>
              <tbody>
                <tr v-for="(v, k) in numeratorRows" :key="k"><td>{{ k }}</td><td class="text-center"><q-input v-model.number="numeratorRows[k]" dense borderless type="number" input-class="text-center" /></td></tr>
              </tbody>
            </q-markup-table>
            <q-btn data-guide-id="settings-numsave" flat dense color="primary" :label="$tr('Зберегти нумератори')" class="q-mt-xs" @click="saveNumerators" />
          </div>
        </div>

        <div class="medlink-card q-pa-md q-mb-md" data-testid="moduleSettings">
          <div class="section-title">{{ $tr('Модулі') }}</div>
          <div class="row q-col-gutter-sm">
            <div class="col-12 col-md-8">
              <q-select data-guide-id="settings-clinic-profile-select" v-model="clinicProfileCode" :options="clinicProfiles" option-value="code" option-label="caption" emit-value map-options outlined dense :label="$tr('Профіль налаштувань (набір правил однією дією)')" data-testid="settingsProfile">
                <template v-slot:option="scope">
                  <q-item v-bind="scope.itemProps" v-on="scope.itemEvents"><q-item-section><q-item-label>{{ scope.opt.caption }}</q-item-label><q-item-label caption>{{ scope.opt.description }}</q-item-label></q-item-section></q-item>
                </template>
              </q-select>
            </div>
            <div class="col-12 col-md-4"><q-btn data-guide-id="settings-clinic-profile-apply" outline color="primary" icon="playlist_add_check" :label="$tr('Застосувати профіль')" class="full-width" :disable="!clinicProfileCode" :loading="applying" data-testid="settingsProfileApply" @click="applyProfile" /></div>
            <div v-if="form.clinicProfile" class="col-12 text-caption text-grey-7">{{ $tr('Останній застосований профіль:') }} <b>{{ clinicProfileCaption(form.clinicProfile) }}</b>{{ $tr('. Окремі правила нижче можна змінити й зберегти.') }}</div>
            <div class="col-12"><q-toggle data-guide-id="settings-simplified-process" v-model="form.simplifiedProcess" color="primary" :label="$tr('Спрощений процес: без забору, тари та приймання')" data-testid="settingsSimplifiedProcess" /><div class="text-caption text-grey-7">{{ $tr('Нові замовлення одразу вважаються прийнятими в лабораторії (штрихкод уже є на пробі). Для клінік, де забір окремо не ведеться.') }}</div></div>
            <div class="col-12"><q-select data-guide-id="settings-result-publish-select" v-model="form.resultPublishOn" outlined dense emit-value map-options :options="publishOptions" :label="$tr('Коли відкривати результат пацієнту (кабінет і сповіщення)')" data-testid="settingsResultPublishOn" /><div class="text-caption text-grey-7">{{ $tr('«Виконано» — одразу після видачі замовлення. «Підписано» — лише після підпису звіту КЕП (замовлення без коду ЄСОЗ відкриваються при видачі).') }}</div></div>
            <div class="col-12"><q-toggle data-guide-id="settings-long-barcode-toggle" v-model="form.acceptLongBarcodes" color="primary" :label="$tr('Приймати довгий штрихкод (12 цифр)')" data-testid="settingsLongBarcode" /><div class="text-caption text-grey-7">{{ $tr('Увімкнено — 12-значний штрихкод із приладу (напр. що починається з 200) береться повністю, без обрізання до 8 знаків. Налаштування передається коннектору разом із конфігурацією.') }}</div></div>
            <div class="col-12 col-md-6"><q-input data-guide-id="settings-result-window-input" v-model.number="form.resultAcceptWindowDays" outlined dense type="number" min="0" max="365" :label="$tr('Вікно прийому результатів приладу, діб')" :hint="$tr('0 — без обмеження. Результат до старішого замовлення потрапляє в «Незіставлені»')" data-testid="settingsResultWindow" /></div>
            <div class="col-12 col-md-6"><q-toggle data-guide-id="settings-closed-lock-toggle" v-model="form.lockClosedOrders" color="primary" :label="$tr('Заборона запису в закриті замовлення')" data-testid="settingsLockClosed" /><div class="text-caption text-grey-7">{{ $tr('Видане замовлення не повертається в роботу, результати приладу в нього не пишуться.') }}</div></div>
            <div class="col-12"><q-toggle data-guide-id="settings-doctor-step-toggle" v-model="form.requireDoctorVerification" color="primary" :label="$tr('Підтвердження лікарем — окремий крок')" data-testid="settingsDoctorStep" /><div class="text-caption text-grey-7">{{ $tr('Вимкнено — результат підтверджує й лаборант, окремого кроку лікаря-лаборанта немає (затвердження — підписом КЕП).') }}</div></div>
            <div class="col-12"><q-toggle data-guide-id="settings-reagent-writeoff-toggle" v-model="form.reagentWriteOff" color="primary" :disable="!form.moduleReagents" :label="$tr('Автосписання реагентів за результатами приладу')" data-testid="settingsReagentWriteOff" /><div class="text-caption text-grey-7">{{ $tr('Типово вимкнено. Діє лише з увімкненим модулем «Реагенти».') }}</div></div>
            <div class="col-12 text-caption text-grey-8 q-mt-xs">{{ $tr('Критичні результати й допуски персоналу:') }}</div>
            <div class="col-12"><q-toggle data-guide-id="settings-critical-notify-toggle" v-model="form.criticalNotifyEnabled" color="negative" :label="$tr('Сповіщати лікаря-направника про критичний результат (e-mail / SMS) і ескалювати завідувачу')" data-testid="settingsCriticalNotify" /><div class="text-caption text-grey-7">{{ $tr('Повідомлення йде через чергу «Сповіщення» без значень і назв показників. Якщо дзвінок лікарю не зафіксовано вчасно — повідомлення завідувачу КДЛ.') }}</div></div>
            <div class="col-12 col-md-4"><q-input data-guide-id="settings-critical-minutes-input" v-model.number="form.criticalEscalationMinutes" outlined dense type="number" min="1" max="1440" :disable="!form.criticalNotifyEnabled" :label="$tr('Ескалація через, хв')" :hint="$tr('Без зафіксованого дзвінка лікарю')" data-testid="settingsCriticalMinutes" /></div>
            <div class="col-12 col-md-8"><q-select data-guide-id="settings-critical-head-select" v-model="form.criticalEscalationEmployeeId" :options="employeeOptions" option-value="id" option-label="label" emit-value map-options clearable outlined dense :disable="!form.criticalNotifyEnabled" :label="$tr('Завідувач КДЛ (кому ескалація)')" :hint="$tr('Не обрано — усім адміністраторам лабораторії')" data-testid="settingsCriticalHead" /></div>
            <div class="col-12"><q-select data-guide-id="settings-competency-mode-select" v-model="form.competencyCheckMode" :options="competencyModes" emit-value map-options outlined dense :label="$tr('Перевірка допусків при верифікації')" :hint="$tr('Допуски ведуться на екрані «Якість і персонал» → «Допуски персоналу»')" data-testid="settingsCompetencyMode" /></div>
            <div class="col-12"><q-toggle data-guide-id="settings-collect-checklist-toggle" v-model="form.requireCollectChecklist" color="primary" :label="$tr('Чек-лист забору — обов\'язковий')" data-testid="settingsCollectChecklist" /><div class="text-caption text-grey-7">{{ $tr('Вимкнено — забір без чек-листа (як у ХОЦО). Увімкніть для повного процесу.') }}</div></div>
            <div class="col-12"><q-toggle data-guide-id="settings-two-identifiers-toggle" v-model="form.requireTwoPatientIdentifiers" color="primary" :label="$tr('Два ідентифікатори пацієнта при заборі')" data-testid="settingsTwoIdentifiers" /><div class="text-caption text-grey-7">{{ $tr('Увімкнено — при заборі обов\'язково звіряється дата народження або документ із карткою пацієнта.') }}</div></div>
            <div class="col-12 col-md-8"><q-toggle data-guide-id="settings-transfer-consent-toggle" v-model="form.requireTransferConsent" color="primary" :label="$tr('Згода пацієнта на передачу даних обов\'язкова')" data-testid="settingsTransferConsent" /><div class="text-caption text-grey-7">{{ $tr('Без чинної згоди дані не передаються клініці-направнику, страховій і зовнішній лабораторії.') }}</div></div>
            <div class="col-12 col-md-4"><q-input data-guide-id="settings-duplicate-window-input" v-model.number="form.duplicateOrderWindowHours" outlined dense type="number" min="0" max="2160" :label="$tr('Вікно дублікатів, год')" :hint="$tr('0 — не перевіряти; до 2160 (90 діб)')" data-testid="settingsDuplicateWindow" /></div>
            <div class="col-12"><q-toggle data-guide-id="settings-progressive-release-toggle" v-model="form.progressiveRelease" color="primary" :label="$tr('Поступова видача тестів пацієнту')" data-testid="settingsProgressiveRelease" /><div class="text-caption text-grey-7">{{ $tr('Вимкнено — пацієнт бачить результат лише при «Виконано» (як у ХОЦО).') }}</div></div>
            <div class="col-12"><q-toggle data-guide-id="settings-conclusion-templates-toggle" v-model="form.conclusionTemplatesEnabled" color="primary" :label="$tr('Висновок діагностичного звіту: текст, шаблон, вибір показників')" data-testid="settingsConclusionTemplates" /><div class="text-caption text-grey-7">{{ $tr('Вимкнено — висновок у звіті ЄСОЗ формується лише автоматично з результатів.') }}</div></div>
            <div class="col-6 col-md-3"><q-toggle data-guide-id="settings-module-qc-toggle" v-model="form.moduleQc" color="primary" :label="$tr('ВКЯ')" data-testid="settingsModuleQc" /></div>
            <div class="col-6 col-md-3"><q-toggle data-guide-id="settings-module-reagents-toggle" v-model="form.moduleReagents" color="primary" :label="$tr('Реагенти')" data-testid="settingsModuleReagents" /></div>
            <div class="col-6 col-md-3"><q-toggle data-guide-id="settings-module-biobank-toggle" v-model="form.moduleBiobank" color="primary" :label="$tr('Біобанк')" data-testid="settingsModuleBiobank" /></div>
            <div class="col-6 col-md-3"><q-toggle data-guide-id="settings-module-microbiology-toggle" v-model="form.moduleMicrobiology" color="primary" :label="$tr('Мікробіологія')" data-testid="settingsModuleMicrobiology" /></div>
            <div class="col-12"><q-toggle data-guide-id="settings-module-preanalytics-toggle" v-model="form.modulePreanalytics" color="primary" :label="$tr('Рулонні штрихкоди, схема ідентифікації, маршрути кур\'єра')" data-testid="settingsModulePreanalytics" /></div>
            <div class="col-12 col-md-6"><q-select data-guide-id="settings-id-scheme-select" v-model="form.identificationScheme" :options="identificationSchemes" emit-value map-options outlined dense :disable="!form.modulePreanalytics" :label="$tr('Схема ідентифікації проб')" :hint="$tr('Для схеми із суфіксом потрібен «довгий штрихкод» вище')" data-testid="settingsIdScheme" /></div>
            <div class="col-12 col-md-6"><q-input data-guide-id="settings-courier-transit-input" v-model.number="form.courierMaxTransitMinutes" outlined dense type="number" min="10" max="2880" :disable="!form.modulePreanalytics" :label="$tr('Допустимий час у дорозі, хв')" :hint="$tr('Для маніфестів без власного маршруту')" data-testid="settingsCourierTransit" /></div>
            <div class="col-12"><q-toggle data-guide-id="settings-preprinted-toggle" v-model="form.preprintedBarcodes" color="primary" :disable="!form.modulePreanalytics" :label="$tr('Режим попередньо надрукованих штрихкодів: забір лише з прив\'язаним рулонним кодом')" data-testid="settingsPreprinted" /></div>
            <div class="col-6 col-md-3"><q-toggle data-guide-id="settings-module-pathology-ext-toggle" v-model="form.modulePathologyExt" color="primary" :label="$tr('Патоморфологія: розширення')" data-testid="settingsModulePathologyExt" /></div>
            <div class="col-12 col-md-8"><q-select data-guide-id="settings-double-sign-select" v-model="doubleSignModel" multiple emit-value map-options :options="doubleSignOptions" outlined dense :disable="!form.modulePathologyExt" :label="$tr('Подвійний підпис патоморфолога для типів справ')" :hint="$tr('Не обрано — справа підписується одним лікарем. Другий підпис ставить інший патоморфолог')" data-testid="settingsDoubleSign" /></div>
            <div class="col-12"><q-toggle data-guide-id="settings-simplex-mirror-toggle" v-model="form.pathologyMirrorToSimplexCabinet" color="primary" :label="$tr('Перехідний період SimplexMED: дзеркалити прийняту справу ПГД візитом у кабінеті «Патологоанатомічне відділення»')" data-testid="settingsSimplexMirror" /><div class="text-caption text-grey-7">{{ $tr('Для груп послуг 21729 і 21730 МІС отримує подію про візит; вимкніть після переходу на ЛІС.') }}</div></div>
            <div class="col-12 col-md-4"><q-toggle data-guide-id="settings-module-queue-toggle" v-model="form.moduleQueue" color="primary" :label="$tr('Електронна черга')" data-testid="settingsModuleQueue" /></div>
            <div class="col-12 col-md-4"><q-toggle data-guide-id="settings-module-doctor-portal-toggle" v-model="form.moduleDoctorPortal" color="primary" :label="$tr('Портал лікаря-замовника')" data-testid="settingsModuleDoctorPortal" /></div>
            <div class="col-12 col-md-4"><q-toggle data-guide-id="settings-module-clinic-portal-toggle" v-model="form.moduleClinicPortal" color="primary" :label="$tr('Портал клініки-клієнта')" data-testid="settingsModuleClinicPortal" /></div>
            <div class="col-6 col-md-3"><q-toggle data-guide-id="settings-module-finance-toggle" v-model="form.moduleFinance" color="primary" :label="$tr('Фінанси')" data-testid="settingsModuleFinance" /></div>
            <div class="col-12 col-md-4"><q-toggle data-guide-id="settings-module-blood-group-toggle" v-model="form.moduleBloodGroupJournal" color="primary" :label="$tr('Журнал групи крові і резус')" data-testid="settingsModuleBloodGroup" /></div>
            <div class="col-12 col-md-4"><q-input data-guide-id="settings-blood-group-codes" v-model="form.bloodGroupTestCodes" outlined dense :disable="!form.moduleBloodGroupJournal" :label="$tr('Коди показників групи крові')" :hint="$tr('Через кому; типово BLOOD_ABO')" maxlength="256" data-testid="settingsBloodGroupCodes" /></div>
            <div class="col-12 col-md-4"><q-input data-guide-id="settings-rh-codes" v-model="form.rhTestCodes" outlined dense :disable="!form.moduleBloodGroupJournal" :label="$tr('Коди показників резусу')" :hint="$tr('Через кому; типово RH_FACTOR')" maxlength="256" data-testid="settingsRhCodes" /></div>
            <div class="col-12"><q-toggle data-guide-id="settings-blood-group-verified" v-model="form.bloodGroupJournalOnlyVerified" color="primary" :disable="!form.moduleBloodGroupJournal" :label="$tr('У журнал — лише результати, підтверджені лікарем')" data-testid="settingsBloodGroupOnlyVerified" /><div class="text-caption text-grey-7">{{ $tr('Вимкнено (типово) — як у ХОЦО: результат потрапляє в журнал одразу при введенні/«Виконано».') }}</div></div>
            <div class="col-12"><q-input data-guide-id="settings-mis-open-url" v-model="form.misOpenUrlTemplate" outlined dense clearable :label="$tr('Посилання «Відкрити в МІС» (шаблон)')" :hint="$tr('https://… з підстановками {patientId}, {orderId}, {visitId}. Порожньо — кнопка в картці замовлення схована; відкривається в новій вкладці')" maxlength="512" data-testid="settingsMisOpenUrl" /></div>
          </div>
        </div>
      </div>

      <div class="col-12 col-lg-6">
        <div class="medlink-card q-pa-md q-mb-md" data-testid="printerSettings">
          <div class="section-title row items-center justify-between">
            <span><q-icon name="print" class="q-mr-xs" />{{ $tr('Принтер етикеток (агент друку localhost:5088)') }}</span>
            <q-badge :color="agentOnline === null ? 'grey-5' : (agentOnline ? 'positive' : 'negative')" :label="agentOnline === null ? $tr('агент: перевірка…') : (agentOnline ? $tr('агент онлайн') : $tr('агент не запущено'))" />
          </div>
          <div class="row q-col-gutter-sm">
            <div class="col-6"><q-input data-guide-id="settings-host" v-model="form.labelPrinterHost" outlined dense :label="$tr('Хост / IP принтера (ZPL raw)')" placeholder="192.168.1.50" /></div>
            <div class="col-3"><q-input v-model.number="form.labelPrinterPort" outlined dense type="number" :label="$tr('Порт')" placeholder="9100" /></div>
            <div class="col-3 row items-center"><q-btn outline color="primary" icon="print" :label="$tr('Тестовий друк')" class="full-width" :loading="testing" data-testid="printTest" @click="testPrint" /></div>
            <div class="col-12"><q-input v-model="form.labelPrinterName" outlined dense :label="$tr('або ім’я системного принтера (Windows), якщо хост не задано')" placeholder="Zebra ZD220" /></div>
          </div>
          <div class="text-caption text-grey-7 q-mt-xs">{{ $tr('Етикетки (Code128/EAN-13/Code39, ZPL). Якщо хост і ім’я не задані — агент друкує на принтер за замовчуванням зі своїх налаштувань.') }}</div>
        </div>

        <div class="medlink-card q-pa-md q-mb-md" data-testid="reportSettings">
          <div class="section-title"><q-icon name="description" class="q-mr-xs" />{{ $tr('Дизайнер бланків результатів') }}</div>
          <div class="row q-col-gutter-sm q-mb-xs">
            <div class="col-12">
              <q-select v-model="form.reportPageSize" :options="pageSizeOptions" emit-value map-options outlined dense :label="$tr('Формат бланка за замовчуванням')" />
            </div>
          </div>
          <q-list dense>
            <q-item tag="label"><q-item-section avatar><q-toggle v-model="form.reportFinalEnabled" color="positive" /></q-item-section><q-item-section><q-item-label>{{ $tr('Остаточний бланк') }}</q-item-label><q-item-label caption>{{ $tr('підписаний, з QR верифікації (/verify/{token})') }}</q-item-label></q-item-section></q-item>
            <q-item tag="label"><q-item-section avatar><q-toggle v-model="form.reportPreliminaryEnabled" color="orange-7" /></q-item-section><q-item-section><q-item-label>{{ $tr('Попередній бланк') }}</q-item-label><q-item-label caption>{{ $tr('з водяним знаком «ПОПЕРЕДНІЙ», до верифікації') }}</q-item-label></q-item-section></q-item>
            <q-item tag="label"><q-item-section avatar><q-toggle v-model="form.reportCitoEnabled" color="deep-orange-6" /></q-item-section><q-item-section><q-item-label>{{ $tr('CITO-бланк') }}</q-item-label><q-item-label caption>{{ $tr('термінова форма з позначкою CITO') }}</q-item-label></q-item-section></q-item>
            <q-item tag="label"><q-item-section avatar><q-toggle v-model="form.reportShowQr" color="primary" /></q-item-section><q-item-section><q-item-label>{{ $tr('QR-код верифікації на бланку') }}</q-item-label><q-item-label caption>{{ $tr('посилання на публічну перевірку дійсності бланка') }}</q-item-label></q-item-section></q-item>
            <q-item tag="label"><q-item-section avatar><q-toggle v-model="form.reportShowPreviousValues" color="primary" /></q-item-section><q-item-section><q-item-label>{{ $tr('Показувати динаміку (попередні значення)') }}</q-item-label><q-item-label caption>{{ $tr('відображення попереднього результату та дельта-відхилення') }}</q-item-label></q-item-section></q-item>
          </q-list>
          <q-select v-model="form.reportLanguage" outlined dense emit-value map-options class="q-mt-sm" :label="$tr('Мова бланка за замовчуванням')" data-testid="settingsReportLanguage"
            :options="[{ value: 'uk', label: $tr('Українська') }, { value: 'en', label: $tr('Англійська') }, { value: 'both', label: $tr('Двомовний (укр. / англ.)') }]" />
          <q-input v-model="form.reportFooter" outlined dense autogrow :label="$tr('Нижній колонтитул бланка (підписи, застереження)')" class="q-mt-sm" />
        </div>

        <div class="medlink-card q-pa-md q-mb-md" data-testid="retentionSettings">
          <div class="section-title"><q-icon name="auto_delete" class="q-mr-xs" />{{ $tr('Зберігання журналів (retention)') }}</div>
          <div class="row q-col-gutter-sm">
            <div class="col-6"><q-input v-model.number="form.messageRetentionDays" outlined dense type="number" :label="$tr('Повідомлення аналізаторів, днів')" :hint="$tr('журнал обміну ASTM/HL7')" /></div>
            <div class="col-6"><q-input v-model.number="form.connectorLogRetentionDays" outlined dense type="number" :label="$tr('Логи коннектора, днів')" /></div>
          </div>
        </div>

        <div class="medlink-card q-pa-md">
          <div data-guide-id="settings-ctx" class="section-title">{{ $tr('Поточний контекст') }}</div>
          <div class="text-caption">{{ $tr('Співробітник профілю:') }} <b>{{ me ? (me.fullName || me.name) : '—' }}</b> {{ $tr('· роль {0} · профіль', [roleLabel]) }} <b>{{ profileCaption || '—' }}</b> {{ $tr('(вхід через сервер ідентифікації,') }} <code>Authorization: Bearer</code>)</div>
          <div class="text-caption q-mt-xs">API: <code>{{ apiBase }}</code> · <a :href="apiBase.replace(/\/api\/v1\/lab$/, '') + '/swagger'" target="_blank" class="text-primary">Swagger</a> · <a :href="apiBase.replace(/\/api\/v1\/lab$/, '') + '/health'" target="_blank" class="text-primary">/health</a></div>
        </div>

        <div v-if="canSendMisReferral" class="medlink-card q-pa-md q-mt-md" data-testid="demoTools">
          <q-toggle data-guide-id="settings-demo-toggle" v-model="demoTools" color="primary" :label="$tr('Показувати інструменти демонстрації')" @input="saveDemoFlag" />
          <div class="text-caption text-grey-7">{{ $tr('Імітація передачі направлення з МІС. У робочих екранах не показується.') }}</div>
          <mis-emulator-panel v-if="demoTools" class="q-mt-md" />
        </div>
      </div>
    </div>
  </div>
</template>

<script>
import { tr as _tr } from '@/i18n';
import apiMixin from '../../mixins/apiMixin';
import MisEmulatorPanel from '../../components/mis/MisEmulatorPanel.vue';
import { getOperationAccessLevel } from '../../services/securityService';
import { API_BASE } from '../../services/http';
import { printTest, printerFromSettings, agentStatus, AGENT_UNREACHABLE_MESSAGE } from '../../services/printAgentService';

const DEMO_TOOLS_KEY = 'medlink.lis.demoTools';
function readDemoFlag () { try { return window.localStorage.getItem(DEMO_TOOLS_KEY) === '1'; } catch (e) { return false; } }

export default {
  name: 'LabSettings',
  components: { MisEmulatorPanel },
  mixins: [apiMixin],
  data () {
    return {
      form: {
        reportFinalEnabled: true, reportPreliminaryEnabled: true, reportCitoEnabled: true,
        reportShowQr: true, reportShowPreviousValues: true, reportLanguage: 'uk',
        reportPageSize: 'A4', defaultLabelSize: '30x20', barcodeSymbology: 'Code128',
        messageRetentionDays: 90, connectorLogRetentionDays: 30, labelPrinterPort: 9100,
        moduleBloodGroupJournal: true, bloodGroupTestCodes: 'BLOOD_ABO', bloodGroupJournalOnlyVerified: false, rhTestCodes: 'RH_FACTOR', misOpenUrlTemplate: '', conclusionTemplatesEnabled: true, progressiveRelease: true, resultPublishOn: 'RELEASED'
      },
      publishOptions: [{ label: _tr('Виконано (після видачі)'), value: 'RELEASED' }, { label: _tr('Підписано (після підпису КЕП)'), value: 'SIGNED' }],
      doubleSignOptions: [{ value: 'FIRST_MALIGNANT', label: _tr('Перша злоякісна знахідка пацієнта') }, { value: 'CONSULT', label: _tr('Консультація готових препаратів') }],
      symbologyOptions: [
        { label: _tr('Code 128 (10 знаків mod-10, стандарт)'), value: 'Code128' },
        { label: _tr('EAN-13 (13 знаків)'), value: 'EAN13' },
        { label: 'Code 39', value: 'CODE39' },
        { label: _tr('EAN-8 (історичний Simplex)'), value: 'EAN8' }
      ],
      labelSizeOptions: [
        { label: _tr('30×20 мм (дефолт)'), value: '30x20' },
        { label: _tr('50×25 мм'), value: '50x25' }
      ],
      pageSizeOptions: [
        { label: _tr('A4 (стандартний аркуш)'), value: 'A4' },
        { label: _tr('A5 (компактний бланк)'), value: 'A5' }
      ],
      identificationSchemes: [{ value: 'TUBE_UNIQUE', label: _tr('Унікальний штрихкод на кожну пробірку (типово)') }, { value: 'ORDER_PLUS_SUFFIX', label: _tr('Штрихкод замовлення + суфікс пробірки') }],
      competencyModes: [
        { value: 'OFF', label: _tr('Не перевіряти') },
        { value: 'EXPIRED', label: _tr('Блокувати при простроченому або скасованому допуску') },
        { value: 'STRICT', label: _tr('Верифікація лише з чинним допуском до показника (розділу) і приладу') }
      ],
      demoTools: readDemoFlag(), numerators: null, numeratorRows: {}, logoFile: null, saving: false, testing: false, agentOnline: null, clinicProfiles: [], clinicProfileCode: null, applying: false
    };
  },
  computed: {
    doubleSignModel: {
      get () { return (this.form.pathDoubleSignTypes || '').split(',').filter(Boolean); },
      set (v) { this.form = { ...this.form, pathDoubleSignTypes: (v || []).join(',') }; }
    },
    me () { return this.$store.getters['context/currentEmployee']; },
    employeeOptions () { return (this.$store.state.context.employees || []).map(e => ({ id: e.id, label: e.fullName || e.name || e.caption })); },
    canSendMisReferral () { return getOperationAccessLevel(this.$store.state.context.rights, 'MisReferralCreate') > 0; },
    roleLabel () { return this.$store.getters['context/currentRoleLabel'] || '—'; },
    profileCaption () { const u = this.$store.state.context.user; return u ? u.profileCaption : ''; },
    apiBase () { return API_BASE.startsWith('http') ? API_BASE : window.location.origin + API_BASE; },
    logoSrc () { const b = this.form.logoBase64 || ''; return b.startsWith('data:') ? b : `data:image/png;base64,${b}`; }
  },
  created () { this.load(); this.loadProfiles(); agentStatus().then(s => { this.agentOnline = s.online; }); },
  methods: {
    saveDemoFlag (v) { try { window.localStorage.setItem(DEMO_TOOLS_KEY, v ? '1' : '0'); } catch (e) { } },
    async load () {
      const res = await this.callApi(() => this.$api.labSettings());
      if (res) {
        const rt = res.reportTemplates || {};
        this.form = {
          ...this.form,
          ...res,
          reportFinalEnabled: rt.final !== false,
          reportPreliminaryEnabled: rt.preliminary !== false,
          reportCitoEnabled: rt.cito !== false,
          reportShowQr: rt.showQr !== false,
          reportShowPreviousValues: rt.showPreviousValues !== false,
          reportPageSize: rt.pageSizeA5 ? 'A5' : 'A4',
          defaultLabelSize: rt.labelSize50x25 ? '50x25' : '30x20',
          barcodeSymbology: rt.symbologyEan13 ? 'EAN13' : (rt.symbologyCode39 ? 'CODE39' : (rt.symbologyEan8 ? 'EAN8' : 'Code128'))
        };
      }
      try { this.numerators = await this.$api.numerators(); this.numeratorRows = Array.isArray(this.numerators) ? Object.fromEntries(this.numerators.map(n => [n.name || n.key, n.value || n.current])) : { ...this.numerators }; } catch (e) { this.numerators = null; }
    },
    async save () {
      this.saving = true;
      try {
        const payload = {
          ...this.form,
          criticalEscalationEmployeeId: this.form.criticalEscalationEmployeeId || '',
          misOpenUrlTemplate: this.form.misOpenUrlTemplate || '',
          reportTemplates: {
            final: !!this.form.reportFinalEnabled,
            preliminary: !!this.form.reportPreliminaryEnabled,
            cito: !!this.form.reportCitoEnabled,
            showQr: this.form.reportShowQr !== false,
            showPreviousValues: this.form.reportShowPreviousValues !== false,
            pageSizeA5: this.form.reportPageSize === 'A5',
            labelSize50x25: this.form.defaultLabelSize === '50x25',
            symbologyEan13: this.form.barcodeSymbology === 'EAN13',
            symbologyCode39: this.form.barcodeSymbology === 'CODE39',
            symbologyEan8: this.form.barcodeSymbology === 'EAN8'
          },
          modules: {
            qc: !!this.form.moduleQc,
            reagents: !!this.form.moduleReagents,
            biobank: !!this.form.moduleBiobank,
            microbiology: !!this.form.moduleMicrobiology,
            preanalytics: !!this.form.modulePreanalytics,
            pathology_ext: !!this.form.modulePathologyExt,
            queue: !!this.form.moduleQueue,
            doctorPortal: !!this.form.moduleDoctorPortal,
            clinicPortal: !!this.form.moduleClinicPortal,
            finance: !!this.form.moduleFinance,
            blood_group_journal: this.form.moduleBloodGroupJournal !== false
          }
        };
        const res = await this.$api.saveLabSettings(payload);
        if (res) this.form = { ...this.form, ...res };
        this.notifyOk(_tr('Налаштування збережено'));
        this.$store.commit('context/SET_LAB_SETTINGS', this.form);
        this.$store.dispatch('context/loadMe');
      } catch (e) { this.notifyError(e); } finally { this.saving = false; }
    },
    async saveNumerators () { try { await this.$api.saveNumerators(this.numeratorRows); this.notifyOk(_tr('Нумератори збережено')); } catch (e) { this.notifyError(e); } },
    async loadProfiles () { try { this.clinicProfiles = (await this.$api.clinicProfiles()) || []; } catch (e) { this.clinicProfiles = []; } },
    clinicProfileCaption (code) { const p = this.clinicProfiles.find(x => x.code === code); return p ? p.caption : code; },
    applyProfile () {
      const p = this.clinicProfiles.find(x => x.code === this.clinicProfileCode);
      if (!p) return;
      this.$q.dialog({ title: _tr('Застосувати профіль «{0}»?', [p.caption]), message: p.description + (' ' + _tr('Реквізити лабораторії не змінюються.')), cancel: { label: _tr('Скасувати'), flat: true }, ok: { label: _tr('Застосувати'), color: 'primary' }, persistent: true })
        .onOk(async () => {
          this.applying = true;
          try { const res = await this.$api.applyClinicProfile(p.code); if (res) this.form = { ...this.form, ...res }; this.notifyOk(_tr('Профіль «{0}» застосовано', [p.caption])); this.$store.dispatch('context/loadMe'); } catch (e) { this.notifyError(e); } finally { this.applying = false; }
        });
    },
    readLogo (file) {
      if (!file) return;
      if (file.size > 300 * 1024) { this.$q.notify({ type: 'warning', message: _tr('Файл понад 300 КБ') }); return; }
      const reader = new FileReader();
      reader.onload = () => { this.form.logoBase64 = reader.result; };
      reader.readAsDataURL(file);
    },
    async testPrint () {
      this.testing = true;
      try { await printTest(printerFromSettings(this.form)); this.notifyOk(_tr('Тестову етикетку надіслано на принтер')); this.agentOnline = true; } catch (e) { this.agentOnline = !e.agentUnreachable; this.$q.notify({ type: 'warning', icon: 'print_disabled', message: e.agentUnreachable ? AGENT_UNREACHABLE_MESSAGE : e.message, timeout: 7000 }); } finally { this.testing = false; }
    }
  }
};
</script>
