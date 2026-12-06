import { tr as _tr } from '@/i18n';
import { getOperationAccessLevel } from '../services/securityService';

export const ROUTE_MODULES = {
  'lab-qc': 'qc',
  'lab-qc-iso': 'qc',
  'lab-eqa': 'qc',
  'lab-reagents': 'reagents',
  'lab-biobank': 'biobank',
  'lab-microbiology': 'microbiology',
  'lab-culture-card': 'microbiology',
  'lab-micro-tools': 'microbiology',
  'lab-antibiogram': 'microbiology',
  'lab-epi-signals': 'microbiology',
  'lab-stock': 'reagents',
  'lab-finance': 'finance',
  'lab-courier-routes': 'preanalytics',
  'lab-courier-scan': 'preanalytics',
  'lab-downtime': 'preanalytics',
  'lab-work-racks': 'preanalytics',
  'lab-preanalytics-setup': 'preanalytics',
  'lab-biobank-retention': 'biobank',
  'lab-blood-group-journal': 'blood_group_journal',
  'lab-queue': 'queue',
  'lab-partner-access': ['doctorPortal', 'clinicPortal'],
  'lab-path-analytics': 'pathology_ext'
};

export const ROUTE_OPERATIONS = {
  'lab-orders': 'OrdersRead',
  'lab-order-card': 'OrdersRead',
  'lab-patients': ['PatientCreate', 'PatientUpdate', 'PatientDuplicatesRead'],
  'lab-workstation': 'ResultsRead',
  'lab-validation': 'ResultsRead',
  'lab-verification': 'ResultsRead',
  'lab-critical-journal': 'ResultsRead', // журнал критичних значень (рішення 2 наради з ХОКЛ)
  'lab-calibration': 'CalibrationsRead',
  'lab-quality': ['CompetenciesRead', 'SopsRead'],
  'lab-nonconformities': 'NonconformityRead', // журнал невідповідностей і CAPA (FR-GAP-034)
  // ВКЯ розширений (пакет 3.2): читання ВКЯ без окремого права, тож сторінки видно тим, хто має хоч одну дію розділу
  'lab-qc-iso': ['QcTeaManage', 'QcRulesApply', 'QcUncertaintyManage', 'QcRiskManage', 'QcEventManage', 'QcSign', 'QcLotAccept'],
  'lab-eqa': ['EqaManage', 'EqaResultEnter', 'EqaEvaluate', 'ComparabilityManage', 'MethodValidationManage'],
  'lab-result-access': ['ResultAccessLogRead', 'ConfidentialResultsIssue'], // журнал доступу і видача кодованого результату (FR-GAP-004/005)
  'lab-microbiology': 'ResultsRead',
  'lab-culture-card': 'ResultsRead',
  // Обладнання й склад (пакет 3.3): читання без окремого права (як прилади й реагенти), тож сторінки видно тим, хто має хоч одну дію розділу
  'lab-micro-tools': 'ResultsRead',
  'lab-stock': ['StockManage', 'StockMovement'],
  'lab-equipment': ['EquipmentManage', 'EquipmentEventCreate'],
  'lab-plate-assays': ['PlateAssaySettings', 'PlateAssayRun'],
  // Платформа (пакет 3.10): лише адміністратор (права MonitoringRead, DbMaintenanceManage, SystemUpdateManage, LegacyMigrationManage, FleetCheckRun); звернення до підтримки — будь-який співробітник
  'lab-monitoring': 'MonitoringRead',
  'lab-admin-db': 'DbMaintenanceManage',
  'lab-admin-updates': 'SystemUpdateManage',
  'lab-admin-licensing': 'SystemUpdateManage',
  'lab-admin-terralab': 'LegacyMigrationManage',
  'lab-admin-fleet': 'FleetCheckRun',
  // Маршрути й ресурси (пакет 3.8): перегляд без окремого права, тож сторінки видно тим, хто має хоч одну дію розділу
  'lab-service-resources': 'ServiceResourceManage',
  'lab-route-maps': ['RouteManage', 'RouteControl', 'RouteAnalyticsExport'],
  'lab-utilization': 'UtilizationRead',
  'lab-analytics-tat': 'ReportsRead',
  'lab-kpi': ['AnalyticsKpiView', 'AnalyticsEconomicsView'],
  'lab-antibiogram': 'MicrobiologyAntibiogramView',
  'lab-epi-signals': 'EpiSignalsView',
  'lab-analyzer-messages': 'ResultsRead',
  'lab-audit': 'ReportsRead',
  'lab-analyzer-services': 'MisCatalogRead',
  'lab-mis-operations': 'MisReferralsRead',
  'lab-mail-cards': 'MailCardsRead', // пошта направлень (РМК), пакет 3.6
  'lab-cito-live': 'OrdersRead', // CITO КДЛ наживо (строк, залишок, прострочені)
  'lab-mass-casualty': 'OrdersRead', // масове надходження: черга тимчасових карток
  'lab-districts': 'FinanceReportsRead', // районні лікарні: обсяги, доставка, брак, акт
  'lab-stand-console': 'StandConsoleManage', // пульт показу (лише якщо ввімкнено на сервері)
  'lab-dispatch': 'DispatchRead', // диспетчерський пост (ТЗ: адміністратор, лікар-лаборант, фельдшер-лаборант, завідувач); налаштування панелей — DispatchConfigure
  'lab-admin-access': 'AccessRulesManage', // права за підрозділами, звітами, довідниками, групами функцій
  'lab-incoming-referrals': 'DistributionRead',
  'lab-ehealth-callback': 'EhealthSessionCallback',
  'lab-ehealth-return': 'EhealthSessionCallback',
  'lab-ehealth': 'EhealthSubmissionsRead',
  'lab-referrals': 'ReferralsRead',
  'lab-report-templates': 'ReportTemplatesRead',
  'lab-critical-values': 'ResultsRead',
  'lab-blood-group-journal': 'BloodGroupJournalRead',
  'lab-work': 'ReportsRead',
  'lab-notifications': 'NotificationsRead',
  'lab-reports': 'ReportsRead',
  // Звіти й документи (пакет 3.4)
  'lab-report-tools': ['ReportBatchIssue', 'ReportDeliverySettings', 'ReportSchedules', 'LabelTemplates', 'ReportsRead'],
  'lab-documents': ['DocumentsEdit', 'ReportTemplatesRead'],
  'lab-conclusion-templates': 'ConclusionTemplatesRead',
  'lab-finance': ['PreauthRead', 'CashRead', 'FinanceReportsRead', 'PerformerSettlementsRead', 'DiscountManage'],
  'lab-courier-routes': ['PreanalyticsRead', 'CourierCheckpointScan', 'ManifestRouteAssign'],
  // Преаналітика-хвиля (пакет 3.5): сторінки видно тим, хто має хоч одну дію розділу
  'lab-courier-scan': ['CourierSync', 'CourierCheckpointScan'],
  'lab-downtime': ['DowntimeBackdatedEntry', 'DowntimeReconcile', 'ReserveBarcodeIssue', 'OfflineSyncManage'],
  'lab-work-racks': ['WorkRackManage'],
  'lab-preanalytics-setup': ['CollectionPointEdit'],
  'lab-biobank-retention': ['RetentionPolicyManage', 'SampleDisposalAct'],
  'lab-queue': ['QueueTicketsRead', 'QueueSetupRead'],
  'lab-partner-access': 'PartnerKeysRead',
  'lab-integrations': 'IntegrationsRead',
  'lab-path-intake': 'PathologyRead',
  'lab-path-cases': 'PathologyRead',
  'lab-cyto-cases': 'PathologyRead',
  'lab-path-cito': 'PathologyRead',
  'lab-path-case': 'PathologyRead',
  'lab-path-slide-viewer': 'PathologyRead',
  'lab-path-archive': 'PathologyRead',
  'lab-path-analytics': 'PathologyJournalRead',
  'lab-path-dictionaries': ['PathologyRead', 'PathologyIcdoEdit'], // довідники патоморфології: перегляд — патолог, гістолог, реєстратор ПГД; редагування (МКХ-О) — адміністратор
  'lab-admin-tools': ['RecycleBinManage', 'NumeratorUpdate', 'LabSettingsUpdate'], // кошик, нумератори й кольори статусів (пакет 3.9)
  // Пункти, які раніше були відкриті всім (28.11.2026): права — існуючі операції сторінки. Довідники (lab-dictionary), дашборд, мої налаштування і звернення до підтримки
  // свідомо без гейта: читання довідників (DictionariesRead) мають усі 16 ролей, а підтримка і особисті налаштування потрібні кожному співробітнику.
  'lab-order-matrix': 'OrderCreate',
  'lab-phlebotomy': ['OrderCollect', 'SampleCollect'],
  'lab-reception': ['SampleReceive', 'OrderReceive'], // прийом проб у лабораторії — лаборант (медсестра забору прийому не бачить)
  'lab-section-journal': ['JournalEntryStatusChange', 'SectionJournalExport'],
  'lab-registration-journals': ['JournalEntryStatusChange', 'SectionJournalExport', 'SectionUpdate'],
  'lab-logistics': ['TransportContainersRead', 'ManifestCreate'],
  'lab-clients': 'OrdersRead',
  'lab-send-out': ['SendOutDispatch', 'SendOutResultEnter'],
  'lab-qc': ['QcMaterialCreate', 'QcResultAdd'],
  'lab-biobank': ['BiobankPlace', 'BiobankRetrieve', 'BiobankDisposalActRead'],
  'lab-reagents': ['ReagentConsumptionRead', 'ReagentLotCreate'],
  'lab-pricing': ['PayersEdit', 'PriceListsEdit', 'PricePackageEdit', 'PriceListDelete', 'PayerDelete'],
  'lab-norms': ['NormsEdit', 'NormsDelete'],
  'lab-sections': ['SectionCreate', 'SectionUpdate', 'SectionDelete'],
  'lab-analyzers': ['AnalyzersRead', 'AnalyzerCreate', 'AnalyzerUpdate', 'ConnectorCreate', 'ConnectorEdit'], // перегляд — AnalyzersRead (T-542)
  'lab-import': 'ResultsImport',
  'lab-admin-settings': ['LabSettingsRead', 'LabSettingsUpdate'],
  'lab-admin-users': 'EmployeeSave'
};

