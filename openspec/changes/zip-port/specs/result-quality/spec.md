# Spec Delta

## Purpose

Adds the result-pipeline, quality and safety behaviour the zip project has: calculated tests, measurement attempts, dilution, plausibility, competency gate, safe verification, reagent write-off, calibration, critical-alert escalation, SOPs, competencies, consents, duplicates and merge, plus biobank, connector and sample-processing additions.

## ADDED Requirements

### Requirement: Calculated tests
A calculated test SHALL be computed from its formula (with AGE, MALE, FEMALE and functions) once its inputs have results, recomputed after entry, reject, rerun and reopen, removed when an input is missing, and its verified value reopened when inputs change; manual entry and rerun of it SHALL be refused. (Findings: RDQ-A1, A2, A3)

#### Scenario: MCH computed
- **WHEN** HGB 140 g/L and RBC 4.67 ×10¹²/L are entered for an order with MCH
- **THEN** MCH is 30.0 pg

#### Scenario: Manual entry refused
- **WHEN** a value is entered by hand for a calculated test
- **THEN** the entry is refused

### Requirement: Calculation endpoints and formula validation
The calculation of a test SHALL be viewable, an order SHALL be recalculable, and a formula SHALL be validated before saving, including a cycle check. (Findings: RDQ-A4)

#### Scenario: Formula cycle
- **WHEN** a formula refers to its own test through another formula
- **THEN** validation fails

### Requirement: Calculated verification order
A calculated test SHALL be verified only after its inputs are verified, and its dependents SHALL then auto-verify. (Findings: RDQ-A5)

#### Scenario: Inputs not verified
- **WHEN** a calculated test is verified while an input is unverified
- **THEN** verification is refused

### Requirement: Measurement attempts
Every measurement attempt SHALL be kept, and accepting one attempt SHALL require a comment. (Findings: RDQ-A6)

#### Scenario: Accept an attempt
- **WHEN** a user accepts the second attempt without a comment
- **THEN** the action is refused

### Requirement: Dilution reruns
A rerun SHALL accept a dilution 1:N, store the raw value, store the value multiplied by N and count reruns; a value outside the analyzer's linearity SHALL trigger an automatic rerun with dilution. (Findings: RDQ-A7, A8)

#### Scenario: Diluted rerun
- **WHEN** a rerun with dilution 1:10 returns 12.5
- **THEN** the result is 125, the raw value 12.5 is kept and the rerun count rises by one

### Requirement: Plausibility check
A value outside physiological limits, or impossible HGB/RBC or HGB/HCT ratios, SHALL block auto-verification and leave the result for review. (Findings: RDQ-A9)

#### Scenario: Swapped values
- **WHEN** HGB 3.2 g/L and RBC 88 ×10¹²/L arrive for one sample
- **THEN** auto-verification is blocked and the results wait for review

### Requirement: Critical result needs a call
A critical result SHALL NOT be verified without a registered call to the doctor. (Findings: RDQ-A10)

#### Scenario: No call
- **WHEN** a critical result without a call is verified
- **THEN** verification is refused

### Requirement: Atomic verify and reject
Verify and reject SHALL claim the result status atomically; a parallel second attempt SHALL get 409. (Findings: RDQ-A11)

#### Scenario: Two verifiers
- **WHEN** two users verify the same result at once
- **THEN** one succeeds and the other gets 409

### Requirement: Reject reasons from the catalogue
Rejecting a result SHALL take the reason from the rejection reasons dictionary and suggest rejecting the tube when the reason concerns the sample. (Findings: RDQ-A12)

#### Scenario: Haemolysis
- **WHEN** a result is rejected with a sample-related reason
- **THEN** rejecting the tube is suggested

### Requirement: Batch auto-verify checks
Batch auto-verification SHALL also check the performer's competency, plausibility, calibration and calculation inputs. (Findings: RDQ-A13)

#### Scenario: Calibration expired
- **WHEN** batch auto-verification meets a result under an expired calibration
- **THEN** that result is skipped with the reason

### Requirement: Delta and warnings on entry
The delta SHALL be stored only when a previous result exists, and result entry SHALL return its list of warnings. (Findings: RDQ-A14, A15)

#### Scenario: First result
- **WHEN** a patient's first result for a test is entered
- **THEN** no delta is stored

