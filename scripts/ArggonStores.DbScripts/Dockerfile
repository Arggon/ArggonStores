FROM mcr.microsoft.com/dotnet/sdk:11.0 AS build
WORKDIR /src

COPY Directory.Build.props Directory.Packages.props global.json nuget.config ./
COPY aspire/ArggonStores.ServiceDefaults/ArggonStores.ServiceDefaults.csproj aspire/ArggonStores.ServiceDefaults/
COPY src/shared/ArggonStores.Shared/ArggonStores.Shared.csproj src/shared/ArggonStores.Shared/
COPY src/api/ArggonStores.Domain/ArggonStores.Domain.csproj src/api/ArggonStores.Domain/
COPY src/api/ArggonStores.Application/ArggonStores.Application.csproj src/api/ArggonStores.Application/
COPY src/api/ArggonStores.Infrastructure/ArggonStores.Infrastructure.csproj src/api/ArggonStores.Infrastructure/
COPY scripts/ArggonStores.DbScripts/ArggonStores.DbScripts.csproj scripts/ArggonStores.DbScripts/

RUN dotnet restore scripts/ArggonStores.DbScripts/ArggonStores.DbScripts.csproj

COPY aspire/ArggonStores.ServiceDefaults/ aspire/ArggonStores.ServiceDefaults/
COPY src/shared/ src/shared/
COPY src/api/ src/api/
COPY scripts/ArggonStores.DbScripts/ scripts/ArggonStores.DbScripts/
COPY docs/legal/ docs/legal/

RUN dotnet publish scripts/ArggonStores.DbScripts/ArggonStores.DbScripts.csproj -c Release -o /app/publish --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:10.0-noble-chiseled-extra AS final
WORKDIR /app

COPY --from=build /app/publish ./

USER app

ENTRYPOINT ["dotnet", "ArggonStores.DbScripts.dll"]
