# Multi-stage Dockerfile for RiskOps ASP.NET Core 10 LTS API
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

COPY global.json RiskOps.sln ./
COPY src/RiskOps.Domain/RiskOps.Domain.csproj src/RiskOps.Domain/
COPY src/RiskOps.Application/RiskOps.Application.csproj src/RiskOps.Application/
COPY src/RiskOps.Infrastructure/RiskOps.Infrastructure.csproj src/RiskOps.Infrastructure/
COPY src/RiskOps.Api/RiskOps.Api.csproj src/RiskOps.Api/
RUN dotnet restore src/RiskOps.Api/RiskOps.Api.csproj

COPY src/ src/
RUN dotnet publish src/RiskOps.Api/RiskOps.Api.csproj -c Release -o /app/publish --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
WORKDIR /app

# Create non-root user and writable uploads directory for local-storage containers
RUN groupadd -r riskops && useradd -r -g riskops riskops && mkdir -p /app/uploads && chown -R riskops:riskops /app
USER riskops

COPY --from=build /app/publish .
ENV ASPNETCORE_URLS=http://+:8080
ENV ASPNETCORE_ENVIRONMENT=Production
EXPOSE 8080

HEALTHCHECK --interval=30s --timeout=5s --start-period=15s --retries=3 \
  CMD curl -f http://localhost:8080/health/live || exit 1

ENTRYPOINT ["dotnet", "RiskOps.Api.dll"]
