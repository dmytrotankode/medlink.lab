# Spec Delta

## Purpose

Lets each laboratory switch optional modules on and off, apply a clinic profile in one action, choose its sample identification scheme and optional process steps, and get the platform defaults the zip project has (configuration warnings, Kyiv time, Ukrainian search, sort and labels).

## ADDED Requirements

### Requirement: Module switches
The administrator SHALL switch each of the modules qc, reagents, biobank, microbiology, preanalytics, pathology_ext, finance, blood_group_journal, queue, doctorPortal and clinicPortal on or off; settings SHALL be saved validated and the current states returned with the user context. (Findings: FQL-66, FQL-68, RDQ-I1)

#### Scenario: Unknown module code
- **WHEN** settings are saved with an unknown module code
- **THEN** the save is refused with 400

#### Scenario: States in the context
- **WHEN** a signed-in user loads the context
- **THEN** the state of every module is returned

### Requirement: Disabled module hidden
A disabled module SHALL answer each of its endpoints with 404 MODULE_DISABLED, its services SHALL refuse to act, and its menu items and routes SHALL be hidden. (Findings: FQL-67, FQL-69, RDQ-K4)

#### Scenario: QC off and an analyzer QC batch
- **WHEN** the qc module is off and the connector posts a QC batch
- **THEN** the batch is refused

### Requirement: Clinic profiles
The administrator SHALL apply the simplified (HOCO) or full-process (STANDARD) profile in one action that sets module switches, process rules and the identification scheme, recorded in the audit. (Findings: FQL-70, RDQ-I2)

#### Scenario: Applying HOCO
- **WHEN** the HOCO profile is applied
- **THEN** its modules, process rules and identification scheme are set and the audit holds the profile change

### Requirement: Identification scheme
The clinic SHALL choose TUBE_UNIQUE (a counter per tube, default) or ORDER_PLUS_SUFFIX (order-number digits plus a two-digit tube suffix up to 99, checked unique); ORDER_PLUS_SUFFIX SHALL require long barcodes to be accepted. (Findings: FQL-71, FQL-72)

#### Scenario: Suffix scheme without long barcodes
- **WHEN** ORDER_PLUS_SUFFIX is saved while long barcodes are not accepted
- **THEN** the save is refused

#### Scenario: Three tubes under the suffix scheme
- **WHEN** an order gets three tubes under ORDER_PLUS_SUFFIX
- **THEN** their barcodes are the order digits with suffixes 01, 02 and 03

### Requirement: Pre-printed barcode mode
When pre-printed barcodes are required, a tube SHALL NOT be collected until a roll barcode is bound to it. (Findings: FQL-73)

#### Scenario: Collect without a roll barcode
- **WHEN** the mode is on and a tube without a roll barcode is collected
- **THEN** collection is refused

### Requirement: Optional doctor verification
When doctor verification is not required, the lab technician SHALL verify results with no separate doctor step. (Findings: RDQ-I3)

#### Scenario: Technician verifies
- **WHEN** doctor verification is off and a technician verifies a result
- **THEN** the result becomes verified

### Requirement: Released orders locked
When released orders are locked, changes to a released order SHALL be refused. (Findings: RDQ-I4)

#### Scenario: Editing a released order
- **WHEN** the lock is on and a user edits a released order
- **THEN** the change is refused

### Requirement: Device result window
Analyzer results older than the configured window (days) SHALL NOT be attached to an order; 0 SHALL mean no limit. (Findings: RDQ-I5)

#### Scenario: Result outside the window
- **WHEN** the window is 30 days and a result measured 31 days ago arrives
- **THEN** it is not attached to the order

### Requirement: Long barcodes
When long barcodes are accepted, 12-digit barcodes (such as HOCO "200…" codes) SHALL be kept as sent. (Findings: RDQ-I6)

#### Scenario: HOCO barcode
- **WHEN** long barcodes are accepted and a 12-digit barcode arrives
- **THEN** it is stored unchanged

### Requirement: Configuration warnings
At startup outside development, missing or weak production settings SHALL be written to the log as warnings and returned by /health, without stopping the application. (Findings: RDQ-J3)

#### Scenario: Weak verify secret
- **WHEN** the verify secret is shorter than 16 characters outside development
- **THEN** the log and /health show the warning and the application keeps running

### Requirement: Kyiv time on printed forms
Times on printed forms SHALL be shown in the tenant's time zone, Europe/Kyiv by default. (Findings: RDQ-J6)

#### Scenario: Form time
- **WHEN** a form is printed for a result stored at 10:00 UTC in winter
- **THEN** the form shows 12:00

### Requirement: Tenant information
The current user's tenant information SHALL be available to the frontend. (Findings: RDQ-J8)

#### Scenario: Tenant shown
- **WHEN** a signed-in user loads the tenant information
- **THEN** the tenant of that user is returned

### Requirement: Ukrainian search, sort and labels
Text search SHALL be case-insensitive and lists SHALL sort in Ukrainian order on PostgreSQL; error messages and audit views SHALL show Ukrainian names of statuses, roles, actions and entities. (Findings: RDQ-J9, J10, N2)

#### Scenario: Search ignores case
- **WHEN** a patient "Іваненко" is searched as "іваненко"
- **THEN** the patient is found

### Requirement: Interface components
The interface SHALL include the MedLink shell bar and hints and a common loading indicator. (Findings: RDQ-N4, N5)

#### Scenario: Loading indicator
- **WHEN** a page waits for data
- **THEN** the common loading indicator is shown

### Requirement: HOCO demo data
A demo data loader SHALL fill a test tenant with HOCO demo data, never the `lis` development data. (Findings: RDQ-M3)

#### Scenario: Demo load
- **WHEN** the loader runs for a test tenant
- **THEN** the HOCO demo data appear in that tenant only
