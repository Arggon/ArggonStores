---
spec_id: receipt-count-query-088
title: Receipt Count Query
status: implemented
created: 2026-09-16
---

# Spec: Receipt Count Query (receipt-count-query-088)

## Purpose

Eliminate in-memory scans for receipt numbering and stats aggregation by using direct SQL aggregate queries and a database-level unique constraint.

## Design

Migrated verbatim from `openspec/specs/receipt-count-query/spec.md` during the OpenSpec →
ArggonManager governance migration (2026-09-16); the retired OpenSpec tree is
archived under `backup/2026-09-16/openspec/`. This spec describes the
`receipt-count-query` capability in product behavior terms — requirements are normative
(SHALL) and expressed as Given/When/Then scenarios.

## Acceptance criteria

### Requirement: Daily receipt sequence uses SQL COUNT
The system SHALL compute the daily receipt sequence using a direct SQL `COUNT(*)` query filtered by store and current date, instead of loading all sales into memory.

#### Scenario: Receipt sequence from DB
- **WHEN** `CreateSaleAsync` is called
- **THEN** the sequence number SHALL be `COUNT(*) + 1` of today's sales for that store, executed as a single DB query
- **AND** no `GetAllAsync()` call SHALL be made for receipt numbering

### Requirement: Stats aggregation uses SQL SUM/COUNT/AVG
The system SHALL compute monthly revenue stats using SQL aggregate functions filtered by `SaleStatus.Completed` and date range.

#### Scenario: Sales stats from DB
- **WHEN** `GetSalesStatsAsync` is called
- **THEN** revenue, transaction count, and average ticket SHALL use `SUM`/`COUNT`/`AVG` queries filtered by `Status == Completed` and the month range
- **AND** no `GetAllAsync()` call SHALL be made for stats

### Requirement: Unique constraint prevents receipt collision
The system SHALL enforce a unique index on `(StoreId, ReceiptNumber)` at the database level to prevent duplicate receipt numbers under concurrent writes.

#### Scenario: Duplicate receipt prevented
- **WHEN** two concurrent sales attempt the same receipt number
- **THEN** exactly one SHALL succeed; the other SHALL fail with a unique constraint violation

### Verification checklist

- [ ] Daily receipt sequence uses SQL COUNT — scenarios below stay green
- [ ] Stats aggregation uses SQL SUM/COUNT/AVG — scenarios below stay green
- [ ] Unique constraint prevents receipt collision — scenarios below stay green

