<#
.SYNOPSIS
    KuyumSmart's one menu for what is done by hand: run it on this machine (development, development reachable from a
    phone, PRODUCTION), apply the PROD database's missing migrations, build a publish package, and close what a run left
    going. It goes back to the menu after each one; Q quits.

.DESCRIPTION
    1  Development · this machine — the test database (KuyumSmartTest), no tunnel. The frontend talks to
       localhost:5122 straight (`npm run start:local`).
    2  Development · from a phone too — the test database, plus the Cloudflare tunnel: frontend.kuyumsmart.com and
       api.kuyumsmart.com reach this machine, which is what a phone needs (QR scan, mobile AI Studio).
    3  PRODUCTION · this machine — asks for "PROD" first. Everything it does is REAL:
         - ASPNETCORE_ENVIRONMENT=Production: the PROD database (ProdConnection in src/backend/Api/.env), and
           appsettings.Production.json, whose Invoicing:AllowLive=true unlocks "Gerçek fatura".
         - AllowedHosts=* : Production answers any host but app.kuyumsmart.com.tr with "400 Invalid Hostname".
         - Cors__AllowedOrigins__0=http://localhost:4201 : Production answers an origin off its allowlist with nothing.
         - BackgroundWork__Enabled=false : the prod server works Hangfire's queues and runs the sweeps; this process
           takes none of it, or it would run the server's jobs with this build and every sweep twice.
         - It refuses to start while the PROD database lacks a migration: Production applies none at startup.
       No tunnel here: Production's session cookie is SameSite=Lax, and the browser never sends it from localhost to
       api.kuyumsmart.com, another site — so the frontend talks to localhost:5122 straight, as in 1.
    4  PRODUCTION · apply migrations — finds what the PROD database lacks, says in one line what each migration does
       and points out anything that can lose data (a dropped table or column, a changed column type, a delete), then
       asks for "PROD", has the RFID app back PROD up (a COPY_ONLY backup, opened as the KuyumSmartBackup database —
       PROD_BACKUP_TOKEN in src/backend/Api/.env), and applies them only once that backup says it succeeded. The SQL it read is kept beside the run. Before a release that carries one,
       the order is: app_offline.htm into the site, this, the new files, app_offline.htm out — so old code never meets
       the new tables, nor new code the old ones.
    5  Publish package · test site — runs Publish.ps1 -Environment Development in a tab of its own and shows each step
       here (Angular, .NET, the side files); the build's own output stays in the tab. The folder lands on the Desktop
       (KuyumSmart-publish-DEV-yyyyMMdd) and app_offline.htm beside it (one file for both), never inside it. Nothing is
       uploaded. No migration is checked: the test site applies its own when it starts, as Development does.
    6  Publish package · prod — the same with -Environment Production (KuyumSmart-publish-yyyyMMdd). Once the package
       is ready it looks at the PROD database the way 4 does and shows what is missing; applying is one question away:
       answer "e" once app_offline.htm is in the site, then "PROD" and the backup go exactly as in 4. Like 4, it needs
       port 5122 free for that look. Only one publish runs at a time.
       Esc during a build cancels it: the tab's whole process tree ends and the half-made package folder is emptied
       (Publish.ps1 marks a folder .publish-incomplete until the package is whole, so only its own is ever emptied).
       Ctrl+C in this window does the same, so no build is left running unseen.
    7  Cleanup — closes what a run left going: the server on 5122 (with its `dotnet watch`), the one on 4201, the
       tunnel, a publish still running. It finds each by what it does, a port or a script, and never by process name
       alone, so an editor's node or an AI tool's dotnet is not touched; it lists what it found and closes only on "e"
       or a number. The same question is asked wherever a busy port stops a run (1-4, and the migration look in 6).

    Each part opens in its own Windows Terminal tab; the production settings live only in the backend's tab. This
    window stays open: it says which environment is running and when each part is ready, and then goes back to the menu
    (S = status, K = close what it opened; with -Mode it stays until K). Esc while the parts are still opening closes
    them again; so does Ctrl+C.
    A tab ends when this menu closes it: what runs under its shell is ended and the shell, which waits for a flag file
    once its command is over, exits with 0 — Terminal closes only a tab whose process ended normally. A command that ends
    or crashes by itself leaves its tab open, with its output and a note, until then.

.PARAMETER Mode
    Skips the menu: Local, Phone, Prod, Migrate, PublishTest, PublishProd or Cleanup. Prod and Migrate still ask for
    their confirmation.

.PARAMETER WithObservability
    Also brings up the local Aspire Dashboard (docker-compose.observability.yml) and points the backend at it.
#>

# The tabs run in pwsh, and this script leans on PowerShell 7 and .NET 10 (Process.Kill with the process tree).
#Requires -Version 7.0
param(
    [ValidateSet("Local", "Phone", "Prod", "Migrate", "PublishTest", "PublishProd", "Cleanup")]
    [string]$Mode,
    [switch]$WithObservability
)

$ErrorActionPreference = "Stop"
[Console]::OutputEncoding = [System.Text.Encoding]::UTF8

$angularPath = Join-Path $PSScriptRoot "src\angular"
$apiPath = Join-Path $PSScriptRoot "src\backend\Api"
$apiPort = 5122
$webPort = 4201

# Opened for this script alone — a double-click, a shortcut: the window would vanish with whatever it last said.
$ownWindow = ([Environment]::GetCommandLineArgs() -join " ") -like "*$PSCommandPath*"

# What PRODUCTION on this machine sets — in the backend's tab only (see the header for why each one).
$prodEnvironment = [ordered]@{
    ASPNETCORE_ENVIRONMENT  = "Production"
    ASPNETCORE_URLS         = "http://localhost:$apiPort"
    AllowedHosts            = "*"
    Cors__AllowedOrigins__0 = "http://localhost:$webPort"
    BackgroundWork__Enabled = "false"
}

# Tab colours by role, so the tab strip reads at a glance. Red is for PROD alone.
$tabColors = @{ Backend = "#2B7CD3"; Frontend = "#2E9E5B"; Tunnel = "#E07B00"; Prod = "#C42B1C"; Publish = "#CCA700" }

$modes = [ordered]@{
    Local   = @{ Key = "1"; Group = "Geliştirme"; Title = "sadece bu bilgisayar"; Color = "Cyan"; Detail = "Test veritabanı · tünel yok · frontend → localhost:$apiPort" }
    Phone   = @{ Key = "2"; Group = "Geliştirme"; Title = "telefondan da"; Color = "Cyan"; Detail = "Test veritabanı · Cloudflare tüneli · QR ve telefon testi" }
    Prod    = @{ Key = "3"; Group = "PROD"; Title = "bu bilgisayarda aç"; Color = "Red"; Detail = "PROD veritabanı · gerçek fatura · arka plan işi yok" }
    Migrate = @{ Key = "4"; Group = "PROD"; Title = "migration uygula"; Color = "Red"; Detail = "Eksikleri bulur, ne yaptığını özetler, onayla uygular" }
    PublishTest = @{ Key = "5"; Group = "Yayın paketi"; Title = "test sitesi için"; Color = "Yellow"; Publish = "Development"; Detail = "Development · masaüstüne klasör · yükleme elle" }
    PublishProd = @{ Key = "6"; Group = "Yayın paketi"; Title = "prod için"; Color = "Yellow"; Publish = "Production"; Detail = "Production · masaüstüne klasör · yükleme elle" }
    Cleanup = @{ Key = "7"; Group = "Temizlik"; Title = "açık kalanları kapat"; Color = "Magenta"; Detail = "Takılı backend, Angular, tünel, yayını bulur; sorar" }
}

# ─── Drawing ──────────────────────────────────────────────────────────────────

$boxWidth = 66
$turkish = [Globalization.CultureInfo]::GetCultureInfo("tr-TR")

function Write-BoxTop {
    param([string]$Title, [string]$Color = "DarkGray")
    $label = "─ $Title "
    Write-Host ("  ╭" + $label + ("─" * [Math]::Max(0, $boxWidth - 2 - $label.Length)) + "╮") -ForegroundColor $Color
}

function Write-BoxBottom {
    param([string]$Color = "DarkGray")
    Write-Host ("  ╰" + ("─" * ($boxWidth - 2)) + "╯") -ForegroundColor $Color
}

# One row of a box, from text/colour pairs: Write-BoxRow -Border Red -Parts "1  ", "White", "PROD", "Red"
function Write-BoxRow {
    param([string]$Border = "DarkGray", [string[]]$Parts = @())
    $text = ""
    Write-Host "  │ " -ForegroundColor $Border -NoNewline
    for ($i = 0; $i -lt $Parts.Count; $i += 2) {
        Write-Host $Parts[$i] -ForegroundColor $Parts[$i + 1] -NoNewline
        $text += $Parts[$i]
    }
    Write-Host (" " * [Math]::Max(0, $boxWidth - 4 - $text.Length)) -NoNewline
    Write-Host " │" -ForegroundColor $Border
}

