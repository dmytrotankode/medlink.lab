# Spec Delta

## Purpose

Adds the pathology and cytology workflow the zip project has, on top of our pathology and cytology sections and free-text report results: referral by form 014/о, intake, case journal, grossing, processing, IHC, structured conclusion, signing, addenda, CITO, archive, cytology, dictionaries, analytics and the extended pathology module.

## ADDED Requirements

### Requirement: Pathology referral
A pathology referral (form 014/о) SHALL come from the MIS or be created in the lab with material kinds, sources, containers with barcodes, a duplicate check, gynaecological history, e-mail validation and consultation of external slides and blocks. (Findings: PAT-3)

#### Scenario: Referral with two containers
- **WHEN** a referral with two labelled containers arrives
- **THEN** it appears in the intake queue with two containers

### Requirement: Intake queue
The intake queue SHALL show CITO first and prior cases, warn on fixation time outside the minimum and maximum hours, and flag unlabeled containers. (Findings: PAT-4)

#### Scenario: Over-fixed material
- **WHEN** material fixed longer than the maximum hours is in the queue
- **THEN** a fixation warning is shown

### Requirement: Accept, reject and query
Accepting SHALL need every container scanned and labelled, assign case number ПГД- or ЦИТ-YY-NNNN, set the deadline in working days (CITO in minutes) and the price, and refuse an inactive material type; rejecting SHALL take a reason from the dictionary and send REJECTED to the MIS; a query to the referring doctor SHALL send QUERY. (Findings: PAT-5, PAT-6, PAT-7)

#### Scenario: Unlabelled container
- **WHEN** a referral with an unlabelled container is accepted
- **THEN** acceptance is refused

### Requirement: Case journal and card
A case journal SHALL show stage tiles, work, overdue, CITO and lab filters, search including block and slide barcodes, a CITO timer and histology, cytology and CITO journals, with menu counters; the case card SHALL show stage progress, tabs, the "primary but prior signed" warning, MIS events and the stage log by block and slide. (Findings: PAT-8, PAT-9, PAT-10)

#### Scenario: Search by slide barcode
- **WHEN** the journal is searched by a slide barcode
- **THEN** its case is found

### Requirement: Grossing
Grossing SHALL record the macro description from templates with placeholders, blocks with pieces and a decalcification track, up to 5 stain methods per block, the pathologist and assistant (both required) and the material remainder, create the slides and price first block plus further blocks. (Findings: PAT-11)

#### Scenario: Six methods
- **WHEN** a block is saved with six methods
- **THEN** the save is refused

### Requirement: Processing stages
Stages DECALC, PROC, EMB, SECT and STAIN SHALL be recorded by scanning with performer and section count, decalcification rules enforced, "done for all" offered, the case stage taken from the least advanced block, STAGE_CHANGED sent to the MIS, and a coverslip mark allowed only after staining. (Findings: PAT-12, PAT-13)

#### Scenario: Coverslip before staining
- **WHEN** an unstained slide is marked coverslipped
- **THEN** the mark is refused

### Requirement: Additional studies and IHC
Additional stains and IHC SHALL be ordered on a block from the lab, the MIS or the MDK, creating IHC_IN_WORK slides with price and added working days and an MIS event; IHC slides SHALL be markable ready and stained. (Findings: PAT-14, PAT-15)

#### Scenario: IHC ordered
- **WHEN** IHC is ordered on a block
- **THEN** new slides are created, the deadline moves and the MIS is told

### Requirement: Structured conclusion
The report SHALL hold ICD-O topography and morphology, grade, pT and pN, lymph nodes, margin, LVI and PNI, an IHC table and cytology adequacy, category and recommendation, locked once signed; the conclusion text SHALL be composable from these fields; templates with placeholders SHALL block grossing and signing while placeholders remain; a reflex IHC panel SHALL be proposed by ICD-O. (Findings: PAT-16…PAT-19)

#### Scenario: Placeholder left
- **WHEN** a report with an unfilled placeholder is signed
- **THEN** signing is refused

