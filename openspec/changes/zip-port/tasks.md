# Tasks

Work stays in branch `feedback` of `laboratory/`; no merge, no new branch. Zip files (`feedback-on-lab/MedLink_LIS_sources_20261111.zip`) are read as the source and our files are written for our model; no zip file is copied over ours. Builds, test runs, starting the application and git writes are done by the user. Tests never use `lis`. Findings row ids (PAT, EM, FQL, RDQ) are the rows of the four `findings-*.md` files in this folder; their counts and the rows left out are in proposal.md.

# Phase 2 - Data

## 1. Data inventory

- [x] 1.1 For each area of design.md, read the zip entity classes behind its rows and our related entities, and write `data-map.md`: zip entity → our new entity or new columns, with our replacements for `org_*`, `lab_department_settings`, `lab_counter` and `mis_patient_card`; verify every MISSING, NOT FOUND (search) and PARTIAL row in scope maps to data or is marked "no data needed"
- [x] 1.2 Read our code for each NOT FOUND (search) row of the inventory; record any row found present in `data-map.md` and drop it from scope; verify each such row has our file and line

## 2. Isolation test support

- [ ] 2.1 Add a test helper that creates two tenants with their own seed in the temporary test database and runs calls as a user of either; verify an existing cross-tenant test still passes with it (user runs)
- [x] 2.2 Add a test that fails for any table without `tenant_id NOT NULL`, the tenant index, forced row-level security and the `tenant_isolation` policy (guide tables: shared-row policy), and verify it passes after group 12 (user runs)
- [x] 2.3 Add a test that the schema has none of `org_organization`, `org_department`, `lab_department_settings`, `lab_counter`, `mis_patient_card`; verify it passes (user runs)

## 3. Clinic settings migration (FQL-66…73, RDQ-I1…I6)

- [x] 3.1 Add the settings columns (module flags, profile, identification scheme, pre-printed barcode mode, doctor verification, lock released orders, result accept window, long barcodes) and migration `0007` with a working `Down`; verify apply and rollback on a temporary database (user runs)

## 4. Dictionaries migration (RDQ-F1…F7, F13)

- [x] 4.1 Add entities and migration `0008` for units, unit conversions, age groups, rejection reasons, cancel reasons, test synonyms, work calendar, reagent items and English-name columns, with the tenant pattern; verify apply, rollback and cross-tenant tests (user runs)

## 5. Results and quality migration (RDQ-A1…A17, B1…B4, C2…C4, E1…E5, H1…H4, L1)

- [ ] 5.1 Add entities and migration `0009` for result attempts and dilution fields, calibration journal, critical alerts, SOPs and acknowledgements, staff competencies, patient consents, patient merges, reagent consumption and sample retention and stage fields, with the tenant pattern; verify apply, rollback and cross-tenant tests (user runs)

## 6. Preanalytics and logistics migration (FQL-47…65)

- [ ] 6.1 Add entities and migration `0010` for the external barcode column, courier routes, route points, checkpoints, container types, containers, items and events, with unique keys per tenant; verify apply, rollback and cross-tenant tests (user runs)

## 7. Reports and notifications migration (RDQ-G1…G6, EM-45…52)

- [ ] 7.1 Add entities and migration `0011` for report templates, report archive, report runs, daily statistics and notification channels, with the tenant pattern; verify apply, rollback and cross-tenant tests (user runs)

## 8. MIS integration migration (EM-32…43)

- [ ] 8.1 Add entities and migration `0012` for interventions, intervention map, analyzer services, routing log, MIS event log, order items, chosen indicators and service packages, with the tenant pattern; verify apply, rollback and cross-tenant tests (user runs)

## 9. eHealth migration (EM-1…31, 53…55)

- [ ] 9.1 Add entities and migration `0013` for eHealth sessions, sign sessions, submissions, specimens, the outbox (idempotency key unique per tenant), conclusion templates, report conclusion and publication fields, with the tenant pattern; verify apply, rollback and cross-tenant tests (user runs)

