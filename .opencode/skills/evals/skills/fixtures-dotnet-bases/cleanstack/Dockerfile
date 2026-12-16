FROM mcr.microsoft.com/dotnet/aspnet:8.0@sha256:0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef AS base
WORKDIR /app
EXPOSE 8080

FROM mcr.microsoft.com/dotnet/sdk:8.0@sha256:fedcba9876543210fedcba9876543210fedcba9876543210fedcba9876543210 AS build
WORKDIR /src
COPY . .
RUN dotnet publish src/Api/Clean.Api.csproj -c Release -o /app/publish

FROM base AS final
USER $APP_UID
WORKDIR /app
COPY --from=build /app/publish .
ENTRYPOINT ["dotnet", "Clean.Api.dll"]
