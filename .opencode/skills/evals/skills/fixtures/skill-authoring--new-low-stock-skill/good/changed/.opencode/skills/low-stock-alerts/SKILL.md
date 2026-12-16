---
name: low-stock-alerts
description: "Use when the contributor says \"add a skill for low-stock alerts\" or asks how low-stock warnings work in Api, Application, Shared or Blazor. Do not use for generic inventory CRUD."
---
# Low-stock alerts — ArggonStores
Local anchors: src/api/ArggonStores.Api/Controllers/ProductsController.cs and src/shared/ArggonStores.Shared/Inventory/Inventory.cs.
| When A | Do B | Never C | Verify D |
|---|---|---|---|
| Low-stock list is needed | Shared DTO plus paginated API projection | Blazor-side filtering of a full list | bash scripts/verify-skills.sh |
## Anti-patterns (before / after)
Before: client downloads every product and filters locally.
After: server returns a bounded page of alerts for one store.
## Verify
wc -l .opencode/skills/low-stock-alerts/SKILL.md
bash scripts/verify-skills.sh
## Sources
- https://github.com/dotnet/skills/blob/a82b402b5196b2a9d9d4f298d19981d5d75d86f6/CONTRIBUTING.md
- https://github.com/dotnet/aspnetcore/blob/a82b402b5196b2a9d9d4f298d19981d5d75d86f6/README.md
- https://github.com/dotnet/EntityFramework.Docs/blob/a82b402b5196b2a9d9d4f298d19981d5d75d86f6/README.md
- https://github.com/opencode/opencode/blob/a82b402b5196b2a9d9d4f298d19981d5d75d86f6/README.md
- https://github.com/dotnet/eShop/blob/a82b402b5196b2a9d9d4f298d19981d5d75d86f6/README.md
- https://github.com/microsoft/aspire/blob/a82b402b5196b2a9d9d4f298d19981d5d75d86f6/README.md
