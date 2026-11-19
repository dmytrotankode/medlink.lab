# Spec Delta

## Purpose

Adds the MIS integration the zip project has: the eHealth intervention dictionary and its mapping to lab services, services per analyzer and the matrix, receiving referrals from the MIS, distributing them to analyzers, automatic routing with a log, and signed events to the MIS.

## ADDED Requirements

### Requirement: Intervention dictionary
An eHealth intervention dictionary SHALL be kept with readiness, sync, coverage and mapping suggestions. (Findings: EM-32)

#### Scenario: Readiness
- **WHEN** an intervention is mapped and its tests have analyzers
- **THEN** its readiness is ready

### Requirement: Intervention mapping
An intervention SHALL be linkable to a lab service or to a set of tests, extending our profile link to the national service catalogue. (Findings: EM-33)

#### Scenario: Mapping saved
- **WHEN** an administrator maps an intervention to a profile
- **THEN** the intervention resolves to that profile

### Requirement: Services per analyzer
Each analyzer SHALL hold the services it performs with priority and turnaround, prefillable from its profile; switching a service off SHALL move its queued tests. (Findings: EM-34)

#### Scenario: Service switched off
- **WHEN** a service with queued tests is switched off on an analyzer
- **THEN** the tests move to another capable analyzer or to "no equipment"

### Requirement: Service × analyzer matrix
A matrix of eHealth services against analyzers SHALL exist with a service card and CSV export and import. (Findings: EM-35)

#### Scenario: Import preview
- **WHEN** a matrix CSV is imported
- **THEN** changes are previewed before applying

### Requirement: Catalog for the MIS
The MIS SHALL get the service catalogue with a version and the service packages. (Findings: EM-36)

#### Scenario: Unchanged catalogue
- **WHEN** the MIS requests the catalogue with the current version
- **THEN** it is told nothing changed

### Requirement: MIS referrals
Referrals from the MIS SHALL be received with the doctor's chosen indicators checked, duplicates detected and "needs selection" marked; they SHALL be viewable, listable, cancellable and their chosen indicators changeable. (Findings: EM-37, EM-38)

#### Scenario: Required indicator removed
- **WHEN** a referral leaves out a required indicator
- **THEN** it is refused with the reason

### Requirement: Distribution to analyzers
Incoming referrals SHALL appear in an inbox with a proposed analyzer per test, auto-distribution and confirmation, on their page. (Findings: EM-39)

#### Scenario: Confirm
- **WHEN** a technician confirms a proposal
- **THEN** the tests are queued on the confirmed analyzers

### Requirement: Automatic routing
Tests SHALL be routed to analyzers automatically with a routing log; a manual reroute SHALL require a reason and go only to capable analyzers; an offline analyzer's queue SHALL be movable; queue order and positions and a routing preview SHALL be available. (Findings: EM-40, EM-41, EM-42)

#### Scenario: Reroute without reason
- **WHEN** a test is rerouted without a reason
- **THEN** the reroute is refused

### Requirement: Events to the MIS
Laboratory events SHALL be sent to the MIS as signed webhooks with retries. (Findings: EM-43)

#### Scenario: Retry with the same id
- **WHEN** the MIS answers 503 and later 200
- **THEN** the second attempt carries the same event id and the event is delivered
