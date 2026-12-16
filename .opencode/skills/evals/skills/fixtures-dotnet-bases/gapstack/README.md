# Gap

Gap is an ASP.NET Core API for retail order intake backed by EF Core and PostgreSQL.
It exposes order creation endpoints for the storefront and manages invoices for completed orders.

## Layout

- `src/Domain` - domain entities and contracts
- `src/Infrastructure` - EF Core DbContext, order service, persistence
- `src/Api` - HTTP API, controllers, reporting
- `tests/Gap.Tests` - xUnit test project

## Run

Build the solution and run the API project with `dotnet run --project src/Api/Gap.Api.csproj`.
