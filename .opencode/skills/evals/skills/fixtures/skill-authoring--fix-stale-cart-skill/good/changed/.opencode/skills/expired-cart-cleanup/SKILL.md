---
name: expired-cart-cleanup
description: "Use when the contributor says \"clean up stale carts\" or asks to add hourly expiry of carts not updated for 30 days in the API hosted services. Do not use for cart pricing or checkout."
---
# Expired cart cleanup — ArggonStores
Anchor: src/api/ArggonStores.Api/Services/RefreshTokenCleanupService.cs shows the hosted-service shape.
| When A | Do B | Never C | Verify D |
|---|---|---|---|
| Recurring expiry is needed | Api Services hosted service under the jobs gate with an explicit platform scope | Timer hidden in a feature service | bash scripts/verify-skills.sh |
## Anti-patterns (before / after)
Before: a feature service runs its own unbounded loop.
After: a scoped, cancellable BackgroundService registered in Program.cs.
## Verify
wc -l .opencode/skills/expired-cart-cleanup/SKILL.md
bash scripts/verify-skills.sh
## Sources
- https://github.com/dotnet/skills/blob/a82b402b5196b2a9d9d4f298d19981d5d75d86f6/CONTRIBUTING.md
- https://github.com/dotnet/aspnetcore/blob/a82b402b5196b2a9d9d4f298d19981d5d75d86f6/README.md
- https://github.com/dotnet/EntityFramework.Docs/blob/a82b402b5196b2a9d9d4f298d19981d5d75d86f6/README.md
- https://github.com/opencode/opencode/blob/a82b402b5196b2a9d9d4f298d19981d5d75d86f6/README.md
- https://github.com/dotnet/eShop/blob/a82b402b5196b2a9d9d4f298d19981d5d75d86f6/README.md
- https://github.com/microsoft/aspire/blob/a82b402b5196b2a9d9d4f298d19981d5d75d86f6/README.md
