t# Edits needed for 2.1, 13.1 and 14.2

Checked on 2026-11-22, read-only. Sources of truth (user's R5): `old-docs/LIS_план_старта_для_разработчика_1.docx` (main source of truth); for the functionality being moved, `feedback-on-lab/ТЕХНІЧНЕ ЗАВДАННЯ v4 — модуль «Лабораторна інформаційна система» (MedLink LIS 4.4.md` and the zip's `docs/КОНЦЕПЦІЯ_ЛІС_MedLink_v4.4.md`. Also read: our code and seed files (branch `feedback`, working tree), the zip `feedback-on-lab/MedLink_LIS_sources_20261111.zip` (all source files for the port), and the current `lis` schema (read-only, user's R7). User answers used: R4, R5, R6, R7, R9, R10 (prompt log 2026-11-22 entries 22-25). Open questions are at the end.

## 1. Database edits: all in one go, in this order

### 1.1 Make the migrations run on `lis` (14.2)

Current `lis`:
- `__EFMigrationsHistory`: 0001, 0002, 0003, 0004.
- Owners: 89 tables `lab_migrator`, 22 tables `lis` (`aud_event`, `id_device_token`, `id_invitation`, `id_membership`, `id_membership_division`, `id_membership_role`, `id_permission`, `id_role`, `id_role_permission`, `id_user`, `ins_gateway`, `int_api_key`, `int_client`, `ord_order_identifier`, `ord_patient_identifier`, `ord_patient_insurance`, `ord_requester`, `tn_division`, `tn_requisites`, `tn_sequence`, `tn_settings`, `tn_tenant`), `__EFMigrationsHistory` `postgres`. Reading `__EFMigrationsHistory` as `lab_migrator` (the role of `MigratorConnection` in `appsettings.json`, which `run.sh` / `run.cmd` migrate with; `appsettings.Development.json` has no connection strings) returns "permission denied for table __EFMigrationsHistory".
- How it is done in our DB (user's R10): `__EFMigrationsHistory` in `lis` is owned by `postgres`, the cluster's superuser, so 0001–0004 were recorded in `lis` as `postgres`; the database owner is role `lis` (`.claude/instances.md`). The migrations are applied as `postgres`, the same way.

`lis` against the model after 0004 (`20261025195202_0004_lab_data_independence.Designer.cs`):

| Table | Missing in `lis` | Only in `lis` |
|---|---|---|
| `tn_tenant` | created_on, created_by, modified_on, modified_by, record_state | created_at, time_zone |
| `tn_settings` | time_zone, report_date_format, status_colors_json, criticality_colors_json, report_language, audit columns | date_format, default_form_language, status_color_markers, criticality_color_markers |
| `tn_requisites` | logo_base64, audit columns | logo_url |
| `id_membership` | department_id, position_name, audit columns | created_at, role_id |
| `id_membership_division` | id, audit columns | — |
| `id_role` | code, is_system, audit columns | is_system_role |
| `id_role_permission` | id, permission_code, tenant_id, audit columns | permission |
| `id_user` | display_name, audit columns | created_at, is_platform_admin, name |

Tables in `lis` that no migration, no part of our model and nothing in the zip has: `aud_event`, `ehd_dictionary`, `ehe_medical_service_program`, `id_device_token`, `id_invitation`, `ins_gateway`, `int_api_key`, `int_client`; they stay as they are (nothing is dropped in `lis`). `lis` also already has `ehe_medical_referral_category`, which 0005 creates.

Against our final model (model snapshot) the `tn_tenant`, `tn_settings`, `tn_requisites` and `id_membership` columns of `lis` match; the snapshot has no audit columns on them, while 0003 creates them and no migration drops them. Still different from the final model and not added by 0005–0018: `id_membership_division.id`; `id_role` (code, is_system, audit columns / is_system_role); `id_role_permission` (id, permission_code, tenant_id, audit columns / permission); `id_user` (display_name, audit columns / created_at, is_platform_admin, name).

Migration 0005 (`20261103164251_0005_tenancy_columns_referral_category.cs`) on `lis`:
- adds 9 columns `lis` already has (`tn_requisites.logo_url`; `tn_settings.date_format`, `status_color_markers`, `criticality_color_markers`, `default_form_language`; `tn_tenant.time_zone`, `created_at`; `id_membership.created_at`, `role_id`) with plain `AddColumn`;
- creates `ehe_medical_referral_category` with its index, RLS, grant and owner, which `lis` already has with the same columns and types;
- sets defaults on `created_on` and `record_state` of `tn_tenant`, `tn_settings`, `tn_requisites`, `id_membership`, `id_membership_division` (lines 105-109); `lis` has neither column on those tables.

Needed: a migration change so that 0005–0019 apply on `lis` as it is, without dropping any `lis` data, for every difference above.

### 1.2 New migration 0019 (13.1)

The model already has (uncommitted, no migration, not in the model snapshot):
- `LabSeedMarker` → table `lab_seed_marker` (`code` varchar(64), `tenant_id`, `applied_on`, `note` varchar(256) null; key `tenant_id` + `code`) with tenant index, forced RLS, `tenant_isolation` policy and grants in the same migration (docx: «каждая tenant-scoped таблица — с tenant_id и RLS-политикой в той же миграции»);
- `LabReferenceLayer.Source` → column `lab_reference_layer.source` varchar(256) null.

No other schema change is needed by the seed: the other fields it uses exist in our model, or the zip seeders do not store them (`tests.json` `normText`, `org.json` `specialityName`). Working `Down`; model snapshot updated.

### 1.3 The existing seed per tenant (13.1)

The existing seed is loaded per tenant, each tenant with ids of its own and seed markers per tenant. The zip seed data of section 2 is not part of this step; it is added in one step after the functionality port, tasks.md 31.1 (user's R17).

- Per tenant: shared dictionaries (biomaterials, tube types, methods, analyzer types, micro-organisms, antibiotics; design.md Phase 2 decision 6) once; the others per tenant. Today the seeder gives every tenant the same ids (`DeterministicGuid.For("test:" + code)` at `SeedService.cs:437`, the ids written in `org.json`, the settings id `lab-settings-default`), and those tables' key is the id alone, so a second tenant's rows need ids of their own.
- `src/MedLink.LIS.Api/Program.cs:151-158`: the start seeds exactly one tenant and throws when `tn_tenant` has more than one row.

### 1.4 Applying to `lis` (14.2)

1. Read-only before: `__EFMigrationsHistory` and exact row counts of every table.
2. `dotnet tool run dotnet-ef database update` (the step `run.sh` / `run.cmd` run before the start; the API start applies no migrations) connected as `postgres` (R10, 1.1).
3. Application start: the seed of 1.3 runs.
4. Read-only after: history and row counts; compared with step 1.

## 2. Zip seed data, added in one step after the functionality port (tasks.md 31.1, user's R17)

All of this section is added at once, when the functionality is ported and the schema is final. Loaded at the first start into new tenants and `lis`'s existing tenant, with seed markers, as the zip does (user's R4).

### 2.1 Zip seed to port (zip-only data, written for our model)

| Zip source | Content | Our tables |
|---|---|---|
| `db/seed/biochem_catalog.json` + `BiochemCatalogSeeder.cs` (seed-marker packs `ref-dictionaries-v1`, `biochem-catalog-v1`, `blood-group-journal-v1`) | units 34, conversions 37, age groups 14, rejection reasons 22, cancel reasons 15, methods METH_47…50, biomaterials BM_19, BM_20, tubes FLUORIDE, SERUM_PLAIN, URINE_24H, tests 30 with norms, `patches` 82 (fill only empty method and LOINC of existing tests), `extraNorms` 18 (extra layers of existing tests), blood group tests BLOOD_ABO / RH_FACTOR; marks seeded layers with `source`; then `UnitCatalog.LinkAllAsync` | `lab_unit`, `lab_unit_conversion`, `lab_age_group`, `lab_rejection_reason`, `lab_cancel_reason`, `lab_method_type`, `lab_biomaterial_type`, `lab_tube_type`, `lab_test_definition`, `lab_reference_layer`, `lab_seed_marker` |
| `db/seed/pathology.json` + `SeedService.SeedPathologyAsync` / `RepairPathologyReferenceAsync` | templates 6, ICD-O 19, stains 18, IHC reflex rules 3, material types 5 (+ CYTO by the repair step), prices 6, fixatives 3, reject reasons 6 | `lab_path_template`, `dct_icdo`, `lab_stain_method`, `lab_ihc_reflex_rule`, `lab_path_material_type`, `lab_path_price`, `lab_fixative`, `lab_path_reject_reason` |
| `Services/DictionaryRuntime.SeedAndApplyAsync` | cytology items (materials, adequacy, categories), pathology prices, report templates `final`, `preliminary`, `cito` | `lab_path_cyto_item`, `lab_path_price`, `lab_report_template` |
| `db/seed/mis_catalog.json` + `MisCatalogSeeder.cs` | tests 23, profiles 9, analyzers 14 (2 marked `existing`), eHealth interventions 25, service packages 3; then `MisCatalogService.RecomputeReadinessAsync` | `lab_test_definition`, `lab_test_profile`, `lab_analyzer`, `lab_analyzer_service`, `lab_ehealth_intervention`, `lab_intervention_map`, `lab_service_package` |
| `SeedService.SeedContainerTypesAsync` | container types TB-24, TB-48, BAG-12, AMB-24, PKG-10 | `lab_transport_container_type` |
| `DemoDataSeeder.cs`: `SeedMisDemoAsync`, `SeedSendOutDemoAsync`, `SeedGuideE2eDemoAsync`; `PathologyDemoSeeder.cs` | demo orders for MIS, send-out and guide checks; demo pathology cases | demo data through our services |

### 2.2 Rows from the zip's seed files of the same name

Added to our seed files:
- every zip biomaterial, tube type and method our files lack (user's R9: "all"): biomaterials BM_01…BM_18; tube types K2_EDTA, K3_EDTA, LI_HEPARIN, BLOOD_CULTURE, SWAB, BLOOD_GAS, SLIDE; methods METH_01…METH_46;
- the zip rows the ported seed of 2.1 refers to (table below);
- for rows both seeds have with the same key and different values, the zip's values (user's R6: "port their values just in case"): tests 48, tube types 5, profiles 6, organisms 7, antibiotics 9, performers 3, employees 6, patients 6, services 6, sections 5, payers 5, workflow template CLINICAL, reflex rule PSA→FPSA, price list CLINIC-ZD, policy UQ-778812, connector DEMO-INSTALL-KEY-0001, settings 11 fields.

Our rows the zip lacks stay; unwanted rows are removed after the full port (user's R9). Codes (user's R5): the docx states no seed codes; the ТЗ v4.4 states only the biomaterials "BM_01…BM_18" (FR-DIC-002, §7.5); the zip's КОНЦЕПЦІЯ v4.4 states none.

Our `SeedService` (`SeedDictionariesAsync`, `SeedTestsAndProfilesAsync`, `SeedReferenceLayersAsync`, `SeedSectionsAsync` and the others) and the zip's `SeedService` load these files only into empty tables. The tables in `lis` are not empty, while the zip's `BiochemCatalogSeeder` and `MisCatalogSeeder` look biomaterials, tube types, methods, sections and tests up by code (e.g. `bm[Str(el, "biomaterialCode")!]`). So the rows below, which those seeders refer to, have to reach `lis`'s existing tables too. Every row of this section that `lis` does not have is added to `lis`; rows `lis` has are not changed (user's R11: "we add that we dont have and dont what we have").

| Our file | Rows the ported seed refers to | Referred to by |
|---|---|---|
| `tests.json` | ESR, HCT, LACTATE, LYMPH_PCT, MCH, MCHC, MCV, NEUT_PCT | `mis_catalog.json` profiles, analyzers and packages |
| `reference_layers.json` | the 26 zip layers of those 8 tests | the tests above |
| `biomaterials.json` | BM_04, BM_05, BM_07, BM_18 | `mis_catalog.json` and `biochem_catalog.json` tests, the 8 tests above |
| `tube_types.json` | BLOOD_GAS, LI_HEPARIN | `mis_catalog.json` tests, test LACTATE |
| `method_types.json` | METH_02, METH_05, METH_07, METH_15, METH_19, METH_20, METH_21, METH_25, METH_27, METH_29, METH_30, METH_31, METH_32, METH_40, METH_46 | `biochem_catalog.json` `methodRef` |
| `sections.json` | section HEM and workflow template HEMATOLOGY | `mis_catalog.json` tests, the 7 haematology tests above |

Zip rows our files lack that are neither biomaterials, tube types or methods nor referred to by the ported seed: tests HBA1C, HISTO, CYTO; 126 more reference layers; reflex rules TSH→FT4, GLU→HBA1C; organisms MRSA, SPNE, EFAL; antibiotics AMX, IPM, LEV, AMK, VAN, LZD, FOX; 18 breakpoints; QC lots XN1-24091, XN2-24092, CCM1-5581, CCM2-5582; analyzers SYSMEX_XN1000, MINDRAY_BS240; departments KDL, CP-01, BR-PECH; referrals 0001-2026-A7K3, 0002-2026-B8M4; section CYTO; workflow templates COAGULATION, URINALYSIS, MICROBIOLOGY, PATHOLOGY, CYTOLOGY; price lists RETAIL-2026, UNIQA-2026, INGO-2026, NSZU-PMG; payer INTERNAL; policy IN-2026-55410; settings coldChainMinC, coldChainMaxC, labelPrinterHost, labelPrinterPort, labelPrinterName. These are added too (user's R12: "yes"); anything redundant is removed after the functionality is ported (user's R11).

### 2.3 Seeder code

- `src/MedLink.LIS.Api/Data/Seed/SeedService.cs`: the seed steps of 2.1 with seed markers per tenant (`lab_seed_marker` key `tenant_id` + `code`), run at the first start for the existing tenant too (R4).

## 3. Tests (run by the team after the edits)

- 13.1: the test "seeding tenant B leaves tenant A's edits unchanged" (does not exist today), run in 31.1 after the units seed is added (user's R16, R17). Tests for the seed of section 2 are in 31.1: 21.4 "new tenant", the blood group journal's default test codes (24.3), the first-start fills (pathology prices and cytology items, report templates).
- Phase 3 tests create the rows they need through the application's API with fixed values (user's R17).
- 2.1: `tests/MedLink.LIS.Tests/Api/ApiIntegrationTests.cs` `CreateTenantAsync` / `CreateTenantPairAsync` (lines 120-160) today add tenant, division, person, employee, membership and user profile only, no seed; "verify an existing cross-tenant test still passes with it" (10 `*TenantIsolationTests` files use the helper today).
- The table test (2.2) and the schema test (2.3) cover `lab_seed_marker`; migrations from 0006 to 0019 apply and roll back on a temporary database.
- The full .NET suite on its temporary database.
- 14.2: the before/after comparison of 1.4.

## 4. Questions

None open.
