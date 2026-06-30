# ArggonStores

Grocery POS + e-commerce monorepo: .NET 10 API (Clean Architecture + Aspire), Blazor WASM POS + e-commerce.

## Prerequisites

- [.NET 10 SDK](https://dotnet.microsoft.com/en-us/download/dotnet/10.0)
- [Docker](https://docs.docker.com/engine/install/) (for PostgreSQL)
- Node.js 22+ (for Tailwind CSS rebuilds)

## Quick Start

```bash
dotnet restore src/api/ArggonStores.sln
export JWT_SECRET="ArggonStoresDev_SuperSecret_Key_For_JWT_2026_256bit_MinimumRequired"
dotnet run --project src/api/AppHost/AppHost.csproj
```

The Aspire Dashboard URL (with a unique login token) is printed in the console at startup — open it in your browser. PostgreSQL, the API, and Blazor POS are all managed automatically.

On first start, the API runs EF Core migrations and seeds demo data (admin / admin123).

## What Gets Started

| Resource | Description |
|----------|-------------|
| Aspire Dashboard | Orchestration UI, logs, traces |
| PostgreSQL 17 | Database (managed container) |
| .NET API | Backend (Clean Architecture) |
| Blazor WASM | POS + e-commerce frontend |

## Project Structure

```
src/
├── api/                    # .NET 10 solution (Clean Architecture)
│   ├── AppHost/            # Aspire orchestrator
│   ├── ArggonStores.Api/   # Controllers, middleware
│   ├── ArggonStores.Application/ # Use cases, services
│   ├── ArggonStores.Domain/# Entities, enums
│   ├── ArggonStores.Infrastructure/ # DbContext, migrations
│   └── ArggonStores.Tests/ # xUnit tests
└── blazor/
    └── ArggonStores.Web/   # Blazor WASM POS
```

## WSL2

If running from `/mnt/c/` (Windows filesystem), prefix commands with `sudo`:

```bash
sudo dotnet run --project src/api/AppHost/AppHost.csproj
```

## More Commands

```bash
dotnet test src/api                    # Run tests
dotnet ef migrations add Name          # Add migration (from Infrastructure/)
cd src/blazor/ArggonStores.Web && npm run build:css  # Rebuild Tailwind
```
