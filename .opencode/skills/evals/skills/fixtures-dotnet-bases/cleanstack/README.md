# Clean

Clean is an ASP.NET Core API for retail order intake backed by EF Core and PostgreSQL.
It exposes versioned order endpoints and is deployed as a digest-pinned container via GitHub Actions.

## Layout

- `src/Shared` - canonical shared DTOs
- `src/Domain` - domain entities
- `src/Infrastructure` - EF Core DbContext, order service, persistence
- `src/Api` - HTTP API, controllers, telemetry, reporting
- `benchmarks/Clean.Benchmarks` - BenchmarkDotNet harness
- `tests/Clean.Tests` - xUnit, Testcontainers, WebApplicationFactory, bUnit tests
- `tests/Clean.Architecture.Tests` - architecture boundary tests
