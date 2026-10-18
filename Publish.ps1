# KuyumSmart — Full Stack Publish Script
# Builds the Angular frontend and publishes the .NET API.
# Run from repo root (the directory that contains angular/ and backend/).
#
# Parameters:
#   -NonInteractive  Suppress all Read-Host pauses (for CI/CD or automated invocation)
#   -Environment     ASPNETCORE_ENVIRONMENT written into the published .env. Default Production, so the prod
#                    upload names its environment instead of leaving it to the host's default; Development for the
#                    test site. The repo's .env is never touched.
#   -OutputPath      Default: Desktop\KuyumSmart-publish-DEV-yyyyMMdd (Development) or KuyumSmart-publish-yyyyMMdd.

param (
    [switch]$NonInteractive,
    [string]$OutputPath = "",
    [ValidateSet("Development", "Production")]
    [string]$Environment = "Production"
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
$startTime   = Get-Date
# The default folder name says which environment it is and when it was built, e.g. KuyumSmart-publish-DEV-20261014
# (Production: KuyumSmart-publish-20261014), so two uploads are never confused. An explicit -OutputPath is used as given.
$envTag      = if ($Environment -eq "Development") { "-DEV" } else { "" }
$folderName  = "KuyumSmart-publish$envTag-$($startTime.ToString('yyyyMMdd'))"
$outputPath  = if ($OutputPath) { $OutputPath } else { Join-Path ([Environment]::GetFolderPath("Desktop")) $folderName }

# ── Step 1: Angular build ────────────────────────────────────────────────────
Log "Building Angular frontend..."
Push-Location $angularPath

if (!(Test-Path "node_modules")) {
    Log "node_modules not found. Running npm install..."
    npm install
    if ($LASTEXITCODE -ne 0) { Fail "npm install failed." }
}

npm run build
if ($LASTEXITCODE -ne 0) { Fail "Angular build failed." }

Pop-Location
Log "Angular build complete. Output: src/backend/Api/wwwroot"

# ── Step 2: .NET publish ─────────────────────────────────────────────────────
# Pinned to win-x64, the RID the IIS server runs. Native libraries then land flat beside KuyumSmart.Api.dll
# instead of under runtimes\<rid>\native among nine other RIDs' files — a third of the files to upload.
# Framework-dependent: the server keeps its own .NET runtime.
Log "Publishing .NET API (Release, win-x64)..."

# A publish never removes what an earlier one left in the folder, so the upload would carry stale
# assemblies. Clear the previous output — only a folder that already holds a publish. A file still open
# elsewhere (FileZilla, Explorer) survives the delete, and publishing on top of it would upload exactly the
# stale files this step exists to remove, so a failed delete stops the script.
if (Test-Path (Join-Path $outputPath "KuyumSmart.Api.dll")) {
    try {
        Get-ChildItem -Path $outputPath -Force | Remove-Item -Recurse -Force -ErrorAction Stop
    } catch {
        Fail "Could not clear the previous output in $outputPath — close whatever holds it open and run again. $($_.Exception.Message)"
    }
}

Push-Location $scriptDir

dotnet publish src/backend/Api --configuration Release --runtime win-x64 --self-contained false --output $outputPath
if ($LASTEXITCODE -ne 0) { Fail ".NET publish failed." }

Pop-Location

# ── Step 3: Copy .env ───────────────────────────────────────────────────────
$envSource = Join-Path $scriptDir "src/backend/Api/.env"
$envDest   = Join-Path $outputPath ".env"

if (Test-Path $envSource) {
    Copy-Item -Path $envSource -Destination $envDest -Force
    Log ".env copied to publish folder."
    # NoClobber in Program.cs: a real OS/IIS variable still wins, otherwise this line picks the environment.
    # The leading newline guards a source .env that does not end with one.
    Add-Content -Path $envDest -Value "`nASPNETCORE_ENVIRONMENT=$Environment" -Encoding utf8
    Log "ASPNETCORE_ENVIRONMENT=$Environment appended to the published .env."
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
Write-Host "  Deploy         : app_offline.htm into the site root first, replace the files, then delete it." -ForegroundColor White
Write-Host "  Migrations     : new ones? apply them while app_offline.htm is up: StartKuyumSmart.ps1, choice 4." -ForegroundColor White
Write-Host ""
if (-not $NonInteractive) { Read-Host "Press Enter to close" }
