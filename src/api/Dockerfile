FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

# Copy solution and project files
COPY src/api/ArggonStores.sln ./
COPY src/api/ArggonStores.Domain/ArggonStores.Domain.csproj ./ArggonStores.Domain/
COPY src/api/ArggonStores.Application/ArggonStores.Application.csproj ./ArggonStores.Application/
COPY src/api/ArggonStores.Infrastructure/ArggonStores.Infrastructure.csproj ./ArggonStores.Infrastructure/
COPY src/api/ArggonStores.Api/ArggonStores.Api.csproj ./ArggonStores.Api/
COPY src/blazor/ArggonStores.Web/ArggonStores.Web.csproj ./ArggonStores.Web/

# Restore dependencies
RUN dotnet restore ArggonStores.Api/ArggonStores.Api.csproj

# Copy source code
COPY src/api/ArggonStores.Domain/ ./ArggonStores.Domain/
COPY src/api/ArggonStores.Application/ ./ArggonStores.Application/
COPY src/api/ArggonStores.Infrastructure/ ./ArggonStores.Infrastructure/
COPY src/api/ArggonStores.Api/ ./ArggonStores.Api/
COPY src/blazor/ArggonStores.Web/ ./ArggonStores.Web/

# Publish
WORKDIR /src/ArggonStores.Api
RUN dotnet publish -c Release -o /app/publish

# Final stage
FROM mcr.microsoft.com/dotnet/aspnet:10.0
WORKDIR /app
COPY --from=build /app/publish .
USER app
HEALTHCHECK --interval=30s --timeout=3s --start-period=10s --retries=3 \
  CMD curl --fail http://localhost:5000/health/live || exit 1
ENTRYPOINT ["dotnet", "ArggonStores.Api.dll"]
