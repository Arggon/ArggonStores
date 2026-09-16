---
spec_id: infrastructure-docs-update-053
title: Infrastructure Docs Update
status: implemented
created: 2026-09-16
---

# Spec: Infrastructure Docs Update (infrastructure-docs-update-053)

## Purpose

# Documentation Update

Remove all React/deprecated-frontend references from project documentation and specification files. Documentation SHALL accurately reflect the single-frontend (Blazor WASM) architecture.

## Design

Migrated verbatim from `openspec/specs/infrastructure/docs-update.md` during the OpenSpec →
ArggonManager governance migration (2026-09-16); the retired OpenSpec tree is
archived under `backup/2026-09-16/openspec/`. This spec describes the
`infrastructure-docs-update` capability in product behavior terms — requirements are normative
(SHALL) and expressed as Given/When/Then scenarios.

## Acceptance criteria

### Requirement: Update root AGENTS.md

The root AGENTS.md file SHALL be updated to remove all React-specific content: Tech Stack, Architecture tree, WHERE TO LOOK, CODE MAP, CONVENTIONS, ANTI-PATTERNS, UNIQUE STYLES, COMMANDS, and NOTES sections.

#### Scenario: No React mentions in AGENTS.md
- **GIVEN** the updated AGENTS.md
- **WHEN** I search case-insensitively for "react"
- **THEN** zero matches are found

#### Scenario: Architecture tree shows single frontend
- **GIVEN** the updated AGENTS.md
- **WHEN** I read the Architecture section
- **THEN** the tree shows src/api/ and src/blazor/ but NOT src/web/

#### Scenario: Commands section has no React commands
- **GIVEN** the updated AGENTS.md
- **WHEN** I read the COMMANDS section
- **THEN** no npm/bun/vite commands are listed

### Requirement: Update openspec orchestration spec

The file openspec/specs/orchestration/spec.md SHALL be updated to remove all React/Vite references.

#### Scenario: No React/Vite mentions in orchestration spec
- **GIVEN** the updated orchestration spec
- **WHEN** I search for React, Vite, or AddViteApp
- **THEN** zero matches are found

#### Scenario: Scenarios reference only Blazor frontend
- **GIVEN** the updated orchestration spec
- **WHEN** I read the frontend-related scenarios
- **THEN** they reference only Blazor WASM POS

### Requirement: Update spec/config.yaml context

The spec/config.yaml context block SHALL be updated to remove the line about the deprecated React frontend.

#### Scenario: No deprecated/React references in config
- **GIVEN** the updated spec/config.yaml
- **WHEN** I search for "react" or "deprecated"
- **THEN** zero matches are found

#### Scenario: Context accurately describes active stack
- **GIVEN** the updated spec/config.yaml
- **WHEN** I read the context block
- **THEN** it describes .NET 10, Blazor WASM, and Tailwind CSS v4 with no mention of React

### Requirement: Preserve historical archives

Historical files in spec/archive/, openspec/changes/archive/, .omo/plans/, and similar historical directories SHALL NOT be modified. These contain references to the React frontend as historical context and MUST remain intact.

#### Scenario: Archive files unchanged
- **GIVEN** the repository
- **WHEN** I check spec/archive/ and openspec/changes/archive/
- **THEN** files containing React references still exist unmodified

### Verification checklist

- [ ] Update root AGENTS.md — scenarios below stay green
- [ ] Update openspec orchestration spec — scenarios below stay green
- [ ] Update spec/config.yaml context — scenarios below stay green
- [ ] Preserve historical archives — scenarios below stay green

