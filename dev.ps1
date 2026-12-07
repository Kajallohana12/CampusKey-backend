# CampusKey Backend — 1-command dev runner (like "npm run dev" for .NET)
$ErrorActionPreference = 'Stop'

$root = Split-Path -Parent $MyInvocation.MyCommand.Path
Set-Location $root

$env:DOTNET_CLI_DO_NOT_USE_MSBUILD_SERVER = '1'
$env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'
$env:ASPNETCORE_ENVIRONMENT = 'Development'

# Free port 5253 if an older API instance is still running
Get-NetTCPConnection -LocalPort 5253 -State Listen -ErrorAction SilentlyContinue |
    ForEach-Object { Stop-Process -Id $_.OwningProcess -Force -ErrorAction SilentlyContinue }

# Auto-restore only on first run
if (-not (Test-Path 'src\CampusKey.Api\obj\project.assets.json')) {
    Write-Host '[backend] Restoring NuGet packages (first run)...' -ForegroundColor Cyan
    dotnet restore CampusKey.sln
}

Write-Host '[backend] Building CampusKey.Api...' -ForegroundColor Cyan
dotnet build src/CampusKey.Api/CampusKey.Api.csproj --no-restore -m:1 -nodereuse:false

Write-Host '[backend] Starting API at http://localhost:5253 (Swagger: /swagger)...' -ForegroundColor Green
Set-Location (Join-Path $root 'src\CampusKey.Api')
dotnet bin/Debug/net8.0/CampusKey.Api.dll
