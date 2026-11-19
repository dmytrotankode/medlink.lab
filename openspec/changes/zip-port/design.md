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
- The whole application is checked against the ТЗ.

**Non-Goals:**
- PRESENT rows and rows left out by written rules (proposal.md).
- Moving data from the other developer's database (it no longer exists).
- Changing existing rights or roles.

## Decisions

### Phase 2 - Data

1. **EF migrations only**, one per area, each reviewable and reversible alone; the zip's SQL migrations and runtime schema tools are not used.
2. **Tenancy on every new table**, same pattern as `0002_tenancy` (guide tables: rows with no tenant shared by all tenants).
3. **Our organization and patient model**: zip references to `org_organization`, `org_department`, `lab_department_settings`, `lab_counter`, `mis_patient_card` become `tn_tenant`, `tn_division`, `tn_division` (it already holds the department kind, phone and active flag; data-map.md), `tn_sequence`, `ord_patient`; the zip's `lab_settings` columns go on our `lab_settings`.
4. **Written fresh in our code**: zip entity files are read as the source; our entity files are written for our model.
5. **Seed per tenant**; seed files are changed only after the user says so (standing rule: seed files are never changed by agents).

### Phase 3 - Access

1. **One right per operation**, named like the existing `ApplicationOperations`; read endpoints of one area may share a read right.
2. **Roles from the ТЗ and our role descriptions**; a right neither settles is put to the user before it is seeded.
3. **Public list in one place**: patient portal signed link, queue kiosk / boards / ticket status while the module is on, partner portals by key, connector by API key, QR verification; a test makes every other endpoint reject anonymous calls.
4. **Module switch before right**: a disabled module answers 404 MODULE_DISABLED even with the right.
5. **The zip's access code is not taken**; our identity login and `ApiAuthorizationFilter` stay the only access path.

### Phase 4 - Modules

1. **One area at a time, in proposal.md order**, each finished (API, pages, menu, tests) before the next starts.
2. **Zip code as source, our model as target**: the zip files a row cites are read in full; the behaviour is written into our services, controllers and pages with our tenancy, rights, patients and EF model; no zip file is copied over ours.
3. **NOT FOUND (search) rows confirmed first**: our related code is read before building; a feature found present is dropped and recorded in tasks.md with our file and line.
4. **Tests per row group**: .NET API tests with two-tenant isolation and allowed and denied roles; Playwright tests per page; a failing test is fixed in the application, not the test.
5. **Background workers** (eHealth outbox, MIS delivery, notification sending, critical-alert escalation, daily statistics) run per tenant and are off in the test environment unless a test drives them.

### Phase 5 - Verify

1. **The ТЗ is read in consecutive line ranges**, each read in full, long lines whole; requirements go to `checklist.md` with their line numbers.
2. **Checks run against the application as the user runs it**, signed in through the identity server, inside a test tenant, never against `lis` data.
3. **A failure stops that area until fixed**; the user rebuilds and restarts; the check is repeated.
4. **Evidence per requirement** in `results/`.

## Risks / Trade-offs

- [A NOT FOUND (search) row turns out present] → Phase 4 decision 3.
- [Zip code assumes one organization and its own access model] → Phase 2 decision 3, Phase 3 decision 5, isolation tests.
- [Wrong role assignment] → one allowed-role and one denied-role test per right.
- [An endpoint left unguarded] → a test lists all endpoints and fails for one without a right that is not public.
- [A row depends on a later area] → the dependency is moved earlier and recorded in tasks.md.
- [External services (eHealth, fiscal, SMS) unavailable] → Mock and Replay modes and test doubles.
- [ТЗ and our project's rules disagree (e.g. the ТЗ's "no user authorization in the module" against the docx's identity login, roles and tenancy)] → the docx rules stand; Phase 5 records the difference.

## Migration Plan

- Each migration has a working `Down`; nothing is dropped or truncated in `lis`; the application upgrades `lis` when the user runs it.
- Tests never use `lis`; each run builds its own temporary database.
- Each area lands as its own commit series in branch `feedback` (commits by the user); rollback reverts that area's commits.
