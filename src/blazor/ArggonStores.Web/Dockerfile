FROM node:22-alpine AS tailwind-build
WORKDIR /src
COPY package*.json ./
RUN npm ci
COPY . .
RUN npm run build:css

FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY ArggonStores.Web.csproj .
RUN dotnet restore
COPY . .
COPY --from=tailwind-build /src/wwwroot/css/app.css ./wwwroot/css/app.css
RUN dotnet publish -c Release -o /app/publish

FROM nginx:alpine
COPY --from=build /app/publish/wwwroot /usr/share/nginx/html
COPY nginx.conf /etc/nginx/conf.d/default.conf

EXPOSE 80
CMD ["nginx", "-g", "daemon off;"]
