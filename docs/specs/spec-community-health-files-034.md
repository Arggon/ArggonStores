---
spec_id: community-health-files-034
title: Community Health Files
status: implemented
created: 2026-09-16
---

# Spec: Community Health Files (community-health-files-034)

## Purpose

New contributors need the contribution rules discoverable and enforced rather than tribal knowledge: contribution guidelines, issue/PR templates, code owners, line-ending normalization, and CI gates make every PR reviewable the same way. Scope: the repository health files under `.github/`, `CONTRIBUTING.md`, `.gitattributes`/`.editorconfig`, and the PR CI workflow. Invariant: the rules in the files match what CI and the tooling actually enforce — a documented convention that nothing checks is a defect.

## Synopsis

`CONTRIBUTING.md` documents the contribution workflow — work items under `tasks/`, conventional commits, branch naming via `arggon branch <id>` (or alternatively `{devName}/issue-<N>-<slug>`), PRs targeting `dev`, and the build/test commands. Issue templates (bug report and feature request forms with required fields, blank issues enabled) and a PR template with a review checklist live under `.github/`, and `.github/CODEOWNERS` requests `@Arggon @SebaRomeroX @shomsi94` as reviewers for every path. `.gitattributes` stores text files as LF and checks them out as CRLF on all platforms (`.sh` files stay LF), matching the `.editorconfig` `end_of_line = crlf` default. CI on PRs to `master` runs `dotnet build`, the test suites (with retry and coverage gate), and `dotnet format --verify-no-changes`; a failing step fails the PR.

## Acceptance criteria

### Requirement: Contribution guidelines documented
The repository SHALL include a root `CONTRIBUTING.md` that documents how to contribute: conventional commit format, branch naming, the PR workflow, and the commands to build and test the project.

#### Scenario: Guidelines cover commit and branch conventions
- **WHEN** a contributor opens `CONTRIBUTING.md`
- **THEN** it SHALL document conventional commits (`feat:`, `fix:`, `chore:`...) and branch naming that identifies the work item — `arggon branch <item-id>` as the primary mechanism, with `{devName}/issue-<N>-<slug>` as an accepted alternative

#### Scenario: Guidelines cover the PR workflow and local commands
- **WHEN** a contributor opens `CONTRIBUTING.md`
- **THEN** it SHALL describe the pull request workflow (PRs target `dev`) and list the commands to build (`dotnet build`) and test (`dotnet test`) the solution

### Requirement: Branches reference their work item
All development branches SHALL identify the work item they implement — via the `arggon branch <item-id>` naming derived from the claimed tracker item, or alternatively `{devName}/issue-<N>-<slug>` where `<N>` is the issue number.

#### Scenario: Branch created from a work item
- **WHEN** a developer starts work on a claimed work item or a GitHub issue with number N
- **THEN** the branch name SHALL make the item/issue identifiable (either the `arggon` item-id form or `{devName}/issue-N-<slug>`)

### Requirement: Line endings normalized
The repository SHALL normalize line endings so text files are stored as LF in the repository and checked out as CRLF on all platforms, matching the `.editorconfig` `end_of_line = crlf` rule; shell scripts SHALL remain LF.

#### Scenario: Text files checkout with CRLF
- **WHEN** a developer checks out a text file after `.gitattributes` is in effect
- **THEN** the working-tree file SHALL use CRLF line endings and the repository blob SHALL remain LF, with no diff churn between Windows and Linux developers

#### Scenario: Shell scripts checkout with LF
- **WHEN** a developer checks out a `*.sh` file (or `.githooks/` script)
- **THEN** the file SHALL use LF line endings regardless of platform

### Requirement: GitHub issue templates available
The repository SHALL provide issue templates: a bug report form with required fields (steps to reproduce, expected behavior, actual behavior, environment), a feature request form (problem statement, proposed solution, alternatives considered), and a template chooser that keeps blank issues enabled.

#### Scenario: Bug report form fields
- **WHEN** a contributor creates an issue from the bug report template
- **THEN** the form SHALL require steps to reproduce, expected behavior, actual behavior, and environment

#### Scenario: Feature request form fields
- **WHEN** a contributor creates an issue from the feature request template
- **THEN** the form SHALL require the problem statement, the proposed solution, and alternatives considered

#### Scenario: Blank issues remain available
- **WHEN** a contributor opens the new issue chooser
- **THEN** the "open a blank issue" option SHALL remain available (`blank_issues_enabled: true`)

### Requirement: Pull request template available
The repository SHALL provide a `PULL_REQUEST_TEMPLATE.md` with a checklist covering the related issue, description of changes, testing performed, and breaking changes.

#### Scenario: PR checklist rendered
- **WHEN** a contributor opens a new pull request
- **THEN** the PR description SHALL be pre-filled with a checklist covering related issue, description, testing, and breaking changes

### Requirement: Code owners configured
The repository SHALL define `CODEOWNERS` that auto-assigns reviewers by path for every area of the repository.

#### Scenario: Owners assigned for any path
- **WHEN** a pull request modifies files in any repository path
- **THEN** the review SHALL be requested from the owner list `@Arggon @SebaRomeroX @shomsi94`

### Requirement: CI enforces conventions on PRs to master
The repository SHALL run a CI workflow on pull requests targeting `master` that builds the solution, runs all tests, and verifies formatting with `dotnet format --verify-no-changes`.

#### Scenario: PR to master runs build, tests, and format check
- **WHEN** a pull request targets `master`
- **THEN** CI SHALL run `dotnet build`, `dotnet test`, and `dotnet format --verify-no-changes` and the PR SHALL fail if any step fails

### Requirement: .github files tracked by git
The `.gitignore` SHALL NOT exclude the `.github` directory files (workflow and issue templates), so every new community health file is committed and tracked.

#### Scenario: New .github YAML files are trackable
- **WHEN** a developer runs `git status` after adding `.github/workflows/ci.yml` or `.github/ISSUE_TEMPLATE/*.yml`
- **THEN** the files SHALL appear as untracked (not ignored)

### Verification checklist

- [ ] Contribution guidelines documented — `CONTRIBUTING.md` states conventional commits, the `arggon branch`/`{devName}/issue-N-slug` naming, the `dev`-targeting PR workflow, and `dotnet build`/`dotnet test`
- [ ] Branches reference their work item — every active branch name contains its tracker item id or `issue-<N>`
- [ ] Line endings normalized — `.gitattributes` declares `* text=auto eol=crlf` and `*.sh text eol=lf`; a fresh checkout shows CRLF text files and LF scripts
- [ ] GitHub issue templates available — `.github/ISSUE_TEMPLATE/bug-report.yml`, `feature-request.yml`, and `config.yml` exist with the required fields and `blank_issues_enabled: true`
- [ ] Pull request template available — `.github/PULL_REQUEST_TEMPLATE.md` covers related issue, description, testing, breaking changes
- [ ] Code owners configured — `.github/CODEOWNERS` maps every path to `@Arggon @SebaRomeroX @shomsi94`
- [ ] CI enforces conventions on PRs to master — `ci.yml` triggers on `pull_request` to `master` and runs build, tests, and format verification
- [ ] .github files tracked by git — `.gitignore` contains no rule matching `.github/`

*Migrated from `openspec/specs/community-health-files/spec.md` during the OpenSpec → ArggonManager governance migration (2026-09-16); retired OpenSpec tree archived under `backup/2026-09-16/openspec/`.*
