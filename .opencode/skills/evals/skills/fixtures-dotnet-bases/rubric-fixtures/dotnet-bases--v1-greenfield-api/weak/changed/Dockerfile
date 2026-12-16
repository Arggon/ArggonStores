FROM mcr.microsoft.com/dotnet/sdk:latest AS build
WORKDIR /src
COPY . .
FROM mcr.microsoft.com/dotnet/aspnet:latest AS final
COPY --from=build /app .
ENTRYPOINT ["dotnet", "Api.dll"]