## 10. Finance migration (FQL-1…27, 31…37)

- [ ] 10.1 Add entities and migration `0014` for cash registers, shifts, fiscal receipts, finance exports, pre-authorisations and items, performer invoices and lines, performer evaluations and the shift, register and export links on payments and charges, with the tenant pattern; verify apply, rollback and cross-tenant tests (user runs)

## 11. Queue and portals migration (FQL-38…46)

- [ ] 11.1 Add entities and migration `0015` for queue services, rooms, tickets and partner access keys (key stored only as a hash), with the tenant pattern; verify apply, rollback and cross-tenant tests (user runs)

## 12. Pathology and cytology migration (PAT-1…50)

- [ ] 12.1 Add entities and migration `0016` for the pathology referral, objects, blocks, slides, stage log, reports, IHC results, CITO notices, issues, dispatches, send-outs, devices, storage rooms, the pathology dictionaries and ICD-O, with the tenant pattern; verify apply, rollback and cross-tenant tests (user runs)
- [x] 12.2 Create the `guide` schema tables (RDQ-M1) by migration with a policy showing the current tenant's rows and rows with no tenant; verify the shared-instruction test (user runs)

## 13. Seed per tenant

- [ ] 13.1 After the user's go-ahead on seed files (design.md, Phase 2 decision 5), add the seed dictionaries (units, conversions, age groups, reasons, pathology dictionaries, ICD-O, biochemistry catalog per RDQ-F12) loaded per tenant; verify "seeding tenant B leaves tenant A's edits unchanged" (user runs)

## 14. Integration check

- [x] 14.1 Verify the table test 2.2 and schema test 2.3 pass and every migration from `0006` rolls back in reverse order on a temporary database (user runs)
- [ ] 14.2 The user starts the application on `lis`; verify the migrations applied and the row counts of existing tables are unchanged (read-only counts before and after)

# Phase 3 - Access

> Prerequisite: Phase 2 done.

## 15. Rights map

- [ ] 15.1 List in `rights-map.md` every operation of the in-scope findings rows (from the zip controllers behind PAT, EM, FQL and RDQ rows), with the area and the right name it gets (design.md, Phase 3 decision 1); verify every in-scope row with an operation has a right
- [ ] 15.2 Assign roles to each right from the operation-rights spec, the ТЗ and `db/seed/security.json`, citing document and page; verify every right has roles or is listed under "not settled by the documents"
- [ ] 15.3 Put the "not settled" rights to the user and record the answers in `rights-map.md`; verify the list is empty

## 16. Rights in the model

- [ ] 16.1 Add the rights to `ApplicationOperations` and `PermissionCatalog`; verify the catalog test lists each right once (user runs)
- [ ] 16.2 After the user's go-ahead on seed files, add the role assignments to `db/seed/security.json` and the rights seed; verify a seed test finds each right granted to exactly the mapped roles and the administrator (user runs)

## 17. Guards and tests

- [ ] 17.1 Add the test that lists every endpoint and fails for one that neither requires a right nor is on the public list; verify it passes after phase 4 adds each endpoint with its right (user runs)
- [ ] 17.2 Add the public list in one place and the partner-key and signed portal-link access paths in our model; verify the spec scenarios "queue board", "expired portal link" and "revoked key" (user runs, as each area lands in phase 4)

## 18. Module switches and personal data

- [ ] 18.1 Add the module check (404 MODULE_DISABLED before the right) usable by phase 4 endpoints and the menu; verify "finance off" (user runs)
- [ ] 18.2 Add personal-data masking by role (RDQ-J2); verify "technician sees a masked tax number" and that a courier's responses carry initials only (user runs)

## 19. Frontend access

- [ ] 19.1 Add the access-denied screen and route guards by right and module (RDQ-N1); verify the Playwright test "courier opens the pathology journal by address" (user runs)

# Phase 4 - Modules

