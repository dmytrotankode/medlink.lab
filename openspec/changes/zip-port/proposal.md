# Proposal

## Why

The user's task (prompt log 2026-11-17-openspec-commands.md, entries 90, 105, 115): "take what we dont have from the zip file and move to our project so we could cover the functionality that is in there. we need to prepare a plan to do that" - "i did not say merge that project".

A code-reading check (entries 111-114) found what the zip project has and this branch (`laboratory/`, `feedback`, `4c3065c`) does not. Its four findings tables are in this folder:

| File | Area | Rows | Missing | Not found (search) | Partial | Present |
|---|---|---|---|---|---|---|
| `findings-1-pathology.md` | pathology and cytology (PAT-1…50) | 50 | 34 | 0 | 14 | 2 |
| `findings-2-ehealth-mis.md` | eHealth and MIS (EM-1…56) | 56 | 19 | 14 | 21 | 2 |
| `findings-3-finance-queue-logistics.md` | finance, queue, logistics (FQL-1…73, rows numbered in file order) | 73 | 25 | 35 | 8 | 5 |
| `findings-4-results-dicts-quality-other.md` | results, dictionaries, quality, other (RDQ-A1…N6) | 93 | 18 | 53 | 19 | 3 |

MISSING: our code for the feature was read and does not do it. NOT FOUND (search): searches of our code found nothing; our code was not read. Still unchecked: role rules per action. The zip's pathology demo and seed files are checked in edits-needed.md section 2.

## What Changes

The functionality of every MISSING, NOT FOUND (search) and PARTIAL row is built into our project, with the zip code as the source and our model as the target. No merge, no new branch, no zip file copied over a file of ours.

- **Phase 1 - Remove what is not a port of a feature:** every file changed since branch `reports-and-barcodes` is reviewed and what is not a port of a zip feature is removed from the code ("everything that is not a port of a feature must not be in code", "even the already commited files by the old plan", user, 2026-11-22).
- **Phase 2 - Modules:** the missing features first, area by area: clinic settings and platform, dictionaries, results and quality, preanalytics and logistics, reports and notifications, MIS integration, eHealth, finance, queue and partner portals, pathology and cytology, in-app guide. With each feature: the database and the existing seed files edited as that feature needs ("we do the missing features first and edit the db and seed files by need for that feature", user, 2026-11-22), its rights (a right the documents do not settle goes to admin and doctor for testing and into the rights map, settled at the end), module switches, personal-data masking, the access-denied screen, and its tests ("no test before the featur in question is implemented").
- **Phase 3 - Project-wide test and the steps at the end:** the full .NET and Playwright suites once all features are ported ("check that they work and do the project wide test", user, 2026-11-22); then the seed files generated from the final schema with all the zip seed data in one step, and the rights map settled with the user ("the planed data steps at the end"; "we are doing the data edit for the seeds to the end"). There is no data phase: the tables a feature needs are built with the feature (migrations 0006-0018 already exist; our tenants, divisions, settings, sequences and patients replace the zip's `org_*`, `lab_department_settings`, `lab_counter`, `mis_patient_card`).

Not in scope:
- PRESENT rows: EM-6, EM-56, FQL-28, 29, 30, 36, 53, PAT-1, PAT-2, RDQ-C1, D3, J1, and FQL-49 (found present by task 1.2, data-map.md).
- Rows left out by written rules: EM-44 (read-only bridge to the MIS database: "lab data independent from evomis, no evomis tables"); RDQ-J4 None-mode guard, J7, M2 (their auth modes, auth config endpoint, IdentitySim: our identity login is required); RDQ-J11 (their schema tools: our schema is built only by EF migrations).

## Capabilities

### New Capabilities

- `tenant-data-isolation`: every record of the added functionality belongs to one tenant and is visible only inside it.
- `operation-rights`: every new operation requires a right granted through roles; public and key-based endpoints are the explicit exceptions.
- `clinic-settings`: module switches, clinic profiles, identification scheme, optional process steps, platform defaults.
- `lab-dictionaries`: reference dictionaries, import and export, catalog seed.
- `result-quality`: result pipeline additions, calibration, critical alerts, quality registry, patient merge, biobank and connector additions.
- `preanalytics-logistics`: roll barcodes, courier routes, rejection statistics, manifests, transport containers.
- `reports-notifications`: report language, templates, archive, journals, work reports, notification sending.
- `mis-integration`: interventions, mapping, analyzer services, MIS referrals, distribution, routing, MIS events.
- `ehealth-signing`: eHealth exchange, sign-in, package, signing, outbox, conclusions, publication.
- `lab-finance`: pre-authorisation, cash, fiscal receipts, exports, finance reports, performer settlements, billing and client pages.
- `queue-portals`: electronic queue and partner portals.
- `pathology`: pathology and cytology cases.
- `in-app-guide`: interactive instructions.

### Modified Capabilities

None (no specs exist yet under `openspec/specs/`).

## Impact

- `src/MedLink.LIS.Api` (entities, `LisDbContext`, migrations, services, controllers, seed), `src/MedLink.LIS.Web` (pages, menu, route guards), `src/MedLink.LabConnector` (rows RDQ-K7…K9 only), new `MedLink.Guide` projects, `tests/`.
- `Data/Helpers/ApplicationOperations.cs`, `PermissionCatalog.cs`, `RightsSeedHelper.cs`, `db/seed/*` (seed files only after the user's go-ahead).
- Database roles `lab_app` / `lab_migrator`: grants on new tables.
