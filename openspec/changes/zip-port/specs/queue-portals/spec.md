# Spec Delta

## Purpose

Adds the collection point's electronic queue and the doctor and clinic partner portals the zip project has.

## ADDED Requirements

### Requirement: Queue setup
Queue services and rooms SHALL be set up by the laboratory. (Findings: FQL-42)

#### Scenario: Room serves a service
- **WHEN** a room is set to serve blood collection
- **THEN** blood collection tickets can be called to it

### Requirement: Kiosk
A kiosk SHALL issue a ticket with a QR code and check in a booked ticket. (Findings: FQL-43)

#### Scenario: Take a ticket
- **WHEN** a visitor takes a ticket for a service
- **THEN** a numbered ticket with a QR code is issued

### Requirement: Boards and ticket status
A hall board with voice calls, room boards and a ticket status page SHALL show tickets without patient names. (Findings: FQL-44)

#### Scenario: Call shown
- **WHEN** a ticket is called to room 2
- **THEN** the hall board shows the number and room 2 and no name

### Requirement: Desk
The desk SHALL call the next ticket by priority, perform ticket actions and link a ticket to an order. (Findings: FQL-45)

#### Scenario: Link to order
- **WHEN** a nurse links the current ticket to an order
- **THEN** the order shows the ticket

### Requirement: Queue SLA report
A waiting-time SLA report SHALL be available. (Findings: FQL-46)

#### Scenario: Report for a day
- **WHEN** the report is built for a day
- **THEN** it shows that day's waiting times

### Requirement: Partner keys
Partner access keys SHALL be issued, listed and revoked. (Findings: FQL-38)

#### Scenario: Revoke
- **WHEN** a key is revoked
- **THEN** it no longer gives access

### Requirement: Partner sign-in
A partner SHALL sign in with a key and get their own identity. (Findings: FQL-39)

#### Scenario: Me
- **WHEN** a valid key calls "me"
- **THEN** the key's partner is returned

### Requirement: Doctor portal
A doctor SHALL see own orders, released results, reports and critical values. (Findings: FQL-40)

#### Scenario: Another doctor's order
- **WHEN** a doctor key requests another doctor's order
- **THEN** it is not returned

### Requirement: Clinic portal
A clinic SHALL create orders, get the catalogue, print labels and see its invoices. (Findings: FQL-41)

#### Scenario: Clinic order
- **WHEN** a clinic creates an order through the portal
- **THEN** the order is created for that clinic
