# Spec Delta

## Purpose

Adds the reporting and notification functionality the zip project has: report language, template versions, the archive of issued forms, result marks, the blood group journal, journal export, work-by-referrals views, the reports catalogue, the cumulative report, report runs, and actually sending notifications.

## ADDED Requirements

### Requirement: Report language
The result form SHALL be printable in Ukrainian, English or both. (Findings: RDQ-G1)

#### Scenario: English form
- **WHEN** a form is printed in English
- **THEN** labels and test names are in English

### Requirement: Report template versions
Report templates SHALL have versions per variant (title, header, footer, languages), one active at a time, managed on their page. (Findings: RDQ-G2)

#### Scenario: Activate a version
- **WHEN** a new version is activated
- **THEN** new forms use it and the previous one is inactive

### Requirement: Report archive
Every issued form SHALL be archived with a SHA-256 hash as ISSUED or AMENDED versions, with duplicate print, the original PDF and an integrity check. (Findings: RDQ-G3)

#### Scenario: Integrity check
- **WHEN** an archived version is checked
- **THEN** its stored hash matches its content

### Requirement: Result marks
Calculated, diluted and rerun results SHALL be marked on the form. (Findings: RDQ-G4)

#### Scenario: Diluted result
- **WHEN** a form holds a diluted result
- **THEN** that result carries the dilution mark

### Requirement: Blood group journal
A blood group and Rh control journal SHALL be available for a period as CSV and PDF. (Findings: RDQ-G5)

#### Scenario: Journal for a period
- **WHEN** the journal is built for a period
- **THEN** it lists the blood group and Rh results of that period

### Requirement: Section journal export
A section journal SHALL export to XLSX. (Findings: RDQ-G6)

#### Scenario: Export
- **WHEN** a section journal is exported
- **THEN** an XLSX file with its entries is returned

### Requirement: Work by referrals
Work views by analyzer, patient and study, with XLSX export, SHALL be available on one page. (Findings: EM-45)

#### Scenario: By patient
- **WHEN** the patient view is opened
- **THEN** each patient's orders, studies, indicators, analyzers and statuses are listed

### Requirement: Reports catalogue
A catalogue of laboratory reports (14 types in the zip) SHALL be built as JSON, XLSX or PDF on a reports page, extending our TAT, volume and QC exports. (Findings: EM-46)

#### Scenario: XLSX numbers
- **WHEN** a report is exported to XLSX
- **THEN** numeric cells are numbers

### Requirement: Cumulative patient report
A cumulative report of a patient's verified results over a period SHALL be available. (Findings: EM-47)

#### Scenario: Report for a week
- **WHEN** the cumulative report is built for a week
- **THEN** each indicator is one row with its results by date

### Requirement: Report runs and daily statistics
Every report run SHALL be logged with user, time and parameters as the personal-data access log, and daily statistics SHALL be rebuilt for reports. (Findings: EM-48)

#### Scenario: Run logged
- **WHEN** a user builds a patient's cumulative report
- **THEN** the run log holds the user, time and patient

### Requirement: Notification queue and sending
Patient notifications SHALL be queued at release without duplicates and actually sent by e-mail, SMS, Viber or Telegram with consent checks and retries by a worker. (Findings: EM-49, EM-50)

#### Scenario: Sent by e-mail
- **WHEN** a patient with consent and an e-mail gets a result-ready notification
- **THEN** it is sent and marked sent

### Requirement: Staff notifications
Staff SHALL be notified of critical results and escalations. (Findings: EM-51)

#### Scenario: Escalation notice
- **WHEN** a critical alert escalates
- **THEN** the head of the laboratory gets a notification

### Requirement: Notifications page
An administrator page SHALL list notifications and MIS events with retry, run-now and channel settings. (Findings: EM-52)

#### Scenario: Retry
- **WHEN** a failed notification is retried from the page
- **THEN** it is queued again
