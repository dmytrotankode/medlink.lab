# Design

## Context

See proposal.md - Why. The findings tables were written by four read-only checker agents under two gatekeepers (prompt log entries 111-117); each row cites the zip file and line and either our file and line or the exact searches that found nothing. Our model today: EF migrations 0001-0005, tenants in `tn_*`, patients in `ord_patient*`, rights in `sys_*` / `id_*` with `[OperationRight]` on every endpoint, row-level security on every lab table (`0002_tenancy`), roles LAB_ADMIN, LAB_DOCTOR, LAB_TECHNICIAN, PHLEBOTOMIST, LOGISTICS_COURIER, REGISTRAR.

Data the rows need, by area (zip source in brackets):

| Area | Rows | New data |
|---|---|---|
| Clinic settings | FQL-66…73, RDQ-I1…I6 | module flags, profile, identification scheme, pre-printed barcode mode, doctor-verification and lock-released flags, result accept window, long barcodes (`SystemEntities.cs:85-114`) |
| Dictionaries | RDQ-F1…F7, F12, F13 | units, conversions, age groups, rejection and cancel reasons, test synonyms, work calendar, reagent items, English names (`ReferenceDictionaryEntities.cs`, `DictionaryExtraEntities.cs`) |
| Results and quality | RDQ-A1…A17, B1…B4, C2…C4, E1…E5, H1…H4, L1 | result attempts, dilution and rerun fields, calibration journal, critical alerts, SOPs and acknowledgements, staff competencies, consents, merges, reagent consumption, sample retention and stage fields |
| Preanalytics and logistics | FQL-47…65 | external (roll) barcode, courier routes, points, checkpoints, container types, containers, items, events |
| Reports and notifications | RDQ-G1…G6, EM-45…52 | report templates, archive, runs, daily statistics, notification channels |
| MIS integration | EM-32…43 | interventions, intervention map, analyzer services, routing log, MIS event log, order items and chosen indicators, service packages |
| eHealth | EM-1…31, 53…55 | eHealth sessions, sign sessions, submissions, specimens, outbox, conclusion templates, report conclusion, publication fields |
| Finance | FQL-1…27, 31…37 | cash registers, shifts, fiscal receipts, finance exports, pre-authorisations and items, performer invoices and lines, evaluations, payment and charge links to shifts and exports |
| Queue and portals | FQL-38…46 | queue services, rooms, tickets, partner access keys |
| Pathology and cytology | PAT-3…50 | referral, objects, blocks, slides, stage log, reports, IHC results, CITO notices, issues, dispatches, send-outs, devices, storage rooms, pathology dictionaries, ICD-O |
| Guide | RDQ-M1 | `guide` schema: instructions, versions, progress, anchor reports |

The ТЗ sets role duties for transport containers (22.20, S-134), pathology (22.11), distribution (FR-DST-012), the service × analyzer matrix (FR-SVA-007), eHealth submission (FR-SGN-001), administrator-only actions (27.1, 27.4, 27.7) and blood group journal readers (27.10).

## Goals / Non-Goals

**Goals:**
- Every in-scope row works end to end in our project for a signed-in user with the right roles, inside one tenant.
- Our existing behaviour stays; PARTIAL rows extend it.

**Non-Goals:**
- PRESENT rows and rows left out by written rules (proposal.md).
- Moving data from the other developer's database (it no longer exists).
- Changing existing rights or roles.

## Decisions

### Phase 1 - Remove what is not a port of a feature

1. **Only ports of zip features are in code** (user, 2026-11-22: "the task was to port any features in feedback-on-lab/MedLink_LIS_sources_20261111 that we do not have in our project in the reports-and-barcodes branch, not a single action outside of this task is allowed"; "everything that is not a port of a feature must not be in code"; "even the already commited files by the old plan"): the files changed since branch `reports-and-barcodes` are reviewed and what is not a port is removed.

### Phase 2 - Modules

