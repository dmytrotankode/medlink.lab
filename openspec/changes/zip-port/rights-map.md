# Rights map (Phase 2, tasks 15.1-15.3)

Task 15.1: every operation of the in-scope findings rows, taken from the zip controllers behind the PAT, EM, FQL and RDQ rows, with its area and the right it gets (design.md, Phase 2 decision 1). Zip files read in full: every file in `src/MedLink.LIS.Api/Controllers/` except `AuthConfigController.cs` (RDQ-J7, not in scope), and `src/MedLink.Guide/GuideEndpoints.cs`. Roles are added by task 15.2; questions on roles by task 15.3.

Conventions:
- `Z file:line` is a line in the zip, in `src/MedLink.LIS.Api/Controllers/` unless another folder is named. `O file:line` is a line of ours, in `laboratory/src/MedLink.LIS.Api/Controllers/` unless another folder is named.
- A new right is named like `ApplicationOperations` (`laboratory/src/MedLink.LIS.Api/Data/Helpers/ApplicationOperations.cs`): a PascalCase name and a Ukrainian caption; a write is «<Розділ>: <дія>», a read right is «Перегляд …».
- One right per write operation. Create and update served by one zip service method (`Save…Async(null | id, …)`) are one operation, as our `PayersEdit` serves POST and PUT payers (O BillingController.cs:17-18). Read endpoints of one area share a read right; a POST the zip marks as saving nothing uses the area's read right.
- "existing `X`": the operation already exists in our code under our right `X`, required by `[OperationRight]` on the controller or inside our service (`_policy.Require`, or `_policy.Ensure` through the state machine in `laboratory/src/MedLink.LIS.Api/Domain/LisStateMachine.cs`, written LisStateMachine.cs below); it keeps that right and its roles (design.md, Non-Goals). "no right in ours (left to task 17.1)": the operation exists in ours and neither its controller nor its service method checks a right; it is not changed here.
- "public": no operation right; the access path is one design.md Phase 2 decision 3 lists (task 17.2).

## 1. Clinic settings and platform

| Zip operation | Zip source | Rows | Right |
|---|---|---|---|
| GET settings/lab | Z MiscControllers.cs:146 | FQL-66, I1 | existing; no right in ours (O MiscControllers.cs:132 calls O Services/PatientSettingsService.cs:134, which checks none; left to task 17.1) |
| PUT settings/lab | Z MiscControllers.cs:147 | FQL-66, 68, 71, 73; I1, I3, I4, I5, I6; A16, A17, B3, C2, G5; PAT-22, PAT-48; EM-53, EM-55 | existing `LabSettingsUpdate` (O MiscControllers.cs:133) |
| GET settings/lab/profiles | Z MiscControllers.cs:150 | FQL-70, I2 | New `ClinicProfilesRead` «Перегляд профілів налаштувань клініки» |
| POST settings/lab/profiles/{code}/apply | Z MiscControllers.cs:152 | FQL-70, I2 | New `ClinicProfileApply` «Налаштування клініки: Застосувати профіль» |
| GET context/tenant | Z TenantController.cs:17-22 | J8 | New `TenantContextRead` «Перегляд поточного тенанта» |
| GET portal-links/{patientId} | Z MiscControllers.cs:188-199 | J5 | New `PortalLinkIssue` «Кабінет пацієнта: Видати посилання» |
| GET portal/{patientId}/orders, orders/{id}, orders/{id}/report.pdf, trend/{testCode}, history, notifications | Z MiscControllers.cs:201-252 | J5 | existing (O MiscControllers.cs:156-201: `OrdersRead`, `ResultsRead`; notifications: no right in ours, the query is in O MiscControllers.cs:201-206, left to task 17.1); the signed-link path is public (17.2) |
| GET /health | Z src/MedLink.LIS.Api/Program.cs:318 | J3 | existing health endpoint of ours (laboratory/CLAUDE.md, «Запуск»), outside the controllers; no operation right |

## 2. Dictionaries

| Zip operation | Zip source | Rows | Right |
|---|---|---|---|
| GET, POST, PUT, DELETE dictionaries/{name} for units, unit-conversions, age-groups, rejection-reasons, cancel-reasons, test-synonyms, work-calendar, reagent-items | Z ContextDictionariesController.cs:147-169; names Z Services/DictionaryService.cs:16-18, Services/DictionaryAdapters.cs:142, 149, 160 | F1-F7, F10, F11, F13 | existing `DictionaryEntryCreate`, `DictionaryEntryUpdate` (required in O Services/DictionaryService.cs:93, 153), `DictionaryEntryDelete` (O ContextDictionariesController.cs:107-108); list and get: no right in ours (O ContextDictionariesController.cs:94-98 call O Services/DictionaryService.cs:37-87, which checks none; left to task 17.1) |
| POST dictionaries/import | Z ContextDictionariesController.cs:106-128 | F8 | existing `DictionaryImport` (O ContextDictionariesController.cs:79-80) |
| GET dictionaries/{name}/export | Z ContextDictionariesController.cs:131-137 | F9, F11 | New `DictionariesRead` «Перегляд довідників: експорт, перерахунок одиниць, перевірка формул» |
| GET dictionaries/units/convert, dictionaries/units/conversions | Z UnitsController.cs:17-27 | F1 | `DictionariesRead` |
| POST dictionaries/tests/validate-formula (saves nothing, Z :143) | Z ContextDictionariesController.cs:144-145 | A4 | `DictionariesRead` |

## 3. Results and quality

| Zip operation | Zip source | Rows | Right |
|---|---|---|---|
| PUT results/{orderTestId} | Z WorklistQcController.cs:48-50 | A1, A2, A3, A7, A8, A9, A14, A15, A16, B3 | existing `OrderTestEnterResult` or `OrderTestEditResult`, and `OrderEnterResult` (O Services/ResultPipelineService.cs:99-101; LisStateMachine.cs:96, 129, 132) |
| POST results/{orderTestId}/verify, results/verify-batch | Z WorklistQcController.cs:57-61 | A5, A10, A11, A17, I3 | existing `OrderTestVerify` (O Services/ResultPipelineService.cs:285, verify-batch through :312; LisStateMachine.cs:134) |
| POST results/{orderTestId}/reject | Z WorklistQcController.cs:63-64 | A11, A12 | existing `OrderTestReject` (O Services/ResultPipelineService.cs:322; LisStateMachine.cs:135) |
| POST results/{orderTestId}/rerun | Z WorklistQcController.cs:66-67 | A3, A7 | existing `OrderTestRerun` (O Services/ResultPipelineService.cs:339; LisStateMachine.cs:136) |
| POST results/{orderTestId}/reopen | Z WorklistQcController.cs:88-89 | A2 | existing `OrderTestReopen` (O Services/ResultPipelineService.cs:354; LisStateMachine.cs:137) |
| POST worklist/autoverify | Z WorklistQcController.cs:27-28 | A13 | existing `ResultsAutoVerify` (O WorklistQcController.cs:27-28) |
| GET worklist | Z WorklistQcController.cs:19-20 | D1, D2 | existing `ResultsRead` (O WorklistQcController.cs:19-20) |
| GET results/{orderTestId}/attempts | Z WorklistQcController.cs:70-71 | A6 | `ResultsRead` (existing read right of the results area) |
| POST results/{orderTestId}/accept-attempt | Z WorklistQcController.cs:74-75 | A6 | New `OrderTestAcceptAttempt` «Тест: Прийняти спробу вимірювання» |
| GET results/{orderTestId}/calculation | Z WorklistQcController.cs:78-79 | A4 | `ResultsRead` |
| POST orders/{orderId}/recalculate | Z WorklistQcController.cs:82-86 | A4 | New `OrderRecalculate` «Замовлення: Перерахувати розрахункові показники» |
| POST panic-calls | Z WorklistQcController.cs:120-121 | C4 | existing `PanicCallCreate` (O WorklistQcController.cs:110-111) |
| GET calibrations, calibrations/summary, calibrations/check, calibrations/{id} | Z WorklistQcController.cs:209-222 | B1, B2 | New `CalibrationsRead` «Перегляд журналу калібрувань» |
| POST calibrations | Z WorklistQcController.cs:224-225 | B1 | New `CalibrationCreate` «Калібрування: Додати запис» |
| PUT calibrations/{id} | Z WorklistQcController.cs:227-228 | B1 | New `CalibrationUpdate` «Калібрування: Редагувати запис» |
| DELETE calibrations/{id} | Z WorklistQcController.cs:230-231 | B1 | New `CalibrationDelete` «Калібрування: Видалити запис» |
| GET critical-alerts | Z QualityRegistryController.cs:99-100 | C3 | New `CriticalAlertsRead` «Перегляд журналу критичних результатів» |
| POST critical-alerts/run | Z QualityRegistryController.cs:103-104 | C2, C3 | New `CriticalAlertsRun` «Критичні результати: Обробити зараз» |
| GET patients/duplicates, patients/{id}/duplicates | Z QualityRegistryController.cs:15-22 | E4 | New `PatientDuplicatesRead` «Перегляд дублікатів пацієнтів» |
| GET patients/{id}/consents | Z QualityRegistryController.cs:24-25 | E3 | New `PatientConsentsRead` «Перегляд згод пацієнта» |
| PUT patients/{id}/consents | Z QualityRegistryController.cs:27-28 | E3 | New `PatientConsentSet` «Пацієнт: Змінити згоду» |
| GET sops | Z QualityRegistryController.cs:30-32 | E1 | New `SopsRead` «Перегляд реєстру СОП» |
| POST sops | Z QualityRegistryController.cs:34-35 | E1 | New `SopCreate` «СОП: Додати версію» |
| POST sops/{id}/activate | Z QualityRegistryController.cs:37-38 | E1 | New `SopActivate` «СОП: Ввести в дію» |
| GET sops/for-screen/{screen} | Z QualityRegistryController.cs:59-63 | E1 | New `SopsForScreenRead` «Перегляд чинних СОП екрана» |
| POST sops/{id}/acknowledge | Z QualityRegistryController.cs:65-66 | E1 | New `SopAcknowledge` «СОП: Ознайомитися» |
| GET sops/{id}/acknowledgements | Z QualityRegistryController.cs:68-70 | E1 | New `SopAcknowledgementsRead` «Перегляд журналу ознайомлень із СОП» |
| GET competencies, competencies/check, competencies/verify-check/{orderTestId} | Z QualityRegistryController.cs:40-42, 50-57 | E2, A17 | New `CompetenciesRead` «Перегляд допусків персоналу» |
| POST competencies | Z QualityRegistryController.cs:44-45 | E2 | New `CompetencyGrant` «Допуск персоналу: Надати» |
| POST competencies/{id}/revoke | Z QualityRegistryController.cs:47-48 | E2 | New `CompetencyRevoke` «Допуск персоналу: Відкликати» |
| GET patients/{id}/merge-preview | Z QualityRegistryController.cs:80-81 | E5 | New `PatientMergePreview` «Перегляд попереднього об'єднання карток пацієнта» |
| POST patients/{id}/merge | Z QualityRegistryController.cs:83-84 | E5 | New `PatientMerge` «Пацієнт: Об'єднати картки» |
| GET patients/merges | Z QualityRegistryController.cs:86-88 | E5 | New `PatientMergesRead` «Перегляд журналу об'єднань карток пацієнтів» |
| POST biobank/cells/{id}/retrieve | Z MiscControllers.cs:29-30 | H1 | New `BiobankRetrieve` «Біобанк: Видати зразок на повторне дослідження» |
| GET biobank/cells/{id}/disposal-act | Z MiscControllers.cs:31-32 | H2 | New `BiobankDisposalActRead` «Перегляд акта списання зразка» |
| POST reagents/lots/{id}/consume | Z MiscControllers.cs:54-62 | H4 | existing `ReagentConsume` (O MiscControllers.cs:50) |
| GET reagents/consumption, reagents/by-result/{orderTestId} | Z MiscControllers.cs:63-68 | H3 | New `ReagentConsumptionRead` «Перегляд витрат реагентів» |
| connector API: register, config, heartbeat, orders by barcode, pending, results, messages, logs | Z AnalyzersConnectorsController.cs:102-136 | K1-K6, I5, I6, A8 | existing connector API by API key (O AnalyzersConnectorsController.cs:111-140); public (connector API key) |
| POST samples/{barcode}/stage | Z OrdersSamplesController.cs:200-201 | L1 | existing `SampleStageAdd` (O OrdersSamplesController.cs:211-212) |
| GET samples/{barcode}/stages | Z OrdersSamplesController.cs:203-204 | L1 | existing; no right in ours (O OrdersSamplesController.cs:215-216 calls O Services/SampleProcessingService.cs:192-203, which checks none; left to task 17.1) |
| PUT workflow-templates/{code} | Z OrdersSamplesController.cs:213-214 | L1 | existing `WorkflowTemplateEdit` (O OrdersSamplesController.cs:225-226) |

## 4. Preanalytics and logistics

| Zip operation | Zip source | Rows | Right |
|---|---|---|---|
| POST samples/{barcode}/external-barcode | Z PreanalyticsController.cs:19-20 | FQL-47, FQL-73 | New `SampleExternalBarcodeBind` «Пробірка: Прив'язати рулонний штрихкод» |
| DELETE samples/{barcode}/external-barcode | Z PreanalyticsController.cs:22-23 | FQL-47 | New `SampleExternalBarcodeUnbind` «Пробірка: Зняти рулонний штрихкод» |
| GET preanalytics/scan | Z PreanalyticsController.cs:26-27 | FQL-48 | New `PreanalyticsRead` «Перегляд преаналітики і маршрутів кур'єра» |
| GET logistics/routes, logistics/routes/{id} | Z PreanalyticsController.cs:34-38 | FQL-50 | `PreanalyticsRead` |
| POST logistics/routes | Z PreanalyticsController.cs:40-41 | FQL-50 | New `CourierRouteCreate` «Маршрут кур'єра: Створити» |
| PUT logistics/routes/{id} | Z PreanalyticsController.cs:43-44 | FQL-50 | New `CourierRouteUpdate` «Маршрут кур'єра: Редагувати» |
| DELETE logistics/routes/{id} | Z PreanalyticsController.cs:46-47 | FQL-50 | New `CourierRouteDelete` «Маршрут кур'єра: Видалити» |
| PUT logistics/manifests/{id}/route | Z PreanalyticsController.cs:50-51 | FQL-51 | New `ManifestRouteAssign` «Маніфест: Призначити маршрут» |
| POST logistics/manifests/{id}/checkpoints | Z PreanalyticsController.cs:54-55 | FQL-51 | New `CourierCheckpointScan` «Маршрут кур'єра: Сканувати контрольну точку» |
| GET logistics/manifests/{id}/track, logistics/route-report | Z PreanalyticsController.cs:57-63 | FQL-51 | `PreanalyticsRead` |
| GET logistics/rejection-stats | Z PreanalyticsController.cs:66-67 | FQL-52 | `PreanalyticsRead` |
| POST logistics/manifests | Z OrdersSamplesController.cs:236-237 | FQL-55, FQL-58 | existing `ManifestCreate` (O OrdersSamplesController.cs:248-249) |
| PUT logistics/manifests/{id} | Z OrdersSamplesController.cs:239-240 | FQL-55 | existing `ManifestEdit` (O Services/LogisticsService.cs:120; LisStateMachine.cs:145) |
| POST logistics/manifests/{id}/receive | Z OrdersSamplesController.cs:252-253 | FQL-54, FQL-56, FQL-59 | existing `ManifestReceive` (O Services/LogisticsService.cs:167; LisStateMachine.cs:147) |
| GET logistics/container-types, logistics/containers, logistics/containers/by-barcode/{barcode}, logistics/containers/{id}, logistics/containers/{id}/events | Z TransportContainersController.cs:17-18, 32-43 | FQL-60, FQL-61 | New `TransportContainersRead` «Перегляд транспортних контейнерів» |
| POST logistics/container-types | Z TransportContainersController.cs:20-21 | FQL-60 | New `ContainerTypeCreate` «Тип тари: Створити» |
| PUT logistics/container-types/{id} | Z TransportContainersController.cs:23-24 | FQL-60 | New `ContainerTypeUpdate` «Тип тари: Редагувати» |
| DELETE logistics/container-types/{id} | Z TransportContainersController.cs:27-28 | FQL-60 | New `ContainerTypeDelete` «Тип тари: Видалити або перенести в архів» |
| POST logistics/containers | Z TransportContainersController.cs:46-47 | FQL-61 | New `ContainerCreate` «Контейнер: Створити» |
| DELETE logistics/containers/{id} | Z TransportContainersController.cs:49-50 | FQL-62 | New `ContainerDelete` «Контейнер: Видалити» |
| POST logistics/containers/{id}/pack | Z TransportContainersController.cs:53-54 | FQL-62 | New `ContainerPack` «Контейнер: Укласти пробірку» |
| DELETE logistics/containers/{id}/items/{barcode} | Z TransportContainersController.cs:57-58 | FQL-62 | New `ContainerUnpack` «Контейнер: Зняти пробірку» |
| POST logistics/containers/{id}/seal | Z TransportContainersController.cs:61-62 | FQL-63 | New `ContainerSeal` «Контейнер: Запечатати» |
| POST logistics/containers/{id}/dispatch | Z TransportContainersController.cs:65-66 | FQL-63 | New `ContainerDispatch` «Контейнер: Відправити» |
| POST logistics/containers/{id}/receive | Z TransportContainersController.cs:69-70 | FQL-64 | New `ContainerReceive` «Контейнер: Прийняти» |
| POST logistics/containers/{id}/return | Z TransportContainersController.cs:73-74 | FQL-64 | New `ContainerReturn` «Контейнер: Повернути тару» |
| POST logistics/containers/{id}/lost | Z TransportContainersController.cs:76-77 | FQL-64 | New `ContainerMarkLost` «Контейнер: Позначити втраченим» |

## 5. Reports and notifications

| Zip operation | Zip source | Rows | Right |
|---|---|---|---|
| GET orders/{id}/report, orders/{id}/report.pdf (with `lang`) | Z OrdersSamplesController.cs:85-100 | G1, G4 | existing `ResultsRead` (O OrdersSamplesController.cs:82-89) |
| POST orders/{id}/release (stores the issued report) | Z OrdersSamplesController.cs:71-79 | G3, EM-49, EM-54 | existing `OrderRelease` (O Services/OrderService.cs:385; LisStateMachine.cs:99) |
| GET orders/{id}/report/archive, orders/{id}/report/archive/{version}/duplicate, orders/{id}/report/archive/{version}.pdf, orders/{id}/report/archive/{version}/verify | Z OrdersSamplesController.cs:103-104, 116-131 | G3 | `ResultsRead` (existing read right of report reads) |
| POST orders/{id}/report/archive | Z OrdersSamplesController.cs:107-113 | G3 | New `ReportArchiveCreate` «Бланк: Зафіксувати копію виданого бланка» |
| GET report-templates, report-templates/{id} | Z ReportTemplatesController.cs:41-50 | G2 | New `ReportTemplatesRead` «Перегляд шаблонів бланків» |
| POST report-templates | Z ReportTemplatesController.cs:72-93 | G2 | New `ReportTemplateCreate` «Шаблон бланка: Створити версію» |
| PUT report-templates/{id} | Z ReportTemplatesController.cs:96-112 | G2 | New `ReportTemplateUpdate` «Шаблон бланка: Редагувати версію» |
| POST report-templates/{id}/activate | Z ReportTemplatesController.cs:115-125 | G2 | New `ReportTemplateActivate` «Шаблон бланка: Активувати версію» |
| DELETE report-templates/{id} | Z ReportTemplatesController.cs:128-138 | G2 | New `ReportTemplateDelete` «Шаблон бланка: Видалити версію» |
| GET reports/blood-group-journal | Z D2JournalController.cs:20-33 | G5 | New `BloodGroupJournalRead` «Перегляд журналу групи крові і резус-фактора» |
| GET sections/{id}/journal/export | Z OrdersSamplesController.cs:287-290 | G6 | New `SectionJournalExport` «Журнал відділення: Експорт XLSX» |
| GET work/summary, work/by-analyzer/{analyzerId}, work/by-patient, work/by-patient/{patientId}, work/by-service, work/by-service/{serviceCode}, work/export | Z WorkReportsController.cs:15-24 | EM-45 | `ReportsRead` (existing read right of the reports area, O MiscControllers.cs:89-115) |
| GET reports, reports/{type} | Z WorkReportsController.cs:26, 33-43 | EM-46, EM-48 | `ReportsRead` |
| GET reports/cumulative/{patientId} | Z WorkReportsController.cs:28-30 | EM-47 | `ReportsRead` |
| POST reports/stat-daily/rebuild | Z WorkReportsController.cs:31 | EM-48 | New `StatDailyRebuild` «Звіти: Перерахувати добову статистику» |
| GET notifications, notifications/summary, notifications/channels | Z NotificationsController.cs:15-18, 23 | EM-50, EM-52 | New `NotificationsRead` «Перегляд черги сповіщень» |
| POST notifications/{id}/retry | Z NotificationsController.cs:19 | EM-50 | New `NotificationRetry` «Сповіщення: Повторити відправку» |
| POST notifications/run | Z NotificationsController.cs:21 | EM-50 | New `NotificationsRun` «Сповіщення: Обробити чергу зараз» |
| PUT notifications/channels/{channel} | Z NotificationsController.cs:24 | EM-52 | New `NotificationChannelSet` «Сповіщення: Увімкнути або вимкнути канал» |

## 6. MIS integration

