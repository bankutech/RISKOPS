# Configures local development secrets safely using `dotnet user-secrets` (never committed to Git).
param(
    [string]$SqlPassword = "",
    [string]$DemoPassword = ""
)

$ErrorActionPreference = "Stop"
$apiProj = Join-Path $PSScriptRoot "..\src\RiskOps.Api\RiskOps.Api.csproj"

dotnet user-secrets init --project $apiProj | Out-Null

# Generate a strong 48-byte base64url JWT signing key
$bytes = New-Object byte[] 48
[System.Security.Cryptography.RandomNumberGenerator]::Fill($bytes)
$jwtKey = [Convert]::ToBase64String($bytes).Replace('+', '-').Replace('/', '_').TrimEnd('=')

dotnet user-secrets set "Jwt:SigningKey" $jwtKey --project $apiProj | Out-Null

if ([string]::IsNullOrWhiteSpace($DemoPassword)) {
    $DemoPassword = -join ((65..90 | Get-Random -Count 3) + (97..122 | Get-Random -Count 5) + (48..57 | Get-Random -Count 3) + ('!','#','@','$' | Get-Random -Count 2) | ForEach-Object { [char]$_ })
    Write-Host "Generated local DemoUserPassword (store locally if needed): $DemoPassword" -ForegroundColor Yellow
}
dotnet user-secrets set "Seed:DemoUserPassword" $DemoPassword --project $apiProj | Out-Null

if (-not [string]::IsNullOrWhiteSpace($SqlPassword)) {
    $conn = "Server=localhost,1433;Database=RiskOpsDb;User Id=sa;Password=$SqlPassword;TrustServerCertificate=True;Encrypt=False"
    dotnet user-secrets set "ConnectionStrings:DefaultConnection" $conn --project $apiProj | Out-Null
} else {
    Write-Host "Skipped ConnectionStrings:DefaultConnection. Pass -SqlPassword or run 'dotnet user-secrets set ConnectionStrings:DefaultConnection ...'" -ForegroundColor Cyan
}

Write-Host "Local dev user-secrets configured for RiskOps.Api." -ForegroundColor Green