### Requirement: Preliminary, signing and critical findings
A preliminary conclusion SHALL be sent to the MIS; signing SHALL use KEP with the histology and cytology rules and an IHC-pending acknowledgement, set RELEASED and send RESULT_FINAL; configured case types SHALL need a second pathologist, reset on edit; blocks SHALL be archived with a location on signing; cytology high-grade and unexpected malignancy SHALL be sent as critical results. (Findings: PAT-20…PAT-24)

#### Scenario: Unexpected malignancy
- **WHEN** a malignant conclusion is signed for a referral without an oncological diagnosis
- **THEN** a critical result is sent to the MIS

### Requirement: Addenda
Signed addenda (IHC, molecular, review, correction, consultation) SHALL create new versions, and one marked "changes diagnosis" SHALL notify the MDK. (Findings: PAT-25)

#### Scenario: Changes diagnosis
- **WHEN** an addendum marked "changes diagnosis" is signed
- **THEN** a new version exists and the MDK is notified

### Requirement: CITO notice
A CITO notice to the operating room SHALL require read-back and the method, record minutes from receipt, show a target timer and allow repeats. (Findings: PAT-26)

#### Scenario: No read-back
- **WHEN** a CITO notice is recorded without read-back
- **THEN** it is refused

### Requirement: Archive and disposal
Blocks and slides SHALL be issued and returned with recipient, purpose, due date, scope and a numbered PDF act, kept in storage rooms; a slide SHALL be disposable with a reason and re-creatable with the same method. (Findings: PAT-27, PAT-28)

#### Scenario: Issue act
- **WHEN** a block is issued
- **THEN** a numbered act is produced

### Requirement: Report dispatch
A signed report SHALL be sent by e-mail with a dispatch history. (Findings: PAT-29)

#### Scenario: Before signing
- **WHEN** an unsigned report is dispatched
- **THEN** dispatch is refused

### Requirement: Cytology
Cytology preparation (1 to 10 slides, Papanicolaou by default, priced) and repeat preparation with a reason, screening NORMAL or SUSPECT, analytics and editable cytology dictionaries SHALL exist. (Findings: PAT-31…PAT-34)

#### Scenario: Screening result
- **WHEN** a screener marks a cytology case SUSPECT
- **THEN** the cytologist sees the mark

### Requirement: Pathology dictionaries and tariffs
Stain and IHC methods with prices, material types with SLA, fixatives, reject reasons, templates, rooms, IHC rules and tariffs SHALL be editable, with ICD-O view and the ICD-10 starter list. (Findings: PAT-30, PAT-35, PAT-36)

#### Scenario: Method price
- **WHEN** a method's price is changed
- **THEN** new orders of that method use the new price

### Requirement: Form 014/о
Form 014/о SHALL print both sides, with the cytology variant, as PDF from the print tab. (Findings: PAT-37)

#### Scenario: Print
- **WHEN** the form of a signed case is printed
- **THEN** both sides are filled

### Requirement: Staff, retention and settings
A staff picker SHALL offer pathologists and assistants; pathology and cytology samples SHALL default to 3650 retention days; CITO target minutes and fixation limits SHALL be lab settings. (Findings: PAT-38, PAT-39, PAT-48)

#### Scenario: Retention
- **WHEN** a pathology sample is stored without retention days
- **THEN** 3650 days are used

### Requirement: Extended pathology module
With the pathology_ext module on, digital slides (WSI) SHALL be attachable, IHC control slides markable PASS or FAIL, CITO versus planned discrepancies recordable, devices kept and matched to stages, block history shown, blocks sent out with the result returned as an addendum, and quality analytics given. (Findings: PAT-40…PAT-47)

#### Scenario: Module off
- **WHEN** pathology_ext is off and a WSI link is attached
- **THEN** the response is 404 MODULE_DISABLED

### Requirement: Pages and audit
Pathology and cytology SHALL have their menu and eight pages with role access, and every pathology action SHALL be audited. (Findings: PAT-49, PAT-50)

#### Scenario: Audited sign
- **WHEN** a case is signed
- **THEN** the audit holds the signing
