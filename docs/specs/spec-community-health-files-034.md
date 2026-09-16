---
spec_id: community-health-files-034
title: Community Health Files
status: implemented
created: 2026-09-16
---

# Spec: Community Health Files (community-health-files-034)

## Purpose

Define the repository contribution health files: contribution guidelines, issue and PR templates, code owners, line-ending normalization, and CI enforcement of build/test/format conventions.

## Design

Migrated verbatim from `openspec/specs/community-health-files/spec.md` during the OpenSpec →
ArggonManager governance migration (2026-09-16); the retired OpenSpec tree is
archived under `backup/2026-09-16/openspec/`. This spec describes the
`community-health-files` capability in product behavior terms — requirements are normative
(SHALL) and expressed as Given/When/Then scenarios.

## Acceptance criteria

### Requirement: Contribution guidelines documented
The repository SHALL include a root `CONTRIBUTING.md` that documents how to contribute: conventional commit format, branch naming, the PR workflow, and the commands to build and test the project.

#### Scenario: Guidelines cover commit and branch conventions
- **WHEN** a contributor opens `CONTRIBUTING.md`
- **THEN** it SHALL document conventional commits (`feat:`, `fix:`, `chore:`...) and the `{devName}/issue-<N>-<slug>` branch naming convention

#### Scenario: Guidelines cover the PR workflow and local commands
- **WHEN** a contributor opens `CONTRIBUTING.md`
- **THEN** it SHALL describe the pull request workflow and list the commands to build (`dotnet build`) and test (`dotnet test`) the solution

### Requirement: Branches reference a GitHub issue
All development branches SHALL be named `{devName}/issue-<N>-<slug>`, where `<N>` is the GitHub issue number the branch implements.

#### Scenario: Branch created from an issue
- **WHEN** a developer starts work on a GitHub issue with number N
- **THEN** the branch SHALL be named `{devName}/issue-N-<slug>` regardless of the issue tag (feature, fix, redesign, etc.)

### Requirement: Line endings normalized
The repository SHALL normalize line endings so text files are stored as LF in the repository and checked out as CRLF on all platforms, matching the `.editorconfig` `end_of_line = crlf` rule; shell scripts SHALL remain LF.

#### Scenario: Text files checkout with CRLF
- **WHEN** a developer checks out a text file after `.gitattributes` is in effect
- **THEN** the working-tree file SHALL use CRLF line endings and the repository blob SHALL remain LF, with no diff churn between Windows and Linux developers

#### Scenario: Shell scripts checkout with LF
- **WHEN** a developer checks out a `*.sh` file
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

- [ ] Contribution guidelines documented — scenarios below stay green
- [ ] Branches reference a GitHub issue — scenarios below stay green
- [ ] Line endings normalized — scenarios below stay green
- [ ] GitHub issue templates available — scenarios below stay green
- [ ] Pull request template available — scenarios below stay green
- [ ] Code owners configured — scenarios below stay green
- [ ] CI enforces conventions on PRs to master — scenarios below stay green
- [ ] .github files tracked by git — scenarios below stay green