1. **One area at a time, in proposal.md order**, each finished (API, pages, menu, tests) before the next starts.
2. **Zip code as source, our model as target**: the zip files a row cites are read in full; the behaviour is written into our services, controllers and pages with our tenancy, rights, patients and EF model; no zip file is copied over ours.
3. **NOT FOUND (search) rows confirmed first**: our related code is read before building; a feature found present is dropped and recorded in tasks.md with our file and line.
4. **Tests per row group**: .NET API tests with two-tenant isolation and allowed and denied roles; Playwright tests per page; a failing test is fixed in the application, not the test.
5. **Background workers** (eHealth outbox, MIS delivery, notification sending, critical-alert escalation, daily statistics) run per tenant and are off in the test environment unless a test drives them.
6. **Data and database changes with the feature** (user, 2026-11-22): "first the functionality, the db gets edited on needed basis for that functionality to work and the edits might be added to seeds after the feature was mooved"; "we do the missing features first and edit the db and seed files by need for that feature"; tests: "no test before the featur in question is implemented". The database a feature needs is built with it, by these rules: **EF migrations only**, one per area, each reviewable and reversible alone; the zip's SQL migrations and runtime schema tools are not used. **Tenancy on every new table**, same pattern as `0002_tenancy` (guide tables: rows with no tenant shared by all tenants). **Our organization and patient model**: zip references to `org_organization`, `org_department`, `lab_department_settings`, `lab_counter`, `mis_patient_card` become `tn_tenant`, `tn_division`, `tn_division` (it already holds the department kind, phone and active flag; data-map.md), `tn_sequence`, `ord_patient`; the zip's `lab_settings` columns go on our `lab_settings`. **Written fresh in our code**: zip entity files are read as the source; our entity files are written for our model.

### Phase 2 - Rights and guards (part of each feature, not features by themselves)

1. **One right per operation**, named like the existing `ApplicationOperations`; read endpoints of one area may share a read right.
2. **Roles from the ТЗ and our role descriptions**; a right neither settles goes to LAB_ADMIN and LAB_DOCTOR for testing and stays in `rights-map.md` as a question for the user, settled at the end (user, 2026-11-22: "the roles if unknown we athorise admin and doctor for the test and put the roles to the roles map at the end for questioning and settling it").
3. **Public list in one place**: patient portal signed link, queue kiosk / boards / ticket status while the module is on, partner portals by key, connector by API key, QR verification.
4. **Module switch before right**: a disabled module answers 404 MODULE_DISABLED even with the right.
5. **The zip's access code is not taken**; our identity login and `ApiAuthorizationFilter` stay the only access path.
6. **Shared system dictionaries**: biomaterials, tube types, methods, analyzer types, micro-organisms and antibiotics are shared by all tenants (ТЗ v4 4.4 §24.2 FR-TEN-004, page not determinable; user R50 (a), prompt log entry 157); their rows are added and changed only by LAB_ADMIN (user, prompt log entries 162-163) through the operations SharedDictionaryEntryCreate and SharedDictionaryEntryUpdate; delete and import stay on the existing LAB_ADMIN-only DictionaryEntryDelete and DictionaryImport.

### Phase 3 - Project-wide test and the steps at the end

1. **The full .NET and Playwright suites run once all features are ported** (user, 2026-11-22: "first we port the missing features from the zip, check that they work and do the project wide test and the planed data steps at the end"); the endpoint test of tasks.md 17.1 runs then.
2. **Seed per tenant**; the existing seed files are edited with the database changes while the features are developed, and the seed files are generated at the end of the feature work (user, 2026-11-22: "we are doing the data edit for the seeds to the end"; "the existing are edited with the db changes while developing features"). The zip seed data is added in one step after the functionality port (tasks.md 31.1), when the schema is final (user's answer "yes" to "Make all the zip seed data one step after the functionality port?").

## Risks / Trade-offs

- [A NOT FOUND (search) row turns out present] → Phase 2 Modules decision 3.
- [Zip code assumes one organization and its own access model] → Phase 2 Modules decision 6 (our organization and patient model), Phase 2 Rights and guards decision 5, the two-tenant tests of each feature.
- [Wrong role assignment] → one allowed-role and one denied-role test per right.
- [A row depends on a later area] → the dependency is moved earlier and recorded in tasks.md.
- [External services (eHealth, fiscal, SMS) unavailable] → Mock and Replay modes and test doubles.
- [ТЗ and our project's rules disagree (e.g. the ТЗ's "no user authorization in the module" against the docx's identity login, roles and tenancy)] → the docx rules stand.

## Migration Plan

- Each migration has a working `Down`; nothing is dropped or truncated in `lis`; the migrations are applied to `lis` with `dotnet-ef database update` as `postgres` (user's R10; the API start applies none), by the team (user, 2026-11-22: "i will not test them by hand, you will need to test after it is done").
- Tests never use `lis`; each run builds its own temporary database.
- Each area lands as its own commit series in branch `feedback` (commits by the user); rollback reverts that area's commits.
