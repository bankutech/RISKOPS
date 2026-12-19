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

# Install curl for container HEALTHCHECK plus fontconfig/freetype and DejaVu TrueType fonts required by QuestPDF/Skia on Linux.
RUN apt-get update \
    && apt-get install -y --no-install-recommends curl fontconfig libfontconfig1 libfreetype6 fonts-dejavu-core \
    && fc-cache -f \
    && rm -rf /var/lib/apt/lists/* \
    && groupadd -r riskops && useradd -r -g riskops -d /app -s /usr/sbin/nologin riskops \
    && mkdir -p /app/uploads && chown -R riskops:riskops /app

COPY --from=build --chown=riskops:riskops /app/publish .
USER riskops

ENV ASPNETCORE_URLS=http://+:8080
ENV ASPNETCORE_ENVIRONMENT=Production
ENV DOTNET_EnableDiagnostics=0
EXPOSE 8080

HEALTHCHECK --interval=30s --timeout=5s --start-period=20s --retries=3 \
  CMD curl -fsS http://127.0.0.1:8080/health/live || exit 1

ENTRYPOINT ["dotnet", "RiskOps.Api.dll"]
