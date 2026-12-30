# The store API (Store.Api) for the cloud server (T-71, D86). Built by .github/workflows/deploy.yml from the backend folder.
# The same image runs the one-time "--migrate" command before each start (see deploy/docker-compose.yml).

# The same SDK as global.json and CI, so the build (warnings are errors) behaves the same everywhere.
FROM mcr.microsoft.com/dotnet/sdk:10.0.405 AS build
WORKDIR /src
# The project files first, so the package restore is cached while only the code changes.
COPY Directory.Build.props ./
COPY src/Store.Api/Store.Api.csproj src/Store.Api/
COPY src/Store.BL/Store.BL.csproj src/Store.BL/
COPY src/Store.DAL/Store.DAL.csproj src/Store.DAL/
RUN dotnet restore src/Store.Api/Store.Api.csproj
COPY src/ src/
RUN dotnet publish src/Store.Api/Store.Api.csproj --configuration Release --no-restore --output /app

FROM mcr.microsoft.com/dotnet/aspnet:10.0.16
LABEL org.opencontainers.image.source=https://github.com/tamarmargi/FurnitureStore
WORKDIR /app
COPY --from=build /app .
ENV ASPNETCORE_HTTP_PORTS=8080
EXPOSE 8080
# The non-root user that the .NET images provide.
USER $APP_UID
ENTRYPOINT ["dotnet", "Store.Api.dll"]
