FROM mcr.microsoft.com/dotnet/sdk:11.0 AS build
WORKDIR /src

COPY Directory.Build.props Directory.Packages.props global.json nuget.config ./
COPY aspire/ArggonStores.ServiceDefaults/ArggonStores.ServiceDefaults.csproj aspire/ArggonStores.ServiceDefaults/
COPY src/shared/ArggonStores.Shared/ArggonStores.Shared.csproj src/shared/ArggonStores.Shared/
COPY src/api/ArggonStores.Domain/ArggonStores.Domain.csproj src/api/ArggonStores.Domain/
COPY src/api/ArggonStores.Application/ArggonStores.Application.csproj src/api/ArggonStores.Application/
COPY src/api/ArggonStores.Infrastructure/ArggonStores.Infrastructure.csproj src/api/ArggonStores.Infrastructure/
COPY src/api/ArggonStores.Api/ArggonStores.Api.csproj src/api/ArggonStores.Api/

RUN dotnet restore src/api/ArggonStores.Api/ArggonStores.Api.csproj

COPY aspire/ArggonStores.ServiceDefaults/ aspire/ArggonStores.ServiceDefaults/
COPY src/shared/ArggonStores.Shared/ src/shared/ArggonStores.Shared/
COPY src/api/ src/api/
COPY docs/legal/ docs/legal/

RUN dotnet publish src/api/ArggonStores.Api/ArggonStores.Api.csproj -c Release -o /app/publish --no-restore \
    && mkdir -p /var/lib/arggonstores/dataprotection-keys

FROM busybox:musl AS healthcheck
RUN mkdir /healthcheck \
    && cp /bin/busybox /healthcheck/busybox \
    && ln -s /usr/bin/busybox /healthcheck/wget

FROM mcr.microsoft.com/dotnet/aspnet:11.0-resolute-chiseled-extra AS final
WORKDIR /app

COPY --from=build /app/publish ./
COPY --from=build --chown=app:app /var/lib/arggonstores /var/lib/arggonstores
COPY --from=healthcheck /healthcheck/ /usr/bin/

USER app
ENV ASPNETCORE_URLS=http://+:8080 \
    DOTNET_gcServer=0
EXPOSE 8080

ENTRYPOINT ["dotnet", "ArggonStores.Api.dll"]