| Zip operation | Zip source | Rows | Right |
|---|---|---|---|
| GET interventions, intervention-map, intervention-map/suggest, intervention-map/coverage, intervention-map/{id}, analyzers/{id}/services, analyzer-services/matrix, analyzer-services/export, analyzer-services/{key} | Z MisIntegrationController.cs:17, 20-23, 29, 35-37, 45 | EM-32, EM-33, EM-34, EM-35 | New `MisCatalogRead` «Перегляд інтервенцій, співставлень і послуг обладнання» |
| POST interventions/sync | Z MisIntegrationController.cs:18 | EM-32 | New `InterventionsSync` «Інтервенції ЕСОЗ: Синхронізувати» |
| POST intervention-map, PUT intervention-map/{id} | Z MisIntegrationController.cs:24-25 | EM-33 | New `InterventionMapEdit` «Співставлення інтервенції: Зберегти» |
| DELETE intervention-map/{id} | Z MisIntegrationController.cs:26 | EM-33 | New `InterventionMapDelete` «Співставлення інтервенції: Видалити» |
| PUT analyzers/{id}/services | Z MisIntegrationController.cs:31 | EM-34 | New `AnalyzerServicesEdit` «Послуги обладнання: Зберегти» |
| POST analyzers/{id}/services/prefill | Z MisIntegrationController.cs:32 | EM-34 | New `AnalyzerServicesPrefill` «Послуги обладнання: Заповнити з показників» |
| POST analyzer-services/import | Z MisIntegrationController.cs:38-43 | EM-35 | New `AnalyzerServicesImport` «Послуга ЕСОЗ × аналізатори: Імпорт CSV» |
| PUT analyzer-services/{key} | Z MisIntegrationController.cs:46 | EM-35 | New `AnalyzerServiceCardEdit` «Картка послуги: Зберегти» |
| GET mis/catalog, mis/catalog/packages | Z MisIntegrationController.cs:57-68 | EM-36 | New `MisServiceCatalogRead` «Перегляд каталогу послуг для МІС» |
| POST mis/referrals | Z MisIntegrationController.cs:71-84 | EM-37, PAT-3 | New `MisReferralCreate` «Направлення МІС: Прийняти» |
| GET mis/referrals, mis/referrals/{id} | Z MisIntegrationController.cs:86-87 | EM-38 | New `MisReferralsRead` «Перегляд направлень МІС» |
| POST mis/referrals/{id}/cancel | Z MisIntegrationController.cs:88 | EM-38 | New `MisReferralCancel` «Направлення МІС: Скасувати» |
| PUT mis/referrals/{id}/items/{itemId}/indicators | Z MisIntegrationController.cs:89-90 | EM-38 | New `MisReferralIndicatorsSet` «Направлення МІС: Змінити обрані показники» |
| GET distribution/inbox, distribution/{orderId} | Z MisIntegrationController.cs:93-94 | EM-39, EM-14 | New `DistributionRead` «Перегляд розподілу направлень» |
| PUT distribution/{orderId} | Z MisIntegrationController.cs:95 | EM-39 | New `DistributionChange` «Розподіл: Змінити прилади» |
| POST distribution/{orderId}/auto | Z MisIntegrationController.cs:96 | EM-39 | New `DistributionAuto` «Розподіл: Розподілити автоматично» |
| POST distribution/{orderId}/confirm | Z MisIntegrationController.cs:97 | EM-39 | New `DistributionConfirm` «Розподіл: Підтвердити» |
| GET order-tests/{id}/analyzer-candidates, routing/log, analyzers/{id}/queue | Z MisIntegrationController.cs:137-138, 151-152 | EM-40, EM-41, EM-42 | New `RoutingRead` «Перегляд маршрутизації і черг приладів» |
| POST orders/{id}/reroute | Z MisIntegrationController.cs:141-148 | EM-41 | New `OrderReroute` «Замовлення: Перенаправити на інший прилад» |
| POST routing/preview | Z MisIntegrationController.cs:150 | EM-42 | New `RoutingPreview` «Маршрутизація: Попередній перегляд» |
| PUT order-tests/{id}/analyzer | Z MisIntegrationController.cs:155-162 | EM-41 | New `OrderTestReroute` «Тест: Перенаправити на інший прилад» |
| POST analyzers/{id}/reroute | Z MisIntegrationController.cs:165-172 | EM-41 | New `AnalyzerQueueReroute` «Аналізатор: Переназначити чергу» |
| POST results/{orderTestId}/assign-analyzer | Z WorklistQcController.cs:95-96 | EM-41 | existing `OrderTestAssignAnalyzer` (O Services/ResultPipelineService.cs:390; LisStateMachine.cs:128) |
| GET mis-events, mis-events/status | Z NotificationsController.cs:27-30 | EM-43 | New `MisEventsRead` «Перегляд подій для МІС» |
| POST mis-events/{id}/retry | Z NotificationsController.cs:31 | EM-43 | New `MisEventRetry` «Подія для МІС: Повторити доставку» |

## 7. eHealth

| Zip operation | Zip source | Rows | Right |
|---|---|---|---|
| GET ehealth/session | Z EhealthSignController.cs:15 | EM-8 | New `EhealthRead` «Перегляд ЕСОЗ: сесія, стан відправки, черга і способи підпису» |
| POST ehealth/session/link | Z EhealthSignController.cs:17 | EM-8 | New `EhealthSessionLink` «ЕСОЗ: Вхід, посилання на авторизацію» |
| POST ehealth/session/callback | Z EhealthSignController.cs:19 | EM-8 | New `EhealthSessionCallback` «ЕСОЗ: Вхід, підтвердження коду» |
| POST ehealth/session/refresh | Z EhealthSignController.cs:20 | EM-8 | New `EhealthSessionRefresh` «ЕСОЗ: Оновити сесію» |
| DELETE ehealth/session | Z EhealthSignController.cs:21 | EM-8 | New `EhealthSessionLogout` «ЕСОЗ: Вихід» |
| POST orders/{id}/ehealth/prepare | Z EhealthSignController.cs:23 | EM-17 | New `EhealthReportPrepare` «ЕСОЗ: Підготувати діагностичний звіт» |
| POST orders/{id}/ehealth/submit | Z EhealthSignController.cs:24 | EM-18, EM-21, EM-28 | New `EhealthReportSubmit` «ЕСОЗ: Підписати і відправити діагностичний звіт» |
| POST orders/{id}/ehealth/retry | Z EhealthSignController.cs:25 | EM-24 | New `EhealthReportRetry` «ЕСОЗ: Повторити відправку звіту» |
| GET orders/{id}/ehealth/status | Z EhealthSignController.cs:26 | EM-24 | `EhealthRead` |
| POST orders/{id}/ehealth/annul | Z EhealthSignController.cs:27 | EM-23 | New `EhealthReportAnnul` «ЕСОЗ: Анулювати звіт» |
| POST orders/{id}/ehealth/annul/prepare | Z EhealthSignController.cs:28 | EM-23 | New `EhealthReportAnnulPrepare` «ЕСОЗ: Підготувати анулювання звіту» |
| POST orders/{id}/ehealth/mock-sign | Z EhealthSignController.cs:30 | EM-18, EM-29 | New `EhealthReportMockSign` «ЕСОЗ: Тестовий підпис (Mock, Replay)» |
| GET ehealth/submissions | Z EhealthSignController.cs:33-36 | EM-25 | New `EhealthSubmissionsRead` «Перегляд відправок у ЕСОЗ» |
| GET ehealth/sign-queue | Z EhealthSignController.cs:38 | EM-20 | `EhealthRead` |
| POST ehealth/sign-queue/prepare | Z EhealthSignController.cs:40 | EM-20 | New `EhealthSignQueuePrepare` «ЕСОЗ: Підготувати пачку до підпису» |
| POST ehealth/sign-queue/submit | Z EhealthSignController.cs:42 | EM-20 | New `EhealthSignQueueSubmit` «ЕСОЗ: Поставити пачку в чергу відправки» |
| POST ehealth/sign-queue/sign | Z EhealthSignController.cs:44 | EM-20 | New `EhealthSignQueueSign` «ЕСОЗ: Підписати пачку серверним підписувачем» |
| GET ehealth/signers, ehealth/sign-sessions/{id} | Z EhealthSignController.cs:46, 50 | EM-19 | `EhealthRead` |
| POST ehealth/sign-sessions | Z EhealthSignController.cs:48 | EM-19 | New `EhealthSignSessionStart` «ЕСОЗ: Почати пакетний підпис» |
| POST ehealth/service-requests/find | Z EhealthSignController.cs:52 | EM-9, EM-10 | New `EhealthReferralFind` «ЕСОЗ: Пошук е-направлення» |
| POST orders/{id}/ehealth/specimens/prepare | Z EhealthSignController.cs:54 | EM-26 | New `EhealthSpecimensPrepare` «ЕСОЗ: Підготувати зразки до підпису» |
| POST orders/{id}/ehealth/specimens/submit | Z EhealthSignController.cs:56 | EM-26 | New `EhealthSpecimensSubmit` «ЕСОЗ: Поставити реєстрацію зразків у чергу» |
| POST ehealth/outbox/run | Z EhealthSignController.cs:57 | EM-21, EM-22 | New `EhealthOutboxRun` «ЕСОЗ: Обробити вихідну чергу зараз» |
| POST ehealth/outbox/{id}/retry | Z EhealthSignController.cs:58 | EM-21 | New `EhealthOutboxTaskRetry` «ЕСОЗ: Повторити задачу відправки» |
| POST ehealth/outbox/{id}/cancel | Z EhealthSignController.cs:59 | EM-21 | New `EhealthOutboxTaskCancel` «ЕСОЗ: Скасувати задачу відправки» |
| GET referrals/ehealth/lookup | Z ReferralsController.cs:30-35 | EM-11, EM-12, EM-14 | New `ReferralsRead` «Перегляд направлень: пошук е-направлення і журнал» (existing operation with no right in ours: O ReferralsController.cs:28-33 calls O Services/ReferralService.cs:114-130, which checks none; the right is put on the endpoint in task 17.1) |
| GET referrals/journal | Z ReferralsController.cs:38-40 | EM-14, EM-15 | `ReferralsRead` (existing operation with no right in ours: O ReferralsController.cs:36-38 calls O Services/ReferralService.cs:224-253, which checks none; the right is put on the endpoint in task 17.1) |
| GET conclusion-templates, conclusion-templates/{id} | Z ConclusionController.cs:15-18 | EM-30 | New `ConclusionTemplatesRead` «Перегляд шаблонів висновку» |
| POST conclusion-templates, PUT conclusion-templates/{id} | Z ConclusionController.cs:20-21 | EM-30 | New `ConclusionTemplateEdit` «Шаблон висновку: Зберегти» |
| DELETE conclusion-templates/{id} | Z ConclusionController.cs:22 | EM-30 | New `ConclusionTemplateDelete` «Шаблон висновку: Видалити» |
| GET orders/{id}/ehealth/conclusion; POST orders/{id}/ehealth/conclusion/indicators-text (saves nothing, Z :29) | Z ConclusionController.cs:25-26, 30-31 | EM-31 | New `OrderConclusionRead` «Перегляд висновку замовлення» |
| PUT orders/{id}/ehealth/conclusion | Z ConclusionController.cs:28 | EM-31 | New `OrderConclusionSave` «Висновок замовлення: Зберегти» |

## 8. Finance

| Zip operation | Zip source | Rows | Right |
|---|---|---|---|
| GET preauths, preauths/{id} | Z FinanceController.cs:19-20 | FQL-1, FQL-2, FQL-4 | New `PreauthRead` «Перегляд погоджень страхової» |
| POST preauths | Z FinanceController.cs:21 | FQL-1 | New `PreauthCreate` «Погодження страхової: Створити запит» |
| POST preauths/{id}/approve | Z FinanceController.cs:22 | FQL-2 | New `PreauthApprove` «Погодження страхової: Погодити» |
| POST preauths/{id}/reject | Z FinanceController.cs:23 | FQL-2 | New `PreauthReject` «Погодження страхової: Відхилити» |
| POST preauths/{id}/cancel | Z FinanceController.cs:24 | FQL-2 | New `PreauthCancel` «Погодження страхової: Скасувати» |
| POST preauths/{id}/apply | Z FinanceController.cs:25 | FQL-3 | New `PreauthApply` «Погодження страхової: Застосувати до замовлення» |
| GET cash/adapters, cash/registers, cash/shifts, cash/shifts/{id}, cash/shifts/{id}/z-report, cash/fiscal-receipts, finance/exports, finance/exports/{id}/payload | Z FinanceController.cs:36-37, 42-43, 45, 47, 52, 54 | FQL-5, 6, 8, 9, 10 | New `CashRead` «Перегляд кас, змін, фіскальних чеків і передач у фінмодуль» |
| POST cash/registers, PUT cash/registers/{id} | Z FinanceController.cs:38-39 | FQL-5 | New `CashRegisterEdit` «Каса: Зберегти касу» |
| POST cash/registers/{id}/shifts | Z FinanceController.cs:40 | FQL-6 | New `CashShiftOpen` «Каса: Відкрити зміну» |
| POST cash/shifts/{id}/close | Z FinanceController.cs:44 | FQL-6 | New `CashShiftClose` «Каса: Закрити зміну» |
| POST cash/fiscal-receipts/{id}/confirm | Z FinanceController.cs:48 | FQL-8 | New `FiscalReceiptConfirm` «Фіскальний чек: Підтвердити номер» |
| POST cash/fiscal-receipts/{id}/fail | Z FinanceController.cs:49 | FQL-8 | New `FiscalReceiptFail` «Фіскальний чек: Позначити збій» |
| POST cash/fiscal-receipts/{id}/retry | Z FinanceController.cs:50 | FQL-8 | New `FiscalReceiptRetry` «Фіскальний чек: Повторити» |
| POST finance/exports | Z FinanceController.cs:53 | FQL-9 | New `FinanceExportCreate` «Передача у фінмодуль: Сформувати пакет» |
| POST finance/exports/{id}/sent | Z FinanceController.cs:55 | FQL-9 | New `FinanceExportMarkSent` «Передача у фінмодуль: Позначити відправленим» |
| POST finance/exports/{id}/confirm | Z FinanceController.cs:56 | FQL-9 | New `FinanceExportConfirm` «Передача у фінмодуль: Підтвердити» |
| POST finance/exports/{id}/cancel | Z FinanceController.cs:57 | FQL-9 | New `FinanceExportCancel` «Передача у фінмодуль: Скасувати» |
| POST orders/{id}/payments (with a register) | Z BillingController.cs:62 | FQL-7 | existing `PaymentAdd` (O BillingController.cs:35) |
| GET finance/reports/revenue, finance/reports/receivables, finance/reports/margin | Z FinanceController.cs:68-70 | FQL-11, 12, 13 | New `FinanceReportsRead` «Перегляд фінансових звітів» |
| GET performer-invoices, performer-invoices/{id}, performer-settlements, performer-quality, performer-evaluations | Z FinanceController.cs:81-82, 88, 90-91 | FQL-14, 17, 18, 19 | New `PerformerSettlementsRead` «Перегляд розрахунків і якості зовнішніх лабораторій» |
| POST performer-invoices | Z FinanceController.cs:83 | FQL-14 | New `PerformerInvoiceCreate` «Рахунок виконавця: Зареєструвати» |
| POST performer-invoices/{id}/reconcile | Z FinanceController.cs:84 | FQL-15 | New `PerformerInvoiceReconcile` «Рахунок виконавця: Звірити» |
| POST performer-invoices/{id}/resolve | Z FinanceController.cs:85 | FQL-16 | New `PerformerInvoiceResolve` «Рахунок виконавця: Прийняти розбіжність» |
| POST performer-invoices/{id}/pay | Z FinanceController.cs:86 | FQL-16 | New `PerformerInvoicePay` «Рахунок виконавця: Оплатити» |
| POST performer-invoices/{id}/cancel | Z FinanceController.cs:87 | FQL-16 | New `PerformerInvoiceCancel` «Рахунок виконавця: Скасувати» |
| POST performer-evaluations | Z FinanceController.cs:92 | FQL-19 | New `PerformerEvaluationSave` «Оцінка виконавця: Зберегти» |
| DELETE payers/{id} | Z BillingController.cs:21 | FQL-20 | New `PayerDelete` «Довідник платників: Видалити або перенести в архів» |
| DELETE price-lists/{id} | Z BillingController.cs:27 | FQL-21 | New `PriceListDelete` «Прайс-листи: Видалити або перенести в архів» |
| POST price-lists/{id}/packages, PUT price-lists/{id}/packages/{packageId} | Z BillingController.cs:29-30 | FQL-22 | New `PricePackageEdit` «Прайс-листи: Зберегти пакет послуг» |
| DELETE price-lists/{id}/packages/{packageId} | Z BillingController.cs:31 | FQL-22 | New `PricePackageDelete` «Прайс-листи: Видалити пакет послуг» |
| POST price-lists/{id}/import-prices | Z BillingController.cs:33-49 | FQL-23 | New `PriceListPricesImport` «Прайс-листи: Імпорт цін з CSV» |
| POST price-lists, PUT price-lists/{id} | Z BillingController.cs:24-25 | FQL-24 | existing `PriceListsEdit` (O BillingController.cs:21-22) |
| POST billing/quote | Z BillingController.cs:57 | FQL-25 | New `BillingQuote` «Оплата: Попередній розрахунок вартості» (existing operation with no right in ours: O BillingController.cs:30 calls O Services/BillingService.cs:191-210, which checks none; the right is put on the endpoint in task 17.1) |
| POST clients, PUT clients/{id} (BillingService.SavePayerAsync, as POST and PUT payers) | Z ClientsController.cs:16-17 | FQL-32 | existing `PayersEdit` (O BillingController.cs:17-18) |
| DELETE clients/{id} (BillingService.DeletePayerAsync, as DELETE payers) | Z ClientsController.cs:19 | FQL-32 | `PayerDelete` |
| POST clients/{id}/registry | Z ClientsController.cs:28-36 | FQL-35 | existing `ClientRegistryImport` (O ClientsController.cs:22-23) |

## 9. Queue and partner portals

| Zip operation | Zip source | Rows | Right |
|---|---|---|---|
| GET partner-keys | Z PartnerPortalController.cs:17 | FQL-38 | New `PartnerKeysRead` «Перегляд ключів доступу до порталів» |
| POST partner-keys | Z PartnerPortalController.cs:19 | FQL-38 | New `PartnerKeyIssue` «Ключ порталу: Видати» |
| POST partner-keys/{id}/revoke | Z PartnerPortalController.cs:20 | FQL-38 | New `PartnerKeyRevoke` «Ключ порталу: Відкликати» |
| GET partner/me, partner/orders, partner/orders/{id}, partner/orders/{id}/report.pdf, partner/critical, partner/catalog, partner/orders/{id}/labels, partner/invoices, partner/invoices/{id}/print; POST partner/orders | Z PartnerPortalController.cs:32-55 | FQL-39, 40, 41 | public (partner key in X-MedLink-Partner-Key, Z PartnerPortalController.cs:29) |
| GET queue/services, queue/rooms, queue/report | Z QueueController.cs:19-20, 25-26, 46-47 | FQL-42, FQL-46 | New `QueueSetupRead` «Перегляд послуг, кабінетів і звіту електронної черги» |
| GET queue/tickets | Z QueueController.cs:31 | FQL-45 | New `QueueTicketsRead` «Перегляд талонів електронної черги» |
| POST queue/services, PUT queue/services/{id} | Z QueueController.cs:21-22 | FQL-42 | New `QueueServiceEdit` «Електронна черга: Зберегти послугу» |
| POST queue/rooms, PUT queue/rooms/{id} | Z QueueController.cs:27-28 | FQL-42 | New `QueueRoomEdit` «Електронна черга: Зберегти кабінет» |
| POST queue/tickets | Z QueueController.cs:33 | FQL-45 | New `QueueTicketIssue` «Талон: Видати в реєстратурі» |
| POST queue/call-next | Z QueueController.cs:35 | FQL-45 | New `QueueCallNext` «Електронна черга: Викликати наступного» |
| POST queue/tickets/{id}/recall | Z QueueController.cs:36 | FQL-45 | New `QueueTicketRecall` «Талон: Повторний виклик» |
| POST queue/tickets/{id}/start | Z QueueController.cs:37 | FQL-45 | New `QueueTicketStart` «Талон: Почати обслуговування» |
| POST queue/tickets/{id}/done | Z QueueController.cs:38 | FQL-45 | New `QueueTicketDone` «Талон: Завершити обслуговування» |
| POST queue/tickets/{id}/no-show | Z QueueController.cs:39 | FQL-45 | New `QueueTicketNoShow` «Талон: Пацієнт не з'явився» |
| POST queue/tickets/{id}/return | Z QueueController.cs:40 | FQL-45 | New `QueueTicketReturn` «Талон: Повернути в чергу» |
| POST queue/tickets/{id}/cancel | Z QueueController.cs:41 | FQL-45 | New `QueueTicketCancel` «Талон: Скасувати» |
| POST queue/tickets/{id}/link-order | Z QueueController.cs:43 | FQL-45 | New `QueueTicketLinkOrder` «Талон: Прив'язати до замовлення» |
| GET queue/public/services, queue/public/board, queue/public/rooms/{id}, queue/public/tickets/{accessCode}; POST queue/public/tickets, queue/public/check-in | Z QueueController.cs:59-69 | FQL-43, FQL-44 | public while the queue module is on |

## 10. Pathology and cytology

