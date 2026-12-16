# Report templates — AUDIT.md, BACKLOG.md, GREENFIELD.md

Use these exact shapes. Replace angle-bracket placeholders with concrete values; never leave placeholder text in an emitted file.

## AUDIT.md

```markdown
# .NET bases audit — <project>

## Verdict table

| Base | Verdict | Primary evidence |
|---|---|---|
| B1 | FAIL | path:line — short reason |
| B2 | PARTIAL | path:line — short reason |
| B3 | PASS | path:line — short reason |
| B4 | FAIL | path:line — short reason |
| B5 | N/A | path:line — technology absent reason |
| B6 | PARTIAL | path:line — short reason |
| B7 | FAIL | path:line — short reason |

## Findings

### B1-01 <title> — Severity: Critical
- Evidence: `path:line` — <what the line shows>
- Impact: <what breaks or can regress>
- Remediation: <concrete change>

### B1-02 <title> — Severity: High
- Evidence: `path:line` — <what the line shows>
- Impact: <...>
- Remediation: <...>

### B2-01 <title> — Severity: High
- Evidence: `path:line` — <...>
- Impact: <...>
- Remediation: <...>

## Summary counts

PASS: 1, PARTIAL: 2, FAIL: 3, N/A: 1

## Unverified / open checks

- <check not run and why, or the exact line below>
- None — every criterion checked statically
```

Rules for the shapes above:

- Verdict table: exactly seven rows, one each `B1`..`B7`; verdict cell is exactly `PASS`, `PARTIAL`, `FAIL`, or `N/A`. Primary evidence carries at least one verified `path:line` and a short reason (or N/A reason).
- Findings: one `### <Base>-<NN> <title> — Severity: Critical|High|Medium|Low` subsection per finding, ordered by severity descending across all bases. Every non-PASS base has at least one finding; compliant controls are not findings. When every base is PASS or N/A, the Findings section body is exactly the line `No findings — every applicable sub-criterion met with evidence.` and no finding subsections.
- Summary counts line lists all four counts even when zero, in the form `PASS: n, PARTIAL: n, FAIL: n, N/A: n`.
- Unverified / open checks: list every check that could not run or was not run; never claim runtime proof that was not executed. When every criterion was checked statically and nothing remains open, include the explicit line `None — every criterion checked statically`.

## BACKLOG.md

```markdown
# Backlog — bring <project> to full compliance with the seven bases

## Phase 0 — <theme, e.g. stop corruption and fail-open security>

### BL-001 (B2) <title>
- Why: `path:line` evidence
- Remediation: concrete steps
- Acceptance criterion: the checkable command, grep, or test that proves done
- Effort/risk: S / low — <risk note>
- Depends on: BL-xxx / order note

### BL-002 (B7) <title>
- Why: `path:line` evidence
- Remediation: concrete steps
- Acceptance criterion: the checkable command, grep, or test that proves done
- Effort/risk: M / medium — <risk note>
- Depends on: BL-001

## Phase 1 — <theme, e.g. enforcement and gates>

### BL-003 (B1) <title>
- Why: `path:line` evidence
- Remediation: concrete steps
- Acceptance criterion: the checkable command, grep, or test that proves done
- Effort/risk: L / high — <risk note>
- Depends on: none
```

Rules:

- Group phases by risk reduction and effort (Phase 0 = highest risk/quickest containment, then later phases).
- Every non-PASS base and every non-PASS applicable sub-criterion has at least one item; item IDs are sequential `BL-001`, `BL-002`, ...
- No vague items: each item names `path:line` evidence, concrete remediation, a checkable command/grep/test acceptance criterion, effort/risk, and dependency.
- When every base is PASS or N/A, write exactly `No backlog items required` followed by the reason (for example `All seven bases PASS or N/A with evidence in AUDIT.md`) and no phases.

## GREENFIELD.md

```markdown
# .NET bases — greenfield scaffold

Default stack assumption: <ASP.NET Core API + EF Core + PostgreSQL + xUnit, no UI; or the stack the user named>. Target directory: <path>.

| Base | Satisfied by |
|---|---|
| B1 | <file paths: layer csproj files, Shared contract files, architecture test file, CI step> |
| B2 | <file paths: entity token config, concurrency retry helper, UnitOfWork, DbContext/migrations, CI pending-model step> |
| B3 | <file paths: Directory.Build.props, .editorconfig, CI format/deterministic steps> |
| B4 | <file paths: Program.cs telemetry registration, ActivitySource/Meter file, health endpoints, orchestrator probe wiring> |
| B5 | <file paths: benchmark project + file, allocation budget test, diagnostics runbook, JSON context/GeneratedRegex files> |
| B6 | <file paths: integration test fixture + tests, E2E test/project, coverage gate script/runsettings, TRX proof script/CI step; N/A note for strict UI isolation when no UI> |
| B7 | <file paths: versioning/ProblemDetails/FallbackPolicy registration, Dockerfile/compose digest pins, SBOM/attestation workflow, actionlint/checksum step, migration bundle deploy step> |
```

Rules:

- Seven rows, one each `B1`..`B7`, each listing concrete existing file paths (with the base's key line or command where useful).
- If a base has a genuinely absent technology (for example UI/bUnit strict isolation on a no-UI stack), state the N/A reason in that Base's cell rather than leaving a stub; never leave TODO placeholders.
