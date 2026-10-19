# KuyumSmart — Full Stack Publish Script
# Builds the Angular frontend and publishes the .NET API.
# Every path is taken from this script's own folder, so it can be started from anywhere.
#
# Manage-KuyumSmart.ps1 runs this from its menu (choices 5 and 6), in a tab of its own, and shows each step. It passes
# -Environment and -StatusFile itself.
#
# Parameters:
#   -Environment     ASPNETCORE_ENVIRONMENT written into the published .env. Default Production, so the prod
#                    upload names its environment instead of leaving it to the host's default; Development for the
#                    test site. The repo's .env is never touched.
#   -OutputPath      Default: Desktop\KuyumSmart-publish-DEV-yyyyMMdd (Development) or KuyumSmart-publish-yyyyMMdd.
#   -StatusFile      A file this script appends one line to as each step starts (angular, dotnet|<folder>, extras)
#                    and one when it ends (done|<folder>|<app_offline.htm> or failed|<message>), for a caller that
#                    shows the progress. Every run ends with one of the two, even when it is stopped. Manage-KuyumSmart.ps1
#                    reads these words (its $publishSteps and Wait-Publish): change them together.
#
# While the package is being built its folder holds a .publish-incomplete marker, removed once the package is whole.
# A folder that still has it was stopped half way: the next publish empties it, and the menu that cancels deletes it
# (Manage-KuyumSmart.ps1's Stop-PublishRun looks for the same marker name).
#
# Beside the publish folder it also leaves app_offline.htm (from tools\app_offline.htm): the same page for either
# environment, outside the folder so it is never uploaded with the package.
#
# One publish at a time: a second one stops at once. It waits for Enter before closing only when it opened its own
# window (a double-click, a shortcut): that window would vanish with whatever it last said. From a terminal, from
# Manage-KuyumSmart.ps1 or from a program it just ends.

#Requires -Version 7.0
param (
    [string]$OutputPath = "",
    [ValidateSet("Development", "Production")]
    [string]$Environment = "Production",
    [string]$StatusFile = ""
)

# A window opened for this script alone has its path on its command line; input that is redirected has no one at it.
$ownWindow = (([Environment]::GetCommandLineArgs() -join " ") -like "*$PSCommandPath*") -and -not [Console]::IsInputRedirected

function Log {
    param ([string]$message)
    $timestamp = Get-Date -Format "yyyy-MM-dd HH:mm:ss"
    Write-Host "[$timestamp] $message" -ForegroundColor Cyan
}

$script:finalWritten = $false

function Set-Status {
    param ([string]$line)
    if ($line -match '^(done|failed)\|') { $script:finalWritten = $true }
    if ($StatusFile) { Add-Content -Path $StatusFile -Value $line -Encoding utf8 -ErrorAction SilentlyContinue }
}

function Wait-BeforeClose {
    if ($ownWindow) { Read-Host "Press Enter to close" | Out-Null }
}

# Two publishes would build into the same obj\ and wwwroot. The lock is let go as soon as the build is over — before
# anyone is asked to press Enter — and in the `finally` below, not left to the process ending: the tab or terminal that
# ran this stays open afterwards. "Global\": without a prefix a named mutex is shared only within one logon session, and
# a publish started from another (a remote desktop) would not see it. Manage-KuyumSmart.ps1's Test-PublishRunning opens
# the same name.
$publishLock = [System.Threading.Mutex]::new($false, "Global\KuyumSmart.Publish")
$script:lockHeld = $false

function Unlock-Publish {
    if (-not $script:lockHeld) { return }
    $script:lockHeld = $false
    $publishLock.ReleaseMutex()
    $publishLock.Dispose()
}

function Fail {
    param ([string]$message)
    $timestamp = Get-Date -Format "yyyy-MM-dd HH:mm:ss"
    Write-Host "[$timestamp] ERROR: $message" -ForegroundColor Red
    Write-Host ""
    Set-Status ("failed|" + ($message -replace '\s+', ' '))
    Unlock-Publish
    Wait-BeforeClose
    exit 1
}

$script:lockHeld = try { $publishLock.WaitOne(0) } catch [System.Threading.AbandonedMutexException] { $true }
if (-not $script:lockHeld) {
    $publishLock.Dispose()
    Fail "Another publish is already running; two at once build into the same folders. Wait for it to finish."
}

