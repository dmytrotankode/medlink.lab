# Spec Delta

## Purpose

Keeps every laboratory record, including the records of the functionality taken from the zip project, inside exactly one tenant, so one installation can serve several laboratories without any of them seeing another's data.

## ADDED Requirements

### Requirement: Every new record belongs to one tenant
Every record of the added functionality (pathology, eHealth, MIS integration, finance, queue, partner portal, logistics, quality, dictionaries, reports, notifications, guide progress) SHALL carry the tenant it was created in, and a record without a tenant SHALL be rejected.

#### Scenario: Record created inside a tenant
- **WHEN** a user signed in to tenant A creates a pathology case, a queue ticket, a transport container or a calibration entry
- **THEN** the stored record belongs to tenant A

#### Scenario: Record without a tenant
- **WHEN** a write to a table of the added functionality is attempted with no current tenant
- **THEN** the write is rejected and nothing is stored

### Requirement: Records of another tenant are invisible
Reads of the added functionality SHALL return only records of the current tenant; a record of another tenant SHALL behave as if it does not exist.

#### Scenario: List across tenants
- **WHEN** tenants A and B both have cash shifts and critical alerts and a user of tenant A lists them
- **THEN** only tenant A's records are returned and totals count only tenant A's records

#### Scenario: Direct access to another tenant's record
- **WHEN** a user of tenant A requests, updates or deletes a record of tenant B by its id
- **THEN** the response is the same as for a record that does not exist and tenant B's record is unchanged

### Requirement: Isolation enforced by the database
Tenant isolation SHALL be enforced by the database for every new table, so a query without a tenant condition still returns only the current tenant's rows.

#### Scenario: Query without a tenant condition
- **WHEN** a query reads a new table without filtering by tenant, inside tenant A
- **THEN** only tenant A's rows are returned

### Requirement: Our organization and patient model
The added functionality SHALL use our tenants, divisions, tenant settings, tenant sequences and patients; the schema SHALL NOT gain `org_organization`, `org_department`, `lab_department_settings`, `lab_counter` or `mis_patient_card`.

#### Scenario: Case for a patient
- **WHEN** a pathology case, queue ticket or patient merge is created for a patient
- **THEN** it refers to that patient's record in our patient data of the same tenant

#### Scenario: Schema after the migrations
- **WHEN** the database is upgraded to the latest migration
- **THEN** none of those five tables exists

### Requirement: Numbers counted per tenant
Numbers the added functionality assigns (case numbers, container barcodes, receipt, act, export and pre-authorisation numbers, queue tickets) SHALL come from a sequence of the current tenant.

#### Scenario: First numbers in two tenants
- **WHEN** tenants A and B each register their first pathology case of the year
- **THEN** both get the first number of the year and neither changes the other's sequence

### Requirement: Seed data per tenant
Seed dictionaries of the added functionality SHALL be loaded into the tenant being seeded, and seeding one tenant SHALL NOT change another tenant's records.

#### Scenario: Seeding a second tenant
- **WHEN** tenant B is seeded after tenant A edited its units dictionary
- **THEN** tenant B gets the seed units and tenant A's edits are unchanged

### Requirement: Background work inside each tenant
Background work of the added functionality (eHealth outbox, MIS event delivery, notification sending, critical-alert escalation, daily statistics) SHALL process each tenant's records inside that tenant only.

#### Scenario: Escalation in two tenants
- **WHEN** tenants A and B each have an unconfirmed critical result past the escalation time
- **THEN** each escalation goes to its own tenant's head only

### Requirement: Key and link access inside one tenant
A request made with a partner key, a patient portal link or a public queue link SHALL work inside the one tenant the key or link belongs to.

#### Scenario: Partner key of tenant A
- **WHEN** a partner key issued in tenant A lists orders
- **THEN** only tenant A's orders that the key's partner may see are returned

### Requirement: Shared guide instructions
A guide instruction with no tenant SHALL be visible in every tenant; an instruction created for a tenant SHALL be visible only there.

#### Scenario: Shared and tenant instructions
- **WHEN** a shared instruction and one of tenant A exist and a user of tenant B opens the guide
- **THEN** tenant B sees the shared instruction and not tenant A's

### Requirement: Schema changed only by migrations
The schema SHALL be created and changed only by the project's EF migrations; starting the application SHALL NOT create, alter or drop tables.

#### Scenario: Start on an upgraded database
- **WHEN** the application starts on a database at the latest migration
- **THEN** no table or column is created, altered or dropped

#### Scenario: Rollback of one area's migration
- **WHEN** the newest area migration is rolled back
- **THEN** that area's tables and columns are removed and all other tables and rows are unchanged
