# Spec Delta

## Purpose

Gives each laboratory the reference dictionaries the zip project has (units and conversions, age groups, rejection and cancel reasons, test synonyms, work calendar, reagent items, English names), stronger dictionary import and export, reflex-rule validation and the biochemistry catalog seed.

## ADDED Requirements

### Requirement: Units and conversions
A units dictionary SHALL exist, tests and norm layers SHALL refer to a unit, and a conversion endpoint SHALL convert a value between SI and conventional units by the stored factor. (Findings: RDQ-F1)

#### Scenario: Glucose conversion
- **WHEN** 5.5 mmol/L glucose is converted with factor 18.016
- **THEN** the result is 99.1 mg/dL

### Requirement: Age groups
An age groups dictionary SHALL exist. (Findings: RDQ-F2)

#### Scenario: Age group listed
- **WHEN** an age group is created
- **THEN** it appears in the age groups list

### Requirement: Rejection and cancel reasons
Rejection reasons with a category and cancel reasons SHALL be dictionaries, and reason drop-downs SHALL be filled from them. (Findings: RDQ-F3, F4, N3)

#### Scenario: Reason drop-down
- **WHEN** a user rejects a sample
- **THEN** the reasons offered are the active entries of the rejection reasons dictionary

### Requirement: Test synonyms
Tests SHALL have synonyms, and test search SHALL find a test by any synonym. (Findings: RDQ-F5)

#### Scenario: Search by synonym
- **WHEN** a test is searched by one of its synonyms
- **THEN** the test is found

### Requirement: Work calendar
A work calendar SHALL hold holidays and transferred working days, and deadlines in working days SHALL skip non-working days. (Findings: RDQ-F6)

#### Scenario: Deadline over a holiday
- **WHEN** a 1-working-day deadline starts the day before a holiday
- **THEN** the deadline falls on the first working day after the holiday

### Requirement: Reagent items
Reagent items SHALL be a dictionary separate from lots, and each lot SHALL refer to its item. (Findings: RDQ-F7)

#### Scenario: Lot of an item
- **WHEN** a lot is registered for a reagent item
- **THEN** the lot shows that item

### Requirement: Dictionary import
Dictionary import SHALL accept quoted CSV and file upload, limit a file to 5000 rows, run the dry run in a transaction, report duplicates, and skip unchanged rows. (Findings: RDQ-F8)

#### Scenario: Unchanged rows
- **WHEN** a file whose rows equal the stored entries is imported with dry run
- **THEN** every row is reported as skipped and nothing is stored

#### Scenario: Too many rows
- **WHEN** a file of 5001 rows is imported
- **THEN** the import is refused

### Requirement: Dictionary export
Each dictionary SHALL be exportable to CSV and JSON. (Findings: RDQ-F9)

#### Scenario: Export
- **WHEN** the units dictionary is exported to CSV
- **THEN** the file holds every unit row

### Requirement: Reflex rule validation
Saving a reflex rule SHALL check the operator, the threshold, self-reference, duplicates and cycles. (Findings: RDQ-F10)

#### Scenario: Cycle
- **WHEN** a rule A → B is saved while B → A exists
- **THEN** the save is refused

### Requirement: Employee contacts
Employee phone and e-mail SHALL be hidden from users who are not administrators. (Findings: RDQ-F11)

#### Scenario: Technician views staff
- **WHEN** a lab technician lists employees
- **THEN** phone and e-mail are not shown

### Requirement: English names
Tests and services SHALL have an English name used where a form is printed in English. (Findings: RDQ-F13)

#### Scenario: English form
- **WHEN** a form is printed in English
- **THEN** test names are the English names

### Requirement: Biochemistry catalog seed
A new tenant, and the existing tenant at the first start after this change, SHALL get the biochemistry catalog and reference seed (units, conversions, age groups, reasons, tests with norms, blood group tests). (Findings: RDQ-F12; user's R4)

#### Scenario: New tenant
- **WHEN** a new tenant is seeded
- **THEN** its dictionaries hold the catalog entries
