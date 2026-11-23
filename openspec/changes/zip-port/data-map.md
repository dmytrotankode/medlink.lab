# Data map (Phase 4, tasks 1.1 and 1.2)

Written by two read-only worker agents under a task gatekeeper and a rules gatekeeper (prompt log entries 123-124); both FINALs accepted, no rule breaches. Part A covers clinic settings, dictionaries, results and quality, preanalytics and logistics, reports and notifications; part B covers MIS integration, eHealth, finance, queue and portals, pathology and cytology, guide. Z = zip tree, O = `laboratory/src/MedLink.LIS.Api`.

## Outcome of task 1.2 and changes to scope

- FQL-49 is present in our code (O `Services/ReportService.cs:237-357`, routes `Controllers/OrdersSamplesController.cs:101-119`) and is dropped from scope.
- Partly present (kept in scope for the missing part): FQL-48, FQL-12, FQL-18, FQL-40, EM-35, EM-47, RDQ-F12.
- All other NOT FOUND (search) rows of the inventory are confirmed absent (evidence in parts A and B).

## Decisions taken from the code

- `lab_department_settings` maps to our `tn_division`, which already holds the department kind, phone and active flag (O `Data/Entities/TenancyEntities.cs:11-14, 34-37`); design.md Phase 4 decision 3 is corrected accordingly.
- The zip's `lab_settings` columns go on our `lab_settings` (O `Data/Entities/SystemEntities.cs:24-64`), the table with the same role in our model.
- No new price package fields: the zip's and our `LabPricePackage` have the same columns.
- EM-45 belongs to Reports and notifications (design.md table); tasks.md groups 7 and 8 are corrected accordingly.

## Points the code does not settle (implementation follows the design; to review)

- Guide tables need a nullable `tenant_id` with shared rows; our code has no pattern for it (O `Base.cs:36-49`, `LisDbContext.cs:338-339`). Tasks 12.2 implements the shared-row policy of design.md Phase 4 decision 2.
- Public lookups by partner key hash and queue access code: following the connector key pattern (O `LisDbContext.cs:32-37`), they are looked up across tenants and then work inside the found tenant.
- The queue day boundary uses the tenant's time zone (O `TenancyEntities.cs:23`), Europe/Kyiv by default (spec clinic-settings, "Kyiv time on printed forms").

# Part A

Paths: Z = `scratchpad/fc/zip/src/MedLink.LIS.Api`, O = `/Users/artemchervonenko/Documents/work/medlink/laboratory/src/MedLink.LIS.Api`.

## Rules every new table follows

- **Tenant column:**
  - Text-key tables use `TenantEntity` (O `Data/Entities/Base.cs:41-44`): id `varchar(64)` primary key, audit columns `created_on`, `created_by`, `modified_on`, `modified_by`, `record_state` (O `Base.cs:14-28`), and `tenant_id`.
  - Whole-number-key dictionaries use `TenantIntEntity` (O `Base.cs:46-49`).
  - Existing tables used as the pattern: `lab_reagent_lot` (O `LogisticsBiobankReagentEntities.cs:82-83`) and `lab_biomaterial_type` (O `DictionaryEntities.cs:8-9`, key set by the app at O `LisDbContext.cs:244`).
- **Tenant filter and indexes:** every tenant-scoped table automatically gets the tenant query filter and has `tenant_id` put first in its indexes (O `LisDbContext.cs:289-293, 338-339, 431-447`). `tenant_id` is stored as `uuid` (O `LisDbContext.cs:405-421`). The row-level security helper is `EnableRls` (O `MigrationHelpers.cs:47-56`).
  - So "unique (code)" below means unique (`tenant_id`, `code`); the zip itself has no tenancy.
- **Tables keyed by code:** pattern `lab_numerator`, key (`tenant_id`, `code`) (O `SystemEntities.cs:66-70`, `LisDbContext.cs:257`).
- **Links to a division:** pattern `lab_sample_logistics.origin_department_id` → `tn_division` (O `LogisticsBiobankReagentEntities.cs:11, 26`), stored as `uuid` (O `LisDbContext.cs:401, 413-414`).

**Replacements:**

| Zip | Ours | Where it applies in my areas |
|---|---|---|
| `org_department` | `tn_division` (O `TenancyEntities.cs:27-41`) | Route points (Z `PreanalyticsEntities.cs:64, 70`), checkpoints (`:78, 87`), container origin and destination (Z `TransportContainerEntities.cs:45-46, 71-72`), daily statistics `department_id` (Z `MisIntegrationEntities.cs:346`) |
| `lab_counter` (Z `SystemEntities.cs:178-184`) | `tn_sequence` (O `TenancyEntities.cs:67-74`, key at `LisDbContext.cs:259`, used through `NumeratorService.cs:48, 52-57`) | Counter `lab_transport_container_barcode` (Z `LogisticsService.Containers.cs:67`), scope `ALL` |
| `mis_patient_card` | `ord_patient` (O `PatientEntities.cs:6-25`) | Consent, merge, critical alert, report run, notification patient |
| `org_organization` | `tn_tenant` | No zip entity in my areas refers to it |
| `lab_department_settings` | see decision point 2 above | — |

## Clinic settings (FQL-66…73, RDQ-I1…I6)

New columns on our `lab_settings` (O `SystemEntities.cs:24-64`); all Z references are `SystemEntities.cs`. Columns used by rows in other areas are listed here too, marked with the row.

| Row | Zip field (line) | New column on `lab_settings` |
|---|---|---|
| FQL-66, I1 | Module flags (86-114) | `module_qc` bool not null default true; `module_reagents` true; `module_biobank` true; `module_microbiology` true; `module_preanalytics` false; `module_pathology_ext` true; `module_queue` false; `module_doctor_portal` false; `module_clinic_portal` false; `module_finance` false; `module_blood_group_journal` true |
| FQL-67, 68, 69 | — | No data needed (they use the FQL-66 columns) |
| FQL-70, I2 | ClinicProfile (126) | `clinic_profile` varchar(32) null |
| FQL-71 | IdentificationScheme (96) | `identification_scheme` varchar(24) not null default `'TUBE_UNIQUE'` |
| FQL-72 | — | No data needed: the zip builds the barcode from the order number's digits and checks existing barcodes, with no counter (Z `NumeratorService.cs:103-120`) |
| FQL-73 | PreprintedBarcodes (98) | `preprinted_barcodes` bool not null default false; also uses the FQL-47 sample columns |
| I3 | RequireDoctorVerification (84) | `require_doctor_verification` bool not null default true |
| I4 | LockClosedOrders (82) | `lock_closed_orders` bool not null default false |
| I5 | ResultAcceptWindowDays (80) | `result_accept_window_days` int not null default 0 |
| I6 | AcceptLongBarcodes (77) | `accept_long_barcodes` bool not null default false |
| B2, B3 | (51, 53) | `block_on_expired_calibration` bool false; `calibration_warn_days` int 7 |
| FQL-51 | (100) | `courier_max_transit_minutes` int not null default 240 |
| G5 | (116, 119, 120) | `blood_group_test_codes` varchar(256) default `'BLOOD_ABO'`; `blood_group_journal_only_verified` bool false; `rh_test_codes` varchar(256) default `'RH_FACTOR'` |
| A16 | (124) | `reagent_write_off` bool false |
| C2, C3 | (140, 142, 144) | `critical_notify_enabled` bool false; `critical_escalation_minutes` int 30; `critical_escalation_employee_id` varchar(64) null → `org_employee` |
| A17 | (150) | `competency_check_mode` varchar(16) default `'OFF'` |
| G1 | ReportLanguage (39) | Already exists: `tn_settings.default_form_language` (O `TenancyEntities.cs:64`) |

## Dictionaries (RDQ-F1…F7, F12, F13)

