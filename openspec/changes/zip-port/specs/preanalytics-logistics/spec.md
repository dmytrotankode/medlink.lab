# Spec Delta

## Purpose

Adds the preanalytics and logistics the zip project has: pre-printed roll barcodes, scanning any code, courier routes with checkpoints, rejection statistics, manifest additions and sealed transport containers received whole.

## ADDED Requirements

### Requirement: Roll barcodes
A pre-printed roll barcode SHALL be bindable to a tube and unbindable before dispatch, and a tube SHALL be addable to a manifest by its roll barcode. (Findings: FQL-47, FQL-55)

#### Scenario: Manifest by roll barcode
- **WHEN** a tube's roll barcode is scanned into a manifest
- **THEN** the tube is added

### Requirement: Scan any code
Scanning SHALL resolve any code (tube, roll, container) to its tube or container. (Findings: FQL-48)

#### Scenario: Roll code scanned
- **WHEN** a roll barcode is scanned
- **THEN** its tube is returned

### Requirement: Courier routes
Courier routes SHALL hold points with planned times; a manifest SHALL be assignable to a route, checkpoint scans SHALL be recorded, and violations SHALL be tracked and reported. (Findings: FQL-50, FQL-51)

#### Scenario: Late checkpoint
- **WHEN** a checkpoint is scanned after its planned time plus tolerance
- **THEN** the route report lists the violation

### Requirement: Rejection statistics
Rejection statistics SHALL be available by reason, ordering division and collecting nurse. (Findings: FQL-52)

#### Scenario: By reason
- **WHEN** statistics are requested for a period
- **THEN** each reason is listed with its count

### Requirement: Manifest additions
A manifest's temperature range SHALL come from the container type when set; receiving SHALL mark damaged tubes and reject them with their tests; the logistics page SHALL have a "Контейнери" tab; the manifest form SHALL require different origin and destination and a dispatch temperature and fill the courier; the receive form SHALL require notes for an out-of-range temperature and offer only the actions the server allows. (Findings: FQL-54, FQL-56, FQL-57, FQL-58, FQL-59)

#### Scenario: Damaged tube
- **WHEN** a tube is marked damaged on receipt
- **THEN** the tube and its open tests are rejected

#### Scenario: Same origin and destination
- **WHEN** a manifest is saved with the same origin and destination
- **THEN** the form refuses it

### Requirement: Container types
Container types SHALL hold capacity, temperature range and the reusable flag, and a type in use SHALL be archived instead of deleted. (Findings: FQL-60)

#### Scenario: Deleting a used type
- **WHEN** a type with containers is deleted
- **THEN** it is archived

### Requirement: Containers
A container SHALL get a generated TC barcode, be listed and found by barcode with its history, take tubes into slots, release them before sealing, be sealed (creating a manifest) and dispatched, be received whole (reporting missing, extra and damaged tubes), returned or marked lost, and have its page. (Findings: FQL-61, FQL-62, FQL-63, FQL-64, FQL-65)

#### Scenario: Whole receipt
- **WHEN** a container of three tubes is received with one missing and one extra scanned
- **THEN** the missing and extra tubes are reported and the rest are received

#### Scenario: Seal creates a manifest
- **WHEN** a packed container is sealed
- **THEN** a manifest with its tubes is created
