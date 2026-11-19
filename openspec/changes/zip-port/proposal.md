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

MISSING: our code for the feature was read and does not do it. NOT FOUND (search): searches of our code found nothing; our code was not read. Still unchecked: role rules per action and the zip's pathology demo and seed files.

## What Changes

The functionality of every MISSING, NOT FOUND (search) and PARTIAL row is built into our project, with the zip code as the source and our model as the target. No merge, no new branch, no zip file copied over a file of ours.

- **Phase 2 - Data:** EF migrations 0006 onwards with tenant isolation for the data those rows need; our tenants, divisions, settings, sequences and patients replace the zip's `org_*`, `lab_department_settings`, `lab_counter`, `mis_patient_card`; seed dictionaries per tenant after the user's go-ahead on seed files.
- **Phase 3 - Access:** a right for every new operation, roles from the ТЗ and our seed, the public and partner-key list, module switches checked with rights, personal-data masking by role, the access-denied screen.
- **Phase 4 - Modules:** the functionality itself, area by area: clinic settings and platform, dictionaries, results and quality, preanalytics and logistics, reports and notifications, MIS integration, eHealth, finance, queue and partner portals, pathology and cytology, in-app guide.
- **Phase 5 - Verify:** the whole application checked against the ТЗ v4 ред. 4.4 (entry 82).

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
