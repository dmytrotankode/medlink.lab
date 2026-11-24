# Spec Delta

## Purpose

Makes every operation of the functionality taken from the zip available only to signed-in users whose roles grant its right, with a fixed, reviewed list of public and key-based exceptions.

## ADDED Requirements

### Requirement: Every new operation requires a right
Every new endpoint SHALL require a named operation right, except those on the public list; a signed-in user without the right SHALL get 403 and an anonymous call SHALL get 401.

#### Scenario: User without the right
- **WHEN** a signed-in user whose roles lack the right to close a cash shift calls close-shift
- **THEN** the response is 403 and the shift stays open

#### Scenario: Anonymous call
- **WHEN** a new endpoint not on the public list is called without signing in
- **THEN** the response is 401 and no data is returned

#### Scenario: No endpoint unguarded
- **WHEN** the automated check lists every endpoint
- **THEN** each requires a right or is on the public list, and the check fails otherwise

### Requirement: Rights only through roles
A user SHALL hold a right only through a role that grants it; the laboratory administrator SHALL hold every right.

#### Scenario: Administrator
- **WHEN** an administrator calls any new endpoint
- **THEN** the call is not refused for lack of a right

### Requirement: Transport container rights
Packing, sealing and dispatching containers SHALL be granted to the collection nurse, lab technician, registrar and courier; receiving, returning and marking lost to the lab technician, registrar and courier; container types to the administrator only; the lab doctor SHALL have no container right.

#### Scenario: Lab doctor and containers
- **WHEN** a lab doctor creates, packs, dispatches or receives a container
- **THEN** each call returns 403

#### Scenario: Nurse receiving
- **WHEN** a collection nurse packs a tube and then receives a container
- **THEN** packing succeeds and receiving returns 403

### Requirement: Pathology rights
Accepting and rejecting material SHALL be granted to the registrar and lab technician; processing stages to the lab technician; issuing blocks and slides to the registrar and lab technician; every pathology operation, including grossing, conclusion, additional studies, signing, addenda and dictionaries, to the lab doctor.

#### Scenario: Technician signing
- **WHEN** a lab technician signs a pathology conclusion
- **THEN** the response is 403 and the conclusion stays unsigned

### Requirement: Distribution and matrix rights
Distributing referrals to analyzers SHALL be granted to the lab technician, lab doctor and administrator; editing the service × analyzer matrix to the lab doctor and administrator; editing intervention mappings to the administrator.

#### Scenario: Technician editing the matrix
- **WHEN** a lab technician changes an analyzer's priority for a service
- **THEN** the response is 403, and the same change by a lab doctor succeeds

### Requirement: eHealth submission right
Preparing, signing, submitting and annulling a diagnostic report in ESOZ SHALL be granted to the lab doctor; for other roles the action SHALL be refused and its button shown inactive with an explanation.

#### Scenario: Registrar submitting
- **WHEN** a registrar calls submit for a released order
- **THEN** the response is 403 and nothing is queued

### Requirement: Administrator-only operations
Applying a clinic profile, switching modules, merging patients and issuing or revoking partner keys SHALL be granted to the administrator only.

#### Scenario: Lab doctor merging
- **WHEN** a lab doctor submits a patient merge
- **THEN** the response is 403 and both records are unchanged

### Requirement: Personal data limited by role
Responses SHALL mask the tax number for the collection nurse and lab technician and show only initials to the courier; the blood group journal SHALL be readable by the lab doctor, lab technician and registrar and not by the courier.

#### Scenario: Courier and the blood group journal
- **WHEN** a courier requests the blood group journal
- **THEN** the response is 403

#### Scenario: Technician sees a masked tax number
- **WHEN** a lab technician opens a patient card
- **THEN** the tax number is masked

### Requirement: Public and key-based endpoints
Only the patient portal by its signed link, the queue kiosk, boards and ticket status while the queue module is on, the doctor and clinic portals by partner key, the connector by its API key and QR verification SHALL work without signing in; none SHALL return patient names except the patient portal to its own patient.

#### Scenario: Queue board
- **WHEN** the queue board is opened without signing in while the queue module is on
- **THEN** ticket numbers and rooms are shown and no patient name

#### Scenario: Expired portal link
- **WHEN** a patient portal link past its validity is used
- **THEN** access is refused

### Requirement: Partner keys
A partner key SHALL be shown once at issue, stored only as a hash, valid 1 to 730 days, revocable, and give access only to its partner's data.

#### Scenario: Revoked key
- **WHEN** a revoked key is used
- **THEN** the response is 403 and no data is returned

### Requirement: Module switches checked with rights
A disabled clinic module SHALL answer each of its endpoints with 404 MODULE_DISABLED even for a user holding its rights, and its menu items and pages SHALL be hidden.

#### Scenario: Finance off
- **WHEN** the finance module is off and an administrator opens a cash shift
- **THEN** the response is 404 MODULE_DISABLED and finance menu items are hidden

### Requirement: Access denied screen
A user opening a page they have no right to SHALL see an access-denied screen instead of the page.

#### Scenario: Courier opens the pathology journal by address
- **WHEN** a courier opens the pathology journal address directly
- **THEN** the access-denied screen is shown
