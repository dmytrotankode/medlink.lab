/**
 * Маршрути лабораторного модуля (docs/API_CONTRACT.md розділ 5).
 * Для перенесення в evomis: імпортувати цей масив у src/router/routes.js МІС.
 */
const lab = (path, name, title, component, extra = {}) => ({
  path,
  name,
  meta: { title, ...(extra.meta || {}) },
  component,
  ...(extra.props ? { props: true } : {})
});

export default [
  {
    path: '/laboratory',
    component: () => import('layouts/baseLayout/BaseLayout.vue'),
    meta: { title: 'Лабораторія (ЛІС 4.0)' },
    children: [
      { path: '', redirect: 'dashboard' },

      // ----- Процеси -----
      lab('dashboard', 'lab-dashboard', 'Дашборд лабораторії', () => import('pages/laboratory/LabDashboard.vue')),
      lab('orders', 'lab-orders', 'Реєстрація направлень', () => import('pages/laboratory/orders/OrdersQueue.vue')),
      lab('patients', 'lab-patients', 'Пацієнти', () => import('pages/laboratory/patients/PatientsPage.vue')),
      lab('referrals', 'lab-referrals', 'Журнал направлень', () => import('pages/laboratory/orders/ReferralJournal.vue')),
      lab('refs', 'lab-incoming-referrals', 'Вхідні направлення', () => import('pages/laboratory/mis/IncomingReferralsPage.vue')),
      lab('ehealth-callback', 'lab-ehealth-callback', 'Вхід в ЄСОЗ', () => import('pages/laboratory/EhealthReturn.vue')),
      lab('ehealth-return', 'lab-ehealth-return', 'Повернення з ЄСОЗ', () => import('pages/laboratory/EhealthReturn.vue')),
      lab('work', 'lab-work', 'Робота за направленнями', () => import('pages/laboratory/mis/WorkByReferralsPage.vue')),
      lab('dispatch', 'lab-dispatch', 'Диспетчерський пост', () => import('pages/laboratory/DispatchPost.vue')),
      lab('cito', 'lab-cito-live', 'CITO наживо', () => import('pages/laboratory/CitoLivePage.vue')),
      lab('mass-casualty', 'lab-mass-casualty', 'Масове надходження', () => import('pages/laboratory/MassCasualtyPage.vue')),
      lab('districts', 'lab-districts', 'Клініки-замовники', () => import('pages/laboratory/DistrictHospitalsPage.vue')),
      lab('stand-console', 'lab-stand-console', 'Пульт показу', () => import('pages/laboratory/StandConsolePage.vue')),
      lab('reports', 'lab-reports', 'Звіти лабораторії', () => import('pages/laboratory/mis/LabReportsPage.vue')),
      lab('reports/blood-group-journal', 'lab-blood-group-journal', 'Журнал групи крові і резус', () => import('pages/laboratory/mis/BloodGroupJournalPage.vue')),
      lab('ehealth', 'lab-ehealth', 'Відправка в ЄСОЗ', () => import('pages/laboratory/mis/EhealthSubmissionsPage.vue')),
      lab('notifications', 'lab-notifications', 'Сповіщення', () => import('pages/laboratory/NotificationsPage.vue')),
      lab('queue', 'lab-queue', 'Електронна черга', () => import('pages/laboratory/QueueDesk.vue')),
      lab('partner-access', 'lab-partner-access', 'Доступ до порталів лікаря й клініки', () => import('pages/admin/PartnerAccessPage.vue')),
      lab('pathology', 'lab-path-cases', 'Журнал справ ПГД', () => import('pages/laboratory/pathology/PathologyCasesPage.vue'), { meta: { group: 'hist' } }),
      lab('cytology', 'lab-cyto-cases', 'Журнал цитології', () => import('pages/laboratory/pathology/PathologyCasesPage.vue'), { meta: { group: 'cyto' } }),
      lab('pathology/intake', 'lab-path-intake', 'Прийом матеріалу', () => import('pages/laboratory/pathology/PathologyIntakePage.vue')),
      lab('pathology/cito', 'lab-path-cito', 'Термінові інтраопераційні', () => import('pages/laboratory/pathology/PathologyCasesPage.vue'), { meta: { cito: true } }),
      lab('pathology/archive', 'lab-path-archive', 'Архів блоків і скелець', () => import('pages/laboratory/pathology/PathologyArchivePage.vue')),
      lab('pathology/analytics', 'lab-path-analytics', 'Аналітика якості ПГД', () => import('pages/laboratory/pathology/PathologyAnalyticsPage.vue')),
      lab('pathology/dictionaries', 'lab-path-dictionaries', 'Довідники патоморфології', () => import('pages/laboratory/pathology/PathologyDictionariesPage.vue')),
      lab('pathology/cases/:id', 'lab-path-case', 'Справа ПГД', () => import('pages/laboratory/pathology/PathologyCasePage.vue'), { props: true }),
      lab('pathology/slides/:id/viewer', 'lab-path-slide-viewer', 'Переглядач скелець', () => import('pages/laboratory/pathology/SlideViewerPage.vue'), { props: true }),
      lab('orders/:id', 'lab-order-card', 'Картка замовлення', () => import('pages/laboratory/orders/OrderCard.vue'), { props: true }),
      lab('order-matrix', 'lab-order-matrix', 'Матриця призначень', () => import('pages/laboratory/orders/OrderMatrixPage.vue')),
      lab('phlebotomy', 'lab-phlebotomy', 'Пункт забору біоматеріалу', () => import('pages/laboratory/PhlebotomyStation.vue')),
      lab('reception', 'lab-reception', 'Прийом проб', () => import('pages/laboratory/SampleReception.vue')),
      lab('samples/:barcode', 'lab-sample-processing', 'Обробка зразка', () => import('pages/laboratory/samples/SampleProcessing.vue'), { props: true }),
      lab('sections', 'lab-sections', 'Підрозділи лабораторії', () => import('pages/laboratory/sections/LabSectionsPage.vue')),
      lab('registration-journals', 'lab-registration-journals', 'Реєстраційні журнали', () => import('pages/laboratory/sections/RegistrationJournalsPage.vue')),
      lab('sections/journal', 'lab-section-journal', 'Журнал відділення', () => import('pages/laboratory/sections/DepartmentJournalPage.vue')),
      lab('logistics', 'lab-logistics', 'Логістика зразків', () => import('pages/laboratory/SpecimenLogistics.vue')),
      lab('courier-routes', 'lab-courier-routes', "Маршрути кур'єра", () => import('pages/laboratory/CourierRoutesPage.vue')),
      lab('courier-scan', 'lab-courier-scan', "Кур'єр: сканування (PWA)", () => import('pages/laboratory/CourierPwaPage.vue'), { meta: { offlineQueue: true } }),
      lab('downtime', 'lab-downtime', 'Простій ЛІС і офлайн-пункти', () => import('pages/laboratory/DowntimePage.vue'), { meta: { offlineQueue: true } }),
      lab('work-racks', 'lab-work-racks', 'Робочі штативи', () => import('pages/laboratory/WorkRacksPage.vue')),
      lab('preanalytics-setup', 'lab-preanalytics-setup', 'Пункти забору', () => import('pages/laboratory/PreanalyticsSetupPage.vue')),
      lab('biobank/retention', 'lab-biobank-retention', 'Строки зберігання й утилізація', () => import('pages/laboratory/RetentionPage.vue')),
      lab('clients', 'lab-clients', 'Клієнти (клініки)', () => import('pages/laboratory/ClientsPage.vue')),
      lab('send-out', 'lab-send-out', 'Зовнішні лабораторії', () => import('pages/laboratory/SendOutPage.vue')),
      lab('workstation', 'lab-workstation', 'Робочий стіл лаборанта', () => import('pages/laboratory/workstation/LabWorkstation.vue')),
      lab('validation', 'lab-validation', 'Валідація та критичні значення', () => import('pages/laboratory/validation/ValidationPanic.vue')),
      lab('quality-control', 'lab-qc', 'Контроль якості (ВКЯ)', () => import('pages/laboratory/qc/QualityControl.vue')),
      lab('qc-iso', 'lab-qc-iso', 'ВКЯ: Sigma, невизначеність, ризики', () => import('pages/laboratory/qc/QcIsoPage.vue')),
      lab('eqa', 'lab-eqa', 'Зовнішня оцінка якості (ЗОЯ)', () => import('pages/laboratory/qc/EqaPage.vue')),
      lab('calibration', 'lab-calibration', 'Калібрування приладів', () => import('pages/laboratory/qc/CalibrationJournal.vue')),
      lab('quality', 'lab-quality', 'Якість і персонал', () => import('pages/laboratory/quality/QualityRegistryPage.vue')),
      lab('nonconformities', 'lab-nonconformities', 'Журнал невідповідностей', () => import('pages/laboratory/quality/NonconformityJournalPage.vue')),
      lab('critical-journal', 'lab-critical-journal', 'Журнал критичних значень', () => import('pages/laboratory/journals/CriticalJournalPage.vue')),
      lab('result-access', 'lab-result-access', 'Журнал доступу до результатів', () => import('pages/laboratory/quality/ResultAccessLogPage.vue')),
      lab('biobank', 'lab-biobank', 'Біобанк та кріо-архів', () => import('pages/laboratory/BiobankArchive.vue')),
      lab('reagents', 'lab-reagents', 'Склад реагентів', () => import('pages/laboratory/ReagentInventory.vue')),
      lab('microbiology', 'lab-microbiology', 'Мікробіологія', () => import('pages/laboratory/microbiology/MicrobiologyCultures.vue')),
      lab('microbiology/tools', 'lab-micro-tools', 'Мікробіологія: правила, експорт, статистика', () => import('pages/laboratory/microbiology/MicrobiologyExtPage.vue')),
      lab('microbiology/antibiogram', 'lab-antibiogram', 'Антибіотикограма закладу', () => import('pages/laboratory/bi/AntibiogramPage.vue')),
      lab('epi-signals', 'lab-epi-signals', 'Епідмоніторинг', () => import('pages/laboratory/bi/EpiSignalsPage.vue')),
      lab('kpi', 'lab-kpi', 'Показники лабораторії', () => import('pages/laboratory/bi/LabKpiPage.vue')),
      lab('stock', 'lab-stock', 'Склад і собівартість', () => import('pages/laboratory/stock/StockPage.vue')),
      lab('equipment', 'lab-equipment', 'Обладнання', () => import('pages/laboratory/equipment/EquipmentPage.vue')),
      lab('plate-assays', 'lab-plate-assays', 'ПЛР та ІФА', () => import('pages/laboratory/plate/PlateAssayPage.vue')),
      lab('service-resources', 'lab-service-resources', 'Ресурси послуги', () => import('pages/laboratory/route/ServiceResourcesPage.vue')),
      lab('route-maps', 'lab-route-maps', 'Технологічні карти', () => import('pages/laboratory/route/RouteMapsPage.vue')),
      lab('utilization', 'lab-utilization', 'Зайнятість ресурсів', () => import('pages/laboratory/utilization/UtilizationPage.vue')),
      lab('microbiology/:id', 'lab-culture-card', 'Картка посіву', () => import('pages/laboratory/microbiology/CultureCard.vue'), { props: true }),
      lab('analytics-tat', 'lab-analytics-tat', 'Аналітика TAT', () => import('pages/laboratory/LabAnalyticsTat.vue')),
      lab('report-tools', 'lab-report-tools', 'Видача й автоматизація звітів', () => import('pages/laboratory/reports/ReportToolsPage.vue')),
      lab('documents', 'lab-documents', 'Документи лабораторії', () => import('pages/laboratory/reports/DocumentsPage.vue')),
      lab('finance', 'lab-finance', 'Фінанси і взаєморозрахунки', () => import('pages/laboratory/finance/FinancePage.vue')),

      // ----- Довідники -----
      lab('report-templates', 'lab-report-templates', 'Шаблони бланків результатів', () => import('pages/laboratory/ReportTemplatesPage.vue')),
      lab('critical-values', 'lab-critical-values', 'Критичні значення', () => import('pages/laboratory/CriticalValuesPage.vue')),
      lab('conclusion-templates', 'lab-conclusion-templates', 'Шаблони висновку', () => import('pages/laboratory/ConclusionTemplatesPage.vue')),
      lab('pricing', 'lab-pricing', 'Прайси та платники', () => import('pages/laboratory/PricingPage.vue')),
      lab('norms', 'lab-norms', 'Довідник послуг та норми', () => import('pages/laboratory/norms/NormsCatalog.vue')),
      lab('dictionaries', 'lab-dictionaries', 'Довідники', () => import('pages/dictionaries/DictionariesHome.vue')),
      lab('dictionaries/:name', 'lab-dictionary', 'Довідник', () => import('pages/dictionaries/DictionaryPage.vue'), { props: true }),

      // ----- Інтеграції -----
      lab('analyzers', 'lab-analyzers', 'Аналізатори та коннектори', () => import('pages/laboratory/analyzers/AnalyzersPage.vue')),
      lab('analyzer-services', 'lab-analyzer-services', 'Послуги ЄСОЗ та аналізатори', () => import('pages/laboratory/mis/AnalyzerServicesPage.vue')),
      lab('mis-operations', 'lab-mis-operations', 'Операції МІС', () => import('pages/laboratory/mis/MisOperationsPage.vue')),
      lab('mail-cards', 'lab-mail-cards', 'Пошта направлень (РМК)', () => import('pages/laboratory/mis/MailCardsPage.vue')),
      lab('analyzers/messages', 'lab-analyzer-messages', 'Журнал обміну з аналізаторами', () => import('pages/laboratory/analyzers/AnalyzerMessages.vue')),
      lab('import', 'lab-import', 'Імпорт результатів', () => import('pages/laboratory/ImportResults.vue')),
      lab('admin/integrations', 'lab-integrations', 'Інтеграції', () => import('pages/admin/IntegrationsPage.vue')),

      // ----- Адміністрування -----
      lab('admin/settings', 'lab-admin-settings', 'Налаштування лабораторії', () => import('pages/admin/LabSettings.vue')),
      lab('admin/organizations', 'lab-global-admin', 'Організації та співробітники', () => import('pages/admin/GlobalAdminPage.vue')),
      lab('admin/users', 'lab-admin-users', 'Співробітники', () => import('pages/admin/EmployeesAdmin.vue')),
      lab('admin/access', 'lab-admin-access', 'Права доступу', () => import('pages/admin/AccessRightsPage.vue')),
      { path: 'security', redirect: 'result-access' }, // «Безпека»: журнал доступу до результатів
      lab('audit', 'lab-audit', 'Аудит', () => import('pages/admin/AuditLog.vue')),
      lab('admin/tools', 'lab-admin-tools', 'Службові інструменти', () => import('pages/admin/DictionaryToolsPage.vue')),

      // ----- Платформа (пакет 3.10) -----
      lab('analyzers/monitoring', 'lab-monitoring', 'Моніторинг', () => import('pages/laboratory/analyzers/MonitoringPage.vue')),
      lab('admin/db', 'lab-admin-db', 'Обслуговування БД', () => import('pages/admin/DbMaintenancePage.vue')),
      lab('admin/updates', 'lab-admin-updates', 'Версія й оновлення', () => import('pages/admin/SystemUpdatesPage.vue')),
      lab('admin/licensing', 'lab-admin-licensing', 'Ліцензування й облік', () => import('pages/admin/LicensingPage.vue')),
      lab('admin/terralab-migration', 'lab-admin-terralab', 'Міграція з TerraLab', () => import('pages/admin/TerraLabMigrationPage.vue')),
      lab('admin/fleet', 'lab-admin-fleet', 'Парк приладів', () => import('pages/admin/FleetCheckPage.vue')),
      lab('my-settings', 'lab-my-settings', 'Мої налаштування', () => import('pages/settings/MySettingsPage.vue')),
      lab('support', 'lab-support', 'Звернення до підтримки', () => import('pages/support/SupportPage.vue'))
    ]
  }
];
