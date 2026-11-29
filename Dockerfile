# Multi-stage build: the big SDK image compiles, the small ASP.NET runtime image runs.
# The final image contains only the published app, no source code or build tools.

FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

# 1) Copy only the project files and restore. This layer is cached and re-used as long as
#    no .csproj changes, so editing C# code does not re-download every NuGet package.
COPY src/Directory.Build.props src/
COPY src/ServiceCentre.Domain/ServiceCentre.Domain.csproj src/ServiceCentre.Domain/
COPY src/ServiceCentre.Application/ServiceCentre.Application.csproj src/ServiceCentre.Application/
COPY src/ServiceCentre.Infrastructure/ServiceCentre.Infrastructure.csproj src/ServiceCentre.Infrastructure/
COPY src/ServiceCentre.Api/ServiceCentre.Api.csproj src/ServiceCentre.Api/
RUN dotnet restore src/ServiceCentre.Api/ServiceCentre.Api.csproj

# 2) Copy the source and publish a Release build.
COPY src/ src/
RUN dotnet publish src/ServiceCentre.Api/ServiceCentre.Api.csproj -c Release -o /app/publish --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
WORKDIR /app
COPY --from=build /app/publish .

# Run as the image's built-in non-root user, on port 8080 (no root needed for ports > 1024).
USER $APP_UID
ENV ASPNETCORE_HTTP_PORTS=8080
EXPOSE 8080
ENTRYPOINT ["dotnet", "ServiceCentre.Api.dll"]
