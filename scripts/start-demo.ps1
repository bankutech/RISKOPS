<#
.SYNOPSIS
    Launches an isolated RiskOps demo environment locally without Docker or SQL Server.
.DESCRIPTION
    Starts the test-only RiskOps.E2eHost (ephemeral SQLite WAL DB pre-seeded with Apex & Meridian
    demo data) on http://127.0.0.1:5119 and the React Vite dev server on http://127.0.0.1:5173.
    Note: Production src/RiskOps.Api remains 100% Microsoft SQL Server.
#>
param(
    [int]$ApiPort = 5119,
    [int]$WebPort = 5173,
    [string]$DemoPassword = "DemoOnly!RiskOps2026#"
)

$ErrorActionPreference = "Stop"
$repoRoot = Resolve-Path (Join-Path $PSScriptRoot "..")

Write-Host "Building isolated RiskOps demo host..." -ForegroundColor Cyan
dotnet build (Join-Path $repoRoot "tests/RiskOps.E2eHost/RiskOps.E2eHost.csproj") -c Release -v:minimal
if ($LASTEXITCODE -ne 0) { throw "Failed to build RiskOps.E2eHost." }

Write-Host "Starting RiskOps isolated demo host on http://127.0.0.1:$ApiPort ..." -ForegroundColor Cyan
$env:E2E_API_PORT = "$ApiPort"
$env:E2E_DEMO_PASSWORD = $DemoPassword
$apiDll = Join-Path $repoRoot "tests/RiskOps.E2eHost/bin/Release/net10.0/RiskOps.E2eHost.dll"
$apiProc = Start-Process -FilePath "dotnet" `
    -ArgumentList @($apiDll) `
    -WorkingDirectory $repoRoot `
    -PassThru `
    -NoNewWindow

$ready = $false
for ($i = 0; $i -lt 45; $i++) {
    Start-Sleep -Seconds 1
    if ($apiProc.HasExited) { throw "Demo API host exited prematurely with code $($apiProc.ExitCode)." }
    try {
        $resp = Invoke-WebRequest -Uri "http://127.0.0.1:$ApiPort/health/live" -UseBasicParsing -TimeoutSec 2
        if ($resp.StatusCode -eq 200) { $ready = $true; break }
    } catch { }
}
if (-not $ready) {
    Stop-Process -Id $apiProc.Id -Force -ErrorAction SilentlyContinue
    throw "Demo API host did not become healthy within 45s."
}

Write-Host ""
Write-Host "RiskOps Demo Ready! Open http://127.0.0.1:$WebPort" -ForegroundColor Green
Write-Host "Fictional demo password (local session only): $DemoPassword" -ForegroundColor Yellow
Write-Host "Sample accounts: admin@apexindustrial.demo | engineer@apexindustrial.demo | manager@apexindustrial.demo | maintenance@apexindustrial.demo | executive@apexindustrial.demo"
Write-Host "Press Ctrl+C to stop both API and Vite servers."
Write-Host ""

try {
    Push-Location (Join-Path $repoRoot "frontend")
    $env:VITE_SHOW_DEMO_ACCOUNTS = "true"
    npm run dev -- --host 127.0.0.1 --port $WebPort
} finally {
    Pop-Location
    if ($apiProc -and -not $apiProc.HasExited) {
        Stop-Process -Id $apiProc.Id -Force -ErrorAction SilentlyContinue
    }
    Write-Host "Stopped RiskOps demo host." -ForegroundColor Cyan
}