| Zip operation | Zip source | Rows | Right |
|---|---|---|---|
| GET pathology/incoming, pathology/cases, pathology/summary, pathology/cases/{id}, pathology/archive, pathology/issues/{id}/act.pdf, pathology/rooms, pathology/staff, pathology/cases/{id}/dispatches, pathology/dictionaries, pathology/cases/{id}/form014, pathology/cases/{id}/form014.pdf | Z PathologyController.cs:15, 23-25, 41, 44, 49, 52, 54, 62, 64-66 | PAT-4, 8, 9, 10, 27, 29, 35, 37, 38 | New `PathologyRead` «Перегляд патоморфології: прийом, журнал, справа, архів, форма 014/о» |
| GET pathology/cytology/analytics; GET pathology/cases/{id}/wsi, pathology/send-outs, pathology/devices, pathology/blocks/{id}/history, pathology/analytics | Z PathologyController.cs:60-61; Z PathologyExtController.cs:20, 29, 34, 37, 40 | PAT-33, 41, 44, 45, 46, 47 | New `PathologyJournalRead` «Перегляд аналітики і розширеного журналу патоморфології» |
| POST pathology/referrals | Z PathologyController.cs:17 | PAT-3 | New `PathologyReferralCreate` «Патоморфологія: Створити направлення» |
| POST pathology/incoming/{id}/accept | Z PathologyController.cs:18 | PAT-4, PAT-5 | New `PathologyIntakeAccept` «Патоморфологія: Прийняти матеріал» |
| POST pathology/incoming/{id}/reject | Z PathologyController.cs:19 | PAT-6 | New `PathologyIntakeReject` «Патоморфологія: Відмовити в прийомі» |
| POST pathology/incoming/{id}/query | Z PathologyController.cs:20 | PAT-7 | New `PathologyIntakeQuery` «Патоморфологія: Запит лікарю-направнику» |
| PUT pathology/cases/{id}/gross, POST pathology/cases/{id}/blocks (both SaveGrossAsync) | Z PathologyController.cs:26-27 | PAT-11, PAT-18 | New `PathologyGrossSave` «Патоморфологія: Вирізка» |
| POST pathology/scan | Z PathologyController.cs:29 | PAT-12, PAT-13, PAT-44 | New `PathologyStageScan` «Патоморфологія: Етап обробки за штрихкодом» |
| POST pathology/cases/{id}/advance | Z PathologyController.cs:30 | PAT-12, PAT-13 | New `PathologyStageAdvance` «Патоморфологія: Етап обробки справи» |
| POST pathology/cases/{id}/additional | Z PathologyController.cs:31 | PAT-14 | New `PathologyAdditionalStudy` «Патоморфологія: Додаткове фарбування або ІГХ» |
| POST pathology/slides/{id}/ready | Z PathologyController.cs:32 | PAT-15 | New `PathologySlideReady` «Патоморфологія: Скельце ІГХ готове» |
| PUT pathology/cases/{id}/report | Z PathologyController.cs:34 | PAT-16, 17, 18, 19 | New `PathologyReportSave` «Патоморфологія: Зберегти висновок» |
| POST pathology/cases/{id}/report/preliminary | Z PathologyController.cs:35 | PAT-20 | New `PathologyReportPreliminary` «Патоморфологія: Попередній висновок» |
| POST pathology/cases/{id}/report/sign | Z PathologyController.cs:36 | PAT-18, 21, 22, 23, 24 | New `PathologyReportSign` «Патоморфологія: Підписати висновок» |
| POST pathology/cases/{id}/report/addendum | Z PathologyController.cs:37 | PAT-25 | New `PathologyAddendum` «Патоморфологія: Доповнення до висновку» |
| POST pathology/cases/{id}/cito-notice | Z PathologyController.cs:38 | PAT-26 | New `PathologyCitoNotice` «Патоморфологія: Повідомлення CITO» |
| POST pathology/blocks/{id}/issue | Z PathologyController.cs:42 | PAT-27 | New `PathologyBlockIssue` «Патоморфологія: Видати блоки або скельця» |
| POST pathology/blocks/{id}/return | Z PathologyController.cs:45 | PAT-27 | New `PathologyBlockReturn` «Патоморфологія: Повернення блоків або скелець» |
| POST pathology/slides/{id}/dispose | Z PathologyController.cs:47 | PAT-28 | New `PathologySlideDispose` «Патоморфологія: Списати скельце» |
| PUT pathology/blocks/{id}/storage | Z PathologyController.cs:48 | PAT-23, PAT-27 | New `PathologyBlockStorageSet` «Патоморфологія: Місце зберігання блока» |
| POST pathology/rooms | Z PathologyController.cs:50 | PAT-27 | New `PathologyRoomCreate` «Патоморфологія: Додати приміщення архіву» |
| PUT pathology/methods/{code}/price | Z PathologyController.cs:51 | PAT-30 | New `PathologyMethodPriceSet` «Патоморфологія: Ціна методу фарбування» |
| POST pathology/cases/{id}/dispatch | Z PathologyController.cs:53 | PAT-29 | New `PathologyReportDispatch` «Патоморфологія: Надіслати висновок» |
| POST pathology/cases/{id}/prepare | Z PathologyController.cs:57 | PAT-31 | New `CytologyPrepare` «Цитологія: Приготувати препарати» |
| POST pathology/cases/{id}/prepare-repeat | Z PathologyController.cs:58 | PAT-31 | New `CytologyPrepareRepeat` «Цитологія: Повторне приготування» |
| POST pathology/cases/{id}/screening | Z PathologyController.cs:59 | PAT-32 | New `CytologyScreening` «Цитологія: Скринінг» |
| PUT pathology/slides/{id}/wsi | Z PathologyExtController.cs:18 | PAT-41 | New `PathologyWsiAttach` «Патоморфологія: Прикріпити цифрове скельце» |
| DELETE pathology/slides/{id}/wsi | Z PathologyExtController.cs:19 | PAT-41 | New `PathologyWsiDetach` «Патоморфологія: Відкріпити цифрове скельце» |
| POST pathology/slides/{id}/control | Z PathologyExtController.cs:23 | PAT-42 | New `PathologyIhcControlSet` «Патоморфологія: Результат контролю ІГХ» |
| POST pathology/cases/{id}/cito-discrepancy | Z PathologyExtController.cs:25 | PAT-43 | New `PathologyCitoDiscrepancySet` «Патоморфологія: Розбіжність термінового і планового висновку» |
| POST pathology/blocks/{id}/send-out | Z PathologyExtController.cs:28 | PAT-46 | New `PathologyBlockSendOut` «Патоморфологія: Відправити блок у зовнішню лабораторію» |
| POST pathology/send-outs/{id}/return | Z PathologyExtController.cs:30 | PAT-46 | New `PathologySendOutReturn` «Патоморфологія: Повернення блока із зовнішньої лабораторії» |
| POST pathology/send-outs/{id}/cancel | Z PathologyExtController.cs:31 | PAT-46 | New `PathologySendOutCancel` «Патоморфологія: Скасувати відправку блока» |
| POST pathology/devices, PUT pathology/devices/{id} (both SaveDeviceAsync) | Z PathologyExtController.cs:35-36 | PAT-44 | New `PathologyDeviceEdit` «Патоморфологія: Зберегти пристрій обробки» |
| GET, POST, PUT, DELETE dictionaries/{name} for path-methods, path-material-types, path-fixatives, path-reject-reasons, path-templates, path-rooms, path-ihc-rules, path-cytology, path-prices; POST dictionaries/import | Z ContextDictionariesController.cs:106-128, 147-169; names Z Services/DictionaryAdapters.cs:91-141 | PAT-18, 19, 30, 34, 35, 36 | existing `DictionaryEntryCreate`, `DictionaryEntryUpdate`, `DictionaryEntryDelete`, `DictionaryImport` (O ContextDictionariesController.cs:79-80, 100-108) |
| POST mis/referrals with type PATHOLOGY | Z MisIntegrationController.cs:71-84 | PAT-3 | `MisReferralCreate` (section 6) |

## 11. In-app guide

Zip source for this section: `src/MedLink.Guide/GuideEndpoints.cs` (task 30.1 reads the Guide projects in full; operations found there are added to this section then).

| Zip operation | Zip source | Rows | Right |
|---|---|---|---|
| GET apps/{appCode}/catalog, scenarios/{id}/play, media/{id}, presentations, presentations/{code}/{kind}, progress/me | Z GuideEndpoints.cs:30-55, 58-59 | M1 | New `GuideRead` «Перегляд і відтворення інструкцій» |
| POST progress | Z GuideEndpoints.cs:56-57 | M1 | New `GuideProgressSave` «Інструкції: Зберегти прогрес» |
| POST anchor-reports | Z GuideEndpoints.cs:60-61 | M1 | New `GuideAnchorReport` «Інструкції: Повідомити про якір» |
| GET apps/{appCode}/tree, scenarios/{id}, scenarios/{id}/export, apps/{appCode}/sets, apps/{appCode}/anchors, apps/{appCode}/anchors/health | Z GuideEndpoints.cs:66-67, 83-84, 105-106, 110-111, 124-125, 128-129 | M1 | New `GuideEditorRead` «Перегляд конструктора інструкцій» |
| POST apps | Z GuideEndpoints.cs:64-65 | M1 | New `GuideAppSave` «Конструктор інструкцій: Зберегти застосунок» |
| POST folders | Z GuideEndpoints.cs:69-70 | M1 | New `GuideFolderCreate` «Конструктор інструкцій: Створити папку» |
| PUT folders/{id} | Z GuideEndpoints.cs:71-72 | M1 | New `GuideFolderUpdate` «Конструктор інструкцій: Редагувати папку» |
| DELETE folders/{id} | Z GuideEndpoints.cs:73-77 | M1 | New `GuideFolderDelete` «Конструктор інструкцій: Видалити папку» |
| POST folders/{id}/move | Z GuideEndpoints.cs:78-79 | M1 | New `GuideFolderMove` «Конструктор інструкцій: Перемістити папку» |
| POST scenarios | Z GuideEndpoints.cs:81-82 | M1 | New `GuideScenarioCreate` «Конструктор інструкцій: Створити інструкцію» |
| PUT scenarios/{id} | Z GuideEndpoints.cs:85-86 | M1 | New `GuideScenarioUpdate` «Конструктор інструкцій: Редагувати інструкцію» |
| DELETE scenarios/{id} | Z GuideEndpoints.cs:87-91 | M1 | New `GuideScenarioDelete` «Конструктор інструкцій: Видалити інструкцію» |
| POST scenarios/{id}/duplicate | Z GuideEndpoints.cs:92-93 | M1 | New `GuideScenarioDuplicate` «Конструктор інструкцій: Копіювати інструкцію» |
| PUT scenarios/{id}/steps | Z GuideEndpoints.cs:94-95 | M1 | New `GuideStepsReplace` «Конструктор інструкцій: Зберегти кроки» |
| PUT scenarios/{id}/variables | Z GuideEndpoints.cs:96-97 | M1 | New `GuideVariablesReplace` «Конструктор інструкцій: Зберегти змінні» |
| POST scenarios/{id}/publish | Z GuideEndpoints.cs:98-102 | M1 | New `GuideScenarioPublish` «Конструктор інструкцій: Опублікувати інструкцію» |
| POST scenarios/{id}/unpublish | Z GuideEndpoints.cs:103-104 | M1 | New `GuideScenarioUnpublish` «Конструктор інструкцій: Зняти інструкцію з публікації» |
| POST apps/{appCode}/import | Z GuideEndpoints.cs:107-108 | M1 | New `GuideImport` «Конструктор інструкцій: Імпорт» |
| POST sets | Z GuideEndpoints.cs:112-113 | M1 | New `GuideSetCreate` «Конструктор інструкцій: Створити набір» |
| PUT sets/{id} | Z GuideEndpoints.cs:114-115 | M1 | New `GuideSetUpdate` «Конструктор інструкцій: Редагувати набір» |
| DELETE sets/{id} | Z GuideEndpoints.cs:116-120 | M1 | New `GuideSetDelete` «Конструктор інструкцій: Видалити набір» |
| PUT sets/{id}/items | Z GuideEndpoints.cs:121-122 | M1 | New `GuideSetItemsReplace` «Конструктор інструкцій: Зберегти склад набору» |
| PUT anchors/{id} | Z GuideEndpoints.cs:126-127 | M1 | New `GuideAnchorUpdate` «Конструктор інструкцій: Редагувати якір» |
| POST anchor-reports/{id}/accept | Z GuideEndpoints.cs:130-131 | M1 | New `GuideAnchorReportAccept` «Конструктор інструкцій: Прийняти звіт про якір» |
| POST media | Z GuideEndpoints.cs:133-135 | M1 | New `GuideMediaUpload` «Конструктор інструкцій: Завантажити медіа» |

## Left out

- Rows out of scope (proposal.md, "Not in scope"): PRESENT rows EM-6, EM-56, FQL-28, 29, 30, 36, 53, PAT-1, PAT-2, RDQ-C1, D3, J1, and FQL-49 (found present: our O OrdersSamplesController.cs:102-109, `OrderPrintReport`); EM-44 (read-only bridge to the MIS database); RDQ-J4 None-mode guard (its CORS part is present in ours, findings-4 J4); RDQ-J7 (`AuthConfigController.cs`, not read); RDQ-M2 (identity simulator); RDQ-J11 (schema tools). Their zip operations get no new right.
- Zip operations behind no findings row: GET orders/{id}/mis-link (Z D2JournalController.cs:36-52). Zip operations of features we already have and no in-scope row changes (orders, samples, sections, analyzers, connectors, QC, microbiology, analytics, send-out, attachments, patients, norms, favorites, users, numerators) keep our existing operations and are not listed.
- Connector-local endpoints: /print/zpl, /print/printers, /print/test (Z src/MedLink.LabConnector/Printing/PrintEndpoints.cs:16, 22, 25) and /, /status.json, /api/messages, /api/reload-config, /api/test-message, /api/clear-buffer, /healthz (Z src/MedLink.LabConnector/Status/StatusEndpoints.cs:24, 27, 30, 32, 35, 38, 45) are served by the connector process, not the LIS API: no LIS right.
- `src/MedLink.Guide.DemoHost/Program.cs`: demo host, not the LIS API.

## Check of task 15.1: rows and their rights

Every in-scope row is listed. "No operation of its own" means the zip implements the row inside an operation named here or in the background, so it needs no right of its own.

Pathology (PAT): PAT-3 `PathologyReferralCreate`, `MisReferralCreate`; PAT-4 `PathologyRead`, `PathologyIntakeAccept`; PAT-5 `PathologyIntakeAccept`; PAT-6 `PathologyIntakeReject`; PAT-7 `PathologyIntakeQuery`; PAT-8, 9, 10 `PathologyRead`; PAT-11 `PathologyGrossSave`; PAT-12, 13 `PathologyStageScan`, `PathologyStageAdvance`; PAT-14 `PathologyAdditionalStudy`; PAT-15 `PathologySlideReady`; PAT-16, 17 `PathologyReportSave`; PAT-18 dictionary rights (path-templates), `PathologyGrossSave`, `PathologyReportSave`, `PathologyReportSign`; PAT-19 dictionary rights (path-ihc-rules), `PathologyReportSave`; PAT-20 `PathologyReportPreliminary`; PAT-21, 22, 24 `PathologyReportSign`; PAT-23 `PathologyReportSign`, `PathologyBlockStorageSet`; PAT-25 `PathologyAddendum`; PAT-26 `PathologyCitoNotice`; PAT-27 `PathologyRead`, `PathologyBlockIssue`, `PathologyBlockReturn`, `PathologyBlockStorageSet`, `PathologyRoomCreate`; PAT-28 `PathologySlideDispose`; PAT-29 `PathologyReportDispatch`, `PathologyRead`; PAT-30 `PathologyMethodPriceSet`, dictionary rights (path-methods); PAT-31 `CytologyPrepare`, `CytologyPrepareRepeat`; PAT-32 `CytologyScreening`; PAT-33 `PathologyJournalRead`; PAT-34 dictionary rights (path-cytology); PAT-35 dictionary rights (path-* dictionaries), `PathologyRead`; PAT-36 dictionary rights (path-prices); PAT-37, 38 `PathologyRead`; PAT-39 no operation of its own (retention constant in sample processing); PAT-40 no operation of its own (module switch, task 18.1; setting saved by `LabSettingsUpdate`); PAT-41 `PathologyWsiAttach`, `PathologyWsiDetach`, `PathologyJournalRead`; PAT-42 `PathologyIhcControlSet`; PAT-43 `PathologyCitoDiscrepancySet`; PAT-44 `PathologyDeviceEdit`, `PathologyJournalRead`, `PathologyStageScan`; PAT-45 `PathologyJournalRead`; PAT-46 `PathologyBlockSendOut`, `PathologySendOutReturn`, `PathologySendOutCancel`, `PathologyJournalRead`; PAT-47 `PathologyJournalRead`; PAT-48 `LabSettingsUpdate`; PAT-49 no API operation (menu and pages; route guards, task 19.1); PAT-50 no operation of its own (audit inside the pathology operations).

eHealth and MIS (EM): EM-1, 2, 3, 4, 5, 7 no operation of their own (eHealth client inside the eHealth operations); EM-8 `EhealthRead`, `EhealthSessionLink`, `EhealthSessionCallback`, `EhealthSessionRefresh`, `EhealthSessionLogout`; EM-9, 10 `EhealthReferralFind`; EM-11, 12 `ReferralsRead` (existing referral lookup); EM-13 no operation of its own (inside existing order operations); EM-14 `ReferralsRead` (existing referral lookup and journal), `DistributionRead`; EM-15 `ReferralsRead` (existing referral journal); EM-16 no operation of its own (inside existing order create); EM-17 `EhealthReportPrepare`; EM-18 `EhealthReportSubmit`, `EhealthReportMockSign`; EM-19 `EhealthRead`, `EhealthSignSessionStart`; EM-20 `EhealthRead`, `EhealthSignQueuePrepare`, `EhealthSignQueueSubmit`, `EhealthSignQueueSign`; EM-21 `EhealthReportSubmit`, `EhealthOutboxRun`, `EhealthOutboxTaskRetry`, `EhealthOutboxTaskCancel`; EM-22 `EhealthOutboxRun` (background outbox); EM-23 `EhealthReportAnnulPrepare`, `EhealthReportAnnul`; EM-24 `EhealthRead`, `EhealthReportRetry`; EM-25 `EhealthSubmissionsRead`; EM-26 `EhealthSpecimensPrepare`, `EhealthSpecimensSubmit`; EM-27 no operation of its own (eHealth client call, no zip endpoint); EM-28 `EhealthReportSubmit`; EM-29 `EhealthReportMockSign` (mock double otherwise internal); EM-30 `ConclusionTemplatesRead`, `ConclusionTemplateEdit`, `ConclusionTemplateDelete`; EM-31 `OrderConclusionRead`, `OrderConclusionSave`; EM-32 `MisCatalogRead`, `InterventionsSync`; EM-33 `MisCatalogRead`, `InterventionMapEdit`, `InterventionMapDelete`; EM-34 `MisCatalogRead`, `AnalyzerServicesEdit`, `AnalyzerServicesPrefill`; EM-35 `MisCatalogRead`, `AnalyzerServicesImport`, `AnalyzerServiceCardEdit`; EM-36 `MisServiceCatalogRead`; EM-37 `MisReferralCreate`; EM-38 `MisReferralsRead`, `MisReferralCancel`, `MisReferralIndicatorsSet`; EM-39 `DistributionRead`, `DistributionChange`, `DistributionAuto`, `DistributionConfirm`; EM-40 `RoutingRead` (automatic routing runs inside order and distribution operations); EM-41 `RoutingRead`, `OrderReroute`, `OrderTestReroute`, `AnalyzerQueueReroute`, existing `OrderTestAssignAnalyzer`; EM-42 `RoutingRead`, `RoutingPreview`; EM-43 `MisEventsRead`, `MisEventRetry` (background delivery); EM-45, 46, 47 `ReportsRead`; EM-48 `ReportsRead`, `StatDailyRebuild`; EM-49 no operation of its own (queued at existing release); EM-50 `NotificationsRead`, `NotificationRetry`, `NotificationsRun` (background sending); EM-51 no operation of its own (staff notices from critical alerts); EM-52 `NotificationsRead`, `NotificationChannelSet`; EM-53, 55 no operation of their own (settings saved by `LabSettingsUpdate`); EM-54 no operation of its own (inside existing release).

Finance, queue, logistics (FQL): FQL-1 `PreauthCreate`, `PreauthRead`; FQL-2 `PreauthApprove`, `PreauthReject`, `PreauthCancel`, `PreauthRead`; FQL-3 `PreauthApply`; FQL-4 `PreauthRead`; FQL-5 `CashRead`, `CashRegisterEdit`; FQL-6 `CashRead`, `CashShiftOpen`, `CashShiftClose`; FQL-7 existing `PaymentAdd`; FQL-8 `CashRead`, `FiscalReceiptConfirm`, `FiscalReceiptFail`, `FiscalReceiptRetry`; FQL-9 `CashRead`, `FinanceExportCreate`, `FinanceExportMarkSent`, `FinanceExportConfirm`, `FinanceExportCancel`; FQL-10 `CashRead`; FQL-11, 12, 13 `FinanceReportsRead`; FQL-14 `PerformerInvoiceCreate`, `PerformerSettlementsRead`; FQL-15 `PerformerInvoiceReconcile`; FQL-16 `PerformerInvoiceResolve`, `PerformerInvoicePay`, `PerformerInvoiceCancel`; FQL-17, 18 `PerformerSettlementsRead`; FQL-19 `PerformerEvaluationSave`, `PerformerSettlementsRead`; FQL-20 `PayerDelete`; FQL-21 `PriceListDelete`; FQL-22 `PricePackageEdit`, `PricePackageDelete`; FQL-23 `PriceListPricesImport`; FQL-24 existing `PriceListsEdit`; FQL-25 `BillingQuote` (existing quote); FQL-26, 27 no API operation (pricing page uses the rights above); FQL-31 no API operation (buttons by right in the UI); FQL-32 existing `PayersEdit`, `PayerDelete`; FQL-33, 34, 37 no API operation (UI); FQL-35 existing `ClientRegistryImport`; FQL-38 `PartnerKeysRead`, `PartnerKeyIssue`, `PartnerKeyRevoke`; FQL-39, 40, 41 public (partner key); FQL-42 `QueueSetupRead`, `QueueServiceEdit`, `QueueRoomEdit`; FQL-43, 44 public (queue module on); FQL-45 `QueueTicketsRead`, `QueueTicketIssue`, `QueueCallNext`, `QueueTicketRecall`, `QueueTicketStart`, `QueueTicketDone`, `QueueTicketNoShow`, `QueueTicketReturn`, `QueueTicketCancel`, `QueueTicketLinkOrder`; FQL-46 `QueueSetupRead`; FQL-47 `SampleExternalBarcodeBind`, `SampleExternalBarcodeUnbind`; FQL-48 `PreanalyticsRead`; FQL-50 `PreanalyticsRead`, `CourierRouteCreate`, `CourierRouteUpdate`, `CourierRouteDelete`; FQL-51 `PreanalyticsRead`, `ManifestRouteAssign`, `CourierCheckpointScan`; FQL-52 `PreanalyticsRead`; FQL-54, 56, 59 existing `ManifestReceive`; FQL-55 existing `ManifestCreate`, `ManifestEdit`; FQL-57 no API operation (UI tab); FQL-58 existing `ManifestCreate`; FQL-60 `TransportContainersRead`, `ContainerTypeCreate`, `ContainerTypeUpdate`, `ContainerTypeDelete`; FQL-61 `TransportContainersRead`, `ContainerCreate`; FQL-62 `ContainerPack`, `ContainerUnpack`, `ContainerDelete`; FQL-63 `ContainerSeal`, `ContainerDispatch`; FQL-64 `ContainerReceive`, `ContainerReturn`, `ContainerMarkLost`; FQL-65 no API operation (page uses the container rights); FQL-66, 68, 71 `LabSettingsUpdate`; FQL-67 no operation of its own (module gate, task 18.1); FQL-69 no API operation (settings page and menu); FQL-70 `ClinicProfilesRead`, `ClinicProfileApply`; FQL-72 no operation of its own (inside existing order and sample operations); FQL-73 `LabSettingsUpdate`, `SampleExternalBarcodeBind`.

