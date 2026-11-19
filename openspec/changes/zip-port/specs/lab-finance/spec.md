# Spec Delta

## Purpose

Adds the finance functionality the zip project has: insurer pre-authorisation, cash registers and shifts with fiscal receipts, export to the MIS finance module, finance reports, external-lab invoices and evaluation, and fuller billing and client pages.

## ADDED Requirements

### Requirement: Pre-authorisation
A pre-authorisation (payer, patient, tests, amounts, number PA-yyMM) SHALL be requested, approved with letter number, validity and partial approval, rejected or cancelled with a reason, and applied to an order (payer, policy, letter, recalculation, expiry, partial cover), on its tab. (Findings: FQL-1, FQL-2, FQL-3, FQL-4)

#### Scenario: Partial approval applied
- **WHEN** an approval covering two of three tests is applied to the order
- **THEN** the third test is charged to the patient and totals are recomputed

### Requirement: Cash registers and shifts
Cash registers (fiscal mode NONE, RRO or PRRO, fiscal number, adapter) SHALL take payments only in an open shift; closing a shift SHALL take counted cash, be blocked while receipts are unfiscalized, and store a Z-report snapshot, on the "Каса і зміни" tab. (Findings: FQL-5, FQL-6, FQL-7, FQL-10)

#### Scenario: Payment without a shift
- **WHEN** a payment is made through a register with no open shift
- **THEN** the payment is refused

### Requirement: Fiscal receipts
A payment through a register SHALL create a fiscal receipt that can be confirmed with its number, marked failed and retried. (Findings: FQL-8)

#### Scenario: Confirm number
- **WHEN** a cashier confirms a pending receipt with its fiscal number
- **THEN** the receipt is fiscalized

### Requirement: Finance export
Charges SHALL be exported to the MIS finance module in packages that can be built, read, marked sent, confirmed or cancelled. (Findings: FQL-9)

#### Scenario: Second export
- **WHEN** a second package is built
- **THEN** it holds only charges not exported before

### Requirement: Finance reports
Reports SHALL give revenue by payer, program, service or point with payments by method, receivables with ageing (0-30, 31-60, 61-90, 90+) and patient debt, and margin net of send-out cost. (Findings: FQL-11, FQL-12, FQL-13)

#### Scenario: Ageing
- **WHEN** an invoice is 45 days unpaid
- **THEN** receivables list it in 31-60

### Requirement: Performer settlements
External-lab invoices SHALL be registered with lines, reconciled with send-out registries (five match statuses, unbilled items), discrepancies accepted, paid or cancelled, and summarised per performer. (Findings: FQL-14…FQL-17)

#### Scenario: Unreconciled payment
- **WHEN** an invoice with an open discrepancy is paid
- **THEN** payment is refused

### Requirement: Performer quality and evaluation
Partner quality metrics (TAT, on time, rejects, discrepancies) and a yearly supplier evaluation with scores, decision and metrics snapshot SHALL be available. (Findings: FQL-18, FQL-19)

#### Scenario: Evaluation saved
- **WHEN** a yearly evaluation is saved
- **THEN** it holds the scores, decision and the metrics at that time

### Requirement: Billing dictionary operations
Payers and price lists SHALL be deletable, or archived when used; packages SHALL have their own create, edit and delete; prices SHALL be updatable in bulk from CSV with dry run; negative prices SHALL be refused; the retail price SHALL fall back to the organization-service price. (Findings: FQL-20…FQL-25)

#### Scenario: Negative price
- **WHEN** a price of -10 is saved
- **THEN** the save is refused

### Requirement: Pricing and client pages
The pricing page SHALL create, edit and archive payers, price lists and packages, import prices, validate prices, confirm saves and guard unsaved changes; billing buttons SHALL follow the role; the clients page SHALL create, edit and archive clinics, toggle archived, download a sample registry CSV, disable the period act without orders; registry import SHALL accept more Ukrainian column names. (Findings: FQL-26, FQL-27, FQL-31…FQL-35, FQL-37)

#### Scenario: Unsaved changes
- **WHEN** a user leaves the pricing page with unsaved changes
- **THEN** they are asked to confirm
