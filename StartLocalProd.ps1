<#
.SYNOPSIS
    Runs the backend on this machine as PRODUCTION — against the PROD database, with real invoicing allowed.

.DESCRIPTION
    For seeing the production configuration work before it is published. Everything it does is REAL:
      - ASPNETCORE_ENVIRONMENT=Production: the PROD database (ProdConnection in src/backend/Api/.env), and
        appsettings.Production.json, whose Invoicing:AllowLive=true is what unlocks "Gerçek fatura".
      - AllowedHosts=* : appsettings.Production.json lists only app.kuyumsmart.com.tr, and Production answers any
        other host name with "400 Invalid Hostname" — localhost included.
      - Cors__AllowedOrigins__0=http://localhost:4201 : Production answers an origin outside its allowlist with
        nothing, and the browser then never sends the request.
      - BackgroundWork__Enabled=false : the prod server already works Hangfire's queues and runs the sweeps. This
        process takes none of it — it would run the server's jobs with this build, and every sweep twice. What it
        enqueues, the server runs.
    It refuses to start when the PROD database lacks a migration this build has: Production applies none at startup,
    and the build would fail against the old tables.

    Two ways in:
      - http://localhost:5122 — the server serves the frontend from src/backend/Api/wwwroot itself (the build
        Publish.ps1 leaves there; `cd src/angular; npm run build` refreshes it).
      - http://localhost:4201 — the dev server started with `cd src/angular; npm run start:local`, which talks to
        localhost:5122 straight. Plain `npm start` goes through the api.kuyumsmart.com tunnel: another site, and
        Production's session cookie is SameSite=Lax, so the browser would never send it there.

    The environment variables live only while this script runs: they are put back when it ends, so the next
    `dotnet run` in the same terminal is the ordinary development one again.
    Port 5122 is the development backend's: stop that one first.
#>
$ErrorActionPreference = "Stop"

function Log {
    param ([string]$message)
    Write-Host "[$(Get-Date -Format 'yyyy-MM-dd HH:mm:ss')] $message"
}

$webApiPath = Join-Path $PSScriptRoot "src\backend\Api"

$port = 5122

if (Get-NetTCPConnection -LocalPort $port -State Listen -ErrorAction SilentlyContinue) {
    Write-Host "Port $port is already in use — stop the running backend first (Ctrl+C in its terminal)." -ForegroundColor Red
    exit 1
}

Write-Host ""
Write-Host "  PRODUCTION on this machine" -ForegroundColor Yellow
Write-Host "  - the PROD database, real customers' data"
Write-Host "  - 'Gerçek fatura' unlocked: an invoice issued from here is a real one"
Write-Host ""

if ((Read-Host "Type PROD to continue") -ne "PROD") {
    Write-Host "Cancelled."
    exit 1
}

if (-not (Test-Path (Join-Path $webApiPath "wwwroot\index.html"))) {
    Write-Host "No frontend build in src/backend/Api/wwwroot — run 'npm run build' in src/angular first." -ForegroundColor Yellow
}

# Put back whatever was set before: a plain assignment would stay in this terminal after the script ends.
$names = "ASPNETCORE_ENVIRONMENT", "ASPNETCORE_URLS", "AllowedHosts", "Cors__AllowedOrigins__0", "BackgroundWork__Enabled"
$before = @{}
foreach ($name in $names) { $before[$name] = [Environment]::GetEnvironmentVariable($name, "Process") }

Push-Location $webApiPath
try {
    $env:ASPNETCORE_ENVIRONMENT = "Production"
    $env:ASPNETCORE_URLS = "http://localhost:$port"
    $env:AllowedHosts = "*"
    $env:Cors__AllowedOrigins__0 = "http://localhost:4201"
    $env:BackgroundWork__Enabled = "false"

    # Builds once, here; the run below reuses it. "(Pending)" marks a migration the PROD database has not had.
    Log "Building, and asking the PROD database which migrations it has"
    # Windows PowerShell turns a native command's stderr line into a terminating error under "Stop".
    $ErrorActionPreference = "Continue"
    $migrations = dotnet ef migrations list --project ..\Infrastructure --startup-project . 2>&1
    $ErrorActionPreference = "Stop"
    if ($LASTEXITCODE -ne 0) {
        $migrations | Write-Host
        Write-Host "Could not read the PROD database's migrations — see above." -ForegroundColor Red
        exit 1
    }
    $pending = @($migrations | Where-Object { "$_" -match '\(Pending\)' })
    if ($pending.Count -gt 0) {
        Write-Host "The PROD database lacks these migrations, and Production applies none at startup:" -ForegroundColor Red
        $pending | ForEach-Object { Write-Host "  $_" }
        Write-Host "Apply them first (dotnet ef database update, against ProdConnection), then run this again." -ForegroundColor Red
        exit 1
    }

    Log "Open http://localhost:$port, or the dev server: cd src/angular; npm run start:local"
    Log "The log below must say: Hosting environment: Production"
    dotnet run --no-build --no-launch-profile
}
finally {
    Pop-Location
    foreach ($name in $names) { [Environment]::SetEnvironmentVariable($name, $before[$name], "Process") }
}
