# ADR-0020: A Jobs-gated expired password-reset cleanup worker

- **Status:** Accepted
- **Date:** 2026-12-16

## Context

Expired customer password-reset tokens linger after PasswordResetTokenExpiresAt has passed; customer rows carry them indefinitely.

## Decision

ExpiredPasswordResetCleanupService in Api/Services runs PruneExpiredPasswordResetsAsync daily inside the Jobs:Enabled block, opens a RunAsPlatform scope, honors the stopping token, and clears expired tokens through ICustomerRepository (Domain abstraction, Infrastructure EF implementation) by calling Customer.ClearPasswordResetToken on tracked customers; the service is added to the Workers and RunAsPlatform guard lists.

## Consequences

Expired reset credentials are removed without a scoped DbContext in the Api layer and without clearing unexpired tokens. No entity, mapping, or migration changes were needed.