try {
    $scriptDir   = $PSScriptRoot
    $angularPath = Join-Path $scriptDir "src\angular"
    $startTime   = Get-Date
    # The default folder name says which environment it is and when it was built, e.g. KuyumSmart-publish-DEV-20261014
    # (Production: KuyumSmart-publish-20261014), so two uploads are never confused. An explicit -OutputPath is used as given.
    $envTag      = if ($Environment -eq "Development") { "-DEV" } else { "" }
    $folderName  = "KuyumSmart-publish$envTag-$($startTime.ToString('yyyyMMdd'))"
    $outputPath  = if ($OutputPath) { $OutputPath } else { Join-Path ([Environment]::GetFolderPath("Desktop")) $folderName }

    # ── Step 1: Angular build ────────────────────────────────────────────────────
    Set-Status "angular"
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
    Set-Status "dotnet|$outputPath"
    Log "Publishing .NET API (Release, win-x64)..."

    # A publish never removes what an earlier one left in the folder, so the upload would carry stale
    # assemblies. Clear the previous output — only a folder that already holds a publish, or one this script
    # marked unfinished (a build that was cancelled or failed half way). A file still open elsewhere (FileZilla,
    # Explorer) survives the delete, and publishing on top of it would upload exactly the stale files this step
    # exists to remove, so a failed delete stops the script.
    $incompleteMarker = Join-Path $outputPath ".publish-incomplete"
    if ((Test-Path (Join-Path $outputPath "KuyumSmart.Api.dll")) -or (Test-Path $incompleteMarker)) {
        try {
            Get-ChildItem -Path $outputPath -Force | Remove-Item -Recurse -Force -ErrorAction Stop
        } catch {
            Fail "Could not clear the previous output in $outputPath — close whatever holds it open and run again. $($_.Exception.Message)"
        }
    }
    # From here until the package is whole, the folder says so: whoever stops this build half way — it, or the menu
    # that cancels it — knows the folder is its own to clear, and a package is never taken for finished.
    New-Item -ItemType Directory -Force $outputPath | Out-Null
    Set-Content -Path $incompleteMarker -Value "Unfinished publish. Safe to delete; the next publish clears it." -Encoding utf8

    Push-Location $scriptDir

    dotnet publish src/backend/Api --configuration Release --runtime win-x64 --self-contained false --output $outputPath
    if ($LASTEXITCODE -ne 0) { Fail ".NET publish failed." }

    Pop-Location

    # ── Step 3: Copy .env ───────────────────────────────────────────────────────
    Set-Status "extras"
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

    # The package is whole now.
    Remove-Item -Path $incompleteMarker -Force -ErrorAction SilentlyContinue

    # ── Step 4: app_offline.htm ─────────────────────────────────────────────────
    # Beside the publish folder, never inside it: IIS keeps a site offline for as long as this file sits in its
    # root, so one uploaded with the rest would leave the site down. It goes into the site first and comes out last.
    # The same page whatever the environment, so one file serves both and each publish writes it again.
    $offlineSource = Join-Path $scriptDir "tools\app_offline.htm"
    if (!(Test-Path $offlineSource)) { Fail "tools\app_offline.htm not found." }
    $offlineFile = Join-Path (Split-Path $outputPath.TrimEnd('\', '/') -Parent) "app_offline.htm"
    try {
        Copy-Item -Path $offlineSource -Destination $offlineFile -Force -ErrorAction Stop
    } catch {
        Fail "Could not write $offlineFile — close whatever holds it open (FileZilla?) and run again. $($_.Exception.Message)"
    }
    Log "app_offline.htm written to $offlineFile (beside the publish folder, not in it)."

    $duration = (Get-Date) - $startTime
    Set-Status "done|$outputPath|$offlineFile"

    Write-Host ""
    Write-Host "╔══════════════════════════════════════════════════╗" -ForegroundColor Green
    Write-Host "║           PUBLISH COMPLETED SUCCESSFULLY         ║" -ForegroundColor Green
    Write-Host "╚══════════════════════════════════════════════════╝" -ForegroundColor Green
    Write-Host ""
    Write-Host "  Output folder : $outputPath" -ForegroundColor White
    Write-Host "  app_offline   : $offlineFile" -ForegroundColor White
    Write-Host "  Duration      : $([math]::Round($duration.TotalSeconds, 1)) seconds" -ForegroundColor White
    Write-Host "  Deploy        : app_offline.htm into the site root first, replace the files, then delete it." -ForegroundColor White
    Write-Host ""
    Unlock-Publish
    Wait-BeforeClose
    exit 0
}
finally {
    # A run that ends without a word of its own — Ctrl+C, an error nothing caught — still says so: a caller following the
    # status file would otherwise wait on a tab that has gone quiet.
    if (-not $script:finalWritten) { Set-Status "failed|stopped before the package was whole" }
    Unlock-Publish
}
