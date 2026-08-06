# Stage 1: Build
FROM mcr.microsoft.com/dotnet/sdk:8.0 AS build
WORKDIR /src

# Copy solution and project files first (for layer caching)
COPY ProductManagerAws.sln .
COPY src/ProductManagerAws.Web/ProductManagerAws.Web.csproj src/ProductManagerAws.Web/
COPY tests/ProductManagerAws.UnitTests/ProductManagerAws.UnitTests.csproj tests/ProductManagerAws.UnitTests/
COPY tests/ProductManagerAws.IntegrationTests/ProductManagerAws.IntegrationTests.csproj tests/ProductManagerAws.IntegrationTests/

# Restore dependencies
RUN dotnet restore

# Copy all source code
COPY . .

# Publish the web project
RUN dotnet publish src/ProductManagerAws.Web/ProductManagerAws.Web.csproj -c Release -o /app/publish

# Stage 2: Runtime
FROM mcr.microsoft.com/dotnet/aspnet:8.0 AS final
WORKDIR /app

COPY --from=build /app/publish .

EXPOSE 8080
ENV ASPNETCORE_URLS=http://+:8080

ENTRYPOINT ["dotnet", "ProductManagerAws.Web.dll"]
