# CampusKey — Backend API (.NET 8 + SQL Server + ONNX Face Engine)

Standalone backend repository for **CampusKey** (ASP.NET Core 8 Web API, Entity Framework Core, SQL Server, HMAC-SHA256 rotating QR verification, and local 3-model ONNX face biometrics).

## Folder Contents
- `src/CampusKey.Api` — REST API controllers, JWT + 2FA auth, rate limiting, Swagger
- `src/CampusKey.Application` — Business services & DTOs
- `src/CampusKey.Domain` — Entities & enums
- `src/CampusKey.Face` — Local ONNX pipeline (`UltraFace-RFB-320`, `MiniFASNetV2`, `InsightFace w600k_mbf`)
- `src/CampusKey.Infrastructure` — EF Core DbContext, migrations, SQL Server repositories, SMTP email, `QRCoder`
- `face-models/` — ONNX neural network weights (`ultraface.onnx`, `antispoof.onnx`, `facenet.onnx`)
- `tests/` — Unit, integration, and face engine tests
- `database/` & `scripts/` — Database scripts and local admin/demo helpers

## First-Time Setup & Package Restore
1. Copy `.env.example` to `.env` (or copy your existing `.env` from the backup `DUID-main` folder) and fill in `Jwt__Key` / SMTP credentials if needed.
2. Restore NuGet packages:
   ```powershell
   $env:DOTNET_CLI_DO_NOT_USE_MSBUILD_SERVER="1"
   $env:DOTNET_CLI_TELEMETRY_OPTOUT="1"
   dotnet restore CampusKey.sln
   ```

## Build & Run
```powershell
$env:DOTNET_CLI_DO_NOT_USE_MSBUILD_SERVER="1"
$env:DOTNET_CLI_TELEMETRY_OPTOUT="1"
dotnet build src/CampusKey.Api/CampusKey.Api.csproj --no-restore -m:1 -nodereuse:false

cd src/CampusKey.Api
$env:ASPNETCORE_ENVIRONMENT="Development"
$env:VERIFY_BASE_URL="http://localhost:5173"
dotnet bin/Debug/net8.0/CampusKey.Api.dll
```

- **API URL:** `http://localhost:5253`
- **Swagger UI:** `http://localhost:5253/swagger`
- **Health Checks:** `http://localhost:5253/health/ready` and `http://localhost:5253/health/face`