> Prerequisite: Phase 3 done. In every group: task .1 reads our related code for each NOT FOUND (search) row and drops a row found present (recorded here with our file and line); each other task reads the cited zip files in full, writes the behaviour into our services, controllers and pages with our tenancy and rights, and adds the spec scenarios as .NET API tests (two tenants, allowed and denied role) or Playwright tests.

## 20. Clinic settings and platform (`specs/clinic-settings`)

- [ ] 20.1 Confirm the NOT FOUND (search) rows RDQ-I1, I2, I5, I6, J3, J10, N4, N5 against our code and record the result here
- [ ] 20.2 Module switches, validated save, context states and the disabled-module gate (zip `Domain/ClinicRules.cs`, `SystemEntities.cs:85-114`, `PatientSettingsService.cs`, `utils/menuAccess.js`); verify "unknown module code", "states in the context", "QC off and an analyzer QC batch" (user runs)
- [ ] 20.3 Clinic profiles HOCO and STANDARD (zip `ClinicRules.cs:71-118`, `LabSettings.vue`); verify "applying HOCO" (user runs)
- [ ] 20.4 Identification scheme, suffix barcodes, pre-printed mode, long barcodes (zip `NumeratorService.cs:103-120`, `SampleService.cs:88-95`, `HocoBarcode.cs`); verify the scheme, pre-printed and HOCO barcode scenarios (user runs)
- [ ] 20.5 Optional doctor verification, released-order lock, device result window (zip `RolePolicy.cs`, `ConnectorService.cs`); verify their scenarios (user runs)
- [ ] 20.6 Configuration warnings, Kyiv time, tenant information, Ukrainian search, sort and labels, shell bar, hints, loading block (zip `StartupConfigCheck.cs`, `LabClock.cs`, `TenantController.cs`, `PgQueryInterceptor.cs`, `UkLabels.cs`, `auditLabels.js`, `MedlinkShell.vue`, `MedlinkHint.vue`, `LoadingBlock.vue`); verify their scenarios (user runs)
- [ ] 20.7 HOCO demo data loader for a test tenant (zip `tools/demo/hoco-demo-load`); verify "demo load" on a temporary database (user runs)

## 21. Dictionaries (`specs/lab-dictionaries`)

