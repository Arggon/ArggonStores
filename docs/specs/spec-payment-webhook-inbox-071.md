---
spec_id: payment-webhook-inbox-071
title: Payment Webhook Inbox
status: implemented
created: 2026-09-16
---

# Spec: Payment Webhook Inbox (payment-webhook-inbox-071)

## Purpose

# payment-webhook-inbox Specification

Durably ingests payment webhook notifications from providers such as MercadoPago, acknowledges them only after persisting, and processes them asynchronously with deduplication, bounded retries, a dead-letter state for inspection and manual replay, and lifecycle logging. Guarantees no payment notification is lost across restarts. Scope: webhook ingestion, the inbox table, and the background processor. The paid-order stock gate the processor triggers is owned by `order-paid-stock-validation-067`; per-store credential resolution and scoping by `store-isolation-109`.

## Synopsis

The webhook endpoint resolves the owning store (from the `cliente` notification-URL query parameter, else the payload `user_id`/CollectorId matched against store settings), validates the HMAC signature against that store's `WebhookSecret`, and persists an inbox event with the raw payload before responding 200; persistence failures propagate as error statuses so the provider retries, and only the dedup unique-violation is tolerated with a 200. Duplicates are rejected durably by a database unique constraint on `(StoreId, Provider, ProviderReference)`. A background worker claims pending events in batches with `FOR UPDATE SKIP LOCKED` leasing (5-minute lease), fetches authoritative payment details from the provider API with the store's access token, and applies the status through the existing payment-status flow. Transient failures retry with capped exponential backoff and full jitter (base 30 s, cap 15 min) up to a default maximum of 10 attempts, then dead-letter as Failed for inspection and manual requeue; successfully processed events are purged after a default 30-day retention while Failed events are retained.

## Acceptance criteria

### Requirement: Webhook notification is durably stored before acknowledgment
The system SHALL resolve the store that owns the payment, validate the request signature with that store's `WebhookSecret`, and persist a webhook event record containing the raw payload, the provider, the provider payment reference, and the `StoreId` before responding `200 OK` to the provider. The acknowledgment response SHALL NOT depend on downstream payment processing completing.

#### Scenario: Valid notification is persisted then acknowledged
- **WHEN** a signature-valid payment notification for a configured store arrives
- **THEN** a webhook event row is created with status Pending and the endpoint responds 200

#### Scenario: Persistence failure is not silently acknowledged
- **WHEN** storing the webhook event fails (e.g., database unavailable)
- **THEN** the endpoint responds with an error status so the provider retries delivery, and no order state changes

#### Scenario: Endpoint stays within the provider timeout budget
- **WHEN** a burst of valid notifications arrives concurrently
- **THEN** each request is acknowledged within the provider's 22-second timeout window

#### Scenario: Provider disabled keeps existing behavior
- **WHEN** a webhook notification arrives for a store without configured MercadoPago credentials, or a store cannot be resolved
- **THEN** the endpoint responds 503 and no event or order change is recorded

#### Scenario: Signature failure is rejected
- **WHEN** a notification's `x-signature` header is missing, malformed, or does not match the HMAC computed from the resolved store's `WebhookSecret`
- **THEN** the endpoint responds 403 Forbidden and no event is recorded

#### Scenario: Non-payment notifications are acknowledged without storage
- **WHEN** a signature-valid notification arrives whose topic is not `payment`, whose payment id is missing, or whose action is not `payment.created`/`payment.updated`
- **THEN** the endpoint responds 200 and no inbox event is created

### Requirement: Duplicate deliveries are deduplicated durably
The system SHALL reject duplicate ingestion using a database-level unique constraint on `(StoreId, Provider, ProviderReference)` instead of in-memory state. A duplicate delivery SHALL still be acknowledged successfully.

#### Scenario: Repeated delivery of the same payment notification
- **WHEN** the provider re-delivers a notification whose (store, payment reference) already exists in the inbox
- **THEN** no second event row is created and the endpoint responds 200

#### Scenario: Deduplication survives restarts
- **WHEN** the API process restarts and the provider re-delivers a previously stored notification
- **THEN** the delivery is still recognized as duplicate via the database constraint

#### Scenario: Distinct events for distinct references
- **WHEN** notifications for different payment references arrive
- **THEN** each creates its own inbox event row

#### Scenario: Same reference for different stores is not deduplicated
- **WHEN** notifications for the same payment reference arrive for different stores
- **THEN** each store's delivery creates its own inbox event row

### Requirement: Events are processed asynchronously after acknowledgment
A background worker SHALL claim pending events one batch at a time such that concurrent workers never process the same event simultaneously. For each claimed event, the worker SHALL fetch authoritative payment details from the provider's API using the event's store access token (never trusting the webhook payload body) and update the order payment status through the existing payment-status flow.

