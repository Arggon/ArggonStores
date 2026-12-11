FROM node:25-alpine AS css
WORKDIR /web
COPY src/blazor/ArggonStores.Web/package.json src/blazor/ArggonStores.Web/package-lock.json ./
RUN npm ci
COPY src/blazor/ArggonStores.Web/ ./
RUN npm run build:css

FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

COPY Directory.Build.props Directory.Packages.props global.json nuget.config ./
COPY src/shared/ArggonStores.Shared/ArggonStores.Shared.csproj src/shared/ArggonStores.Shared/
COPY src/blazor/ArggonStores.Web/ArggonStores.Web.csproj src/blazor/ArggonStores.Web/

RUN dotnet restore src/blazor/ArggonStores.Web/ArggonStores.Web.csproj

COPY src/shared/ArggonStores.Shared/ src/shared/ArggonStores.Shared/
COPY src/blazor/ArggonStores.Web/ src/blazor/ArggonStores.Web/
COPY docs/es-AR/legal/ docs/es-AR/legal/
COPY --from=css /web/wwwroot/css/app.css src/blazor/ArggonStores.Web/wwwroot/css/app.css

RUN dotnet publish src/blazor/ArggonStores.Web/ArggonStores.Web.csproj -c Release -o /app/publish --no-restore

RUN cp "${NUGET_PACKAGES:-$HOME/.nuget/packages}"/microsoft.netcore.app.runtime.mono.browser-wasm/*/THIRD-PARTY-NOTICES.TXT /app/THIRD-PARTY-NOTICES.runtime-pack.txt

FROM nginx:1.31-alpine AS final
COPY src/blazor/ArggonStores.Web/docker/templates/ /etc/nginx/arggonstores/
COPY src/blazor/ArggonStores.Web/docker/entrypoint.sh /docker-entrypoint.d/40-arggonstores-config.sh
COPY --from=build /app/publish/wwwroot /usr/share/nginx/html
COPY --from=build /app/THIRD-PARTY-NOTICES.runtime-pack.txt /usr/share/arggonstores/THIRD-PARTY-NOTICES.runtime-pack.txt
RUN chmod +x /docker-entrypoint.d/40-arggonstores-config.sh && rm /etc/nginx/conf.d/default.conf

EXPOSE 8080