| Row | Zip entity (file:line) | Our table and columns | Keys and indexes (zip `LisDbContext.cs`) |
|---|---|---|---|
| F1 | `LabUnit` (Z `ReferenceDictionaryEntities.cs:8-22`) | `lab_unit` (`TenantIntEntity`): `code` varchar(64), `name` varchar(64), `full_name` varchar(256) null, `dimension` varchar(32) default `'OTHER'`, `system_kind` varchar(16) default `'OTHER'`, `sort_order` int 100, `is_active` bool true | unique (`code`) (`:260`) |
| F1 | `LabUnitConversion` (`:24-38`) | `lab_unit_conversion` (`TenantEntity`): `test_code` varchar(64), `from_unit_id` int → `lab_unit` (restrict), `to_unit_id` int → `lab_unit` (restrict), `factor` double 1, `offset` double 0, `note` varchar(256) null, `is_active` | unique (`test_code`, `from_unit_id`, `to_unit_id`) (`:264-266`) |
| F1 | New columns | `lab_test_definition.unit_id` int null → `lab_unit` (Z `DictionaryEntities.cs:78`); `lab_reference_layer.unit_id` int null (`:190`) | — |
| F2 | `LabAgeGroup` (`:40-53`) | `lab_age_group` (`TenantIntEntity`): `code` varchar(64), `name` varchar(256), `age_from` double 0, `age_to` double 120, `age_unit` varchar(8) `'YEARS'`, `sort_order`, `is_active`; plus `lab_reference_layer.age_group_id` int null (Z `DictionaryEntities.cs:192`) | unique (`code`) (`:261`) |
| F3 | `LabRejectionReason` (`:55-67`) | `lab_rejection_reason` (`TenantIntEntity`): `code` varchar(64), `name` varchar(256), `category` varchar(32) `'OTHER'`, `requires_recollection` bool true, `sort_order`, `is_active`; plus `lab_order_sample.reject_reason_code` varchar(64) null (Z `WorkflowEntities.cs:197`), linked by code with no foreign key (Z `DictionaryService.cs:377`) | unique (`code`) (`:262`) |
| F4 | `LabCancelReason` (`:69-79`) | `lab_cancel_reason` (`TenantIntEntity`): `code`, `name`, `category` varchar(32), `sort_order`, `is_active`; plus `lab_order.cancel_reason_code` varchar(64) null (Z `WorkflowEntities.cs:84`) | unique (`code`) (`:263`) |
| F5 | `LabTestSynonym` (Z `DictionaryExtraEntities.cs:11-20`) | `lab_test_synonym` (`TenantEntity`): `test_code` varchar(64), `synonym` varchar(256), `language` varchar(8) `'uk'`, `is_active` | index (`test_code`, `synonym`) (`:304`) |
| F6 | `LabWorkCalendarDay` (`:33-43`) | `lab_work_calendar`: `day` timestamp, `kind` varchar(16) `'HOLIDAY'`, `name` varchar(256) null, `is_active` | unique (`day`) (`:305`) |
| F7 | `LabReagentItem` (`:45-60`) | `lab_reagent_item`: `code` varchar(32), `name` varchar(256), `manufacturer` varchar(128) null, `catalog_number` varchar(64) null, `unit` varchar(32) null, `test_code` varchar(64) null, `storage` varchar(64) null, `minimum_tests` int 50, `is_active`; plus `lab_reagent_lot.reagent_item_id` varchar(64) null (Z `LogisticsBiobankReagentEntities.cs:99`) | unique (`code`) (`:306`) |
| F12 | `LabSeedMarker` (Z `ReferenceDictionaryEntities.cs:81-88`; the zip key is `code` alone) | `lab_seed_marker`: `tenant_id`, `code` varchar(64), `applied_on` timestamp, `note` varchar(256) null; key (`tenant_id`, `code`) following the `lab_numerator` pattern. Also `lab_reference_layer.source` varchar(256) null (Z `DictionaryEntities.cs:194`, set by the seeder at Z `BiochemCatalogSeeder.cs:251`). The seeder writes units, conversions, age groups, reasons, tests, reference layers and seed markers (grep of `BiochemCatalogSeeder.cs`) | — |
| F13 | Name in English | `lab_test_definition.name_en` varchar(256) null (Z `DictionaryEntities.cs:73`); `lab_test_profile.name_en` varchar(512) null (`:127`) | — |

## Results and quality (RDQ-A1…A17, B1…B4, C2…C4, E1…E5, H1…H4, L1)

New columns on existing tables (Z `WorkflowEntities.cs` unless noted):
- `lab_test_result`:
  - `is_calculated` bool, `calc_formula` varchar(512) null, `calc_inputs_json` text null (297-301)
  - `dilution_factor` double null, `raw_value` double null (304-306)
  - `out_of_linearity` bool (308)
  - `reagent_lot_id` varchar(64) null, `reagent_lot_number` varchar(64) null (310-311)
  - `calibration_warning` varchar(512) null, `calibration_id` varchar(64) null (278-280)
- `lab_order_test`: `dilution_factor` double null, `rerun_count` int 0 (239-241)
- `lab_reagent_lot`: `units_per_test` int 1 (Z `LogisticsBiobankReagentEntities.cs:102`)
- `lab_analyzer_parameter_map`: `linearity_low` double null, `linearity_high` double null, `auto_dilution_factor` double null (Z `ConnectorEntities.cs:93-97`). Ours does not have them (O `ConnectorEntities.cs:68-79`).

New tables:

| Zip entity | Our table and columns | Keys and indexes |
|---|---|---|
| `LabResultAttempt` (Z `WorkflowEntities.cs:317-345`) | `lab_result_attempt`: `order_test_id` varchar(64) → `lab_order_test`, `attempt_no` int, `kind` varchar(16) `'INITIAL'`, `numeric_value` double null, `string_value` varchar(512) null, `unit` varchar(64) null, `flag` varchar(16) `'NONE'`, `dilution_factor`, `raw_value`, `out_of_linearity`, `analyzer_id` varchar(64) null, `reagent_lot_id` null, `entered_by_id` null, `entered_at`, `is_accepted`, `superseded_by_rerun`, `accepted_by_id` null, `accepted_at` null, `comment` varchar(1024) null | No index declared in the zip (only the table registration, Z `LisDbContext.cs:85`) |
| `LabCalibration` (Z `CalibrationEntities.cs:7-33`) | `lab_calibration`: `analyzer_id` varchar(64) → `lab_analyzer`, `test_code` null, `reagent_lot_id` null → `lab_reagent_lot`, `calibrator_name` varchar(256) null, `calibrator_lot` varchar(64), `performed_at`, `calibration_value` double null, `unit` null, `accepted` bool true, `reject_reason` varchar(512) null, `valid_until`, `next_due_at`, `performed_by_id` null, `comment` varchar(1024) null | index (`analyzer_id`, `test_code`, `performed_at`) (`:271`) |
| `LabCriticalAlert` (Z `CriticalAlertEntities.cs:12-41`) | `lab_critical_alert`: `result_id`, `order_test_id`, `order_id`, `patient_id` → `ord_patient`, `test_code`, `flag` varchar(16), `status` varchar(16) `'OPEN'`, `detected_at`, `doctor_employee_id` null → `org_employee`, `doctor_name` varchar(256) null, `doctor_notified_at` null, `doctor_channels` varchar(64) null, `escalate_at`, `escalated_at` null, `escalated_to_ids` varchar(512) null, `acknowledged_at` null, `panic_call_id` null, `note` varchar(1024) null | unique (`result_id`); index (`status`, `escalate_at`) (`:228-229`) |
| `LabSop` (Z `QualityRegistryEntities.cs:23-40`) | `lab_sop`: `code` varchar(64), `title` varchar(256), `version` varchar(32) `'1.0'`, `status` varchar(16) `'DRAFT'`, `effective_from` null, `review_due_at` null, `document_url` varchar(512) null, `description` varchar(2000) null, `target_kind` varchar(16) null, `target_code` null, `approved_by_id` null | unique (`code`, `version`) (`:214`) |
| `LabSopAcknowledgement` (Z `CriticalAlertEntities.cs:69-78`) | `lab_sop_acknowledgement`: `sop_id` → `lab_sop`, `sop_code`, `sop_version` varchar(32), `employee_id` → `org_employee`, `acknowledged_at` | unique (`sop_id`, `employee_id`) (`:239`) |
| `LabStaffCompetency` (Z `QualityRegistryEntities.cs:42-55`) | `lab_staff_competency`: `employee_id` → `org_employee`, `kind` varchar(16) `'TEST'`, `target_code` varchar(64), `assessed_at`, `valid_until` null, `assessor_id` null, `note` varchar(512) null, `is_active` | index (`employee_id`, `kind`, `target_code`) (`:215`) |
| `LabPatientConsent` (Z `QualityRegistryEntities.cs:7-21`) | `lab_patient_consent`: `patient_id` → `ord_patient`, `kind` varchar(32), `is_granted`, `granted_at` null, `revoked_at` null, `source` varchar(16) `'PAPER'`, `note` varchar(512) null, `recorded_by_id` null | unique (`patient_id`, `kind`) (`:213`) |
| `LabPatientMerge` (Z `CriticalAlertEntities.cs:52-67`) | `lab_patient_merge`: `source_patient_id` → `ord_patient`, `target_patient_id` → `ord_patient`, `source_caption` varchar(300) null, `target_caption` varchar(300) null, `reason` varchar(512), `different_ipn_confirmed` bool, `moved_json` text `'{}'`, `merged_by_id` null, `merged_at` | unique (`source_patient_id`); index (`target_patient_id`) (`:237-238`) |
| `LabReagentConsumption` (Z `LogisticsBiobankReagentEntities.cs:107-128`) | `lab_reagent_consumption`: `lot_id` → `lab_reagent_lot`, `order_test_id` null, `result_id` null, `sample_id` null, `analyzer_id` null, `test_code` null, `units` int, `shortfall` int, `kind` varchar(16) `'AUTO'`, `actor_id` null, `at`, `warning` varchar(512) null | No index declared in the zip |

Rows mapped to these tables and columns:

| Row | Data |
|---|---|
| A1 | The three calculation columns on `lab_test_result` |
| A2, A3, A5 | No data needed (they use A1's columns) |
| A4 | No data needed |
| A6 | `lab_result_attempt` |
| A7 | The dilution and rerun columns on `lab_order_test` and `lab_test_result` |
| A8 | `out_of_linearity` plus the three `lab_analyzer_parameter_map` columns |
| A9 | No data needed: the limits are constants in code (Z `MedLink.LIS.Core/Clinical/PlausibilityChecker.cs:17-23`) |
| A10 | No data needed (existing `lab_panic_call`, O `WorkflowEntities.cs:275-290`) |
| A11 | No data needed: the zip updates the existing status column atomically (Z `ResultPipelineService.cs:471-472`) |
| A12 | Uses `lab_rejection_reason` (F3); the zip's `lab_order_test` keeps only a free-text reason (Z `WorkflowEntities.cs:222`) |
| A13, A14, A15 | No data needed |
| A16 | `lab_reagent_consumption`, `units_per_test`, the reagent-lot columns on `lab_test_result`, and `lab_settings.reagent_write_off` |
| A17 | `lab_staff_competency` and `lab_settings.competency_check_mode` |
| B1, B2 | `lab_calibration` (B2 also uses `calibration_warn_days`) |
| B3 | The two calibration columns on `lab_test_result` and two `lab_settings` columns |
| B4 | No data needed |
| C2, C3 | `lab_critical_alert`, the `lab_settings` critical-alert columns, and the EM-51 recipient columns |
| C4 | No data needed |
| E1 | `lab_sop`, `lab_sop_acknowledgement` |
| E2 | `lab_staff_competency` |
| E3 | `lab_patient_consent` |
| E4 | No data needed: the zip only reads name, birth date, phone and tax number (Z `QualityRegistryService.cs:65-91`), and these are columns of our `ord_patient` (O `PatientEntities.cs:9-16`) |
| E5 | `lab_patient_merge` |
| H1, H2 | No data needed: they use existing archive-cell columns (Z `BiobankReagentService.cs:181-212`; ours O `LogisticsBiobankReagentEntities.cs:60-80`) |
| H3 | `lab_reagent_consumption` and `lab_test_result.reagent_lot_id` |
| H4 | `lab_reagent_consumption.shortfall` and `.warning` |
| L1 | No data needed: storage days and the keep-until date go in the existing `lab_sample_stage_event.data_json` (Z `SampleProcessingService.cs:209-217`; ours O `SectionEntities.cs:111`); the default days per section type are constants (Z `:148-154`) |

## Preanalytics and logistics (FQL-47…65; FQL-53 is a PRESENT row and out of scope)

| Row | Data |
|---|---|
| FQL-47 | `lab_order_sample.external_barcode` varchar(64) null, `external_barcode_at` null, `external_barcode_by_id` varchar(64) null (Z `WorkflowEntities.cs:166-168`); unique (`external_barcode`) (Z `LisDbContext.cs:248`) |
| FQL-48, 49 | No data needed (FQL-48 uses FQL-47's columns) |
| FQL-50 | `lab_courier_route` (Z `PreanalyticsEntities.cs:45-57`): `code` varchar(64), `name` varchar(256), `courier_name` varchar(128) null, `courier_phone` varchar(32) null, `max_transit_minutes` int null, `is_active`; unique (`code`) (`:249`). `lab_courier_route_point` (`:59-71`): `route_id` → route (cascade), `department_id` → `tn_division`, `seq` int, `planned_offset_minutes` int null; index (`route_id`, `seq`) (`:250-251`). Plus `lab_sample_logistics.route_id` varchar(64) null (Z `LogisticsBiobankReagentEntities.cs:26`) |
| FQL-51 | `lab_courier_checkpoint` (`:73-88`): `manifest_id` → `lab_sample_logistics`, `department_id` → `tn_division`, `kind` varchar(16) `'STOP'`, `scanned_at`, `scanned_by_id` null, `temperature` double null, `note` varchar(512) null; index (`manifest_id`, `scanned_at`) (`:252`). Plus `lab_settings.courier_max_transit_minutes` |
| FQL-52 | `lab_order_sample.reject_reason_code` and `lab_rejection_reason` (F3); the statistics also read the existing collector and order division (Z `PreanalyticsService.cs:395`) |
| FQL-54 | `lab_transport_container_type.temp_min_c` and `temp_max_c` (FQL-60) |
| FQL-55 | Uses FQL-47's columns |
| FQL-56 | No data needed: `"DAMAGED"` is a value in the existing item status `varchar(16)`, plus the existing sample reject reason (Z `LogisticsService.cs:226-234`; O `LogisticsBiobankReagentEntities.cs:37-38`) |
| FQL-57, 58, 59 | No data needed (screen only) |
| FQL-60 | `lab_transport_container_type` (Z `TransportContainerEntities.cs:22-35`): `code` varchar(64), `name` varchar(256), `capacity` int, `temp_min_c` double null, `temp_max_c` double null, `is_reusable`, `is_active`; unique (`code`) (`:280`) |
| FQL-61…65 | See below |

FQL-61…65 use three tables:
- **`lab_transport_container`** (Z `:37-75`):
  - `barcode` varchar(32)
  - `type_id` → container type (restrict)
  - `status` varchar(16) `'FREE'`
  - `origin_department_id` and `destination_department_id` → `tn_division`
  - `manifest_id` null → `lab_sample_logistics` (set null)
  - `packed_at` / `packed_by_id`, `sealed_at` / `sealed_by_id`, `dispatched_at` / `dispatched_by_id`, `received_at` / `received_by_id`, `returned_at` / `returned_by_id` (all null)
  - `temperature_seal` and `temperature_receipt` double null
  - `is_cold_chain_violated` bool
  - `notes` text null, `extra_barcodes_json` text null
  - `missing_count`, `extra_count`, `damaged_count` int
  - Keys: unique (`barcode`); index (`status`) (`:281-285`)
- **`lab_transport_container_item`** (`:77-93`): `container_id` (cascade), `sample_id` → `lab_order_sample`, `barcode` varchar(32), `position` int, `status` varchar(16) `'PACKED'`, `packed_at`, `packed_by_id` null, `received_at` null. Keys: unique (`container_id`, `position`), unique (`container_id`, `sample_id`), index (`sample_id`) (`:286-288`).
- **`lab_transport_container_event`** (`:95-110`): `container_id` (cascade), `event_type` varchar(16), `at`, `employee_id` null, `sample_barcode` varchar(32) null, `position` int null, `temperature` double null, `details` varchar(1024) null. Index (`container_id`, `at`) (`:289-290`).
- **Container barcode counter:** a `tn_sequence` row with key `lab_transport_container_barcode` and scope `ALL` (Z `TransportContainerEntities.cs:40`).

## Reports and notifications (RDQ-G1…G6, EM-45…52)

| Row | Data |
|---|---|
| G1 | `tn_settings.default_form_language` already exists (O `TenancyEntities.cs:64`); also uses the F13 English-name columns, `lab_report_template.languages` and `lab_report_archive.language` |
| G2 | `lab_report_template` (Z `DictionaryExtraEntities.cs:99-117`): `variant` varchar(16) `'final'`, `version` int 1, `name` varchar(128), `title` varchar(256) null, `header_note` varchar(512) null, `footer_text` text null, `languages` varchar(32) `'uk'`, `note` varchar(512) null, `is_active` bool false; unique (`variant`, `version`) (`:309`) |
| G3 | `lab_report_archive` (Z `ReportArchiveEntity.cs:7-27`): `order_id` → `lab_order`, `version_no` int 1, `kind` varchar(16) `'ISSUED'`, `language` varchar(8), `variant` varchar(16), `amends_version_no` int null, `amend_reason` varchar(512) null, `content_hash` varchar(64), `html` text, `pdf` bytea null, `issued_by_id` null, `duplicates_printed` int; unique (`order_id`, `version_no`) (`:240-241`) |
| G4 | No data needed of its own (uses the A1 and A7 columns; Z `ReportService.cs:186`) |
| G5 | The four `lab_settings` columns listed under Clinic settings; no zip table for it was found |
| G6 | No data needed |
| EM-45 | No table of its own; the zip's work-report service reads the MIS tables `lab_order_item` and `lab_routing_log` (the other worker's rows) plus existing tables. The service's lines 19-277 were not read |
| EM-46 | `lab_report_run` (Z `MisIntegrationEntities.cs:355-366`, written at Z `WorkReportsService.cs:303-308`): `report_type` varchar(32), `params_json` text null, `patient_id` varchar(64) null → `ord_patient`, `run_by` varchar(64) null, `run_at` timestamp, `format` varchar(8) `'json'`, `rows` int; index (`run_at`) (`:356`) |
| EM-47 | No table of its own: reads tests, results and patient, and writes `lab_report_run` (Z `WorkReportsService.cs:545-581`) |
| EM-48 | `lab_report_run` plus `lab_stat_daily` (Z `MisIntegrationEntities.cs:336-353`): `day` timestamp, `analyzer_id` null, `profile_id` null, `test_code` null, `source` varchar(16) `'OTHER'`, `package_code` varchar(64) null, `department_id` varchar(64) null → `tn_division`, `is_cito` bool, `tests` int, `reruns` int, `rejected` int, `tat_p50` double null, `tat_p90` double null; index (`day`) (`:355`). It is filled from the order's package code (Z `WorkReportsService.cs:592`), a MIS-area order column (Z `WorkflowEntities.cs:128`) that our `lab_order` does not have (O `WorkflowEntities.cs:55-118`) |
| EM-49 | New columns on `lab_patient_notification`: `template_code` varchar(32) null; `idempotency_key` varchar(128) null with a unique index (Z `WorkflowEntities.cs:429-431`; `LisDbContext.cs:344`) |
| EM-50 | See below |
| EM-51 | `recipient_type` varchar(16) not null `'PATIENT'`, `recipient_employee_id` varchar(64) null → `org_employee`, `message_text` varchar(1000) null (Z `WorkflowEntities.cs:443-448`) |
| EM-52 | `lab_notify_channel` (Z `NotificationEntities.cs:7-13`): `channel` varchar(16), `is_enabled` bool true; unique (`channel`) (`:343`) |

EM-50 needs:
- **On `lab_patient_notification`:** `attempts` int, `next_attempt_at` null, `last_error` varchar(1024) null, `reason_code` varchar(32) null, `recipient_masked` varchar(128) null, `provider_message_id` varchar(128) null, `locked_by` varchar(96) null, `locked_until` null, `updated_at` null (Z `WorkflowEntities.cs:432-442`); index (`status`, `next_attempt_at`) (`:345`).
- **The `lab_notify_channel` table** (EM-52).
- **A new column `ord_patient.subscribed_to_notifications`** bool not null default false:
  - The zip reads the patient's consent flag from the person record (Z `MisEntities.cs:45`, `NotificationDispatcher.cs:167`).
  - Ours has that column on `cmn_person` (O `MisEntities.cs:25-45`), but `ord_patient` has no link to a person (O `PatientEntities.cs:7-25`).

## Task 1.2: NOT FOUND (search) rows checked against our code

**Present:**
- **FQL-49:** our referral PDF has a QR code and a barcode for each tube (O `ReportService.cs:237-357`; routes `OrdersSamplesController.cs:101-119`). I did not compare it with the zip's QR content or barcode type.

**Partly present:**
- **FQL-48:** we can look up a tube by our own barcode (O `SampleService.cs:53-65`; `OrdersSamplesController.cs:27-29, 161-162`), but not by a roll (external) code: the sample has no such column (O `WorkflowEntities.cs:142-181`).
- **EM-47:** we have patient history and trends (O `PatientSettingsService.cs:64-93`; `ContextDictionariesController.cs:294-301`), but no cumulative report in `AnalyticsService.cs:61-212` or `ReportService.cs`.
- **F12:** our seed loads tests, profiles and normal ranges for the tenant when those tables are empty (O `SeedService.cs:427-484`; `Program.cs:148-158`). It loads no units, conversions, age groups, rejection or cancel reasons, blood-group tests or seed marker. `db/seed/tests.json` has 52 tests, none of them BLOOD_ABO or RH_FACTOR; `reference_layers.json` has 31 layers.

**Confirmed absent** (O paths):

| Row | Evidence |
|---|---|
| I1, I2 | No module or profile fields in `LabSettings` (`Data/Entities/SystemEntities.cs:24-64`) or in the settings request and update (`PatientSettingsService.cs:96-162`). The settings page has no modules section (`Web/src/pages/admin/LabSettings.vue:1-219`). The menu filters by rights only (`menuDrawer.vue:135`). No route guard (`laboratoryRoutes.js:1-60`). The only global filter is `ApiAuthorizationFilter` (`Program.cs:45`) |
| I5 | Result intake has no date window (`ConnectorService.cs:337-390`), and there is no such setting |
| I6 | The connector config sends no keep-full-barcode option (`ConnectorService.cs:235-260`); results match on an exact barcode (`:367`) |
| F1, F2, F3, F5, F6 | Not in the dictionary list (`DictionaryService.cs:16`) or the registered tables (`LisDbContext.cs:85-97`). Units are free text (`dictionarySchemas.js:64`). Test search covers code, name, short name, LOINC and category only (`DictionaryService.cs:46`). Sample reject takes free text (`SampleService.cs:145-174`) |
| F13 | No English name on tests or profiles (`DictionaryEntities.cs:66-136`, `dictionarySchemas.js:57-82`); the report prints the Ukrainian name (`ReportService.cs:146`) |
| A4 | No calculation or formula-check route (`WorklistQcController.cs:11-126`); test create checks only the biomaterial (`DictionaryService.cs:101-112`) |
| B1, B2, B4 | No calibration route (`WorklistQcController.cs:130-196`), no calibration code in `QcService.cs:1-302`, no calibration table (`LisDbContext.cs:112-116`); the only QC page is `quality-control` (`laboratoryRoutes.js:36`) |
| C2, C3 | Only panic calls and the pending list exist (`WorklistService.cs:134-191`); the only background service is retention cleanup (`Program.cs:130-131`); no alert table |
| C4 | Phone is only checked for being non-empty (`WorklistService.cs:146`) |
| E1, E2, E3, E5 | No SOP, competency, consent or merge table (`LisDbContext.cs:57-166`) |
| E1…E5 | Patient code has search, create/update/delete, history and trend only (`PatientSettingsService.cs:11-94`; routes `ContextDictionariesController.cs:271-302`); no quality page (`laboratoryRoutes.js`) |
| H1, H2 | The biobank has place, remove, update, delete, search and expired only (`BiobankReagentService.cs:49-216`; routes `MiscControllers.cs:16-34`) |
| H3 | Lot write-off only decreases the count (`BiobankReagentService.cs:272-283`); no consumption records, and the result has no lot (`WorkflowEntities.cs:214-256`) |
| FQL-47 | No roll-barcode column (`WorkflowEntities.cs:142-181`), and no bind route (`OrdersSamplesController.cs:152-228`) |
| FQL-60…65 | No container tables (`LisDbContext.cs:118-123`); logistics covers manifests only (`LogisticsService.cs:1-225`; `OrdersSamplesController.cs:236-270`); only the logistics page exists (`laboratoryRoutes.js:31`) |
| G3 | Reports are generated each time with no stored copy (`ReportService.cs:111-197`); no archive table |
| G5 | Not in `ReportService.cs`, `SectionJournalService.cs` or `AnalyticsService.cs`; no blood-group settings |
| G6 | The section journal returns data only (`SectionJournalService.cs:213-236`; `OrdersSamplesController.cs:296-298`); spreadsheet export covers orders, TAT, volume and QC only (`AnalyticsService.cs:128-212`) |
| EM-48 | No report-run or daily-statistics table; analytics are computed on request (`AnalyticsService.cs:34-126`) |
| EM-51 | The notification has no recipient type (`WorkflowEntities.cs:327-338`); notifications are created only for the patient (`OrderService.cs:419-424`, `ProgressiveReleaseService.cs:39-51`) |

The four rows found present or partly present (FQL-49, FQL-48, EM-47, F12) are recorded only; dropping any of them from scope is your step when you write `data-map.md`.

# Part B

**Paths and notation.** `Z` = `/private/tmp/claude-501/-Users-artemchervonenko-Documents-work-medlink/cb1cd576-887e-4df8-97bf-892d3373fe2e/scratchpad/fc/zip/src/MedLink.LIS.Api`, `O` = `/Users/artemchervonenko/Documents/work/medlink/laboratory/src/MedLink.LIS.Api`. Column types:
- `sN` = string, MaxLength N; `text` = string with no MaxLength.
- `ts` = DateTime, stored through the UTC converter (O Data/LisDbContext.cs:318-319).
- `dec` = NUMERIC(18,2) (O LisDbContext.cs:320).
- `!` = NOT NULL, `?` = NULL.
- Every new table also has `id s64!` as its key (O Data/Entities/Base.cs:25-28), the audit columns created_on, created_by, modified_on, modified_by, record_state (Base.cs:14-22), and `tenant_id uuid!`.

## Tenant pattern used

Existing table **lab_payer**:
- `LabPayer : TenantEntity` (O Data/Entities/BillingEntities.cs:85-86); TenantEntity is at Base.cs:41-44.
- tenant_id is stored as uuid (O LisDbContext.cs:405-421, especially :411).
- Global tenant filter (:289-293, :338-339).
- Every configured index gets tenant_id in front (:431-447), except single-column lookups listed in CrossTenantLookupIndexes (:32-37).
- tenant_id is filled in on save (:506-517), and foreign keys are checked to be in the same tenant (:468-496).
- Row-level security on every lab table is stated in design.md (Context paragraph). The policy is created through `EnableRls` (O Data/MigrationHelpers.cs:47-56), which I read as code only.

## Replacements (each with our file:line)

| Zip reference | Ours | Evidence |
|---|---|---|
| org_organization | tenant_id | zip LabOrder.OrganizationId (Z WorkflowEntities.cs:109-110) and EheIncomingMedicalReferral.OrganizationId (Z MisEntities.cs:173) → `LabOrder : TenantEntity` (O WorkflowEntities.cs:56), referral TenantId (O MisEntities.cs:128) |
| org_department | tn_division | `TnDivision` (O TenancyEntities.cs:27-41); same pattern as LabPerformer→TnDivision (O LisDbContext.cs:273); zip LabAnalyzer.DepartmentId is already TnDivision in ours (O ConnectorEntities.cs:39,64); applies to new lab_cash_register.department_id (Z FinanceEntities.cs:88) |
| mis_patient_card | ord_patient | `OrdPatient` (O PatientEntities.cs:6-25); order FK already OrdPatient (O WorkflowEntities.cs:107); referral (O MisEntities.cs:157); applies to new lab_preauth.patient_id (Z FinanceEntities.cs:30) and lab_queue_ticket.patient_id (Z QueueEntities.cs:70) |
| mis_patient_insurance | ord_patient_insurance | `OrdPatientInsurance` (O BillingEntities.cs:139-153), table in context (O LisDbContext.cs:158); applies to lab_preauth.patient_insurance_id (Z FinanceEntities.cs:31) |
| lab_counter | tn_sequence | zip NextCounterAsync writes lab_counter (Z Services/NumeratorService.cs:81-89); ours NextCounterAsync uses tn_sequence (O Services/NumeratorService.cs:48,52-57). Used for PA-/SH-/FX- (Z Finance/FinancePreauthService.cs:107; FinanceCashService.cs:136,326), the queue sequence (Z ElectronicQueueService.cs:195), PATH_BARCODE and PATH_CASE/CYTO_CASE (Z PathologyService.cs:470,554). No new table |
| lab_department_settings | tn_settings | None of the zip entity files I read for these areas has a field that points to it; it is reached only through OrgDepartment.LabSettings (Z MisEntities.cs:82; class at Z LabOrgSettingsEntities.cs:23-34) |
| zip lab_settings columns | new columns on our lab_settings | ours `LabSettings : TenantEntity` (O SystemEntities.cs:24-64) |

`lab_ehealth_specimen.patient_id` is the patient's eHealth id (Z EhealthOutboxEntities.cs:81-82), not ord_patient.

## MIS integration (EM-32…43)

New tables (zip: Z MisIntegrationEntities.cs; index lines from Z Data/LisDbContext.cs):

| Class / table | Columns | Keys, indexes, relations |
|---|---|---|
| LabEhealthIntervention / lab_ehealth_intervention (:117-130) | code s64!, code_system s128!, name s512!, category s64!, service_group s32?, is_active bool!, source_version s32?, synced_on ts? | unique (tenant_id, code) (:327) |
| LabInterventionMap / lab_intervention_map (:132-151) | intervention_id s64!, profile_id s64?, indicator_selection_mode s16!, min_selected int!, readiness s16!, is_pathology bool!, is_active bool!, note s512? | FK → intervention, → lab_test_profile (O DictionaryEntities.cs:116); index intervention_id (:328) |
| LabInterventionMapTest / lab_intervention_map_test (:153-165) | map_id s64!, test_id s64!, is_default, is_required bool!, display_order int! | FK map cascade (:330); FK → lab_test_definition (O DictionaryEntities.cs:66); unique (map_id, test_id) (:329) |
| LabAnalyzerService / lab_analyzer_service (:167-182) | analyzer_id s64!, profile_id s64!, is_enabled bool!, priority int!, avg_tat_minutes int!, biomaterial_type_id int?, note s512? | FK → lab_analyzer (O ConnectorEntities.cs:32), → lab_test_profile; unique (analyzer_id, profile_id) (:331) |
| LabOrderItem / lab_order_item (:184-210) | order_id s64!, intervention_id s64?, intervention_code s64?, intervention_name s512?, profile_id s64?, selection_source s32!, selection_mode s16!, status s16!, ehealth_service_request_id s64?, package_item_no int?, is_cito bool!, comment s1024?, display_order int! | FK order cascade (:332); index order_id (:334) |
| LabOrderItemIndicator / lab_order_item_indicator (:212-228) | item_id s64!, test_id s64!, test_code s64!, is_required, is_selected, is_auto_added bool!, selected_by s32?, selected_on ts?, order_test_id s64? | FK item cascade (:333); index item_id (:335) |
| LabRoutingLog / lab_routing_log (:230-249) | order_test_id s64!, order_id s64?, test_code s64?, event s16!, candidates_json text?, from_analyzer_id s64?, analyzer_id s64?, rule s64?, routed_by s16!, reason s512?, actor_id s64?, at ts! | indexes order_test_id (:339), at (:340) |
| LabMisEventLog / lab_mis_event_log (:251-271) | order_id s64?, mis_referral_id s64?, event s64!, payload text?, status s16!, attempts int!, last_error s1024?, at ts!, next_attempt_at ts?, delivered_at ts?, http_status int?, locked_by s96?, locked_until ts?, updated_at ts? | indexes (order_id, at) (:341), (status, next_attempt_at) (:342) |
| LabServicePackage / lab_service_package (:273-288) | code s64!, name s256!, context s16!, purpose s256?, is_cito bool!, items_json text!, source_version s32?, synced_on ts?, is_active bool! | unique code (:346) |

New columns on existing tables:
- **lab_order** (O WorkflowEntities.cs:55-118), from Z WorkflowEntities.cs:114-134: referral_context s16?, mis_referral_id s64? (index :336), mis_referral_number s64?, mis_hospitalization_id s64?, requesting_department_name s256?, ward/room/bed s32?, planned_collection_at ts?, package_code s64?, package_name s256?, package_changed_by_doctor bool!, distribution_status s16! ("NONE"), distributed_by_id s64?, distributed_at ts?.
- **lab_order_test** (O :183-212), from Z :228-237: order_item_id s64?, routing_status s16?, routed_by s8?, enqueued_on ts?, distributed_by_id s64?, distributed_at ts?; index (assigned_analyzer_id, status) (:338).
- **lab_analyzer** (O ConnectorEntities.cs:32-66), from Z ConnectorEntities.cs:61-70: kind s16!, service_status s16!, location s256?, avg_tat_minutes int!, offline_since ts?.
- **lab_analyzer_parameter_map**, from Z :87-90: is_enabled bool!, priority int?.
- **lab_settings**, from Z SystemEntities.cs:55-65: routing_strategy s24!, reroute_on_offline_minutes int!, auto_reroute_offline bool!, require_distribution_confirmation bool!, distribution_target_minutes int!, intervention_categories s256!, intervention_sync_cron s64!.

| Row | Data |
|---|---|
| EM-32 | lab_ehealth_intervention; lab_settings.intervention_categories, intervention_sync_cron |
| EM-33 | lab_intervention_map, lab_intervention_map_test |
| EM-34 | lab_analyzer_service; lab_analyzer new columns; parameter_map is_enabled, priority |
| EM-35 | the EM-33/34 tables; CSV import/export: no data needed |
| EM-36 | lab_service_package; the catalog version is computed as a hash and not stored (Z MisCatalogService.cs:503-505) |
| EM-37 | lab_order MIS columns, lab_order_item, lab_order_item_indicator, lab_order_test.order_item_id |
| EM-38 | lab_order_item.status, indicator is_selected / selected_by / selected_on |
| EM-39 | lab_order distribution_* columns; lab_order_test distributed_*, routing_status; lab_settings require_distribution_confirmation, distribution_target_minutes |
| EM-40 | lab_routing_log; lab_order_test routing_status, routed_by, enqueued_on; lab_settings.routing_strategy |
| EM-41 | lab_routing_log reason, from_analyzer_id; lab_analyzer.offline_since; lab_settings reroute_on_offline_minutes, auto_reroute_offline |
| EM-42 | lab_order_test.enqueued_on + index (assigned_analyzer_id, status); lab_routing_log |
| EM-43 | lab_mis_event_log |

EM-45 is under MIS in tasks.md 8.1 and under Reports in design.md; I left it to the Reports worker.

## eHealth (EM-1…5, 7…31, 53…55)

| Class / table | Columns | Keys, indexes, relations |
|---|---|---|
| LabEhealthSubmission / lab_ehealth_submission (Z MisIntegrationEntities.cs:310-334) | order_id s64!, diagnostic_report_id s64?, status s32!, kind s16!, package_json text?, package_hash s128?, signed_data text?, signed_by s64?, signed_by_name s256?, signed_on ts?, cert_serial s64?, job_id s64?, ehealth_report_id s64?, attempts int!, last_error s1024?, next_attempt_at ts?, completed_at ts? | FK → lab_order; index (order_id, status) (:348) |
| EheOutbox / ehe_outbox (Z EhealthOutboxEntities.cs:36-60) | kind s16!, entity_id s64!, order_id s64?, idempotency_key s200!, payload text!, status s16!, attempts int!, poll_attempts int!, next_attempt_at ts?, last_error s1024?, error_code s32?, job_id s128?, locked_by s64?, locked_until ts?, done_at ts?, updated_at ts! | unique idempotency_key (:349), which becomes (tenant_id, key) through O :431-447, as tasks.md 9.1 asks; (status, next_attempt_at) (:350); order_id (:351) |
| LabEhealthSpecimen / lab_ehealth_specimen (:76-94) | sample_id s64! (→ lab_order_sample), order_id s64!, patient_id s64! (eHealth patient id), ehealth_id s64!, status s32!, package_json text?, package_hash s128?, signed_data text?, signed_by s64?, signed_on ts?, job_id s64?, last_error s1024?, registered_at ts? | index sample_id (:352); unique ehealth_id (:353) |
| LabEhealthSignSession / lab_ehealth_sign_session (:110-130) | key_source s16!, signer s16!, employee_id s64!, order_ids_json text!, provider_session_id s128?, state s16!, user_action_json text?, expires_at ts?, result_json text?, error s1024?, completed_at ts? | index (employee_id, state) (:354) |
| LabConclusionTemplate / lab_conclusion_template (Z ConclusionEntities.cs:15-28) | code s32!, name s256!, text s4000!, profile_id s64?, service_catalog_service_id s64? (→ ehe_service_catalog_service, O MisEntities.cs:82), is_active bool! | index code (:310) |
| LabReportConclusion / lab_report_conclusion (:30-46) | order_id s64!, source s16!, text s4000?, template_id s64?, indicator_codes s1024?, performer_employee_id s64?, interpreter_employee_id s64? (→ org_employee, O MisEntities.cs:55) | unique order_id (:311); FK order cascade (:312) |

The zip's own lab_ehealth_session (Z MisIntegrationEntities.cs:290-308) says on :296 that the table is no longer used, and session state comes from the proxy (Z Ehealth/EhealthSignService.cs:103-110). I have not mapped it.

New columns on existing tables:
- **ehe_incoming_medical_referral** (O MisEntities.cs:120-161), from Z MisEntities.cs:201-214: ehealth_patient_id s64?, ehealth_program_id s64?, ehealth_status s32?, used_in_ehealth bool!, last_synced_at ts?, quantity_issued dec?, quantity_remaining dec?.
- **lab_order**: ehealth_status s32! ("NOT_SENT", Z WorkflowEntities.cs:135-136), published_at ts?, publish_pending bool! (:78-81).
- **lab_settings** (Z SystemEntities.cs): ehealth_session_ttl_minutes, ehealth_session_idle_minutes int! (:67-68; their use was not checked), ehealth_submit_inpatient bool! (:69), progressive_release bool! (:131), conclusion_templates_enabled bool! (:134), result_publish_on s16! (:137).

| Row | Data |
|---|---|
| EM-1, 2, 3, 4 | no data needed: options, records and exceptions only; the zip context has no table for them (Z LisDbContext.cs:19-204) |
| EM-5 | no data needed (existing lab_ehealth_exchange_log, O EhealthEntities.cs:7-19) |
| EM-7 | no data needed beyond job_id on submission / outbox / specimen |
| EM-8 | no data needed: proxy session (Z EhealthSignService.cs:103-110); login and logout write only audit and the exchange log (:179-181, :196-197) |
| EM-9, 10, 27 | no table in Z LisDbContext.cs:19-204; zip service code not read |
| EM-11 | ehe_incoming_medical_referral new columns |
| EM-12 | quantity_remaining; the other checks use the eHealth response (Z MisEntities.cs:213) |
| EM-13 | used_in_ehealth, ehealth_program_id |
| EM-14 | quantity_issued, quantity_remaining |
| EM-15 | no data needed |
| EM-16 | no data needed (lab_order.referrer_doctor_name exists, O WorkflowEntities.cs:88) |
| EM-17 | submission package_json, package_hash |
| EM-18 | submission signed_data, signed_by*, cert_serial; the expected DRFO is the employee's person IPN (Z EhealthSignService.cs:115-116) → ours cmn_person.ipn (O MisEntities.cs:37) through org_employee.person_id (:62); no new column |
| EM-19 | lab_ehealth_sign_session |
| EM-20 | lab_ehealth_submission + lab_ehealth_sign_session |
| EM-21 | ehe_outbox |
| EM-22 | ehe_outbox (COMPLETE_SR); existing referral completion columns (O MisEntities.cs:149-155) |
| EM-23 | submission kind ANNUL; outbox CANCEL_DR; lab_order.ehealth_status |
| EM-24 | lab_order.ehealth_status; submission; outbox |
| EM-25 | submission, sign session, lab_settings.ehealth_submit_inpatient |
| EM-26 | lab_ehealth_specimen |
| EM-28 | lab_order published_at, publish_pending; lab_settings.result_publish_on |
| EM-29 | no data needed: in-memory classes (Z EhealthMockHandler.cs:27-97, declarations only); no table in Z LisDbContext.cs |
| EM-30 | lab_conclusion_template |
| EM-31 | lab_report_conclusion; lab_settings.conclusion_templates_enabled |
| EM-53 | lab_settings.result_publish_on; lab_order published_at, publish_pending |
| EM-54 | lab_order.published_at (the notification columns belong to the Reports area) |
| EM-55 | lab_settings.progressive_release |

## Finance (FQL-1…27, 31…35, 37)

Zip source: Z FinanceEntities.cs; index lines from Z LisDbContext.cs.

| Class / table | Columns | Keys, indexes, relations |
|---|---|---|
| LabPreauth / lab_preauth (:24-51) | number s32!, payer_id s64!, patient_id s64! (→ ord_patient), patient_insurance_id s64? (→ ord_patient_insurance), order_id s64?, status s16!, authorization_number s64?, requested_amount dec!, approved_amount dec!, requested_at ts!, requested_by_id s64?, decided_at ts?, decided_by_id s64?, valid_to ts?, reject_reason s512?, note s512? | unique number (:216); (payer_id, status) (:217); items cascade (:218) |
| LabPreauthItem / lab_preauth_item (:53-65) | preauth_id s64!, test_id s64!, code s64!, name s256!, amount dec!, is_approved bool! | |
| LabCashRegister / lab_cash_register (:76-90) | code s32!, name s128!, fiscal_mode s8!, fiscal_number s32?, adapter_code s32!, department_id s64? (→ tn_division), is_active bool! | unique code (:219) |
| LabCashShift / lab_cash_shift (:97-119) | register_id s64!, number s32!, status s8!, opened_at ts!, opened_by_id s64?, opening_cash dec!, closed_at ts?, closed_by_id s64?, closing_cash_actual dec?, z_report_number int?, z_report_json text?, note s512? | (register_id, status) (:220); unique number (:221) |
| LabFiscalReceipt / lab_fiscal_receipt (:126-145) | payment_id s64! (→ lab_payment), register_id s64!, shift_id s64!, kind s8!, amount dec!, method s16!, status s16!, fiscal_number s64?, fiscal_at ts?, adapter_code s32!, error_text s512?, request_json text? | payment_id (:222); (shift_id, status) (:223) |
| LabFinanceExport / lab_finance_export (:152-171) | number s32!, period_from ts!, period_to ts!, status s16!, charges_count int!, payments_count int!, charges_amount dec!, payments_amount dec!, payload_json text!, sent_at ts?, confirmed_at ts?, external_ref s128?, note s512? | unique number (:224) |
| LabPerformerInvoice / lab_performer_invoice (:178-207) | performer_id s64! (→ lab_performer, O SendOutEntities.cs:29), number s64!, invoice_date ts!, period_from ts?, period_to ts?, amount dec!, status s16!, expected_amount dec!, difference dec!, reconciled_at ts?, reconciled_by_id s64?, resolve_reason s512?, paid_amount dec!, paid_at ts?, payment_ref s128?, note s512? | (performer_id, number) (:225); lines cascade (:226) |
| LabPerformerInvoiceLine / lab_performer_invoice_line (:214-230) | invoice_id s64!, send_out_item_id s64? (→ lab_send_out_item, O SendOutEntities.cs:121), external_order_number s64?, external_code s64?, description s256?, amount dec!, expected_amount dec!, match_status s16! | |
| LabPerformerEvaluation / lab_performer_evaluation (:238-259) | performer_id s64!, year int!, tat_score / quality_score / service_score / price_score int!, total_score dec!, decision s16!, metrics_json text!, evaluated_by_id s64?, evaluated_at ts!, next_review_at ts?, note s1024? | unique (performer_id, year) (:227) |

New columns: **lab_payment** (O BillingEntities.cs:181-195) gets shift_id s64?, register_id s64?, export_batch_id s64? (Z BillingEntities.cs:179-183). **lab_order_charge** (O :155-179) gets export_batch_id s64? (Z :160-161).

Price package fields: zip LabPricePackage (Z BillingEntities.cs:63-82) and ours (O BillingEntities.cs:63-82) have the same columns, so there are **no new package fields**, although design.md's table mentions "price package fields". module_finance (Z SystemEntities.cs:112) belongs to the clinic-settings rows.

| Row | Data |
|---|---|
| FQL-1, 2 | lab_preauth, lab_preauth_item |
| FQL-3 | lab_preauth.order_id; existing lab_order payer_id / authorization_number (O WorkflowEntities.cs:93-99) |
| FQL-4 | no data needed (UI) |
| FQL-5 | lab_cash_register |
| FQL-6 | lab_cash_shift |
| FQL-7 | lab_payment shift_id, register_id; lab_fiscal_receipt |
| FQL-8 | lab_fiscal_receipt |
| FQL-9 | lab_finance_export; export_batch_id on lab_payment and lab_order_charge |
| FQL-10 | no data needed (UI) |
| FQL-11, 12, 13 | no data needed: the zip says the finance reports have no tables of their own (Z FinanceEntities.cs:7) |
| FQL-14 | lab_performer_invoice, lab_performer_invoice_line |
| FQL-15 | line match_status, send_out_item_id; invoice expected_amount, difference |
| FQL-16 | invoice resolve_reason, paid_*, status |
| FQL-17, 18 | no data needed: no table in Z FinanceEntities.cs or Z LisDbContext.cs:189-198 |
| FQL-19 | lab_performer_evaluation |
| FQL-20, 21 | no data needed (is_active and record_state exist: O BillingEntities.cs:116, :45; Base.cs:21) |
| FQL-22 | no data needed (package table is the same in both trees, as above) |
| FQL-23, 24 | no data needed |
| FQL-25 | no data needed (org_organization_service.price exists, O MisEntities.cs:104) |
| FQL-26, 27, 31, 33, 34, 35, 37 | no data needed (UI or code only) |
| FQL-32 | no data needed (lab_payer exists, O BillingEntities.cs:85-119) |

## Queue and portals (FQL-38…46)

| Class / table | Columns | Keys, indexes, relations |
|---|---|---|
| LabQueueService / lab_queue_service (Z QueueEntities.cs:8-21) | code s8!, name s128!, kind s16!, sla_minutes int!, sort_order int!, is_active bool! | unique code (Z LisDbContext.cs:230) |
| LabQueueRoom / lab_queue_room (:23-33) | code s16!, name s128!, service_codes s256!, is_active bool! | unique code (:231) |
| LabQueueTicket / lab_queue_ticket (:35-76) | service_id s64!, service_code s8!, queue_day s10!, seq int!, number s16!, priority s16!, status s16!, source s8!, issued_at ts!, appointment_at ts?, check_in_code s16?, waiting_since ts?, called_at ts?, call_count int!, room_id s64?, room_name s128?, serving_at ts?, done_at ts?, no_show_at ts?, order_id s64?, patient_id s64? (→ ord_patient), issued_by_id s64?, called_by_id s64?, access_code s32!, note s256? | unique (queue_day, service_code, seq) (:232); (queue_day, status) (:233); access_code (:234) |
| LabPartnerAccess / lab_partner_access (Z PartnerAccessEntities.cs:12-31) | kind s16!, subject_id s64! (org_employee.id or lab_payer.id, :10, :17-18), subject_name s256!, issued_to s256?, key_hash s64!, key_hint s8!, expires_at ts!, revoked_at ts?, revoked_by_id s64?, last_used_at ts?, issued_by_id s64? | unique key_hash (:235); (kind, subject_id) (:236) |

Two facts that need a decision later:
- **Day boundary:** queue_day is the day by Kyiv time (Z QueueEntities.cs:44); our tenant has a time_zone column (O TenancyEntities.cs:23).
- **Public key lookups:** key_hash and access_code are found from public requests. In the zip their indexes are global. Ours would put tenant_id in front of them (O LisDbContext.cs:431-447) unless they are added to CrossTenantLookupIndexes (:32-37), the way connector api_key_hash is (:34, with DbContextExtensions.cs:20-21). The files I read do not settle which to use.

| Row | Data |
|---|---|
| FQL-38 | lab_partner_access |
| FQL-39 | lab_partner_access.last_used_at |
| FQL-40, 41 | no new data (lab_order.doctor_id, payer_id exist, O WorkflowEntities.cs:60, :93) |
| FQL-42 | lab_queue_service, lab_queue_room |
| FQL-43, 44, 45 | lab_queue_ticket |
| FQL-46 | no data needed beyond lab_queue_service.sla_minutes |

The module switches for queue, doctor portal and clinic portal (Z SystemEntities.cs:105-110) belong to the clinic-settings rows.

## Pathology and cytology (PAT-3…50)

Zip source: Z PathologyEntities.cs, plus two tables from Z DictionaryExtraEntities.cs; index lines from Z LisDbContext.cs.

| Class / table | Columns | Keys, indexes, relations |
|---|---|---|
| LabPathReferral / lab_path_referral (:221-285) | order_id s64!, form014_json text?, biopsy_kind s16!, primary_case_no s64?, clinical_data text?, clinical_dx_icd10 s256?, referring_doctor s256?, referring_department s256?, medical_card_no s64?, operation_text s1024?, marking_text s1024?, external_institution s256?, external_number s64?, external_date ts?, external_slides int!, external_blocks int!, template_name s128?, intake_status s16!, stage s16!, accepted_at ts?, accepted_by_id s64?, reject_reason s256?, reject_comment s1024?, macro text?, gross_finished_at ts?, gross_by_id s64?, pathologist_id s64?, pathologist_name s256?, assistant_id s64?, assistant_name s256?, price dec!, cito_notified_at ts?, cycle_day int?, last_menstrual_date ts?, menopause_state s16?, result_email s256?, cyto_material s16?, prepared_at ts?, screen_assessment s16?, screen_note s512?, screener_id s64?, screener_name s256?, screened_at ts?, double_sign_reason s32?, cito_discrepancy s16?, cito_discrepancy_note s512? | unique order_id, FK lab_order cascade (:357-358); intake_status (:359); pathologist / assistant → org_employee (O MisEntities.cs:55) |
| LabPathObject / lab_path_object (:287-312) | order_id s64!, letter s4!, mark s32!, description s512?, localization s256?, fragments int!, fixative s64?, taken_at ts?, fixation_start_at ts?, barcode s32!, is_labeled, is_external, accepted bool!, reject_reason s256?, display_order int!, remainder_state s16!, remainder_note s256? | order_id (:360); barcode (:361); blocks cascade (:362) |
| LabPathBlock / lab_path_block (:314-333) | object_id s64!, order_id s64!, code s16!, pieces int!, is_external bool!, barcode s32!, storage_location s128?, room_id s64? (→ lab_path_storage_room), status s16!, stage s16?, track s16! | order_id, barcode (:363-364); slides cascade (:365) |
| LabPathSlide / lab_path_slide (:335-371) | block_id s64!, order_id s64!, code s24!, stain_method s128!, is_ihc bool!, marker s32?, antibody_lot s64?, is_external bool!, status s16!, barcode s32!, wsi_url s512?, wsi_format s16?, wsi_scanner s128?, wsi_magnification int?, wsi_scanned_at ts?, wsi_attached_at ts?, wsi_attached_by_id s64?, wsi_note s256?, control_result s8?, control_at ts?, ordered_from s8?, covered_at ts?, disposed_at ts?, dispose_reason s256?, replaces_slide_id s64? | order_id, barcode (:366-367) |
| LabPathStageLog / lab_path_stage_log (:373-386) | order_id s64!, block_id s64?, slide_id s64?, stage s16!, performed_by s64?, performed_by_name s256?, performed_at ts!, device s128?, comment s512? | (order_id, performed_at) (:368) |
| LabPathReport / lab_path_report (:388-430) | order_id s64!, version int!, kind s16!, addendum_type s16?, macro, micro, conclusion_text text?, icd10 s16?, icdo_topo s16?, icdo_morph s16?, grade s8?, pt s16?, pn s16?, ln_total int?, ln_positive int?, margin s64?, lvi bool?, pni bool?, changes_diagnosis bool!, reason s1024?, adequacy s16?, cyto_category s16?, recommendation s1024?, consultant_name s256?, is_preliminary_sent bool!, signed_by s64?, signed_by_name s256?, signed_at ts?, signature_ref s128?, first_signed_by s64?, first_signed_by_name s256?, first_signed_at ts?, first_signature_ref s128? | (order_id, version) (:369); ihc cascade (:370) |
| LabPathIhcResult / lab_path_ihc_result (:432-442) | report_id s64!, slide_id s64?, marker s32!, result_text s256?, score s32?, unit s16? | |
| LabPathCitoNotice / lab_path_cito_notice (:444-455) | order_id s64!, text text!, notified_person s256!, method s32!, read_back bool!, minutes_from_receipt int!, notified_by_id s64? | order_id (:371) |
| LabPathIssue / lab_path_issue (:457-473) | block_id s64!, order_id s64!, recipient s256!, document s128?, purpose s128!, issued_at ts!, due_back ts?, returned_at ts?, issued_by_id s64?, scope s16!, recipient_unit s256? | (block_id, returned_at) (:372) |
| LabPathDispatch / lab_path_dispatch (:475-487) | order_id s64!, report_id s64!, channel s16!, address s256!, status s16!, error s512?, requested_by_id s64? | |
| LabPathSendOut / lab_path_sendout (:489-511) | order_id s64!, block_id s64!, performer_id s64! (→ lab_performer), purpose s256!, status s16!, sent_at ts!, sent_by_id s64?, due_at ts?, external_number s64?, returned_at ts?, result_text text?, addendum_version int?, note s512? | (block_id, status) (:373); order_id (:374) |
| LabPathDevice / lab_path_device (:513-522) | code s32!, name s128!, kind s16!, is_active bool! | unique code (:375) |
| LabPathStorageRoom / lab_path_storage_room (:524-531) | code s32!, name s128!, is_active bool! | |
| LabPathTemplate / lab_path_template (:535-543) | name s128!, macro text?, micro text?, is_active bool! | |
| LabIcdo / dct_icdo (:545-554) | axis s8!, code s16!, name s256!, version s16! | unique (axis, code) (:376) |
| LabStainMethod / lab_stain_method (:556-565) | code s32!, name s128!, is_ihc bool!, price dec!, is_active bool! | unique code (:377) |
| LabIhcReflexRule / lab_ihc_reflex_rule (:567-577) | topo_from s8!, topo_to s8!, morph_codes s128!, panel s256!, why s512?, is_active bool! | |
| LabPathMaterialType / lab_path_material_type (:579-589) | code s16!, name s128!, sla_days int!, service_group s32?, base_price dec!, is_active bool! | unique code (:378) |
| LabFixative / lab_fixative (:591-599) | name s64!, min_hours int!, max_hours int!, is_active bool! | |
| LabPathRejectReason / lab_path_reject_reason (:601-608) | code s32!, name s256!, is_active bool! | |
| LabPathCytoItem / lab_path_cyto_item (Z DictionaryExtraEntities.cs:69-85) | kind s16!, code s32!, name s256!, is_high, is_normal bool!, materials s256?, sort_order int!, is_active bool! | unique (kind, code) (:307) |
| LabPathPrice / lab_path_price (:87-97) | code s32!, name s128!, amount dec!, is_active bool! | unique code (:308) |

New columns:
- **lab_order**, from Z WorkflowEntities.cs:137-145: lab_department s16? (index :337), pathology_kind s16?, mis_operation_id s64?, case_no s32?, sla_due_at ts?.
- **lab_settings**, from Z SystemEntities.cs: path_double_sign_types s128? (:104), pathology_cito_target_minutes int!, pathology_fixation_min_hours int!, pathology_fixation_max_hours int!, pathology_mirror_to_simplex_cabinet bool! (:152-155). module_pathology_ext (:102) belongs to the clinic-settings rows.

| Row | Data |
|---|---|
| PAT-3 | lab_path_referral, lab_path_object; lab_order lab_department, pathology_kind, mis_operation_id |
| PAT-4 | referral.intake_status; object taken_at, fixation_start_at, fixative, is_labeled; lab_fixative; lab_settings fixation hours |
| PAT-5 | referral accepted_*, external_*; object.accepted; lab_order case_no, sla_due_at (number from tn_sequence); lab_path_material_type; lab_path_price; working days need the dictionaries-area lab_work_calendar |
| PAT-6 | referral reject_reason, reject_comment; lab_path_reject_reason; lab_mis_event_log (MIS) |
| PAT-7 | lab_mis_event_log (MIS) |
| PAT-8 | no new data beyond referral.stage, case_no, sla_due_at and barcodes |
| PAT-9 | no data needed |
| PAT-10 | no new data beyond stage log and MIS event log |
| PAT-11 | referral macro, gross_*, pathologist_*, assistant_*, price; lab_path_template; object.remainder_*; block (track); slide; lab_path_price |
| PAT-12 | lab_path_stage_log; block stage, track; referral.stage; lab_path_device |
| PAT-13 | slide.covered_at |
| PAT-14 | slide is_ihc, marker, antibody_lot, ordered_from, status; lab_stain_method; lab_path_price |
| PAT-15 | slide.status |
| PAT-16 | lab_path_report structured columns; lab_path_ihc_result; dct_icdo |
| PAT-17 | no data needed |
| PAT-18 | lab_path_template |
| PAT-19 | lab_ihc_reflex_rule; dct_icdo |
| PAT-20 | report kind PRELIMINARY, is_preliminary_sent; lab_mis_event_log |
| PAT-21 | report signed_* columns, signature_ref |
| PAT-22 | report first_signed_*; referral.double_sign_reason; lab_settings.path_double_sign_types |
| PAT-23 | block storage_location, room_id, status |
| PAT-24 | lab_path_cyto_item.is_high; referral.clinical_dx_icd10; lab_mis_event_log |
| PAT-25 | report kind / addendum_type / version / changes_diagnosis / reason / consultant_name |
| PAT-26 | lab_path_cito_notice; referral.cito_notified_at; lab_settings.pathology_cito_target_minutes |
| PAT-27 | lab_path_issue; lab_path_storage_room |
| PAT-28 | slide disposed_at, dispose_reason, replaces_slide_id |
| PAT-29 | lab_path_dispatch; referral.result_email |
| PAT-30 | lab_stain_method |
| PAT-31 | referral cyto_material, prepared_at; slide; lab_path_price |
| PAT-32 | referral screen_* columns |
| PAT-33 | no data needed (no analytics table in Z LisDbContext.cs:149-169) |
| PAT-34 | lab_path_cyto_item |
| PAT-35 | the pathology dictionaries above + dct_icdo; the ICD-10 starter list is a static code list (Z Entities/PathIcd10Starter.cs:5-25), so no table |
| PAT-36 | lab_path_price |
| PAT-37 | referral.form014_json + referral and object columns |
| PAT-38 | no data needed (org_employee, O MisEntities.cs:55-80) |
| PAT-39 | no data needed: a code constant (Z SampleProcessingService.cs:147-154) |
| PAT-40 | lab_settings.module_pathology_ext (clinic-settings column) |
| PAT-41 | slide wsi_* columns |
| PAT-42 | slide control_result, control_at |
| PAT-43 | referral cito_discrepancy, cito_discrepancy_note |
| PAT-44 | lab_path_device; stage_log.device |
| PAT-45 | lab_path_stage_log |
| PAT-46 | lab_path_sendout |
| PAT-47 | no data needed (as PAT-33) |
| PAT-48 | lab_settings pathology_* columns |
| PAT-49 | no data needed |
| PAT-50 | no data needed (lab_audit_log, O SystemEntities.cs:7-22) |

## Guide (RDQ-M1): `guide` schema

Zip: `.../fc/zip/src/MedLink.Guide/Entities.cs` and `GuideDbContext.cs`. The schema is set at :46-47, tables are named gd_* (:49-60), *Id columns are uuid (:105-109), JSON columns are jsonb (:89-94), timestamps are timestamp without time zone (:111-115). Audited tables carry id, created_on, created_by, modified_on, modified_by, record_state (Entities.cs:19-27).

| Table | Columns | Indexes, relations |
|---|---|---|
| gd_app (:29-35) | code!, caption!, base_url?, default_locale! | unique code (:72) |
| gd_folder (:37-47) | app_id!, parent_id?, tenant_id?, code?, caption!, description?, icon?, sort_order! | (:73) |
| gd_set (:50-61) | app_id!, tenant_id?, code?, caption!, description?, color?, icon?, sort_order! | (:74) |
| gd_set_item (:64-71), no audit columns | set_id!, scenario_id?, folder_id?, sort_order! | (:75) |
| gd_anchor (:73-89) | app_id!, tenant_id?, code?, caption!, route_pattern?, strategies jsonb!, fingerprint jsonb!, parent_levels!, screenshot_id?, health_status!, health_checked_on?, last_found_how? | (:76) |
| gd_scenario (:91-113) | app_id!, folder_id?, tenant_id?, code?, caption!, description?, icon?, status!, start_route?, required_roles jsonb!, required_module?, tags jsonb!, est_minutes?, locale!, sort_order!, draft_version!, published_version?, published_on?, published_by? | (:77) |
| gd_scenario_variable (:115-124) | scenario_id!, name!, caption?, kind!, default_value?, options jsonb!, sort_order! | FK cascade (:84) |
| gd_step (:126-149) | scenario_id!, anchor_id?, sort_order!, step_type!, title?, body?, route?, highlight!, parent_levels!, rect jsonb?, padding!, placement!, input_value?, input_mode!, expect!, wait_route?, timeout_ms!, optional!, block_outside!, narration_media_id?, transcript? | FK scenario cascade (:83), FK anchor restrict (:85); (:78) |
| gd_scenario_version (:151-160), no audit columns | scenario_id!, version_no!, snapshot jsonb!, note?, published_by!, published_on! | unique (:79) |
| gd_media (:162-172) | app_id?, kind!, mime!, file_name?, size_bytes!, content bytea!, transcript?, duration_ms? | |
| gd_progress (:174-185), no audit columns | scenario_id!, version_no!, employee_id! (→ org_employee), status!, last_step!, started_on!, completed_on?, mode! | (:80) |
| gd_anchor_report (:187-202), no audit columns | anchor_id!, scenario_id?, step_id?, outcome!, how?, confidence numeric(4,3)? (:87), route?, new_strategies jsonb?, new_fingerprint jsonb?, employee_id?, reported_on!, resolved! | (:81) |

Tenancy: your instruction puts `tenant_id uuid NULL` on all 12 gd_* tables, with NULL meaning a row shared by all tenants. **Our code has no pattern for a nullable tenant column.** In the zip only gd_folder (:41), gd_set (:53), gd_anchor (:76) and gd_scenario (:95) have a tenant_id. In ours, every ITenantScoped TenantId is a non-null string (O Base.cs:36-49), and the tenant filter is plain equality with no branch for rows without a tenant (O LisDbContext.cs:338-339). The required policy is written in tasks.md 12.2.

## Task 1.2: NOT FOUND (search) rows checked against our code

All 23 approved files of ours were read in full. None of these rows is fully present.

**Partly present:**
- **EM-35:** a "service card" endpoint exists (O Controllers/ContextDictionariesController.cs:234-267) and lists analyzers from the parameter map (:264). The eHealth service × analyzer matrix and CSV import/export are absent: AnalyzersController (O AnalyzersConnectorsController.cs:12-51) has neither, and the context has no table for them (O LisDbContext.cs:57-166).
- **FQL-12:** per-client not-invoiced amount (O Services/ClientService.cs:68-80) and per-order patient amount due (O Services/BillingService.cs:315) exist. Receivables ageing and the patient-debt report are absent: AnalyticsService (O AnalyticsService.cs:17-339) has TAT, volume and export only.
- **FQL-18:** a per-registry overdue count exists (O Services/SendOutService.cs:470,475). Partner quality metrics are absent.
- **FQL-40:** a staff-side list of a clinic's orders with report links exists (O Services/ClientService.cs:194-211 via O Controllers/ClientsController.cs:19). Access by partner key is absent: there is no key table, and every controller requires sign-in (O Program.cs:45).

**Confirmed absent:**

| Rows | Evidence (files read) |
|---|---|
| EM-19, 20, 21, 23, 25 | IEhealthClient has only search, use, release, complete and job (O Services/Ehealth/EhealthClient.cs:43-50); the mock emulates only those (O EhealthMockHandler.cs:46-89); ReferralsController offers exchange log, lookup and journal only (O ReferralsController.cs:19-38); the only background service is RetentionCleanupService (O Program.cs:130-131); our eHealth entity holds only the exchange log (O EhealthEntities.cs:7-19); no sending page in the router (O Web/src/router/laboratoryRoutes.js:13-60) |
| EM-32 | no intervention table in O LisDbContext.cs:57-166 |
| EM-36 | no MIS catalog endpoint in the controllers read; no service-package table (lab_price_package at O BillingEntities.cs:63-82 is a priced package, a different thing) |
| EM-38, 39 | ReferralsController (O :11-39) has no MIS referral endpoints; lab_order has no MIS or distribution columns (O WorkflowEntities.cs:55-118); OrderService, WorklistService and AnalyzerService read |
| EM-42 | the worklist has only manual assign-analyzer (O WorklistQcController.cs:81-82); no routing log table |
| FQL-1…4 | BillingController and BillingService (O BillingController.cs:16-43, BillingService.cs:74-480) store only the authorization number on the order (:158-163) |
| FQL-5, 6, 8, 9, 10 | payment has no shift or register (O BillingService.cs:243-259); the receipt states it is not a fiscal receipt (:339); no cash, fiscal or export tables (O LisDbContext.cs:153-161); O Services/Finance is empty; no finance route |
| FQL-13 | no margin in AnalyticsService; only the performer cost field exists (O SendOutEntities.cs:68) |
| FQL-14, 15, 16, 17, 19 | SendOutController and SendOutService (O SendOutController.cs:11-76, SendOutService.cs:80-481) have no performer invoice, reconciliation or evaluation |
| FQL-38, 39, 41 | no partner-key table or code; O Web/src/pages/partner is an empty folder; no route (routes.js, laboratoryRoutes.js, portalRoutes.js) |
| FQL-42…46 | no queue table or code; O Web/src/pages/queue is an empty folder; no route |
| RDQ-M1 | `laboratory/src/MedLink.Guide` has only obj/, bin/ and an empty Seed/; MedLink.Guide.Web has only empty demo/ and src/; MedLink.Guide.DemoHost has only obj/ and bin/; Web/src/boot has no guide.js; no guide route; nothing guide-related registered in Program.cs:24-131 |
