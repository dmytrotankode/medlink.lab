import { tr as _tr } from '@/i18n';
/**
 * Схеми довідників /dictionaries/{name}: колонки таблиці та поля форми.
 * Типи полів: text, textarea, number, decimal, toggle, color, select{options}, dict{dict,labelField,valueField},
 * chips (масив рядків), json, profileItems (склад профілю), parameterMap.
 */
import { EXCH_TYPES, ANALYZER_CATEGORIES, ROLE } from '../../utils/statuses';

const active = { name: 'isActive', label: _tr('Активний'), type: 'toggle', default: true };
const codeName = [
  { name: 'code', label: _tr('Код'), type: 'text', required: true, col: 4 },
  { name: 'name', label: _tr('Назва'), type: 'text', required: true, col: 8 }
];

export const DICTIONARIES = {
  biomaterials: {
    title: _tr('Біоматеріали'), icon: 'fas fa-tint', description: _tr('Типи біоматеріалу, стабільність, температурний режим, контейнер за замовчуванням'),
    columns: ['code', 'name', 'defaultContainer', 'stabilityHours', 'temperatureRegime', 'isActive'],
    fields: [...codeName,
      { name: 'defaultContainer', label: _tr('Контейнер / пробірка за замовчуванням (код)'), type: 'dict', dict: 'tube-types', labelField: 'name', valueField: 'code', col: 6 },
      { name: 'stabilityHours', label: _tr('Стабільність, год'), type: 'number', col: 3 },
      { name: 'temperatureRegime', label: _tr('Температурний режим'), type: 'select', options: ['+2…+8 °C', '+18…+25 °C', '−20 °C', '−80 °C'], col: 3 },
      active]
  },
  'tube-types': {
    title: _tr('Пробірки'), icon: 'fas fa-vial', description: _tr('Типи пробірок ISO 6710: колір кришки, антикоагулянт, об’єм, порядок забору'),
    columns: ['colorCode', 'code', 'name', 'anticoagulant', 'volumeMl', 'usableVolumeMl', 'maxTestsPerTube', 'orderOfDrawIndex', 'inversionsCount', 'isActive'],
    fields: [...codeName,
      { name: 'colorCode', label: _tr('Колір кришки'), type: 'color', col: 3 },
      { name: 'anticoagulant', label: _tr('Антикоагулянт'), type: 'select', options: ['—', _tr('K2-ЕДТА'), _tr('K3-ЕДТА'), _tr('Na-цитрат 3,2%'), _tr('Na-цитрат 3,8%'), _tr('Li-гепарин'), _tr('Na-гепарин'), _tr('NaF / K-оксалат'), _tr('Гель-активатор згортання'), _tr('Без добавок')], col: 3 },
      { name: 'volumeMl', label: _tr('Об’єм, мл'), type: 'decimal', col: 2 },
      { name: 'orderOfDrawIndex', label: _tr('Порядок забору'), type: 'number', col: 2 },
      { name: 'inversionsCount', label: _tr('Інверсій'), type: 'number', col: 2 },
      { name: 'usableVolumeMl', label: _tr('Корисний об’єм матеріалу, мл'), type: 'decimal', col: 3, hint: _tr('сироватка/плазма/сеча; порожньо — не контролюється') },
      { name: 'maxTestsPerTube', label: _tr('Макс. тестів на пробірку'), type: 'number', col: 3, hint: _tr('порожньо — без обмеження') },
      active]
  },
  'method-types': {
    title: _tr('Методики'), icon: 'fas fa-flask', description: _tr('46 методик дослідження (Simplex): фотометрія, ІФА, ІХЛА, ПЛР…'),
    columns: ['code', 'name', 'isActive'],
    fields: [...codeName, active]
  },
  'analyzer-types': {
    title: _tr('Моделі аналізаторів'), icon: 'fas fa-server', description: _tr('65 профілів приладів з ac_analyzer_type Simplex: протокол обміну, рамкування, шаблон замовлення'),
    columns: ['code', 'name', 'manufacturer', 'category', 'exchType', 'controlSum', 'orderTemplate', 'isActive'],
    fields: [...codeName,
      { name: 'manufacturer', label: _tr('Виробник'), type: 'text', col: 4 },
      { name: 'category', label: _tr('Категорія'), type: 'select', options: ANALYZER_CATEGORIES, col: 4 },
      { name: 'exchType', label: _tr('Протокол обміну (exchType)'), type: 'select', options: EXCH_TYPES, col: 4 },
      { name: 'orderTemplate', label: _tr('Шаблон замовлення (builder)'), type: 'text', col: 4 },
      { name: 'controlSum', label: _tr('Контрольна сума'), type: 'toggle', col: 4 },
      { name: 'fullText', label: _tr('Повнотекстовий режим'), type: 'toggle', col: 4 },
      { name: 'sleepMs', label: _tr('Пауза, мс'), type: 'number', col: 4 },
      { name: 'bopBase64', label: 'BOP (base64)', type: 'text', col: 6 },
      { name: 'eopBase64', label: 'EOP (base64)', type: 'text', col: 6 },
      active]
  },
  tests: {
    title: _tr('Показники'), icon: 'fas fa-list-ol', description: _tr('Лабораторні показники: LOINC, одиниці, тип результату, біоматеріал, методика, delta-check'),
    columns: ['code', 'name', 'unit', 'resultType', 'category', 'biomaterialTypeId', 'tubeTypeId', 'requiredVolumeMl', 'requiresSeparateTube', 'deltaCheckMaxPct', 'requiresManualVerification', 'isQcTracked', 'isActive'],
    fields: [...codeName,
      { name: 'shortName', label: _tr('Коротка назва'), type: 'text', col: 4 },
      { name: 'nameEn', label: _tr('Назва англійською (для бланка en)'), type: 'text', col: 8 },
      { name: 'loincCode', label: 'LOINC', type: 'text', col: 4 },
      { name: 'category', label: _tr('Категорія'), type: 'text', col: 4 },
      { name: 'unit', label: _tr('Одиниця'), type: 'text', col: 3 },
      { name: 'decimalPlaces', label: _tr('Знаків після коми'), type: 'number', col: 3, default: 2 },
      { name: 'resultType', label: _tr('Тип результату'), type: 'select', options: ['NUMERIC', 'TEXT', 'DROPDOWN', 'CALCULATED'], col: 3, default: 'NUMERIC' },
      { name: 'price', label: _tr('Ціна, грн'), type: 'decimal', col: 3 },
      { name: 'dropdownOptions', label: _tr('Варіанти (DROPDOWN)'), type: 'chips', col: 6, showIf: f => f.resultType === 'DROPDOWN' },
      { name: 'formula', label: _tr('Формула (CALCULATED)'), type: 'text', col: 6, showIf: f => f.resultType === 'CALCULATED', hint: _tr('Коди показників, + − * / ^, дужки; ROUND(x; 2), MIN, MAX, ABS, SQRT, POW; вік — AGE, стать — MALE / FEMALE. Десяткова крапка. Напр.: ROUND(CHOL - HDL - TG / 2.2; 2)') },
      { name: 'labSectionId', label: _tr('Підрозділ лабораторії'), type: 'dict', dict: 'sections', required: true, col: 6, hint: _tr('Обов’язковий: за підрозділом визначаються журнал, допуски та маршрутизація') },
      { name: 'biomaterialTypeId', label: _tr('Біоматеріал'), type: 'dict', dict: 'biomaterials', col: 6 },
      { name: 'methodId', label: _tr('Методика'), type: 'dict', dict: 'method-types', col: 6 },
      { name: 'tubeTypeId', label: _tr('Тара (пробірка/контейнер)'), type: 'dict', dict: 'tube-types', col: 6 },
      { name: 'requiredVolumeMl', label: _tr('Потрібний об’єм матеріалу, мл'), type: 'decimal', col: 3 },
      { name: 'parentTestCode', label: _tr('Група (батьківський показник)'), type: 'text', col: 6, guideId: 'dicttests-parent', hint: _tr('Два рівні: код показника-групи. Замовлення групи розгортається в підпоказники') },
      { name: 'maxTestsPerTube', label: _tr('Макс. тестів у пробірці'), type: 'number', col: 3 },
      { name: 'requiresSeparateTube', label: _tr('Окрема пробірка'), type: 'toggle', col: 3 },
      { name: 'tubeCompatibilityGroup', label: _tr('Група сумісності тари'), type: 'text', col: 3, hint: _tr('однакова група — можна в одну пробірку') },
      { name: 'deltaCheckMaxPct', label: _tr('Delta-check, % (поріг)'), type: 'decimal', col: 3 },
      { name: 'deltaCheckHours', label: _tr('Delta-check, год'), type: 'number', col: 3, default: 72 },
      { name: 'requiresManualVerification', label: _tr('Потребує ручної верифікації'), type: 'toggle', col: 3 },
      { name: 'isQcTracked', label: _tr('Під ВКЯ'), type: 'toggle', col: 3 },
      { name: 'executionWeekdays', label: _tr('Дні постановки (1 пн … 7 нд, через кому)'), type: 'text', col: 4, guideId: 'dicttests-weekdays', hint: _tr('Напр. 2 — щовівторка; порожньо — щодня. Впливає на планову дату готовності') },
      { name: 'turnaroundHours', label: _tr('Строк виконання, год'), type: 'number', col: 3, guideId: 'dicttests-tat', hint: _tr('Для планової дати готовності; порожньо — 24 год') },
      active]
  },
  profiles: {
    title: _tr('Послуги (профілі)'), icon: 'fas fa-medical-services', description: _tr('Послуга прайсу MedLink (org_organization_service) + лабораторні атрибути: набір показників, TAT, підготовка'),
    sourceHint: _tr('Джерело: прайс послуг MedLink (org_organization_service). Назва та ціна послуги редагуються в МІС і тут лише для читання; код eHealth — з каталогу ehe_service_catalog_service.'),
    columns: ['code', 'name', 'category', 'turnaroundHours', 'price', 'itemsCount', 'organizationServiceId', 'isActive'],
    fields: [
      { name: 'organizationServiceId', label: _tr('Послуга прайсу MedLink (org_organization_service)'), type: 'text', col: 4, readonly: true, hint: _tr('призначається МІС') },
      { name: 'code', label: _tr('Код'), type: 'text', required: true, col: 3 },
      { name: 'name', label: _tr('Назва'), type: 'text', required: true, col: 5, readonlyIf: f => !!f.organizationServiceId },
      { name: 'nameEn', label: _tr('Назва англійською (для бланка en)'), type: 'text', col: 12 },
      { name: 'category', label: _tr('Категорія'), type: 'select', options: [_tr('Гематологія'), _tr('Біохімія'), _tr('Гормони'), _tr('Імунологія'), _tr('Коагулологія'), _tr('Загальноклінічні'), _tr('Мікробіологія'), _tr('ПЛР'), _tr('Інше')], allowCustom: true, col: 4 },
      { name: 'turnaroundHours', label: _tr('TAT, год'), type: 'number', col: 3, default: 24 },
      { name: 'price', label: _tr('Ціна, грн (з МІС)'), type: 'decimal', col: 3, readonlyIf: f => !!f.organizationServiceId },
      { name: 'fastingRequired', label: _tr('Натще'), type: 'toggle', col: 2 },
      { name: 'items', label: _tr('Показники профілю'), type: 'profileItems', col: 12 },
      active]
  },
  'reflex-rules': {
    title: _tr('Reflex-правила'), icon: 'fas fa-random', description: _tr('Автододавання тестів: TSH > 4 → FT4, PSA > 4 → fPSA, Glucose > 11 → HbA1c'),
    columns: ['triggerTestCode', 'conditionOperator', 'thresholdValue', 'reflexTestCode', 'autoApprove', 'requiresSameSample', 'description', 'isActive'],
    fields: [
      { name: 'triggerTestCode', label: _tr('Тригерний тест'), type: 'dict', dict: 'tests', labelField: 'code', valueField: 'code', required: true, col: 4 },
      { name: 'conditionOperator', label: _tr('Умова'), type: 'select', options: ['<', '<=', '>', '>=', '==', 'OUT_OF_RANGE', 'CRITICAL'], required: true, col: 4, default: '>' },
      { name: 'thresholdValue', label: _tr('Поріг'), type: 'decimal', col: 4 },
      { name: 'reflexTestCode', label: _tr('Reflex-тест'), type: 'dict', dict: 'tests', labelField: 'code', valueField: 'code', required: true, col: 4 },
      { name: 'autoApprove', label: _tr('Автопідтвердження'), type: 'toggle', col: 4 },
      { name: 'requiresSameSample', label: _tr('Та сама проба'), type: 'toggle', col: 4, default: true },
      { name: 'description', label: _tr('Опис'), type: 'textarea', col: 12 },
      active]
  },
  organisms: {
    title: _tr('Мікроорганізми'), icon: 'fas fa-disease', description: _tr('Довідник мікроорганізмів (рід, вид, грам)'),
    columns: ['code', 'name', 'genus', 'gramStain', 'eucastGroup', 'isActive'],
    fields: [...codeName,
      { name: 'genus', label: _tr('Рід'), type: 'text', col: 4 },
      { name: 'gramStain', label: _tr('Грам'), type: 'select', options: [_tr('Грам+'), _tr('Грам−'), _tr('Гриби'), _tr('Інше')], col: 4 },
      { name: 'eucastGroup', label: _tr('Група EUCAST'), type: 'text', col: 4 },
      active]
  },
  antibiotics: {
    title: _tr('Антибіотики'), icon: 'fas fa-pills', description: _tr('Антибіотики для антибіотикограми (код, клас, диск)'),
    columns: ['code', 'name', 'antibioticClass', 'diskContent', 'isActive'],
    fields: [...codeName,
      { name: 'antibioticClass', label: _tr('Клас'), type: 'text', col: 6 },
      { name: 'diskContent', label: _tr('Вміст диска (мкг)'), type: 'text', col: 6 },
      active]
  },
  'eucast-breakpoints': {
    title: 'EUCAST breakpoints', icon: 'fas fa-ruler-horizontal', description: _tr('Пороги S/I/R за зоною (мм) та МІК (мг/л) для пари організм–антибіотик'),
    columns: ['organismGroup', 'antibioticId', 'zoneS', 'zoneR', 'micS', 'micR', 'version', 'isActive'],
    fields: [
      { name: 'organismGroup', label: _tr('Група організмів / організм'), type: 'text', required: true, col: 6 },
      { name: 'antibioticId', label: _tr('Антибіотик'), type: 'dict', dict: 'antibiotics', required: true, col: 6 },
      { name: 'zoneS', label: _tr('Зона S ≥, мм'), type: 'decimal', col: 3 },
      { name: 'zoneR', label: _tr('Зона R <, мм'), type: 'decimal', col: 3 },
      { name: 'micS', label: _tr('МІК S ≤'), type: 'decimal', col: 3 },
      { name: 'micR', label: _tr('МІК R >'), type: 'decimal', col: 3 },
      { name: 'version', label: _tr('Версія EUCAST'), type: 'text', col: 4, default: 'v14.0' },
      active]
  },
  departments: {
    title: _tr('Відділення'), icon: 'fas fa-hospital', description: _tr('Підрозділи MedLink (org_department) + вид підрозділу для ЛІС (lab_department_settings): лабораторія, пункт забору, клінічне, філія'),
    columns: ['code', 'name', 'labKind', 'departmentTypeName', 'address', 'phone', 'isActive'],
    fields: [...codeName,
      { name: 'labKind', label: _tr('Вид для ЛІС'), type: 'select', options: [{ value: 'LABORATORY', label: _tr('Лабораторія') }, { value: 'COLLECTION_POINT', label: _tr('Пункт забору') }, { value: 'CLINICAL', label: _tr('Клінічне відділення') }, { value: 'BRANCH', label: _tr('Філія') }], required: true, col: 6, default: 'CLINICAL' },
      { name: 'phone', label: _tr('Телефон'), type: 'text', col: 6 },
      { name: 'address', label: _tr('Адреса'), type: 'text', col: 12 },
      active]
  },
  employees: {
    title: _tr('Співробітники'), icon: 'fas fa-users', description: _tr('Співробітники MedLink (org_employee + cmn_person) + роль у ЛІС (lab_employee_settings)'),
    columns: ['fullName', 'position', 'labRoles', 'departmentId', 'phone', 'isActive'],
    fields: [
      { name: 'fullName', label: _tr('ПІБ'), type: 'text', required: true, col: 6 },
      { name: 'position', label: _tr('Посада'), type: 'text', col: 6 },
      { name: 'labRoles', label: _tr('Лабораторні ролі'), type: 'multiSelect', options: Object.keys(ROLE).map(k => ({ value: k, label: ROLE[k] })), col: 6 },
      { name: 'departmentId', label: _tr('Відділення'), type: 'dict', dict: 'departments', col: 6 },
      { name: 'phone', label: _tr('Телефон'), type: 'text', col: 6 },
      { name: 'email', label: 'E-mail', type: 'text', col: 6 },
      { name: 'identityLogin', label: _tr('Логін Identity'), type: 'text', col: 6, showIf: f => !f.identityLinked, hint: _tr('Якщо такий логін уже є на сервері ідентифікації, лабораторія прив’яже його і не створить другий обліковий запис. Другий фактор не використовується.') },
      { name: 'identityPassword', label: _tr('Пароль Identity'), type: 'password', col: 6, showIf: f => !f.identityLinked, hint: _tr('Лише для нового облікового запису. Для наявного логіна пароль не змінюється і може бути порожнім.') },
      { name: 'allowedDepartmentIds', label: _tr('Доступні підрозділи (порожньо — уся організація)'), type: 'dictMulti', dict: 'departments', col: 12 },
      active]
  },
  'path-methods': {
    title: _tr('Методики забарвлення та ІГХ'), icon: 'fas fa-microscope', description: _tr('Гістологічні та цитологічні забарвлення, ІГХ-антитіла; ціна скельця (0 — входить у вартість блока)'),
    columns: ['code', 'name', 'isIhc', 'price', 'isActive'],
    fields: [...codeName,
      { name: 'isIhc', label: _tr('ІГХ-антитіло'), type: 'toggle', col: 4 },
      { name: 'price', label: _tr('Ціна, грн'), type: 'decimal', col: 4 },
      active]
  },
  'path-material-types': {
    title: _tr('Типи матеріалу та строки'), icon: 'fas fa-vial', description: _tr('Тип матеріалу: строк у робочих днях, група послуг, базова ціна'),
    columns: ['code', 'name', 'slaDays', 'serviceGroup', 'basePrice', 'isActive'],
    fields: [...codeName,
      { name: 'slaDays', label: _tr('Строк, робочих днів'), type: 'number', col: 4 },
      { name: 'serviceGroup', label: _tr('Група послуг'), type: 'text', col: 4 },
      { name: 'basePrice', label: _tr('Базова ціна, грн'), type: 'decimal', col: 4 },
      active]
  },
  'path-fixatives': {
    title: _tr('Фіксатори'), icon: 'fas fa-flask', description: _tr('Фіксатори з мінімальною та максимальною тривалістю фіксації'),
    columns: ['name', 'minHours', 'maxHours', 'isActive'],
    fields: [
      { name: 'name', label: _tr('Назва'), type: 'text', required: true, col: 6 },
      { name: 'minHours', label: _tr('Мінімум, год'), type: 'number', col: 3 },
      { name: 'maxHours', label: _tr('Максимум, год'), type: 'number', col: 3 },
      active]
  },
  'path-reject-reasons': {
    title: _tr('Причини відмови в прийомі матеріалу'), icon: 'fas fa-ban', description: _tr('Причини, з яких матеріал не приймається на патоморфологічне дослідження'),
    columns: ['code', 'name', 'isActive'],
    fields: [...codeName, active]
  },
  'path-templates': {
    title: _tr('Шаблони макро- та мікроопису'), icon: 'fas fa-file-medical-alt', description: _tr('Шаблони опису за органом і видом матеріалу для заключень'),
    columns: ['name', 'macro', 'micro', 'isActive'],
    fields: [
      { name: 'name', label: _tr('Орган · вид матеріалу'), type: 'text', required: true, col: 12 },
      { name: 'macro', label: _tr('Макроопис'), type: 'textarea', col: 12 },
      { name: 'micro', label: _tr('Мікроопис'), type: 'textarea', col: 12 },
      active]
  },
  'path-rooms': {
    title: _tr('Приміщення зберігання'), icon: 'fas fa-archive', description: _tr('Приміщення архіву блоків і скелець'),
    columns: ['code', 'name', 'isActive'],
    fields: [...codeName, active]
  },
  'path-ihc-rules': {
    title: _tr('Правила автозамовлення ІГХ'), icon: 'fas fa-project-diagram', description: _tr('Діапазон топографії МКХ-О (наприклад, C50–C50.9) і морфологія → панель ІГХ-маркерів'),
    columns: ['topoFrom', 'topoTo', 'morphCodes', 'panel', 'why', 'isActive'],
    fields: [
      { name: 'topoFrom', label: _tr('Топографія: початок діапазону'), type: 'text', required: true, col: 3, hint: _tr('наприклад, C50') },
      { name: 'topoTo', label: _tr('Топографія: кінець діапазону'), type: 'text', required: true, col: 3, hint: _tr('наприклад, C50.9') },
      { name: 'morphCodes', label: _tr('Морфологія (коди через кому)'), type: 'text', col: 6, hint: _tr('наприклад, 8500/3, 8520/3') },
      { name: 'panel', label: _tr('Панель маркерів'), type: 'text', required: true, col: 12 },
      { name: 'why', label: _tr('Обґрунтування'), type: 'textarea', col: 12 },
      active]
  },
  'path-cytology': {
    title: _tr('Цитологія: матеріали, адекватність, категорії'), icon: 'fas fa-dna', description: _tr('Види матеріалу, оцінка адекватності, категорії висновку; категорія може вимагати повідомлення направнику'),
    columns: ['kind', 'code', 'name', 'isHigh', 'isNormal', 'materials', 'sortOrder', 'isActive'],
    fields: [
      { name: 'kind', label: _tr('Вид позиції'), type: 'select', required: true, col: 4, options: [{ value: 'MATERIAL', label: _tr('Вид матеріалу') }, { value: 'ADEQUACY', label: _tr('Адекватність') }, { value: 'CATEGORY', label: _tr('Категорія висновку') }] },
      { name: 'code', label: _tr('Код'), type: 'text', required: true, col: 4 },
      { name: 'sortOrder', label: _tr('Порядок'), type: 'number', col: 4 },
      { name: 'name', label: _tr('Назва'), type: 'text', required: true, col: 12 },
      { name: 'isHigh', label: _tr('Потребує повідомлення направнику'), type: 'toggle', col: 4, showIf: f => f.kind === 'CATEGORY' },
      { name: 'isNormal', label: _tr('Нормальна категорія'), type: 'toggle', col: 4, showIf: f => f.kind === 'CATEGORY' },
      { name: 'materials', label: _tr('Коди видів матеріалу через кому (порожньо — для всіх)'), type: 'text', col: 12, showIf: f => f.kind === 'CATEGORY' },
      active]
  },
  'path-prices': {
    title: _tr('Тарифи патоморфології'), icon: 'fas fa-coins', description: _tr('Вирізка (перший та наступні блоки), ІГХ, консультація, терміновість, цитологія; значення за замовчуванням, прайс розрахунків може їх перевизначити'),
    columns: ['name', 'amount', 'isActive'],
    fields: [
      { name: 'code', label: _tr('Тариф'), type: 'select', required: true, col: 6, readonlyIf: f => !!f.id, options: [
        { value: 'FIRST_BLOCK', label: _tr('Вирізка: перший блок') }, { value: 'NEXT_BLOCK', label: _tr('Вирізка: кожен наступний блок') }, { value: 'IHC', label: _tr('ІГХ-маркер (типова ціна)') },
        { value: 'CONSULT_SLIDE', label: _tr('Консультація: за скельце') }, { value: 'CITO', label: _tr('Надбавка за терміновість') }, { value: 'CYTO_SLIDE', label: _tr('Цитологія: скельце') }, { value: 'IHC_EXTRA_DAYS', label: _tr('ІГХ: додаткові робочі дні') }] },
      { name: 'name', label: _tr('Назва'), type: 'text', required: true, col: 6 },
      { name: 'amount', label: _tr('Значення (грн або дні)'), type: 'decimal', col: 6 },
      active]
  },
  'test-synonyms': {
    title: _tr('Синоніми показників'), icon: 'fas fa-spell-check', description: _tr('Альтернативні назви показників для пошуку в направленнях: «глікований гемоглобін» знаходить HbA1c'),
    columns: ['testCode', 'synonym', 'language', 'isActive'],
    fields: [
      { name: 'testCode', label: _tr('Показник'), type: 'dict', dict: 'tests', labelField: 'code', valueField: 'code', required: true, col: 6 },
      { name: 'synonym', label: _tr('Синонім'), type: 'text', required: true, col: 6 },
      { name: 'language', label: _tr('Мова'), type: 'select', col: 4, default: 'uk', options: [{ value: 'uk', label: _tr('Українська') }, { value: 'en', label: 'English' }, { value: 'ru', label: _tr('Російська') }] },
      active]
  },
  'work-calendar': {
    title: _tr('Виробничий календар'), icon: 'fas fa-calendar-alt', description: _tr('Святкові дні в будні та робочі суботи/неділі: впливають на строки виконання (наприклад, патоморфології)'),
    columns: ['day', 'kind', 'name', 'isActive'],
    fields: [
      { name: 'day', label: _tr('Дата'), type: 'date', required: true, col: 4 },
      { name: 'kind', label: _tr('Вид дня'), type: 'select', required: true, col: 4, default: 'HOLIDAY', options: [{ value: 'HOLIDAY', label: _tr('Вихідний (свято в будній день)') }, { value: 'WORKDAY', label: _tr('Робочий (перенесення на вихідний)') }] },
      { name: 'name', label: _tr('Назва'), type: 'text', col: 4 },
      active]
  },
  'reagent-items': {
    title: _tr('Номенклатура реагентів'), icon: 'fas fa-prescription-bottle', description: _tr('Довідник реагентів окремо від лотів: назва, виробник, каталожний номер, показник, мінімальний запас'),
    columns: ['code', 'name', 'manufacturer', 'catalogNumber', 'testCode', 'minimumTests', 'isActive'],
    fields: [...codeName,
      { name: 'manufacturer', label: _tr('Виробник'), type: 'text', col: 4 },
      { name: 'catalogNumber', label: _tr('Каталожний номер'), type: 'text', col: 4 },
      { name: 'unit', label: _tr('Одиниця обліку'), type: 'text', col: 4, hint: _tr('тест, мл, набір') },
      { name: 'testCode', label: _tr('Показник'), type: 'dict', dict: 'tests', labelField: 'code', valueField: 'code', col: 6 },
      { name: 'storage', label: _tr('Зберігання'), type: 'text', col: 3, hint: '+2…+8 °C' },
      { name: 'minimumTests', label: _tr('Мін. запас, тестів'), type: 'number', col: 3, default: 50 },
      active]
  },
  units: {
    title: _tr('Одиниці виміру'), icon: 'fas fa-ruler', description: _tr('Одиниці результатів показників і норм: ммоль/л, мг/дл, Од/л; величина та система (SI / традиційна)'),
    columns: ['code', 'name', 'fullName', 'dimension', 'systemKind', 'sortOrder', 'isActive'],
    fields: [{ name: 'code', label: _tr('Код'), type: 'text', required: true, col: 4, readonlyIf: f => !!f.id, hint: _tr('Код не змінюється після створення') }, codeName[1],
      { name: 'fullName', label: _tr('Повна назва'), type: 'text', col: 6 },
      { name: 'dimension', label: _tr('Величина'), type: 'select', col: 3, default: 'OTHER', options: [
        { value: 'CONC_SUBSTANCE', label: _tr('Кількість речовини') }, { value: 'CONC_MASS', label: _tr('Маса') }, { value: 'ENZYME', label: _tr('Активність ферменту') }, { value: 'CELLS', label: _tr('Клітини') },
        { value: 'PERCENT', label: _tr('Відсотки') }, { value: 'RATIO', label: _tr('Співвідношення') }, { value: 'TIME', label: _tr('Час') }, { value: 'PRESSURE', label: _tr('Тиск') }, { value: 'DIMENSIONLESS', label: _tr('Безрозмірна') }, { value: 'OTHER', label: _tr('Інша') }] },
      { name: 'systemKind', label: _tr('Система'), type: 'select', col: 3, default: 'OTHER', options: [{ value: 'SI', label: 'SI' }, { value: 'TRADITIONAL', label: _tr('Традиційна') }, { value: 'OTHER', label: _tr('Інша') }] },
      { name: 'sortOrder', label: _tr('Порядок'), type: 'number', col: 3, default: 100 },
      active]
  },
  'unit-conversions': {
    title: _tr('Перерахунок одиниць'), icon: 'fas fa-exchange-alt', description: _tr('Правила перерахунку результату показника з однієї одиниці в іншу: до = від × множник + зсув'),
    columns: ['testCode', 'fromUnitId', 'toUnitId', 'factor', 'offset', 'note', 'isActive'],
    fields: [
      { name: 'testCode', label: _tr('Показник'), type: 'dict', dict: 'tests', labelField: 'code', valueField: 'code', required: true, col: 6 },
      { name: 'fromUnitId', label: _tr('З одиниці'), type: 'dict', dict: 'units', labelField: 'name', valueField: 'id', required: true, col: 3 },
      { name: 'toUnitId', label: _tr('В одиницю'), type: 'dict', dict: 'units', labelField: 'name', valueField: 'id', required: true, col: 3 },
      { name: 'factor', label: _tr('Множник'), type: 'decimal', col: 4, default: 1, hint: _tr('не нуль') },
      { name: 'offset', label: _tr('Зсув'), type: 'decimal', col: 4, default: 0 },
      { name: 'note', label: _tr('Примітка'), type: 'text', col: 4 },
      active]
  },
  'age-groups': {
    title: _tr('Вікові групи'), icon: 'fas fa-baby', description: _tr('Вікові групи для референтних норм: межі включно, в днях, місяцях або роках'),
    columns: ['code', 'name', 'ageFrom', 'ageTo', 'ageUnit', 'sortOrder', 'isActive'],
    fields: [...codeName,
      { name: 'ageFrom', label: _tr('Вік від'), type: 'decimal', col: 3, default: 0 },
      { name: 'ageTo', label: _tr('Вік до'), type: 'decimal', col: 3, default: 120 },
      { name: 'ageUnit', label: _tr('Одиниця віку'), type: 'select', required: true, col: 3, default: 'YEARS', options: [{ value: 'DAYS', label: _tr('Дні') }, { value: 'MONTHS', label: _tr('Місяці') }, { value: 'YEARS', label: _tr('Роки') }] },
      { name: 'sortOrder', label: _tr('Порядок'), type: 'number', col: 3, default: 100 },
      active]
  },
  'rejection-reasons': {
    title: _tr('Причини браку'), icon: 'fas fa-ban', description: _tr('Причини відбракування проби чи результату: забір, якість матеріалу, ідентифікація, транспортування, аналітика'),
    columns: ['code', 'name', 'category', 'requiresRecollection', 'sortOrder', 'isActive'],
    fields: [...codeName,
      { name: 'category', label: _tr('Категорія'), type: 'select', col: 4, default: 'OTHER', options: [
        { value: 'COLLECTION', label: _tr('Забір') }, { value: 'SAMPLE_QUALITY', label: _tr('Якість матеріалу') }, { value: 'IDENTIFICATION', label: _tr('Ідентифікація') },
        { value: 'TRANSPORT', label: _tr('Транспортування') }, { value: 'ANALYTIC', label: _tr('Аналітика') }, { value: 'OTHER', label: _tr('Інше') }] },
      { name: 'requiresRecollection', label: _tr('Потрібен повторний забір'), type: 'toggle', default: true },
      { name: 'sortOrder', label: _tr('Порядок'), type: 'number', col: 4, default: 100 },
      active]
  },
  'cancel-reasons': {
    title: _tr('Причини відмови'), icon: 'fas fa-times-circle', description: _tr('Причини відмови від направлення або його скасування: пацієнт, лікар, лабораторія, оплата'),
    columns: ['code', 'name', 'category', 'sortOrder', 'isActive'],
    fields: [...codeName,
      { name: 'category', label: _tr('Категорія'), type: 'select', col: 4, default: 'OTHER', options: [
        { value: 'PATIENT', label: _tr('Пацієнт') }, { value: 'DOCTOR', label: _tr('Лікар') }, { value: 'LABORATORY', label: _tr('Лабораторія') },
        { value: 'PAYMENT', label: _tr('Оплата') }, { value: 'ADMIN', label: _tr('Адміністративна') }, { value: 'OTHER', label: _tr('Інше') }] },
      { name: 'sortOrder', label: _tr('Порядок'), type: 'number', col: 4, default: 100 },
      active]
  }
};

export const DICTIONARY_LIST = Object.keys(DICTIONARIES).map(k => ({ name: k, ...DICTIONARIES[k] }));

export function columnLabel (dict, col) {
  const f = (dict.fields || []).find(x => x.name === col);
  if (f) return f.label;
  return { itemsCount: _tr('Показників'), colorCode: _tr('Колір'), biomaterialTypeId: _tr('Біоматеріал'), departmentId: _tr('Відділення'), antibioticId: _tr('Антибіотик'), departmentTypeName: _tr('Тип підрозділу MedLink'), fromUnitId: _tr('З одиниці'), toUnitId: _tr('В одиницю') }[col] || col;
}