- [ ] 21.1 Confirm the NOT FOUND (search) rows RDQ-F1, F2, F3, F5, F6, F9, F11, F12, F13, N3 and record the result here
- [ ] 21.2 Units and conversions, age groups, reasons with drop-downs, synonyms, work calendar, reagent items, English names (zip `ReferenceDictionaryEntities.cs`, `DictionaryExtraEntities.cs`, `UnitCatalog.cs`, `UnitsController.cs`, `WorkCalendar.cs`, `reasonsMixin.js`), including linking existing tests and reference layers to units from their unit text as the zip does at startup (zip `BiochemCatalogSeeder.cs:36-37`, `UnitCatalog.cs:76-93`, user's R45 "do like in the zip project"); verify their scenarios (user runs)
- [ ] 21.3 Import and export, reflex validation, employee contacts hidden (zip `DictionaryService.ImportExport.cs`, `DictionaryService.cs:409-445`); verify their scenarios (user runs)
- [ ] 21.4 Biochemistry catalog seed per tenant after the user's go-ahead on seed files (zip `BiochemCatalogSeeder.cs`); verify "new tenant" (user runs)

## 22. Results and quality (`specs/result-quality`)

- [ ] 22.1 Confirm the NOT FOUND (search) rows RDQ-A4, B1, B2, B4, C2, C3, C4, D1, D2, E1…E6, H1, H2, H3, K1, K2, K3, K5, K7, N6 and record the result here
- [ ] 22.2 Calculated tests, formula engine, calculation endpoints and validation, verification order (zip `ResultPipelineService.Calculated.cs`, `Core/Clinical/FormulaEngine.cs`); verify "MCH computed", "manual entry refused", "formula cycle", "inputs not verified" (user runs)
- [ ] 22.3 Attempts, dilution reruns, auto rerun on linearity, plausibility, critical-call rule, atomic verify and reject, reject reasons, batch auto-verify checks, delta and warnings (zip `ResultPipelineService.cs`, `Core/Clinical/PlausibilityChecker.cs`); verify their scenarios including "two verifiers" (user runs)
- [ ] 22.4 Reagent auto write-off and shortfall warning, competency gate (zip `ReagentConsumptionService.cs`, `Domain/CompetencyGate.cs`); verify "lot runs out" and "strict without permit" (user runs)
- [ ] 22.5 Calibration journal, statuses, effect on results, page (zip `CalibrationService.cs`, `qc/CalibrationJournal.vue`); verify "expiring" and "blocking on" (user runs)
- [ ] 22.6 Critical-alert escalation, alert list, phone validation, worklist filters (zip `CriticalAlertService.cs`, `WorklistService.cs`); verify "escalation" and "not received" (user runs)
- [ ] 22.7 Quality registry (SOPs, competencies, consents, duplicates, page) and patient merge (zip `QualityRegistryService.cs`, `PatientMergeService.cs`, `QualityRegistryPage.vue`, `SopButton.vue`); verify "new SOP version" and "different tax numbers" (user runs)
- [ ] 22.8 Biobank retrieval, disposal act, consumption report (zip `BiobankReagentService.cs`); verify "disposal act" (user runs)
- [ ] 22.9 Connector additions on the server and in the connector, without changing the connector's existing behaviour beyond the rows K1…K9 (zip `ConnectorService.cs`, `AnalyzerTextRepair.cs`, `AnalyzerMessageParser.cs`, `SingleInstanceGuard.cs`, connector buffer and `ConfigStore.cs`); verify "duplicate message" (user runs)
- [ ] 22.10 Sample processing additions and result action rules in the UI (zip `SampleProcessingService.cs:144-295`, `utils/resultRules.js`); verify "stage on a disposed sample" and "sample not received" (user runs)

## 23. Preanalytics and logistics (`specs/preanalytics-logistics`)

- [ ] 23.1 Confirm the NOT FOUND (search) rows FQL-47, 48, 60…65 and record the result here
- [ ] 23.2 Roll barcodes, scan, courier routes and checkpoints, rejection statistics (zip `PreanalyticsService.cs`, `PreanalyticsController.cs`); verify their scenarios (user runs)
- [ ] 23.3 Manifest additions and the logistics page tab and form rules (zip `LogisticsService.cs` diff, `SpecimenLogistics.vue`); verify "damaged tube" and "same origin and destination" (user runs)
- [ ] 23.4 Container types and containers with their page (zip `LogisticsService.Containers.cs`, `LogisticsService.ContainerTypeDelete.cs`, `TransportContainersController.cs`, `TransportContainers.vue`); verify "deleting a used type", "whole receipt", "seal creates a manifest" (user runs)

## 24. Reports and notifications (`specs/reports-notifications`)

- [ ] 24.1 Confirm the NOT FOUND (search) rows RDQ-G3, G5, G6, EM-47, EM-48, EM-51 and record the result here
- [ ] 24.2 Report language, template versions, archive, result marks (zip `ReportService.cs`, `ReportTemplatesController.cs`, `ReportTemplatesPage.vue`, `ReportArchiveEntity.cs`); verify their scenarios (user runs)
- [ ] 24.3 Blood group journal and section journal XLSX (zip `BloodGroupJournalService.cs`, `D2JournalController.cs`, `mis/BloodGroupJournalPage.vue`, `SectionJournalService.cs:248-279`); verify their scenarios (user runs)
- [ ] 24.4 Work by referrals, reports catalogue, cumulative report, report runs and daily statistics (zip `WorkReportsService*.cs`, `mis/WorkByReferralsPage.vue`, `mis/LabReportsPage.vue`); verify their scenarios (user runs)
- [ ] 24.5 Notification sending, staff notifications, notifications page (zip `Notifications/*`, `NotificationsController.cs`, `NotificationsPage.vue`) with test doubles for the gateways; verify "sent by e-mail", "escalation notice", "retry" (user runs)

## 25. MIS integration (`specs/mis-integration`)

- [ ] 25.1 Confirm the NOT FOUND (search) rows EM-32, 35, 36, 38, 39, 42 and record the result here
- [ ] 25.2 Interventions, mapping, services per analyzer, matrix, catalogue (zip `MisCatalogService.cs`, `mis/AnalyzerServicesPage.vue`); verify their scenarios (user runs)
- [ ] 25.3 MIS referrals and distribution (zip `MisReferralService.cs`, `mis/IncomingReferralsPage.vue`); verify "required indicator removed" and "confirm" (user runs)
- [ ] 25.4 Routing and MIS events (zip `RoutingService.cs`, `Notifications/MisDelivery.cs`); verify "reroute without reason" and "retry with the same id" (user runs)

## 26. eHealth (`specs/ehealth-signing`)

- [ ] 26.1 Confirm the NOT FOUND (search) rows EM-19, 20, 21, 23, 25 and record the result here
- [ ] 26.2 Modes, proxy, retries, errors, log masking, jobs, mock double (zip `Services/Ehealth/EhealthClient.cs`, `EhealthOptions.cs`, `EhealthModels.cs`, `EhealthReplayHandler.cs`, `MedLinkEhealthGateway.cs`, `EhealthJobReader.cs`, `EhealthMockHandler.cs`); verify their scenarios (user runs)
- [ ] 26.3 User eHealth sign-in and referral lookups, rules and counters (zip `EhealthSignService.cs:99-198`, `ReferralService.cs`, `EhealthCallback.vue`); verify "status after sign-in", "unknown locally", "nothing left to receive" (user runs)
- [ ] 26.4 Package, KEP signing, sign queue, outbox, annulment, sending status and screen, specimens and dictionaries (zip `EhealthPackageBuilder.cs`, `EhealthSignature.cs`, `IEhealthSigner.cs`, `EhealthSignSessions.cs`, `EhealthSignQueue.cs`, `EhealthOutbox.cs`, `EhealthSpecimenBuilder.cs`, `mis/EhealthSubmissionsPage.vue`) in Mock and Replay; verify their scenarios (user runs)
- [ ] 26.5 Conclusions and publication on signing (zip `ConclusionService.cs`, `ConclusionTemplatesPage.vue`, `ResultPublicationService.cs`); verify "locked after sending" and "release before signing" (user runs)

## 27. Finance (`specs/lab-finance`)

- [ ] 27.1 Confirm the NOT FOUND (search) rows FQL-1…6, 8…10, 12…19 and record the result here
- [ ] 27.2 Pre-authorisation (zip `Finance/FinancePreauthService.cs`, `finance/PreauthTab.vue`); verify "partial approval applied" (user runs)
- [ ] 27.3 Cash registers, shifts, fiscal receipts, finance export (zip `Finance/FinanceCashService.cs`, `finance/CashTab.vue`); verify "payment without a shift", "confirm number", "second export" (user runs)
- [ ] 27.4 Finance reports, performer settlements, quality and evaluation (zip `Finance/FinanceReportService.cs`, `Finance/PerformerSettlementService.cs`); verify "ageing", "unreconciled payment", "evaluation saved" (user runs)
- [ ] 27.5 Billing dictionary operations and pricing and client pages (zip `BillingService.Dictionaries.cs`, `PricingPage.vue`, `ClientsPage.vue`, `OrderBilling.vue`); verify "negative price" and "unsaved changes" (user runs)

## 28. Queue and partner portals (`specs/queue-portals`)

- [ ] 28.1 Confirm the NOT FOUND (search) rows FQL-38…46 and record the result here
- [ ] 28.2 Electronic queue: setup, kiosk, boards, desk, SLA report (zip `ElectronicQueueService.cs`, `QueueController.cs`, queue pages); verify their scenarios (user runs)
- [ ] 28.3 Partner keys, sign-in, doctor and clinic portals (zip `PartnerPortalService.cs`, `PartnerPortalController.cs`, `PartnerAccessPage.vue`, `PartnerPortal.vue`, `partnerApi.js`); verify their scenarios (user runs)

## 29. Pathology and cytology (`specs/pathology`)

- [ ] 29.1 Referral, intake, accept, reject, query (zip `PathologyService.cs:403-614`, `IntakePage.vue`); verify "referral with two containers", "over-fixed material", "unlabelled container" (user runs)
- [ ] 29.2 Case journal, counters, case card (zip `PathologyService.cs:617-758`, `CasesPage.vue`, `CasePage.vue`); verify "search by slide barcode" (user runs)
- [ ] 29.3 Grossing, processing stages, coverslip, additional studies and IHC (zip `PathologyService.cs:805-1033`); verify "six methods", "coverslip before staining", "IHC ordered" (user runs)
- [ ] 29.4 Structured conclusion, templates, reflex panel, preliminary, signing, double signature, critical findings, addenda, CITO notice (zip `PathologyService.cs:760-801, 1036-1289`); verify their scenarios (user runs)
- [ ] 29.5 Archive, disposal, dispatch, cytology, dictionaries and tariffs, form 014/о, staff, retention, settings (zip `PathologyService.cs:1291-1764`, `PathologyEntities.cs`, `ArchivePage.vue`, `DictionariesPage.vue`, `PathIcd10Starter.cs`); verify their scenarios (user runs)
- [ ] 29.6 Extended pathology module (zip `PathologyExtService.cs`, `PathologyExtController.cs`, `ExtPanel.vue`, `DevicesTable.vue`, `AnalyticsPage.vue`), pages, menu and audit; verify "module off" and "audited sign" (user runs)

## 30. In-app guide (`specs/in-app-guide`)

- [ ] 30.1 Read the zip Guide projects in full (`src/MedLink.Guide*`, `tests/MedLink.Guide.Tests`, `boot/guide.js`) and record any functionality beyond row RDQ-M1 (which rested on headers and routes only) here
- [ ] 30.2 Guide tree and player, editor and versions, presentations, with our sign-in, rights, tenants and module switches; verify "start from another screen", "published instruction", "presentation mode" (user runs)

## 31. Integration check

- [ ] 31.1 Verify the full .NET and Playwright suites pass together on a temporary database (user runs)

# Phase 5 - Verify

> Prerequisite: phases 2-4 done; the application on branch `feedback` built and started by the user.

## 32. Read the sources in full

- [ ] 32.1 Read LIS_план_старта_для_разработчика_1.docx in full (text extracted with `python3 -I` + `zipfile` from `word/document.xml`) and verify the notes record every line range read
- [ ] 32.2 Read the Концепція (99 lines) in full and verify the notes record lines 1-99
- [ ] 32.3 Read the ТЗ in consecutive line ranges from 1 to 3,532, long lines whole, and verify the notes record every range with no gap

## 33. Checklist

- [ ] 33.1 Write `checklist.md` with every ТЗ requirement and its line numbers, and verify each ТЗ line range from task 32.3 is covered by at least one entry or marked as having no requirement

## 34. Check

- [ ] 34.1 Check each checklist entry against the running application (API or UI as the requirement states), store the evidence in `results/<entry>.md`, and verify every entry is marked passed, failed, or differing by our project's rules (design risk 2)
- [ ] 34.2 For each failure, fix the application, have the user rebuild and restart, repeat the check, and verify the entry turns to passed before the next entry in that area is checked

## 35. Report

- [ ] 35.1 Write `report.md` with the counts of passed, fixed and differing entries and the list of fixes, and verify the counts match `checklist.md`