export const OPTIONAL_MODULES = ['queue', 'doctorPortal', 'clinicPortal'];

export const MODULE_DISABLED_TEXT = {
  title: _tr('Модуль вимкнено'),
  message: _tr('Цей модуль вимкнено в налаштуваннях клініки. Увімкнути його може адміністратор лабораторії: «Налаштування лабораторії» → «Правила клініки та модулі».')
};

export const ACCESS_DENIED_TEXT = {
  title: _tr('Недостатньо прав'),
  message: _tr('Цей розділ недоступний для вашого профілю. Оберіть інший профіль у верхньому правому куті або поверніться на головну сторінку.'),
  button: _tr('На головну')
};

export function routeModuleEnabled (routeName, modules) {
  const code = routeName && ROUTE_MODULES[routeName];
  if (!code || !modules) return true;
  const on = c => (OPTIONAL_MODULES.includes(c) ? modules[c] === true : modules[c] !== false);
  return Array.isArray(code) ? code.some(on) : on(code);
}

export function routeRightGranted (routeName, rights) {
  const operation = routeName && ROUTE_OPERATIONS[routeName];
  if (!operation) return true;
  const granted = op => getOperationAccessLevel(rights, op) > 0;
  return Array.isArray(operation) ? operation.some(granted) : granted(operation);
}

export function routeAllowed (routeName, rights, modules, user) {
  if (routeName === 'lab-global-admin' && !(user && user.isGlobalAdmin)) return false;
  return routeModuleEnabled(routeName, modules) && routeRightGranted(routeName, rights);
}
