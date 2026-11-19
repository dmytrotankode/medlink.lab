# Spec Delta

## Purpose

Adds the in-app Guide module the zip project has: step-by-step instructions, presentations and an editor, opened from the application.

## ADDED Requirements

### Requirement: Instruction tree and player
A help button SHALL open a tree of instructions filtered by role, tenant and enabled modules; starting one SHALL go to its screen and lead through the steps. (Findings: RDQ-M1)

#### Scenario: Start from another screen
- **WHEN** a workstation instruction is started from the dashboard
- **THEN** the workstation opens with the first step highlighted

### Requirement: Editor and versions
Administrators SHALL build instructions in an editor and publish them as unchangeable versions; each user's progress SHALL be kept. (Findings: RDQ-M1)

#### Scenario: Published instruction
- **WHEN** an instruction is published
- **THEN** another user can find and complete it

### Requirement: Presentations
Instructions SHALL be presentable as presentations. (Findings: RDQ-M1)

#### Scenario: Presentation mode
- **WHEN** an instruction is opened as a presentation
- **THEN** its steps are shown in order