### Requirement: Reagent auto write-off
When the clinic enables it, each accepted result SHALL write off one test from the first-expiring active lot, switch to the next lot when one is empty, and only warn on a shortfall; manual write-off SHALL return a shortfall warning instead of failing. (Findings: RDQ-A16, H4)

#### Scenario: Lot runs out
- **WHEN** the active lot has 0 tests left and another lot exists
- **THEN** the next lot becomes active and the write-off continues

### Requirement: Competency gate
Verification SHALL apply the clinic's competency mode: OFF, EXPIRED (refuse an expired or revoked permit) or STRICT (also refuse without a valid permit). (Findings: RDQ-A17)

#### Scenario: Strict without permit
- **WHEN** the mode is STRICT and a user without a permit verifies
- **THEN** verification is refused

### Requirement: Calibration journal
A calibration journal SHALL record entries per analyzer and test with reagent lot and validity, give each a status (valid, expiring, expired, rejected, lot invalid) with summary and check endpoints, and have its page. (Findings: RDQ-B1, B2, B4)

#### Scenario: Expiring
- **WHEN** a calibration's validity ends within the warning days
- **THEN** its status is expiring

### Requirement: Calibration affects results
A result under a calibration problem SHALL get a warning and need review; when the clinic blocks on expired calibration, entry and verification SHALL be refused unless overridden. (Findings: RDQ-B3)

#### Scenario: Blocking on
- **WHEN** blocking is on and a value is entered under an expired calibration
- **THEN** entry is refused

### Requirement: Critical alert escalation
Critical results SHALL notify the referring doctor and, without a recorded call within N minutes, escalate to the head of the laboratory; alerts SHALL be listed and runnable on demand; panic-call phone numbers SHALL be validated. (Findings: RDQ-C2, C3, C4)

#### Scenario: Escalation
- **WHEN** no call is recorded N minutes after the doctor was notified
- **THEN** the head is notified and the alert is escalated

### Requirement: Worklist filters
The worklist SHALL hide orders not yet received unless asked and SHALL filter by referral source. (Findings: RDQ-D1, D2)

#### Scenario: Not received
- **WHEN** the worklist is opened without the "include not received" option
- **THEN** orders not yet received are not listed

### Requirement: Quality registry
The laboratory SHALL keep SOPs with versions, a SOP button on screens and per-version acknowledgements; staff competencies; patient consents; patient duplicate search; and a "Quality and staff" page. (Findings: RDQ-E1, E2, E3, E4, E6)

#### Scenario: New SOP version
- **WHEN** a SOP version is activated
- **THEN** employees see it as not yet acknowledged

### Requirement: Patient merge
The administrator SHALL merge a duplicate patient card into the main one after a preview, with a tax-number check and a merge journal. (Findings: RDQ-E5)

#### Scenario: Different tax numbers
- **WHEN** the two cards have different tax numbers and the extra confirmation is not given
- **THEN** the merge is refused

### Requirement: Biobank additions
A stored sample SHALL be retrievable for re-testing, disposal SHALL produce a disposal act, and a reagent consumption report with the lots used per result SHALL exist. (Findings: RDQ-H1, H2, H3)

#### Scenario: Disposal act
- **WHEN** two samples are disposed
- **THEN** the act lists both barcodes

### Requirement: Connector additions
The server SHALL warn when a connector is below the minimum version, map results by an alternate analyzer code, drop duplicate messages with the same raw message id, repair analyzer text (double UTF-8, "****" values, encoded units) and parse with the core protocol parsers before the fallback; the connector SHALL run as one instance per PC, keep server-rejected buffer items as failed with a count and show where its configuration came from. (Findings: RDQ-K1, K2, K3, K5, K6, K7, K8, K9)

#### Scenario: Duplicate message
- **WHEN** the same raw message arrives twice
- **THEN** its results are stored once

### Requirement: Sample processing additions
Storage stages SHALL take retention days, the stage timeline SHALL show minutes, workflow templates SHALL be validated, and no stage SHALL be added to a disposed or rejected sample. (Findings: RDQ-L1)

#### Scenario: Stage on a disposed sample
- **WHEN** a stage is added to a disposed sample
- **THEN** it is refused

### Requirement: Result action rules in the interface
The interface SHALL enable result entry and verification only when the rules allow, showing the reason otherwise. (Findings: RDQ-N6)

#### Scenario: Sample not received
- **WHEN** a result row's sample is not received
- **THEN** entry is disabled with the reason "ще не прийнято"
