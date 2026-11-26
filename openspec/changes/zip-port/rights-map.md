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

## Roles (task 15.4: rights map v3)

Source of truth for rights and roles: the returned rights map `Права_ЛІС_MedLink_v3.xlsx` (редакція v3, 24.11.2026; user, prompt-logs/2026-11-25-rights-map-15-4.md entries 3, 17 "r64: the feedback i gave you on the rights map is the source of truth"). The earlier task 15.2 assignments are replaced by it.

| Code | Role (rights map) | Basis of the code |
|---|---|---|
| LAB_ADMIN | Адміністратор лабораторії | existing |
| LAB_DOCTOR | Лікар-лаборант / завідувач КДЛ | existing; caption renamed in place from «Лікар-лаборант / завідувач» |
| PATHOLOGIST | Лікар-патологоанатом | new; code by R48 (entry 4: translated and shortened), for the user's check |
| LAB_TECHNICIAN | Фельдшер-лаборант | existing |
| HISTOTECHNICIAN | Лаборант-гістолог | new; code by R48 (entry 4: translated and shortened), for the user's check |
| PHLEBOTOMIST | Медсестра пункту забору | existing |
| SENIOR_NURSE | Старша медсестра | new; code by R48 (entry 4: translated and shortened), for the user's check |
| COURIER | Кур'єр | R49 (entry 4: "the roles are LOGISTICS_MAN and COURIER"); replaces LOGISTICS_COURIER «Кур'єр / логіст» with LOGISTICS_MAN |
| LOGISTICS_MAN | Логіст | R49 (entry 4); replaces LOGISTICS_COURIER with COURIER |
| REGISTRAR | Реєстратор | existing |
| PATHOLOGY_REGISTRAR | Реєстратор прийому патоморфології | new; code by R48 (entry 4: translated and shortened), for the user's check |
| FINANCIER | Фінансист | new; code by R48 (entry 4: translated and shortened), for the user's check |