function Write-Step {
    param([string]$Text, [string]$Mark = "›", [string]$Color = "DarkGray")
    Write-Host "  $Mark " -ForegroundColor $Color -NoNewline
    Write-Host $Text
}

# A report line told apart by role, not by line: text/colour pairs, indented like Write-Step.
# Write-Parts "✓ ", "Green", "Paket hazır", "White", "  0:49", "Cyan"
function Write-Parts {
    param([string[]]$Parts)
    Write-Host "  " -NoNewline
    for ($i = 0; $i -lt $Parts.Count; $i += 2) {
        Write-Host $Parts[$i] -ForegroundColor $Parts[$i + 1] -NoNewline:($i + 2 -lt $Parts.Count)
    }
}

# A label and a path: the folders recede, the last part — the thing to pick up — stands out.
function Write-LabeledPath {
    param([string]$Label, [string]$Path, [string]$LeafColor)
    Write-Parts "    ", "Gray", $Label, "Gray", ((Split-Path $Path -Parent) + "\"), "DarkGray", (Split-Path $Path -Leaf), $LeafColor
}

$script:menuLoop = $false
$script:lastExit = 0
$script:launch = $null   # what 1-3 started from the menu, while it runs: its parts, for S and K

# Whatever ended — an action done, a refusal, an error — a menu this script shows is asked again: the next choice is one
# number away, so there is no "Enter to close". Run with -Mode, the one run is all there is.
function Exit-Script {
    param([int]$Code)
    $script:lastExit = $Code
    if ($script:menuLoop) { throw "KuyumSmart.BackToMenu" }
    if ($ownWindow) { Read-Host "  Kapatmak için Enter" | Out-Null }
    exit $Code
}

function Stop-WithError {
    param([string[]]$Lines)
    Write-Host ""
    foreach ($line in $Lines) { Write-Host "  $line" -ForegroundColor Red }
    Write-Host ""
    Exit-Script 1
}

function Get-FullTitle { param([string]$Name) "$($modes[$Name].Group) · $($modes[$Name].Title)" }

# Output that is piped or redirected has no screen to clear.
function Clear-Screen { try { Clear-Host } catch { } }

# ─── Menu and confirmation ────────────────────────────────────────────────────

function Show-Menu {
    Write-Host ""
    Write-BoxTop "KuyumSmart · nasıl açılsın?"
    $group = $null
    foreach ($name in $modes.Keys) {
        $m = $modes[$name]
        if ($m.Group -ne $group) {
            $group = $m.Group
            Write-BoxRow
            Write-BoxRow -Parts $group.ToUpper($turkish), $(if ($m.Color -eq "Red") { "Red" } else { "White" })
        }
        Write-BoxRow -Parts "  $($m.Key)  ", "White", ($m.Title.Substring(0, 1).ToUpper($turkish) + $m.Title.Substring(1)), $m.Color
        Write-BoxRow -Parts "     ", "Gray", $m.Detail, "DarkGray"
    }
    Write-BoxRow
    Write-BoxBottom
    Write-Host ""
}

# The mode chosen, or $null for Q. The first time the menu is drawn and Enter means 1; asked again after an action it is
# not drawn over the result above it — M (or Enter) draws it — and Enter starts nothing. While something started by 1-3 is
# running, S and K answer "Status" and "CloseAll" for the caller.
function Read-Mode {
    param([switch]$Again)
    if (-not $Again) { Show-Menu }
    while ($true) {
        $running = if ($Again -and $script:launch) { " · S = durum · K = hepsini kapat" } else { "" }
        $prompt = if ($Again) { "  Seçim [1-$($modes.Count)$running · M = menü · clr = temizle · Q = çık]" } else { "  Seçim [1-$($modes.Count), Enter = 1, clr = temizle, Q = çık]" }
        $answer = Read-Host $prompt
        if ($null -eq $answer) { if ($Again) { return $null } else { exit 1 } }
        $answer = $answer.Trim()
        if ($answer -ieq "q") { return $null }
        # clr / cls / clear: a clean screen with the menu on it.
        if ($answer -in "clr", "cls", "clear") { Clear-Screen; Show-Menu; continue }
        if ($Again -and $script:launch -and $answer -in "s", "durum") { return "Status" }
        if ($Again -and $script:launch -and $answer -in "k", "kapat") { return "CloseAll" }
        if ($Again -and ($answer -eq "" -or $answer -in "m", "menu", "menü")) { Show-Menu; continue }
        if ($answer -eq "") { $answer = "1" }
        $chosen = $modes.Keys | Where-Object { $modes[$_].Key -eq $answer }
        if ($chosen) { return $chosen }
        Write-Host "  1 ile $($modes.Count) arasında bir sayı yazın." -ForegroundColor Yellow
    }
}

function Confirm-Prod {
    param([string]$Title, [string[]]$Points)
    Write-Host ""
    Write-BoxTop $Title -Color Red
    Write-BoxRow -Border Red
    foreach ($point in $Points) { Write-BoxRow -Border Red -Parts "• ", "Red", $point, "White" }
    Write-BoxRow -Border Red
    Write-BoxBottom -Color Red
    Write-Host ""

    if ((Read-Host "  Devam etmek için PROD yazın") -cne "PROD") {
        Write-Host ""
        Write-Host "  İptal edildi." -ForegroundColor Yellow
        Exit-Script 1
    }
}

# ─── Ports, leftovers ─────────────────────────────────────────────────────────

function Test-Port { param([int]$Port) [bool](Get-NetTCPConnection -LocalPort $Port -State Listen -ErrorAction SilentlyContinue) }

function Format-Age {
    param([datetime]$Since)
    $span = (Get-Date) - $Since
    if ($span.TotalHours -ge 1) { "{0} sa {1} dk" -f [int][Math]::Floor($span.TotalHours), $span.Minutes }
    elseif ($span.TotalMinutes -ge 1) { "{0} dk" -f [int][Math]::Floor($span.TotalMinutes) }
    else { "{0} sn" -f [int]$span.TotalSeconds }
}

# What this project leaves running, found by what each process does — the port it holds, the script it runs — and never
# by name alone: a node or a dotnet may be an editor's or an AI tool's (the Angular CLI's `ng.js mcp` is one). Each item
# is the top of its own process tree; Port is set for a server found by its port.
function Get-Leftovers {
    $processes = @{}
    foreach ($p in Get-CimInstance Win32_Process) { $processes[[int]$p.ProcessId] = $p }
    $repo = $PSScriptRoot.TrimEnd('\')
    $roots = @{}
    $add = {
        param($Process, [string]$What, $Port)
        # Found twice — by its port and by its script — it stays the port's entry: only that one says which port it holds.
        if ($roots.ContainsKey([int]$Process.ProcessId) -and $roots[[int]$Process.ProcessId].Port) { return }
        $age = if ($Process.CreationDate) { Format-Age $Process.CreationDate } else { "" }
        $roots[[int]$Process.ProcessId] = [pscustomobject]@{ Pid = [int]$Process.ProcessId; What = $What; Port = $Port; Age = $age }
    }

    # A server on a port this project uses. A `dotnet watch` above it goes with it, or it would start the server again.
    foreach ($server in @(@{ Port = $apiPort; What = "Backend" }, @{ Port = $webPort; What = "Angular" })) {
        $listener = Get-NetTCPConnection -LocalPort $server.Port -State Listen -ErrorAction SilentlyContinue | Select-Object -First 1
        $owner = if ($listener) { $processes[[int]$listener.OwningProcess] }
        if (-not $owner) { continue }
        $root = $owner
        for ($level = 0; $level -lt 4; $level++) {
            $parent = $processes[[int]$root.ParentProcessId]
            if ($parent -and $parent.Name -eq "dotnet.exe" -and $parent.CommandLine -match '\b(watch|run|exec)\b') { $root = $parent } else { break }
        }
        $how = if ($root.ProcessId -ne $owner.ProcessId) { "dotnet watch" } else { $owner.Name -replace '\.exe$', '' }
        & $add $root "$($server.What) · $how" $server.Port
    }

    foreach ($p in $processes.Values) {
        $line = "$($p.CommandLine)"
        # A publish: its tab (the script is inside the encoded command) or a run from a terminal.
        if ($p.Name -in "pwsh.exe", "powershell.exe") {
            $text = $line
            if ($line -match '-EncodedCommand\s+(\S+)') {
                try { $text += " " + [Text.Encoding]::Unicode.GetString([Convert]::FromBase64String($Matches[1])) } catch { }
            }
            if ($text -match 'Publish\.ps1') { & $add $p "Yayın paketi" $null }
        }
        elseif ($p.Name -eq "cloudflared.exe" -and $line -match 'tunnel\s+run\s+kuyumsmart') { & $add $p "Cloudflare tüneli" $null }
        # npm's shim quotes the script path: `node "…\ng.js" serve`.
        elseif ($p.Name -eq "node.exe" -and $line -match 'ng\.js"?\s+(serve|build)' -and $line -notmatch 'mcp' -and
            $line.Replace('/', '\').IndexOf($repo, [StringComparison]::OrdinalIgnoreCase) -ge 0) { & $add $p "Angular derlemesi" $null }
        elseif ($p.Name -eq "dotnet.exe" -and $line.Replace('/', '\') -match 'publish\s+src\\backend\\Api') { & $add $p "dotnet publish" $null }
    }

    # Never this window or what hosts it; and what sits under another found item goes with that one.
    $own = [System.Collections.Generic.HashSet[int]]::new()
    $id = $PID
    while ($id -and $processes.ContainsKey($id) -and $own.Add($id)) { $id = [int]$processes[$id].ParentProcessId }
    foreach ($id in @($roots.Keys)) {
        $drop = $own.Contains($id)
        $up = [int]$processes[$id].ParentProcessId
        $depth = 0
        while (-not $drop -and $up -and $processes.ContainsKey($up) -and $depth -lt 25) {
            if ($roots.ContainsKey($up)) { $drop = $true }
            $up = [int]$processes[$up].ParentProcessId
            $depth++
        }
        if ($drop) { $roots.Remove($id) }
    }
    @($roots.Values | Sort-Object Pid)
}

# A process and everything under it (npm → node, dotnet watch → dotnet): taskkill /T, which "ends the specified
# process and any child processes started by it" (taskkill docs). Not Process.Kill($true): on a pwsh → npm → cmd → node
# tree, the shape of an `npm start` tab, it left the last node running (an `ng serve` that kept port 4201) — found when
# K closed a tab and the dev server stayed up. One that is already gone is not an error; the callers that care look
# again afterwards.
function Stop-ProcessTree {
    param([int]$ProcessId)
    taskkill /PID $ProcessId /T /F 2>&1 | Out-Null
}

function Stop-Leftover {
    param([object[]]$Items)
    foreach ($item in $Items) { Stop-ProcessTree $item.Pid }
}

# Gets the ports free, or says why not. What holds one is named and closing it is one answer away — never on its own,
# since it may be work in progress. A server already on a port would make the new one fail in its tab, out of sight —
# or, for a build, lock its files. Returns "free", "refused", or — with -AllowSkip, which adds "S = go on without" —
# "skipped".
function Request-FreePorts {
    param([int[]]$Ports, [switch]$AllowSkip)
    while ($true) {
        if (-not ($Ports | Where-Object { Test-Port $_ })) { return "free" }
        $busy = @(Get-Leftovers | Where-Object { $_.Port -in $Ports })
        if ($busy.Count -eq 0) { return "free" }
        Write-Host ""
        foreach ($item in $busy) {
            Write-Parts "! ", "Yellow", "Port $($item.Port) kullanımda  ", "White", $item.What, "Yellow", "  PID $($item.Pid) · $($item.Age)", "DarkGray"
        }
        $question = if ($AllowSkip) { "  e = kapat · Enter = ben kapatırım, yeniden bakın · S = bakmadan geç" } else { "  Kapatılsın mı?  e = kapat · Enter = hayır" }
        $answer = Read-Host $question
        if ($null -eq $answer) { return $(if ($AllowSkip) { "skipped" } else { "refused" }) }
        switch ($answer.Trim().ToLowerInvariant()) {
            "e" { Stop-Leftover $busy; Start-Sleep -Seconds 1 }
            "s" { if ($AllowSkip) { return "skipped" } else { return "refused" } }
            default { if (-not $AllowSkip) { return "refused" } }
        }
    }
}

function Assert-PortsFree {
    param([int[]]$Ports)
    if ((Request-FreePorts $Ports) -ne "free") {
        Stop-WithError "Port boş değil — önce onu kapatın. Menüden 7, açık kalanların hepsini bulup kapatır."
    }
}

# 7 — what a run left going: shown, and closed on request.
function Invoke-Cleanup {
    Write-Host ""
    Write-Step "Açık kalanlar aranıyor…"
    $found = @(Get-Leftovers)
    if ($found.Count -eq 0) {
        Write-Parts "✓ ", "Green", "Açık kalan yok", "Green", ": backend, Angular, tünel ve yayın kapalı.", "White"
        Write-Host ""
        Exit-Script 0
    }
    Write-Host ""
    for ($i = 0; $i -lt $found.Count; $i++) {
        $item = $found[$i]
        $port = if ($item.Port) { ":$($item.Port)" } else { "" }
        Write-Parts "$($i + 1)  ", "Cyan", $item.What.PadRight(32), "White", $port.PadRight(7), "Yellow", "PID $($item.Pid)  ·  $($item.Age)", "DarkGray"
    }
    Write-Host ""
    $answer = Read-Host "  Kapatılsın mı?  e = hepsi · numara = biri (örn. 1,3) · Enter = hayır"
    $chosen = @()
    if ($null -ne $answer -and $answer.Trim() -ieq "e") { $chosen = $found }
    elseif ($null -ne $answer -and $answer -match '^\s*\d+([,\s]+\d+)*\s*$') {
        $numbers = @($answer -split '[,\s]+' | Where-Object { $_ } | ForEach-Object { [int]$_ } | Sort-Object -Unique)
        $chosen = @($numbers | Where-Object { $_ -ge 1 -and $_ -le $found.Count } | ForEach-Object { $found[$_ - 1] })
    }
    Write-Host ""
    if ($chosen.Count -eq 0) {
        Write-Step "Hiçbir şey kapatılmadı."
        Write-Host ""
        Exit-Script 0
    }
    Stop-Leftover $chosen
    Start-Sleep -Seconds 1
    $alive = @($chosen | Where-Object { Get-Process -Id $_.Pid -ErrorAction SilentlyContinue })
    if ($alive.Count -lt $chosen.Count) {
        Write-Parts "✓ ", "Green", "Kapatıldı", "Green", ": ", "White", "$($chosen.Count - $alive.Count)", "Cyan", " süreç ağacı.", "White"
    }
    foreach ($item in $alive) { Write-Parts "✗ ", "Red", "Kapanmadı: ", "Red", "$($item.What)  PID $($item.Pid)", "White" }
    Write-Host ""
    Exit-Script $(if ($alive.Count -gt 0) { 1 } else { 0 })
}

$script:built = $false

# The RFID app's endpoint: a COPY_ONLY backup of the PROD database, opened as KuyumSmartBackup. Its token lives in
# src/backend/Api/.env as PROD_BACKUP_TOKEN, never here.
$backupEndpoint = "https://rfid.kuyumsmart.com.tr/api/restoreTestDB"

function Get-EnvValue {
    param([string]$Name)
    $file = Join-Path $apiPath ".env"
    if (-not (Test-Path $file)) { return $null }
    foreach ($line in Get-Content $file) {
        if ($line -match "^\s*$([regex]::Escape($Name))\s*=\s*(.*)$") { return $Matches[1].Trim().Trim('"') }
    }
    $null
}

# A backup of PROD as it stands, or no migration: whatever the endpoint says, said here.
function Invoke-ProdBackup {
    $token = Get-EnvValue "PROD_BACKUP_TOKEN"
    if (-not $token) { Stop-WithError "src/backend/Api/.env içinde PROD_BACKUP_TOKEN yok: yedek alınamaz, migration uygulanmadı." }
    Write-Step "PROD veritabanının yedeği alınıyor (KuyumSmartBackup)…"
    $uri = "$backupEndpoint`?token=$([uri]::EscapeDataString($token))&type=backup"
    try { $answer = Invoke-RestMethod $uri -TimeoutSec 900 -UseBasicParsing }
    catch { Stop-WithError @("Yedek alınamadı, migration uygulanmadı:", $_.Exception.Message) }
    if ($answer.success -ne $true) {
        Stop-WithError @("Yedek alınamadı, migration uygulanmadı. Endpoint'in cevabı:", "$($answer.message) $($answer.error)".Trim())
    }
    Write-Step "Yedek alındı — cevap: $($answer.message)" -Mark "✓" -Color Green
}

# `dotnet ef` against the PROD database: the production settings for this one call, put back afterwards. The first
# call builds; the rest reuse that build.
function Invoke-ProdEf {
    param([string[]]$Arguments)
    $saved = @{}
    foreach ($name in $prodEnvironment.Keys) {
        $saved[$name] = [Environment]::GetEnvironmentVariable($name, "Process")
        [Environment]::SetEnvironmentVariable($name, $prodEnvironment[$name], "Process")
    }
    $efArguments = @("ef") + $Arguments + @("--project", "..\Infrastructure", "--startup-project", ".")
    if ($script:built) { $efArguments += "--no-build" }
    Push-Location $apiPath
    try {
        # Windows PowerShell turns a native command's stderr line into a terminating error under "Stop".
        $ErrorActionPreference = "Continue"
        $output = & dotnet @efArguments 2>&1 | ForEach-Object { "$_" }
        $exitCode = $LASTEXITCODE
    }
    finally {
        Pop-Location
        foreach ($name in $saved.Keys) { [Environment]::SetEnvironmentVariable($name, $saved[$name], "Process") }
    }
    if ($exitCode -eq 0) { $script:built = $true }
    [pscustomobject]@{ Output = @($output); ExitCode = $exitCode }
}

# The migrations this build has, each marked applied or pending on the PROD database.
function Get-ProdMigrations {
    if ($script:built) { Write-Step "PROD veritabanının migration'ları yeniden okunuyor…" }
    else { Write-Step "Backend derleniyor, PROD veritabanının migration'ları soruluyor…" }
    $listed = Invoke-ProdEf @("migrations", "list")
    # Unreachable, EF still lists them all and exits 0 — only without the "(Pending)" marks, which would read as
    # "nothing missing".
    $blind = $listed.Output | Where-Object { $_ -match "Pending status not shown|Continuing without the information provided by the database" }
    if ($listed.ExitCode -ne 0 -or $blind) {
        $listed.Output | Where-Object { $_ -notmatch "warning NU\d+" } | ForEach-Object { Write-Host "    $_" -ForegroundColor DarkGray }
        Stop-WithError "PROD veritabanına ulaşılamadı ya da migration'ları okunamadı — yukarıya bakın."
    }
    foreach ($line in $listed.Output) {
        if ($line -match '^\s*(\d{14}_\S+)(\s+\(Pending\))?\s*$') {
            [pscustomobject]@{ Name = $Matches[1]; Pending = [bool]$Matches[2] }
        }
    }
}

# What each migration in an EF script does, in a phrase, and every step that can lose data — so nobody has to read
# the SQL unless a step is flagged. An idempotent script puts each step of a migration in its own BEGIN … END; block
# under that migration's id, so a block nothing here names is still counted, as "diğer adım".
function Get-MigrationDigest {
    param([string]$SqlPath)
    $kinds = [ordered]@{
        'sp_rename'                                         = "ad değişikliği"
        '\bCREATE TABLE\b'                                  = "yeni tablo"
        '\bALTER TABLE\b.*\bADD\s+\['                       = "sütun ekleme"
        '\bALTER TABLE\b.*\bADD CONSTRAINT\b'               = "kısıt"
        '\bCREATE\s+(UNIQUE\s+)?(NONCLUSTERED\s+)?INDEX\b'  = "indeks"
        '\bDROP INDEX\b'                                    = "indeks kaldırma"
        '(?<!ON )\bUPDATE\s+\[?\w'                          = "veri güncelleme"
        '\bINSERT\s+INTO\s+(?!\[?__EFMigrationsHistory)'     = "veri ekleme"
    }
    # "ON DELETE CASCADE" on a foreign key deletes nothing now: only a statement that starts with DELETE does.
    $dangers = [ordered]@{
        '\bDROP TABLE\b'                   = "tablo silme"
        '\bDROP COLUMN\b'                  = "sütun silme"
        '\bALTER COLUMN\b'                 = "sütun tipi değişikliği"
        '(?<!ON )\bDELETE\s+(FROM\s+)?\[?\w' = "satır silme"
        '\bTRUNCATE TABLE\b'               = "tablo boşaltma"
    }

    $digest = [ordered]@{}
    $flagged = @()
    $current = $null
    $block = $null
    foreach ($line in Get-Content $SqlPath -Encoding UTF8) {
        if ($line -match "\[MigrationId\] = N'(\d{14}_[^']+)'") {
            $current = $Matches[1]
            if (-not $digest.Contains($current)) { $digest[$current] = [ordered]@{} }
            continue
        }
        $trimmed = $line.Trim()
        if ($null -eq $block) {
            if ($trimmed -eq "BEGIN") { $block = [System.Collections.Generic.List[string]]::new(); $depth = 1 }
            continue
        }
        # A migration's own SQL may open blocks of its own: only the END that closes the step's BEGIN ends it.
        if ($trimmed -match '^BEGIN$') { $depth++ }
        elseif ($trimmed -match '^END;?$') { $depth-- }
        if ($depth -gt 0) { $block.Add($line); continue }

        # The block's end: the migration's own bookkeeping row says nothing about it.
        $lines = $block
        $block = $null
        if (-not $current -or ($lines -join "`n") -match '__EFMigrationsHistory') { continue }
        $named = $false
        foreach ($blockLine in $lines) {
            foreach ($pattern in $kinds.Keys) {
                if ($blockLine -match $pattern) { $digest[$current][$kinds[$pattern]] = 1 + [int]$digest[$current][$kinds[$pattern]]; $named = $true }
            }
            foreach ($pattern in $dangers.Keys) {
                if ($blockLine -match $pattern) {
                    $digest[$current][$dangers[$pattern]] = 1 + [int]$digest[$current][$dangers[$pattern]]
                    $named = $true
                    $snippet = $blockLine.Trim()
                    if ($snippet.Length -gt 90) { $snippet = $snippet.Substring(0, 87) + "…" }
                    $flagged += [pscustomobject]@{ Migration = $current; What = $dangers[$pattern]; Sql = $snippet }
                }
            }
        }
        if (-not $named) { $digest[$current]["diğer adım"] = 1 + [int]$digest[$current]["diğer adım"] }
    }
    [pscustomobject]@{ Migrations = $digest; Flagged = $flagged }
}

# ─── Tabs and the status they report ──────────────────────────────────────────

$script:started = @()
$script:tabFlags = @{}   # a started tab's encoded command → the flag file that tells its shell to exit

# Windows Terminal puts a new tab in front of the one that opened it and has no "open in the background". So this
# window's own tab is found once, through UI Automation, by a title nothing else has, and each new tab is followed by
# a `focus-tab` back to it (see Start-Tab) — which keeps this window where the user is. Anywhere it cannot be found
# (another terminal, no UI Automation) nothing happens at all.
$script:homeTab = $null
$script:homeWindow = $null
$script:tabCondition = $null
$script:homeTried = $false

function Initialize-HomeTab {
    if ($script:homeTried) { return }
    $script:homeTried = $true
    # Not $env:WT_SESSION: a script opened by double-click is handed to Terminal by Windows, which cannot add that
    # variable to a process that is already running — it is empty there, set only in a tab Terminal started itself.
    # Terminal's own process is the test.
    if (-not (Get-Process WindowsTerminal -ErrorAction SilentlyContinue)) { return }
    $previousTitle = $Host.UI.RawUI.WindowTitle
    try {
        Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes -ErrorAction Stop
        $element = [System.Windows.Automation.AutomationElement]
        $scope = [System.Windows.Automation.TreeScope]
        $unique = "KuyumSmart-" + [guid]::NewGuid().ToString("N")
        $Host.UI.RawUI.WindowTitle = $unique
        $script:tabCondition = [System.Windows.Automation.PropertyCondition]::new($element::ControlTypeProperty, [System.Windows.Automation.ControlType]::TabItem)
        $named = [System.Windows.Automation.AndCondition]::new($script:tabCondition, [System.Windows.Automation.PropertyCondition]::new($element::NameProperty, $unique))
        $windows = [System.Windows.Automation.PropertyCondition]::new($element::ClassNameProperty, "CASCADIA_HOSTING_WINDOW_CLASS")
        for ($try = 0; $try -lt 8 -and -not $script:homeTab; $try++) {
            Start-Sleep -Milliseconds 150
            foreach ($window in $element::RootElement.FindAll($scope::Children, $windows)) {
                $hit = $window.FindFirst($scope::Descendants, $named)
                if ($hit) { $script:homeTab = $hit; $script:homeWindow = $window; break }
            }
        }
    }
    catch { $script:homeTab = $null }
    finally { $Host.UI.RawUI.WindowTitle = $previousTitle }
}

# This window's tab index right now, or -1: tabs may have been closed or moved since it was found. Windows Terminal has
# no way to ask its own index, which is the only thing UI Automation is used for here.
function Get-HomeTabIndex {
    if (-not $script:homeTab) { return -1 }
    try {
        $tabs = $script:homeWindow.FindAll([System.Windows.Automation.TreeScope]::Descendants, $script:tabCondition)
        for ($i = 0; $i -lt $tabs.Count; $i++) {
            if ([System.Windows.Automation.Automation]::Compare($tabs[$i], $script:homeTab)) { return $i }
        }
    }
    catch { }
    -1
}

# A Windows Terminal tab running $Command. Encoded, so wt never reads a ';' in it as its own separator — and the
# encoded text is how this window finds the tab again to close it. After the command the shell waits for a flag file and
# then exits with 0 (see Stop-Tabs for why): a command that ends or crashes by itself leaves the tab open with its output
# and a one-line note, until this window closes it.
function Start-Tab {
    param([string]$Title, [string]$Directory, [string]$Command, [string]$TabColor)
    Initialize-HomeTab
    $folder = Join-Path ([IO.Path]::GetTempPath()) "KuyumSmart"
    New-Item -ItemType Directory -Force $folder | Out-Null
    $flag = Join-Path $folder "tab-close-$([guid]::NewGuid().ToString('N')).flag"
    $quoted = $flag.Replace("'", "''")
    $Command += "`nif (-not (Test-Path -LiteralPath '$quoted')) { Write-Host ''; Write-Host '[bitti — bu sekme menüdeki K ile kapanır; Ctrl+C ile kendin kullanabilirsin]' -ForegroundColor DarkGray }" +
        "`nwhile (-not (Test-Path -LiteralPath '$quoted')) { Start-Sleep -Milliseconds 500 }" +
        "`nexit 0"
    $encoded = [Convert]::ToBase64String([Text.Encoding]::Unicode.GetBytes($Command))
    $script:tabFlags[$encoded] = $flag
    $wtArgs = @("-w", "0", "new-tab", "-d", $Directory, "--title", $Title, "--suppressApplicationTitle")
    if ($TabColor) { $wtArgs += @("--tabColor", $TabColor) }
    $wtArgs += @("pwsh", "-NoExit", "-EncodedCommand", $encoded)
    # The new tab takes the focus. wt's own `focus-tab -t N`, in the same command line (`wt new-tab … ; focus-tab -t 1` in
    # the command-line-arguments docs), puts it back on this window's tab: Terminal does both in order, with nothing to
    # wait for. Where the index is unknown the new tab simply keeps the focus.
    $homeIndex = Get-HomeTabIndex
    if ($homeIndex -ge 0) { $wtArgs += @(";", "focus-tab", "-t", "$homeIndex") }
    wt @wtArgs
    $script:started += $encoded
}

# The tabs this window started — or, with $Encoded, only those of the given commands.
function Get-StartedTabs {
    param([string[]]$Encoded = $script:started)
    # Nothing to look for finds nothing: an empty or $null entry would make "**" match every pwsh on the machine.
    $Encoded = @($Encoded | Where-Object { $_ })
    if ($Encoded.Count -eq 0) { return }
    Get-CimInstance Win32_Process -Filter "Name='pwsh.exe'" |
        Where-Object { $commandLine = $_.CommandLine; $Encoded | Where-Object { $commandLine -like "*$_*" } }
}

# Closes the tabs this window started — or only the given ones — the way Terminal wants. A shell killed from outside leaves
# its tab open with a non-zero exit code and a notice (`closeOnExit` "graceful", Windows Terminal profile docs). So what
# runs under each shell is ended, its flag file is laid, and the shell, which is waiting for that file (Start-Tab), exits
# with 0 by itself and Terminal closes the tab. A shell still there after a few seconds is ended too. Returns how many
# tabs it found.
function Stop-Tabs {
    param([string[]]$Encoded = $script:started)
    $Encoded = @($Encoded | Where-Object { $_ })
    $tabs = @(Get-StartedTabs $Encoded)
    if ($tabs.Count -eq 0) { return 0 }
    $everything = Get-CimInstance Win32_Process
    foreach ($tab in $tabs) {
        foreach ($key in @($script:tabFlags.Keys)) {
            if ($tab.CommandLine -like "*$key*") { [IO.File]::WriteAllText($script:tabFlags[$key], "") }
        }
        foreach ($child in @($everything | Where-Object { $_.ParentProcessId -eq $tab.ProcessId -and $_.Name -notin "conhost.exe", "OpenConsole.exe" })) {
            Stop-ProcessTree $child.ProcessId
        }
    }
    $deadline = (Get-Date).AddSeconds(5)
    while ((Get-Date) -lt $deadline -and @($tabs | Where-Object { Get-Process -Id $_.ProcessId -ErrorAction SilentlyContinue }).Count -gt 0) {
        Start-Sleep -Milliseconds 200
    }
    foreach ($tab in $tabs) {
        if (Get-Process -Id $tab.ProcessId -ErrorAction SilentlyContinue) { Stop-ProcessTree $tab.ProcessId }
    }
    foreach ($key in @($Encoded)) {
        if ($script:tabFlags.ContainsKey($key)) { Remove-Item -LiteralPath $script:tabFlags[$key] -ErrorAction SilentlyContinue }
    }
    $tabs.Count
}

function Test-Tunnel {
    try {
        Invoke-WebRequest "https://api.kuyumsmart.com/healthz" -UseBasicParsing -TimeoutSec 5 | Out-Null
        $true
    }
    catch {
        # Any answer from the backend means the tunnel is up; 530 is Cloudflare saying it reaches nothing.
        $code = 0
        if ($_.Exception.Response) { $code = [int]$_.Exception.Response.StatusCode }
        $code -gt 0 -and $code -ne 530
    }
}

# How long each part took to answer the last time it did, per mode ("Local|Backend" → seconds): the wait shows it as the
# time to expect. Kept in the temp folder; a missing or unreadable file just means no estimate.
function Get-ReadyTimes {
    $file = Join-Path ([IO.Path]::GetTempPath()) "KuyumSmart\ready-times.json"
    try { $times = Get-Content $file -Raw -ErrorAction Stop | ConvertFrom-Json -AsHashtable } catch { $times = $null }
    if ($times -is [hashtable]) { $times } else { @{} }
}

function Save-ReadyTime {
    param([string]$Key, [int]$Seconds)
    $times = Get-ReadyTimes
    $times[$Key] = $Seconds
    $folder = Join-Path ([IO.Path]::GetTempPath()) "KuyumSmart"
    try {
        New-Item -ItemType Directory -Force $folder | Out-Null
        $times | ConvertTo-Json | Set-Content (Join-Path $folder "ready-times.json") -Encoding utf8
    }
    catch { }
}

# Waits for every part to answer, with a line that counts the time and a permanent line for each part as it comes up.
# Returns $true when Esc ended the wait, $false otherwise.
function Wait-Ready {
    param([object[]]$Parts, [string]$Mode, [int]$Minutes = 4)
    $start = Get-Date
    $waiting = [System.Collections.ArrayList]@($Parts)
    $times = Get-ReadyTimes
    $hint = if ([Console]::IsInputRedirected) { "" } else { "   Esc = iptal" }
    $live = $false
    while ($waiting.Count -gt 0 -and ((Get-Date) - $start).TotalMinutes -lt $Minutes) {
        foreach ($part in @($waiting)) {
            if (& $part.Ready) {
                $name = $part.Name.Trim()
                if ($live) { Clear-LiveLine; $live = $false }
                Write-Parts "✓ ", "Green", "$name hazır", "White", "  $($part.Where)", "DarkGray", "  $(Format-Took ((Get-Date) - $start))", "Cyan"
                Save-ReadyTime "$Mode|$name" ([int]((Get-Date) - $start).TotalSeconds)
                $waiting.Remove($part)
            }
        }
        if ($waiting.Count -eq 0) { break }
        # A second of waiting, the line redrawn twice in it, that answers Esc within a tenth of a second. The estimate is
        # the slowest of the parts still to come, as they took last time.
        $expected = ($waiting | ForEach-Object { $times["$Mode|$($_.Name.Trim())"] } | Where-Object { $_ } | Measure-Object -Maximum).Maximum
        for ($wait = 0; $wait -lt 10; $wait++) {
            if ($wait % 5 -eq 0) {
                $line = @("› ", "Yellow", "$(($waiting | ForEach-Object { $_.Name.Trim() }) -join ', ') bekleniyor", "White", "  $(Format-Took ((Get-Date) - $start))", "Yellow")
                if ($expected) { $line += " / ~$(Format-Took ([TimeSpan]::FromSeconds($expected)))", "DarkGray" }
                Write-LiveLine ($line + $hint + "DarkGray")
                $live = $true
            }
            Start-Sleep -Milliseconds 100
            if (Test-CancelKey) { Clear-LiveLine; return $true }
        }
    }
    if ($live) { Clear-LiveLine }
    foreach ($part in $waiting) {
        Write-Step "$($part.Name.Trim()) $Minutes dakikada açılmadı — '$($part.Tab)' sekmesine bakın." -Mark "✗" -Color Red
    }
    $false
}

function Show-Status {
    param([object[]]$Parts)
    foreach ($part in $Parts) {
        if (& $part.Ready) { Write-Step "$($part.Name) çalışıyor  $($part.Where)" -Mark "✓" -Color Green }
        else { Write-Step "$($part.Name) çalışmıyor — '$($part.Tab)' sekmesine bakın." -Mark "✗" -Color Red }
    }
}

# ─── 4 · PROD migrations ──────────────────────────────────────────────────────

# What PROD lacks, shown: each pending migration in a phrase and every step that can lose data. Nothing is changed.
# Returns what Invoke-ProdMigrationApply takes — or $null, after saying so, when PROD has nothing pending.
function Show-ProdMigrationPlan {
    Write-Host ""
    $migrations = @(Get-ProdMigrations)
    $pending = @($migrations | Where-Object Pending)
    if ($pending.Count -eq 0) {
        Write-Parts "✓ ", "Green", "PROD veritabanı güncel", "Green", ": uygulanacak migration yok.", "White"
        return $null
    }

    Write-Step "Kodda migration'ı yazılmamış model değişikliği var mı bakılıyor…"
    $model = Invoke-ProdEf @("migrations", "has-pending-model-changes")
    if ($model.ExitCode -ne 0) {
        Stop-WithError @("Kodda migration'ı yazılmamış bir model değişikliği var: PROD bu kodla uyuşmaz.",
            "Önce migration'ı ekleyin (dotnet ef migrations add …), sonra tekrar deneyin.")
    }

    # Idempotent from the last applied one: it skips whatever is already there, whatever happens meanwhile.
    $lastApplied = @($migrations | Where-Object { -not $_.Pending } | Select-Object -Last 1)
    $from = if ($lastApplied) { $lastApplied[0].Name } else { "0" }
    $folder = Join-Path ([IO.Path]::GetTempPath()) "KuyumSmart"
    New-Item -ItemType Directory -Force $folder | Out-Null
    $sqlPath = Join-Path $folder "prod-migration-$(Get-Date -Format 'yyyyMMdd-HHmmss').sql"
    $generated = Invoke-ProdEf @("migrations", "script", $from, "--idempotent", "--output", $sqlPath)
    if ($generated.ExitCode -ne 0 -or -not (Test-Path $sqlPath)) {
        $generated.Output | ForEach-Object { Write-Host "    $_" -ForegroundColor DarkGray }
        Stop-WithError "Migration SQL'i üretilemedi — yukarıya bakın."
    }
    $digest = Get-MigrationDigest $sqlPath

    Write-Host ""
    Write-BoxTop "PROD'a uygulanacak · $($pending.Count) migration" -Color Yellow
    Write-BoxRow -Border Yellow
    foreach ($migration in $pending) {
        $kinds = $digest.Migrations[$migration.Name]
        $summary = if ($kinds -and $kinds.Count) { ($kinds.Keys | ForEach-Object { "$($kinds[$_]) $_" }) -join " · " } else { "veritabanında değişiklik yok" }
        Write-BoxRow -Border Yellow -Parts "• ", "Yellow", $migration.Name, "White"
        Write-BoxRow -Border Yellow -Parts "  ", "Gray", $summary, "Gray"
    }
    Write-BoxRow -Border Yellow
    if ($digest.Flagged.Count -eq 0) {
        Write-BoxRow -Border Yellow -Parts "✓ ", "Green", "Veri silebilecek adım yok.", "Green"
    }
    else {
        Write-BoxRow -Border Yellow -Parts "⚠ ", "Red", "Veri silebilecek adımlar — bunlara bakın:", "Red"
        foreach ($group in $digest.Flagged | Group-Object Migration, What) {
            $first = $group.Group[0]
            Write-BoxRow -Border Yellow -Parts "  ", "Gray", "$($group.Count) $($first.What) · $($first.Migration)", "Red"
        }
    }
    Write-BoxRow -Border Yellow
    Write-BoxBottom -Color Yellow
    foreach ($danger in $digest.Flagged) { Write-Host "    $($danger.Sql)" -ForegroundColor DarkRed }
    Write-Step "SQL'in tamamı: $sqlPath"
    Write-Step "Yayınla birlikteyse sıra: app_offline.htm → bu adım → yeni dosyalar → app_offline.htm'yi sil"
    [pscustomobject]@{ Pending = $pending; Flagged = $digest.Flagged }
}

# Applies what Show-ProdMigrationPlan showed: asks for "PROD", has the RFID app back PROD up, and runs the migrations
# only once that backup says it succeeded.
function Invoke-ProdMigrationApply {
    param([pscustomobject]$Plan)
    $pending = $Plan.Pending
    $points = @("Önce yedek alınır; alınamazsa hiçbir şey uygulanmaz",
        "Sitede app_offline.htm olmalı: eski kod çalışmasın",
        "PROD veritabanının yapısı değişecek", "Yukarıdaki migration'lar sırayla uygulanır")
    if ($Plan.Flagged.Count -gt 0) { $points += "İşaretli adımlar veri siler: geri dönüş yedekten olur" }
    Confirm-Prod "DİKKAT · PROD MIGRATION" $points

    Write-Host ""
    Invoke-ProdBackup
    Write-Step "Uygulanıyor…"
    $update = Invoke-ProdEf @("database", "update")
    $update.Output | Where-Object { $_ -match "Applying migration|No migrations were applied|Done\.|error|fail" -and $_ -notmatch "warning NU\d+" } |
        ForEach-Object { Write-Host "    $_" -ForegroundColor DarkGray }
    if ($update.ExitCode -ne 0) {
        $update.Output | Select-Object -Last 15 | ForEach-Object { Write-Host "    $_" -ForegroundColor DarkGray }
        Stop-WithError "Migration uygulanamadı — yukarıya bakın. Uygulananlar geri alınmadı; listeyi yeniden okumak için 4'ü tekrar seçin."
    }

    $left = @(Get-ProdMigrations | Where-Object Pending)
    if ($left.Count -gt 0) { Stop-WithError (@("Uygulandı denildi ama hâlâ eksik görünenler var:") + ($left | ForEach-Object { "  · $($_.Name)" })) }
    Write-Host ""
    Write-Parts "✓ ", "Green", "PROD veritabanı güncel", "Green", ": ", "White", "$($pending.Count)", "Cyan", " migration uygulandı.", "White"
}

# 4 — what is missing, then the question.
function Invoke-ProdMigration {
    # The build writes into the backend's bin, which a running backend holds.
    Assert-PortsFree @($apiPort)
    $plan = Show-ProdMigrationPlan
    if ($plan) { Invoke-ProdMigrationApply $plan }
    Write-Host ""
    Exit-Script 0
}

# ─── 5 / 6 · Publish package ──────────────────────────────────────────────────

# The steps Publish.ps1 reports in its status file, as each reads while it runs and once it is done.
$publishSteps = [ordered]@{
    angular = @{ Doing = "Angular derleniyor"; Done = "Angular derlendi" }
    dotnet  = @{ Doing = ".NET yayınlanıyor"; Done = ".NET yayınlandı" }
    extras  = @{ Doing = ".env ve app_offline.htm yazılıyor"; Done = ".env ve app_offline.htm hazır" }
}

# Publish.ps1 holds this named lock while it runs, wherever it was started from.
function Test-PublishRunning {
    $lock = $null
    if ([System.Threading.Mutex]::TryOpenExisting("Global\KuyumSmart.Publish", [ref]$lock)) { $lock.Dispose(); return $true }
    $false
}

function Format-Took { param([TimeSpan]$Span) "{0}:{1:00}" -f [int][Math]::Floor($Span.TotalMinutes), $Span.Seconds }

# One line of live progress, from text/colour pairs. Without -Final it stays open, and the next call rewrites it in place;
# Clear-LiveLine wipes it. Used by the publish steps and by the wait for a launch.
function Write-LiveLine {
    param([string[]]$Parts, [switch]$Final)
    Write-Host "`r  " -NoNewline
    $length = 0
    for ($i = 0; $i -lt $Parts.Count; $i += 2) {
        Write-Host $Parts[$i] -ForegroundColor $Parts[$i + 1] -NoNewline
        $length += $Parts[$i].Length
    }
    Write-Host (" " * [Math]::Max(0, 80 - $length)) -NoNewline:(-not $Final)
}

function Clear-LiveLine { Write-Host ("`r" + (" " * 80) + "`r") -NoNewline }

# True once Esc is pressed. Nothing to read when the input is redirected (a test, a pipe).
function Test-CancelKey {
    if ([Console]::IsInputRedirected) { return $false }
    while ([Console]::KeyAvailable) {
        if ([Console]::ReadKey($true).Key -eq [ConsoleKey]::Escape) { return $true }
    }
    $false
}

# Ends a publish that is still running — its tab's whole process tree, npm, node and dotnet included — and empties the
# package it left half made. Only a folder Publish.ps1 marked unfinished is touched. Returns "none" (nothing to empty),
# "emptied" or "stuck" (something still holds a file in it).
function Stop-PublishRun {
    param([string]$PackageFolder, [string[]]$Tabs)
    # Only the publish tab: tabs of a dev server started earlier from this window are not this run's to close.
    [void](Stop-Tabs $Tabs)
    if (-not $PackageFolder -or -not (Test-Path (Join-Path $PackageFolder ".publish-incomplete"))) { return "none" }
    # The killed tree lets go of its files a moment later.
    for ($try = 0; $try -lt 6; $try++) {
        try {
            Get-ChildItem $PackageFolder -Force | Remove-Item -Recurse -Force -ErrorAction Stop
            return "emptied"
        }
        catch { Start-Sleep -Milliseconds 500 }
    }
    "stuck"
}

# Follows Publish.ps1 through its status file until it says done or failed. The build's own output stays in its tab.
# $State is the caller's: Folder (the package, once the .NET step names it) and Settled (the run ended by itself or was
# already ended here), so a caller that is interrupted knows whether a build is still going.
function Wait-Publish {
    param([string]$StatusFile, [hashtable]$State)
    $started = Get-Date
    $stepStarted = $started
    $current = $null
    $seen = 0
    $tick = 0
    $canCancel = -not [Console]::IsInputRedirected
    # The step that was running when it all stopped is closed as failed, so no line is left open.
    $failStep = {
        if ($current) { Write-LiveLine "✗ ", "Red", ($publishSteps[$current].Doing), "Red", "  $(Format-Took ((Get-Date) - $stepStarted))", "DarkGray" -Final }
    }
    while ($true) {
        $lines = @(try { Get-Content $StatusFile -ErrorAction Stop } catch { })
        while ($seen -lt $lines.Count) {
            $kind, $detail = $lines[$seen] -split '\|', 2
            $seen++
            $took = Format-Took ((Get-Date) - $stepStarted)
            switch ($kind) {
                { $publishSteps.Contains($_) } {
                    if ($current) { Write-LiveLine "✓ ", "Green", ($publishSteps[$current].Done), "White", "  $took", "Cyan" -Final }
                    $current = $kind
                    $stepStarted = Get-Date
                    if ($kind -eq "dotnet") { $State.Folder = $detail }
                }
                "done" {
                    if ($current) { Write-LiveLine "✓ ", "Green", ($publishSteps[$current].Done), "White", "  $took", "Cyan" -Final }
                    $paths = $detail -split '\|', 2
                    $State.Settled = $true
                    return [pscustomobject]@{ Ok = $true; Folder = $paths[0]; Offline = $paths[1]; Took = Format-Took ((Get-Date) - $started) }
                }
                "failed" {
                    & $failStep
                    $State.Settled = $true
                    return [pscustomobject]@{ Ok = $false; Message = $detail }
                }
            }
        }
        if ($current) {
            Write-LiveLine "› ", "Yellow", "$($publishSteps[$current].Doing)…", "Yellow", "  $(Format-Took ((Get-Date) - $stepStarted))", "DarkGray", $(if ($canCancel) { "   Esc = iptal" } else { "" }), "DarkGray"
        }

        # The tab stays open when the build is over, so a tab that is gone without a word was closed or crashed.
        $tick++
        $elapsed = (Get-Date) - $started
        if ($tick % 5 -eq 0 -and $elapsed.TotalSeconds -gt 20 -and @(Get-StartedTabs $State.Tabs).Count -eq 0) {
            & $failStep
            $State.Settled = $true
            return [pscustomobject]@{ Ok = $false; Message = "Sekme kapandı, yayın paketi tamamlanmadı."; Cleanup = (Stop-PublishRun $State.Folder $State.Tabs); Folder = $State.Folder }
        }
        if ($elapsed.TotalMinutes -gt 30) {
            & $failStep
            $State.Settled = $true
            return [pscustomobject]@{ Ok = $false; Message = "30 dakikada bitmedi."; Cleanup = (Stop-PublishRun $State.Folder $State.Tabs); Folder = $State.Folder }
        }

        # A second's wait that answers Esc within a tenth of it.
        $cancelled = $false
        for ($wait = 0; $wait -lt 10 -and -not $cancelled; $wait++) {
            Start-Sleep -Milliseconds 100
            $cancelled = Test-CancelKey
        }
        if ($cancelled) {
            & $failStep
            $State.Settled = $true
            return [pscustomobject]@{ Ok = $false; Cancelled = $true; Message = "İptal edildi."; Cleanup = (Stop-PublishRun $State.Folder $State.Tabs); Folder = $State.Folder }
        }
    }
}

# After a PROD package: look at what PROD lacks and offer to apply it here — what 4 does, without leaving this window.
function Invoke-PostPublishMigrations {
    param([string]$OfflineFile)
    Write-Host ""
    Write-Parts "› ", "DarkGray", "PROD", "Red", " veritabanında eksik migration var mı bakılıyor…", "White"
    # The look builds the backend into its bin, which a running backend holds (as in 4).
    if ((Request-FreePorts @($apiPort) -AllowSkip) -ne "free") {
        Write-Step "Migration'a BAKILMADI — gerekirse menüden 4." -Mark "✗" -Color Yellow
        return
    }
    $plan = Show-ProdMigrationPlan
    if (-not $plan) { return }
    Write-Host ""
    Write-LabeledPath "app_offline  " $OfflineFile "Yellow"
    Write-Host ""
    $answer = Read-Host "  app_offline.htm sitedeyse e yazın, migration'lar şimdi uygulansın · Enter = şimdi değil"
    if ($null -ne $answer -and $answer.Trim() -ieq "e") { Invoke-ProdMigrationApply $plan }
    else { Write-Step "Uygulanmadı — hazır olunca menüden 4." }
}

# Publish.ps1 does the work in a tab of its own; the choice only picks its -Environment. The tab stays open when it is
# over, so a failure can be read there.
function Invoke-Publish {
    param([string]$Environment)
    if (Test-PublishRunning) {
        Stop-WithError "Başka bir yayın paketi hazırlanıyor — ikisi aynı klasörlere derler. Biri bitince tekrar deneyin."
    }
    $folder = Join-Path ([IO.Path]::GetTempPath()) "KuyumSmart"
    New-Item -ItemType Directory -Force $folder | Out-Null
    $statusFile = Join-Path $folder "publish-status-$(Get-Date -Format 'yyyyMMdd-HHmmss').txt"
    [IO.File]::WriteAllText($statusFile, "")
    $tab = "Yayın paketi"
    $publishScript = Join-Path $PSScriptRoot "Publish.ps1"

    Write-Host ""
    Write-Step "Derleme '$tab' sekmesinde; ayrıntısı orada, burada adımlar:"
    Write-Host ""
    $firstTab = $script:started.Count   # the tab opened next is this publish's
    Start-Tab $tab $PSScriptRoot "& '$publishScript' -Environment $Environment -StatusFile '$statusFile'" $tabColors.Publish
    # Whatever ends this wait without an answer — Ctrl+C — takes the build with it: a tab left building unseen would hold
    # the publish lock and the folders.
    $state = @{ Folder = $null; Settled = $false; Tabs = @($script:started | Select-Object -Skip $firstTab) }
    try { $result = Wait-Publish $statusFile $state }
    finally {
        if (-not $state.Settled) { [void](Stop-PublishRun $state.Folder $state.Tabs) }
        Remove-Item $statusFile -ErrorAction SilentlyContinue
    }

    Write-Host ""
    if (-not $result.Ok) {
        if ($result.Cancelled) { Write-Parts "! ", "Yellow", "Yayın paketi iptal edildi", "Yellow" }
        else { Write-Step "Yayın paketi hazırlanamadı: $($result.Message)" -Mark "✗" -Color Red }
        switch ($result.Cleanup) {
            "emptied" { Write-Step "Yarım kalan paket klasörü boşaltıldı: $($result.Folder)" }
            "stuck" { Write-Step "Yarım kalan paket klasörü boşaltılamadı, bir şey tutuyor: $($result.Folder) — kullanmayın, elle boşaltın." -Mark "!" -Color Yellow }
        }
        if (@(Get-StartedTabs $state.Tabs).Count -gt 0) { Write-Step "Çıktının tamamı '$tab' sekmesinde." }
        Write-Host ""
        Exit-Script 1
    }
    Write-Parts "✓ ", "Green", "Yayın paketi hazır", "Green", " · ", "DarkGray", $result.Took, "Cyan"
    Write-LabeledPath "Paket        " $result.Folder "Cyan"
    Write-LabeledPath "app_offline  " $result.Offline "Yellow"
    Write-Parts "                 siteye ilk bu konur, en son silinir; paketin içinde değil.", "DarkYellow"

    if ($Environment -eq "Production") { Invoke-PostPublishMigrations $result.Offline }
    else { Write-Step "Migration: test sitesi (Development) ilk açılışta kendisi uygular." }
    Write-Host ""
    Exit-Script 0
}

# ─── Run ──────────────────────────────────────────────────────────────────────

# 1–3: the backend and the frontend (and the tunnel) in tabs of their own; this window stays as the control window.
function Invoke-Launch {
    param([string]$Mode)
    $m = $modes[$Mode]
    $prod = $Mode -eq "Prod"
    Assert-PortsFree @($apiPort, $webPort)
    if ($prod) {
        Confirm-Prod "DİKKAT · PROD" @(
            "PROD veritabanı: gerçek müşterilerin verisi",
            "'Gerçek fatura' açık: buradan kesilen fatura gerçektir",
            "Arka plan işleri prod sunucusunda kalır, burada çalışmaz"
        )
        Write-Host ""
        $pending = @(Get-ProdMigrations | Where-Object Pending)
        if ($pending.Count -gt 0) {
            Stop-WithError (@("PROD veritabanında eksik migration var; Production açılışta uygulamaz:") +
                ($pending | ForEach-Object { "  · $($_.Name)" }) + @("Önce menüden 4 ile uyhandeın, sonra tekrar açın."))
        }
        Write-Step "PROD veritabanında eksik migration yok." -Mark "✓" -Color Green
    }

    if (-not (Test-Path (Join-Path $angularPath "node_modules"))) {
        Write-Step "node_modules yok, npm install çalışıyor…"
        Push-Location $angularPath
        try { npm install } finally { Pop-Location }
    }

    $backendSetup = @()
    if ($WithObservability) {
        Write-Step "Aspire Dashboard açılıyor (http://localhost:18888)…"
        docker compose -f (Join-Path $PSScriptRoot "docker-compose.observability.yml") up -d | Out-Null
        $backendSetup += "`$env:OTEL_EXPORTER_OTLP_ENDPOINT = 'http://localhost:4318'"
    }

    $firstTab = $script:started.Count   # the tabs from here on are this run's
    $apiTab = if ($prod) { "WebApi · PROD" } else { "WebApi" }
    if ($prod) {
        $backendSetup += $prodEnvironment.Keys | ForEach-Object { "`$env:$_ = '$($prodEnvironment[$_])'" }
        $backendSetup += "Write-Host 'PROD — aşağıda Hosting environment: Production yazmalı' -ForegroundColor Red"
        Start-Tab $apiTab $apiPath (($backendSetup + "dotnet run --no-build --no-launch-profile") -join "`n") $tabColors.Prod
    }
    else {
        Start-Tab $apiTab $apiPath (($backendSetup + "dotnet watch") -join "`n") $tabColors.Backend
    }
    Start-Sleep -Milliseconds 500

    $parts = @(
        [pscustomobject]@{ Name = "Backend "; Where = "http://localhost:$apiPort"; Tab = $apiTab; Ready = { Test-Port $apiPort } },
        [pscustomobject]@{ Name = "Frontend"; Where = "http://localhost:$webPort"; Tab = "Angular"; Ready = { Test-Port $webPort } }
    )
    if ($Mode -eq "Phone") {
        Start-Tab "Angular" $angularPath "npm start" $tabColors.Frontend
        Start-Sleep -Milliseconds 500
        Start-Tab "Cloudflare Tunnel" $PSScriptRoot "cloudflared tunnel run kuyumsmart" $tabColors.Tunnel
        $parts += [pscustomobject]@{ Name = "Tünel   "; Where = "https://frontend.kuyumsmart.com"; Tab = "Cloudflare Tunnel"; Ready = { Test-Tunnel } }
    }
    else {
        Start-Tab "Angular" $angularPath "npm run start:local" $tabColors.Frontend
    }

    $environmentLine = if ($prod) { "Production · PROD veritabanı" } else { "Development · test veritabanı" }
    Write-Host ""
    Write-BoxTop "KuyumSmart · $(Get-FullTitle $Mode)" -Color $m.Color
    Write-BoxRow -Border $m.Color
    Write-BoxRow -Border $m.Color -Parts "Ortam     ", "Gray", $environmentLine, $(if ($prod) { "Red" } else { "Cyan" })
    Write-BoxRow -Border $m.Color -Parts "Frontend  ", "Gray", "http://localhost:$webPort", "White"
    Write-BoxRow -Border $m.Color -Parts "API       ", "Gray", "http://localhost:$apiPort", "White"
    if ($Mode -eq "Phone") {
        Write-BoxRow -Border $m.Color -Parts "Telefon   ", "Gray", "https://frontend.kuyumsmart.com", "White"
        Write-BoxRow -Border $m.Color -Parts "Tünel API ", "Gray", "https://api.kuyumsmart.com", "White"
    }
    if ($WithObservability) {
        Write-BoxRow -Border $m.Color -Parts "Gözlem    ", "Gray", "http://localhost:18888", "White"
    }
    if ($prod) {
        Write-BoxRow -Border $m.Color
        Write-BoxRow -Border $m.Color -Parts "Kesilen fatura gerçektir. Arka plan işleri prod sunucusunda.", "Yellow"
    }
    Write-BoxRow -Border $m.Color
    Write-BoxBottom -Color $m.Color
    Write-Host ""

    # Esc ends the wait and closes what this run opened — only that, not tabs of an earlier run. Ctrl+C does the same: a
    # tab left starting unseen would hold ports 5122/4201.
    $finished = $false
    try {
        if (Wait-Ready $parts $Mode) {
            $closed = Stop-Tabs @($script:started | Select-Object -Skip $firstTab)
            Write-Parts "! ", "Yellow", "Açılış iptal edildi", "Yellow", "; $closed sekme kapatıldı.", "White"
            Write-Host ""
            $finished = $true
            return
        }
        $finished = $true
    }
    finally {
        if (-not $finished) { [void](Stop-Tabs @($script:started | Select-Object -Skip $firstTab)) }
    }

    # Started from the menu, this window goes straight back to it — the next choice is one number away; S shows the status
    # again and K closes what was opened (Read-Mode offers both while something is running). With -Mode there is no menu,
    # so this window stays as the control window until K.
    if ($script:menuLoop) {
        $script:launch = @{ Parts = $parts }
        Write-Host ""
        return
    }
    Write-Host ""
    while ($true) {
        $answer = Read-Host "  K = hepsini kapat · clr = temizle · Enter = durum"
        if ($null -eq $answer) { return }
        switch ($answer.Trim().ToLowerInvariant()) {
            "k" {
                $closed = Stop-Tabs
                Write-Step "$closed sekme kapatıldı." -Mark "✓" -Color Green
                return
            }
            { $_ -in "clr", "cls", "clear" } { Clear-Screen; Show-Status $parts }
            default { Show-Status $parts }
        }
    }
}

# A menu this script shows is asked again after each action, so the next choice is one number away; with -Mode the one
# run is all there is.
$script:menuLoop = -not $Mode
$again = $false
do {
    if ($script:menuLoop) {
        $Host.UI.RawUI.WindowTitle = "KuyumSmart"
        $choice = Read-Mode -Again:$again
        if (-not $choice) { break }
        $again = $true
        if ($choice -eq "Status") { Show-Status $script:launch.Parts; Write-Host ""; continue }
        if ($choice -eq "CloseAll") {
            $closed = Stop-Tabs
            Write-Step "$closed sekme kapatıldı." -Mark "✓" -Color Green
            Write-Host ""
            $script:launch = $null
            continue
        }
        $Mode = $choice
    }
    $m = $modes[$Mode]
    $Host.UI.RawUI.WindowTitle = "KuyumSmart · $(Get-FullTitle $Mode)"
    try {
        if ($Mode -eq "Migrate") { Invoke-ProdMigration }
        elseif ($Mode -eq "Cleanup") { Invoke-Cleanup }
        elseif ($m.Publish) { Invoke-Publish $m.Publish }
        else { Invoke-Launch $Mode }
    }
    catch {
        if ($_.Exception.Message -ne "KuyumSmart.BackToMenu") { throw }
    }
} while ($script:menuLoop)
exit $script:lastExit