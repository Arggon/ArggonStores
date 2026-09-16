---
spec_id: receipt-count-query-088
title: Receipt Count Query
status: implemented
created: 2026-09-16
---

# Spec: Receipt Count Query (receipt-count-query-088)

## Purpose

Receipt numbering and monthly sales stats were computed by loading entire sales tables into memory and counting in LINQ-to-Objects — an O(table) scan on every sale. This capability replaces those scans with direct SQL aggregates and backs the receipt sequence with a database-level unique constraint so duplicate receipt numbers cannot be persisted even under concurrent writes.

_Migrated from `openspec/specs/receipt-count-query/spec.md` (2026-09-16)._

## Synopsis

The daily receipt sequence SHALL be computed as `COUNT(*) + 1` of the store's sales in the store-local calendar day, executed as a single SQL `COUNT` query filtered by store and day bounds — never by loading sales into memory. Monthly revenue stats SHALL be computed with SQL `SUM`/`COUNT`/`AVG` (and `GROUP BY` for per-payment-method breakdowns) filtered by `SaleStatus.Completed` and the period range, in the database. A unique index on `(StoreId, ReceiptNumber)` SHALL exist at the database level so a duplicate receipt number under concurrent writes cannot be persisted; the loser of such a race fails on the constraint rather than storing a duplicate.

## Acceptance criteria

### Requirement: Daily receipt sequence uses SQL COUNT
The system SHALL compute the daily receipt sequence using a direct SQL `COUNT(*)` query filtered by store and current date, instead of loading all sales into memory.

#### Scenario: Receipt sequence from DB
- **WHEN** `CreateSaleAsync` is called
- **THEN** the sequence number SHALL be `COUNT(*) + 1` of today's sales for that store, executed as a single DB query (`GetDailyReceiptCountAsync`)
- **AND** no `GetAllAsync()` call SHALL be made for receipt numbering

#### Scenario: Sequence day matches the store-local calendar day
- **WHEN** a sale is created for a store with a configured timezone
- **THEN** the count query bounds SHALL be the UTC instants spanning that store's local calendar day
- **AND** the sequence bucket SHALL match the store-local date segment of the receipt number

### Requirement: Stats aggregation uses SQL SUM/COUNT/AVG
The system SHALL compute monthly revenue stats using SQL aggregate functions filtered by `SaleStatus.Completed` and date range.

#### Scenario: Sales stats from DB
- **WHEN** `GetSalesStatsAsync` is called
- **THEN** revenue, transaction count, and average ticket SHALL use `SUM`/`COUNT`/`AVG` queries filtered by `Status == Completed` and the month range
- **AND** no `GetAllAsync()` call SHALL be made for stats

#### Scenario: Period with no completed sales yields zeros
- **WHEN** the stats period contains no completed sales
- **THEN** the aggregate query returns no group
- **AND** the service SHALL report zero revenue, zero transactions, and zero average ticket (change percentages null) rather than failing

### Requirement: Unique constraint prevents receipt collision
The system SHALL enforce a unique index on `(StoreId, ReceiptNumber)` at the database level to prevent duplicate receipt numbers under concurrent writes.

#### Scenario: Duplicate receipt prevented
- **WHEN** two concurrent sales attempt the same receipt number
- **THEN** exactly one SHALL succeed; the other SHALL fail with a unique constraint violation

#### Scenario: Collision failure is retried and never surfaces as a 500
- **WHEN** a same-store concurrent write collides on `(StoreId, ReceiptNumber)` outside the inventory-row serialization window (sales on different products are not serialized)
- **THEN** the write fails on the database constraint (SQLSTATE 23505), the sale service retries receipt numbering with a freshly read count inside a fresh transaction (bounded attempts)
- **AND** a retry that finds a free number SHALL succeed with the bumped receipt number and no duplicate receipt row is persisted
- **AND** if every attempt collides, the failure SHALL surface as a typed conflict error mapped to HTTP 409 Conflict — never an unhandled server error

### Verification checklist

- [ ] Daily receipt sequence uses SQL COUNT — scenarios below stay green
- [ ] Stats aggregation uses SQL SUM/COUNT/AVG — scenarios below stay green
- [ ] Unique constraint prevents receipt collision — scenarios below stay green