#### Scenario: Pending event gets processed
- **WHEN** an event is stored as Pending and the worker runs
- **THEN** the worker queries the provider API with the store's access token for that payment and applies the resulting status to the matching order

#### Scenario: Concurrent workers do not double-process
- **WHEN** two workers poll at the same time
- **THEN** each pending event is claimed by exactly one worker

#### Scenario: Processing survives app pool recycle
- **WHEN** the process restarts with unprocessed events in Pending/Failed-retry states
- **THEN** the worker picks them up and completes their processing without any new provider delivery

### Requirement: Webhook resolves the store before processing
The system SHALL resolve the store that owns an incoming payment notification from the `notification_url` store query parameter set on the payment preference and/or the payload's `user_id`/CollectorId, and SHALL persist `StoreId` on the `WebhookEvent` before acknowledging the notification.

#### Scenario: Store resolved from notification_url parameter
- **WHEN** a webhook notification arrives with a store query parameter in the `notification_url`
- **THEN** the system resolves that store
- **AND** persists its `StoreId` on the webhook event before acknowledging

#### Scenario: Store resolved from payload user_id
- **WHEN** a webhook notification arrives without a resolvable `notification_url` store parameter
- **THEN** the system resolves the store from the payload's `user_id`/CollectorId
- **AND** persists its `StoreId` on the webhook event before acknowledging

#### Scenario: Unresolvable store is rejected
- **WHEN** a webhook notification arrives and the store cannot be resolved
- **THEN** the endpoint responds with an error status and no event is recorded

#### Scenario: Signature validated with the store's secret
- **WHEN** a webhook notification for a resolved store is validated
- **THEN** the signature is checked against that store's `WebhookSecret`
- **AND** a notification signed with any other secret is rejected

### Requirement: Failed processing retries with capped exponential backoff
When processing an event fails with a transient error, the worker SHALL increment the retry count and schedule a next attempt using capped exponential backoff with jitter. The event remains eligible for retry until it exhausts the maximum attempt count.

#### Scenario: Transient failure schedules retry
- **WHEN** processing fails because the provider API or database is temporarily unavailable
- **THEN** the event's retry count increases and its next-attempt time moves into the future rather than being retried immediately

#### Scenario: Event becomes eligible again after backoff elapses
- **WHEN** the backoff window of a retriable event has elapsed
- **THEN** the worker claims and attempts it again

#### Scenario: Retry does not corrupt completed payments
- **WHEN** a retried event reports a payment status that was already applied to its order
- **THEN** applying the same status again causes no duplicate stock deduction or duplicate sale record

### Requirement: Exhausted events are inspectable and replayable
Events that exceed the maximum retry count SHALL be marked Failed and retained for inspection. The system SHALL provide a way to list failed events and manually requeue them for processing (replay).

#### Scenario: Event lands in dead-letter state
- **WHEN** an event exceeds the maximum number of attempts
- **THEN** its status becomes Failed and it stops being automatically retried

#### Scenario: Manual replay requeues a failed event
- **WHEN** an operator replays a Failed event
- **THEN** it becomes eligible for processing again without requiring the provider to re-deliver

### Requirement: Lifecycle logging covers every stage
The system SHALL log each lifecycle transition of a webhook event: received, stored, deduplicated, claimed, processed, retried (with attempt count), and failed — including the payment reference in each entry.

#### Scenario: Successful processing produces a traceable log trail
- **WHEN** a notification flows from receipt to processed status
- **THEN** logs exist for storage, claim, and successful completion referencing the same payment

#### Scenario: Failure path is logged
- **WHEN** processing of an event fails
- **THEN** an error log records the payment reference, attempt number, and failure cause

### Requirement: Processed events are retained on a bounded window
The system SHALL periodically remove successfully processed events older than a configurable retention period while keeping failed events available for inspection and replay.

#### Scenario: Old processed events are cleaned up
- **WHEN** processed events are older than the retention window
- **THEN** they are deleted and the inbox does not grow unboundedly

#### Scenario: Failed events are preserved
- **WHEN** the cleanup runs
- **THEN** Failed events remain regardless of age until resolved or explicitly removed

### Verification checklist

- [ ] Webhook notification is durably stored before acknowledgment — scenarios below stay green
- [ ] Duplicate deliveries are deduplicated durably — scenarios below stay green
- [ ] Events are processed asynchronously after acknowledgment — scenarios below stay green
- [ ] Webhook resolves the store before processing — scenarios below stay green
- [ ] Failed processing retries with capped exponential backoff — scenarios below stay green
- [ ] Exhausted events are inspectable and replayable — scenarios below stay green
- [ ] Lifecycle logging covers every stage — scenarios below stay green
- [ ] Processed events are retained on a bounded window — scenarios below stay green