- LAB_ADMIN holds every right except the clinical signing rights (rights map «Інструкція» item 5, rows 98, 100, 106, 107, 177, 178; row 106 is removed from the module, «Рішення» sheet «Кожен користувач — власний КЕП»).
- An employee may hold several roles and has the rights of each (R58, entry 10; R72, entry 23); no role means no LIS access («Рішення» sheet «Роль обов'язкова»).
- «Старша медсестра» also holds every right of «Медсестра пункту забору» (R67, entry 18). COURIER and LOGISTICS_MAN both hold the 16 rights «Кур'єр / логіст» held among the rights not in the rights map (R61, entry 18). FINANCIER holds «Перегляд замовлень» (R70, entry 19). The other rights not in the rights map keep their roles and are listed for the user's review.

### 1. Налаштування клініки та платформа

| Right | Roles | Source |
|---|---|---|
| `ClinicProfilesRead` | LAB_ADMIN | rights map v3, 24.11.2026, row 1 («Рішення» columns) |
| `ClinicProfileApply` | LAB_ADMIN | rights map v3, 24.11.2026, row 2 («Рішення» columns) |
| `TenantContextRead` | LAB_ADMIN, LAB_DOCTOR, PATHOLOGIST, LAB_TECHNICIAN, HISTOTECHNICIAN, PHLEBOTOMIST, SENIOR_NURSE, COURIER, LOGISTICS_MAN, REGISTRAR, PATHOLOGY_REGISTRAR, FINANCIER | rights map v3, 24.11.2026, row 3 («Рішення» columns); SENIOR_NURSE also by R67 (every right of PHLEBOTOMIST; plan step 2); «Коментар»: «Загальне право всіх співробітників — додано новим ролям.» (recorded, not implemented) |
| `PortalLinkIssue` | LAB_ADMIN, LAB_DOCTOR, PHLEBOTOMIST, SENIOR_NURSE, REGISTRAR | rights map v3, 24.11.2026, row 4 («Рішення» columns); SENIOR_NURSE also by R67 (every right of PHLEBOTOMIST; plan step 2); condition not implemented (sheet «Умови», agreed/not agreed empty): Реєстратор, Медсестра пункту забору — «Лише для замовлення у статусі RELEASED (результати видано)» (Перевірка статусу); «Коментар»: «Посилання на кабінет пацієнта = доступ до результатів; за ТЗ 3.2 видача — реєстратура/медсестра. Фельдшеру-лаборанту не потрібне.» (recorded, not implemented) |

### 2. Довідники

| Right | Roles | Source |
|---|---|---|
| `DictionariesRead` | LAB_ADMIN, LAB_DOCTOR, PATHOLOGIST, LAB_TECHNICIAN, HISTOTECHNICIAN, PHLEBOTOMIST, SENIOR_NURSE, COURIER, LOGISTICS_MAN, REGISTRAR, PATHOLOGY_REGISTRAR, FINANCIER | rights map v3, 24.11.2026, row 5 («Рішення» columns); SENIOR_NURSE also by R67 (every right of PHLEBOTOMIST; plan step 2); «Коментар»: «Загальне право всіх співробітників — додано новим ролям.» (recorded, not implemented) |

### 3. Результати та якість

| Right | Roles | Source |
|---|---|---|
| `OrderRecalculate` | LAB_ADMIN, LAB_DOCTOR, LAB_TECHNICIAN | rights map v3, 24.11.2026, row 6 («Рішення» columns) |
| `OrderTestAcceptAttempt` | LAB_ADMIN, LAB_DOCTOR, LAB_TECHNICIAN | rights map v3, 24.11.2026, row 7 («Рішення» columns) |
| `CalibrationsRead` | LAB_ADMIN, LAB_DOCTOR, LAB_TECHNICIAN | rights map v3, 24.11.2026, row 8 («Рішення» columns) |
| `CalibrationCreate` | LAB_ADMIN, LAB_DOCTOR, LAB_TECHNICIAN | rights map v3, 24.11.2026, row 9 («Рішення» columns) |
| `CalibrationUpdate` | LAB_ADMIN, LAB_DOCTOR, LAB_TECHNICIAN | rights map v3, 24.11.2026, row 10 («Рішення» columns); condition not implemented (sheet «Умови», agreed/not agreed empty): Фельдшер-лаборант — «Лише власні записи калібрування, до затвердження» (Автор запису) |
| `CalibrationDelete` | LAB_ADMIN, LAB_DOCTOR | rights map v3, 24.11.2026, row 11 («Рішення» columns) |
| `CriticalAlertsRead` | LAB_ADMIN, LAB_DOCTOR, LAB_TECHNICIAN, SENIOR_NURSE | rights map v3, 24.11.2026, row 12 («Рішення» columns); «Коментар»: «Старша медсестра — ланка ескалації критичних результатів (FR-GAP-020).» (recorded, not implemented) |
| `CriticalAlertsRun` | LAB_ADMIN, LAB_DOCTOR, SENIOR_NURSE | rights map v3, 24.11.2026, row 13 («Рішення» columns); condition not implemented (sheet «Умови», agreed/not agreed empty): Старша медсестра — «Лише результати, що не підтверджені лікарем за N хв, і лише свого відділення» (Перевірка статусу); «Коментар»: «Ескалацію критичних результатів веде лікар/завідувач (FR-GAP-020); лише адміністратору — замало. Старша медсестра — ланка ескалації критичних результатів (FR-GAP-020).» (recorded, not implemented) |
| `PatientDuplicatesRead` | LAB_ADMIN, LAB_DOCTOR, LAB_TECHNICIAN, PHLEBOTOMIST, SENIOR_NURSE, REGISTRAR | rights map v3, 24.11.2026, row 14 («Рішення» columns); SENIOR_NURSE also by R67 (every right of PHLEBOTOMIST; plan step 2); «Коментар»: «Медсестра теж реєструє замовлення (ТЗ 3.2, 4.1) — має бачити можливі дублікати.» (recorded, not implemented) |
| `PatientConsentsRead` | LAB_ADMIN, LAB_DOCTOR, LAB_TECHNICIAN, PHLEBOTOMIST, SENIOR_NURSE, REGISTRAR | rights map v3, 24.11.2026, row 15 («Рішення» columns); SENIOR_NURSE also by R67 (every right of PHLEBOTOMIST; plan step 2) |
| `PatientConsentSet` | LAB_ADMIN, PHLEBOTOMIST, SENIOR_NURSE, REGISTRAR | rights map v3, 24.11.2026, row 16 («Рішення» columns); SENIOR_NURSE also by R67 (every right of PHLEBOTOMIST; plan step 2); condition not implemented (sheet «Умови», agreed/not agreed empty): Медсестра пункту забору, Реєстратор — «Лише для пацієнта поточного замовлення; зміна — з підписом пацієнта» (Контекст); «Коментар»: «Згоду фіксують при реєстрації/заборі (FR-GAP-003). Лікар-лаборант і фельдшер не змінюють згоду пацієнта.» (recorded, not implemented) |
| `SopsRead` | LAB_ADMIN, LAB_DOCTOR, LAB_TECHNICIAN | rights map v3, 24.11.2026, row 17 («Рішення» columns) |
| `SopCreate` | LAB_ADMIN, LAB_DOCTOR | rights map v3, 24.11.2026, row 18 («Рішення» columns); condition not implemented (sheet «Умови», agreed/not agreed empty): Лікар-лаборант / завідувач КДЛ — «Автор версії СОП ≠ той, хто вводить у дію (№19)» (Розділення обов'язків) |
| `SopActivate` | LAB_ADMIN, LAB_DOCTOR | rights map v3, 24.11.2026, row 19 («Рішення» columns) |
| `SopsForScreenRead` | LAB_ADMIN, LAB_DOCTOR, PATHOLOGIST, LAB_TECHNICIAN, HISTOTECHNICIAN, PHLEBOTOMIST, SENIOR_NURSE, COURIER, LOGISTICS_MAN, REGISTRAR, PATHOLOGY_REGISTRAR, FINANCIER | rights map v3, 24.11.2026, row 20 («Рішення» columns); SENIOR_NURSE also by R67 (every right of PHLEBOTOMIST; plan step 2); «Коментар»: «Загальне право всіх співробітників — додано новим ролям.» (recorded, not implemented) |
| `SopAcknowledge` | LAB_ADMIN, LAB_DOCTOR, PATHOLOGIST, LAB_TECHNICIAN, HISTOTECHNICIAN, PHLEBOTOMIST, SENIOR_NURSE, COURIER, LOGISTICS_MAN, REGISTRAR, PATHOLOGY_REGISTRAR, FINANCIER | rights map v3, 24.11.2026, row 21 («Рішення» columns); SENIOR_NURSE also by R67 (every right of PHLEBOTOMIST; plan step 2); «Коментар»: «Загальне право всіх співробітників — додано новим ролям.» (recorded, not implemented) |
| `SopAcknowledgementsRead` | LAB_ADMIN, LAB_DOCTOR | rights map v3, 24.11.2026, row 22 («Рішення» columns) |
| `CompetenciesRead` | LAB_ADMIN, LAB_DOCTOR, LAB_TECHNICIAN | rights map v3, 24.11.2026, row 23 («Рішення» columns) |
| `CompetencyGrant` | LAB_ADMIN, LAB_DOCTOR | rights map v3, 24.11.2026, row 24 («Рішення» columns); condition not implemented (sheet «Умови», agreed/not agreed empty): Лікар-лаборант / завідувач КДЛ — «Не можна надати допуск самому собі» (Розділення обов'язків) |
| `CompetencyRevoke` | LAB_ADMIN, LAB_DOCTOR | rights map v3, 24.11.2026, row 25 («Рішення» columns) |
| `PatientMergePreview` | LAB_ADMIN | rights map v3, 24.11.2026, row 26 («Рішення» columns) |
| `PatientMerge` | LAB_ADMIN | rights map v3, 24.11.2026, row 27 («Рішення» columns) |
| `PatientMergesRead` | LAB_ADMIN, LAB_DOCTOR, REGISTRAR | rights map v3, 24.11.2026, row 28 («Рішення» columns) |
| `BiobankRetrieve` | LAB_ADMIN, LAB_DOCTOR, LAB_TECHNICIAN | rights map v3, 24.11.2026, row 29 («Рішення» columns) |
| `BiobankDisposalActRead` | LAB_ADMIN, LAB_DOCTOR, LAB_TECHNICIAN | rights map v3, 24.11.2026, row 30 («Рішення» columns) |
| `ReagentConsumptionRead` | LAB_ADMIN, LAB_DOCTOR, LAB_TECHNICIAN | rights map v3, 24.11.2026, row 31 («Рішення» columns) |

### 4. Преаналітика та логістика

| Right | Roles | Source |
|---|---|---|
| `SampleExternalBarcodeBind` | LAB_ADMIN, LAB_DOCTOR, LAB_TECHNICIAN, PHLEBOTOMIST, SENIOR_NURSE, REGISTRAR | rights map v3, 24.11.2026, row 32 («Рішення» columns); SENIOR_NURSE also by R67 (every right of PHLEBOTOMIST; plan step 2) |
| `SampleExternalBarcodeUnbind` | LAB_ADMIN, LAB_DOCTOR, LAB_TECHNICIAN, PHLEBOTOMIST, SENIOR_NURSE, REGISTRAR | rights map v3, 24.11.2026, row 33 («Рішення» columns); SENIOR_NURSE also by R67 (every right of PHLEBOTOMIST; plan step 2) |
| `PreanalyticsRead` | LAB_ADMIN, LAB_DOCTOR, LAB_TECHNICIAN, PHLEBOTOMIST, SENIOR_NURSE, COURIER, LOGISTICS_MAN | rights map v3, 24.11.2026, row 34 («Рішення» columns); SENIOR_NURSE also by R67 (every right of PHLEBOTOMIST; plan step 2); condition not implemented (sheet «Умови», agreed/not agreed empty): Кур'єр, Логіст, Медсестра пункту забору — «Кур'єр — лише свої маршрути; медсестра — маршрути свого пункту; логіст — усі» (Свої дані / підрозділ); «Коментар»: «Кур'єр має право сканувати контрольну точку (№39), медсестра — призначати маршрут (№38), фельдшер приймає проби, але ніхто з них не бачить преаналітики/маршрутів. Дати перегляд (кур'єру — лише власні маршрути, медсестрі — свій пункт). Додано перегляд: роль має дію в цьому розділі, але не бачила екран.» (recorded, not implemented) |
| `CourierRouteCreate` | LAB_ADMIN, LOGISTICS_MAN | rights map v3, 24.11.2026, row 35 («Рішення» columns); «Коментар»: «Маршрути кур'єрів планує логіст (роль розділено 24.11).» (recorded, not implemented) |
| `CourierRouteUpdate` | LAB_ADMIN, LOGISTICS_MAN | rights map v3, 24.11.2026, row 36 («Рішення» columns); «Коментар»: «Маршрути кур'єрів планує логіст (роль розділено 24.11).» (recorded, not implemented) |
| `CourierRouteDelete` | LAB_ADMIN, LOGISTICS_MAN | rights map v3, 24.11.2026, row 37 («Рішення» columns); «Коментар»: «Маршрути кур'єрів планує логіст (роль розділено 24.11).» (recorded, not implemented) |
| `ManifestRouteAssign` | LAB_ADMIN, PHLEBOTOMIST, SENIOR_NURSE, LOGISTICS_MAN | rights map v3, 24.11.2026, row 38 («Рішення» columns); SENIOR_NURSE also by R67 (every right of PHLEBOTOMIST; plan step 2); «Коментар»: «Маніфест на маршрут призначає логіст і медсестра пункту; кур'єр лише виконує маршрут.» (recorded, not implemented) |
| `CourierCheckpointScan` | LAB_ADMIN, PHLEBOTOMIST, SENIOR_NURSE, COURIER | rights map v3, 24.11.2026, row 39 («Рішення» columns); SENIOR_NURSE also by R67 (every right of PHLEBOTOMIST; plan step 2); condition not implemented (sheet «Умови», agreed/not agreed empty): Кур'єр — «Сканувати лише точки свого маршруту» (Свої дані) |
| `TransportContainersRead` | LAB_ADMIN, LAB_DOCTOR, LAB_TECHNICIAN, PHLEBOTOMIST, SENIOR_NURSE, COURIER, LOGISTICS_MAN, REGISTRAR | rights map v3, 24.11.2026, row 40 («Рішення» columns); SENIOR_NURSE also by R67 (every right of PHLEBOTOMIST; plan step 2); «Коментар»: «Додано перегляд: роль має дію в цьому розділі, але не бачила екран.» (recorded, not implemented) |
| `ContainerTypeCreate` | LAB_ADMIN, LOGISTICS_MAN | rights map v3, 24.11.2026, row 41 («Рішення» columns); «Коментар»: «Типи тари — довідник логістики, веде логіст.» (recorded, not implemented) |
| `ContainerTypeUpdate` | LAB_ADMIN, LOGISTICS_MAN | rights map v3, 24.11.2026, row 42 («Рішення» columns); «Коментар»: «Типи тари — довідник логістики, веде логіст.» (recorded, not implemented) |
| `ContainerTypeDelete` | LAB_ADMIN, LOGISTICS_MAN | rights map v3, 24.11.2026, row 43 («Рішення» columns); «Коментар»: «Типи тари — довідник логістики, веде логіст.» (recorded, not implemented) |
| `ContainerCreate` | LAB_ADMIN, LAB_TECHNICIAN, PHLEBOTOMIST, SENIOR_NURSE, COURIER, REGISTRAR | rights map v3, 24.11.2026, row 44 («Рішення» columns); SENIOR_NURSE also by R67 (every right of PHLEBOTOMIST; plan step 2); condition not implemented (sheet «Умови», agreed/not agreed empty): Медсестра пункту забору, Кур'єр, Реєстратор, Фельдшер-лаборант — «Контейнери лише свого пункту забору / підрозділу (№44–49)» (Підрозділ) |
| `ContainerDelete` | LAB_ADMIN, LAB_TECHNICIAN, PHLEBOTOMIST, SENIOR_NURSE | rights map v3, 24.11.2026, row 45 («Рішення» columns); SENIOR_NURSE also by R67 (every right of PHLEBOTOMIST; plan step 2); condition not implemented (sheet «Умови», agreed/not agreed empty): Фельдшер-лаборант, Медсестра пункту забору — «Видалити лише порожній або ще не відправлений контейнер» (Перевірка статусу); «Коментар»: «Видаляти лише порожній/ще не відправлений контейнер. Кур'єру та реєстратору видалення не потрібне.» (recorded, not implemented) |
| `ContainerPack` | LAB_ADMIN, LAB_TECHNICIAN, PHLEBOTOMIST, SENIOR_NURSE, COURIER, REGISTRAR | rights map v3, 24.11.2026, row 46 («Рішення» columns); SENIOR_NURSE also by R67 (every right of PHLEBOTOMIST; plan step 2) |
| `ContainerUnpack` | LAB_ADMIN, LAB_TECHNICIAN, PHLEBOTOMIST, SENIOR_NURSE, COURIER, REGISTRAR | rights map v3, 24.11.2026, row 47 («Рішення» columns); SENIOR_NURSE also by R67 (every right of PHLEBOTOMIST; plan step 2) |
| `ContainerSeal` | LAB_ADMIN, LAB_TECHNICIAN, PHLEBOTOMIST, SENIOR_NURSE, COURIER, REGISTRAR | rights map v3, 24.11.2026, row 48 («Рішення» columns); SENIOR_NURSE also by R67 (every right of PHLEBOTOMIST; plan step 2) |
| `ContainerDispatch` | LAB_ADMIN, LAB_TECHNICIAN, PHLEBOTOMIST, SENIOR_NURSE, COURIER, REGISTRAR | rights map v3, 24.11.2026, row 49 («Рішення» columns); SENIOR_NURSE also by R67 (every right of PHLEBOTOMIST; plan step 2) |
| `ContainerReceive` | LAB_ADMIN, LAB_TECHNICIAN | rights map v3, 24.11.2026, row 50 («Рішення» columns); «Коментар»: «Приймання — LAB_TECHNICIAN (ТЗ 4.3). Кур'єр не може «прийняти» власну доставку (конфлікт інтересів); реєстратор не працює з логістикою.» (recorded, not implemented) |
| `ContainerReturn` | LAB_ADMIN, LAB_TECHNICIAN, COURIER | rights map v3, 24.11.2026, row 51 («Рішення» columns); «Коментар»: «Повернення тари — лабораторія/кур'єр; реєстратору не потрібне.» (recorded, not implemented) |
| `ContainerMarkLost` | LAB_ADMIN, LAB_DOCTOR, LAB_TECHNICIAN, LOGISTICS_MAN | rights map v3, 24.11.2026, row 52 («Рішення» columns); condition not implemented (sheet «Умови», agreed/not agreed empty): Фельдшер-лаборант, Лікар-лаборант / завідувач КДЛ — «Не може позначити той, хто відправляв або перевозив контейнер» (Розділення обов'язків); «Коментар»: «Позначка «втрачено» — інцидент (CAPA). Не повинен ставити той, хто перевозив (кур'єр) чи відправляв; фіксує лабораторія, завідувач бачить. Втрату контейнера фіксує логіст або лабораторія — не той, хто перевозив.» (recorded, not implemented) |

### 5. Звіти та сповіщення

| Right | Roles | Source |
|---|---|---|
| `ReportArchiveCreate` | LAB_ADMIN, LAB_DOCTOR, LAB_TECHNICIAN | rights map v3, 24.11.2026, row 53 («Рішення» columns) |
| `ReportTemplatesRead` | LAB_ADMIN, LAB_DOCTOR, LAB_TECHNICIAN | rights map v3, 24.11.2026, row 54 («Рішення» columns) |
| `ReportTemplateCreate` | LAB_ADMIN | rights map v3, 24.11.2026, row 55 («Рішення» columns) |
| `ReportTemplateUpdate` | LAB_ADMIN | rights map v3, 24.11.2026, row 56 («Рішення» columns) |
| `ReportTemplateActivate` | LAB_ADMIN | rights map v3, 24.11.2026, row 57 («Рішення» columns) |
| `ReportTemplateDelete` | LAB_ADMIN | rights map v3, 24.11.2026, row 58 («Рішення» columns) |
| `BloodGroupJournalRead` | LAB_ADMIN, LAB_DOCTOR, LAB_TECHNICIAN, REGISTRAR | rights map v3, 24.11.2026, row 59 («Рішення» columns) |
| `SectionJournalExport` | LAB_ADMIN, LAB_DOCTOR, LAB_TECHNICIAN | rights map v3, 24.11.2026, row 60 («Рішення» columns); condition not implemented (sheet «Умови», agreed/not agreed empty): Лікар-лаборант / завідувач КДЛ, Фельдшер-лаборант — «Експорт журналу лише свого відділення (FR-SEC)» (Підрозділ) |
| `StatDailyRebuild` | LAB_ADMIN, LAB_DOCTOR | rights map v3, 24.11.2026, row 61 («Рішення» columns); «Коментар»: «Перерахунок добової статистики — службова/важка операція; кур'єру, медсестрі, реєстратору й фельдшеру не потрібна (бажано — лише фонове завдання).» (recorded, not implemented) |
| `NotificationsRead` | LAB_ADMIN, LAB_DOCTOR, REGISTRAR | rights map v3, 24.11.2026, row 62 («Рішення» columns) |
| `NotificationRetry` | LAB_ADMIN, LAB_DOCTOR, REGISTRAR | rights map v3, 24.11.2026, row 63 («Рішення» columns) |
| `NotificationsRun` | LAB_ADMIN | rights map v3, 24.11.2026, row 64 («Рішення» columns) |
| `NotificationChannelSet` | LAB_ADMIN | rights map v3, 24.11.2026, row 65 («Рішення» columns) |

### 6. Інтеграція з МІС

| Right | Roles | Source |
|---|---|---|
| `MisCatalogRead` | LAB_ADMIN, LAB_DOCTOR, LAB_TECHNICIAN | rights map v3, 24.11.2026, row 66 («Рішення» columns) |
| `InterventionsSync` | LAB_ADMIN | rights map v3, 24.11.2026, row 67 («Рішення» columns) |
| `InterventionMapEdit` | LAB_ADMIN | rights map v3, 24.11.2026, row 68 («Рішення» columns) |
| `InterventionMapDelete` | LAB_ADMIN | rights map v3, 24.11.2026, row 69 («Рішення» columns) |
| `AnalyzerServicesEdit` | LAB_ADMIN, LAB_DOCTOR | rights map v3, 24.11.2026, row 70 («Рішення» columns) |
| `AnalyzerServicesPrefill` | LAB_ADMIN, LAB_DOCTOR | rights map v3, 24.11.2026, row 71 («Рішення» columns) |
| `AnalyzerServicesImport` | LAB_ADMIN, LAB_DOCTOR | rights map v3, 24.11.2026, row 72 («Рішення» columns) |
| `AnalyzerServiceCardEdit` | LAB_ADMIN, LAB_DOCTOR | rights map v3, 24.11.2026, row 73 («Рішення» columns) |
| `MisServiceCatalogRead` | LAB_ADMIN, LAB_DOCTOR, LAB_TECHNICIAN, PHLEBOTOMIST, SENIOR_NURSE, REGISTRAR | rights map v3, 24.11.2026, row 74 («Рішення» columns); SENIOR_NURSE also by R67 (every right of PHLEBOTOMIST; plan step 2) |
| `MisReferralCreate` | LAB_ADMIN, LAB_DOCTOR, LAB_TECHNICIAN, PHLEBOTOMIST, SENIOR_NURSE, REGISTRAR | rights map v3, 24.11.2026, row 75 («Рішення» columns); SENIOR_NURSE also by R67 (every right of PHLEBOTOMIST; plan step 2); «Коментар»: «Прийом направлень — REGISTRAR, PHLEBOTOMIST, LAB_TECHNICIAN (ТЗ 4.1). Кур'єр не приймає направлення.» (recorded, not implemented) |
| `MisReferralsRead` | LAB_ADMIN, LAB_DOCTOR, LAB_TECHNICIAN, PHLEBOTOMIST, SENIOR_NURSE, REGISTRAR | rights map v3, 24.11.2026, row 76 («Рішення» columns); SENIOR_NURSE also by R67 (every right of PHLEBOTOMIST; plan step 2); «Коментар»: «Медсестра має право «Прийняти» (№75), але не бачить направлень — неузгодженість.» (recorded, not implemented) |
| `MisReferralCancel` | LAB_ADMIN, LAB_DOCTOR | rights map v3, 24.11.2026, row 77 («Рішення» columns); condition not implemented (sheet «Умови», agreed/not agreed empty): Лікар-лаборант / завідувач КДЛ — «Реєстратор (якщо дати) — лише тести у статусі PENDING; у роботі — лікар (FR-MIS-025)» (Перевірка статусу) |
| `MisReferralIndicatorsSet` | LAB_ADMIN, LAB_DOCTOR, LAB_TECHNICIAN, REGISTRAR | rights map v3, 24.11.2026, row 78 («Рішення» columns); condition not implemented (sheet «Умови», agreed/not agreed empty): Реєстратор, Фельдшер-лаборант — «Реєстратор — лише до забору; лаборант — дозамовлення з причиною (FR-SVA-015)» (Перевірка статусу); «Коментар»: «ТЗ дозволяє більше ролей: реєстратор (FR-REG-014, до забору), фельдшер/лікар (FR-SVA-015, дозамовлення з причиною).» (recorded, not implemented) |
| `DistributionRead` | LAB_ADMIN, LAB_DOCTOR, LAB_TECHNICIAN, REGISTRAR | rights map v3, 24.11.2026, row 79 («Рішення» columns) |
| `DistributionChange` | LAB_ADMIN, LAB_DOCTOR, LAB_TECHNICIAN | rights map v3, 24.11.2026, row 80 («Рішення» columns) |
| `DistributionAuto` | LAB_ADMIN, LAB_DOCTOR, LAB_TECHNICIAN | rights map v3, 24.11.2026, row 81 («Рішення» columns) |
| `DistributionConfirm` | LAB_ADMIN, LAB_DOCTOR, LAB_TECHNICIAN | rights map v3, 24.11.2026, row 82 («Рішення» columns) |
| `RoutingRead` | LAB_ADMIN, LAB_DOCTOR, LAB_TECHNICIAN | rights map v3, 24.11.2026, row 83 («Рішення» columns) |
| `OrderReroute` | LAB_ADMIN, LAB_DOCTOR, LAB_TECHNICIAN | rights map v3, 24.11.2026, row 84 («Рішення» columns) |
| `RoutingPreview` | LAB_ADMIN, LAB_DOCTOR, LAB_TECHNICIAN, PHLEBOTOMIST, SENIOR_NURSE, COURIER, REGISTRAR | rights map v3, 24.11.2026, row 85 («Рішення» columns); SENIOR_NURSE also by R67 (every right of PHLEBOTOMIST; plan step 2) |
| `OrderTestReroute` | LAB_ADMIN, LAB_DOCTOR, LAB_TECHNICIAN | rights map v3, 24.11.2026, row 86 («Рішення» columns) |
| `AnalyzerQueueReroute` | LAB_ADMIN, LAB_DOCTOR, LAB_TECHNICIAN | rights map v3, 24.11.2026, row 87 («Рішення» columns) |
| `MisEventsRead` | LAB_ADMIN, LAB_DOCTOR, REGISTRAR | rights map v3, 24.11.2026, row 88 («Рішення» columns) |
| `MisEventRetry` | LAB_ADMIN, LAB_DOCTOR, REGISTRAR | rights map v3, 24.11.2026, row 89 («Рішення» columns) |

### 7. ЕСОЗ

| Right | Roles | Source |
|---|---|---|
| `EhealthRead` | LAB_ADMIN, LAB_DOCTOR, PATHOLOGIST, PHLEBOTOMIST, SENIOR_NURSE, REGISTRAR | rights map v3, 24.11.2026, row 90 («Рішення» columns); SENIOR_NURSE also by R67 (every right of PHLEBOTOMIST; plan step 2); PATHOLOGIST also by R81 ("r81: a.", prompt-logs/2026-11-25-rights-map-15-4-b.md entry 6: the pathology conclusion signature reads the signer through this right); «Коментар»: «Рівень L1 ЕСОЗ дає перегляд статусів (21.13). Реєстратору, що видає результати, потрібен стан відправки. Додано перегляд: роль має дію в цьому розділі, але не бачила екран.» (recorded, not implemented) |
| `EhealthSessionLink` | LAB_ADMIN, LAB_DOCTOR, PHLEBOTOMIST, SENIOR_NURSE, REGISTRAR | rights map v3, 24.11.2026, row 91 («Рішення» columns); SENIOR_NURSE also by R67 (every right of PHLEBOTOMIST; plan step 2); condition not implemented (sheet «Умови», agreed/not agreed empty): Лікар-лаборант / завідувач КДЛ, Реєстратор, Медсестра пункту забору — «Рівень L2 лише через власний КЕП або 2FA; сесія ЕСОЗ не передається іншому (FR-SGN-004)» (Особистий підпис); «Коментар»: «Хто шукає е-направлення (№95–96), той має мати сесію ЕСОЗ — інакше пошук не працюватиме. Або підтвердити, що пошук іде через службову сесію закладу (Q-19). Реєстратор і медсестра мають власний КЕП (рішення 24.11).» (recorded, not implemented) |
| `EhealthSessionCallback` | LAB_ADMIN, LAB_DOCTOR, PHLEBOTOMIST, SENIOR_NURSE, REGISTRAR | rights map v3, 24.11.2026, row 92 («Рішення» columns); SENIOR_NURSE also by R67 (every right of PHLEBOTOMIST; plan step 2); «Коментар»: «Див. №91. Реєстратор і медсестра мають власний КЕП (рішення 24.11).» (recorded, not implemented) |
| `EhealthSessionRefresh` | LAB_ADMIN, LAB_DOCTOR, PHLEBOTOMIST, SENIOR_NURSE, REGISTRAR | rights map v3, 24.11.2026, row 93 («Рішення» columns); SENIOR_NURSE also by R67 (every right of PHLEBOTOMIST; plan step 2); «Коментар»: «Див. №91. Реєстратор і медсестра мають власний КЕП (рішення 24.11).» (recorded, not implemented) |
| `EhealthSessionLogout` | LAB_ADMIN, LAB_DOCTOR, PHLEBOTOMIST, SENIOR_NURSE, REGISTRAR | rights map v3, 24.11.2026, row 94 («Рішення» columns); SENIOR_NURSE also by R67 (every right of PHLEBOTOMIST; plan step 2); «Коментар»: «Див. №91. Реєстратор і медсестра мають власний КЕП (рішення 24.11).» (recorded, not implemented) |
| `EhealthReferralFind` | LAB_ADMIN, LAB_DOCTOR, LAB_TECHNICIAN, PHLEBOTOMIST, SENIOR_NURSE, REGISTRAR | rights map v3, 24.11.2026, row 95 («Рішення» columns); SENIOR_NURSE also by R67 (every right of PHLEBOTOMIST; plan step 2); «Коментар»: «Пошук е-направлення = доступ до персональних даних. Кур'єру не потрібен.» (recorded, not implemented) |
| `ReferralsRead` | LAB_ADMIN, LAB_DOCTOR, LAB_TECHNICIAN, PHLEBOTOMIST, SENIOR_NURSE, REGISTRAR | rights map v3, 24.11.2026, row 96 («Рішення» columns); SENIOR_NURSE also by R67 (every right of PHLEBOTOMIST; plan step 2) |
| `EhealthReportPrepare` | LAB_ADMIN, LAB_DOCTOR | rights map v3, 24.11.2026, row 97 («Рішення» columns) |
| `EhealthReportSubmit` | LAB_DOCTOR | rights map v3, 24.11.2026, row 98 («Рішення» columns); condition not implemented (sheet «Умови», agreed/not agreed empty): Лікар-лаборант / завідувач КДЛ — «Лише власним КЕП; ІПН сертифіката = ІПН співробітника; лише видані замовлення (FR-SGN-006)» (Особистий підпис); «Коментар»: «Адміністратор не отримує клінічних підписів (рішення від 24.11).» (recorded, not implemented) |
| `EhealthReportRetry` | LAB_ADMIN, LAB_DOCTOR | rights map v3, 24.11.2026, row 99 («Рішення» columns); condition not implemented (sheet «Умови», agreed/not agreed empty): Лікар-лаборант / завідувач КДЛ — «Повтор лише власного підписаного пакета (FR-SGN-008)» (Свої дані) |
| `EhealthReportAnnul` | LAB_DOCTOR | rights map v3, 24.11.2026, row 100 («Рішення» columns); «Коментар»: «Адміністратор не отримує клінічних підписів (рішення від 24.11).» (recorded, not implemented) |
| `EhealthReportAnnulPrepare` | LAB_ADMIN, LAB_DOCTOR | rights map v3, 24.11.2026, row 101 («Рішення» columns) |
| `EhealthReportMockSign` | LAB_ADMIN | rights map v3, 24.11.2026, row 102 («Рішення» columns); condition not implemented (sheet «Умови», agreed/not agreed empty): Адміністратор лабораторії — «Лише при Ehealth:Mode=Mock; у бойовому середовищі вимкнено» (Середовище); «Коментар»: «Тестовий підпис (Mock/Replay) — лише для Ehealth:Mode=Mock; у бойовому середовищі має бути вимкнений для всіх. Лікарю не давати.» (recorded, not implemented) |
| `EhealthSubmissionsRead` | LAB_ADMIN, LAB_DOCTOR | rights map v3, 24.11.2026, row 103 («Рішення» columns) |
| `EhealthSignQueuePrepare` | LAB_ADMIN, LAB_DOCTOR | rights map v3, 24.11.2026, row 104 («Рішення» columns) |
| `EhealthSignQueueSubmit` | LAB_ADMIN, LAB_DOCTOR | rights map v3, 24.11.2026, row 105 («Рішення» columns) |
| «ЕСОЗ: Підписати пачку серверним підписувачем» | — (removed with its endpoint `POST ehealth/sign-queue/sign`) | rights map v3, row 106 «Коментар» and «Рішення» sheet «Кожен користувач — власний КЕП» |
| `EhealthSignSessionStart` | LAB_DOCTOR | rights map v3, 24.11.2026, row 107 («Рішення» columns); «Коментар»: «Адміністратор не отримує клінічних підписів (рішення від 24.11).» (recorded, not implemented) |
| `EhealthSpecimensPrepare` | LAB_ADMIN, LAB_DOCTOR | rights map v3, 24.11.2026, row 108 («Рішення» columns) |
| `EhealthSpecimensSubmit` | LAB_ADMIN, LAB_DOCTOR | rights map v3, 24.11.2026, row 109 («Рішення» columns) |
| `EhealthOutboxRun` | LAB_ADMIN, LAB_DOCTOR | rights map v3, 24.11.2026, row 110 («Рішення» columns) |
| `EhealthOutboxTaskRetry` | LAB_ADMIN, LAB_DOCTOR | rights map v3, 24.11.2026, row 111 («Рішення» columns) |
| `EhealthOutboxTaskCancel` | LAB_ADMIN, LAB_DOCTOR | rights map v3, 24.11.2026, row 112 («Рішення» columns) |
| `ConclusionTemplatesRead` | LAB_ADMIN, LAB_DOCTOR, LAB_TECHNICIAN, PHLEBOTOMIST, SENIOR_NURSE, REGISTRAR | rights map v3, 24.11.2026, row 113 («Рішення» columns); SENIOR_NURSE also by R67 (every right of PHLEBOTOMIST; plan step 2) |
| `ConclusionTemplateEdit` | LAB_ADMIN, LAB_DOCTOR | rights map v3, 24.11.2026, row 114 («Рішення» columns); «Коментар»: «Шаблони висновку/інтерпретації ведуть лікарі (FR-GAP-013).» (recorded, not implemented) |
| `ConclusionTemplateDelete` | LAB_ADMIN, LAB_DOCTOR | rights map v3, 24.11.2026, row 115 («Рішення» columns); «Коментар»: «Див. №114.» (recorded, not implemented) |
| `OrderConclusionRead` | LAB_ADMIN, LAB_DOCTOR | rights map v3, 24.11.2026, row 116 («Рішення» columns) |
| `OrderConclusionSave` | LAB_ADMIN, LAB_DOCTOR | rights map v3, 24.11.2026, row 117 («Рішення» columns) |

### 8. Фінанси

| Right | Roles | Source |
|---|---|---|
| `PreauthRead` | LAB_ADMIN, PHLEBOTOMIST, SENIOR_NURSE, REGISTRAR, FINANCIER | rights map v3, 24.11.2026, row 118 («Рішення» columns); SENIOR_NURSE also by R67 (every right of PHLEBOTOMIST; plan step 2); «Коментар»: «Фінансист бачить погодження, щоб їх розглядати.» (recorded, not implemented) |
| `PreauthCreate` | LAB_ADMIN, PHLEBOTOMIST, SENIOR_NURSE, REGISTRAR | rights map v3, 24.11.2026, row 119 («Рішення» columns); SENIOR_NURSE also by R67 (every right of PHLEBOTOMIST; plan step 2); «Коментар»: «Запит страховій створює реєстратура/пункт забору. Лікарю-лаборанту фінанси не потрібні. Запит створює реєстратура/пункт забору.» (recorded, not implemented) |
| `PreauthApprove` | LAB_ADMIN, FINANCIER | rights map v3, 24.11.2026, row 120 («Рішення» columns); condition not implemented (sheet «Умови», agreed/not agreed empty): Фінансист — «Погоджує не той, хто створив запит» (Розділення обов'язків); «Коментар»: «Розділення обов'язків: хто створив запит, не повинен сам його погоджувати. Погодження фіксує реєстратор/адміністратор за відповіддю страхової; медсестрі й лікарю — ні. Погоджує фінансист — не той, хто створив запит (розділення обов'язків).» (recorded, not implemented) |
| `PreauthReject` | LAB_ADMIN, FINANCIER | rights map v3, 24.11.2026, row 121 («Рішення» columns); «Коментар»: «Див. №120.» (recorded, not implemented) |
| `PreauthCancel` | LAB_ADMIN, PHLEBOTOMIST, SENIOR_NURSE, REGISTRAR, FINANCIER | rights map v3, 24.11.2026, row 122 («Рішення» columns); SENIOR_NURSE also by R67 (every right of PHLEBOTOMIST; plan step 2); «Коментар»: «Лікарю-лаборанту не потрібне. Скасувати може автор запиту або фінансист.» (recorded, not implemented) |
| `PreauthApply` | LAB_ADMIN, PHLEBOTOMIST, SENIOR_NURSE, REGISTRAR | rights map v3, 24.11.2026, row 123 («Рішення» columns); SENIOR_NURSE also by R67 (every right of PHLEBOTOMIST; plan step 2); «Коментар»: «Лікарю-лаборанту не потрібне. Застосовує до замовлення реєстратура/пункт забору.» (recorded, not implemented) |
| `CashRead` | LAB_ADMIN, PHLEBOTOMIST, SENIOR_NURSE, REGISTRAR, FINANCIER | rights map v3, 24.11.2026, row 124 («Рішення» columns); SENIOR_NURSE also by R67 (every right of PHLEBOTOMIST; plan step 2); «Коментар»: «Фінансист контролює каси й передачі, касири (реєстратор, медсестра) працюють зі змінами.» (recorded, not implemented) |
| `CashRegisterEdit` | LAB_ADMIN, FINANCIER | rights map v3, 24.11.2026, row 125 («Рішення» columns); «Коментар»: «Налаштування каси — фінансист.» (recorded, not implemented) |
| `CashShiftOpen` | LAB_ADMIN, PHLEBOTOMIST, SENIOR_NURSE, REGISTRAR | rights map v3, 24.11.2026, row 126 («Рішення» columns); SENIOR_NURSE also by R67 (every right of PHLEBOTOMIST; plan step 2); condition not implemented (sheet «Умови», agreed/not agreed empty): Медсестра пункту забору, Реєстратор — «Відкрити/закрити лише власну зміну на своїй касі» (Свої дані); «Коментар»: «Каса — реєстратор і медсестра (касири).» (recorded, not implemented) |
| `CashShiftClose` | LAB_ADMIN, PHLEBOTOMIST, SENIOR_NURSE, REGISTRAR | rights map v3, 24.11.2026, row 127 («Рішення» columns); SENIOR_NURSE also by R67 (every right of PHLEBOTOMIST; plan step 2); «Коментар»: «Каса — реєстратор і медсестра (касири).» (recorded, not implemented) |
| `FiscalReceiptConfirm` | LAB_ADMIN, PHLEBOTOMIST, SENIOR_NURSE, REGISTRAR | rights map v3, 24.11.2026, row 128 («Рішення» columns); SENIOR_NURSE also by R67 (every right of PHLEBOTOMIST; plan step 2); «Коментар»: «Каса — реєстратор і медсестра (касири).» (recorded, not implemented) |
| `FiscalReceiptFail` | LAB_ADMIN, PHLEBOTOMIST, SENIOR_NURSE, REGISTRAR | rights map v3, 24.11.2026, row 129 («Рішення» columns); SENIOR_NURSE also by R67 (every right of PHLEBOTOMIST; plan step 2); «Коментар»: «Каса — реєстратор і медсестра (касири).» (recorded, not implemented) |
| `FiscalReceiptRetry` | LAB_ADMIN, PHLEBOTOMIST, SENIOR_NURSE, REGISTRAR | rights map v3, 24.11.2026, row 130 («Рішення» columns); SENIOR_NURSE also by R67 (every right of PHLEBOTOMIST; plan step 2); «Коментар»: «Каса — реєстратор і медсестра (касири).» (recorded, not implemented) |
| `FinanceExportCreate` | LAB_ADMIN, REGISTRAR | rights map v3, 24.11.2026, row 131 («Рішення» columns); «Коментар»: «Пакет формує реєстратор (касир).» (recorded, not implemented) |
| `FinanceExportMarkSent` | LAB_ADMIN, REGISTRAR | rights map v3, 24.11.2026, row 132 («Рішення» columns); «Коментар»: «Див. №131.» (recorded, not implemented) |
| `FinanceExportConfirm` | LAB_ADMIN, FINANCIER | rights map v3, 24.11.2026, row 133 («Рішення» columns); condition not implemented (sheet «Умови», agreed/not agreed empty): Фінансист — «Підтверджує не той, хто сформував пакет» (Розділення обов'язків); «Коментар»: «Реєстратор і формує пакет (№131), і підтверджує його — немає контролю «чотирьох очей». Підтвердження — адміністратор/бухгалтер. Підтверджує фінансист — не той, хто формував пакет.» (recorded, not implemented) |
| `FinanceExportCancel` | LAB_ADMIN, FINANCIER | rights map v3, 24.11.2026, row 134 («Рішення» columns); «Коментар»: «Скасування передачі — фінансист.» (recorded, not implemented) |
| `FinanceReportsRead` | LAB_ADMIN, LAB_DOCTOR, FINANCIER | rights map v3, 24.11.2026, row 135 («Рішення» columns); «Коментар»: «Фінансові звіти — фінансист і завідувач.» (recorded, not implemented) |
| `PerformerSettlementsRead` | LAB_ADMIN, LAB_DOCTOR, FINANCIER | rights map v3, 24.11.2026, row 136 («Рішення» columns); «Коментар»: «Розрахунки — фінансист, якість виконавців — завідувач.» (recorded, not implemented) |
| `PerformerInvoiceCreate` | LAB_ADMIN, FINANCIER | rights map v3, 24.11.2026, row 137 («Рішення» columns); «Коментар»: «Рахунки виконавців веде фінансист.» (recorded, not implemented) |
| `PerformerInvoiceReconcile` | LAB_ADMIN, FINANCIER | rights map v3, 24.11.2026, row 138 («Рішення» columns); «Коментар»: «Звірку робить фінансист.» (recorded, not implemented) |
| `PerformerInvoiceResolve` | LAB_ADMIN, LAB_DOCTOR | rights map v3, 24.11.2026, row 139 («Рішення» columns); «Коментар»: «Розбіжність приймає завідувач — друга пара очей перед оплатою.» (recorded, not implemented) |
| `PerformerInvoicePay` | LAB_ADMIN, FINANCIER | rights map v3, 24.11.2026, row 140 («Рішення» columns); condition not implemented (sheet «Умови», agreed/not agreed empty): Фінансист — «Лише після звірки (№138) і прийняття розбіжності (№139); не той, хто зареєстрував рахунок» (Розділення обов'язків); «Коментар»: «Та сама роль реєструє, звіряє і оплачує рахунок. Оплату відокремити від реєстрації/звірки. Оплачує фінансист після звірки й прийняття розбіжності.» (recorded, not implemented) |
| `PerformerInvoiceCancel` | LAB_ADMIN, FINANCIER | rights map v3, 24.11.2026, row 141 («Рішення» columns); «Коментар»: «Скасування рахунку — фінансист.» (recorded, not implemented) |
| `PerformerEvaluationSave` | LAB_ADMIN, LAB_DOCTOR | rights map v3, 24.11.2026, row 142 («Рішення» columns); «Коментар»: «Оцінка якості виконавця (ISO 15189 6.8) — завідувач.» (recorded, not implemented) |
| `PayerDelete` | LAB_ADMIN, FINANCIER | rights map v3, 24.11.2026, row 143 («Рішення» columns); «Коментар»: «Платники й прайси — фінансист.» (recorded, not implemented) |
| `PriceListDelete` | LAB_ADMIN, FINANCIER | rights map v3, 24.11.2026, row 144 («Рішення» columns); «Коментар»: «Платники й прайси — фінансист.» (recorded, not implemented) |
| `PricePackageEdit` | LAB_ADMIN, FINANCIER | rights map v3, 24.11.2026, row 145 («Рішення» columns); «Коментар»: «Платники й прайси — фінансист.» (recorded, not implemented) |
| `PricePackageDelete` | LAB_ADMIN, FINANCIER | rights map v3, 24.11.2026, row 146 («Рішення» columns); «Коментар»: «Платники й прайси — фінансист.» (recorded, not implemented) |
| `PriceListPricesImport` | LAB_ADMIN, FINANCIER | rights map v3, 24.11.2026, row 147 («Рішення» columns); «Коментар»: «Платники й прайси — фінансист.» (recorded, not implemented) |
| `BillingQuote` | LAB_ADMIN, LAB_DOCTOR, LAB_TECHNICIAN, PHLEBOTOMIST, SENIOR_NURSE, COURIER, REGISTRAR, PATHOLOGY_REGISTRAR, FINANCIER | rights map v3, 24.11.2026, row 148 («Рішення» columns); SENIOR_NURSE also by R67 (every right of PHLEBOTOMIST; plan step 2); «Коментар»: «Попередній розрахунок вартості потрібен реєстратору патоморфології та фінансисту.» (recorded, not implemented) |

### 9. Електронна черга та портали партнерів

| Right | Roles | Source |
|---|---|---|
| `QueueSetupRead` | LAB_ADMIN, LAB_DOCTOR, PHLEBOTOMIST, SENIOR_NURSE, REGISTRAR | rights map v3, 24.11.2026, row 149 («Рішення» columns); SENIOR_NURSE also by R67 (every right of PHLEBOTOMIST; plan step 2); «Коментар»: «Черга — робоче місце медсестри/реєстратора (FR-QUE-004); вони мають бачити послуги, кабінети, звіт. Лікарю — лише звіт.» (recorded, not implemented) |
| `QueueTicketsRead` | LAB_ADMIN, PHLEBOTOMIST, SENIOR_NURSE, REGISTRAR | rights map v3, 24.11.2026, row 150 («Рішення» columns); SENIOR_NURSE also by R67 (every right of PHLEBOTOMIST; plan step 2) |
| `QueueServiceEdit` | LAB_ADMIN | rights map v3, 24.11.2026, row 151 («Рішення» columns) |
| `QueueRoomEdit` | LAB_ADMIN | rights map v3, 24.11.2026, row 152 («Рішення» columns) |
| `QueueTicketIssue` | LAB_ADMIN, PHLEBOTOMIST, SENIOR_NURSE, REGISTRAR | rights map v3, 24.11.2026, row 153 («Рішення» columns); SENIOR_NURSE also by R67 (every right of PHLEBOTOMIST; plan step 2) |
| `QueueCallNext` | LAB_ADMIN, PHLEBOTOMIST, SENIOR_NURSE, REGISTRAR | rights map v3, 24.11.2026, row 154 («Рішення» columns); SENIOR_NURSE also by R67 (every right of PHLEBOTOMIST; plan step 2) |
| `QueueTicketRecall` | LAB_ADMIN, PHLEBOTOMIST, SENIOR_NURSE, REGISTRAR | rights map v3, 24.11.2026, row 155 («Рішення» columns); SENIOR_NURSE also by R67 (every right of PHLEBOTOMIST; plan step 2) |
| `QueueTicketStart` | LAB_ADMIN, PHLEBOTOMIST, SENIOR_NURSE, REGISTRAR | rights map v3, 24.11.2026, row 156 («Рішення» columns); SENIOR_NURSE also by R67 (every right of PHLEBOTOMIST; plan step 2) |
| `QueueTicketDone` | LAB_ADMIN, PHLEBOTOMIST, SENIOR_NURSE, REGISTRAR | rights map v3, 24.11.2026, row 157 («Рішення» columns); SENIOR_NURSE also by R67 (every right of PHLEBOTOMIST; plan step 2) |
| `QueueTicketNoShow` | LAB_ADMIN, PHLEBOTOMIST, SENIOR_NURSE, REGISTRAR | rights map v3, 24.11.2026, row 158 («Рішення» columns); SENIOR_NURSE also by R67 (every right of PHLEBOTOMIST; plan step 2) |
| `QueueTicketReturn` | LAB_ADMIN, PHLEBOTOMIST, SENIOR_NURSE, REGISTRAR | rights map v3, 24.11.2026, row 159 («Рішення» columns); SENIOR_NURSE also by R67 (every right of PHLEBOTOMIST; plan step 2) |
| `QueueTicketCancel` | LAB_ADMIN, PHLEBOTOMIST, SENIOR_NURSE, REGISTRAR | rights map v3, 24.11.2026, row 160 («Рішення» columns); SENIOR_NURSE also by R67 (every right of PHLEBOTOMIST; plan step 2) |
| `QueueTicketLinkOrder` | LAB_ADMIN, PHLEBOTOMIST, SENIOR_NURSE, REGISTRAR | rights map v3, 24.11.2026, row 161 («Рішення» columns); SENIOR_NURSE also by R67 (every right of PHLEBOTOMIST; plan step 2) |
| `PartnerKeysRead` | LAB_ADMIN | rights map v3, 24.11.2026, row 162 («Рішення» columns) |
| `PartnerKeyIssue` | LAB_ADMIN | rights map v3, 24.11.2026, row 163 («Рішення» columns) |
| `PartnerKeyRevoke` | LAB_ADMIN | rights map v3, 24.11.2026, row 164 («Рішення» columns) |

### 10. Патоморфологія та цитологія

| Right | Roles | Source |
|---|---|---|
| `PathologyRead` | LAB_ADMIN, PATHOLOGIST, HISTOTECHNICIAN, PATHOLOGY_REGISTRAR | rights map v3, 24.11.2026, row 165 («Рішення» columns); «Коментар»: «Патоморфологію передано окремим ролям (22.11): лікар → патологоанатом, фельдшер → лаборант-гістолог, реєстратор → реєстратор прийому патоморфології.» (recorded, not implemented) |
| `PathologyReferralCreate` | LAB_ADMIN, PATHOLOGIST, PATHOLOGY_REGISTRAR | rights map v3, 24.11.2026, row 166 («Рішення» columns); «Коментар»: «Патоморфологію передано окремим ролям (22.11): лікар → патологоанатом, фельдшер → лаборант-гістолог, реєстратор → реєстратор прийому патоморфології. Направлення на консультацію (зовнішні скельця) реєструє реєстратор прийому, первинні — приходять із МІС.» (recorded, not implemented) |
| `PathologyIntakeAccept` | LAB_ADMIN, PATHOLOGIST, HISTOTECHNICIAN, PATHOLOGY_REGISTRAR | rights map v3, 24.11.2026, row 167 («Рішення» columns); «Коментар»: «Патоморфологію передано окремим ролям (22.11): лікар → патологоанатом, фельдшер → лаборант-гістолог, реєстратор → реєстратор прийому патоморфології.» (recorded, not implemented) |
| `PathologyIntakeReject` | LAB_ADMIN, PATHOLOGIST, HISTOTECHNICIAN, PATHOLOGY_REGISTRAR | rights map v3, 24.11.2026, row 168 («Рішення» columns); «Коментар»: «Патоморфологію передано окремим ролям (22.11): лікар → патологоанатом, фельдшер → лаборант-гістолог, реєстратор → реєстратор прийому патоморфології.» (recorded, not implemented) |
| `PathologyIntakeQuery` | LAB_ADMIN, PATHOLOGIST | rights map v3, 24.11.2026, row 169 («Рішення» columns); «Коментар»: «Патоморфологію передано окремим ролям (22.11): лікар → патологоанатом, фельдшер → лаборант-гістолог, реєстратор → реєстратор прийому патоморфології.» (recorded, not implemented) |
| `PathologyGrossSave` | LAB_ADMIN, PATHOLOGIST | rights map v3, 24.11.2026, row 170 («Рішення» columns); condition not implemented (sheet «Умови», agreed/not agreed empty): Лікар-патологоанатом — «Вирізка — лікар; лаборант-гістолог — лише під наглядом, якщо замовник увімкне (Q-26)» (Налаштування); «Коментар»: «Патоморфологію передано окремим ролям (22.11): лікар → патологоанатом, фельдшер → лаборант-гістолог, реєстратор → реєстратор прийому патоморфології.» (recorded, not implemented) |
| `PathologyStageScan` | LAB_ADMIN, PATHOLOGIST, HISTOTECHNICIAN | rights map v3, 24.11.2026, row 171 («Рішення» columns); «Коментар»: «Патоморфологію передано окремим ролям (22.11): лікар → патологоанатом, фельдшер → лаборант-гістолог, реєстратор → реєстратор прийому патоморфології.» (recorded, not implemented) |
| `PathologyStageAdvance` | LAB_ADMIN, PATHOLOGIST, HISTOTECHNICIAN | rights map v3, 24.11.2026, row 172 («Рішення» columns); «Коментар»: «Патоморфологію передано окремим ролям (22.11): лікар → патологоанатом, фельдшер → лаборант-гістолог, реєстратор → реєстратор прийому патоморфології.» (recorded, not implemented) |
| `PathologyAdditionalStudy` | LAB_ADMIN, PATHOLOGIST | rights map v3, 24.11.2026, row 173 («Рішення» columns); «Коментар»: «Патоморфологію передано окремим ролям (22.11): лікар → патологоанатом, фельдшер → лаборант-гістолог, реєстратор → реєстратор прийому патоморфології.» (recorded, not implemented) |
| `PathologySlideReady` | LAB_ADMIN, PATHOLOGIST, HISTOTECHNICIAN | rights map v3, 24.11.2026, row 174 («Рішення» columns); «Коментар»: «Патоморфологію передано окремим ролям (22.11): лікар → патологоанатом, фельдшер → лаборант-гістолог, реєстратор → реєстратор прийому патоморфології.» (recorded, not implemented) |
| `PathologyReportSave` | LAB_ADMIN, PATHOLOGIST | rights map v3, 24.11.2026, row 175 («Рішення» columns); «Коментар»: «Патоморфологію передано окремим ролям (22.11): лікар → патологоанатом, фельдшер → лаборант-гістолог, реєстратор → реєстратор прийому патоморфології.» (recorded, not implemented) |
| `PathologyReportPreliminary` | LAB_ADMIN, PATHOLOGIST | rights map v3, 24.11.2026, row 176 («Рішення» columns); «Коментар»: «Патоморфологію передано окремим ролям (22.11): лікар → патологоанатом, фельдшер → лаборант-гістолог, реєстратор → реєстратор прийому патоморфології.» (recorded, not implemented) |
| `PathologyReportSign` | PATHOLOGIST | rights map v3, 24.11.2026, row 177 («Рішення» columns); condition not implemented (sheet «Умови», agreed/not agreed empty): Лікар-патологоанатом — «Лише власним КЕП і лише справи, де лікар — виконавець» (Особистий підпис); «Коментар»: «Патоморфологію передано окремим ролям (22.11): лікар → патологоанатом, фельдшер → лаборант-гістолог, реєстратор → реєстратор прийому патоморфології. Адміністратор не отримує клінічних підписів (рішення від 24.11).» (recorded, not implemented) |
| `PathologyAddendum` | PATHOLOGIST | rights map v3, 24.11.2026, row 178 («Рішення» columns); «Коментар»: «Патоморфологію передано окремим ролям (22.11): лікар → патологоанатом, фельдшер → лаборант-гістолог, реєстратор → реєстратор прийому патоморфології. Адміністратор не отримує клінічних підписів (рішення від 24.11).» (recorded, not implemented) |
| `PathologyCitoNotice` | LAB_ADMIN, PATHOLOGIST | rights map v3, 24.11.2026, row 179 («Рішення» columns); «Коментар»: «Патоморфологію передано окремим ролям (22.11): лікар → патологоанатом, фельдшер → лаборант-гістолог, реєстратор → реєстратор прийому патоморфології.» (recorded, not implemented) |
| `PathologyJournalRead` | LAB_ADMIN, PATHOLOGIST, HISTOTECHNICIAN | rights map v3, 24.11.2026, row 180 («Рішення» columns); «Коментар»: «Патоморфологію передано окремим ролям (22.11): лікар → патологоанатом, фельдшер → лаборант-гістолог, реєстратор → реєстратор прийому патоморфології.» (recorded, not implemented) |
| `PathologyBlockIssue` | LAB_ADMIN, PATHOLOGIST, HISTOTECHNICIAN, PATHOLOGY_REGISTRAR | rights map v3, 24.11.2026, row 181 («Рішення» columns); «Коментар»: «Патоморфологію передано окремим ролям (22.11): лікар → патологоанатом, фельдшер → лаборант-гістолог, реєстратор → реєстратор прийому патоморфології.» (recorded, not implemented) |
| `PathologyBlockReturn` | LAB_ADMIN, PATHOLOGIST, HISTOTECHNICIAN, PATHOLOGY_REGISTRAR | rights map v3, 24.11.2026, row 182 («Рішення» columns); «Коментар»: «Патоморфологію передано окремим ролям (22.11): лікар → патологоанатом, фельдшер → лаборант-гістолог, реєстратор → реєстратор прийому патоморфології.» (recorded, not implemented) |
| `PathologySlideDispose` | LAB_ADMIN, PATHOLOGIST, HISTOTECHNICIAN | rights map v3, 24.11.2026, row 183 («Рішення» columns); «Коментар»: «Патоморфологію передано окремим ролям (22.11): лікар → патологоанатом, фельдшер → лаборант-гістолог, реєстратор → реєстратор прийому патоморфології.» (recorded, not implemented) |
| `PathologyBlockStorageSet` | LAB_ADMIN, PATHOLOGIST, HISTOTECHNICIAN, PATHOLOGY_REGISTRAR | rights map v3, 24.11.2026, row 184 («Рішення» columns); «Коментар»: «Патоморфологію передано окремим ролям (22.11): лікар → патологоанатом, фельдшер → лаборант-гістолог, реєстратор → реєстратор прийому патоморфології.» (recorded, not implemented) |
| `PathologyRoomCreate` | LAB_ADMIN, PATHOLOGIST | rights map v3, 24.11.2026, row 185 («Рішення» columns); condition not implemented (sheet «Умови», agreed/not agreed empty): Лікар-патологоанатом — «Довідники патоморфології (№185, 198) — лише завідувач відділення» (Посада); «Коментар»: «Патоморфологію передано окремим ролям (22.11): лікар → патологоанатом, фельдшер → лаборант-гістолог, реєстратор → реєстратор прийому патоморфології.» (recorded, not implemented) |
| `PathologyMethodPriceSet` | LAB_ADMIN, FINANCIER | rights map v3, 24.11.2026, row 186 («Рішення» columns); «Коментар»: «Патоморфологію передано окремим ролям (22.11): лікар → патологоанатом, фельдшер → лаборант-гістолог, реєстратор → реєстратор прийому патоморфології. Ціна методу — фінансова довідка, веде фінансист.» (recorded, not implemented) |
| `PathologyReportDispatch` | LAB_ADMIN, PATHOLOGIST, HISTOTECHNICIAN, PATHOLOGY_REGISTRAR | rights map v3, 24.11.2026, row 187 («Рішення» columns); «Коментар»: «Патоморфологію передано окремим ролям (22.11): лікар → патологоанатом, фельдшер → лаборант-гістолог, реєстратор → реєстратор прийому патоморфології.» (recorded, not implemented) |
| `CytologyPrepare` | LAB_ADMIN, HISTOTECHNICIAN | rights map v3, 24.11.2026, row 188 («Рішення» columns); «Коментар»: «За 22.11 завідувач має всі дії патоморфології; лікарю/завідувачу бракує цього права. Патоморфологію передано окремим ролям (22.11): лікар → патологоанатом, фельдшер → лаборант-гістолог, реєстратор → реєстратор прийому патоморфології. Приготування препаратів — лаборант-гістолог (цитолог).» (recorded, not implemented) |
| `CytologyPrepareRepeat` | LAB_ADMIN, HISTOTECHNICIAN | rights map v3, 24.11.2026, row 189 («Рішення» columns); «Коментар»: «Див. №188. Патоморфологію передано окремим ролям (22.11): лікар → патологоанатом, фельдшер → лаборант-гістолог, реєстратор → реєстратор прийому патоморфології.» (recorded, not implemented) |
| `CytologyScreening` | LAB_ADMIN, PATHOLOGIST, HISTOTECHNICIAN | rights map v3, 24.11.2026, row 190 («Рішення» columns); «Коментар»: «Патоморфологію передано окремим ролям (22.11): лікар → патологоанатом, фельдшер → лаборант-гістолог, реєстратор → реєстратор прийому патоморфології.» (recorded, not implemented) |
| `PathologyWsiAttach` | LAB_ADMIN, PATHOLOGIST, HISTOTECHNICIAN | rights map v3, 24.11.2026, row 191 («Рішення» columns); «Коментар»: «Патоморфологію передано окремим ролям (22.11): лікар → патологоанатом, фельдшер → лаборант-гістолог, реєстратор → реєстратор прийому патоморфології.» (recorded, not implemented) |
| `PathologyWsiDetach` | LAB_ADMIN, PATHOLOGIST, HISTOTECHNICIAN | rights map v3, 24.11.2026, row 192 («Рішення» columns); «Коментар»: «Патоморфологію передано окремим ролям (22.11): лікар → патологоанатом, фельдшер → лаборант-гістолог, реєстратор → реєстратор прийому патоморфології.» (recorded, not implemented) |
| `PathologyIhcControlSet` | LAB_ADMIN, PATHOLOGIST, HISTOTECHNICIAN | rights map v3, 24.11.2026, row 193 («Рішення» columns); «Коментар»: «Патоморфологію передано окремим ролям (22.11): лікар → патологоанатом, фельдшер → лаборант-гістолог, реєстратор → реєстратор прийому патоморфології.» (recorded, not implemented) |
| `PathologyCitoDiscrepancySet` | LAB_ADMIN, PATHOLOGIST | rights map v3, 24.11.2026, row 194 («Рішення» columns); «Коментар»: «Патоморфологію передано окремим ролям (22.11): лікар → патологоанатом, фельдшер → лаборант-гістолог, реєстратор → реєстратор прийому патоморфології.» (recorded, not implemented) |
| `PathologyBlockSendOut` | LAB_ADMIN, PATHOLOGIST, HISTOTECHNICIAN | rights map v3, 24.11.2026, row 195 («Рішення» columns); «Коментар»: «Патоморфологію передано окремим ролям (22.11): лікар → патологоанатом, фельдшер → лаборант-гістолог, реєстратор → реєстратор прийому патоморфології.» (recorded, not implemented) |
| `PathologySendOutReturn` | LAB_ADMIN, PATHOLOGIST | rights map v3, 24.11.2026, row 196 («Рішення» columns); «Коментар»: «Патоморфологію передано окремим ролям (22.11): лікар → патологоанатом, фельдшер → лаборант-гістолог, реєстратор → реєстратор прийому патоморфології.» (recorded, not implemented) |
| `PathologySendOutCancel` | LAB_ADMIN, PATHOLOGIST, HISTOTECHNICIAN | rights map v3, 24.11.2026, row 197 («Рішення» columns); «Коментар»: «Патоморфологію передано окремим ролям (22.11): лікар → патологоанатом, фельдшер → лаборант-гістолог, реєстратор → реєстратор прийому патоморфології.» (recorded, not implemented) |
| `PathologyDeviceEdit` | LAB_ADMIN, PATHOLOGIST | rights map v3, 24.11.2026, row 198 («Рішення» columns); «Коментар»: «Патоморфологію передано окремим ролям (22.11): лікар → патологоанатом, фельдшер → лаборант-гістолог, реєстратор → реєстратор прийому патоморфології.» (recorded, not implemented) |

### 11. Вбудований гід (інструкції)

| Right | Roles | Source |
|---|---|---|
| `GuideRead` | LAB_ADMIN, LAB_DOCTOR, PATHOLOGIST, LAB_TECHNICIAN, HISTOTECHNICIAN, PHLEBOTOMIST, SENIOR_NURSE, COURIER, LOGISTICS_MAN, REGISTRAR, PATHOLOGY_REGISTRAR, FINANCIER | rights map v3, 24.11.2026, row 199 («Рішення» columns); SENIOR_NURSE also by R67 (every right of PHLEBOTOMIST; plan step 2); «Коментар»: «Загальне право всіх співробітників — додано новим ролям.» (recorded, not implemented) |
| `GuideProgressSave` | LAB_ADMIN, LAB_DOCTOR, PATHOLOGIST, LAB_TECHNICIAN, HISTOTECHNICIAN, PHLEBOTOMIST, SENIOR_NURSE, COURIER, LOGISTICS_MAN, REGISTRAR, PATHOLOGY_REGISTRAR, FINANCIER | rights map v3, 24.11.2026, row 200 («Рішення» columns); SENIOR_NURSE also by R67 (every right of PHLEBOTOMIST; plan step 2); «Коментар»: «Загальне право всіх співробітників — додано новим ролям.» (recorded, not implemented) |
| `GuideAnchorReport` | LAB_ADMIN, LAB_DOCTOR, PATHOLOGIST, LAB_TECHNICIAN, HISTOTECHNICIAN, PHLEBOTOMIST, SENIOR_NURSE, COURIER, LOGISTICS_MAN, REGISTRAR, PATHOLOGY_REGISTRAR, FINANCIER | rights map v3, 24.11.2026, row 201 («Рішення» columns); SENIOR_NURSE also by R67 (every right of PHLEBOTOMIST; plan step 2); «Коментар»: «Загальне право всіх співробітників — додано новим ролям.» (recorded, not implemented) |
| `GuideEditorRead` | LAB_ADMIN | rights map v3, 24.11.2026, row 202 («Рішення» columns) |
| `GuideAppSave` | LAB_ADMIN | rights map v3, 24.11.2026, row 203 («Рішення» columns) |
| `GuideFolderCreate` | LAB_ADMIN | rights map v3, 24.11.2026, row 204 («Рішення» columns) |
| `GuideFolderUpdate` | LAB_ADMIN | rights map v3, 24.11.2026, row 205 («Рішення» columns) |
| `GuideFolderDelete` | LAB_ADMIN | rights map v3, 24.11.2026, row 206 («Рішення» columns) |
| `GuideFolderMove` | LAB_ADMIN | rights map v3, 24.11.2026, row 207 («Рішення» columns) |
| `GuideScenarioCreate` | LAB_ADMIN | rights map v3, 24.11.2026, row 208 («Рішення» columns) |
| `GuideScenarioUpdate` | LAB_ADMIN | rights map v3, 24.11.2026, row 209 («Рішення» columns) |
| `GuideScenarioDelete` | LAB_ADMIN | rights map v3, 24.11.2026, row 210 («Рішення» columns) |
| `GuideScenarioDuplicate` | LAB_ADMIN | rights map v3, 24.11.2026, row 211 («Рішення» columns) |
| `GuideStepsReplace` | LAB_ADMIN | rights map v3, 24.11.2026, row 212 («Рішення» columns) |
| `GuideVariablesReplace` | LAB_ADMIN | rights map v3, 24.11.2026, row 213 («Рішення» columns) |
| `GuideScenarioPublish` | LAB_ADMIN | rights map v3, 24.11.2026, row 214 («Рішення» columns) |
| `GuideScenarioUnpublish` | LAB_ADMIN | rights map v3, 24.11.2026, row 215 («Рішення» columns) |
| `GuideImport` | LAB_ADMIN | rights map v3, 24.11.2026, row 216 («Рішення» columns) |
| `GuideSetCreate` | LAB_ADMIN | rights map v3, 24.11.2026, row 217 («Рішення» columns) |
| `GuideSetUpdate` | LAB_ADMIN | rights map v3, 24.11.2026, row 218 («Рішення» columns) |
| `GuideSetDelete` | LAB_ADMIN | rights map v3, 24.11.2026, row 219 («Рішення» columns) |
| `GuideSetItemsReplace` | LAB_ADMIN | rights map v3, 24.11.2026, row 220 («Рішення» columns) |
| `GuideAnchorUpdate` | LAB_ADMIN | rights map v3, 24.11.2026, row 221 («Рішення» columns) |
| `GuideAnchorReportAccept` | LAB_ADMIN | rights map v3, 24.11.2026, row 222 («Рішення» columns) |
| `GuideMediaUpload` | LAB_ADMIN | rights map v3, 24.11.2026, row 223 («Рішення» columns) |

### Conditions of the «Умови» sheet (not implemented)

The sheet's «Рішення (погоджено / ні)» column is empty for every row, so none is implemented; each is also recorded next to its right above.

| № | Right | For roles | Condition | Check type |
|---|---|---|---|---|
| 10 | Калібрування: Редагувати запис | Фельдшер-лаборант | Лише власні записи калібрування, до затвердження | Автор запису |
| 16 | Пацієнт: Змінити згоду | Медсестра пункту забору, Реєстратор | Лише для пацієнта поточного замовлення; зміна — з підписом пацієнта | Контекст |
| 170 | Патоморфологія: Вирізка | Лікар-патологоанатом | Вирізка — лікар; лаборант-гістолог — лише під наглядом, якщо замовник увімкне (Q-26) | Налаштування |
| 91 | ЕСОЗ: Вхід, посилання на авторизацію | Лікар-лаборант / завідувач КДЛ, Реєстратор, Медсестра пункту забору | Рівень L2 лише через власний КЕП або 2FA; сесія ЕСОЗ не передається іншому (FR-SGN-004) | Особистий підпис |
| 98 | ЕСОЗ: Підписати і відправити діагностичний звіт | Лікар-лаборант / завідувач КДЛ | Лише власним КЕП; ІПН сертифіката = ІПН співробітника; лише видані замовлення (FR-SGN-006) | Особистий підпис |
| 177 | Патоморфологія: Підписати висновок | Лікар-патологоанатом | Лише власним КЕП і лише справи, де лікар — виконавець | Особистий підпис |
| 4 | Кабінет пацієнта: Видати посилання | Реєстратор, Медсестра пункту забору | Лише для замовлення у статусі RELEASED (результати видано) | Перевірка статусу |
| 13 | Критичні результати: Обробити зараз | Старша медсестра | Лише результати, що не підтверджені лікарем за N хв, і лише свого відділення | Перевірка статусу |
| 45 | Контейнер: Видалити | Фельдшер-лаборант, Медсестра пункту забору | Видалити лише порожній або ще не відправлений контейнер | Перевірка статусу |
| 77 | Направлення МІС: Скасувати | Лікар-лаборант / завідувач КДЛ | Реєстратор (якщо дати) — лише тести у статусі PENDING; у роботі — лікар (FR-MIS-025) | Перевірка статусу |
| 78 | Направлення МІС: Змінити обрані показники | Реєстратор, Фельдшер-лаборант | Реєстратор — лише до забору; лаборант — дозамовлення з причиною (FR-SVA-015) | Перевірка статусу |
| 185 | Патоморфологія: Додати приміщення архіву | Лікар-патологоанатом | Довідники патоморфології (№185, 198) — лише завідувач відділення | Посада |
| — | Робочий стіл, журнали відділень | Фельдшер-лаборант, Лікар-лаборант / завідувач КДЛ | Робочий стіл і журнали — лише свого підрозділу лабораторії (FR-SEC-001…010) | Підрозділ |
| 44 | Контейнер: Створити | Медсестра пункту забору, Кур'єр, Реєстратор, Фельдшер-лаборант | Контейнери лише свого пункту забору / підрозділу (№44–49) | Підрозділ |
| 60 | Журнал відділення: Експорт XLSX | Лікар-лаборант / завідувач КДЛ, Фельдшер-лаборант | Експорт журналу лише свого відділення (FR-SEC) | Підрозділ |
| 18 | СОП: Додати версію | Лікар-лаборант / завідувач КДЛ | Автор версії СОП ≠ той, хто вводить у дію (№19) | Розділення обов'язків |
| 24 | Допуск персоналу: Надати | Лікар-лаборант / завідувач КДЛ | Не можна надати допуск самому собі | Розділення обов'язків |
| 52 | Контейнер: Позначити втраченим | Фельдшер-лаборант, Лікар-лаборант / завідувач КДЛ | Не може позначити той, хто відправляв або перевозив контейнер | Розділення обов'язків |
| 120 | Погодження страхової: Погодити | Фінансист | Погоджує не той, хто створив запит | Розділення обов'язків |
| 133 | Передача у фінмодуль: Підтвердити | Фінансист | Підтверджує не той, хто сформував пакет | Розділення обов'язків |
| 140 | Рахунок виконавця: Оплатити | Фінансист | Лише після звірки (№138) і прийняття розбіжності (№139); не той, хто зареєстрував рахунок | Розділення обов'язків |
| 39 | Маршрут кур'єра: Сканувати контрольну точку | Кур'єр | Сканувати лише точки свого маршруту | Свої дані |
| 99 | ЕСОЗ: Повторити відправку звіту | Лікар-лаборант / завідувач КДЛ | Повтор лише власного підписаного пакета (FR-SGN-008) | Свої дані |
| 126 | Каса: Відкрити зміну | Медсестра пункту забору, Реєстратор | Відкрити/закрити лише власну зміну на своїй касі | Свої дані |
| 34 | Перегляд преаналітики і маршрутів кур'єра | Кур'єр, Логіст, Медсестра пункту забору | Кур'єр — лише свої маршрути; медсестра — маршрути свого пункту; логіст — усі | Свої дані / підрозділ |
| 102 | ЕСОЗ: Тестовий підпис (Mock, Replay) | Адміністратор лабораторії | Лише при Ehealth:Mode=Mock; у бойовому середовищі вимкнено | Середовище |

### Open questions of the «Рішення» sheet (recorded, not implemented)

| Priority | Question | Description and proposal |
|---|---|---|
| Високий | Серверна перевірка прав | ТЗ 3.2: ролі не обмежують доступ, сервер не відмовляє, співробітника визначає заголовок запиту. Без цього вся матриця — лише підсвічування кнопок. Пропоную до пілота: серверна перевірка всіх прав цієї матриці, а для клінічних підписів — ще й перевірка КЕП. |
| Середній | Права старшої медсестри | Припущення: старша медсестра — лише ланка ескалації, без прав медсестри пункту забору. Якщо вона також керує пунктом забору (черга, каса, забір) — додати їй права медсестри. |
| Середній | КЕП для інших ролей | Якщо реєстрація зразків у ЕСОЗ (№108, 109) виконується на пункті забору, медсестрі потрібні й ці права — зараз вони в лікаря-лаборанта. |

### Not settled by the documents

Empty: every right is settled by the rights map v3 (task 15.4, closes 15.3).

## Permission codes of the new rights

The user's words (prompt-logs/2026-11-22-zip-port-phase2.md entry 6): "r62: again, if the documentation has the information where the rights go then you take it from docs, if they dont then you add doctor and admin for testing and add them to the rights-map". No document or zip file gives the code text; each code below is named by the team in the area.action form of `PermissionCatalog.cs` and can be changed later.

| Right | Code | Roles | Basis of the roles |
|---|---|---|---|
| `ClinicProfilesRead` | `tenant.settings.profiles_read` | LAB_ADMIN | rights map v3, 24.11.2026, row 1 («Рішення» columns) |
| `ClinicProfileApply` | `tenant.settings.profile_apply` | LAB_ADMIN | rights map v3, 24.11.2026, row 2 («Рішення» columns) |
| `TenantContextRead` | `tenant.context.read` | LAB_ADMIN, LAB_DOCTOR, PATHOLOGIST, LAB_TECHNICIAN, HISTOTECHNICIAN, PHLEBOTOMIST, SENIOR_NURSE, COURIER, LOGISTICS_MAN, REGISTRAR, PATHOLOGY_REGISTRAR, FINANCIER | rights map v3, 24.11.2026, row 3 («Рішення» columns); SENIOR_NURSE also by R67 (every right of PHLEBOTOMIST; plan step 2); «Коментар»: «Загальне право всіх співробітників — додано новим ролям.» (recorded, not implemented) |
| `DictionariesRead` | `catalog.read` | LAB_ADMIN, LAB_DOCTOR, PATHOLOGIST, LAB_TECHNICIAN, HISTOTECHNICIAN, PHLEBOTOMIST, SENIOR_NURSE, COURIER, LOGISTICS_MAN, REGISTRAR, PATHOLOGY_REGISTRAR, FINANCIER | rights map v3, 24.11.2026, row 5 («Рішення» columns); SENIOR_NURSE also by R67 (every right of PHLEBOTOMIST; plan step 2); «Коментар»: «Загальне право всіх співробітників — додано новим ролям.» (recorded, not implemented) |
| `MisCatalogRead` | `mis.catalog_read` | LAB_ADMIN, LAB_DOCTOR, LAB_TECHNICIAN | rights map v3, 24.11.2026, row 66 («Рішення» columns) |
| `InterventionsSync` | `mis.interventions_sync` | LAB_ADMIN | rights map v3, 24.11.2026, row 67 («Рішення» columns) |
| `InterventionMapEdit` | `mis.intervention_map_edit` | LAB_ADMIN | rights map v3, 24.11.2026, row 68 («Рішення» columns) |
| `InterventionMapDelete` | `mis.intervention_map_delete` | LAB_ADMIN | rights map v3, 24.11.2026, row 69 («Рішення» columns) |
| `AnalyzerServicesEdit` | `analyzers.services_edit` | LAB_ADMIN, LAB_DOCTOR | rights map v3, 24.11.2026, row 70 («Рішення» columns) |
| `AnalyzerServicesPrefill` | `analyzers.services_prefill` | LAB_ADMIN, LAB_DOCTOR | rights map v3, 24.11.2026, row 71 («Рішення» columns) |
| `AnalyzerServicesImport` | `analyzers.services_import` | LAB_ADMIN, LAB_DOCTOR | rights map v3, 24.11.2026, row 72 («Рішення» columns) |
| `AnalyzerServiceCardEdit` | `analyzers.service_card_edit` | LAB_ADMIN, LAB_DOCTOR | rights map v3, 24.11.2026, row 73 («Рішення» columns) |
| `MisServiceCatalogRead` | `mis.service_catalog_read` | LAB_ADMIN, LAB_DOCTOR, LAB_TECHNICIAN, PHLEBOTOMIST, SENIOR_NURSE, REGISTRAR | rights map v3, 24.11.2026, row 74 («Рішення» columns); SENIOR_NURSE also by R67 (every right of PHLEBOTOMIST; plan step 2) |
| `MisReferralCreate` | `mis.referral_create` | LAB_ADMIN, LAB_DOCTOR, LAB_TECHNICIAN, PHLEBOTOMIST, SENIOR_NURSE, REGISTRAR | rights map v3, 24.11.2026, row 75 («Рішення» columns); SENIOR_NURSE also by R67 (every right of PHLEBOTOMIST; plan step 2); «Коментар»: «Прийом направлень — REGISTRAR, PHLEBOTOMIST, LAB_TECHNICIAN (ТЗ 4.1). Кур'єр не приймає направлення.» (recorded, not implemented) |
| `MisReferralsRead` | `mis.referrals_read` | LAB_ADMIN, LAB_DOCTOR, LAB_TECHNICIAN, PHLEBOTOMIST, SENIOR_NURSE, REGISTRAR | rights map v3, 24.11.2026, row 76 («Рішення» columns); SENIOR_NURSE also by R67 (every right of PHLEBOTOMIST; plan step 2); «Коментар»: «Медсестра має право «Прийняти» (№75), але не бачить направлень — неузгодженість.» (recorded, not implemented) |
| `MisReferralCancel` | `mis.referral_cancel` | LAB_ADMIN, LAB_DOCTOR | rights map v3, 24.11.2026, row 77 («Рішення» columns); condition not implemented (sheet «Умови», agreed/not agreed empty): Лікар-лаборант / завідувач КДЛ — «Реєстратор (якщо дати) — лише тести у статусі PENDING; у роботі — лікар (FR-MIS-025)» (Перевірка статусу) |
| `MisReferralIndicatorsSet` | `mis.referral_indicators_set` | LAB_ADMIN, LAB_DOCTOR, LAB_TECHNICIAN, REGISTRAR | rights map v3, 24.11.2026, row 78 («Рішення» columns); condition not implemented (sheet «Умови», agreed/not agreed empty): Реєстратор, Фельдшер-лаборант — «Реєстратор — лише до забору; лаборант — дозамовлення з причиною (FR-SVA-015)» (Перевірка статусу); «Коментар»: «ТЗ дозволяє більше ролей: реєстратор (FR-REG-014, до забору), фельдшер/лікар (FR-SVA-015, дозамовлення з причиною).» (recorded, not implemented) |
| `DistributionRead` | `mis.distribution_read` | LAB_ADMIN, LAB_DOCTOR, LAB_TECHNICIAN, REGISTRAR | rights map v3, 24.11.2026, row 79 («Рішення» columns) |
| `DistributionChange` | `mis.distribution_change` | LAB_ADMIN, LAB_DOCTOR, LAB_TECHNICIAN | rights map v3, 24.11.2026, row 80 («Рішення» columns) |
| `DistributionAuto` | `mis.distribution_auto` | LAB_ADMIN, LAB_DOCTOR, LAB_TECHNICIAN | rights map v3, 24.11.2026, row 81 («Рішення» columns) |
| `DistributionConfirm` | `mis.distribution_confirm` | LAB_ADMIN, LAB_DOCTOR, LAB_TECHNICIAN | rights map v3, 24.11.2026, row 82 («Рішення» columns) |
| `RoutingRead` | `routing.read` | LAB_ADMIN, LAB_DOCTOR, LAB_TECHNICIAN | rights map v3, 24.11.2026, row 83 («Рішення» columns) |
| `OrderReroute` | `routing.order_reroute` | LAB_ADMIN, LAB_DOCTOR, LAB_TECHNICIAN | rights map v3, 24.11.2026, row 84 («Рішення» columns) |
| `RoutingPreview` | `routing.preview` | LAB_ADMIN, LAB_DOCTOR, LAB_TECHNICIAN, PHLEBOTOMIST, SENIOR_NURSE, COURIER, REGISTRAR | rights map v3, 24.11.2026, row 85 («Рішення» columns); SENIOR_NURSE also by R67 (every right of PHLEBOTOMIST; plan step 2) |
| `OrderTestReroute` | `routing.test_reroute` | LAB_ADMIN, LAB_DOCTOR, LAB_TECHNICIAN | rights map v3, 24.11.2026, row 86 («Рішення» columns) |
| `AnalyzerQueueReroute` | `routing.analyzer_queue_reroute` | LAB_ADMIN, LAB_DOCTOR, LAB_TECHNICIAN | rights map v3, 24.11.2026, row 87 («Рішення» columns) |
| `MisEventsRead` | `mis.events_read` | LAB_ADMIN, LAB_DOCTOR, REGISTRAR | rights map v3, 24.11.2026, row 88 («Рішення» columns) |
| `MisEventRetry` | `mis.event_retry` | LAB_ADMIN, LAB_DOCTOR, REGISTRAR | rights map v3, 24.11.2026, row 89 («Рішення» columns) |
| `EhealthRead` | `ehealth.read` | LAB_ADMIN, LAB_DOCTOR, PATHOLOGIST, PHLEBOTOMIST, SENIOR_NURSE, REGISTRAR | rights map v3, 24.11.2026, row 90 («Рішення» columns); SENIOR_NURSE also by R67 (every right of PHLEBOTOMIST; plan step 2); PATHOLOGIST also by R81 ("r81: a.", prompt-logs/2026-11-25-rights-map-15-4-b.md entry 6: the pathology conclusion signature reads the signer through this right); «Коментар»: «Рівень L1 ЕСОЗ дає перегляд статусів (21.13). Реєстратору, що видає результати, потрібен стан відправки. Додано перегляд: роль має дію в цьому розділі, але не бачила екран.» (recorded, not implemented) |
| `EhealthSessionLink` | `ehealth.session_link` | LAB_ADMIN, LAB_DOCTOR, PHLEBOTOMIST, SENIOR_NURSE, REGISTRAR | rights map v3, 24.11.2026, row 91 («Рішення» columns); SENIOR_NURSE also by R67 (every right of PHLEBOTOMIST; plan step 2); condition not implemented (sheet «Умови», agreed/not agreed empty): Лікар-лаборант / завідувач КДЛ, Реєстратор, Медсестра пункту забору — «Рівень L2 лише через власний КЕП або 2FA; сесія ЕСОЗ не передається іншому (FR-SGN-004)» (Особистий підпис); «Коментар»: «Хто шукає е-направлення (№95–96), той має мати сесію ЕСОЗ — інакше пошук не працюватиме. Або підтвердити, що пошук іде через службову сесію закладу (Q-19). Реєстратор і медсестра мають власний КЕП (рішення 24.11).» (recorded, not implemented) |
| `EhealthSessionCallback` | `ehealth.session_callback` | LAB_ADMIN, LAB_DOCTOR, PHLEBOTOMIST, SENIOR_NURSE, REGISTRAR | rights map v3, 24.11.2026, row 92 («Рішення» columns); SENIOR_NURSE also by R67 (every right of PHLEBOTOMIST; plan step 2); «Коментар»: «Див. №91. Реєстратор і медсестра мають власний КЕП (рішення 24.11).» (recorded, not implemented) |
| `EhealthSessionRefresh` | `ehealth.session_refresh` | LAB_ADMIN, LAB_DOCTOR, PHLEBOTOMIST, SENIOR_NURSE, REGISTRAR | rights map v3, 24.11.2026, row 93 («Рішення» columns); SENIOR_NURSE also by R67 (every right of PHLEBOTOMIST; plan step 2); «Коментар»: «Див. №91. Реєстратор і медсестра мають власний КЕП (рішення 24.11).» (recorded, not implemented) |
| `EhealthSessionLogout` | `ehealth.session_logout` | LAB_ADMIN, LAB_DOCTOR, PHLEBOTOMIST, SENIOR_NURSE, REGISTRAR | rights map v3, 24.11.2026, row 94 («Рішення» columns); SENIOR_NURSE also by R67 (every right of PHLEBOTOMIST; plan step 2); «Коментар»: «Див. №91. Реєстратор і медсестра мають власний КЕП (рішення 24.11).» (recorded, not implemented) |
| `EhealthReferralFind` | `ehealth.referral_find` | LAB_ADMIN, LAB_DOCTOR, LAB_TECHNICIAN, PHLEBOTOMIST, SENIOR_NURSE, REGISTRAR | rights map v3, 24.11.2026, row 95 («Рішення» columns); SENIOR_NURSE also by R67 (every right of PHLEBOTOMIST; plan step 2); «Коментар»: «Пошук е-направлення = доступ до персональних даних. Кур'єру не потрібен.» (recorded, not implemented) |
| `ReferralsRead` | `referrals.read` | LAB_ADMIN, LAB_DOCTOR, LAB_TECHNICIAN, PHLEBOTOMIST, SENIOR_NURSE, REGISTRAR | rights map v3, 24.11.2026, row 96 («Рішення» columns); SENIOR_NURSE also by R67 (every right of PHLEBOTOMIST; plan step 2) |
| `EhealthReportPrepare` | `ehealth.report_prepare` | LAB_ADMIN, LAB_DOCTOR | rights map v3, 24.11.2026, row 97 («Рішення» columns) |
| `EhealthReportSubmit` | `ehealth.report_submit` | LAB_DOCTOR | rights map v3, 24.11.2026, row 98 («Рішення» columns); condition not implemented (sheet «Умови», agreed/not agreed empty): Лікар-лаборант / завідувач КДЛ — «Лише власним КЕП; ІПН сертифіката = ІПН співробітника; лише видані замовлення (FR-SGN-006)» (Особистий підпис); «Коментар»: «Адміністратор не отримує клінічних підписів (рішення від 24.11).» (recorded, not implemented) |
| `EhealthReportRetry` | `ehealth.report_retry` | LAB_ADMIN, LAB_DOCTOR | rights map v3, 24.11.2026, row 99 («Рішення» columns); condition not implemented (sheet «Умови», agreed/not agreed empty): Лікар-лаборант / завідувач КДЛ — «Повтор лише власного підписаного пакета (FR-SGN-008)» (Свої дані) |
| `EhealthReportAnnul` | `ehealth.report_annul` | LAB_DOCTOR | rights map v3, 24.11.2026, row 100 («Рішення» columns); «Коментар»: «Адміністратор не отримує клінічних підписів (рішення від 24.11).» (recorded, not implemented) |
| `EhealthReportAnnulPrepare` | `ehealth.report_annul_prepare` | LAB_ADMIN, LAB_DOCTOR | rights map v3, 24.11.2026, row 101 («Рішення» columns) |
| `EhealthReportMockSign` | `ehealth.report_mock_sign` | LAB_ADMIN | rights map v3, 24.11.2026, row 102 («Рішення» columns); condition not implemented (sheet «Умови», agreed/not agreed empty): Адміністратор лабораторії — «Лише при Ehealth:Mode=Mock; у бойовому середовищі вимкнено» (Середовище); «Коментар»: «Тестовий підпис (Mock/Replay) — лише для Ehealth:Mode=Mock; у бойовому середовищі має бути вимкнений для всіх. Лікарю не давати.» (recorded, not implemented) |
| `EhealthSubmissionsRead` | `ehealth.submissions_read` | LAB_ADMIN, LAB_DOCTOR | rights map v3, 24.11.2026, row 103 («Рішення» columns) |
| `EhealthSignQueuePrepare` | `ehealth.sign_queue_prepare` | LAB_ADMIN, LAB_DOCTOR | rights map v3, 24.11.2026, row 104 («Рішення» columns) |
| `EhealthSignQueueSubmit` | `ehealth.sign_queue_submit` | LAB_ADMIN, LAB_DOCTOR | rights map v3, 24.11.2026, row 105 («Рішення» columns) |
| `EhealthSignSessionStart` | `ehealth.sign_session_start` | LAB_DOCTOR | rights map v3, 24.11.2026, row 107 («Рішення» columns); «Коментар»: «Адміністратор не отримує клінічних підписів (рішення від 24.11).» (recorded, not implemented) |
| `EhealthSpecimensPrepare` | `ehealth.specimens_prepare` | LAB_ADMIN, LAB_DOCTOR | rights map v3, 24.11.2026, row 108 («Рішення» columns) |
| `EhealthSpecimensSubmit` | `ehealth.specimens_submit` | LAB_ADMIN, LAB_DOCTOR | rights map v3, 24.11.2026, row 109 («Рішення» columns) |
| `EhealthOutboxRun` | `ehealth.outbox_run` | LAB_ADMIN, LAB_DOCTOR | rights map v3, 24.11.2026, row 110 («Рішення» columns) |
| `EhealthOutboxTaskRetry` | `ehealth.outbox_task_retry` | LAB_ADMIN, LAB_DOCTOR | rights map v3, 24.11.2026, row 111 («Рішення» columns) |
| `EhealthOutboxTaskCancel` | `ehealth.outbox_task_cancel` | LAB_ADMIN, LAB_DOCTOR | rights map v3, 24.11.2026, row 112 («Рішення» columns) |
| `ConclusionTemplatesRead` | `conclusion.templates_read` | LAB_ADMIN, LAB_DOCTOR, LAB_TECHNICIAN, PHLEBOTOMIST, SENIOR_NURSE, REGISTRAR | rights map v3, 24.11.2026, row 113 («Рішення» columns); SENIOR_NURSE also by R67 (every right of PHLEBOTOMIST; plan step 2) |
| `ConclusionTemplateEdit` | `conclusion.template_edit` | LAB_ADMIN, LAB_DOCTOR | rights map v3, 24.11.2026, row 114 («Рішення» columns); «Коментар»: «Шаблони висновку/інтерпретації ведуть лікарі (FR-GAP-013).» (recorded, not implemented) |
| `ConclusionTemplateDelete` | `conclusion.template_delete` | LAB_ADMIN, LAB_DOCTOR | rights map v3, 24.11.2026, row 115 («Рішення» columns); «Коментар»: «Див. №114.» (recorded, not implemented) |
| `OrderConclusionRead` | `conclusion.order_read` | LAB_ADMIN, LAB_DOCTOR | rights map v3, 24.11.2026, row 116 («Рішення» columns) |
| `OrderConclusionSave` | `conclusion.order_save` | LAB_ADMIN, LAB_DOCTOR | rights map v3, 24.11.2026, row 117 («Рішення» columns) |
| `PreauthRead` | `finance.preauth_read` | LAB_ADMIN, PHLEBOTOMIST, SENIOR_NURSE, REGISTRAR, FINANCIER | rights map v3, 24.11.2026, row 118 («Рішення» columns); SENIOR_NURSE also by R67 (every right of PHLEBOTOMIST; plan step 2); «Коментар»: «Фінансист бачить погодження, щоб їх розглядати.» (recorded, not implemented) |
| `PreauthCreate` | `finance.preauth_create` | LAB_ADMIN, PHLEBOTOMIST, SENIOR_NURSE, REGISTRAR | rights map v3, 24.11.2026, row 119 («Рішення» columns); SENIOR_NURSE also by R67 (every right of PHLEBOTOMIST; plan step 2); «Коментар»: «Запит страховій створює реєстратура/пункт забору. Лікарю-лаборанту фінанси не потрібні. Запит створює реєстратура/пункт забору.» (recorded, not implemented) |
| `PreauthApprove` | `finance.preauth_approve` | LAB_ADMIN, FINANCIER | rights map v3, 24.11.2026, row 120 («Рішення» columns); condition not implemented (sheet «Умови», agreed/not agreed empty): Фінансист — «Погоджує не той, хто створив запит» (Розділення обов'язків); «Коментар»: «Розділення обов'язків: хто створив запит, не повинен сам його погоджувати. Погодження фіксує реєстратор/адміністратор за відповіддю страхової; медсестрі й лікарю — ні. Погоджує фінансист — не той, хто створив запит (розділення обов'язків).» (recorded, not implemented) |
| `PreauthReject` | `finance.preauth_reject` | LAB_ADMIN, FINANCIER | rights map v3, 24.11.2026, row 121 («Рішення» columns); «Коментар»: «Див. №120.» (recorded, not implemented) |
| `PreauthCancel` | `finance.preauth_cancel` | LAB_ADMIN, PHLEBOTOMIST, SENIOR_NURSE, REGISTRAR, FINANCIER | rights map v3, 24.11.2026, row 122 («Рішення» columns); SENIOR_NURSE also by R67 (every right of PHLEBOTOMIST; plan step 2); «Коментар»: «Лікарю-лаборанту не потрібне. Скасувати може автор запиту або фінансист.» (recorded, not implemented) |
| `PreauthApply` | `finance.preauth_apply` | LAB_ADMIN, PHLEBOTOMIST, SENIOR_NURSE, REGISTRAR | rights map v3, 24.11.2026, row 123 («Рішення» columns); SENIOR_NURSE also by R67 (every right of PHLEBOTOMIST; plan step 2); «Коментар»: «Лікарю-лаборанту не потрібне. Застосовує до замовлення реєстратура/пункт забору.» (recorded, not implemented) |
| `CashRead` | `finance.cash_read` | LAB_ADMIN, PHLEBOTOMIST, SENIOR_NURSE, REGISTRAR, FINANCIER | rights map v3, 24.11.2026, row 124 («Рішення» columns); SENIOR_NURSE also by R67 (every right of PHLEBOTOMIST; plan step 2); «Коментар»: «Фінансист контролює каси й передачі, касири (реєстратор, медсестра) працюють зі змінами.» (recorded, not implemented) |
| `CashRegisterEdit` | `finance.cash_register_edit` | LAB_ADMIN, FINANCIER | rights map v3, 24.11.2026, row 125 («Рішення» columns); «Коментар»: «Налаштування каси — фінансист.» (recorded, not implemented) |
| `CashShiftOpen` | `finance.cash_shift_open` | LAB_ADMIN, PHLEBOTOMIST, SENIOR_NURSE, REGISTRAR | rights map v3, 24.11.2026, row 126 («Рішення» columns); SENIOR_NURSE also by R67 (every right of PHLEBOTOMIST; plan step 2); condition not implemented (sheet «Умови», agreed/not agreed empty): Медсестра пункту забору, Реєстратор — «Відкрити/закрити лише власну зміну на своїй касі» (Свої дані); «Коментар»: «Каса — реєстратор і медсестра (касири).» (recorded, not implemented) |
| `CashShiftClose` | `finance.cash_shift_close` | LAB_ADMIN, PHLEBOTOMIST, SENIOR_NURSE, REGISTRAR | rights map v3, 24.11.2026, row 127 («Рішення» columns); SENIOR_NURSE also by R67 (every right of PHLEBOTOMIST; plan step 2); «Коментар»: «Каса — реєстратор і медсестра (касири).» (recorded, not implemented) |
| `FiscalReceiptConfirm` | `finance.fiscal_receipt_confirm` | LAB_ADMIN, PHLEBOTOMIST, SENIOR_NURSE, REGISTRAR | rights map v3, 24.11.2026, row 128 («Рішення» columns); SENIOR_NURSE also by R67 (every right of PHLEBOTOMIST; plan step 2); «Коментар»: «Каса — реєстратор і медсестра (касири).» (recorded, not implemented) |
| `FiscalReceiptFail` | `finance.fiscal_receipt_fail` | LAB_ADMIN, PHLEBOTOMIST, SENIOR_NURSE, REGISTRAR | rights map v3, 24.11.2026, row 129 («Рішення» columns); SENIOR_NURSE also by R67 (every right of PHLEBOTOMIST; plan step 2); «Коментар»: «Каса — реєстратор і медсестра (касири).» (recorded, not implemented) |
| `FiscalReceiptRetry` | `finance.fiscal_receipt_retry` | LAB_ADMIN, PHLEBOTOMIST, SENIOR_NURSE, REGISTRAR | rights map v3, 24.11.2026, row 130 («Рішення» columns); SENIOR_NURSE also by R67 (every right of PHLEBOTOMIST; plan step 2); «Коментар»: «Каса — реєстратор і медсестра (касири).» (recorded, not implemented) |
| `FinanceExportCreate` | `finance.export_create` | LAB_ADMIN, REGISTRAR | rights map v3, 24.11.2026, row 131 («Рішення» columns); «Коментар»: «Пакет формує реєстратор (касир).» (recorded, not implemented) |
| `FinanceExportMarkSent` | `finance.export_mark_sent` | LAB_ADMIN, REGISTRAR | rights map v3, 24.11.2026, row 132 («Рішення» columns); «Коментар»: «Див. №131.» (recorded, not implemented) |
| `FinanceExportConfirm` | `finance.export_confirm` | LAB_ADMIN, FINANCIER | rights map v3, 24.11.2026, row 133 («Рішення» columns); condition not implemented (sheet «Умови», agreed/not agreed empty): Фінансист — «Підтверджує не той, хто сформував пакет» (Розділення обов'язків); «Коментар»: «Реєстратор і формує пакет (№131), і підтверджує його — немає контролю «чотирьох очей». Підтвердження — адміністратор/бухгалтер. Підтверджує фінансист — не той, хто формував пакет.» (recorded, not implemented) |
| `FinanceExportCancel` | `finance.export_cancel` | LAB_ADMIN, FINANCIER | rights map v3, 24.11.2026, row 134 («Рішення» columns); «Коментар»: «Скасування передачі — фінансист.» (recorded, not implemented) |
| `FinanceReportsRead` | `finance.reports_read` | LAB_ADMIN, LAB_DOCTOR, FINANCIER | rights map v3, 24.11.2026, row 135 («Рішення» columns); «Коментар»: «Фінансові звіти — фінансист і завідувач.» (recorded, not implemented) |
| `PerformerSettlementsRead` | `finance.performer_settlements_read` | LAB_ADMIN, LAB_DOCTOR, FINANCIER | rights map v3, 24.11.2026, row 136 («Рішення» columns); «Коментар»: «Розрахунки — фінансист, якість виконавців — завідувач.» (recorded, not implemented) |
| `PerformerInvoiceCreate` | `finance.performer_invoice_create` | LAB_ADMIN, FINANCIER | rights map v3, 24.11.2026, row 137 («Рішення» columns); «Коментар»: «Рахунки виконавців веде фінансист.» (recorded, not implemented) |
| `PerformerInvoiceReconcile` | `finance.performer_invoice_reconcile` | LAB_ADMIN, FINANCIER | rights map v3, 24.11.2026, row 138 («Рішення» columns); «Коментар»: «Звірку робить фінансист.» (recorded, not implemented) |
| `PerformerInvoiceResolve` | `finance.performer_invoice_resolve` | LAB_ADMIN, LAB_DOCTOR | rights map v3, 24.11.2026, row 139 («Рішення» columns); «Коментар»: «Розбіжність приймає завідувач — друга пара очей перед оплатою.» (recorded, not implemented) |
| `PerformerInvoicePay` | `finance.performer_invoice_pay` | LAB_ADMIN, FINANCIER | rights map v3, 24.11.2026, row 140 («Рішення» columns); condition not implemented (sheet «Умови», agreed/not agreed empty): Фінансист — «Лише після звірки (№138) і прийняття розбіжності (№139); не той, хто зареєстрував рахунок» (Розділення обов'язків); «Коментар»: «Та сама роль реєструє, звіряє і оплачує рахунок. Оплату відокремити від реєстрації/звірки. Оплачує фінансист після звірки й прийняття розбіжності.» (recorded, not implemented) |
| `PerformerInvoiceCancel` | `finance.performer_invoice_cancel` | LAB_ADMIN, FINANCIER | rights map v3, 24.11.2026, row 141 («Рішення» columns); «Коментар»: «Скасування рахунку — фінансист.» (recorded, not implemented) |
| `PerformerEvaluationSave` | `finance.performer_evaluation_save` | LAB_ADMIN, LAB_DOCTOR | rights map v3, 24.11.2026, row 142 («Рішення» columns); «Коментар»: «Оцінка якості виконавця (ISO 15189 6.8) — завідувач.» (recorded, not implemented) |
| `PayerDelete` | `billing.payer_delete` | LAB_ADMIN, FINANCIER | rights map v3, 24.11.2026, row 143 («Рішення» columns); «Коментар»: «Платники й прайси — фінансист.» (recorded, not implemented) |
| `PriceListDelete` | `billing.price_list_delete` | LAB_ADMIN, FINANCIER | rights map v3, 24.11.2026, row 144 («Рішення» columns); «Коментар»: «Платники й прайси — фінансист.» (recorded, not implemented) |
| `PricePackageEdit` | `billing.price_package_edit` | LAB_ADMIN, FINANCIER | rights map v3, 24.11.2026, row 145 («Рішення» columns); «Коментар»: «Платники й прайси — фінансист.» (recorded, not implemented) |
| `PricePackageDelete` | `billing.price_package_delete` | LAB_ADMIN, FINANCIER | rights map v3, 24.11.2026, row 146 («Рішення» columns); «Коментар»: «Платники й прайси — фінансист.» (recorded, not implemented) |
| `PriceListPricesImport` | `billing.price_list_prices_import` | LAB_ADMIN, FINANCIER | rights map v3, 24.11.2026, row 147 («Рішення» columns); «Коментар»: «Платники й прайси — фінансист.» (recorded, not implemented) |
| `BillingQuote` | `billing.quote` | LAB_ADMIN, LAB_DOCTOR, LAB_TECHNICIAN, PHLEBOTOMIST, SENIOR_NURSE, COURIER, REGISTRAR, PATHOLOGY_REGISTRAR, FINANCIER | rights map v3, 24.11.2026, row 148 («Рішення» columns); SENIOR_NURSE also by R67 (every right of PHLEBOTOMIST; plan step 2); «Коментар»: «Попередній розрахунок вартості потрібен реєстратору патоморфології та фінансисту.» (recorded, not implemented) |
| `OrderRecalculate` | `results.recalculate` | LAB_ADMIN, LAB_DOCTOR, LAB_TECHNICIAN | rights map v3, 24.11.2026, row 6 («Рішення» columns) |
| `OrderTestAcceptAttempt` | `results.accept_attempt` | LAB_ADMIN, LAB_DOCTOR, LAB_TECHNICIAN | rights map v3, 24.11.2026, row 7 («Рішення» columns) |
| `CalibrationsRead` | `calibration.read` | LAB_ADMIN, LAB_DOCTOR, LAB_TECHNICIAN | rights map v3, 24.11.2026, row 8 («Рішення» columns) |
| `CalibrationCreate` | `calibration.create` | LAB_ADMIN, LAB_DOCTOR, LAB_TECHNICIAN | rights map v3, 24.11.2026, row 9 («Рішення» columns) |
| `CalibrationUpdate` | `calibration.update` | LAB_ADMIN, LAB_DOCTOR, LAB_TECHNICIAN | rights map v3, 24.11.2026, row 10 («Рішення» columns); condition not implemented (sheet «Умови», agreed/not agreed empty): Фельдшер-лаборант — «Лише власні записи калібрування, до затвердження» (Автор запису) |
| `CalibrationDelete` | `calibration.delete` | LAB_ADMIN, LAB_DOCTOR | rights map v3, 24.11.2026, row 11 («Рішення» columns) |
| `CriticalAlertsRead` | `critical_alerts.read` | LAB_ADMIN, LAB_DOCTOR, LAB_TECHNICIAN, SENIOR_NURSE | rights map v3, 24.11.2026, row 12 («Рішення» columns); «Коментар»: «Старша медсестра — ланка ескалації критичних результатів (FR-GAP-020).» (recorded, not implemented) |
| `CriticalAlertsRun` | `critical_alerts.run` | LAB_ADMIN, LAB_DOCTOR, SENIOR_NURSE | rights map v3, 24.11.2026, row 13 («Рішення» columns); condition not implemented (sheet «Умови», agreed/not agreed empty): Старша медсестра — «Лише результати, що не підтверджені лікарем за N хв, і лише свого відділення» (Перевірка статусу); «Коментар»: «Ескалацію критичних результатів веде лікар/завідувач (FR-GAP-020); лише адміністратору — замало. Старша медсестра — ланка ескалації критичних результатів (FR-GAP-020).» (recorded, not implemented) |
| `PatientDuplicatesRead` | `patients.duplicates_read` | LAB_ADMIN, LAB_DOCTOR, LAB_TECHNICIAN, PHLEBOTOMIST, SENIOR_NURSE, REGISTRAR | rights map v3, 24.11.2026, row 14 («Рішення» columns); SENIOR_NURSE also by R67 (every right of PHLEBOTOMIST; plan step 2); «Коментар»: «Медсестра теж реєструє замовлення (ТЗ 3.2, 4.1) — має бачити можливі дублікати.» (recorded, not implemented) |
| `PatientConsentsRead` | `patients.consents_read` | LAB_ADMIN, LAB_DOCTOR, LAB_TECHNICIAN, PHLEBOTOMIST, SENIOR_NURSE, REGISTRAR | rights map v3, 24.11.2026, row 15 («Рішення» columns); SENIOR_NURSE also by R67 (every right of PHLEBOTOMIST; plan step 2) |
| `PatientConsentSet` | `patients.consent_set` | LAB_ADMIN, PHLEBOTOMIST, SENIOR_NURSE, REGISTRAR | rights map v3, 24.11.2026, row 16 («Рішення» columns); SENIOR_NURSE also by R67 (every right of PHLEBOTOMIST; plan step 2); condition not implemented (sheet «Умови», agreed/not agreed empty): Медсестра пункту забору, Реєстратор — «Лише для пацієнта поточного замовлення; зміна — з підписом пацієнта» (Контекст); «Коментар»: «Згоду фіксують при реєстрації/заборі (FR-GAP-003). Лікар-лаборант і фельдшер не змінюють згоду пацієнта.» (recorded, not implemented) |
| `SopsRead` | `sop.read` | LAB_ADMIN, LAB_DOCTOR, LAB_TECHNICIAN | rights map v3, 24.11.2026, row 17 («Рішення» columns) |
| `SopCreate` | `sop.create` | LAB_ADMIN, LAB_DOCTOR | rights map v3, 24.11.2026, row 18 («Рішення» columns); condition not implemented (sheet «Умови», agreed/not agreed empty): Лікар-лаборант / завідувач КДЛ — «Автор версії СОП ≠ той, хто вводить у дію (№19)» (Розділення обов'язків) |
| `SopActivate` | `sop.activate` | LAB_ADMIN, LAB_DOCTOR | rights map v3, 24.11.2026, row 19 («Рішення» columns) |
| `SopsForScreenRead` | `sop.for_screen_read` | LAB_ADMIN, LAB_DOCTOR, PATHOLOGIST, LAB_TECHNICIAN, HISTOTECHNICIAN, PHLEBOTOMIST, SENIOR_NURSE, COURIER, LOGISTICS_MAN, REGISTRAR, PATHOLOGY_REGISTRAR, FINANCIER | rights map v3, 24.11.2026, row 20 («Рішення» columns); SENIOR_NURSE also by R67 (every right of PHLEBOTOMIST; plan step 2); «Коментар»: «Загальне право всіх співробітників — додано новим ролям.» (recorded, not implemented) |
| `SopAcknowledge` | `sop.acknowledge` | LAB_ADMIN, LAB_DOCTOR, PATHOLOGIST, LAB_TECHNICIAN, HISTOTECHNICIAN, PHLEBOTOMIST, SENIOR_NURSE, COURIER, LOGISTICS_MAN, REGISTRAR, PATHOLOGY_REGISTRAR, FINANCIER | rights map v3, 24.11.2026, row 21 («Рішення» columns); SENIOR_NURSE also by R67 (every right of PHLEBOTOMIST; plan step 2); «Коментар»: «Загальне право всіх співробітників — додано новим ролям.» (recorded, not implemented) |
| `SopAcknowledgementsRead` | `sop.acknowledgements_read` | LAB_ADMIN, LAB_DOCTOR | rights map v3, 24.11.2026, row 22 («Рішення» columns) |
| `CompetenciesRead` | `competency.read` | LAB_ADMIN, LAB_DOCTOR, LAB_TECHNICIAN | rights map v3, 24.11.2026, row 23 («Рішення» columns) |
| `CompetencyGrant` | `competency.grant` | LAB_ADMIN, LAB_DOCTOR | rights map v3, 24.11.2026, row 24 («Рішення» columns); condition not implemented (sheet «Умови», agreed/not agreed empty): Лікар-лаборант / завідувач КДЛ — «Не можна надати допуск самому собі» (Розділення обов'язків) |
| `CompetencyRevoke` | `competency.revoke` | LAB_ADMIN, LAB_DOCTOR | rights map v3, 24.11.2026, row 25 («Рішення» columns) |
| `PatientMergePreview` | `patients.merge_preview` | LAB_ADMIN | rights map v3, 24.11.2026, row 26 («Рішення» columns) |
| `PatientMerge` | `patients.merge` | LAB_ADMIN | rights map v3, 24.11.2026, row 27 («Рішення» columns) |
| `PatientMergesRead` | `patients.merges_read` | LAB_ADMIN, LAB_DOCTOR, REGISTRAR | rights map v3, 24.11.2026, row 28 («Рішення» columns) |
| `BiobankRetrieve` | `biobank.retrieve` | LAB_ADMIN, LAB_DOCTOR, LAB_TECHNICIAN | rights map v3, 24.11.2026, row 29 («Рішення» columns) |
| `BiobankDisposalActRead` | `biobank.disposal_act_read` | LAB_ADMIN, LAB_DOCTOR, LAB_TECHNICIAN | rights map v3, 24.11.2026, row 30 («Рішення» columns) |
| `ReagentConsumptionRead` | `reagents.consumption_read` | LAB_ADMIN, LAB_DOCTOR, LAB_TECHNICIAN | rights map v3, 24.11.2026, row 31 («Рішення» columns) |
| `SampleExternalBarcodeBind` | `specimens.external_barcode_bind` | LAB_ADMIN, LAB_DOCTOR, LAB_TECHNICIAN, PHLEBOTOMIST, SENIOR_NURSE, REGISTRAR | rights map v3, 24.11.2026, row 32 («Рішення» columns); SENIOR_NURSE also by R67 (every right of PHLEBOTOMIST; plan step 2) |
| `SampleExternalBarcodeUnbind` | `specimens.external_barcode_unbind` | LAB_ADMIN, LAB_DOCTOR, LAB_TECHNICIAN, PHLEBOTOMIST, SENIOR_NURSE, REGISTRAR | rights map v3, 24.11.2026, row 33 («Рішення» columns); SENIOR_NURSE also by R67 (every right of PHLEBOTOMIST; plan step 2) |
| `PreanalyticsRead` | `preanalytics.read` | LAB_ADMIN, LAB_DOCTOR, LAB_TECHNICIAN, PHLEBOTOMIST, SENIOR_NURSE, COURIER, LOGISTICS_MAN | rights map v3, 24.11.2026, row 34 («Рішення» columns); SENIOR_NURSE also by R67 (every right of PHLEBOTOMIST; plan step 2); condition not implemented (sheet «Умови», agreed/not agreed empty): Кур'єр, Логіст, Медсестра пункту забору — «Кур'єр — лише свої маршрути; медсестра — маршрути свого пункту; логіст — усі» (Свої дані / підрозділ); «Коментар»: «Кур'єр має право сканувати контрольну точку (№39), медсестра — призначати маршрут (№38), фельдшер приймає проби, але ніхто з них не бачить преаналітики/маршрутів. Дати перегляд (кур'єру — лише власні маршрути, медсестрі — свій пункт). Додано перегляд: роль має дію в цьому розділі, але не бачила екран.» (recorded, not implemented) |
| `CourierRouteCreate` | `logistics.route_create` | LAB_ADMIN, LOGISTICS_MAN | rights map v3, 24.11.2026, row 35 («Рішення» columns); «Коментар»: «Маршрути кур'єрів планує логіст (роль розділено 24.11).» (recorded, not implemented) |
| `CourierRouteUpdate` | `logistics.route_update` | LAB_ADMIN, LOGISTICS_MAN | rights map v3, 24.11.2026, row 36 («Рішення» columns); «Коментар»: «Маршрути кур'єрів планує логіст (роль розділено 24.11).» (recorded, not implemented) |
| `CourierRouteDelete` | `logistics.route_delete` | LAB_ADMIN, LOGISTICS_MAN | rights map v3, 24.11.2026, row 37 («Рішення» columns); «Коментар»: «Маршрути кур'єрів планує логіст (роль розділено 24.11).» (recorded, not implemented) |
| `ManifestRouteAssign` | `logistics.manifest_route_assign` | LAB_ADMIN, PHLEBOTOMIST, SENIOR_NURSE, LOGISTICS_MAN | rights map v3, 24.11.2026, row 38 («Рішення» columns); SENIOR_NURSE also by R67 (every right of PHLEBOTOMIST; plan step 2); «Коментар»: «Маніфест на маршрут призначає логіст і медсестра пункту; кур'єр лише виконує маршрут.» (recorded, not implemented) |
| `CourierCheckpointScan` | `logistics.checkpoint_scan` | LAB_ADMIN, PHLEBOTOMIST, SENIOR_NURSE, COURIER | rights map v3, 24.11.2026, row 39 («Рішення» columns); SENIOR_NURSE also by R67 (every right of PHLEBOTOMIST; plan step 2); condition not implemented (sheet «Умови», agreed/not agreed empty): Кур'єр — «Сканувати лише точки свого маршруту» (Свої дані) |
| `TransportContainersRead` | `logistics.containers_read` | LAB_ADMIN, LAB_DOCTOR, LAB_TECHNICIAN, PHLEBOTOMIST, SENIOR_NURSE, COURIER, LOGISTICS_MAN, REGISTRAR | rights map v3, 24.11.2026, row 40 («Рішення» columns); SENIOR_NURSE also by R67 (every right of PHLEBOTOMIST; plan step 2); «Коментар»: «Додано перегляд: роль має дію в цьому розділі, але не бачила екран.» (recorded, not implemented) |
| `ContainerTypeCreate` | `logistics.container_type_create` | LAB_ADMIN, LOGISTICS_MAN | rights map v3, 24.11.2026, row 41 («Рішення» columns); «Коментар»: «Типи тари — довідник логістики, веде логіст.» (recorded, not implemented) |
| `ContainerTypeUpdate` | `logistics.container_type_update` | LAB_ADMIN, LOGISTICS_MAN | rights map v3, 24.11.2026, row 42 («Рішення» columns); «Коментар»: «Типи тари — довідник логістики, веде логіст.» (recorded, not implemented) |
| `ContainerTypeDelete` | `logistics.container_type_delete` | LAB_ADMIN, LOGISTICS_MAN | rights map v3, 24.11.2026, row 43 («Рішення» columns); «Коментар»: «Типи тари — довідник логістики, веде логіст.» (recorded, not implemented) |
| `ContainerCreate` | `logistics.container_create` | LAB_ADMIN, LAB_TECHNICIAN, PHLEBOTOMIST, SENIOR_NURSE, COURIER, REGISTRAR | rights map v3, 24.11.2026, row 44 («Рішення» columns); SENIOR_NURSE also by R67 (every right of PHLEBOTOMIST; plan step 2); condition not implemented (sheet «Умови», agreed/not agreed empty): Медсестра пункту забору, Кур'єр, Реєстратор, Фельдшер-лаборант — «Контейнери лише свого пункту забору / підрозділу (№44–49)» (Підрозділ) |
| `ContainerDelete` | `logistics.container_delete` | LAB_ADMIN, LAB_TECHNICIAN, PHLEBOTOMIST, SENIOR_NURSE | rights map v3, 24.11.2026, row 45 («Рішення» columns); SENIOR_NURSE also by R67 (every right of PHLEBOTOMIST; plan step 2); condition not implemented (sheet «Умови», agreed/not agreed empty): Фельдшер-лаборант, Медсестра пункту забору — «Видалити лише порожній або ще не відправлений контейнер» (Перевірка статусу); «Коментар»: «Видаляти лише порожній/ще не відправлений контейнер. Кур'єру та реєстратору видалення не потрібне.» (recorded, not implemented) |
| `ContainerPack` | `logistics.container_pack` | LAB_ADMIN, LAB_TECHNICIAN, PHLEBOTOMIST, SENIOR_NURSE, COURIER, REGISTRAR | rights map v3, 24.11.2026, row 46 («Рішення» columns); SENIOR_NURSE also by R67 (every right of PHLEBOTOMIST; plan step 2) |
| `ContainerUnpack` | `logistics.container_unpack` | LAB_ADMIN, LAB_TECHNICIAN, PHLEBOTOMIST, SENIOR_NURSE, COURIER, REGISTRAR | rights map v3, 24.11.2026, row 47 («Рішення» columns); SENIOR_NURSE also by R67 (every right of PHLEBOTOMIST; plan step 2) |
| `ContainerSeal` | `logistics.container_seal` | LAB_ADMIN, LAB_TECHNICIAN, PHLEBOTOMIST, SENIOR_NURSE, COURIER, REGISTRAR | rights map v3, 24.11.2026, row 48 («Рішення» columns); SENIOR_NURSE also by R67 (every right of PHLEBOTOMIST; plan step 2) |
| `ContainerDispatch` | `logistics.container_dispatch` | LAB_ADMIN, LAB_TECHNICIAN, PHLEBOTOMIST, SENIOR_NURSE, COURIER, REGISTRAR | rights map v3, 24.11.2026, row 49 («Рішення» columns); SENIOR_NURSE also by R67 (every right of PHLEBOTOMIST; plan step 2) |
| `ContainerReceive` | `logistics.container_receive` | LAB_ADMIN, LAB_TECHNICIAN | rights map v3, 24.11.2026, row 50 («Рішення» columns); «Коментар»: «Приймання — LAB_TECHNICIAN (ТЗ 4.3). Кур'єр не може «прийняти» власну доставку (конфлікт інтересів); реєстратор не працює з логістикою.» (recorded, not implemented) |
| `ContainerReturn` | `logistics.container_return` | LAB_ADMIN, LAB_TECHNICIAN, COURIER | rights map v3, 24.11.2026, row 51 («Рішення» columns); «Коментар»: «Повернення тари — лабораторія/кур'єр; реєстратору не потрібне.» (recorded, not implemented) |
| `ContainerMarkLost` | `logistics.container_mark_lost` | LAB_ADMIN, LAB_DOCTOR, LAB_TECHNICIAN, LOGISTICS_MAN | rights map v3, 24.11.2026, row 52 («Рішення» columns); condition not implemented (sheet «Умови», agreed/not agreed empty): Фельдшер-лаборант, Лікар-лаборант / завідувач КДЛ — «Не може позначити той, хто відправляв або перевозив контейнер» (Розділення обов'язків); «Коментар»: «Позначка «втрачено» — інцидент (CAPA). Не повинен ставити той, хто перевозив (кур'єр) чи відправляв; фіксує лабораторія, завідувач бачить. Втрату контейнера фіксує логіст або лабораторія — не той, хто перевозив.» (recorded, not implemented) |
| `ReportArchiveCreate` | `reports.archive_create` | LAB_ADMIN, LAB_DOCTOR, LAB_TECHNICIAN | rights map v3, 24.11.2026, row 53 («Рішення» columns) |
| `ReportTemplatesRead` | `reports.templates_read` | LAB_ADMIN, LAB_DOCTOR, LAB_TECHNICIAN | rights map v3, 24.11.2026, row 54 («Рішення» columns) |
| `ReportTemplateCreate` | `reports.template_create` | LAB_ADMIN | rights map v3, 24.11.2026, row 55 («Рішення» columns) |
| `ReportTemplateUpdate` | `reports.template_update` | LAB_ADMIN | rights map v3, 24.11.2026, row 56 («Рішення» columns) |
| `ReportTemplateActivate` | `reports.template_activate` | LAB_ADMIN | rights map v3, 24.11.2026, row 57 («Рішення» columns) |
| `ReportTemplateDelete` | `reports.template_delete` | LAB_ADMIN | rights map v3, 24.11.2026, row 58 («Рішення» columns) |
| `BloodGroupJournalRead` | `reports.blood_group_journal_read` | LAB_ADMIN, LAB_DOCTOR, LAB_TECHNICIAN, REGISTRAR | rights map v3, 24.11.2026, row 59 («Рішення» columns) |
| `SectionJournalExport` | `sections.journal_export` | LAB_ADMIN, LAB_DOCTOR, LAB_TECHNICIAN | rights map v3, 24.11.2026, row 60 («Рішення» columns); condition not implemented (sheet «Умови», agreed/not agreed empty): Лікар-лаборант / завідувач КДЛ, Фельдшер-лаборант — «Експорт журналу лише свого відділення (FR-SEC)» (Підрозділ) |
| `StatDailyRebuild` | `reports.stat_daily_rebuild` | LAB_ADMIN, LAB_DOCTOR | rights map v3, 24.11.2026, row 61 («Рішення» columns); «Коментар»: «Перерахунок добової статистики — службова/важка операція; кур'єру, медсестрі, реєстратору й фельдшеру не потрібна (бажано — лише фонове завдання).» (recorded, not implemented) |
| `NotificationsRead` | `notifications.read` | LAB_ADMIN, LAB_DOCTOR, REGISTRAR | rights map v3, 24.11.2026, row 62 («Рішення» columns) |
| `NotificationRetry` | `notifications.retry` | LAB_ADMIN, LAB_DOCTOR, REGISTRAR | rights map v3, 24.11.2026, row 63 («Рішення» columns) |
| `NotificationsRun` | `notifications.run` | LAB_ADMIN | rights map v3, 24.11.2026, row 64 («Рішення» columns) |
| `NotificationChannelSet` | `notifications.channel_set` | LAB_ADMIN | rights map v3, 24.11.2026, row 65 («Рішення» columns) |
| `QueueSetupRead` | `queue.setup_read` | LAB_ADMIN, LAB_DOCTOR, PHLEBOTOMIST, SENIOR_NURSE, REGISTRAR | rights map v3, 24.11.2026, row 149 («Рішення» columns); SENIOR_NURSE also by R67 (every right of PHLEBOTOMIST; plan step 2); «Коментар»: «Черга — робоче місце медсестри/реєстратора (FR-QUE-004); вони мають бачити послуги, кабінети, звіт. Лікарю — лише звіт.» (recorded, not implemented) |
| `QueueTicketsRead` | `queue.tickets_read` | LAB_ADMIN, PHLEBOTOMIST, SENIOR_NURSE, REGISTRAR | rights map v3, 24.11.2026, row 150 («Рішення» columns); SENIOR_NURSE also by R67 (every right of PHLEBOTOMIST; plan step 2) |
| `QueueServiceEdit` | `queue.service_edit` | LAB_ADMIN | rights map v3, 24.11.2026, row 151 («Рішення» columns) |
| `QueueRoomEdit` | `queue.room_edit` | LAB_ADMIN | rights map v3, 24.11.2026, row 152 («Рішення» columns) |
| `QueueTicketIssue` | `queue.ticket_issue` | LAB_ADMIN, PHLEBOTOMIST, SENIOR_NURSE, REGISTRAR | rights map v3, 24.11.2026, row 153 («Рішення» columns); SENIOR_NURSE also by R67 (every right of PHLEBOTOMIST; plan step 2) |
| `QueueCallNext` | `queue.call_next` | LAB_ADMIN, PHLEBOTOMIST, SENIOR_NURSE, REGISTRAR | rights map v3, 24.11.2026, row 154 («Рішення» columns); SENIOR_NURSE also by R67 (every right of PHLEBOTOMIST; plan step 2) |
| `QueueTicketRecall` | `queue.ticket_recall` | LAB_ADMIN, PHLEBOTOMIST, SENIOR_NURSE, REGISTRAR | rights map v3, 24.11.2026, row 155 («Рішення» columns); SENIOR_NURSE also by R67 (every right of PHLEBOTOMIST; plan step 2) |
| `QueueTicketStart` | `queue.ticket_start` | LAB_ADMIN, PHLEBOTOMIST, SENIOR_NURSE, REGISTRAR | rights map v3, 24.11.2026, row 156 («Рішення» columns); SENIOR_NURSE also by R67 (every right of PHLEBOTOMIST; plan step 2) |
| `QueueTicketDone` | `queue.ticket_done` | LAB_ADMIN, PHLEBOTOMIST, SENIOR_NURSE, REGISTRAR | rights map v3, 24.11.2026, row 157 («Рішення» columns); SENIOR_NURSE also by R67 (every right of PHLEBOTOMIST; plan step 2) |
| `QueueTicketNoShow` | `queue.ticket_no_show` | LAB_ADMIN, PHLEBOTOMIST, SENIOR_NURSE, REGISTRAR | rights map v3, 24.11.2026, row 158 («Рішення» columns); SENIOR_NURSE also by R67 (every right of PHLEBOTOMIST; plan step 2) |
| `QueueTicketReturn` | `queue.ticket_return` | LAB_ADMIN, PHLEBOTOMIST, SENIOR_NURSE, REGISTRAR | rights map v3, 24.11.2026, row 159 («Рішення» columns); SENIOR_NURSE also by R67 (every right of PHLEBOTOMIST; plan step 2) |
| `QueueTicketCancel` | `queue.ticket_cancel` | LAB_ADMIN, PHLEBOTOMIST, SENIOR_NURSE, REGISTRAR | rights map v3, 24.11.2026, row 160 («Рішення» columns); SENIOR_NURSE also by R67 (every right of PHLEBOTOMIST; plan step 2) |
| `QueueTicketLinkOrder` | `queue.ticket_link_order` | LAB_ADMIN, PHLEBOTOMIST, SENIOR_NURSE, REGISTRAR | rights map v3, 24.11.2026, row 161 («Рішення» columns); SENIOR_NURSE also by R67 (every right of PHLEBOTOMIST; plan step 2) |
| `PartnerKeysRead` | `partner.keys_read` | LAB_ADMIN | rights map v3, 24.11.2026, row 162 («Рішення» columns) |
| `PartnerKeyIssue` | `partner.key_issue` | LAB_ADMIN | rights map v3, 24.11.2026, row 163 («Рішення» columns) |
| `PartnerKeyRevoke` | `partner.key_revoke` | LAB_ADMIN | rights map v3, 24.11.2026, row 164 («Рішення» columns) |
| `PortalLinkIssue` | `portal.link_issue` | LAB_ADMIN, LAB_DOCTOR, PHLEBOTOMIST, SENIOR_NURSE, REGISTRAR | rights map v3, 24.11.2026, row 4 («Рішення» columns); SENIOR_NURSE also by R67 (every right of PHLEBOTOMIST; plan step 2); condition not implemented (sheet «Умови», agreed/not agreed empty): Реєстратор, Медсестра пункту забору — «Лише для замовлення у статусі RELEASED (результати видано)» (Перевірка статусу); «Коментар»: «Посилання на кабінет пацієнта = доступ до результатів; за ТЗ 3.2 видача — реєстратура/медсестра. Фельдшеру-лаборанту не потрібне.» (recorded, not implemented) |
| `PathologyRead` | `pathology.read` | LAB_ADMIN, PATHOLOGIST, HISTOTECHNICIAN, PATHOLOGY_REGISTRAR | rights map v3, 24.11.2026, row 165 («Рішення» columns); «Коментар»: «Патоморфологію передано окремим ролям (22.11): лікар → патологоанатом, фельдшер → лаборант-гістолог, реєстратор → реєстратор прийому патоморфології.» (recorded, not implemented) |
| `PathologyReferralCreate` | `pathology.referral_create` | LAB_ADMIN, PATHOLOGIST, PATHOLOGY_REGISTRAR | rights map v3, 24.11.2026, row 166 («Рішення» columns); «Коментар»: «Патоморфологію передано окремим ролям (22.11): лікар → патологоанатом, фельдшер → лаборант-гістолог, реєстратор → реєстратор прийому патоморфології. Направлення на консультацію (зовнішні скельця) реєструє реєстратор прийому, первинні — приходять із МІС.» (recorded, not implemented) |
| `PathologyIntakeAccept` | `pathology.intake_accept` | LAB_ADMIN, PATHOLOGIST, HISTOTECHNICIAN, PATHOLOGY_REGISTRAR | rights map v3, 24.11.2026, row 167 («Рішення» columns); «Коментар»: «Патоморфологію передано окремим ролям (22.11): лікар → патологоанатом, фельдшер → лаборант-гістолог, реєстратор → реєстратор прийому патоморфології.» (recorded, not implemented) |
| `PathologyIntakeReject` | `pathology.intake_reject` | LAB_ADMIN, PATHOLOGIST, HISTOTECHNICIAN, PATHOLOGY_REGISTRAR | rights map v3, 24.11.2026, row 168 («Рішення» columns); «Коментар»: «Патоморфологію передано окремим ролям (22.11): лікар → патологоанатом, фельдшер → лаборант-гістолог, реєстратор → реєстратор прийому патоморфології.» (recorded, not implemented) |
| `PathologyIntakeQuery` | `pathology.intake_query` | LAB_ADMIN, PATHOLOGIST | rights map v3, 24.11.2026, row 169 («Рішення» columns); «Коментар»: «Патоморфологію передано окремим ролям (22.11): лікар → патологоанатом, фельдшер → лаборант-гістолог, реєстратор → реєстратор прийому патоморфології.» (recorded, not implemented) |
| `PathologyGrossSave` | `pathology.gross_save` | LAB_ADMIN, PATHOLOGIST | rights map v3, 24.11.2026, row 170 («Рішення» columns); condition not implemented (sheet «Умови», agreed/not agreed empty): Лікар-патологоанатом — «Вирізка — лікар; лаборант-гістолог — лише під наглядом, якщо замовник увімкне (Q-26)» (Налаштування); «Коментар»: «Патоморфологію передано окремим ролям (22.11): лікар → патологоанатом, фельдшер → лаборант-гістолог, реєстратор → реєстратор прийому патоморфології.» (recorded, not implemented) |
| `PathologyStageScan` | `pathology.stage_scan` | LAB_ADMIN, PATHOLOGIST, HISTOTECHNICIAN | rights map v3, 24.11.2026, row 171 («Рішення» columns); «Коментар»: «Патоморфологію передано окремим ролям (22.11): лікар → патологоанатом, фельдшер → лаборант-гістолог, реєстратор → реєстратор прийому патоморфології.» (recorded, not implemented) |
| `PathologyStageAdvance` | `pathology.stage_advance` | LAB_ADMIN, PATHOLOGIST, HISTOTECHNICIAN | rights map v3, 24.11.2026, row 172 («Рішення» columns); «Коментар»: «Патоморфологію передано окремим ролям (22.11): лікар → патологоанатом, фельдшер → лаборант-гістолог, реєстратор → реєстратор прийому патоморфології.» (recorded, not implemented) |
| `PathologyAdditionalStudy` | `pathology.additional_study` | LAB_ADMIN, PATHOLOGIST | rights map v3, 24.11.2026, row 173 («Рішення» columns); «Коментар»: «Патоморфологію передано окремим ролям (22.11): лікар → патологоанатом, фельдшер → лаборант-гістолог, реєстратор → реєстратор прийому патоморфології.» (recorded, not implemented) |
| `PathologySlideReady` | `pathology.slide_ready` | LAB_ADMIN, PATHOLOGIST, HISTOTECHNICIAN | rights map v3, 24.11.2026, row 174 («Рішення» columns); «Коментар»: «Патоморфологію передано окремим ролям (22.11): лікар → патологоанатом, фельдшер → лаборант-гістолог, реєстратор → реєстратор прийому патоморфології.» (recorded, not implemented) |
| `PathologyReportSave` | `pathology.report_save` | LAB_ADMIN, PATHOLOGIST | rights map v3, 24.11.2026, row 175 («Рішення» columns); «Коментар»: «Патоморфологію передано окремим ролям (22.11): лікар → патологоанатом, фельдшер → лаборант-гістолог, реєстратор → реєстратор прийому патоморфології.» (recorded, not implemented) |
| `PathologyReportPreliminary` | `pathology.report_preliminary` | LAB_ADMIN, PATHOLOGIST | rights map v3, 24.11.2026, row 176 («Рішення» columns); «Коментар»: «Патоморфологію передано окремим ролям (22.11): лікар → патологоанатом, фельдшер → лаборант-гістолог, реєстратор → реєстратор прийому патоморфології.» (recorded, not implemented) |
| `PathologyReportSign` | `pathology.report_sign` | PATHOLOGIST | rights map v3, 24.11.2026, row 177 («Рішення» columns); condition not implemented (sheet «Умови», agreed/not agreed empty): Лікар-патологоанатом — «Лише власним КЕП і лише справи, де лікар — виконавець» (Особистий підпис); «Коментар»: «Патоморфологію передано окремим ролям (22.11): лікар → патологоанатом, фельдшер → лаборант-гістолог, реєстратор → реєстратор прийому патоморфології. Адміністратор не отримує клінічних підписів (рішення від 24.11).» (recorded, not implemented) |
| `PathologyAddendum` | `pathology.addendum` | PATHOLOGIST | rights map v3, 24.11.2026, row 178 («Рішення» columns); «Коментар»: «Патоморфологію передано окремим ролям (22.11): лікар → патологоанатом, фельдшер → лаборант-гістолог, реєстратор → реєстратор прийому патоморфології. Адміністратор не отримує клінічних підписів (рішення від 24.11).» (recorded, not implemented) |
| `PathologyCitoNotice` | `pathology.cito_notice` | LAB_ADMIN, PATHOLOGIST | rights map v3, 24.11.2026, row 179 («Рішення» columns); «Коментар»: «Патоморфологію передано окремим ролям (22.11): лікар → патологоанатом, фельдшер → лаборант-гістолог, реєстратор → реєстратор прийому патоморфології.» (recorded, not implemented) |
| `PathologyJournalRead` | `pathology.journal_read` | LAB_ADMIN, PATHOLOGIST, HISTOTECHNICIAN | rights map v3, 24.11.2026, row 180 («Рішення» columns); «Коментар»: «Патоморфологію передано окремим ролям (22.11): лікар → патологоанатом, фельдшер → лаборант-гістолог, реєстратор → реєстратор прийому патоморфології.» (recorded, not implemented) |
| `PathologyBlockIssue` | `pathology.block_issue` | LAB_ADMIN, PATHOLOGIST, HISTOTECHNICIAN, PATHOLOGY_REGISTRAR | rights map v3, 24.11.2026, row 181 («Рішення» columns); «Коментар»: «Патоморфологію передано окремим ролям (22.11): лікар → патологоанатом, фельдшер → лаборант-гістолог, реєстратор → реєстратор прийому патоморфології.» (recorded, not implemented) |
| `PathologyBlockReturn` | `pathology.block_return` | LAB_ADMIN, PATHOLOGIST, HISTOTECHNICIAN, PATHOLOGY_REGISTRAR | rights map v3, 24.11.2026, row 182 («Рішення» columns); «Коментар»: «Патоморфологію передано окремим ролям (22.11): лікар → патологоанатом, фельдшер → лаборант-гістолог, реєстратор → реєстратор прийому патоморфології.» (recorded, not implemented) |
| `PathologySlideDispose` | `pathology.slide_dispose` | LAB_ADMIN, PATHOLOGIST, HISTOTECHNICIAN | rights map v3, 24.11.2026, row 183 («Рішення» columns); «Коментар»: «Патоморфологію передано окремим ролям (22.11): лікар → патологоанатом, фельдшер → лаборант-гістолог, реєстратор → реєстратор прийому патоморфології.» (recorded, not implemented) |
| `PathologyBlockStorageSet` | `pathology.block_storage_set` | LAB_ADMIN, PATHOLOGIST, HISTOTECHNICIAN, PATHOLOGY_REGISTRAR | rights map v3, 24.11.2026, row 184 («Рішення» columns); «Коментар»: «Патоморфологію передано окремим ролям (22.11): лікар → патологоанатом, фельдшер → лаборант-гістолог, реєстратор → реєстратор прийому патоморфології.» (recorded, not implemented) |
| `PathologyRoomCreate` | `pathology.room_create` | LAB_ADMIN, PATHOLOGIST | rights map v3, 24.11.2026, row 185 («Рішення» columns); condition not implemented (sheet «Умови», agreed/not agreed empty): Лікар-патологоанатом — «Довідники патоморфології (№185, 198) — лише завідувач відділення» (Посада); «Коментар»: «Патоморфологію передано окремим ролям (22.11): лікар → патологоанатом, фельдшер → лаборант-гістолог, реєстратор → реєстратор прийому патоморфології.» (recorded, not implemented) |
| `PathologyMethodPriceSet` | `pathology.method_price_set` | LAB_ADMIN, FINANCIER | rights map v3, 24.11.2026, row 186 («Рішення» columns); «Коментар»: «Патоморфологію передано окремим ролям (22.11): лікар → патологоанатом, фельдшер → лаборант-гістолог, реєстратор → реєстратор прийому патоморфології. Ціна методу — фінансова довідка, веде фінансист.» (recorded, not implemented) |
| `PathologyReportDispatch` | `pathology.report_dispatch` | LAB_ADMIN, PATHOLOGIST, HISTOTECHNICIAN, PATHOLOGY_REGISTRAR | rights map v3, 24.11.2026, row 187 («Рішення» columns); «Коментар»: «Патоморфологію передано окремим ролям (22.11): лікар → патологоанатом, фельдшер → лаборант-гістолог, реєстратор → реєстратор прийому патоморфології.» (recorded, not implemented) |
| `CytologyPrepare` | `cytology.prepare` | LAB_ADMIN, HISTOTECHNICIAN | rights map v3, 24.11.2026, row 188 («Рішення» columns); «Коментар»: «За 22.11 завідувач має всі дії патоморфології; лікарю/завідувачу бракує цього права. Патоморфологію передано окремим ролям (22.11): лікар → патологоанатом, фельдшер → лаборант-гістолог, реєстратор → реєстратор прийому патоморфології. Приготування препаратів — лаборант-гістолог (цитолог).» (recorded, not implemented) |
| `CytologyPrepareRepeat` | `cytology.prepare_repeat` | LAB_ADMIN, HISTOTECHNICIAN | rights map v3, 24.11.2026, row 189 («Рішення» columns); «Коментар»: «Див. №188. Патоморфологію передано окремим ролям (22.11): лікар → патологоанатом, фельдшер → лаборант-гістолог, реєстратор → реєстратор прийому патоморфології.» (recorded, not implemented) |
| `CytologyScreening` | `cytology.screening` | LAB_ADMIN, PATHOLOGIST, HISTOTECHNICIAN | rights map v3, 24.11.2026, row 190 («Рішення» columns); «Коментар»: «Патоморфологію передано окремим ролям (22.11): лікар → патологоанатом, фельдшер → лаборант-гістолог, реєстратор → реєстратор прийому патоморфології.» (recorded, not implemented) |
| `PathologyWsiAttach` | `pathology.wsi_attach` | LAB_ADMIN, PATHOLOGIST, HISTOTECHNICIAN | rights map v3, 24.11.2026, row 191 («Рішення» columns); «Коментар»: «Патоморфологію передано окремим ролям (22.11): лікар → патологоанатом, фельдшер → лаборант-гістолог, реєстратор → реєстратор прийому патоморфології.» (recorded, not implemented) |
| `PathologyWsiDetach` | `pathology.wsi_detach` | LAB_ADMIN, PATHOLOGIST, HISTOTECHNICIAN | rights map v3, 24.11.2026, row 192 («Рішення» columns); «Коментар»: «Патоморфологію передано окремим ролям (22.11): лікар → патологоанатом, фельдшер → лаборант-гістолог, реєстратор → реєстратор прийому патоморфології.» (recorded, not implemented) |
| `PathologyIhcControlSet` | `pathology.ihc_control_set` | LAB_ADMIN, PATHOLOGIST, HISTOTECHNICIAN | rights map v3, 24.11.2026, row 193 («Рішення» columns); «Коментар»: «Патоморфологію передано окремим ролям (22.11): лікар → патологоанатом, фельдшер → лаборант-гістолог, реєстратор → реєстратор прийому патоморфології.» (recorded, not implemented) |
| `PathologyCitoDiscrepancySet` | `pathology.cito_discrepancy_set` | LAB_ADMIN, PATHOLOGIST | rights map v3, 24.11.2026, row 194 («Рішення» columns); «Коментар»: «Патоморфологію передано окремим ролям (22.11): лікар → патологоанатом, фельдшер → лаборант-гістолог, реєстратор → реєстратор прийому патоморфології.» (recorded, not implemented) |
| `PathologyBlockSendOut` | `pathology.block_send_out` | LAB_ADMIN, PATHOLOGIST, HISTOTECHNICIAN | rights map v3, 24.11.2026, row 195 («Рішення» columns); «Коментар»: «Патоморфологію передано окремим ролям (22.11): лікар → патологоанатом, фельдшер → лаборант-гістолог, реєстратор → реєстратор прийому патоморфології.» (recorded, not implemented) |
| `PathologySendOutReturn` | `pathology.send_out_return` | LAB_ADMIN, PATHOLOGIST | rights map v3, 24.11.2026, row 196 («Рішення» columns); «Коментар»: «Патоморфологію передано окремим ролям (22.11): лікар → патологоанатом, фельдшер → лаборант-гістолог, реєстратор → реєстратор прийому патоморфології.» (recorded, not implemented) |
| `PathologySendOutCancel` | `pathology.send_out_cancel` | LAB_ADMIN, PATHOLOGIST, HISTOTECHNICIAN | rights map v3, 24.11.2026, row 197 («Рішення» columns); «Коментар»: «Патоморфологію передано окремим ролям (22.11): лікар → патологоанатом, фельдшер → лаборант-гістолог, реєстратор → реєстратор прийому патоморфології.» (recorded, not implemented) |
| `PathologyDeviceEdit` | `pathology.device_edit` | LAB_ADMIN, PATHOLOGIST | rights map v3, 24.11.2026, row 198 («Рішення» columns); «Коментар»: «Патоморфологію передано окремим ролям (22.11): лікар → патологоанатом, фельдшер → лаборант-гістолог, реєстратор → реєстратор прийому патоморфології.» (recorded, not implemented) |
| `GuideRead` | `guide.read` | LAB_ADMIN, LAB_DOCTOR, PATHOLOGIST, LAB_TECHNICIAN, HISTOTECHNICIAN, PHLEBOTOMIST, SENIOR_NURSE, COURIER, LOGISTICS_MAN, REGISTRAR, PATHOLOGY_REGISTRAR, FINANCIER | rights map v3, 24.11.2026, row 199 («Рішення» columns); SENIOR_NURSE also by R67 (every right of PHLEBOTOMIST; plan step 2); «Коментар»: «Загальне право всіх співробітників — додано новим ролям.» (recorded, not implemented) |
| `GuideProgressSave` | `guide.progress_save` | LAB_ADMIN, LAB_DOCTOR, PATHOLOGIST, LAB_TECHNICIAN, HISTOTECHNICIAN, PHLEBOTOMIST, SENIOR_NURSE, COURIER, LOGISTICS_MAN, REGISTRAR, PATHOLOGY_REGISTRAR, FINANCIER | rights map v3, 24.11.2026, row 200 («Рішення» columns); SENIOR_NURSE also by R67 (every right of PHLEBOTOMIST; plan step 2); «Коментар»: «Загальне право всіх співробітників — додано новим ролям.» (recorded, not implemented) |
| `GuideAnchorReport` | `guide.anchor_report` | LAB_ADMIN, LAB_DOCTOR, PATHOLOGIST, LAB_TECHNICIAN, HISTOTECHNICIAN, PHLEBOTOMIST, SENIOR_NURSE, COURIER, LOGISTICS_MAN, REGISTRAR, PATHOLOGY_REGISTRAR, FINANCIER | rights map v3, 24.11.2026, row 201 («Рішення» columns); SENIOR_NURSE also by R67 (every right of PHLEBOTOMIST; plan step 2); «Коментар»: «Загальне право всіх співробітників — додано новим ролям.» (recorded, not implemented) |
| `GuideEditorRead` | `guide.editor_read` | LAB_ADMIN | rights map v3, 24.11.2026, row 202 («Рішення» columns) |
| `GuideAppSave` | `guide.app_save` | LAB_ADMIN | rights map v3, 24.11.2026, row 203 («Рішення» columns) |
| `GuideFolderCreate` | `guide.folder_create` | LAB_ADMIN | rights map v3, 24.11.2026, row 204 («Рішення» columns) |
| `GuideFolderUpdate` | `guide.folder_update` | LAB_ADMIN | rights map v3, 24.11.2026, row 205 («Рішення» columns) |
| `GuideFolderDelete` | `guide.folder_delete` | LAB_ADMIN | rights map v3, 24.11.2026, row 206 («Рішення» columns) |
| `GuideFolderMove` | `guide.folder_move` | LAB_ADMIN | rights map v3, 24.11.2026, row 207 («Рішення» columns) |
| `GuideScenarioCreate` | `guide.scenario_create` | LAB_ADMIN | rights map v3, 24.11.2026, row 208 («Рішення» columns) |
| `GuideScenarioUpdate` | `guide.scenario_update` | LAB_ADMIN | rights map v3, 24.11.2026, row 209 («Рішення» columns) |
| `GuideScenarioDelete` | `guide.scenario_delete` | LAB_ADMIN | rights map v3, 24.11.2026, row 210 («Рішення» columns) |
| `GuideScenarioDuplicate` | `guide.scenario_duplicate` | LAB_ADMIN | rights map v3, 24.11.2026, row 211 («Рішення» columns) |
| `GuideStepsReplace` | `guide.steps_replace` | LAB_ADMIN | rights map v3, 24.11.2026, row 212 («Рішення» columns) |
| `GuideVariablesReplace` | `guide.variables_replace` | LAB_ADMIN | rights map v3, 24.11.2026, row 213 («Рішення» columns) |
| `GuideScenarioPublish` | `guide.scenario_publish` | LAB_ADMIN | rights map v3, 24.11.2026, row 214 («Рішення» columns) |
| `GuideScenarioUnpublish` | `guide.scenario_unpublish` | LAB_ADMIN | rights map v3, 24.11.2026, row 215 («Рішення» columns) |
| `GuideImport` | `guide.import` | LAB_ADMIN | rights map v3, 24.11.2026, row 216 («Рішення» columns) |
| `GuideSetCreate` | `guide.set_create` | LAB_ADMIN | rights map v3, 24.11.2026, row 217 («Рішення» columns) |
| `GuideSetUpdate` | `guide.set_update` | LAB_ADMIN | rights map v3, 24.11.2026, row 218 («Рішення» columns) |
| `GuideSetDelete` | `guide.set_delete` | LAB_ADMIN | rights map v3, 24.11.2026, row 219 («Рішення» columns) |
| `GuideSetItemsReplace` | `guide.set_items_replace` | LAB_ADMIN | rights map v3, 24.11.2026, row 220 («Рішення» columns) |
| `GuideAnchorUpdate` | `guide.anchor_update` | LAB_ADMIN | rights map v3, 24.11.2026, row 221 («Рішення» columns) |
| `GuideAnchorReportAccept` | `guide.anchor_report_accept` | LAB_ADMIN | rights map v3, 24.11.2026, row 222 («Рішення» columns) |
| `GuideMediaUpload` | `guide.media_upload` | LAB_ADMIN | rights map v3, 24.11.2026, row 223 («Рішення» columns) |
