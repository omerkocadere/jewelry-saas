# KuyumSmart — Full Stack Publish Script
# Builds the Angular frontend and publishes the .NET API.
# Run from repo root (the directory that contains angular/ and backend/).
#
# Parameters:
#   -NonInteractive  Suppress all Read-Host pauses (for CI/CD or automated invocation)

param (
    [switch]$NonInteractive,
    [string]$OutputPath = ""
)

function Log {
    param ([string]$message)
    $timestamp = Get-Date -Format "yyyy-MM-dd HH:mm:ss"
    Write-Host "[$timestamp] $message" -ForegroundColor Cyan
}

function Fail {
    param ([string]$message)
    $timestamp = Get-Date -Format "yyyy-MM-dd HH:mm:ss"
    Write-Host "[$timestamp] ERROR: $message" -ForegroundColor Red
    Write-Host ""
    if (-not $NonInteractive) { Read-Host "Press Enter to close" }
    exit 1
}

$scriptDir   = $PSScriptRoot
$angularPath = Join-Path $scriptDir "src\angular"
$outputPath  = if ($OutputPath) { $OutputPath } else { Join-Path ([Environment]::GetFolderPath("Desktop")) "KuyumSmart-publish" }
$startTime   = Get-Date

# ── Step 1: Angular build ────────────────────────────────────────────────────
Log "Building Angular frontend..."
Push-Location $angularPath

if (!(Test-Path "node_modules")) {
    Log "node_modules not found. Running npm install..."
    npm install --legacy-peer-deps
    if ($LASTEXITCODE -ne 0) { Fail "npm install failed." }
}

npm run build
if ($LASTEXITCODE -ne 0) { Fail "Angular build failed." }

Pop-Location
Log "Angular build complete. Output: src/backend/Api/wwwroot"

# ── Step 2: .NET publish ─────────────────────────────────────────────────────
Log "Publishing .NET API (Release)..."
Push-Location $scriptDir

dotnet publish src/backend/Api --configuration Release --output $outputPath
if ($LASTEXITCODE -ne 0) { Fail ".NET publish failed." }

Pop-Location

# ── Step 3: Copy .env ───────────────────────────────────────────────────────
$envSource = Join-Path $scriptDir "src/backend/Api/.env"
$envDest   = Join-Path $outputPath ".env"

if (Test-Path $envSource) {
    Copy-Item -Path $envSource -Destination $envDest -Force
    Log ".env copied to publish folder."
} else {
    Write-Host "  [WARN] .env not found at: $envSource — skipped." -ForegroundColor Yellow
}

$duration = (Get-Date) - $startTime

Write-Host ""
Write-Host "╔══════════════════════════════════════════════════╗" -ForegroundColor Green
Write-Host "║           PUBLISH COMPLETED SUCCESSFULLY         ║" -ForegroundColor Green
Write-Host "╚══════════════════════════════════════════════════╝" -ForegroundColor Green
Write-Host ""
Write-Host "  Output folder : $outputPath" -ForegroundColor White
Write-Host "  Duration       : $([math]::Round($duration.TotalSeconds, 1)) seconds" -ForegroundColor White
Write-Host ""
if (-not $NonInteractive) { Read-Host "Press Enter to close" }