Results, dictionaries, quality, other (RDQ): A1, A2, A3, A5, A7, A8, A9, A10, A11, A12, A14, A15, A16 no operation of their own (inside the existing result operations of section 3); A4 `ResultsRead`, `OrderRecalculate`, `DictionariesRead`; A6 `ResultsRead`, `OrderTestAcceptAttempt`; A13 existing `ResultsAutoVerify`; A17 `CompetenciesRead` (gate inside existing verify); B1 `CalibrationsRead`, `CalibrationCreate`, `CalibrationUpdate`, `CalibrationDelete`; B2 `CalibrationsRead`; B3 no operation of its own (inside existing result entry; settings by `LabSettingsUpdate`); B4 no API operation (page uses the calibration rights); C2 `CriticalAlertsRun` (background escalation); C3 `CriticalAlertsRead`, `CriticalAlertsRun`; C4 existing `PanicCallCreate`; D1, D2 existing `ResultsRead`; E1 `SopsRead`, `SopCreate`, `SopActivate`, `SopsForScreenRead`, `SopAcknowledge`, `SopAcknowledgementsRead`; E2 `CompetenciesRead`, `CompetencyGrant`, `CompetencyRevoke`; E3 `PatientConsentsRead`, `PatientConsentSet`; E4 `PatientDuplicatesRead`; E5 `PatientMergePreview`, `PatientMerge`, `PatientMergesRead`; E6 no API operation (page uses the quality rights); F1 dictionary rights, `DictionariesRead`; F2, F3, F4, F5, F6, F7 dictionary rights; F8 existing `DictionaryImport`; F9 `DictionariesRead`; F10, F11, F13 no operation of their own (inside dictionary operations); F12 no operation of its own (seed, tasks 13.1 and 21.4); G1 existing `ResultsRead`; G2 `ReportTemplatesRead`, `ReportTemplateCreate`, `ReportTemplateUpdate`, `ReportTemplateActivate`, `ReportTemplateDelete`; G3 `ResultsRead`, `ReportArchiveCreate` (automatic copy at existing release); G4 no operation of its own (report rendering); G5 `BloodGroupJournalRead`; G6 `SectionJournalExport`; H1 `BiobankRetrieve`; H2 `BiobankDisposalActRead`; H3 `ReagentConsumptionRead`; H4 existing `ReagentConsume`; I1, I3, I4 `LabSettingsUpdate` (I3 and I4 act inside existing verify and reopen); I2 `ClinicProfilesRead`, `ClinicProfileApply`; I5, I6 `LabSettingsUpdate` and the existing connector API; J2 no operation of its own (masking of responses, task 18.2); J3 no operation of its own (existing /health); J5 `PortalLinkIssue`, public signed link (task 17.2); J6, J9, J10 no operation of their own; J8 `TenantContextRead`; K1-K6 existing connector API (API key); K7, K8, K9 connector process, no LIS API operation; L1 existing `SampleStageAdd`, `WorkflowTemplateEdit`; M1 the section 11 rights; M3 no API operation (demo data tool, task 20.7); N1 no API operation (access-denied screen, task 19.1); N2, N3, N4, N5, N6 no API operation (UI).

New rights: 223 (section 1: 4, 2: 1, 3: 26, 4: 21, 5: 13, 6: 24, 7: 28, 8: 31, 9: 16, 10: 34, 11: 25).

## Roles (task 15.2)

Legend:
- LAB_ADMIN holds every right (operation-rights spec, Requirement «Rights only through roles»), so the Roles column lists the other roles. «—» means LAB_ADMIN only, and is written only where a document or the zip code makes the right admin-only. "All roles" means LAB_DOCTOR, LAB_TECHNICIAN, PHLEBOTOMIST, LOGISTICS_COURIER, REGISTRAR. Existing rights keep their roles in `db/seed/security.json` (conventions above; design.md, Non-Goals).
- SPEC: `specs/operation-rights/spec.md`, the Requirement named in «».
- ТЗ: `feedback-on-lab/ТЕХНІЧНЕ ЗАВДАННЯ v4 — модуль «Лабораторна інформаційна система» (MedLink LIS 4.4.md`. It is Markdown, so every ТЗ citation gives the section number and heading; the page cannot be determined.
- КОНЦ: `feedback-on-lab/Концепція лабораторної інформаційної системи MedLink LIS 4.0.md`, §5 «Ролі»; the page cannot be determined. The zip project's `docs/КОНЦЕПЦІЯ_ЛІС_MedLink_v4.4.md` §5 «Ролі» has the same table.
- RP: the zip project's `docs/ROLE_POLICY.md`, the role table the ТЗ §27.12 «Безпека за замовчуванням» names («Повна таблиця «роль → що може» — docs/ROLE_POLICY.md»); the page cannot be determined. RP §1 «Як працює захист»: reads are set by `[LabRead]` on controllers, writes by the services' `_policy.Require`.
- Z `path`:line: a code file of the zip project (`feedback-on-lab/MedLink_LIS_sources_20261111/`), path from `src/MedLink.LIS.Api/` unless it starts with `src/` or `tests/`. Read policies (Z `Infrastructure/LabAccess.cs:46-55`): Employee = all roles; Creators = REGISTRAR, LAB_DOCTOR, PHLEBOTOMIST, LAB_TECHNICIAN; LabStaff = LAB_DOCTOR, LAB_TECHNICIAN; Doctor = LAB_DOCTOR; Cashiers = REGISTRAR, PHLEBOTOMIST; LabStaffRegistrar = LAB_DOCTOR, LAB_TECHNICIAN, REGISTRAR; PathologyJournal = LAB_DOCTOR, LAB_TECHNICIAN; Notifications = REGISTRAR, LAB_DOCTOR; Admin = LAB_ADMIN.
- Role codes: the zip's roles (Z `Domain/LisStateMachine.cs:13-21`) are the six codes of ТЗ §3.2 «Довідкові ролі модуля» and of `db/seed/security.json` `labRoles`, so a zip role is the same role here.
- Role words: ТЗ §3.2 «Довідкові ролі модуля» names each code: LAB_ADMIN «Адміністратор лабораторії», LAB_DOCTOR «Лікар-лаборант / завідувач», LAB_TECHNICIAN «Фельдшер-лаборант», PHLEBOTOMIST «Медсестра пункту забору», LOGISTICS_COURIER «Кур'єр / логіст», REGISTRAR «Реєстратор»; `db/seed/security.json` `labRoles` has the same captions. So «адміністратор» is LAB_ADMIN, «лікар-лаборант» and «завідувач» are LAB_DOCTOR, «кур'єр» is LOGISTICS_COURIER and «реєстратор» is REGISTRAR. The bare words «лаборант» and «медсестра» are LAB_TECHNICIAN and PHLEBOTOMIST by the zip's own role texts: Z `Infrastructure/LabAccess.cs:22` («адмін, реєстратор, лікар-лаборант, медсестра, лаборант») with `:47` (Admin, Registrar, Doctor, Phlebotomist, Technician), and `:24` («лікар-лаборант, лаборант») with `:48` (Doctor, Technician). For the ТЗ §22.11 words: «реєстратор прийому» and «лаборант-гістолог» are the zip's intake roles Z `Services/PathologyService.cs:275` (Admin, Registrar, Technician), used for «Прийом матеріалу ПГД» (`:538`); «лаборант-гістолог» is also the zip's histology roles `:277` (Admin, Technician), used for «Етапи гістологічної обробки» (`:890`); «лікар-патологоанатом» is the zip's pathologist roles `:276` (Admin, Doctor), used for «Вирізка» (`:807`) and «Підпис висновку» (`:1139`). Basis for using the zip text: user, prompt-logs/2026-11-17-openspec-commands.md entry 136: "all answers should be in the source of truth or the zip project".
- Order of sources: SPEC and the ТЗ first; where they disagree the ТЗ is followed. Basis: user, prompt log 2026-11-22-investigate.md entry 25: "the ТЕХНІЧНЕ ЗАВДАННЯ v4 — модуль «Лабораторна інформаційна система» (MedLink LIS 4.4.md and КОНЦЕПЦІЯ_ЛІС_MedLink_v4.4.md is the source of truth for the functionality we are moving". Zip code is used only where the documents name no roles.
- The docx `old-docs/LIS_план_старта_для_разработчика_1.docx` §5 «Правила, которые не обсуждаются» requires a permission check on every endpoint and assigns no roles (page unknown: the file has no page markers).

### 1. Clinic settings and platform

| Right | Roles | Source |
|---|---|---|
| `ClinicProfilesRead` | — | ТЗ §27.1 «Профілі клініки та модулі»: «GET /settings/lab/profiles, POST /settings/lab/profiles/{code}/apply (лише адміністратор лабораторії…)»; RP §3 «Розділи API → політика читання» (налаштування — Admin) |
| `ClinicProfileApply` | — | SPEC «Administrator-only operations»; ТЗ §27.1 «Профілі клініки та модулі» |
| `TenantContextRead` | All roles | RP §3 «Розділи API → політика читання» (контекст — Employee) |
| `PortalLinkIssue` | LAB_DOCTOR, LAB_TECHNICIAN, PHLEBOTOMIST, REGISTRAR | КОНЦ §5 «Ролі» (реєстратор: «портальні посилання»); Z `Controllers/MiscControllers.cs:188`, `:192` (Creators: «Посилання на кабінет пацієнта видає співробітник, що веде замовлення») |

### 2. Dictionaries

| Right | Roles | Source |
|---|---|---|
| `DictionariesRead` | All roles | RP §3 «Розділи API → політика читання» («довідники — Employee»; довідник одиниць — Employee) |

### 3. Results and quality

| Right | Roles | Source |
|---|---|---|
| `OrderTestAcceptAttempt`, `OrderRecalculate` | LAB_DOCTOR, LAB_TECHNICIAN | ТЗ §4.4 «Робочий стіл лаборанта — журнал досліджень» (актори: LAB_TECHNICIAN, LAB_DOCTOR; FR-WS-005); RP §3 («результати й валідація — LabStaff») |
| `CalibrationsRead` | LAB_DOCTOR, LAB_TECHNICIAN | RP §3 (калібрування — LabStaff); Z `Controllers/WorklistQcController.cs:203` |
| `CalibrationCreate`, `CalibrationUpdate` | LAB_DOCTOR, LAB_TECHNICIAN | Z `Services/CalibrationService.cs:61`, `:176`, `:210` |
| `CalibrationDelete` | LAB_DOCTOR | Z `Services/CalibrationService.cs:222` |
| `CriticalAlertsRead` | LAB_DOCTOR, LAB_TECHNICIAN | Z `Controllers/QualityRegistryController.cs:92`, `:99` (LabStaff) |
| `CriticalAlertsRun` | — | Z `Services/CriticalAlertService.cs:242`; Z `Controllers/QualityRegistryController.cs:102` («Лише адміністратор») |
| `PatientDuplicatesRead` | LAB_DOCTOR, LAB_TECHNICIAN, REGISTRAR | Z `Controllers/QualityRegistryController.cs:15`, `:20` (LabStaffRegistrar); Z `Services/QualityRegistryService.cs:67` |
| `PatientConsentsRead` | LAB_DOCTOR, LAB_TECHNICIAN, PHLEBOTOMIST, REGISTRAR | Z `Controllers/QualityRegistryController.cs:8`, `:24` (Creators) |
| `PatientConsentSet` | LAB_DOCTOR, LAB_TECHNICIAN, PHLEBOTOMIST, REGISTRAR | Z `Services/QualityRegistryService.cs:119` |
| `SopsRead` | LAB_DOCTOR, LAB_TECHNICIAN | Z `Controllers/QualityRegistryController.cs:30` (LabStaff) |
| `SopCreate`, `SopActivate` | LAB_DOCTOR | Z `Services/QualityRegistryService.cs:48`, `:157`, `:176` |
| `SopsForScreenRead` | All roles | Z `Controllers/QualityRegistryController.cs:60` (Employee) |
| `SopAcknowledge` | All roles | ТЗ §27.4 «Допуск за компетенціями, СОП, об'єднання карток пацієнта» («кожна версія потребує окремого ознайомлення співробітника»); Z `Services/QualityRegistryService.cs:214` (no role limit) |
| `SopAcknowledgementsRead` | LAB_DOCTOR | Z `Controllers/QualityRegistryController.cs:68` (Doctor) |
| `CompetenciesRead` | LAB_DOCTOR, LAB_TECHNICIAN | Z `Controllers/QualityRegistryController.cs:40`, `:50`, `:55` (LabStaff) |
| `CompetencyGrant`, `CompetencyRevoke` | LAB_DOCTOR | Z `Services/QualityRegistryService.cs:48`, `:268`, `:285` |
| `PatientMergePreview`, `PatientMerge` | — | SPEC «Administrator-only operations»; ТЗ §27.4 «Допуск за компетенціями, СОП, об'єднання карток пацієнта» («Лише адміністратор»); Z `Services/PatientMergeService.cs:89`, `:102` |
| `PatientMergesRead` | LAB_DOCTOR, REGISTRAR | Z `Services/PatientMergeService.cs:153`; Z `Controllers/QualityRegistryController.cs:86` |
| `BiobankRetrieve` | LAB_DOCTOR, LAB_TECHNICIAN | ТЗ §4.8 «Біобанк та кріо-архів (FR-BIO)» (актори: LAB_TECHNICIAN; основний потік, крок 4); Z `Services/BiobankReagentService.cs:55`, `:183` |
| `BiobankDisposalActRead` | LAB_DOCTOR, LAB_TECHNICIAN | ТЗ §4.8 «Біобанк та кріо-архів (FR-BIO)» (актори: LAB_TECHNICIAN; FR-BIO-003); Z `Controllers/MiscControllers.cs:13`, `:32` (LabStaff) |
| `ReagentConsumptionRead` | LAB_DOCTOR, LAB_TECHNICIAN | ТЗ §4.9 «Склад реагентів (FR-REA)» (актори: LAB_TECHNICIAN, LAB_ADMIN); Z `Controllers/MiscControllers.cs:42`, `:64` (LabStaff) |

### 4. Preanalytics and logistics

