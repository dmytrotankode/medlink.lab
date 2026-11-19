# Spec Delta

## Purpose

Extends our eHealth exchange to what the zip project has: proxy and alternative modes, retries and clear errors, the user's eHealth sign-in, more referral lookups, the DiagnosticReport package, KEP signing and a sign queue, the outbox, annulment, specimens, conclusions and publication on signing.

## ADDED Requirements

### Requirement: Exchange modes and proxy
eHealth calls SHALL go through the MedLink proxy (ClientId / UserId headers, error envelope even on HTTP 200) or run in Mock, Replay or SDK mode, with each operation switchable. (Findings: EM-1, EM-2)

#### Scenario: Operation off
- **WHEN** an operation is switched off
- **THEN** it fails with a clear message without a network call

### Requirement: Retries and errors
Calls SHALL retry with backoff and a timeout, return typed errors with Ukrainian messages and the list of invalid fields, and the exchange log SHALL hide signed data, auth codes and tax numbers. (Findings: EM-3, EM-4, EM-5)

#### Scenario: Logged request
- **WHEN** a request with a tax number is logged
- **THEN** the tax number is hidden in the log

### Requirement: Asynchronous jobs
eHealth job links SHALL be read and waited for until the job finishes. (Findings: EM-7)

#### Scenario: Pending job
- **WHEN** a job is pending on the first read
- **THEN** it is read again until it finishes or times out

### Requirement: User eHealth sign-in
A user SHALL sign in to eHealth through a link and callback, refresh and sign out, with the status shown and a callback page. (Findings: EM-8)

#### Scenario: Status after sign-in
- **WHEN** the callback completes
- **THEN** the user's eHealth status shows signed in

### Requirement: Referral lookups
E-referrals SHALL be found by patient tax number (audited) and by eHealth id; lookup SHALL ask eHealth first and update the local copy (patient, program, status, quantities). (Findings: EM-9, EM-10, EM-11)

#### Scenario: Unknown locally
- **WHEN** a referral not in the local copy is looked up
- **THEN** it is found in eHealth and stored locally

### Requirement: Referral rules and counters
Checks SHALL cover nothing left to receive, taken by another facility and surname match; "use" SHALL run only with a program and wait for the job, "release" only if used; issued and remaining counters SHALL be shown; the journal "to" date SHALL include the whole day; an internal referral SHALL be accepted with only the referring doctor's name. (Findings: EM-12…EM-16)

#### Scenario: Nothing left to receive
- **WHEN** a referral with remaining quantity 0 is looked up
- **THEN** it is marked "already worked" and cannot be used

### Requirement: DiagnosticReport package
The DiagnosticReport package (observations, LOINC, units, ranges, roles, referral link, conclusion) SHALL be built and checked before signing. (Findings: EM-17)

#### Scenario: Missing LOINC
- **WHEN** an indicator has no LOINC code
- **THEN** the package check fails with that indicator named

### Requirement: KEP signing
The package SHALL be signed with KEP with a format check and the signer's DRFO matching the user, the signed file stored as .p7s; signing SHALL support workstation key, cloud KEP and Diia, and batch signing through a sign queue. (Findings: EM-18, EM-19, EM-20)

#### Scenario: Signer mismatch
- **WHEN** the signer's DRFO differs from the user's
- **THEN** signing is refused

### Requirement: Outbox
Submissions SHALL go through an outgoing queue with a background worker (send report, complete referral, cancel report, register specimen); the referral SHALL be completed only after the report is registered. (Findings: EM-21, EM-22)

#### Scenario: Complete waits for registration
- **WHEN** an order is released before its report is registered
- **THEN** the referral is not completed yet

### Requirement: Annulment
A sent report SHALL be annullable with a corrected copy created. (Findings: EM-23)

#### Scenario: Annul
- **WHEN** a registered report is annulled
- **THEN** it is marked annulled and a corrected copy can be prepared

### Requirement: Sending status and screen
Each order SHALL show its eHealth sending status (can send, annul, retry; sends and tasks), and a "Send to eHealth" screen SHALL list them. (Findings: EM-24, EM-25)

#### Scenario: Failed task retried
- **WHEN** a failed task is retried from the screen
- **THEN** it is queued again

### Requirement: Specimens and dictionaries
Specimens SHALL be registered in eHealth, and eHealth dictionaries and facility equipment SHALL be readable. (Findings: EM-26, EM-27)

#### Scenario: Specimen registered
- **WHEN** an order's specimens are submitted
- **THEN** each gets its eHealth id

### Requirement: Publication on signing
The clinic SHALL choose to open results to the patient at release or at signing; at signing, orders with an eHealth code SHALL stay hidden until the KEP signature; at release all verified tests SHALL open at once with one notification and an audit entry, reset on reopen; progressive release SHALL need a clinic-wide switch. (Findings: EM-28, EM-53, EM-54, EM-55)

#### Scenario: Release before signing
- **WHEN** publication at signing is set and an order with an eHealth code is released
- **THEN** the patient does not see its results until it is signed

### Requirement: Mock double
The eHealth mock SHALL support sessions, injected failures and pending-then-done jobs. (Findings: EM-29)

#### Scenario: Injected failure
- **WHEN** a failure is injected for the next submission
- **THEN** that submission fails as an eHealth error

### Requirement: Conclusions
Conclusion templates SHALL be managed on their page, and an order's conclusion SHALL be automatic, free text, from a template or from chosen results, with performer and interpreter, locked once sent. (Findings: EM-30, EM-31)

#### Scenario: Locked after sending
- **WHEN** the conclusion of a sent report is edited
- **THEN** the edit is refused