| Right | Roles | Source |
|---|---|---|
| `SampleExternalBarcodeBind`, `SampleExternalBarcodeUnbind` | LAB_DOCTOR, LAB_TECHNICIAN, PHLEBOTOMIST, REGISTRAR | Z `Services/PreanalyticsService.cs:89`, `:94`, `:105` |
| `CourierRouteCreate`, `CourierRouteUpdate`, `CourierRouteDelete` | — | Z `Services/PreanalyticsService.cs:179`, `:194`, `:215` |
| `ManifestRouteAssign` | LOGISTICS_COURIER, PHLEBOTOMIST | Z `Services/PreanalyticsService.cs:253` |
| `CourierCheckpointScan` | LOGISTICS_COURIER, PHLEBOTOMIST | КОНЦ §5 «Ролі» (кур'єр: «контрольні точки»; медсестра: «логістика»); Z `Services/PreanalyticsService.cs:277` |
| `TransportContainersRead` | PHLEBOTOMIST, LAB_TECHNICIAN, REGISTRAR, LOGISTICS_COURIER | SPEC «Transport container rights» («the lab doctor SHALL have no container right»); ТЗ §22.20 «Транспортні контейнери…» (актори; «LAB_DOCTOR до контейнерів доступу не має») |
| `ContainerTypeCreate`, `ContainerTypeUpdate`, `ContainerTypeDelete` | — | SPEC «Transport container rights»; ТЗ §22.20, FR-LOG-101 («Створює й змінює лише LAB_ADMIN») |
| `ContainerCreate` | PHLEBOTOMIST, LAB_TECHNICIAN, REGISTRAR, LOGISTICS_COURIER | ТЗ §22.20, FR-LOG-102 («Створення — ролі укладки») and актори |
| `ContainerPack`, `ContainerUnpack`, `ContainerSeal`, `ContainerDispatch` | PHLEBOTOMIST, LAB_TECHNICIAN, REGISTRAR, LOGISTICS_COURIER | SPEC «Transport container rights»; ТЗ §22.20 (актори; основний потік, кроки 2-4) |
| `ContainerReceive`, `ContainerReturn`, `ContainerMarkLost` | LAB_TECHNICIAN, REGISTRAR, LOGISTICS_COURIER | SPEC «Transport container rights»; ТЗ §22.20 (актори) |
| `ContainerDelete` | PHLEBOTOMIST, LAB_TECHNICIAN, REGISTRAR, LOGISTICS_COURIER | Z `Domain/LisStateMachine.cs:95`, `:177` |

### 5. Reports and notifications

| Right | Roles | Source |
|---|---|---|
| `ReportArchiveCreate` | LAB_DOCTOR, LAB_TECHNICIAN | Z `Controllers/OrdersSamplesController.cs:110` |
| `ReportTemplatesRead` | LAB_DOCTOR, LAB_TECHNICIAN | RP §3 «Розділи API → політика читання» (шаблони бланків — LabStaff) |
| `ReportTemplateCreate`, `ReportTemplateUpdate`, `ReportTemplateActivate`, `ReportTemplateDelete` | — | RP §3 («шаблони — адмін») |
| `BloodGroupJournalRead` | LAB_DOCTOR, LAB_TECHNICIAN, REGISTRAR | SPEC «Personal data limited by role»; ТЗ §27.10 «Журнал групи крові й резус…» («читають лікар, лаборант, реєстратор; кур'єр — ні»); RP §3 «Розділи API → політика читання» (журнал групи крові — LabStaffRegistrar) |
| `SectionJournalExport` | LAB_DOCTOR, LAB_TECHNICIAN | Z `Controllers/OrdersSamplesController.cs:287-288` (LabStaff) |
| `StatDailyRebuild` | All roles | ТЗ §23.6 «Звіти лабораторії», FR-RPT-011 names no roles. Z `Controllers/WorkReportsController.cs:8` (LabStaffRegistrar) applies to reads only; `Services/WorkReportsService.cs` and `Services/WorkReportsService.Management.cs` have no role check, and writes there need only a signed-in employee (Z `Infrastructure/LabAccess.cs:6`, `:92-106`). RP §1 «Як працює захист» leaves write roles to the services and RP §3 has no row for this write (page cannot be determined). Basis: user, prompt-logs/2026-11-17-openspec-commands.md entry 136: "all answers should be in the source of truth or the zip project"; "check it with the source of truth and then implement looking how it was done in the zip project" |
| `NotificationsRead` | LAB_DOCTOR, REGISTRAR | RP §3 (сповіщення — Notifications) |
| `NotificationRetry` | LAB_DOCTOR, REGISTRAR | RP §3 («повтор — реєстратор, лікар»); Z `Services/Notifications/NotificationAdminService.cs:12`, `:74` |
| `NotificationsRun` | — | Z `Services/Notifications/NotificationAdminService.cs:91` |
| `NotificationChannelSet` | — | RP §3 («канали — адмін»); Z `Services/Notifications/NotificationAdminService.cs:120` |

### 6. MIS integration

| Right | Roles | Source |
|---|---|---|
| `MisCatalogRead` | LAB_DOCTOR, LAB_TECHNICIAN | RP §3 (аналізатори, втручання — LabStaff); Z `Controllers/MisIntegrationController.cs:10` |
| `InterventionsSync` | — | Z `Services/MisCatalogService.cs:135` |
| `InterventionMapEdit`, `InterventionMapDelete` | — | SPEC «Distribution and matrix rights» («editing intervention mappings to the administrator»); ТЗ §4.14 «Довідники (FR-DIC)», FR-DIC-011 («редагує LAB_ADMIN») |
| `AnalyzerServicesEdit`, `AnalyzerServicesPrefill`, `AnalyzerServicesImport`, `AnalyzerServiceCardEdit` | LAB_DOCTOR | SPEC «Distribution and matrix rights»; ТЗ §23.1 «Довідник «Послуга ЕСОЗ × аналізатори»», FR-SVA-007 («Редагування — LAB_ADMIN і LAB_DOCTOR»), FR-SVA-009 |
| `MisServiceCatalogRead` | LAB_DOCTOR, LAB_TECHNICIAN, PHLEBOTOMIST, REGISTRAR | Z `Controllers/MisIntegrationController.cs:57`, `:67` (Creators) |
| `MisReferralCreate` | All roles | ТЗ §21.6 «Прийом направлень із МІС», FR-MIS-024 (the MIS sends it) names no lab roles. Z `Controllers/MisIntegrationController.cs:49` (LabStaffRegistrar) applies to reads; the POST at `:71-72` has no role check, the only role checks in `Services/MisReferralService.cs` are for distribution (`:448`, `:465`, `:477`), and writes need only a signed-in employee (Z `Infrastructure/LabAccess.cs:6`, `:92-106`). RP §1 «Як працює захист» leaves write roles to the services and RP §3 has no row for this write (page cannot be determined). Basis: user, prompt-logs/2026-11-17-openspec-commands.md entry 136: "all answers should be in the source of truth or the zip project"; "check it with the source of truth and then implement looking how it was done in the zip project" |
| `MisReferralsRead`, `DistributionRead` | LAB_DOCTOR, LAB_TECHNICIAN, REGISTRAR | RP §3 (вхідні направлення МІС — LabStaffRegistrar); Z `Controllers/MisIntegrationController.cs:49` |
| `DistributionChange`, `DistributionAuto`, `DistributionConfirm` | LAB_DOCTOR, LAB_TECHNICIAN | SPEC «Distribution and matrix rights»; ТЗ §23.4 «Розподіл направлення по аналізаторах лаборантом», FR-DST-012 («Права: LAB_TECHNICIAN, LAB_DOCTOR, LAB_ADMIN») |
| `RoutingRead` | LAB_DOCTOR, LAB_TECHNICIAN | RP §3 (маршрутизація — LabStaff); Z `Controllers/MisIntegrationController.cs:126` |
| `RoutingPreview` | All roles | No ТЗ role. Z `Controllers/MisIntegrationController.cs:126` (LabStaff) applies to reads; the POST routing/preview at `:150` has no role check, and writes need only a signed-in employee (Z `Infrastructure/LabAccess.cs:6`, `:92-106`). RP §1 «Як працює захист» leaves write roles to the services and RP §3 has no row for this write (page cannot be determined). Basis: user, prompt-logs/2026-11-17-openspec-commands.md entry 136: "all answers should be in the source of truth or the zip project"; "check it with the source of truth and then implement looking how it was done in the zip project" |
| `OrderTestReroute` | LAB_DOCTOR, LAB_TECHNICIAN | ТЗ §4.4 «Робочий стіл лаборанта — журнал досліджень», FR-WS-014 (актори розділу: LAB_TECHNICIAN, LAB_DOCTOR); Z `Controllers/MisIntegrationController.cs:134`, `:158` |
| `OrderReroute`, `AnalyzerQueueReroute` | LAB_DOCTOR, LAB_TECHNICIAN | Z `Controllers/MisIntegrationController.cs:134`, `:144`, `:168` |
| `MisEventsRead` | LAB_DOCTOR, REGISTRAR | Z `Controllers/NotificationsController.cs:8` (Notifications) |
| `MisEventRetry` | LAB_DOCTOR, REGISTRAR | Z `Services/Notifications/NotificationAdminService.cs:12`, `:181` |

### 7. eHealth

| Right | Roles | Source |
|---|---|---|
| `EhealthReportPrepare`, `EhealthReportSubmit`, `EhealthReportAnnul`, `EhealthReportAnnulPrepare` | LAB_DOCTOR | SPEC «eHealth submission right»; ТЗ §21.13 «Авторизація в ЕСОЗ, підпис КЕП і відправка DiagnosticReport», FR-SGN-001 («за правом lab.ehealth.submit (LAB_DOCTOR)») |
| `EhealthReportRetry` | LAB_DOCTOR | Z `Services/Ehealth/EhealthSignService.cs:56`, `:358` |
| `EhealthReportMockSign` | LAB_DOCTOR | SPEC «eHealth submission right» (signing); Z `Services/Ehealth/EhealthSignService.cs:56`, `:275` |
| `EhealthSubmissionsRead` | LAB_DOCTOR | Z `Controllers/EhealthSignController.cs:33` (Doctor) |
| `EhealthSignQueuePrepare`, `EhealthSignQueueSubmit`, `EhealthSignQueueSign` | LAB_DOCTOR | SPEC «eHealth submission right» (preparing, signing, submitting); Z `Services/Ehealth/EhealthSignQueue.cs:128`, `:151`, `:178` |
| `EhealthSignSessionStart` | LAB_DOCTOR | Z `Services/Ehealth/EhealthSignSessions.cs:69` |
| `EhealthSpecimensPrepare`, `EhealthSpecimensSubmit` | LAB_DOCTOR | Z `Services/Ehealth/EhealthSignSessions.cs:232`, `:274` |
| `EhealthReferralFind` | All roles | ТЗ §21.13.1 «Черга відправки (outbox)…», FR-SGN-022 names no roles. Z `Services/Ehealth/EhealthSignSessions.cs:195` has no role check, and writes need only a signed-in employee (Z `Infrastructure/LabAccess.cs:6`, `:92-106`). RP §4 «Публічні маршрути (без входу співробітника)» keeps the courier out only of «Сесія ЄСОЗ (`GET /ehealth/session`, містить дані сертифіката)», and RP §1 «Як працює захист» separates GET/HEAD read policies from writes, so §4 does not cover this POST (page cannot be determined). Basis: user, prompt-logs/2026-11-17-openspec-commands.md entry 136: "all answers should be in the source of truth or the zip project"; "check it with the source of truth and then implement looking how it was done in the zip project" |
| `EhealthOutboxRun`, `EhealthOutboxTaskRetry`, `EhealthOutboxTaskCancel` | LAB_DOCTOR | Z `Services/Ehealth/EhealthSignService.cs:515`, `:522`, `:530` |
| `ReferralsRead` | LAB_DOCTOR, LAB_TECHNICIAN, PHLEBOTOMIST, REGISTRAR | RP §3 (направлення — Creators); ТЗ §20.6.2 «Життєвий цикл е-направлення…» (порушення «показуються реєстратору»); Z `tests/MedLink.LIS.Tests/Api/RoleAccessApiTests.cs:129` |
| `ConclusionTemplatesRead` | LAB_DOCTOR, LAB_TECHNICIAN, PHLEBOTOMIST, REGISTRAR | Z `Controllers/ConclusionController.cs:8`, `:15`, `:18` (Creators) |
| `ConclusionTemplateEdit`, `ConclusionTemplateDelete` | — | Z `Services/ConclusionService.cs:95`, `:128`; Z `Controllers/ConclusionController.cs:19` |
| `OrderConclusionRead` | LAB_DOCTOR | Z `Controllers/ConclusionController.cs:25`, `:30` (Doctor) |
| `OrderConclusionSave` | LAB_DOCTOR | КОНЦ §5 «Ролі» (лікар-лаборант: «висновки»); Z `Services/ConclusionService.cs:211` |

### 8. Finance

| Right | Roles | Source |
|---|---|---|
| `PreauthRead` | LAB_DOCTOR, LAB_TECHNICIAN, PHLEBOTOMIST, REGISTRAR | Z `Controllers/FinanceController.cs:13` (Creators) |
| `PreauthCreate`, `PreauthApprove`, `PreauthReject`, `PreauthCancel`, `PreauthApply` | LAB_DOCTOR, PHLEBOTOMIST, REGISTRAR | Z `Services/Finance/FinancePreauthService.cs:43`, `:86`, `:123`, `:146`, `:160`, `:175` |
| `CashRead` | PHLEBOTOMIST, REGISTRAR | Z `Controllers/FinanceController.cs:30` (Cashiers) |
| `CashRegisterEdit` | — | Z `Services/Finance/FinanceCashService.cs:100` |
| `CashShiftOpen`, `CashShiftClose`, `FiscalReceiptConfirm`, `FiscalReceiptFail`, `FiscalReceiptRetry` | PHLEBOTOMIST, REGISTRAR | Z `Services/Finance/FinanceCashService.cs:71`, `:129`, `:187`, `:266`, `:279`, `:292` |
| `FinanceExportCreate`, `FinanceExportMarkSent`, `FinanceExportConfirm` | REGISTRAR | Z `Services/Finance/FinanceCashService.cs:313`, `:353`, `:364` |
| `FinanceExportCancel` | — | Z `Services/Finance/FinanceCashService.cs:376` |
| `FinanceReportsRead`, `PerformerSettlementsRead` | LAB_DOCTOR | Z `Controllers/FinanceController.cs:62`, `:75` (Doctor) |
| `PerformerInvoiceCreate`, `PerformerInvoiceReconcile`, `PerformerInvoiceResolve`, `PerformerInvoicePay`, `PerformerInvoiceCancel`, `PerformerEvaluationSave` | LAB_DOCTOR | Z `Services/Finance/PerformerSettlementService.cs:55`, `:87`, `:114`, `:163`, `:175`, `:188`, `:280` |
| `PayerDelete`, `PriceListDelete`, `PricePackageEdit`, `PricePackageDelete`, `PriceListPricesImport` | — | RP §3 («прайс і платники — адмін»); every role check in Z `Services/BillingService.Dictionaries.cs` is LAB_ADMIN only (`:26`, `:46`, `:68`, `:103`, `:126`) |
| `BillingQuote` | All roles | ТЗ §20.7.5 «API та UI» lists POST /billing/quote with no roles. Z `Controllers/BillingController.cs:9` (Creators) applies to reads; `Services/BillingService.cs` has no role check on the quote, and writes need only a signed-in employee (Z `Infrastructure/LabAccess.cs:6`, `:92-106`). RP §1 «Як працює захист» leaves write roles to the services and RP §3 has no row for this write (page cannot be determined). Basis: user, prompt-logs/2026-11-17-openspec-commands.md entry 136: "all answers should be in the source of truth or the zip project"; "check it with the source of truth and then implement looking how it was done in the zip project" |

### 9. Queue and partner portals

| Right | Roles | Source |
|---|---|---|
| `PartnerKeyIssue`, `PartnerKeyRevoke` | — | SPEC «Administrator-only operations»; ТЗ §27.7 «Електронна черга та портали лікаря й клініки» («ключ видає адміністратор»); Z `Services/PartnerPortalService.cs:83`, `:130` |
| `PartnerKeysRead` | — | Z `Controllers/PartnerPortalController.cs:10`, `:17` (Admin); Z `Services/PartnerPortalService.cs:117` |
| `QueueTicketsRead` | PHLEBOTOMIST, REGISTRAR | ТЗ §18.3 «Електронна черга пункту забору», FR-QUE-004 (робоче місце медсестри/реєстратора, пошук пацієнта за талоном); Z `Controllers/QueueController.cs:11` (Cashiers); Z `Services/ElectronicQueueService.cs:298` |
| `QueueTicketIssue` | PHLEBOTOMIST, REGISTRAR | ТЗ §18.3, FR-QUE-004 (робоче місце медсестри/реєстратора; «реєстратура може видавати номери вручну»); Z `Services/ElectronicQueueService.cs:56`, `:170` |
| `QueueCallNext`, `QueueTicketRecall`, `QueueTicketStart`, `QueueTicketDone`, `QueueTicketNoShow`, `QueueTicketReturn`, `QueueTicketCancel`, `QueueTicketLinkOrder` | PHLEBOTOMIST, REGISTRAR | ТЗ §18.3, FR-QUE-004 (робоче місце медсестри/реєстратора: «Викликати наступного», «Не з'явився», «Повернути в чергу», прив'язка талона до замовлення); Z `Services/ElectronicQueueService.cs:56`, `:333`, `:372`, `:408` |
| `QueueServiceEdit`, `QueueRoomEdit` | — | Z `Services/ElectronicQueueService.cs:88`, `:123` |

### 10. Pathology and cytology

| Right | Roles | Source |
|---|---|---|
| `PathologyRead` | LAB_DOCTOR, LAB_TECHNICIAN, REGISTRAR | RP §3 (патоморфологія — LabStaffRegistrar); Z `Controllers/PathologyController.cs:8` (every GET route of the right, `:15`-`:65`) |
| `PathologyJournalRead` | LAB_DOCTOR, LAB_TECHNICIAN | Z `Controllers/PathologyController.cs:60-61`; Z `Controllers/PathologyExtController.cs:11` (PathologyJournal) |
| `PathologyIntakeAccept`, `PathologyIntakeReject` | LAB_DOCTOR, LAB_TECHNICIAN, REGISTRAR | SPEC «Pathology rights»; ТЗ §22.11 «Ролі (доповнення до розд. 3.2)» (прийом / відмова: реєстратор прийому, лаборант-гістолог, завідувач) |
| `PathologyStageScan`, `PathologyStageAdvance`, `PathologySlideReady` | LAB_DOCTOR, LAB_TECHNICIAN | SPEC «Pathology rights» (processing stages to the lab technician; every pathology operation to the lab doctor); ТЗ §22.11 (етапи обробки: лаборант-гістолог, завідувач); ТЗ §22.4, FR-PAT-023, FR-PAT-025 |
| `PathologyBlockIssue`, `PathologyBlockReturn` | LAB_DOCTOR, LAB_TECHNICIAN, REGISTRAR | SPEC «Pathology rights»; ТЗ §22.11 (видача блоків/скелець: реєстратор прийому, лаборант-гістолог, завідувач); ТЗ §22.7, FR-PAT-071 (повернення) |
| `CytologyPrepare`, `CytologyPrepareRepeat` | LAB_TECHNICIAN | ТЗ §22.19 «Цитологічні дослідження», FR-CYT-003, FR-CYT-004, S-121 («лаборант готує препарати … лікар приготувати не може»); Z `Services/PathologyService.cs:277`, `:1530`, `:1582` (Admin, Technician). SPEC «Pathology rights» gives every pathology operation to the lab doctor; the ТЗ is followed. Basis: user, prompt log 2026-11-22-investigate.md entry 25: "the ТЕХНІЧНЕ ЗАВДАННЯ v4 — модуль «Лабораторна інформаційна система» (MedLink LIS 4.4.md and КОНЦЕПЦІЯ_ЛІС_MedLink_v4.4.md is the source of truth for the functionality we are moving" |
| `CytologyScreening` | LAB_DOCTOR, LAB_TECHNICIAN | ТЗ §22.19, FR-CYT-005 («лаборант-скринер дає попередню оцінку»); SPEC «Pathology rights» (every pathology operation to the lab doctor); Z `Services/PathologyService.cs:1603` (histology and pathologist roles) |
| `PathologyMethodPriceSet` | — | ТЗ §22.19, FR-CYT-004 («Вартість скельця береться з довідника методик (ціну задає адміністратор…)»); Z `Services/PathologyService.cs:1571` (LAB_ADMIN only). SPEC «Pathology rights» gives dictionaries to the lab doctor; the ТЗ is followed. Basis: user, prompt log 2026-11-22-investigate.md entry 25: "the ТЕХНІЧНЕ ЗАВДАННЯ v4 — модуль «Лабораторна інформаційна система» (MedLink LIS 4.4.md and КОНЦЕПЦІЯ_ЛІС_MedLink_v4.4.md is the source of truth for the functionality we are moving" |
| `PathologyReferralCreate`, `PathologyIntakeQuery`, `PathologyGrossSave`, `PathologyAdditionalStudy`, `PathologyReportSave`, `PathologyReportPreliminary`, `PathologyReportSign`, `PathologyAddendum`, `PathologyCitoNotice`, `PathologyCitoDiscrepancySet`, `PathologySendOutReturn` | LAB_DOCTOR | SPEC «Pathology rights» («every pathology operation, including grossing, conclusion, additional studies, signing, addenda and dictionaries, to the lab doctor»); ТЗ §22.11 (вирізка; опис, висновок, дозамовлення ІГХ; підпис, доповнення — лікар-патологоанатом, завідувач); ТЗ §22.15, S-46 (CITO notice recorded by the doctor); Z `Services/PathologyService.cs:276` (PathologistRoles: LAB_ADMIN, LAB_DOCTOR), `:807`, `:992`, `:1074`, `:1098`, `:1139`, `:1230`, `:1267`; Z `Services/PathologyExtService.cs:144`, `:247`; the referral and query writes have no role check in the zip (Z `Services/PathologyService.cs:403`, `:607`) |
| `PathologyRoomCreate`, `PathologyDeviceEdit` | LAB_DOCTOR | SPEC «Pathology rights» (dictionaries to the lab doctor); ТЗ §22.11 (довідники — завідувач); storage rooms are a dictionary (ТЗ §22.18, FR-PAT-118), devices too (ТЗ §27.6 «Патоморфологія: розширення», «Пристрої (FR-PAT-115): довідник»). The zip gives both to LAB_ADMIN only (Z `Services/PathologyService.cs:1466`; Z `Services/PathologyExtService.cs:166`); the ТЗ is followed. Basis: user, prompt log 2026-11-22-investigate.md entry 25: "the ТЕХНІЧНЕ ЗАВДАННЯ v4 — модуль «Лабораторна інформаційна система» (MedLink LIS 4.4.md and КОНЦЕПЦІЯ_ЛІС_MedLink_v4.4.md is the source of truth for the functionality we are moving"; prompt-logs/2026-11-17-openspec-commands.md entry 136: "you fiound the diferences, check it with the source of truth and then implement looking how it was done in the zip project" |
| `PathologySlideDispose` | LAB_DOCTOR, LAB_TECHNICIAN | SPEC «Pathology rights» (every pathology operation to the lab doctor); Z `Services/PathologyService.cs:277` (HistotechRoles: LAB_ADMIN, LAB_TECHNICIAN), `:1413` |
| `PathologyBlockStorageSet` | LAB_DOCTOR, LAB_TECHNICIAN, REGISTRAR | SPEC «Pathology rights»; ТЗ §22.11 (видача блоків/скелець: реєстратор прийому, лаборант-гістолог, завідувач); Z `Services/PathologyService.cs:275` (IntakeRoles: LAB_ADMIN, REGISTRAR, LAB_TECHNICIAN), `:1440` («Видача блоків і скелець») |
| `PathologyReportDispatch` | LAB_DOCTOR, LAB_TECHNICIAN, REGISTRAR | SPEC «Pathology rights»; Z `Services/PathologyService.cs:1479` (PathologistRoles and IntakeRoles) |
| `PathologyWsiAttach`, `PathologyWsiDetach`, `PathologyIhcControlSet`, `PathologyBlockSendOut`, `PathologySendOutCancel` | LAB_DOCTOR, LAB_TECHNICIAN | SPEC «Pathology rights»; Z `Services/PathologyExtService.cs:70` (LabWork = PathologistRoles and HistotechRoles), `:89`, `:111`, `:131`, `:203`, `:274` |

### 11. In-app guide

| Right | Roles | Source |
|---|---|---|
| `GuideRead`, `GuideProgressSave`, `GuideAnchorReport` | All roles | Z `tests/MedLink.LIS.Tests/Api/GuideRolesApiTests.cs:68-69` («перегляд і проходження доступні всім ролям»); Z `src/MedLink.Guide/GuideEndpoints.cs:18`, `:29`, `:56`, `:60` (player group, no editor check) |
| `GuideEditorRead`, `GuideAppSave`, `GuideFolderCreate`, `GuideFolderUpdate`, `GuideFolderDelete`, `GuideFolderMove`, `GuideScenarioCreate`, `GuideScenarioUpdate`, `GuideScenarioDelete`, `GuideScenarioDuplicate`, `GuideStepsReplace`, `GuideVariablesReplace`, `GuideScenarioPublish`, `GuideScenarioUnpublish`, `GuideImport`, `GuideSetCreate`, `GuideSetUpdate`, `GuideSetDelete`, `GuideSetItemsReplace`, `GuideAnchorUpdate`, `GuideAnchorReportAccept`, `GuideMediaUpload` | — | `specs/in-app-guide/spec.md` «Editor and versions» («Administrators SHALL build instructions in an editor»); RP §8 «Інструкції (Guide)» («Конструктор інструкцій — лише адміністратор»); Z `tests/MedLink.LIS.Tests/Api/GuideRolesApiTests.cs:62-67`; Z `src/MedLink.Guide/GuideEndpoints.cs:19-27` |

### Not settled by the documents

For every right below, the documents and the zip together leave the roles open: either the zip gives the endpoints of one right different roles, or a document names roles for part of the operation while the zip has no role check, or a zip document and the zip code disagree. SPEC «Every new operation requires a right» and «Rights only through roles» need named roles for each right.

Answer to the 15.3 questions (R24 `PreanalyticsRead`, R25 `EhealthRead`, R26 `QueueSetupRead`, R27 `MisReferralCancel`, R28 `MisReferralIndicatorsSet`, R29 `EhealthSessionLink`, `EhealthSessionCallback`, `EhealthSessionRefresh`, `EhealthSessionLogout`): user, prompt-logs/2026-11-22-zip-port-dev.md entry 15: "r24 to r29: ok, leave all the rights questions in the rights map that i will setlle at the end, for now give the rights to admin and doctor for testing puroses". The questions below stay here for the user to settle at the end. Until then these nine rights go to LAB_ADMIN and LAB_DOCTOR, "for testing puroses".

- `PreanalyticsRead` (preanalytics scan, courier routes and their track, route violation report, rejection statistics): ТЗ §18.2 FR-PRE-007 and §27.5 «Розширена преаналітика та кур'єри» name no roles. The zip gives the endpoints of this one right different roles: the controller reads are Employee (Z `Controllers/PreanalyticsController.cs:10`), while the route violation report and the rejection statistics are LAB_ADMIN, LAB_DOCTOR, LAB_TECHNICIAN only (Z `Services/PreanalyticsService.cs:306`, `:389`).
- `EhealthRead` (eHealth session, order sending status, sign queue, signers, sign session state): ТЗ §21.13 names no read roles. The zip reads are Creators (Z `Controllers/EhealthSignController.cs:8`; RP §4 «Публічні маршрути…»: the eHealth session is Creators, not the courier), but the sign queue is LAB_DOCTOR only (Z `Services/Ehealth/EhealthSignQueue.cs:85`).
- `QueueSetupRead` (queue services, rooms, waiting-time report): ТЗ §18.3 FR-QUE-005 names no roles. Services and rooms are Creators (Z `Controllers/QueueController.cs:19`, `:25`); the report is Creators on the controller (`:46`) but LAB_ADMIN, REGISTRAR, LAB_DOCTOR in the service (Z `Services/ElectronicQueueService.cs:425`).
- `MisReferralCancel` (cancel an MIS referral): ТЗ §21.6 «Прийом направлень із МІС», FR-MIS-025 says the cancel comes from the MIS and, when a test is already in work, «рішення приймає лікар-лаборант». In the zip, Z `Controllers/MisIntegrationController.cs:49` (LabStaffRegistrar) applies to reads; the cancel has no role check in that controller or in `Services/MisReferralService.cs`, whose only role checks are for distribution (`:448`, `:465`, `:477`); writes need only a signed-in employee (Z `Infrastructure/LabAccess.cs:6`, `:92-106`).
- `MisReferralIndicatorsSet` (change the indicators chosen in an MIS referral item): ТЗ §23.2 «Склад послуги для МІС…», FR-SVA-015 says «Лаборант або лікар-лаборант може додати показник до вже прийнятої послуги»; ТЗ §21.6, FR-MIS-022 records the choice of indicators the MIS did not pass as made by REGISTRAR or LAB_DOCTOR. In the zip the indicator change has no role check in Z `Controllers/MisIntegrationController.cs` or `Services/MisReferralService.cs` (only distribution checks, `:448`, `:465`, `:477`); writes need only a signed-in employee (Z `Infrastructure/LabAccess.cs:6`, `:92-106`).
- `EhealthSessionLink`, `EhealthSessionCallback`, `EhealthSessionRefresh`, `EhealthSessionLogout` (the user's own eHealth sign-in): ТЗ §21.13 describes a user's two-step sign-in; level L2 is needed to prepare, sign, submit and annul, which SPEC «eHealth submission right» and FR-SGN-001 give to LAB_DOCTOR. In the zip the session writes have no role check (Z `Services/Ehealth/EhealthSignService.cs:154`, `:173`, `:186`, `:193`; Z `Controllers/EhealthSignController.cs:8` Creators applies to reads only). RP §4 «Публічні маршрути (без входу співробітника)» concerns only «Сесія ЄСОЗ (`GET /ehealth/session`, містить дані сертифіката)», a read under `EhealthRead`, and RP §1 «Як працює захист» separates read policies from writes (page cannot be determined). The open point is ТЗ §21.13 and FR-SGN-001 (the L2 actions go to LAB_DOCTOR) against session writes the zip leaves to every signed-in role.

## Permission codes of the new rights

The user's words (prompt-logs/2026-11-22-zip-port-phase2.md entry 6): "r62: again, if the documentation has the information where the rights go then you take it from docs, if they dont then you add doctor and admin for testing and add them to the rights-map". No document or zip file gives the code text; each code below is named by the team in the area.action form of `PermissionCatalog.cs` and can be changed later.

| Right | Code | Roles | Basis of the roles |
|---|---|---|---|
| `ClinicProfilesRead` | `tenant.settings.profiles_read` | LAB_ADMIN | Roles (task 15.2), section 1: «—» (ТЗ §27.1 «Профілі клініки та модулі»; RP §3) |
| `ClinicProfileApply` | `tenant.settings.profile_apply` | LAB_ADMIN | Roles (task 15.2), section 1: «—» (SPEC «Administrator-only operations»; ТЗ §27.1) |
| `TenantContextRead` | `tenant.context.read` | LAB_ADMIN, LAB_DOCTOR, LAB_TECHNICIAN, PHLEBOTOMIST, LOGISTICS_COURIER, REGISTRAR | Roles (task 15.2), section 1: «All roles» (RP §3 «Розділи API → політика читання», контекст — Employee) |
| `DictionariesRead` | `catalog.read` | LAB_ADMIN, LAB_DOCTOR, LAB_TECHNICIAN, PHLEBOTOMIST, LOGISTICS_COURIER, REGISTRAR | Roles (task 15.2), section 2: «All roles» (RP §3 «Розділи API → політика читання», «довідники — Employee»; довідник одиниць — Employee) |
| `MisCatalogRead` | `mis.catalog_read` | LAB_ADMIN, LAB_DOCTOR, LAB_TECHNICIAN | Roles (task 15.2), section 6: LAB_DOCTOR, LAB_TECHNICIAN (RP §3, аналізатори, втручання — LabStaff; Z `Controllers/MisIntegrationController.cs:10`) |
| `InterventionsSync` | `mis.interventions_sync` | LAB_ADMIN | Roles (task 15.2), section 6: «—» (Z `Services/MisCatalogService.cs:135`) |
| `InterventionMapEdit` | `mis.intervention_map_edit` | LAB_ADMIN | Roles (task 15.2), section 6: «—» (SPEC «Distribution and matrix rights»; ТЗ §4.14, FR-DIC-011) |
| `InterventionMapDelete` | `mis.intervention_map_delete` | LAB_ADMIN | Roles (task 15.2), section 6: «—» (SPEC «Distribution and matrix rights»; ТЗ §4.14, FR-DIC-011) |
| `AnalyzerServicesEdit` | `analyzers.services_edit` | LAB_ADMIN, LAB_DOCTOR | Roles (task 15.2), section 6: LAB_DOCTOR (SPEC «Distribution and matrix rights»; ТЗ §23.1, FR-SVA-007) |
| `AnalyzerServicesPrefill` | `analyzers.services_prefill` | LAB_ADMIN, LAB_DOCTOR | Roles (task 15.2), section 6: LAB_DOCTOR (SPEC «Distribution and matrix rights»; ТЗ §23.1, FR-SVA-007) |
| `AnalyzerServicesImport` | `analyzers.services_import` | LAB_ADMIN, LAB_DOCTOR | Roles (task 15.2), section 6: LAB_DOCTOR (SPEC «Distribution and matrix rights»; ТЗ §23.1, FR-SVA-007, FR-SVA-009) |
| `AnalyzerServiceCardEdit` | `analyzers.service_card_edit` | LAB_ADMIN, LAB_DOCTOR | Roles (task 15.2), section 6: LAB_DOCTOR (SPEC «Distribution and matrix rights»; ТЗ §23.1, FR-SVA-007) |
| `MisServiceCatalogRead` | `mis.service_catalog_read` | LAB_ADMIN, LAB_DOCTOR, LAB_TECHNICIAN, PHLEBOTOMIST, REGISTRAR | Roles (task 15.2), section 6: LAB_DOCTOR, LAB_TECHNICIAN, PHLEBOTOMIST, REGISTRAR (Z `Controllers/MisIntegrationController.cs:57`, `:67`, Creators) |
| `MisReferralCreate` | `mis.referral_create` | LAB_ADMIN, LAB_DOCTOR, LAB_TECHNICIAN, PHLEBOTOMIST, LOGISTICS_COURIER, REGISTRAR | Roles (task 15.2), section 6: «All roles» (ТЗ §21.6, FR-MIS-024 names no lab roles; Z `Controllers/MisIntegrationController.cs:71-72` has no role check) |
| `MisReferralsRead` | `mis.referrals_read` | LAB_ADMIN, LAB_DOCTOR, LAB_TECHNICIAN, REGISTRAR | Roles (task 15.2), section 6: LAB_DOCTOR, LAB_TECHNICIAN, REGISTRAR (RP §3, LabStaffRegistrar; Z `Controllers/MisIntegrationController.cs:49`) |
| `MisReferralCancel` | `mis.referral_cancel` | LAB_ADMIN, LAB_DOCTOR | «Not settled by the documents»: admin and doctor for testing (user, prompt-logs/2026-11-22-zip-port-dev.md entry 15) |
| `MisReferralIndicatorsSet` | `mis.referral_indicators_set` | LAB_ADMIN, LAB_DOCTOR | «Not settled by the documents»: admin and doctor for testing (user, prompt-logs/2026-11-22-zip-port-dev.md entry 15) |
| `DistributionRead` | `mis.distribution_read` | LAB_ADMIN, LAB_DOCTOR, LAB_TECHNICIAN, REGISTRAR | Roles (task 15.2), section 6: LAB_DOCTOR, LAB_TECHNICIAN, REGISTRAR (RP §3, LabStaffRegistrar; Z `Controllers/MisIntegrationController.cs:49`) |
| `DistributionChange` | `mis.distribution_change` | LAB_ADMIN, LAB_DOCTOR, LAB_TECHNICIAN | Roles (task 15.2), section 6: LAB_DOCTOR, LAB_TECHNICIAN (SPEC «Distribution and matrix rights»; ТЗ §23.4, FR-DST-012) |
| `DistributionAuto` | `mis.distribution_auto` | LAB_ADMIN, LAB_DOCTOR, LAB_TECHNICIAN | Roles (task 15.2), section 6: LAB_DOCTOR, LAB_TECHNICIAN (SPEC «Distribution and matrix rights»; ТЗ §23.4, FR-DST-012) |
| `DistributionConfirm` | `mis.distribution_confirm` | LAB_ADMIN, LAB_DOCTOR, LAB_TECHNICIAN | Roles (task 15.2), section 6: LAB_DOCTOR, LAB_TECHNICIAN (SPEC «Distribution and matrix rights»; ТЗ §23.4, FR-DST-012) |
| `RoutingRead` | `routing.read` | LAB_ADMIN, LAB_DOCTOR, LAB_TECHNICIAN | Roles (task 15.2), section 6: LAB_DOCTOR, LAB_TECHNICIAN (RP §3, LabStaff; Z `Controllers/MisIntegrationController.cs:126`) |
| `OrderReroute` | `routing.order_reroute` | LAB_ADMIN, LAB_DOCTOR, LAB_TECHNICIAN | Roles (task 15.2), section 6: LAB_DOCTOR, LAB_TECHNICIAN (Z `Controllers/MisIntegrationController.cs:134`, `:144`) |
| `RoutingPreview` | `routing.preview` | LAB_ADMIN, LAB_DOCTOR, LAB_TECHNICIAN, PHLEBOTOMIST, LOGISTICS_COURIER, REGISTRAR | Roles (task 15.2), section 6: «All roles» (Z `Controllers/MisIntegrationController.cs:150` has no role check) |
| `OrderTestReroute` | `routing.test_reroute` | LAB_ADMIN, LAB_DOCTOR, LAB_TECHNICIAN | Roles (task 15.2), section 6: LAB_DOCTOR, LAB_TECHNICIAN (ТЗ §4.4, FR-WS-014; Z `Controllers/MisIntegrationController.cs:134`, `:158`) |
| `AnalyzerQueueReroute` | `routing.analyzer_queue_reroute` | LAB_ADMIN, LAB_DOCTOR, LAB_TECHNICIAN | Roles (task 15.2), section 6: LAB_DOCTOR, LAB_TECHNICIAN (Z `Controllers/MisIntegrationController.cs:134`, `:168`) |
| `MisEventsRead` | `mis.events_read` | LAB_ADMIN, LAB_DOCTOR, REGISTRAR | Roles (task 15.2), section 6: LAB_DOCTOR, REGISTRAR (Z `Controllers/NotificationsController.cs:8`, Notifications) |
| `MisEventRetry` | `mis.event_retry` | LAB_ADMIN, LAB_DOCTOR, REGISTRAR | Roles (task 15.2), section 6: LAB_DOCTOR, REGISTRAR (Z `Services/Notifications/NotificationAdminService.cs:12`, `:181`) |
| `EhealthRead` | `ehealth.read` | LAB_ADMIN, LAB_DOCTOR | Not settled by the documents (R25); admin and doctor for testing (prompt-logs/2026-11-22-zip-port-dev.md entry 15) |
| `EhealthSessionLink` | `ehealth.session_link` | LAB_ADMIN, LAB_DOCTOR | Not settled by the documents (R29); admin and doctor for testing (prompt-logs/2026-11-22-zip-port-dev.md entry 15) |
| `EhealthSessionCallback` | `ehealth.session_callback` | LAB_ADMIN, LAB_DOCTOR | Not settled by the documents (R29); admin and doctor for testing (prompt-logs/2026-11-22-zip-port-dev.md entry 15) |
| `EhealthSessionRefresh` | `ehealth.session_refresh` | LAB_ADMIN, LAB_DOCTOR | Not settled by the documents (R29); admin and doctor for testing (prompt-logs/2026-11-22-zip-port-dev.md entry 15) |
| `EhealthSessionLogout` | `ehealth.session_logout` | LAB_ADMIN, LAB_DOCTOR | Not settled by the documents (R29); admin and doctor for testing (prompt-logs/2026-11-22-zip-port-dev.md entry 15) |
| `EhealthReferralFind` | `ehealth.referral_find` | LAB_ADMIN, LAB_DOCTOR, LAB_TECHNICIAN, PHLEBOTOMIST, LOGISTICS_COURIER, REGISTRAR | Roles (task 15.2), section 7: «All roles» (Z `Services/Ehealth/EhealthSignSessions.cs:195` has no role check) |
| `ReferralsRead` | `referrals.read` | LAB_ADMIN, LAB_DOCTOR, LAB_TECHNICIAN, PHLEBOTOMIST, REGISTRAR | Roles (task 15.2), section 7: LAB_DOCTOR, LAB_TECHNICIAN, PHLEBOTOMIST, REGISTRAR (RP §3, направлення — Creators; Z `tests/MedLink.LIS.Tests/Api/RoleAccessApiTests.cs:129`); put on GET referrals/ehealth/lookup and referrals/journal in task 26.3 (the «task 17.1» of section 7 is not a line of tasks.md) |
| `EhealthReportPrepare` | `ehealth.report_prepare` | LAB_ADMIN, LAB_DOCTOR | Roles (task 15.2), section 7: LAB_DOCTOR |
| `EhealthReportSubmit` | `ehealth.report_submit` | LAB_ADMIN, LAB_DOCTOR | Roles (task 15.2), section 7: LAB_DOCTOR |
| `EhealthReportRetry` | `ehealth.report_retry` | LAB_ADMIN, LAB_DOCTOR | Roles (task 15.2), section 7: LAB_DOCTOR |
| `EhealthReportAnnul` | `ehealth.report_annul` | LAB_ADMIN, LAB_DOCTOR | Roles (task 15.2), section 7: LAB_DOCTOR |
| `EhealthReportAnnulPrepare` | `ehealth.report_annul_prepare` | LAB_ADMIN, LAB_DOCTOR | Roles (task 15.2), section 7: LAB_DOCTOR |
| `EhealthReportMockSign` | `ehealth.report_mock_sign` | LAB_ADMIN, LAB_DOCTOR | Roles (task 15.2), section 7: LAB_DOCTOR |
| `EhealthSubmissionsRead` | `ehealth.submissions_read` | LAB_ADMIN, LAB_DOCTOR | Roles (task 15.2), section 7: LAB_DOCTOR |
| `EhealthSignQueuePrepare` | `ehealth.sign_queue_prepare` | LAB_ADMIN, LAB_DOCTOR | Roles (task 15.2), section 7: LAB_DOCTOR |
| `EhealthSignQueueSubmit` | `ehealth.sign_queue_submit` | LAB_ADMIN, LAB_DOCTOR | Roles (task 15.2), section 7: LAB_DOCTOR |
| `EhealthSignQueueSign` | `ehealth.sign_queue_sign` | LAB_ADMIN, LAB_DOCTOR | Roles (task 15.2), section 7: LAB_DOCTOR |
| `EhealthSignSessionStart` | `ehealth.sign_session_start` | LAB_ADMIN, LAB_DOCTOR | Roles (task 15.2), section 7: LAB_DOCTOR |
| `EhealthSpecimensPrepare` | `ehealth.specimens_prepare` | LAB_ADMIN, LAB_DOCTOR | Roles (task 15.2), section 7: LAB_DOCTOR |
| `EhealthSpecimensSubmit` | `ehealth.specimens_submit` | LAB_ADMIN, LAB_DOCTOR | Roles (task 15.2), section 7: LAB_DOCTOR |
| `EhealthOutboxRun` | `ehealth.outbox_run` | LAB_ADMIN, LAB_DOCTOR | Roles (task 15.2), section 7: LAB_DOCTOR |
| `EhealthOutboxTaskRetry` | `ehealth.outbox_task_retry` | LAB_ADMIN, LAB_DOCTOR | Roles (task 15.2), section 7: LAB_DOCTOR |
| `EhealthOutboxTaskCancel` | `ehealth.outbox_task_cancel` | LAB_ADMIN, LAB_DOCTOR | Roles (task 15.2), section 7: LAB_DOCTOR |
| `ConclusionTemplatesRead` | `conclusion.templates_read` | LAB_ADMIN, LAB_DOCTOR, LAB_TECHNICIAN, PHLEBOTOMIST, REGISTRAR | Roles (task 15.2), section 7: LAB_DOCTOR, LAB_TECHNICIAN, PHLEBOTOMIST, REGISTRAR (Z `Controllers/ConclusionController.cs:8`, Creators) |
| `ConclusionTemplateEdit` | `conclusion.template_edit` | LAB_ADMIN | Roles (task 15.2), section 7: «—» (Z `Services/ConclusionService.cs:95`) |
| `ConclusionTemplateDelete` | `conclusion.template_delete` | LAB_ADMIN | Roles (task 15.2), section 7: «—» (Z `Services/ConclusionService.cs:128`) |
| `OrderConclusionRead` | `conclusion.order_read` | LAB_ADMIN, LAB_DOCTOR | Roles (task 15.2), section 7: LAB_DOCTOR (Z `Controllers/ConclusionController.cs:25`, `:30`) |
| `OrderConclusionSave` | `conclusion.order_save` | LAB_ADMIN, LAB_DOCTOR | Roles (task 15.2), section 7: LAB_DOCTOR (КОНЦ §5 «Ролі»; Z `Services/ConclusionService.cs:211`) |
| `PreauthRead` | `finance.preauth_read` | LAB_ADMIN, LAB_DOCTOR, LAB_TECHNICIAN, PHLEBOTOMIST, REGISTRAR | Roles (task 15.2), section 8: LAB_DOCTOR, LAB_TECHNICIAN, PHLEBOTOMIST, REGISTRAR (Z `Controllers/FinanceController.cs:13`, Creators) |
| `PreauthCreate` | `finance.preauth_create` | LAB_ADMIN, LAB_DOCTOR, PHLEBOTOMIST, REGISTRAR | Roles (task 15.2), section 8: LAB_DOCTOR, PHLEBOTOMIST, REGISTRAR (Z `Services/Finance/FinancePreauthService.cs:43`, `:86`) |
| `PreauthApprove` | `finance.preauth_approve` | LAB_ADMIN, LAB_DOCTOR, PHLEBOTOMIST, REGISTRAR | Roles (task 15.2), section 8: LAB_DOCTOR, PHLEBOTOMIST, REGISTRAR (Z `Services/Finance/FinancePreauthService.cs:43`, `:123`) |
| `PreauthReject` | `finance.preauth_reject` | LAB_ADMIN, LAB_DOCTOR, PHLEBOTOMIST, REGISTRAR | Roles (task 15.2), section 8: LAB_DOCTOR, PHLEBOTOMIST, REGISTRAR (Z `Services/Finance/FinancePreauthService.cs:43`, `:146`) |
| `PreauthCancel` | `finance.preauth_cancel` | LAB_ADMIN, LAB_DOCTOR, PHLEBOTOMIST, REGISTRAR | Roles (task 15.2), section 8: LAB_DOCTOR, PHLEBOTOMIST, REGISTRAR (Z `Services/Finance/FinancePreauthService.cs:43`, `:160`) |
| `PreauthApply` | `finance.preauth_apply` | LAB_ADMIN, LAB_DOCTOR, PHLEBOTOMIST, REGISTRAR | Roles (task 15.2), section 8: LAB_DOCTOR, PHLEBOTOMIST, REGISTRAR (Z `Services/Finance/FinancePreauthService.cs:43`, `:175`) |
| `CashRead` | `finance.cash_read` | LAB_ADMIN, PHLEBOTOMIST, REGISTRAR | Roles (task 15.2), section 8: PHLEBOTOMIST, REGISTRAR (Z `Controllers/FinanceController.cs:30`, Cashiers) |
| `CashRegisterEdit` | `finance.cash_register_edit` | LAB_ADMIN | Roles (task 15.2), section 8: «—» (Z `Services/Finance/FinanceCashService.cs:100`) |
| `CashShiftOpen` | `finance.cash_shift_open` | LAB_ADMIN, PHLEBOTOMIST, REGISTRAR | Roles (task 15.2), section 8: PHLEBOTOMIST, REGISTRAR (Z `Services/Finance/FinanceCashService.cs:71`, `:129`) |
| `CashShiftClose` | `finance.cash_shift_close` | LAB_ADMIN, PHLEBOTOMIST, REGISTRAR | Roles (task 15.2), section 8: PHLEBOTOMIST, REGISTRAR (Z `Services/Finance/FinanceCashService.cs:71`, `:187`) |
| `FiscalReceiptConfirm` | `finance.fiscal_receipt_confirm` | LAB_ADMIN, PHLEBOTOMIST, REGISTRAR | Roles (task 15.2), section 8: PHLEBOTOMIST, REGISTRAR (Z `Services/Finance/FinanceCashService.cs:71`, `:266`) |
| `FiscalReceiptFail` | `finance.fiscal_receipt_fail` | LAB_ADMIN, PHLEBOTOMIST, REGISTRAR | Roles (task 15.2), section 8: PHLEBOTOMIST, REGISTRAR (Z `Services/Finance/FinanceCashService.cs:71`, `:279`) |
| `FiscalReceiptRetry` | `finance.fiscal_receipt_retry` | LAB_ADMIN, PHLEBOTOMIST, REGISTRAR | Roles (task 15.2), section 8: PHLEBOTOMIST, REGISTRAR (Z `Services/Finance/FinanceCashService.cs:71`, `:292`) |
| `FinanceExportCreate` | `finance.export_create` | LAB_ADMIN, REGISTRAR | Roles (task 15.2), section 8: REGISTRAR (Z `Services/Finance/FinanceCashService.cs:313`) |
| `FinanceExportMarkSent` | `finance.export_mark_sent` | LAB_ADMIN, REGISTRAR | Roles (task 15.2), section 8: REGISTRAR (Z `Services/Finance/FinanceCashService.cs:353`) |
| `FinanceExportConfirm` | `finance.export_confirm` | LAB_ADMIN, REGISTRAR | Roles (task 15.2), section 8: REGISTRAR (Z `Services/Finance/FinanceCashService.cs:364`) |
| `FinanceExportCancel` | `finance.export_cancel` | LAB_ADMIN | Roles (task 15.2), section 8: «—» (Z `Services/Finance/FinanceCashService.cs:376`) |
| `FinanceReportsRead` | `finance.reports_read` | LAB_ADMIN, LAB_DOCTOR | Roles (task 15.2), section 8: LAB_DOCTOR (Z `Controllers/FinanceController.cs:62`, Doctor) |
| `PerformerSettlementsRead` | `finance.performer_settlements_read` | LAB_ADMIN, LAB_DOCTOR | Roles (task 15.2), section 8: LAB_DOCTOR (Z `Controllers/FinanceController.cs:75`, Doctor) |
| `PerformerInvoiceCreate` | `finance.performer_invoice_create` | LAB_ADMIN, LAB_DOCTOR | Roles (task 15.2), section 8: LAB_DOCTOR (Z `Services/Finance/PerformerSettlementService.cs:55`, `:87`) |
| `PerformerInvoiceReconcile` | `finance.performer_invoice_reconcile` | LAB_ADMIN, LAB_DOCTOR | Roles (task 15.2), section 8: LAB_DOCTOR (Z `Services/Finance/PerformerSettlementService.cs:55`, `:114`) |
| `PerformerInvoiceResolve` | `finance.performer_invoice_resolve` | LAB_ADMIN, LAB_DOCTOR | Roles (task 15.2), section 8: LAB_DOCTOR (Z `Services/Finance/PerformerSettlementService.cs:55`, `:163`) |
| `PerformerInvoicePay` | `finance.performer_invoice_pay` | LAB_ADMIN, LAB_DOCTOR | Roles (task 15.2), section 8: LAB_DOCTOR (Z `Services/Finance/PerformerSettlementService.cs:55`, `:175`) |
| `PerformerInvoiceCancel` | `finance.performer_invoice_cancel` | LAB_ADMIN, LAB_DOCTOR | Roles (task 15.2), section 8: LAB_DOCTOR (Z `Services/Finance/PerformerSettlementService.cs:55`, `:188`) |
| `PerformerEvaluationSave` | `finance.performer_evaluation_save` | LAB_ADMIN, LAB_DOCTOR | Roles (task 15.2), section 8: LAB_DOCTOR (Z `Services/Finance/PerformerSettlementService.cs:55`, `:280`) |
| `PayerDelete` | `billing.payer_delete` | LAB_ADMIN | Roles (task 15.2), section 8: «—» (RP §3; Z `Services/BillingService.Dictionaries.cs:26`) |
| `PriceListDelete` | `billing.price_list_delete` | LAB_ADMIN | Roles (task 15.2), section 8: «—» (RP §3; Z `Services/BillingService.Dictionaries.cs:46`) |
| `PricePackageEdit` | `billing.price_package_edit` | LAB_ADMIN | Roles (task 15.2), section 8: «—» (RP §3; Z `Services/BillingService.Dictionaries.cs:68`) |
| `PricePackageDelete` | `billing.price_package_delete` | LAB_ADMIN | Roles (task 15.2), section 8: «—» (RP §3; Z `Services/BillingService.Dictionaries.cs:103`) |
| `PriceListPricesImport` | `billing.price_list_prices_import` | LAB_ADMIN | Roles (task 15.2), section 8: «—» (RP §3; Z `Services/BillingService.Dictionaries.cs:126`) |
| `BillingQuote` | `billing.quote` | LAB_ADMIN, LAB_DOCTOR, LAB_TECHNICIAN, PHLEBOTOMIST, LOGISTICS_COURIER, REGISTRAR | Roles (task 15.2), section 8: «All roles» (ТЗ §20.7.5 «API та UI»); put on POST billing/quote in task 27.5 (the «task 17.1» of section 8 is not a line of tasks.md), as `ReferralsRead` in 26.3 |
| `OrderRecalculate` | `results.recalculate` | LAB_ADMIN, LAB_DOCTOR, LAB_TECHNICIAN | Roles (task 15.2), section 3: LAB_DOCTOR, LAB_TECHNICIAN (ТЗ §4.4; RP §3); put on POST orders/{orderId}/recalculate in task 22.2 |
| `OrderTestAcceptAttempt` | `results.accept_attempt` | LAB_ADMIN, LAB_DOCTOR, LAB_TECHNICIAN | Roles (task 15.2), section 3: LAB_DOCTOR, LAB_TECHNICIAN (ТЗ §4.4; RP §3); put on POST results/{orderTestId}/accept-attempt in task 22.3 |
| `CalibrationsRead` | `calibration.read` | LAB_ADMIN, LAB_DOCTOR, LAB_TECHNICIAN | Roles (task 15.2), section 3: LAB_DOCTOR, LAB_TECHNICIAN (RP §3; Z `Controllers/WorklistQcController.cs:203`); put on GET calibrations, calibrations/summary, calibrations/check, calibrations/{id} in task 22.5 |
| `CalibrationCreate` | `calibration.create` | LAB_ADMIN, LAB_DOCTOR, LAB_TECHNICIAN | Roles (task 15.2), section 3: LAB_DOCTOR, LAB_TECHNICIAN (Z `Services/CalibrationService.cs:61`, `:176`); put on POST calibrations in task 22.5 |
| `CalibrationUpdate` | `calibration.update` | LAB_ADMIN, LAB_DOCTOR, LAB_TECHNICIAN | Roles (task 15.2), section 3: LAB_DOCTOR, LAB_TECHNICIAN (Z `Services/CalibrationService.cs:61`, `:210`); put on PUT calibrations/{id} in task 22.5 |
| `CalibrationDelete` | `calibration.delete` | LAB_ADMIN, LAB_DOCTOR | Roles (task 15.2), section 3: LAB_DOCTOR (Z `Services/CalibrationService.cs:222`); put on DELETE calibrations/{id} in task 22.5 |
| `CriticalAlertsRead` | `critical_alerts.read` | LAB_ADMIN, LAB_DOCTOR, LAB_TECHNICIAN | Roles (task 15.2), section 3: LAB_DOCTOR, LAB_TECHNICIAN (Z `Controllers/QualityRegistryController.cs:92`, `:99`, LabStaff); put on GET critical-alerts in task 22.6 |
| `CriticalAlertsRun` | `critical_alerts.run` | LAB_ADMIN | Roles (task 15.2), section 3: «—» (Z `Services/CriticalAlertService.cs:242`; Z `Controllers/QualityRegistryController.cs:102`, «Лише адміністратор»); put on POST critical-alerts/run in task 22.6 |
| `PatientDuplicatesRead` | `patients.duplicates_read` | LAB_ADMIN, LAB_DOCTOR, LAB_TECHNICIAN, REGISTRAR | Roles (task 15.2), section 3: LAB_DOCTOR, LAB_TECHNICIAN, REGISTRAR (Z `Controllers/QualityRegistryController.cs:15`, `:20`; Z `Services/QualityRegistryService.cs:67`); put on GET patients/duplicates, patients/{id}/duplicates in task 22.7 |
| `PatientConsentsRead` | `patients.consents_read` | LAB_ADMIN, LAB_DOCTOR, LAB_TECHNICIAN, PHLEBOTOMIST, REGISTRAR | Roles (task 15.2), section 3: LAB_DOCTOR, LAB_TECHNICIAN, PHLEBOTOMIST, REGISTRAR (Z `Controllers/QualityRegistryController.cs:8`, `:24`, Creators); put on GET patients/{id}/consents in task 22.7 |
| `PatientConsentSet` | `patients.consent_set` | LAB_ADMIN, LAB_DOCTOR, LAB_TECHNICIAN, PHLEBOTOMIST, REGISTRAR | Roles (task 15.2), section 3: LAB_DOCTOR, LAB_TECHNICIAN, PHLEBOTOMIST, REGISTRAR (Z `Services/QualityRegistryService.cs:119`); put on PUT patients/{id}/consents in task 22.7 |
| `SopsRead` | `sop.read` | LAB_ADMIN, LAB_DOCTOR, LAB_TECHNICIAN | Roles (task 15.2), section 3: LAB_DOCTOR, LAB_TECHNICIAN (Z `Controllers/QualityRegistryController.cs:30`, LabStaff); put on GET sops in task 22.7 |
| `SopCreate` | `sop.create` | LAB_ADMIN, LAB_DOCTOR | Roles (task 15.2), section 3: LAB_DOCTOR (Z `Services/QualityRegistryService.cs:48`, `:157`); put on POST sops in task 22.7 |
| `SopActivate` | `sop.activate` | LAB_ADMIN, LAB_DOCTOR | Roles (task 15.2), section 3: LAB_DOCTOR (Z `Services/QualityRegistryService.cs:48`, `:176`); put on POST sops/{id}/activate in task 22.7 |
| `SopsForScreenRead` | `sop.for_screen_read` | LAB_ADMIN, LAB_DOCTOR, LAB_TECHNICIAN, PHLEBOTOMIST, LOGISTICS_COURIER, REGISTRAR | Roles (task 15.2), section 3: «All roles» (Z `Controllers/QualityRegistryController.cs:60`, Employee); put on GET sops/for-screen/{screen} in task 22.7 |
| `SopAcknowledge` | `sop.acknowledge` | LAB_ADMIN, LAB_DOCTOR, LAB_TECHNICIAN, PHLEBOTOMIST, LOGISTICS_COURIER, REGISTRAR | Roles (task 15.2), section 3: «All roles» (ТЗ §27.4; Z `Services/QualityRegistryService.cs:214`); put on POST sops/{id}/acknowledge in task 22.7 |
| `SopAcknowledgementsRead` | `sop.acknowledgements_read` | LAB_ADMIN, LAB_DOCTOR | Roles (task 15.2), section 3: LAB_DOCTOR (Z `Controllers/QualityRegistryController.cs:68`, Doctor); put on GET sops/{id}/acknowledgements in task 22.7 |
| `CompetenciesRead` | `competency.read` | LAB_ADMIN, LAB_DOCTOR, LAB_TECHNICIAN | Roles (task 15.2), section 3: LAB_DOCTOR, LAB_TECHNICIAN (Z `Controllers/QualityRegistryController.cs:40`, `:50`, `:55`, LabStaff); put on GET competencies, competencies/check, competencies/verify-check/{orderTestId} in task 22.7 |
| `CompetencyGrant` | `competency.grant` | LAB_ADMIN, LAB_DOCTOR | Roles (task 15.2), section 3: LAB_DOCTOR (Z `Services/QualityRegistryService.cs:48`, `:268`); put on POST competencies in task 22.7 |
| `CompetencyRevoke` | `competency.revoke` | LAB_ADMIN, LAB_DOCTOR | Roles (task 15.2), section 3: LAB_DOCTOR (Z `Services/QualityRegistryService.cs:48`, `:285`); put on POST competencies/{id}/revoke in task 22.7 |
| `PatientMergePreview` | `patients.merge_preview` | LAB_ADMIN | Roles (task 15.2), section 3: «—» (SPEC «Administrator-only operations»; ТЗ §27.4; Z `Services/PatientMergeService.cs:89`); put on GET patients/{id}/merge-preview in task 22.7 |
| `PatientMerge` | `patients.merge` | LAB_ADMIN | Roles (task 15.2), section 3: «—» (SPEC «Administrator-only operations»; ТЗ §27.4; Z `Services/PatientMergeService.cs:102`); put on POST patients/{id}/merge in task 22.7 |
| `PatientMergesRead` | `patients.merges_read` | LAB_ADMIN, LAB_DOCTOR, REGISTRAR | Roles (task 15.2), section 3: LAB_DOCTOR, REGISTRAR (Z `Services/PatientMergeService.cs:153`; Z `Controllers/QualityRegistryController.cs:86`); put on GET patients/merges in task 22.7 |
| `BiobankRetrieve` | `biobank.retrieve` | LAB_ADMIN, LAB_DOCTOR, LAB_TECHNICIAN | Roles (task 15.2), section 3: LAB_DOCTOR, LAB_TECHNICIAN (ТЗ §4.8; Z `Services/BiobankReagentService.cs:55`, `:183`); put on POST biobank/cells/{id}/retrieve in task 22.8 |
| `BiobankDisposalActRead` | `biobank.disposal_act_read` | LAB_ADMIN, LAB_DOCTOR, LAB_TECHNICIAN | Roles (task 15.2), section 3: LAB_DOCTOR, LAB_TECHNICIAN (ТЗ §4.8 FR-BIO-003; Z `Controllers/MiscControllers.cs:13`, `:32`, LabStaff); put on GET biobank/cells/{id}/disposal-act in task 22.8 |
| `ReagentConsumptionRead` | `reagents.consumption_read` | LAB_ADMIN, LAB_DOCTOR, LAB_TECHNICIAN | Roles (task 15.2), section 3: LAB_DOCTOR, LAB_TECHNICIAN (ТЗ §4.9; Z `Controllers/MiscControllers.cs:42`, `:64`, LabStaff); put on GET reagents/consumption, reagents/by-result/{orderTestId} in task 22.8 |
| `SampleExternalBarcodeBind` | `specimens.external_barcode_bind` | LAB_ADMIN, LAB_DOCTOR, LAB_TECHNICIAN, PHLEBOTOMIST, REGISTRAR | Roles (task 15.2), section 4: LAB_DOCTOR, LAB_TECHNICIAN, PHLEBOTOMIST, REGISTRAR (Z `Services/PreanalyticsService.cs:89`, `:94`); put on POST samples/{barcode}/external-barcode and on the roll code sent with POST samples/{barcode}/collect in task 23.2 |
| `SampleExternalBarcodeUnbind` | `specimens.external_barcode_unbind` | LAB_ADMIN, LAB_DOCTOR, LAB_TECHNICIAN, PHLEBOTOMIST, REGISTRAR | Roles (task 15.2), section 4: LAB_DOCTOR, LAB_TECHNICIAN, PHLEBOTOMIST, REGISTRAR (Z `Services/PreanalyticsService.cs:89`, `:105`); put on DELETE samples/{barcode}/external-barcode in task 23.2 |
| `PreanalyticsRead` | `preanalytics.read` | LAB_ADMIN, LAB_DOCTOR | «Not settled by the documents» (R24): admin and doctor for testing (user, prompt-logs/2026-11-22-zip-port-dev.md entry 15); put on GET preanalytics/scan, logistics/routes, logistics/routes/{id}, logistics/manifests/{id}/track, logistics/route-report, logistics/rejection-stats in task 23.2 |
| `CourierRouteCreate` | `logistics.route_create` | LAB_ADMIN | Roles (task 15.2), section 4: «—» (Z `Services/PreanalyticsService.cs:179`); put on POST logistics/routes in task 23.2 |
| `CourierRouteUpdate` | `logistics.route_update` | LAB_ADMIN | Roles (task 15.2), section 4: «—» (Z `Services/PreanalyticsService.cs:194`); put on PUT logistics/routes/{id} in task 23.2 |
| `CourierRouteDelete` | `logistics.route_delete` | LAB_ADMIN | Roles (task 15.2), section 4: «—» (Z `Services/PreanalyticsService.cs:215`); put on DELETE logistics/routes/{id} in task 23.2 |
| `ManifestRouteAssign` | `logistics.manifest_route_assign` | LAB_ADMIN, LOGISTICS_COURIER, PHLEBOTOMIST | Roles (task 15.2), section 4: LOGISTICS_COURIER, PHLEBOTOMIST (Z `Services/PreanalyticsService.cs:253`); put on PUT logistics/manifests/{id}/route in task 23.2 |
| `CourierCheckpointScan` | `logistics.checkpoint_scan` | LAB_ADMIN, LOGISTICS_COURIER, PHLEBOTOMIST | Roles (task 15.2), section 4: LOGISTICS_COURIER, PHLEBOTOMIST (КОНЦ §5 «Ролі»; Z `Services/PreanalyticsService.cs:277`); put on POST logistics/manifests/{id}/checkpoints in task 23.2 |
| `TransportContainersRead` | `logistics.containers_read` | LAB_ADMIN, PHLEBOTOMIST, LAB_TECHNICIAN, REGISTRAR, LOGISTICS_COURIER | Roles (task 15.2), section 4: PHLEBOTOMIST, LAB_TECHNICIAN, REGISTRAR, LOGISTICS_COURIER (SPEC «Transport container rights»; ТЗ §22.20); put on GET logistics/container-types, logistics/containers, logistics/containers/by-barcode/{barcode}, logistics/containers/{id}, logistics/containers/{id}/events in task 23.4 |
| `ContainerTypeCreate` | `logistics.container_type_create` | LAB_ADMIN | Roles (task 15.2), section 4: «—» (SPEC «Transport container rights»; ТЗ §22.20, FR-LOG-101); put on POST logistics/container-types in task 23.4 |
| `ContainerTypeUpdate` | `logistics.container_type_update` | LAB_ADMIN | Roles (task 15.2), section 4: «—» (SPEC «Transport container rights»; ТЗ §22.20, FR-LOG-101); put on PUT logistics/container-types/{id} in task 23.4 |
| `ContainerTypeDelete` | `logistics.container_type_delete` | LAB_ADMIN | Roles (task 15.2), section 4: «—» (SPEC «Transport container rights»; ТЗ §22.20, FR-LOG-101); put on DELETE logistics/container-types/{id} in task 23.4 |
| `ContainerCreate` | `logistics.container_create` | LAB_ADMIN, PHLEBOTOMIST, LAB_TECHNICIAN, REGISTRAR, LOGISTICS_COURIER | Roles (task 15.2), section 4: PHLEBOTOMIST, LAB_TECHNICIAN, REGISTRAR, LOGISTICS_COURIER (ТЗ §22.20, FR-LOG-102); put on POST logistics/containers in task 23.4 |
| `ContainerDelete` | `logistics.container_delete` | LAB_ADMIN, PHLEBOTOMIST, LAB_TECHNICIAN, REGISTRAR, LOGISTICS_COURIER | Roles (task 15.2), section 4: PHLEBOTOMIST, LAB_TECHNICIAN, REGISTRAR, LOGISTICS_COURIER (Z `Domain/LisStateMachine.cs:95`, `:177`); put on DELETE logistics/containers/{id} and the container state machine in task 23.4 |
| `ContainerPack` | `logistics.container_pack` | LAB_ADMIN, PHLEBOTOMIST, LAB_TECHNICIAN, REGISTRAR, LOGISTICS_COURIER | Roles (task 15.2), section 4: PHLEBOTOMIST, LAB_TECHNICIAN, REGISTRAR, LOGISTICS_COURIER (SPEC «Transport container rights»; ТЗ §22.20); put on POST logistics/containers/{id}/pack and the container state machine in task 23.4 |
| `ContainerUnpack` | `logistics.container_unpack` | LAB_ADMIN, PHLEBOTOMIST, LAB_TECHNICIAN, REGISTRAR, LOGISTICS_COURIER | Roles (task 15.2), section 4: PHLEBOTOMIST, LAB_TECHNICIAN, REGISTRAR, LOGISTICS_COURIER (SPEC «Transport container rights»; ТЗ §22.20); put on DELETE logistics/containers/{id}/items/{barcode} and the container state machine in task 23.4 |
| `ContainerSeal` | `logistics.container_seal` | LAB_ADMIN, PHLEBOTOMIST, LAB_TECHNICIAN, REGISTRAR, LOGISTICS_COURIER | Roles (task 15.2), section 4: PHLEBOTOMIST, LAB_TECHNICIAN, REGISTRAR, LOGISTICS_COURIER (SPEC «Transport container rights»; ТЗ §22.20); put on POST logistics/containers/{id}/seal and the container state machine in task 23.4 |
| `ContainerDispatch` | `logistics.container_dispatch` | LAB_ADMIN, PHLEBOTOMIST, LAB_TECHNICIAN, REGISTRAR, LOGISTICS_COURIER | Roles (task 15.2), section 4: PHLEBOTOMIST, LAB_TECHNICIAN, REGISTRAR, LOGISTICS_COURIER (SPEC «Transport container rights»; ТЗ §22.20); put on POST logistics/containers/{id}/dispatch and the container state machine in task 23.4 |
| `ContainerReceive` | `logistics.container_receive` | LAB_ADMIN, LAB_TECHNICIAN, REGISTRAR, LOGISTICS_COURIER | Roles (task 15.2), section 4: LAB_TECHNICIAN, REGISTRAR, LOGISTICS_COURIER (SPEC «Transport container rights»; ТЗ §22.20); put on POST logistics/containers/{id}/receive and the container state machine in task 23.4 |
| `ContainerReturn` | `logistics.container_return` | LAB_ADMIN, LAB_TECHNICIAN, REGISTRAR, LOGISTICS_COURIER | Roles (task 15.2), section 4: LAB_TECHNICIAN, REGISTRAR, LOGISTICS_COURIER (SPEC «Transport container rights»; ТЗ §22.20); put on POST logistics/containers/{id}/return and the container state machine in task 23.4 |
| `ContainerMarkLost` | `logistics.container_mark_lost` | LAB_ADMIN, LAB_TECHNICIAN, REGISTRAR, LOGISTICS_COURIER | Roles (task 15.2), section 4: LAB_TECHNICIAN, REGISTRAR, LOGISTICS_COURIER (SPEC «Transport container rights»; ТЗ §22.20); put on POST logistics/containers/{id}/lost and the container state machine in task 23.4 |
| `ReportArchiveCreate` | `reports.archive_create` | LAB_ADMIN, LAB_DOCTOR, LAB_TECHNICIAN | Roles (task 15.2), section 5: LAB_DOCTOR, LAB_TECHNICIAN (Z `Controllers/OrdersSamplesController.cs:110`); put on POST orders/{id}/report/archive in task 24.2 |
| `ReportTemplatesRead` | `reports.templates_read` | LAB_ADMIN, LAB_DOCTOR, LAB_TECHNICIAN | Roles (task 15.2), section 5: LAB_DOCTOR, LAB_TECHNICIAN (RP §3, LabStaff); put on GET report-templates, report-templates/{id} in task 24.2 |
| `ReportTemplateCreate` | `reports.template_create` | LAB_ADMIN | Roles (task 15.2), section 5: «—» (RP §3 «шаблони — адмін»); put on POST report-templates in task 24.2 |
| `ReportTemplateUpdate` | `reports.template_update` | LAB_ADMIN | Roles (task 15.2), section 5: «—» (RP §3 «шаблони — адмін»); put on PUT report-templates/{id} in task 24.2 |
| `ReportTemplateActivate` | `reports.template_activate` | LAB_ADMIN | Roles (task 15.2), section 5: «—» (RP §3 «шаблони — адмін»); put on POST report-templates/{id}/activate in task 24.2 |
| `ReportTemplateDelete` | `reports.template_delete` | LAB_ADMIN | Roles (task 15.2), section 5: «—» (RP §3 «шаблони — адмін»); put on DELETE report-templates/{id} in task 24.2 |
| `BloodGroupJournalRead` | `reports.blood_group_journal_read` | LAB_ADMIN, LAB_DOCTOR, LAB_TECHNICIAN, REGISTRAR | Roles (task 15.2), section 5: LAB_DOCTOR, LAB_TECHNICIAN, REGISTRAR (SPEC «Personal data limited by role»; ТЗ §27.10; RP §3, LabStaffRegistrar); put on GET reports/blood-group-journal in task 24.3 |
| `SectionJournalExport` | `sections.journal_export` | LAB_ADMIN, LAB_DOCTOR, LAB_TECHNICIAN | Roles (task 15.2), section 5: LAB_DOCTOR, LAB_TECHNICIAN (Z `Controllers/OrdersSamplesController.cs:287-288`, LabStaff); put on GET sections/{id}/journal/export in task 24.3 |
| `StatDailyRebuild` | `reports.stat_daily_rebuild` | LAB_ADMIN, LAB_DOCTOR, LAB_TECHNICIAN, PHLEBOTOMIST, LOGISTICS_COURIER, REGISTRAR | Roles (task 15.2), section 5: All roles (ТЗ §23.6, FR-RPT-011; Z `Services/WorkReportsService.cs` has no role check); put on POST reports/stat-daily/rebuild in task 24.4 |
| `NotificationsRead` | `notifications.read` | LAB_ADMIN, LAB_DOCTOR, REGISTRAR | Roles (task 15.2), section 5: LAB_DOCTOR, REGISTRAR (RP §3, Notifications); put on GET notifications, notifications/summary, notifications/channels in task 24.5 |
| `NotificationRetry` | `notifications.retry` | LAB_ADMIN, LAB_DOCTOR, REGISTRAR | Roles (task 15.2), section 5: LAB_DOCTOR, REGISTRAR (RP §3; Z `Services/Notifications/NotificationAdminService.cs:12`, `:74`); put on POST notifications/{id}/retry in task 24.5 |
| `NotificationsRun` | `notifications.run` | LAB_ADMIN | Roles (task 15.2), section 5: «—» (Z `Services/Notifications/NotificationAdminService.cs:91`); put on POST notifications/run in task 24.5 |
| `NotificationChannelSet` | `notifications.channel_set` | LAB_ADMIN | Roles (task 15.2), section 5: «—» (RP §3; Z `Services/Notifications/NotificationAdminService.cs:120`); put on PUT notifications/channels/{channel} in task 24.5 |
| `QueueSetupRead` | `queue.setup_read` | LAB_ADMIN, LAB_DOCTOR | Not settled by the documents (R26; user, prompt-logs/2026-11-22-zip-port-dev.md entry 15: admin and doctor "for testing puroses"); put on GET queue/services, queue/rooms, queue/report in task 28.2 |
| `QueueTicketsRead` | `queue.tickets_read` | LAB_ADMIN, PHLEBOTOMIST, REGISTRAR | Roles (task 15.2), section 9: PHLEBOTOMIST, REGISTRAR (ТЗ §18.3, FR-QUE-004); put on GET queue/tickets in task 28.2 |
| `QueueServiceEdit` | `queue.service_edit` | LAB_ADMIN | Roles (task 15.2), section 9: «—» (Z `Services/ElectronicQueueService.cs:88`); put on POST queue/services, PUT queue/services/{id} in task 28.2 |
| `QueueRoomEdit` | `queue.room_edit` | LAB_ADMIN | Roles (task 15.2), section 9: «—» (Z `Services/ElectronicQueueService.cs:123`); put on POST queue/rooms, PUT queue/rooms/{id} in task 28.2 |
| `QueueTicketIssue` | `queue.ticket_issue` | LAB_ADMIN, PHLEBOTOMIST, REGISTRAR | Roles (task 15.2), section 9: PHLEBOTOMIST, REGISTRAR (ТЗ §18.3, FR-QUE-004); put on POST queue/tickets in task 28.2 |
| `QueueCallNext` | `queue.call_next` | LAB_ADMIN, PHLEBOTOMIST, REGISTRAR | Roles (task 15.2), section 9: PHLEBOTOMIST, REGISTRAR (ТЗ §18.3, FR-QUE-004); put on POST queue/call-next in task 28.2 |
| `QueueTicketRecall` | `queue.ticket_recall` | LAB_ADMIN, PHLEBOTOMIST, REGISTRAR | Roles (task 15.2), section 9: PHLEBOTOMIST, REGISTRAR (ТЗ §18.3, FR-QUE-004); put on POST queue/tickets/{id}/recall in task 28.2 |
| `QueueTicketStart` | `queue.ticket_start` | LAB_ADMIN, PHLEBOTOMIST, REGISTRAR | Roles (task 15.2), section 9: PHLEBOTOMIST, REGISTRAR (ТЗ §18.3, FR-QUE-004); put on POST queue/tickets/{id}/start in task 28.2 |
| `QueueTicketDone` | `queue.ticket_done` | LAB_ADMIN, PHLEBOTOMIST, REGISTRAR | Roles (task 15.2), section 9: PHLEBOTOMIST, REGISTRAR (ТЗ §18.3, FR-QUE-004); put on POST queue/tickets/{id}/done in task 28.2 |
| `QueueTicketNoShow` | `queue.ticket_no_show` | LAB_ADMIN, PHLEBOTOMIST, REGISTRAR | Roles (task 15.2), section 9: PHLEBOTOMIST, REGISTRAR (ТЗ §18.3, FR-QUE-004); put on POST queue/tickets/{id}/no-show in task 28.2 |
| `QueueTicketReturn` | `queue.ticket_return` | LAB_ADMIN, PHLEBOTOMIST, REGISTRAR | Roles (task 15.2), section 9: PHLEBOTOMIST, REGISTRAR (ТЗ §18.3, FR-QUE-004); put on POST queue/tickets/{id}/return in task 28.2 |
| `QueueTicketCancel` | `queue.ticket_cancel` | LAB_ADMIN, PHLEBOTOMIST, REGISTRAR | Roles (task 15.2), section 9: PHLEBOTOMIST, REGISTRAR (ТЗ §18.3, FR-QUE-004); put on POST queue/tickets/{id}/cancel in task 28.2 |
| `QueueTicketLinkOrder` | `queue.ticket_link_order` | LAB_ADMIN, PHLEBOTOMIST, REGISTRAR | Roles (task 15.2), section 9: PHLEBOTOMIST, REGISTRAR (ТЗ §18.3, FR-QUE-004); put on POST queue/tickets/{id}/link-order in task 28.2 |
| `PartnerKeysRead` | `partner.keys_read` | LAB_ADMIN | Roles (task 15.2), section 9: «—» (Z `Controllers/PartnerPortalController.cs:10`, `:17`, Admin); put on GET partner-keys in task 28.3 |
| `PartnerKeyIssue` | `partner.key_issue` | LAB_ADMIN | Roles (task 15.2), section 9: «—» (SPEC «Administrator-only operations»; ТЗ §27.7); put on POST partner-keys in task 28.3 |
| `PartnerKeyRevoke` | `partner.key_revoke` | LAB_ADMIN | Roles (task 15.2), section 9: «—» (SPEC «Administrator-only operations»; ТЗ §27.7); put on POST partner-keys/{id}/revoke in task 28.3 |
| `PortalLinkIssue` | `portal.link_issue` | LAB_ADMIN, LAB_DOCTOR, LAB_TECHNICIAN, PHLEBOTOMIST, REGISTRAR | Roles (task 15.2), section 1: LAB_DOCTOR, LAB_TECHNICIAN, PHLEBOTOMIST, REGISTRAR (КОНЦ §5 «Ролі»; Z `Controllers/MiscControllers.cs:188`, `:192`); put on GET portal-links/{patientId} in task 28.3 |
| `PathologyRead` | `pathology.read` | LAB_ADMIN, LAB_DOCTOR, LAB_TECHNICIAN, REGISTRAR | Roles (task 15.2), section 10: LAB_DOCTOR, LAB_TECHNICIAN, REGISTRAR (RP §3; Z `Controllers/PathologyController.cs:8`); put on GET pathology/incoming in task 29.1 |
| `PathologyReferralCreate` | `pathology.referral_create` | LAB_ADMIN, LAB_DOCTOR | Roles (task 15.2), section 10: LAB_DOCTOR (SPEC «Pathology rights»; ТЗ §22.11); put on POST pathology/referrals in task 29.1 |
| `PathologyIntakeAccept` | `pathology.intake_accept` | LAB_ADMIN, LAB_DOCTOR, LAB_TECHNICIAN, REGISTRAR | Roles (task 15.2), section 10: LAB_DOCTOR, LAB_TECHNICIAN, REGISTRAR (SPEC «Pathology rights»; ТЗ §22.11); put on POST pathology/incoming/{id}/accept in task 29.1 |
| `PathologyIntakeReject` | `pathology.intake_reject` | LAB_ADMIN, LAB_DOCTOR, LAB_TECHNICIAN, REGISTRAR | Roles (task 15.2), section 10: LAB_DOCTOR, LAB_TECHNICIAN, REGISTRAR (SPEC «Pathology rights»; ТЗ §22.11); put on POST pathology/incoming/{id}/reject in task 29.1 |
| `PathologyIntakeQuery` | `pathology.intake_query` | LAB_ADMIN, LAB_DOCTOR | Roles (task 15.2), section 10: LAB_DOCTOR (SPEC «Pathology rights»; ТЗ §22.11; the query write has no role check in the zip, Z `Services/PathologyService.cs:607`); put on POST pathology/incoming/{id}/query in task 29.1 |
| `PathologyGrossSave` | `pathology.gross_save` | LAB_ADMIN, LAB_DOCTOR | Roles (task 15.2), section 10: LAB_DOCTOR (SPEC «Pathology rights»; ТЗ §22.11; Z `Services/PathologyService.cs:807`); put on PUT pathology/cases/{id}/gross and POST pathology/cases/{id}/blocks in task 29.3 |
| `PathologyStageScan` | `pathology.stage_scan` | LAB_ADMIN, LAB_DOCTOR, LAB_TECHNICIAN | Roles (task 15.2), section 10: LAB_DOCTOR, LAB_TECHNICIAN (SPEC «Pathology rights»; ТЗ §22.11; Z `Services/PathologyService.cs:890`); put on POST pathology/scan in task 29.3 |
| `PathologyStageAdvance` | `pathology.stage_advance` | LAB_ADMIN, LAB_DOCTOR, LAB_TECHNICIAN | Roles (task 15.2), section 10: LAB_DOCTOR, LAB_TECHNICIAN (SPEC «Pathology rights»; ТЗ §22.11; Z `Services/PathologyService.cs:926`); put on POST pathology/cases/{id}/advance in task 29.3 |
| `PathologyAdditionalStudy` | `pathology.additional_study` | LAB_ADMIN, LAB_DOCTOR | Roles (task 15.2), section 10: LAB_DOCTOR (SPEC «Pathology rights»; ТЗ §22.11; Z `Services/PathologyService.cs:992`); put on POST pathology/cases/{id}/additional in task 29.3 |
| `PathologySlideReady` | `pathology.slide_ready` | LAB_ADMIN, LAB_DOCTOR, LAB_TECHNICIAN | Roles (task 15.2), section 10: LAB_DOCTOR, LAB_TECHNICIAN (SPEC «Pathology rights»; ТЗ §22.11; Z `Services/PathologyService.cs:1026`); put on POST pathology/slides/{id}/ready in task 29.3 |
| `PathologyReportSave` | `pathology.report_save` | LAB_ADMIN, LAB_DOCTOR | Roles (task 15.2), section 10: LAB_DOCTOR (SPEC «Pathology rights»; ТЗ §22.11; Z `Services/PathologyService.cs:1074`); put on PUT pathology/cases/{id}/report in task 29.4 |
| `PathologyReportPreliminary` | `pathology.report_preliminary` | LAB_ADMIN, LAB_DOCTOR | Roles (task 15.2), section 10: LAB_DOCTOR (SPEC «Pathology rights»; ТЗ §22.11; Z `Services/PathologyService.cs:1098`); put on POST pathology/cases/{id}/report/preliminary in task 29.4 |
| `PathologyReportSign` | `pathology.report_sign` | LAB_ADMIN, LAB_DOCTOR | Roles (task 15.2), section 10: LAB_DOCTOR (SPEC «Pathology rights»; ТЗ §22.11; Z `Services/PathologyService.cs:1139`); put on POST pathology/cases/{id}/report/sign in task 29.4 |
| `PathologyAddendum` | `pathology.addendum` | LAB_ADMIN, LAB_DOCTOR | Roles (task 15.2), section 10: LAB_DOCTOR (SPEC «Pathology rights»; ТЗ §22.11; Z `Services/PathologyService.cs:1230`); put on POST pathology/cases/{id}/report/addendum in task 29.4 |
| `PathologyCitoNotice` | `pathology.cito_notice` | LAB_ADMIN, LAB_DOCTOR | Roles (task 15.2), section 10: LAB_DOCTOR (SPEC «Pathology rights»; ТЗ §22.15, S-46; Z `Services/PathologyService.cs:1267`); put on POST pathology/cases/{id}/cito-notice in task 29.4 |
| `PathologyJournalRead` | `pathology.journal_read` | LAB_ADMIN, LAB_DOCTOR, LAB_TECHNICIAN | Roles (task 15.2), section 10: LAB_DOCTOR, LAB_TECHNICIAN (Z `Controllers/PathologyController.cs:60-61`, PathologyJournal); put on GET pathology/cytology/analytics in task 29.5 |
| `PathologyBlockIssue` | `pathology.block_issue` | LAB_ADMIN, LAB_DOCTOR, LAB_TECHNICIAN, REGISTRAR | Roles (task 15.2), section 10: LAB_DOCTOR, LAB_TECHNICIAN, REGISTRAR (SPEC «Pathology rights»; ТЗ §22.11); put on POST pathology/blocks/{id}/issue in task 29.5 |
| `PathologyBlockReturn` | `pathology.block_return` | LAB_ADMIN, LAB_DOCTOR, LAB_TECHNICIAN, REGISTRAR | Roles (task 15.2), section 10: LAB_DOCTOR, LAB_TECHNICIAN, REGISTRAR (SPEC «Pathology rights»; ТЗ §22.7, FR-PAT-071); put on POST pathology/blocks/{id}/return in task 29.5 |
| `PathologySlideDispose` | `pathology.slide_dispose` | LAB_ADMIN, LAB_DOCTOR, LAB_TECHNICIAN | Roles (task 15.2), section 10: LAB_DOCTOR, LAB_TECHNICIAN (SPEC «Pathology rights»; Z `Services/PathologyService.cs:1413`); put on POST pathology/slides/{id}/dispose in task 29.5 |
| `PathologyBlockStorageSet` | `pathology.block_storage_set` | LAB_ADMIN, LAB_DOCTOR, LAB_TECHNICIAN, REGISTRAR | Roles (task 15.2), section 10: LAB_DOCTOR, LAB_TECHNICIAN, REGISTRAR (SPEC «Pathology rights»; Z `Services/PathologyService.cs:1440`); put on PUT pathology/blocks/{id}/storage in task 29.5 |
| `PathologyRoomCreate` | `pathology.room_create` | LAB_ADMIN, LAB_DOCTOR | Roles (task 15.2), section 10: LAB_DOCTOR (SPEC «Pathology rights»; ТЗ §22.11, §22.18 FR-PAT-118); put on POST pathology/rooms in task 29.5 |
| `PathologyMethodPriceSet` | `pathology.method_price_set` | LAB_ADMIN | Roles (task 15.2), section 10: «—» (ТЗ §22.19, FR-CYT-004; Z `Services/PathologyService.cs:1571`); put on PUT pathology/methods/{code}/price in task 29.5 |
| `PathologyReportDispatch` | `pathology.report_dispatch` | LAB_ADMIN, LAB_DOCTOR, LAB_TECHNICIAN, REGISTRAR | Roles (task 15.2), section 10: LAB_DOCTOR, LAB_TECHNICIAN, REGISTRAR (SPEC «Pathology rights»; Z `Services/PathologyService.cs:1479`); put on POST pathology/cases/{id}/dispatch in task 29.5 |
| `CytologyPrepare` | `cytology.prepare` | LAB_ADMIN, LAB_TECHNICIAN | Roles (task 15.2), section 10: LAB_TECHNICIAN (ТЗ §22.19, FR-CYT-003; Z `Services/PathologyService.cs:1530`); put on POST pathology/cases/{id}/prepare in task 29.5 |
| `CytologyPrepareRepeat` | `cytology.prepare_repeat` | LAB_ADMIN, LAB_TECHNICIAN | Roles (task 15.2), section 10: LAB_TECHNICIAN (ТЗ §22.19, FR-CYT-003; Z `Services/PathologyService.cs:1582`); put on POST pathology/cases/{id}/prepare-repeat in task 29.5 |
| `CytologyScreening` | `cytology.screening` | LAB_ADMIN, LAB_DOCTOR, LAB_TECHNICIAN | Roles (task 15.2), section 10: LAB_DOCTOR, LAB_TECHNICIAN (ТЗ §22.19, FR-CYT-005; Z `Services/PathologyService.cs:1603`); put on POST pathology/cases/{id}/screening in task 29.5 |
| `PathologyWsiAttach` | `pathology.wsi_attach` | LAB_ADMIN, LAB_DOCTOR, LAB_TECHNICIAN | Roles (task 15.2), section 10: LAB_DOCTOR, LAB_TECHNICIAN (SPEC «Pathology rights»; Z `Services/PathologyExtService.cs:89`); put on PUT pathology/slides/{id}/wsi in task 29.6 |
| `PathologyWsiDetach` | `pathology.wsi_detach` | LAB_ADMIN, LAB_DOCTOR, LAB_TECHNICIAN | Roles (task 15.2), section 10: LAB_DOCTOR, LAB_TECHNICIAN (SPEC «Pathology rights»; Z `Services/PathologyExtService.cs:111`); put on DELETE pathology/slides/{id}/wsi in task 29.6 |
| `PathologyIhcControlSet` | `pathology.ihc_control_set` | LAB_ADMIN, LAB_DOCTOR, LAB_TECHNICIAN | Roles (task 15.2), section 10: LAB_DOCTOR, LAB_TECHNICIAN (SPEC «Pathology rights»; Z `Services/PathologyExtService.cs:131`); put on POST pathology/slides/{id}/control in task 29.6 |
| `PathologyCitoDiscrepancySet` | `pathology.cito_discrepancy_set` | LAB_ADMIN, LAB_DOCTOR | Roles (task 15.2), section 10: LAB_DOCTOR (SPEC «Pathology rights»; Z `Services/PathologyExtService.cs:144`); put on POST pathology/cases/{id}/cito-discrepancy in task 29.6 |
| `PathologyBlockSendOut` | `pathology.block_send_out` | LAB_ADMIN, LAB_DOCTOR, LAB_TECHNICIAN | Roles (task 15.2), section 10: LAB_DOCTOR, LAB_TECHNICIAN (SPEC «Pathology rights»; Z `Services/PathologyExtService.cs:203`); put on POST pathology/blocks/{id}/send-out in task 29.6 |
| `PathologySendOutReturn` | `pathology.send_out_return` | LAB_ADMIN, LAB_DOCTOR | Roles (task 15.2), section 10: LAB_DOCTOR (SPEC «Pathology rights»; Z `Services/PathologyExtService.cs:247`); put on POST pathology/send-outs/{id}/return in task 29.6 |
| `PathologySendOutCancel` | `pathology.send_out_cancel` | LAB_ADMIN, LAB_DOCTOR, LAB_TECHNICIAN | Roles (task 15.2), section 10: LAB_DOCTOR, LAB_TECHNICIAN (SPEC «Pathology rights»; Z `Services/PathologyExtService.cs:274`); put on POST pathology/send-outs/{id}/cancel in task 29.6 |
| `PathologyDeviceEdit` | `pathology.device_edit` | LAB_ADMIN, LAB_DOCTOR | Roles (task 15.2), section 10: LAB_DOCTOR (SPEC «Pathology rights»; ТЗ §27.6; Z `Services/PathologyExtService.cs:166`); put on POST pathology/devices and PUT pathology/devices/{id} in task 29.6 |
| `GuideRead` | `guide.read` | LAB_ADMIN, LAB_DOCTOR, LAB_TECHNICIAN, PHLEBOTOMIST, LOGISTICS_COURIER, REGISTRAR | Roles (task 15.2), section 11: «All roles» (Z `tests/MedLink.LIS.Tests/Api/GuideRolesApiTests.cs:68-69`); put on GET guide/apps/{appCode}/catalog, scenarios/{id}/play, media/{id}, presentations, presentations/{code}/{kind}, progress/me in task 30.2 |
| `GuideProgressSave` | `guide.progress_save` | LAB_ADMIN, LAB_DOCTOR, LAB_TECHNICIAN, PHLEBOTOMIST, LOGISTICS_COURIER, REGISTRAR | Roles (task 15.2), section 11: «All roles»; put on POST guide/progress in task 30.2 |
| `GuideAnchorReport` | `guide.anchor_report` | LAB_ADMIN, LAB_DOCTOR, LAB_TECHNICIAN, PHLEBOTOMIST, LOGISTICS_COURIER, REGISTRAR | Roles (task 15.2), section 11: «All roles»; put on POST guide/anchor-reports in task 30.2 |
| `GuideEditorRead` | `guide.editor_read` | LAB_ADMIN | Roles (task 15.2), section 11: «—» (RP §8 «Конструктор інструкцій — лише адміністратор»); put on GET guide/apps/{appCode}/tree, scenarios/{id}, scenarios/{id}/export, apps/{appCode}/sets, apps/{appCode}/anchors, apps/{appCode}/anchors/health in task 30.2 |
| `GuideAppSave` | `guide.app_save` | LAB_ADMIN | Roles (task 15.2), section 11: «—»; put on POST guide/apps in task 30.2 |
| `GuideFolderCreate` | `guide.folder_create` | LAB_ADMIN | Roles (task 15.2), section 11: «—»; put on POST guide/folders in task 30.2 |
| `GuideFolderUpdate` | `guide.folder_update` | LAB_ADMIN | Roles (task 15.2), section 11: «—»; put on PUT guide/folders/{id} in task 30.2 |
| `GuideFolderDelete` | `guide.folder_delete` | LAB_ADMIN | Roles (task 15.2), section 11: «—»; put on DELETE guide/folders/{id} in task 30.2 |
| `GuideFolderMove` | `guide.folder_move` | LAB_ADMIN | Roles (task 15.2), section 11: «—»; put on POST guide/folders/{id}/move in task 30.2 |
| `GuideScenarioCreate` | `guide.scenario_create` | LAB_ADMIN | Roles (task 15.2), section 11: «—»; put on POST guide/scenarios in task 30.2 |
| `GuideScenarioUpdate` | `guide.scenario_update` | LAB_ADMIN | Roles (task 15.2), section 11: «—»; put on PUT guide/scenarios/{id} in task 30.2 |
| `GuideScenarioDelete` | `guide.scenario_delete` | LAB_ADMIN | Roles (task 15.2), section 11: «—»; put on DELETE guide/scenarios/{id} in task 30.2 |
| `GuideScenarioDuplicate` | `guide.scenario_duplicate` | LAB_ADMIN | Roles (task 15.2), section 11: «—»; put on POST guide/scenarios/{id}/duplicate in task 30.2 |
| `GuideStepsReplace` | `guide.steps_replace` | LAB_ADMIN | Roles (task 15.2), section 11: «—»; put on PUT guide/scenarios/{id}/steps in task 30.2 |
| `GuideVariablesReplace` | `guide.variables_replace` | LAB_ADMIN | Roles (task 15.2), section 11: «—»; put on PUT guide/scenarios/{id}/variables in task 30.2 |
| `GuideScenarioPublish` | `guide.scenario_publish` | LAB_ADMIN | Roles (task 15.2), section 11: «—»; put on POST guide/scenarios/{id}/publish in task 30.2 |
| `GuideScenarioUnpublish` | `guide.scenario_unpublish` | LAB_ADMIN | Roles (task 15.2), section 11: «—»; put on POST guide/scenarios/{id}/unpublish in task 30.2 |
| `GuideImport` | `guide.import` | LAB_ADMIN | Roles (task 15.2), section 11: «—»; put on POST guide/apps/{appCode}/import in task 30.2 |
| `GuideSetCreate` | `guide.set_create` | LAB_ADMIN | Roles (task 15.2), section 11: «—»; put on POST guide/sets in task 30.2 |
| `GuideSetUpdate` | `guide.set_update` | LAB_ADMIN | Roles (task 15.2), section 11: «—»; put on PUT guide/sets/{id} in task 30.2 |
| `GuideSetDelete` | `guide.set_delete` | LAB_ADMIN | Roles (task 15.2), section 11: «—»; put on DELETE guide/sets/{id} in task 30.2 |
| `GuideSetItemsReplace` | `guide.set_items_replace` | LAB_ADMIN | Roles (task 15.2), section 11: «—»; put on PUT guide/sets/{id}/items in task 30.2 |
| `GuideAnchorUpdate` | `guide.anchor_update` | LAB_ADMIN | Roles (task 15.2), section 11: «—»; put on PUT guide/anchors/{id} in task 30.2 |
| `GuideAnchorReportAccept` | `guide.anchor_report_accept` | LAB_ADMIN | Roles (task 15.2), section 11: «—»; put on POST guide/anchor-reports/{id}/accept in task 30.2 |
| `GuideMediaUpload` | `guide.media_upload` | LAB_ADMIN | Roles (task 15.2), section 11: «—»; put on POST guide/media in task 30.2 |
